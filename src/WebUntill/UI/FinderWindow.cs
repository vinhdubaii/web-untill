using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace WebUntill;

/// <summary>
/// Finder: browse folders and copy, cut, paste, rename and move to the Recycle Bin. The page is HTML
/// (Web/finder); this class owns the folder listing and every file operation.
///
/// The page never sends a path. It says "the listing number gen, entries 3 and 5" and this class looks the
/// paths up in its own listing, so a page that misbehaves still cannot name a file of its own choosing.
/// Nothing here deletes or overwrites by itself: Windows does the work (and asks) through
/// <see cref="ShellFileOps"/>, and a rename never replaces an existing item.
/// </summary>
public sealed class FinderWindow : HtmlWindow
{
    private enum Place { Folder, Recent, Apps }

    private readonly record struct Location(Place Kind, string Path);

    private const string ThumbHost = "thumb.webuntill.local";
    private const string AppIconHost = "appicon.webuntill.local";

    private readonly Dictionary<string, Location> _places = new();
    private readonly NavHistory<Location> _history = new();

    private List<FinderEntry> _all = new();
    private int[] _order = Array.Empty<int>();
    private int _gen;
    private CancellationTokenSource? _loadCts;
    private SortKey _sortKey = SortKey.Name;
    private bool _ascending = true;
    // "Gần đây" is shown newest first; the sort the user picked for folders comes back when leaving it.
    private (SortKey Key, bool Ascending) _folderSort = (SortKey.Name, true);
    private bool _inRecent;
    private bool _busy;

    public override string Title => _history.HasCurrent ? PlaceTitle(_history.Current) : "Finder";
    public override string DockKey => "finder";
    public override string IconStamp => "finder";

    public FinderWindow(IShell shell, int number) : base(shell, number, "finder/index.html")
    {
        Serve(ThumbHost, ThumbnailAsync);
        Serve(AppIconHost, uri => Task.FromResult(AppIcon(uri)));

        Bridge.On("finder.init", _ => Init());
        Bridge.OnAsync("finder.drives", async _ => await DrivesAsync());
        Bridge.OnAsync("finder.nav", async a => await NavigateAsync(a));
        Bridge.On("finder.sort", Sort);
        Bridge.On("finder.view", a =>
        {
            Shell.FinderListView = a.TryGetProperty("list", out var v) && v.ValueKind == JsonValueKind.True;
            return null;
        });
        Bridge.OnAsync("finder.open", async a => await OpenAsync(a));
        Bridge.On("finder.copy", Copy);
        Bridge.OnAsync("finder.paste", async _ => await PasteAsync());
        Bridge.OnAsync("finder.delete", async a => await DeleteAsync(a));
        Bridge.OnAsync("finder.rename", async a => await RenameAsync(a));
        Bridge.OnAsync("finder.newFolder", async _ => await NewFolderAsync());
        Bridge.On("finder.explorer", Explorer);
        Bridge.On("finder.clip", _ => FinderClipboard.HasItems);
        Bridge.On("finder.recycle", _ => { OpenRecycleBin(); return null; });
        Bridge.On("finder.holdDock", a =>
        {
            Shell.HoldDock(a.TryGetProperty("on", out var v) && v.ValueKind == JsonValueKind.True);
            return null;
        });
    }

    public override bool SaveBounds(Settings settings)
    {
        settings.FinderBounds = Bounds;
        return true;
    }

    public override void Shutdown()
    {
        _loadCts?.Cancel();
        base.Shutdown();
    }

    // ---- sidebar ----

    private object Init()
    {
        _places.Clear();
        void Add(string id, string name, string icon, Location where, List<object> into)
        {
            _places[id] = where;
            into.Add(new { id, name, icon });
        }
        void AddFolder(string id, string name, string icon, string? path, List<object> into)
        {
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) Add(id, name, icon, new Location(Place.Folder, path), into);
        }

        var main = new List<object>();
        Add("recent", "Gần đây", "recent", new Location(Place.Recent, ""), main);
        var fav = new List<object>();
        Add("apps", "Ứng dụng", "apps", new Location(Place.Apps, ""), fav);
        AddFolder("desktop", "Desktop", "desktop", KnownFolders.Desktop, fav);
        AddFolder("documents", "Tài liệu", "documents", KnownFolders.Documents, fav);
        AddFolder("downloads", "Tải về", "downloads", KnownFolders.Downloads, fav);
        var locations = new List<object>();
        AddFolder("onedrive", "OneDrive", "cloud", KnownFolders.OneDrive, locations);
        AddFolder("gdrive", "Google Drive", "cloud", KnownFolders.GoogleDriveFolder, locations);

        return new { main, favorites = fav, locations, listView = Shell.FinderListView };
    }

    // Drives are read off the UI thread: asking a disconnected network drive for its label can take many seconds.
    private async Task<object?> DrivesAsync()
    {
        List<(string Path, string Name, string Icon)> found;
        try
        {
            found = await Task.Run(ReadDrives);
        }
        catch (Exception ex)
        {
            Log.Error("drives", ex);
            return new List<object>();
        }
        if (IsClosed) return new List<object>();
        foreach (var key in _places.Keys.Where(k => k.StartsWith("drive:")).ToList()) _places.Remove(key);
        var list = new List<object>();
        foreach (var (path, name, icon) in found)
        {
            var id = "drive:" + path;
            _places[id] = new Location(Place.Folder, path);
            list.Add(new { id, name, icon });
        }
        return list;
    }

    private static List<(string Path, string Name, string Icon)> ReadDrives()
    {
        var result = new List<(string, string, string)>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                var letter = drive.Name.TrimEnd('\\');
                if (drive.DriveType == DriveType.Network)
                {
                    result.Add((drive.Name, $"{letter} (mạng)", "network"));
                    continue;
                }
                if (!drive.IsReady) continue;
                var label = drive.VolumeLabel;
                if (label.Equals("Google Drive", StringComparison.OrdinalIgnoreCase))
                {
                    var mine = Path.Combine(drive.Name, "My Drive");
                    result.Add((Directory.Exists(mine) ? mine : drive.Name, "Google Drive", "cloud"));
                    continue;
                }
                var name = string.IsNullOrWhiteSpace(label) ? $"Ổ đĩa ({letter})" : $"{label} ({letter})";
                result.Add((drive.Name, name, drive.DriveType == DriveType.Removable ? "usb" : "drive"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A drive that cannot be read is simply not listed.
            }
        }
        return result;
    }

    private static void OpenRecycleBin()
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Log.Error("recycle bin", ex);
        }
    }

    // ---- reading what the page sends ----

    private static string Str(JsonElement a, string name) =>
        a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool Bool(JsonElement a, string name) =>
        a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>The entries the page means, or null when its listing is out of date (the page asks again).</summary>
    private List<FinderEntry>? Chosen(JsonElement a)
    {
        if (!a.TryGetProperty("gen", out var g) || !g.TryGetInt32(out var gen) || gen != _gen) return null;
        var found = new List<FinderEntry>();
        if (a.TryGetProperty("indices", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            var seen = new HashSet<int>();
            foreach (var item in list.EnumerateArray())
                if (item.TryGetInt32(out var i) && i >= 0 && i < _all.Count && seen.Add(i)) found.Add(_all[i]);
        }
        return found;
    }

    private bool IsWritable => _history.HasCurrent && _history.Current.Kind == Place.Folder;

    private static object Notice(string text) => new { notice = text };

    // ---- listing ----

    private static string PlaceTitle(Location where) => where.Kind switch
    {
        Place.Recent => "Gần đây",
        Place.Apps => "Ứng dụng",
        _ => Path.GetFileName(where.Path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : where.Path,
    };

    private async Task<object?> NavigateAsync(JsonElement a)
    {
        switch (Str(a, "kind"))
        {
            case "start":
                if (!_history.HasCurrent) Go(new Location(Place.Folder, FirstFolder()));
                break;
            case "side":
                if (_places.TryGetValue(Str(a, "id"), out var where)) Go(where);
                else return null;
                break;
            case "up":
                if (!_history.HasCurrent || _history.Current.Kind != Place.Folder) return null;
                if (PathRules.Parent(_history.Current.Path) is { } parent) Go(new Location(Place.Folder, parent));
                else return null;
                break;
            case "back":
                if (!_history.Back()) return null;
                Arrive();
                break;
            case "forward":
                if (!_history.Forward()) return null;
                Arrive();
                break;
            case "ancestor":
                var target = Str(a, "path");
                // Only a folder above the one that is open: the breadcrumb, never a path of the page's choosing.
                if (!_history.HasCurrent || _history.Current.Kind != Place.Folder || target.Length == 0
                    || !PathRules.IsSameOrInside(target, _history.Current.Path)) return null;
                Go(new Location(Place.Folder, target));
                break;
            case "reload":
                break;
            default:
                return null;
        }
        return await LoadAsync();
    }

    private static string FirstFolder()
    {
        foreach (var path in new[] { KnownFolders.Documents, KnownFolders.Downloads, KnownFolders.Home })
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) return path;
        return KnownFolders.Home;
    }

    private void Go(Location where)
    {
        _history.Go(where);
        Arrive();
    }

    private void Arrive()
    {
        var recent = _history.Current.Kind == Place.Recent;
        if (recent && !_inRecent) _folderSort = (_sortKey, _ascending);
        if (recent) (_sortKey, _ascending) = (SortKey.Modified, false);
        else if (_inRecent) (_sortKey, _ascending) = _folderSort;
        _inRecent = recent;
    }

    /// <summary>Reads the current place and answers with what the page needs to draw it. Null when something newer took over.</summary>
    private async Task<object?> LoadAsync(IReadOnlyList<string>? selectNames = null, string? renameName = null)
    {
        if (!_history.HasCurrent) return null;
        _loadCts?.Cancel();
        var where = _history.Current;
        var cancel = _loadCts = new CancellationTokenSource();

        ListResult result;
        if (where.Kind == Place.Apps)
        {
            result = new ListResult(Shell.Apps
                .Select(app => new FinderEntry { Name = app.Name, FullPath = "app:" + app.Id, App = app }).ToList(), ListError.None);
        }
        else
        {
            try
            {
                result = await Task.Run(() => where.Kind == Place.Recent
                    ? FolderLister.ListRecent(KnownFolders.Recent, cancel.Token)
                    : FolderLister.List(where.Path, cancel.Token));
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex)
            {
                Log.Error("finder list", ex);
                result = new ListResult(Array.Empty<FinderEntry>(), ListError.Other, "Không đọc được thư mục này.");
            }
        }
        if (cancel.IsCancellationRequested || IsClosed) return null;

        _all = result.Entries.ToList();
        _gen++;
        _order = SortedOrder();
        return Describe(where, result.Error == ListError.None ? null : result.Message, selectNames, renameName);
    }

    // The page keeps the entries as they come and only the order changes, so sorting sends a list of numbers.
    private int[] SortedOrder()
    {
        var index = new Dictionary<FinderEntry, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < _all.Count; i++) index[_all[i]] = i;
        return FileSorting.Sort(_all, _sortKey, _ascending).Select(e => index[e]).ToArray();
    }

    private object Describe(Location where, string? error, IReadOnlyList<string>? selectNames, string? renameName)
    {
        var crumbs = new List<object>();
        if (where.Kind == Place.Folder)
        {
            var chain = new List<string>();
            for (var path = where.Path; path != null; path = PathRules.Parent(path)) chain.Add(path);
            chain.Reverse();
            foreach (var path in chain)
                crumbs.Add(new { name = PlaceTitle(new Location(Place.Folder, path)), path });
        }
        var side = _places.FirstOrDefault(p => p.Value.Kind == where.Kind
            && (where.Kind != Place.Folder || PathRules.SameFolder(p.Value.Path, where.Path))).Key;

        return new
        {
            gen = _gen,
            kind = where.Kind.ToString().ToLowerInvariant(),
            title = PlaceTitle(where),
            path = where.Kind == Place.Folder ? where.Path : null,
            crumbs,
            writable = IsWritable,
            canBack = _history.CanGoBack,
            canForward = _history.CanGoForward,
            canUp = where.Kind == Place.Folder && PathRules.Parent(where.Path) != null,
            side,
            error,
            sort = new { key = _sortKey.ToString().ToLowerInvariant(), asc = _ascending },
            order = _order,
            selectNames,
            rename = renameName,
            entries = _all.Select(e => new
            {
                n = e.Name,
                l = e.Label.Length > 0 ? e.Label : null,
                f = e.IsFolder ? 1 : 0,
                s = e.Size,
                m = new DateTimeOffset(e.Modified).ToUnixTimeMilliseconds(),
                p = e.IsPlaceholder ? 1 : 0,
                k = FileKinds.Kind(e),
                x = e.Extension.TrimStart('.'),
                t = FileKinds.WantsThumbnail(e) ? 1 : 0,
                a = e.App?.Id,
                af = e.App?.IconFull == true ? 1 : 0,
            }),
        };
    }

    private object? Sort(JsonElement a)
    {
        var key = Str(a, "key") switch
        {
            "modified" => SortKey.Modified,
            "size" => SortKey.Size,
            "kind" => SortKey.Kind,
            _ => SortKey.Name,
        };
        _sortKey = key;
        _ascending = !a.TryGetProperty("asc", out var v) || v.ValueKind != JsonValueKind.False;
        _order = SortedOrder();
        return new { gen = _gen, order = _order, sort = new { key = _sortKey.ToString().ToLowerInvariant(), asc = _ascending } };
    }

    // ---- opening ----

    private async Task<object?> OpenAsync(JsonElement a)
    {
        if (Chosen(a) is not { Count: > 0 } chosen) return null;
        try
        {
            if (chosen.Count == 1)
            {
                var entry = chosen[0];
                if (entry.App != null)
                {
                    Shell.Open(entry.App);
                    return null;
                }
                if (entry.IsFolder)
                {
                    Go(new Location(Place.Folder, entry.FullPath));
                    return new { listing = await LoadAsync() };
                }
                return await OpenFileAsync(entry) is { } one ? Notice(one) : null;
            }
            string? notice = null;
            foreach (var entry in chosen.Where(e => !e.IsFolder && e.App == null).Take(10))
                notice = await OpenFileAsync(entry) ?? notice;
            return notice is null ? null : Notice(notice);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Error("finder open", ex);
            return Notice($"Không mở được \"{chosen[0].Display}\".");
        }
    }

    // Returns a message for the user when the file could not be opened.
    private async Task<string?> OpenFileAsync(FinderEntry entry)
    {
        if (GoogleShortcut.IsShortcut(entry.Extension))
        {
            var info = new FileInfo(entry.FullPath);
            GoogleDoc? doc = null;
            if (info.Exists && info.Length <= 64 * 1024)
                doc = GoogleShortcut.Parse(entry.Name, await File.ReadAllTextAsync(entry.FullPath));
            if (doc is null) return $"\"{entry.Display}\" không phải lối tắt Google hợp lệ.";
            Shell.OpenDocument(doc);
            return null;
        }
        // Pictures, video, sound, PDF and text open in a window of web-untill. Anything else (a program, an
        // Office file, an archive) only Windows can open, so it goes to the program that Windows picks.
        if (await Shell.ViewFileAsync(entry.FullPath)) return null;
        Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true });
        return $"\"{entry.Display}\" không xem được trong web-untill nên đã mở bằng ứng dụng của Windows.";
    }

    // ---- copy, cut, paste ----

    private List<FinderEntry> Changeable(List<FinderEntry> chosen) =>
        IsWritable ? chosen.Where(e => e.App == null).ToList() : new List<FinderEntry>();

    private object? Copy(JsonElement a)
    {
        if (Chosen(a) is not { } chosen) return null;
        var items = Changeable(chosen);
        if (items.Count == 0) return null;
        var cut = Bool(a, "cut");
        FinderClipboard.Set(items.Select(e => e.FullPath), cut);
        return Notice(cut ? $"Đã cắt {items.Count} mục. Mở thư mục đích và bấm Ctrl+V."
                          : $"Đã sao chép {items.Count} mục. Mở thư mục đích và bấm Ctrl+V.");
    }

    private async Task<object?> PasteAsync()
    {
        if (_busy || !IsWritable || !FinderClipboard.HasItems) return null;
        var destination = _history.Current.Path;
        var paths = FinderClipboard.Paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (paths.Count == 0)
        {
            FinderClipboard.Clear();
            return Notice("Các mục đã chép không còn nữa.");
        }

        var items = paths.Select(p => new FinderEntry
        {
            Name = Path.GetFileName(p),
            FullPath = p,
            IsFolder = Directory.Exists(p),
        }).ToList();
        if (PathRules.CheckTransfer(items, destination) is { } problem) return Notice(problem);

        var cut = FinderClipboard.Cut;
        // Moving something into the folder it is already in changes nothing.
        if (cut) paths = paths.Where(p => !PathRules.SameFolder(PathRules.Parent(p) ?? "", destination)).ToList();
        if (paths.Count == 0) return null;
        // A copy pasted next to its original becomes "name - Copy"; anywhere else Windows asks before replacing.
        var sameFolder = !cut && paths.All(p => PathRules.SameFolder(PathRules.Parent(p) ?? "", destination));

        string? notice = null;
        _busy = true;
        try
        {
            var result = await ShellFileOps.RunAsync(cut ? ShellFileOps.Operation.Move : ShellFileOps.Operation.Copy,
                paths, destination, Shell.Handle, sameFolder);
            if (result == ShellResult.Failed) notice = "Không dán được một số mục. Xem app.log để biết thêm.";
            if (cut && result == ShellResult.Done) FinderClipboard.Clear();
        }
        finally
        {
            _busy = false;
        }
        if (IsClosed) return null;
        // Stays in the folder it was pasted into, even if the page went somewhere else meanwhile.
        return new { listing = await LoadAsync(), notice };
    }

    // ---- Recycle Bin ----

    private async Task<object?> DeleteAsync(JsonElement a)
    {
        if (_busy || Chosen(a) is not { } chosen) return null;
        var items = Changeable(chosen);
        if (items.Count == 0) return null;

        string? notice = null;
        _busy = true;
        try
        {
            // To the Recycle Bin, never "delete for good"; Windows warns by itself when it cannot recycle.
            var result = await ShellFileOps.RunAsync(ShellFileOps.Operation.Delete,
                items.Select(e => e.FullPath).ToList(), null, Shell.Handle);
            if (result == ShellResult.Failed) notice = "Không chuyển được một số mục vào Thùng rác.";
        }
        finally
        {
            _busy = false;
        }
        if (IsClosed) return null;
        return new { listing = await LoadAsync(Array.Empty<string>()), notice };
    }

    // ---- rename and new folder ----

    private async Task<object?> RenameAsync(JsonElement a)
    {
        if (Chosen(a) is not { Count: 1 } chosen || !IsWritable || chosen[0].App != null) return null;
        var entry = chosen[0];
        var name = Str(a, "name").Trim();
        if (name == entry.Name) return null;
        if (FileNames.Validate(name) is { } invalid) return Notice(invalid);
        var parent = PathRules.Parent(entry.FullPath);
        if (parent is null) return null;

        var target = Path.Combine(parent, name);
        var onlyCase = string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase);
        if (!onlyCase && (File.Exists(target) || Directory.Exists(target)))
            return Notice($"Đã có một mục tên \"{name}\" trong thư mục này.");
        if (!ShellFileOps.Rename(entry.FullPath, target, out var error))
            return Notice("Không đổi tên được: " + new Win32Exception(error).Message);
        return new { listing = await LoadAsync(new[] { name }) };
    }

    private async Task<object?> NewFolderAsync()
    {
        if (!IsWritable) return null;
        var parent = _history.Current.Path;
        try
        {
            var name = FileNames.Unique("Thư mục mới", n => File.Exists(Path.Combine(parent, n)) || Directory.Exists(Path.Combine(parent, n)), true);
            Directory.CreateDirectory(Path.Combine(parent, name));
            return new { listing = await LoadAsync(new[] { name }, name) };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Notice("Không tạo được thư mục: " + ex.Message);
        }
    }

    // ---- Explorer ----

    private object? Explorer(JsonElement a)
    {
        try
        {
            if (Bool(a, "folder"))
            {
                if (IsWritable) Process.Start(new ProcessStartInfo(_history.Current.Path) { UseShellExecute = true });
            }
            else if (Chosen(a) is { Count: 1 } chosen && chosen[0].App == null && IsWritable)
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"/select,\"{chosen[0].FullPath}\"" });
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Log.Error("explorer", ex);
        }
        return null;
    }

    // ---- pictures for the page ----

    // https://thumb.webuntill.local/{gen}/{index}?s={size}: only entries of the listing the page is showing.
    private async Task<Resource?> ThumbnailAsync(Uri uri)
    {
        var parts = uri.AbsolutePath.Trim('/').Split('/');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var gen) || !int.TryParse(parts[1], out var index)
            || gen != _gen || index < 0 || index >= _all.Count) return null;
        var entry = _all[index];
        if (!FileKinds.WantsThumbnail(entry)) return null;
        var size = uint.TryParse(System.Web.HttpUtility.ParseQueryString(uri.Query)["s"], out var s) ? Math.Clamp(s, 32u, 256u) : 96u;
        var picture = await Thumbnails.LoadAsync(entry, size);
        return picture is null ? null : new Resource(new MemoryStream(picture.Bytes), picture.MimeType);
    }

    private Resource? AppIcon(Uri uri)
    {
        var id = uri.AbsolutePath.Trim('/');
        if (!Shell.Apps.Any(app => app.Id == id)) return null;
        var path = AppPaths.Icon(id);
        return File.Exists(path)
            ? new Resource(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), "image/png")
            : null;
    }

    // ---- Dock icon ----

    public override FrameworkElement CreateIcon(double size)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "finder.png");
        if (!File.Exists(path))
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.23),
                Background = Ui.Brush(255, 10, 132, 255),
                Child = new FontIcon { Glyph = "\uE8B7", FontSize = size * 0.55, Foreground = Ui.Brush(255, 255, 255, 255) },
            };
        return new Image
        {
            Width = size,
            Height = size,
            Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform,
            Source = new BitmapImage
            {
                DecodePixelType = DecodePixelType.Logical,
                DecodePixelWidth = (int)Math.Ceiling(size * Dock.MaxScale),
                UriSource = new Uri(path),
            },
        };
    }
}

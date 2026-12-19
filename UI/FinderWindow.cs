using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.System;

namespace WebUntill;

/// <summary>A Finder-like file browser on the desktop: sidebar, icon and list views, search, sorting.</summary>
public sealed partial class FinderWindow : DesktopWindow
{
    private enum Place { Folder, Recent, Apps }

    private readonly record struct Location(Place Kind, string Path);

    private const double SidebarWidth = 212;
    private const double BarHeight = 52;

    private readonly Grid _body = new();
    private readonly TextBlock _heading;
    private readonly Button _back, _forward, _up, _iconsButton, _listButton;
    private readonly TextBox _search;
    private readonly Grid _header = new() { Height = 28, Visibility = Visibility.Collapsed };
    private readonly Dictionary<SortKey, TextBlock> _headerLabels = new();
    private readonly TextBlock _status, _empty;
    private readonly StackPanel _sidebar = new() { Padding = new Thickness(10, 4, 10, 12), Spacing = 1 };
    private readonly StackPanel _drives = new() { Spacing = 1 };
    private readonly List<(Border Row, Location Where)> _sideRows = new();
    private readonly VirtualPanel _panel = new();
    private readonly NavHistory<Location> _history = new();
    private readonly Selection _sel = new();
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(8) };

    private List<FinderEntry> _all = new();
    private List<FinderEntry> _view = new();
    private CancellationTokenSource? _loadCts;
    private SortKey _sortKey = SortKey.Name;
    private bool _ascending = true;
    private bool _listMode;
    private bool _loading;
    private bool _closed;
    private string _query = "";
    private string? _error;
    private string? _notice;
    private int _hover = -1;
    private int _renameIndex = -1;

    public override string Title => _heading.Text;
    public override string DockKey => "finder";
    public override string IconStamp => "finder";
    protected override bool CacheWhileWobbling => true;

    public FinderWindow(IShell shell, int number) : base(shell, number)
    {
        _listMode = shell.FinderListView;
        _panel.SetMode(_listMode);

        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BarHeight) });
        content.RowDefinitions.Add(new RowDefinition());
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });

        // ---- toolbar ----
        _back = Tool("\uE72B", "Quay lại (Alt+←)", GoBack);
        _forward = Tool("\uE72A", "Tiến tới (Alt+→)", GoForward);
        _up = Tool("\uE74A", "Lên một cấp (Alt+↑)", GoUp);
        _heading = new TextBlock
        {
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 12, 0),
        };
        _iconsButton = Tool("\uE80A", "Dạng biểu tượng (Ctrl+1)", () => SetListMode(false));
        _listButton = Tool("\uE8FD", "Dạng danh sách (Ctrl+2)", () => SetListMode(true));
        _search = new TextBox
        {
            PlaceholderText = "Tìm kiếm",
            Width = 190,
            Height = 30,
            MinHeight = 0,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 12, 0),
        };
        _search.TextChanged += (_, _) =>
        {
            _query = _search.Text.Trim();
            ApplyView(SelectedPaths());
        };

        var navigation = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
        navigation.Children.Add(_back);
        navigation.Children.Add(_forward);
        navigation.Children.Add(_up);
        var views = new StackPanel { Orientation = Orientation.Horizontal };
        views.Children.Add(_iconsButton);
        views.Children.Add(_listButton);

        var toolbar = new Grid { Background = Ui.Brush(255, 38, 38, 41) };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition());
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.Children.Add(navigation);
        toolbar.Children.Add(_heading);
        toolbar.Children.Add(views);
        toolbar.Children.Add(_search);
        Grid.SetColumn(_heading, 1);
        Grid.SetColumn(views, 2);
        Grid.SetColumn(_search, 3);
        MakeDraggable(toolbar, Drag.Move);
        toolbar.DoubleTapped += (_, _) => Shell.ToggleZoom(this);

        // ---- file area ----
        BuildHeader();
        var area = new Grid();
        area.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        area.RowDefinitions.Add(new RowDefinition());
        area.Children.Add(_header);
        _panel.Root.IsTabStop = true;
        area.Children.Add(_panel.Root);
        Grid.SetRow(_panel.Root, 1);
        _empty = new TextBlock
        {
            FontSize = 14,
            Opacity = 0.6,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            MaxWidth = 380,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        area.Children.Add(_empty);
        Grid.SetRow(_empty, 1);

        _status = new TextBlock
        {
            FontSize = 12,
            Opacity = 0.7,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 12, 0),
        };
        var statusBar = new Grid { Background = Ui.Brush(255, 38, 38, 41) };
        statusBar.Children.Add(_status);

        content.Children.Add(toolbar);
        content.Children.Add(area);
        content.Children.Add(statusBar);
        Grid.SetRow(area, 1);
        Grid.SetRow(statusBar, 2);

        // ---- sidebar ----
        var lights = CreateTrafficLights(new Thickness(16, 0, 12, 0));
        lights.HorizontalAlignment = HorizontalAlignment.Left;
        var sideTop = new Grid { Background = Ui.Brush(255, 42, 42, 46), Height = BarHeight };
        sideTop.Children.Add(lights);
        MakeDraggable(sideTop, Drag.Move);
        sideTop.DoubleTapped += (_, _) => Shell.ToggleZoom(this);
        var side = new Grid { Background = Ui.Brush(255, 42, 42, 46), Width = SidebarWidth };
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition());
        side.Children.Add(sideTop);
        var sideScroll = new ScrollViewer
        {
            Content = _sidebar,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            IsTabStop = false,
        };
        side.Children.Add(sideScroll);
        Grid.SetRow(sideScroll, 1);
        var divider = new Border { Width = 1, Background = Ui.Brush(28, 255, 255, 255), HorizontalAlignment = HorizontalAlignment.Right };
        side.Children.Add(divider);
        Grid.SetRowSpan(divider, 2);

        _body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _body.ColumnDefinitions.Add(new ColumnDefinition());
        _body.Children.Add(side);
        _body.Children.Add(content);
        Grid.SetColumn(content, 1);

        Chrome.Background = Ui.Brush(255, 30, 30, 33);
        Chrome.Child = _body;
        AddResizeGrips(0);

        BuildSidebar();
        WirePanel();
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            _notice = null;
            UpdateStatus();
        };
        PreviewKeyDown += OnKey;
        UpdateModeButtons();
    }

    // ---- window plumbing ----

    /// <summary>Opens the first folder. Called once the window is on the desktop.</summary>
    public void Start() => Go(new Location(Place.Folder, FirstFolder()));

    private static string FirstFolder()
    {
        foreach (var path in new[] { KnownFolders.Documents, KnownFolders.Downloads, KnownFolders.Home })
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) return path;
        return KnownFolders.Home;
    }

    public override void FocusContent() => _panel.Root.Focus(FocusState.Programmatic);

    public override bool SaveBounds(Settings settings)
    {
        settings.FinderBounds = Bounds;
        return true;
    }

    public override void Shutdown()
    {
        if (_closed) return;
        _closed = true;
        _loadCts?.Cancel();
        _noticeTimer.Stop();
        ResetMotion();
        Snapshot = null;
    }

    public override FrameworkElement CreateIcon(double size)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "finder.png");
        if (!File.Exists(path)) return FinderIcons.Folder(size);
        return new Image
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Source = new BitmapImage
            {
                DecodePixelType = DecodePixelType.Logical,
                DecodePixelWidth = (int)Math.Ceiling(size * Dock.MaxScale),
                UriSource = new Uri(path),
            },
        };
    }

    // The whole window is XAML, so one picture of it serves both the Stage strip and Magic Lamp.
    public override async Task CaptureAsync(bool fullSize = false)
    {
        Snapshot = null;
        try
        {
            var bitmap = new RenderTargetBitmap();
            if (fullSize) await bitmap.RenderAsync(_body);
            else await bitmap.RenderAsync(_body, 360, 0);
            var pixels = (await bitmap.GetPixelsAsync()).ToArray();
            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels);
            await encoder.FlushAsync();

            var thumbnail = new BitmapImage { DecodePixelWidth = 360 };
            stream.Seek(0);
            await thumbnail.SetSourceAsync(stream);
            Thumbnail = thumbnail;
            if (!fullSize) return;

            var png = new byte[stream.Size];
            stream.Seek(0);
            await stream.ReadAsync(png.AsBuffer(), (uint)png.Length, InputStreamOptions.None);
            Snapshot = new WindowSnapshot(Array.Empty<byte>(), 0, 0, 0, png);
        }
        catch (Exception ex)
        {
            Log.Error("finder capture", ex);
        }
    }

    // ---- building ----

    private static Button Tool(string glyph, string tip, Action run)
    {
        var button = Ui.Plain(new FontIcon { Glyph = glyph, FontSize = 14 }, hover: Ui.Brush(40, 255, 255, 255));
        button.Width = 32;
        button.Height = 30;
        button.CornerRadius = new CornerRadius(6);
        ToolTipService.SetToolTip(button, tip);
        button.Click += (_, _) => run();
        return button;
    }

    private void BuildHeader()
    {
        FinderColumns.Apply(_header);
        _header.Background = Ui.Brush(255, 34, 34, 37);
        var columns = new (SortKey Key, string Text, int Column)[]
        {
            (SortKey.Name, "Tên", 1), (SortKey.Modified, "Ngày sửa đổi", 2),
            (SortKey.Size, "Kích thước", 3), (SortKey.Kind, "Loại", 4),
        };
        foreach (var (key, text, column) in columns)
        {
            var label = new TextBlock { Text = text, FontSize = 12, Opacity = 0.75 };
            _headerLabels[key] = label;
            var button = Ui.Plain(label, hover: Ui.Brush(18, 255, 255, 255));
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = key == SortKey.Size ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            button.Padding = new Thickness(key == SortKey.Name ? 2 : 0, 0, key == SortKey.Size ? 14 : 8, 0);
            button.VerticalAlignment = VerticalAlignment.Stretch;
            var sort = key;
            button.Click += (_, _) => SortBy(sort);
            _header.Children.Add(button);
            Grid.SetColumn(button, column);
        }
        UpdateHeader();
    }

    private void BuildSidebar()
    {
        _sidebar.Children.Clear();
        _sideRows.Clear();
        AddSide(_sidebar, "\uE823", "Gần đây", new Location(Place.Recent, ""));
        AddHeader("Yêu thích");
        AddSide(_sidebar, "\uE71D", "Ứng dụng", new Location(Place.Apps, ""));
        AddFolder("\uE7F4", "Desktop", KnownFolders.Desktop);
        AddFolder("\uE8A5", "Tài liệu", KnownFolders.Documents);
        AddFolder("\uE896", "Tải về", KnownFolders.Downloads);
        AddHeader("Vị trí");
        if (KnownFolders.OneDrive is { } oneDrive) AddFolder("\uE753", "OneDrive", oneDrive);
        if (KnownFolders.GoogleDriveFolder is { } google) AddFolder("\uE753", "Google Drive", google);
        _sidebar.Children.Add(_drives);
        var recycle = SideRow("\uE74D", "Thùng rác");
        recycle.Tapped += (_, _) => OpenRecycleBin();
        _sidebar.Children.Add(recycle);
        _ = LoadDrivesAsync();
    }

    private void AddHeader(string text) => _sidebar.Children.Add(new TextBlock
    {
        Text = text,
        FontSize = 11,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        Opacity = 0.5,
        Margin = new Thickness(10, 14, 0, 4),
    });

    private void AddFolder(string glyph, string name, string path)
    {
        if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) AddSide(_sidebar, glyph, name, new Location(Place.Folder, path));
    }

    private Border SideRow(string glyph, string name)
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = new FontIcon { Glyph = glyph, FontSize = 15, Foreground = new SolidColorBrush(FinderIcons.Accent) };
        var text = new TextBlock { Text = name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(icon);
        row.Children.Add(text);
        Grid.SetColumn(text, 1);
        var border = new Border
        {
            Height = 32,
            Padding = new Thickness(10, 0, 8, 0),
            CornerRadius = new CornerRadius(7),
            Background = Ui.Clear,
            Child = row,
        };
        ToolTipService.SetToolTip(border, name);
        return border;
    }

    private void AddSide(Panel host, string glyph, string name, Location where)
    {
        var row = SideRow(glyph, name);
        row.Tapped += (_, _) => Go(where);
        host.Children.Add(row);
        _sideRows.Add((row, where));
    }

    // Drives are read off the UI thread: asking a disconnected network drive for its label can take many seconds.
    private async Task LoadDrivesAsync()
    {
        List<(string Path, string Name, string Glyph)> found;
        try
        {
            found = await Task.Run(ReadDrives);
        }
        catch (Exception ex)
        {
            Log.Error("drives", ex);
            return;
        }
        if (_closed) return;
        _drives.Children.Clear();
        _sideRows.RemoveAll(r => Equals(r.Row.Tag, "drive"));
        foreach (var (path, name, glyph) in found)
        {
            var row = SideRow(glyph, name);
            row.Tag = "drive";
            var where = new Location(Place.Folder, path);
            row.Tapped += (_, _) => Go(where);
            _drives.Children.Add(row);
            _sideRows.Add((row, where));
        }
        UpdateSidebar();
    }

    private static List<(string Path, string Name, string Glyph)> ReadDrives()
    {
        var result = new List<(string, string, string)>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                var letter = drive.Name.TrimEnd('\\');
                if (drive.DriveType == DriveType.Network)
                {
                    result.Add((drive.Name, $"{letter} (mạng)", "\uE968"));
                    continue;
                }
                if (!drive.IsReady) continue;
                var label = drive.VolumeLabel;
                if (label.Equals("Google Drive", StringComparison.OrdinalIgnoreCase))
                {
                    var mine = Path.Combine(drive.Name, "My Drive");
                    result.Add((Directory.Exists(mine) ? mine : drive.Name, "Google Drive", "\uE753"));
                    continue;
                }
                var name = string.IsNullOrWhiteSpace(label) ? $"Ổ đĩa ({letter})" : $"{label} ({letter})";
                result.Add((drive.Name, name, drive.DriveType == DriveType.Removable ? "\uE88E" : "\uEDA2"));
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

    // ---- the file panel ----

    private void WirePanel()
    {
        _panel.Create = list =>
        {
            FinderCell cell = list ? new ListRow() : new GridCell();
            WireCell(cell);
            return cell;
        };
        _panel.Bind = (index, element) =>
        {
            if (element is not FinderCell cell || index >= _view.Count) return;
            cell.Bind(new CellState(_view[index], _sel.Contains(index), index == _hover, index == _renameIndex));
        };
        _panel.Release = element => (element as FinderCell)?.Detach();

        var surface = _panel.Surface;
        surface.PointerPressed += OnPanelPressed;
        surface.PointerMoved += (_, e) =>
        {
            var index = _panel.HitTest(e.GetCurrentPoint(surface).Position);
            if (index == _hover) return;
            var old = _hover;
            _hover = index;
            _panel.RefreshItem(old);
            _panel.RefreshItem(index);
        };
        surface.PointerExited += (_, _) =>
        {
            var old = _hover;
            _hover = -1;
            _panel.RefreshItem(old);
        };
        surface.RightTapped += (_, e) =>
        {
            e.Handled = true;
            ShowMenu(e.GetPosition(surface));
        };
        surface.DoubleTapped += (_, e) =>
        {
            var index = _panel.HitTest(e.GetPosition(surface));
            if (index < 0 || index >= _view.Count || index == _renameIndex) return;
            e.Handled = true;
            OpenEntry(_view[index]);
        };
    }

    private void OnPanelPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(_panel.Surface);
        var index = _panel.HitTest(point.Position);
        if (index >= 0 && index == _renameIndex) return; // the name box handles its own clicks
        _panel.Root.Focus(FocusState.Programmatic);
        var ctrl = e.KeyModifiers.HasFlag(VirtualKeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift);
        if (point.Properties.IsRightButtonPressed)
        {
            if (index >= 0 && !_sel.Contains(index)) _sel.Click(index, false, false);
            else if (index < 0) _sel.Clear();
        }
        else if (index >= 0) _sel.Click(index, ctrl, shift);
        else if (!ctrl && !shift) _sel.Clear();
        SelectionChanged();
    }

    private void SelectionChanged()
    {
        _panel.Refresh();
        UpdateStatus();
    }

    private HashSet<string> SelectedPaths() => _sel.Indices.Where(i => i < _view.Count).Select(i => _view[i].FullPath).ToHashSet();

    private IReadOnlyList<FinderEntry> SelectedEntries() => _sel.Indices.Where(i => i < _view.Count).Select(i => _view[i]).ToList();

    // ---- navigation ----

    private void Go(Location where)
    {
        _history.Go(where);
        Arrive();
    }

    private void GoBack()
    {
        if (_history.Back()) Arrive();
    }

    private void GoForward()
    {
        if (_history.Forward()) Arrive();
    }

    // "Gần đây" is shown newest first; the sort the user picked for folders comes back when leaving it.
    private (SortKey Key, bool Ascending) _folderSort = (SortKey.Name, true);
    private bool _inRecent;

    private void Arrive()
    {
        var recent = _history.Current.Kind == Place.Recent;
        if (recent && !_inRecent) _folderSort = (_sortKey, _ascending);
        if (recent) (_sortKey, _ascending) = (SortKey.Modified, false);
        else if (_inRecent) (_sortKey, _ascending) = _folderSort;
        _inRecent = recent;
        _pendingRename = null;
        _search.Text = "";
        _query = "";
        _panel.ScrollToTop();
        Load();
    }

    private void GoUp()
    {
        if (!_history.HasCurrent || _history.Current.Kind != Place.Folder) return;
        if (PathRules.Parent(_history.Current.Path) is { } parent) Go(new Location(Place.Folder, parent));
    }

    /// <summary>Reads the current place again, keeping the selection and scroll position.</summary>
    private void Reload(HashSet<string>? keep = null) => Load(keep ?? SelectedPaths());

    private async void Load(HashSet<string>? keep = null)
    {
        if (!_history.HasCurrent) return;
        _loadCts?.Cancel();
        var where = _history.Current;
        _notice = null;
        UpdateChrome(where);

        if (where.Kind == Place.Apps)
        {
            _loading = false;
            _error = null;
            _all = Shell.Apps.Select(a => new FinderEntry { Name = a.Name, FullPath = "app:" + a.Id, App = a }).ToList();
            ApplyView(keep);
            return;
        }

        var cancel = _loadCts = new CancellationTokenSource();
        _loading = true;
        UpdateStatus();
        ListResult result;
        try
        {
            result = await Task.Run(() => where.Kind == Place.Recent
                ? FolderLister.ListRecent(KnownFolders.Recent, cancel.Token)
                : FolderLister.List(where.Path, cancel.Token));
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            Log.Error("finder list", ex);
            result = new ListResult(Array.Empty<FinderEntry>(), ListError.Other, "Không đọc được thư mục này.");
        }
        if (cancel.IsCancellationRequested || _closed) return;
        _loading = false;
        _error = result.Error == ListError.None ? null : result.Message;
        _all = result.Entries.ToList();
        ApplyView(keep);
    }

    private void SetListMode(bool list)
    {
        if (_listMode == list) return;
        _listMode = list;
        Shell.FinderListView = list;
        _panel.SetMode(list);
        UpdateModeButtons();
        _panel.SetCount(_view.Count);
    }

    private void SortBy(SortKey key)
    {
        if (_sortKey == key) _ascending = !_ascending;
        else (_sortKey, _ascending) = (key, true);
        ApplyView(SelectedPaths());
    }

    private void ApplyView(HashSet<string>? keep = null)
    {
        IEnumerable<FinderEntry> items = _all;
        if (_query.Length > 0)
            items = items.Where(e => e.Display.Contains(_query, StringComparison.CurrentCultureIgnoreCase));
        _view = FileSorting.Sort(items, _sortKey, _ascending);
        _sel.Clear();
        if (keep is { Count: > 0 })
            for (var i = 0; i < _view.Count; i++)
                if (keep.Contains(_view[i].FullPath)) _sel.Add(i);
        _hover = -1;
        _renameIndex = -1;
        _panel.SetCount(_view.Count);
        UpdateHeader();
        UpdateStatus();
        StartPendingRename();
    }

    // ---- opening ----

    private async void OpenEntry(FinderEntry entry)
    {
        try
        {
            if (entry.App != null)
            {
                Shell.Open(entry.App);
            }
            else if (entry.IsFolder)
            {
                Go(new Location(Place.Folder, entry.FullPath));
            }
            else if (GoogleShortcut.IsShortcut(entry.Extension))
            {
                await OpenGoogleAsync(entry);
            }
            else
            {
                Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true });
            }
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Error("finder open", ex);
            ShowNotice($"Không mở được \"{entry.Display}\".");
        }
    }

    private async Task OpenGoogleAsync(FinderEntry entry)
    {
        var info = new FileInfo(entry.FullPath);
        GoogleDoc? doc = null;
        if (info.Exists && info.Length <= 64 * 1024)
            doc = GoogleShortcut.Parse(entry.Name, await File.ReadAllTextAsync(entry.FullPath));
        if (doc is null) ShowNotice($"\"{entry.Display}\" không phải lối tắt Google hợp lệ.");
        else Shell.OpenDocument(doc);
    }

    private void OpenSelection()
    {
        var chosen = SelectedEntries();
        if (chosen.Count == 1)
        {
            OpenEntry(chosen[0]);
            return;
        }
        foreach (var entry in chosen.Where(e => !e.IsFolder).Take(10)) OpenEntry(entry);
    }

    // ---- keyboard ----

    private static bool Down(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        // While a name or the search box is being typed in, keys belong to it.
        if (XamlRoot != null && FocusManager.GetFocusedElement(XamlRoot) is TextBox) return;
        if (HandleKey(e.Key, Down(VirtualKey.Control), Down(VirtualKey.Shift), Down(VirtualKey.Menu))) e.Handled = true;
    }

    private bool HandleKey(VirtualKey key, bool ctrl, bool shift, bool alt)
    {
        switch (key)
        {
            case VirtualKey.Left when alt: GoBack(); return true;
            case VirtualKey.Right when alt: GoForward(); return true;
            case VirtualKey.Up when alt || ctrl: GoUp(); return true;
            case VirtualKey.Back: GoBack(); return true;
            case VirtualKey.F5: Reload(); return true;
            case VirtualKey.Enter: OpenSelection(); return true;
            case VirtualKey.A when ctrl: _sel.SelectAll(_view.Count); SelectionChanged(); return true;
            case VirtualKey.F when ctrl: _search.Focus(FocusState.Keyboard); return true;
            case VirtualKey.Number1 when ctrl: SetListMode(false); return true;
            case VirtualKey.Number2 when ctrl: SetListMode(true); return true;
            case VirtualKey.Escape:
                if (_query.Length > 0) _search.Text = "";
                else if (_sel.Count > 0) { _sel.Clear(); SelectionChanged(); }
                return true;
            case VirtualKey.Left: return MoveSelection(-1, shift);
            case VirtualKey.Right: return MoveSelection(1, shift);
            case VirtualKey.Up: return MoveSelection(-_panel.Columns, shift);
            case VirtualKey.Down: return MoveSelection(_panel.Columns, shift);
            case VirtualKey.Home: return MoveTo(0, shift);
            case VirtualKey.End: return MoveTo(_view.Count - 1, shift);
        }
        return HandleOpsKey(key, ctrl, shift);
    }

    private bool MoveSelection(int delta, bool extend)
    {
        if (_view.Count == 0) return true;
        if (_panel.ListMode && Math.Abs(delta) == 1) return true; // left and right mean nothing in a list
        var from = _sel.Active < 0 ? (delta > 0 ? -1 : _view.Count) : _sel.Active;
        return MoveTo(Math.Clamp(from + delta, 0, _view.Count - 1), extend);
    }

    private bool MoveTo(int index, bool extend)
    {
        if (_view.Count == 0) return true;
        _sel.Click(Math.Clamp(index, 0, _view.Count - 1), false, extend);
        _panel.ScrollIntoView(_sel.Active);
        SelectionChanged();
        return true;
    }

    // ---- what the window shows about itself ----

    private void UpdateChrome(Location where)
    {
        _heading.Text = where.Kind switch
        {
            Place.Recent => "Gần đây",
            Place.Apps => "Ứng dụng",
            _ => Path.GetFileName(where.Path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : where.Path,
        };
        _back.IsEnabled = _history.CanGoBack;
        _forward.IsEnabled = _history.CanGoForward;
        _up.IsEnabled = where.Kind == Place.Folder && PathRules.Parent(where.Path) != null;
        UpdateSidebar();
    }

    private void UpdateSidebar()
    {
        if (!_history.HasCurrent) return;
        var current = _history.Current;
        foreach (var (row, where) in _sideRows)
        {
            var match = where.Kind == current.Kind
                && (where.Kind != Place.Folder || PathRules.SameFolder(where.Path, current.Path));
            row.Background = match ? Ui.Brush(34, 255, 255, 255) : Ui.Clear;
        }
    }

    private void UpdateModeButtons()
    {
        _iconsButton.Background = _listMode ? Ui.Clear : Ui.Brush(40, 255, 255, 255);
        _listButton.Background = _listMode ? Ui.Brush(40, 255, 255, 255) : Ui.Clear;
        _header.Visibility = _listMode ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateHeader()
    {
        var names = new Dictionary<SortKey, string>
        {
            [SortKey.Name] = "Tên", [SortKey.Modified] = "Ngày sửa đổi", [SortKey.Size] = "Kích thước", [SortKey.Kind] = "Loại",
        };
        foreach (var (key, label) in _headerLabels)
            label.Text = key == _sortKey ? names[key] + (_ascending ? "  ▲" : "  ▼") : names[key];
    }

    private void ShowNotice(string text)
    {
        _notice = text;
        _noticeTimer.Stop();
        _noticeTimer.Start();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        if (_notice != null)
        {
            _status.Text = _notice;
            _status.Foreground = Ui.Brush(255, 255, 159, 10);
            _status.Opacity = 1;
        }
        else
        {
            _status.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);
            _status.Opacity = 0.7;
            _status.Text = _loading ? "Đang tải…"
                : _sel.Count > 0 ? $"Đã chọn {_sel.Count} / {_view.Count} mục"
                : $"{_view.Count} mục";
        }

        if (_view.Count > 0 || _loading)
        {
            _empty.Visibility = Visibility.Collapsed;
            return;
        }
        _empty.Text = _error
            ?? (_query.Length > 0 ? "Không có kết quả."
              : _history.HasCurrent && _history.Current.Kind == Place.Apps ? "Chưa có web nào. Chuột phải vào desktop → Thêm web…"
              : "Thư mục trống.");
        _empty.Visibility = Visibility.Visible;
    }
}

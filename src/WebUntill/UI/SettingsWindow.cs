using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace WebUntill;

/// <summary>
/// The settings of the desktop, like System Settings on a Mac. The page itself is HTML (Web/settings);
/// this class is the bridge it calls: reading the settings, changing one, picking a picture or a folder.
/// There is no Save button; every change applies at once.
/// </summary>
public sealed class SettingsWindow : HtmlWindow
{
    private const string AvatarHost = "avatar.webuntill.local";
    private const string WallpaperHost = "wall.webuntill.local";
    private const string AssetHost = "asset.webuntill.local";
    private const string RepoUrl = "https://github.com/vinhdubaii/web-untill";

    private Settings Config => Shell.Settings;

    public override string Title => "Cài đặt";
    public override string DockKey => "settings";
    public override string IconStamp => "settings";

    public SettingsWindow(IShell shell, int number) : base(shell, number, "settings/index.html")
    {
        Serve(AvatarHost, uri => Task.FromResult(AvatarFile(uri)));
        Serve(WallpaperHost, _ => Task.FromResult(WallpaperFile()));
        Serve(AssetHost, uri => Task.FromResult(IconFile(uri)));

        Bridge.On("settings.catalog", _ => new
        {
            pages = SettingsCatalog.All.Select(p => new { id = p.Page.ToString().ToLowerInvariant(), title = p.Title, group = p.Group }),
            shortcuts = SettingsCatalog.Shortcuts,
        });
        Bridge.On("settings.search", a => SettingsCatalog.Search(Text(a, "q"))
            .Select(p => p.Page.ToString().ToLowerInvariant()).ToList());
        Bridge.On("settings.get", _ => State());
        Bridge.On("settings.set", Set);
        Bridge.On("autostart.set", a =>
        {
            try { Autostart.Set(Flag(a, "on")); }
            catch (Exception ex) { Log.Error("autostart", ex); }
            return State();
        });
        Bridge.On("profile.setName", a =>
        {
            var clean = Profile.Clean(Text(a, "name"));
            if (clean != (Config.UserName ?? ""))
            {
                Config.UserName = clean.Length == 0 ? null : clean;
                Shell.ProfileChanged();
            }
            return State();
        });
        Bridge.OnAsync("profile.pickAvatar", async _ => await PickAvatarAsync());
        Bridge.On("profile.removeAvatar", _ =>
        {
            Config.AvatarFile = null;
            Avatars.Cleanup(null);
            Shell.ProfileChanged();
            return State();
        });
        Bridge.On("wallpaper.next", _ =>
        {
            Shell.NextWallpaper();
            return State();
        });
        Bridge.OnAsync("wallpaper.addFolder", async _ => await AddWallpaperFolderAsync());
        Bridge.OnAsync("wallpaper.removeFolder", async a =>
        {
            var folder = Text(a, "path");
            Shell.ApplySettings(() => Config.WallpaperFolders = Config.WallpaperFolders.Where(f => f != folder).ToList());
            await Task.Delay(400); // the wallpaper list is read again in the background
            return State();
        });
        Bridge.On("app.checkUpdate", _ => { Shell.CheckForUpdates(); return null; });
        Bridge.On("app.quit", _ => { Shell.Quit(); return null; });
        Bridge.On("app.openData", _ =>
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Data);
                Process.Start(new ProcessStartInfo(AppPaths.Data) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Error("open data folder", ex);
            }
            return null;
        });
        Bridge.On("app.openRepo", _ =>
        {
            try { Process.Start(new ProcessStartInfo(RepoUrl) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Error("open repo", ex); }
            return null;
        });
    }

    public override bool SaveBounds(Settings settings)
    {
        settings.SettingsBounds = Bounds;
        return true;
    }

    // ---- what the page reads ----

    private object State()
    {
        var wallpaper = Config.CurrentWallpaper;
        var hasWallpaper = !string.IsNullOrEmpty(wallpaper) && File.Exists(wallpaper);
        var avatar = Avatars.PathOf(Config) is { } path ? Path.GetFileName(path) : null;
        var name = Config.DisplayName;
        return new
        {
            version = Updater.CurrentVersion,
            windowsUser = Profile.Clean(Environment.UserName),
            userName = Config.UserName ?? "",
            displayName = name,
            initial = Profile.Initial(name),
            hue = Profile.Hue(name),
            avatar = avatar is null ? null : $"https://{AvatarHost}/{Uri.EscapeDataString(avatar)}",
            autostart = Autostart.IsEnabled,
            fullScreen = Config.FullScreen,
            checkUpdates = Config.CheckUpdates,
            stageManager = Config.StageManager,
            suspendMinutes = Config.SuspendMinutes,
            dockAutoHide = Config.DockAutoHide,
            dockHideInFullScreen = Config.DockHideInFullScreen,
            effects = Config.Effects,
            magicLamp = Config.MagicLamp,
            wobbly = Config.Wobbly,
            wallpaperMinutes = Config.WallpaperMinutes,
            wallpaperFolders = Config.WallpaperFolders,
            wallpaper = hasWallpaper
                ? new { name = Path.GetFileName(wallpaper), url = $"https://{WallpaperHost}/current?v={Uri.EscapeDataString(wallpaper!)}" }
                : null,
            dataFolder = AppPaths.Data,
            repo = RepoUrl,
        };
    }

    private static string Text(JsonElement args, string name) =>
        args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static bool Flag(JsonElement args, string name) =>
        args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private object? Set(JsonElement args)
    {
        var key = Text(args, "key");
        var value = args.TryGetProperty("value", out var v) ? v : default;
        var result = PatchResult.Invalid;
        if (value.ValueKind != JsonValueKind.Undefined)
            Shell.ApplySettings(() => result = SettingsPatch.Apply(Config, key, value));
        if (result != PatchResult.Applied) Log.Write($"settings page sent a bad value for '{key}': {result}");
        return State();
    }

    // ---- pickers ----

    private Microsoft.UI.WindowId OwnerId() => Microsoft.UI.Win32Interop.GetWindowIdFromWindow(Shell.Handle);

    private async Task<object?> PickAvatarAsync()
    {
        string? problem = null;
        try
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(OwnerId());
            foreach (var type in new[] { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif" }) picker.FileTypeFilter.Add(type);
            var picked = await picker.PickSingleFileAsync();
            if (picked is not null && !IsClosed)
            {
                var (file, error) = await Avatars.ImportAsync(picked.Path);
                problem = error;
                if (file != null && !IsClosed)
                {
                    Config.AvatarFile = file;
                    Avatars.Cleanup(file); // keeps only the new picture
                    Shell.ProfileChanged();
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("avatar picker", ex);
            problem = "Không mở được hộp chọn ảnh.";
        }
        return new { problem, state = State() };
    }

    private async Task<object?> AddWallpaperFolderAsync()
    {
        try
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(OwnerId());
            var picked = await picker.PickSingleFolderAsync();
            if (picked is not null && !IsClosed && !Config.WallpaperFolders.Contains(picked.Path))
            {
                var folder = picked.Path;
                Shell.ApplySettings(() => Config.WallpaperFolders = Config.WallpaperFolders.Append(folder).ToList());
                await Task.Delay(400);
            }
        }
        catch (Exception ex)
        {
            Log.Error("folder picker", ex);
        }
        return State();
    }

    // ---- pictures the page shows from outside the Web folder ----

    private static string Mime(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".bmp" => "image/bmp",
        ".webp" => "image/webp",
        ".tif" or ".tiff" => "image/tiff",
        _ => "application/octet-stream",
    };

    private static Resource? Open(string path) =>
        File.Exists(path)
            ? new Resource(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Mime(path))
            : null;

    // Only the picture that is the avatar right now.
    private Resource? AvatarFile(Uri uri)
    {
        var name = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        if (!Profile.IsSafeFileName(name) || !string.Equals(name, Config.AvatarFile, StringComparison.Ordinal)) return null;
        return Open(AppPaths.Avatar(name));
    }

    // Only the wallpaper that is showing right now, never a path the page names.
    private Resource? WallpaperFile() =>
        Config.CurrentWallpaper is { Length: > 0 } path && Profile.IsPicture(path) ? Open(path) : null;

    // The Dock icon the user put in Assets, for the About page.
    private static Resource? IconFile(Uri uri) =>
        uri.AbsolutePath == "/settings.png" ? Open(Path.Combine(AppContext.BaseDirectory, "Assets", "settings.png")) : null;

    // ---- Dock icon ----

    public override FrameworkElement CreateIcon(double size)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "settings.png");
        if (!File.Exists(path))
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.23),
                Background = Ui.Brush(255, 110, 110, 118),
                Child = new FontIcon { Glyph = "\uE713", FontSize = size * 0.55, Foreground = Ui.Brush(255, 255, 255, 255) },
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

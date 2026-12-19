using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace WebUntill;

/// <summary>Native WinUI wallpaper read from folders. No WebView is involved.</summary>
public sealed class Wallpaper
{
    private static readonly HashSet<string> Extensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".bmp", ".webp" };

    private readonly Settings _settings;
    private readonly DispatcherTimer _timer = new();
    private List<string> _files = new();

    /// <summary>The picture changed (null: there is none). The Dock's glass shows a blurred copy of it.</summary>
    public event Action<string?>? Changed;

    public Image Image { get; } = new() { Stretch = Stretch.UniformToFill };

    public Wallpaper(Settings settings)
    {
        _settings = settings;
        _timer.Tick += (_, _) => Next();
        Image.ImageFailed += (_, e) => Log.Write($"wallpaper failed: {e.ErrorMessage}");
    }

    public async Task ReloadAsync()
    {
        _timer.Stop();
        try
        {
            var chosen = _settings.WallpaperFolders.ToList();
            _files = await Task.Run(() => Find(chosen));
        }
        catch (Exception ex)
        {
            Log.Error("wallpaper scan", ex);
        }

        var current = _settings.CurrentWallpaper;
        Show(current != null && _files.Contains(current) ? current : _files.FirstOrDefault());

        if (_settings.WallpaperMinutes > 0)
        {
            _timer.Interval = TimeSpan.FromMinutes(_settings.WallpaperMinutes);
            _timer.Start();
        }
    }

    public void Next()
    {
        if (_files.Count == 0) return;
        var index = _files.IndexOf(_settings.CurrentWallpaper ?? "");
        Show(_files[(index + 1) % _files.Count]);
    }

    public void Stop() => _timer.Stop();

    private void Show(string? path)
    {
        _settings.CurrentWallpaper = path;
        // Decode near screen size: full-resolution photos waste a lot of memory.
        Image.Source = path is null ? null : new BitmapImage { DecodePixelWidth = 2560, UriSource = new Uri(path) };
        Changed?.Invoke(path);
    }

    // The user's folders first, then Pictures\web-untill, then the pictures that ship with Windows.
    private static List<string> Find(IReadOnlyList<string> chosen)
    {
        try { Directory.CreateDirectory(AppPaths.UserWallpapers); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("wallpaper folder", e); }

        foreach (var folders in new[] { chosen, new[] { AppPaths.UserWallpapers }, new[] { AppPaths.WindowsWallpapers } })
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            var files = folders.Where(Directory.Exists)
                .SelectMany(f => Directory.EnumerateFiles(f, "*", options))
                .Where(f => Extensions.Contains(Path.GetExtension(f)))
                .Take(2000)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (files.Count > 0) return files;
        }
        return new List<string>();
    }
}

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace WebUntill;

/// <summary>Finds, stores and draws the icons of pinned sites.</summary>
public static class Icons
{
    private const int GoodEnough = 96; // below this an icon looks soft in the Dock
    private const int Largest = 256;

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(8),
        MaxResponseContentBufferSize = 4 * 1024 * 1024,
    };
    private static readonly Dictionary<string, BitmapImage> Cache = new();

    private const string PageScript = """
        (() => ({
          manifest: document.querySelector('link[rel="manifest"]')?.href ?? null,
          links: [...document.querySelectorAll('link[rel~="icon" i], link[rel^="apple-touch-icon" i]')]
            .map(l => ({ href: l.href, rel: l.rel, sizes: l.getAttribute('sizes') ?? '' }))
        }))()
        """;

    private sealed record Picture(byte[] Png, int Size, bool Full);

    /// <summary>
    /// Tries the site's own large icons, then Google, then the tab favicon, and keeps the one with
    /// the most real pixels. Returns true when the stored icon changed.
    /// </summary>
    public static async Task<bool> RefreshAsync(WebApp app, CoreWebView2 core)
    {
        if (app.CustomIcon) return false;
        var have = File.Exists(AppPaths.Icon(app.Id)) ? app.IconSize : 0;
        if (have >= GoodEnough) return false;

        var url = app.Url;
        var agent = core.Settings.UserAgent;
        var onSite = IconSources.SameSite(core.Source, url); // not on a sign-in page elsewhere
        Picture? best = null;
        void Consider(Picture? picture)
        {
            if (picture is not null && picture.Size > (best?.Size ?? 0)) best = picture;
        }

        if (onSite)
        {
            var (candidates, manifest) = IconSources.FromPage(await core.ExecuteScriptAsync(PageScript));
            if (manifest != null && await DownloadAsync(manifest, agent) is { } json)
                candidates.AddRange(IconSources.FromManifest(System.Text.Encoding.UTF8.GetString(json), manifest));
            foreach (var candidate in IconSources.Rank(candidates).Take(5))
            {
                Consider(await FetchAsync(candidate.Url, agent));
                if (best?.Size >= 128) break;
            }
        }
        if ((best?.Size ?? 0) < GoodEnough && IconSources.Google(url) is { } google)
            Consider(await FetchAsync(google, agent));
        if ((best?.Size ?? 0) < GoodEnough && onSite && !string.IsNullOrEmpty(core.FaviconUri))
        {
            using var favicon = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            if (favicon is { Size: > 0 }) Consider(await DecodeAsync(favicon));
        }

        // The user may have edited the site while we were downloading.
        if (best is null || best.Size <= have || app.CustomIcon || app.Url != url) return false;
        await StoreAsync(app, best);
        return true;
    }

    public static async Task<bool> SetCustomAsync(WebApp app, string file)
    {
        try
        {
            using var stream = new MemoryStream(await File.ReadAllBytesAsync(file)).AsRandomAccessStream();
            if (await DecodeAsync(stream) is not { } picture) return false;
            await StoreAsync(app, picture);
            app.CustomIcon = true;
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("custom icon", ex);
            return false;
        }
    }

    /// <summary>Forgets the stored icon so it is looked up again.</summary>
    public static void Reset(WebApp app)
    {
        app.CustomIcon = false;
        app.IconFull = false;
        app.IconSize = 0;
        try { File.Delete(AppPaths.Icon(app.Id)); }
        catch (IOException ex) { Log.Error("icon", ex); }
    }

    /// <summary>Changes whenever the drawn icon would.</summary>
    public static string Stamp(WebApp app)
    {
        var path = AppPaths.Icon(app.Id);
        return $"{app.Name}|{app.IconFull}|{(File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0)}";
    }

    public static FrameworkElement Create(WebApp app, double size)
    {
        var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.23) };
        var path = AppPaths.Icon(app.Id);
        if (File.Exists(path))
        {
            var source = Load(app, path, size);
            if (app.IconFull)
            {
                tile.Background = new ImageBrush { ImageSource = source, Stretch = Stretch.UniformToFill };
                return tile;
            }
            tile.Background = Ui.Brush(255, 245, 245, 247);
            var inner = app.IconSize >= 64 ? size * 0.82 : size * 0.68;
            tile.Child = new Image { Width = inner, Height = inner, Source = source };
            return tile;
        }

        var hue = app.Name.Sum(c => c) % 5;
        tile.Background = hue switch
        {
            0 => Ui.Brush(255, 10, 132, 255),
            1 => Ui.Brush(255, 48, 160, 90),
            2 => Ui.Brush(255, 191, 90, 242),
            3 => Ui.Brush(255, 230, 120, 20),
            _ => Ui.Brush(255, 220, 60, 80),
        };
        tile.Child = new TextBlock
        {
            Text = app.Name.Length == 0 ? "?" : app.Name[..1].ToUpperInvariant(),
            FontSize = size * 0.48,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return tile;
    }

    // Decoded for the magnified size (in DPI-aware units), so it stays sharp when it grows.
    private static BitmapImage Load(WebApp app, string path, double size)
    {
        var width = (int)Math.Ceiling(size * Dock.MaxScale);
        var key = $"{path}|{width}|{File.GetLastWriteTimeUtc(path).Ticks}";
        if (Cache.TryGetValue(key, out var cached)) return cached;
        var image = new BitmapImage { CreateOptions = BitmapCreateOptions.IgnoreImageCache };
        if (app.IconSize > width)
        {
            image.DecodePixelType = DecodePixelType.Logical;
            image.DecodePixelWidth = width;
        }
        image.UriSource = new Uri(path);
        return Cache[key] = image;
    }

    private static async Task<byte[]?> DownloadAsync(string url, string agent)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", agent);
            using var response = await Http.SendAsync(request);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsByteArrayAsync() : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    private static async Task<Picture?> FetchAsync(string url, string agent)
    {
        if (await DownloadAsync(url, agent) is not { Length: > 0 } bytes) return null;
        using var stream = new MemoryStream(bytes).AsRandomAccessStream();
        return await DecodeAsync(stream);
    }

    // Picks the biggest frame (.ico files hold several) and re-encodes it as PNG.
    private static async Task<Picture?> DecodeAsync(IRandomAccessStream stream)
    {
        try
        {
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var frame = await decoder.GetFrameAsync(0);
            for (uint i = 1; i < decoder.FrameCount; i++)
            {
                var other = await decoder.GetFrameAsync(i);
                if (other.PixelWidth > frame.PixelWidth) frame = other;
            }
            var side = Math.Max(frame.PixelWidth, frame.PixelHeight);
            if (side == 0) return null;
            var scale = Math.Min(1.0, Largest / (double)side);
            var width = (uint)Math.Max(1, Math.Round(frame.PixelWidth * scale));
            var height = (uint)Math.Max(1, Math.Round(frame.PixelHeight * scale));
            var data = await frame.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                new BitmapTransform
                {
                    ScaledWidth = width,
                    ScaledHeight = height,
                    InterpolationMode = BitmapInterpolationMode.Fant,
                },
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            var pixels = data.DetachPixelData();

            using var output = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                width, height, 96, 96, pixels);
            await encoder.FlushAsync();
            output.Seek(0);
            using var memory = new MemoryStream();
            await output.AsStreamForRead().CopyToAsync(memory);
            return new Picture(memory.ToArray(), (int)Math.Max(width, height), HasOwnBackground(pixels, width, height));
        }
        catch (Exception ex)
        {
            Log.Error("icon decode", ex);
            return null;
        }
    }

    // Opaque near all four corners means a square app icon, not a logo on transparency.
    private static bool HasOwnBackground(byte[] bgra, uint width, uint height)
    {
        if (width < 64 || width != height) return false;
        var inset = width / 16;
        bool Opaque(uint x, uint y) => bgra[(y * width + x) * 4 + 3] > 250;
        return Opaque(inset, inset) && Opaque(width - 1 - inset, inset)
               && Opaque(inset, height - 1 - inset) && Opaque(width - 1 - inset, height - 1 - inset);
    }

    private static async Task StoreAsync(WebApp app, Picture picture)
    {
        Directory.CreateDirectory(AppPaths.Icons);
        var path = AppPaths.Icon(app.Id);
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllBytesAsync(temp, picture.Png);
        File.Move(temp, path, overwrite: true);
        app.IconSize = picture.Size;
        app.IconFull = picture.Full;
    }
}

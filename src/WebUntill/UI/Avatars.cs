using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Ellipse = Microsoft.UI.Xaml.Shapes.Ellipse;

namespace WebUntill;

/// <summary>The user's round picture: drawn from the chosen file, or a colored initial when there is none.</summary>
public static class Avatars
{
    private const long MaxBytes = 25L * 1024 * 1024;

    // Same colors as the letter tiles of sites that have no icon.
    private static readonly (byte R, byte G, byte B)[] Hues =
    {
        (10, 132, 255), (48, 160, 90), (191, 90, 242), (230, 120, 20), (220, 60, 80),
    };

    /// <summary>Full path of the chosen picture, or null when there is none (or the file went missing).</summary>
    public static string? PathOf(Settings settings) =>
        settings.AvatarFile is { } file && File.Exists(AppPaths.Avatar(file)) ? AppPaths.Avatar(file) : null;

    public static FrameworkElement Create(Settings settings, double size)
    {
        var holder = new Grid { Width = size, Height = size };
        if (PathOf(settings) is { } path)
        {
            // Decoded a little larger than shown, not at the size of the photo.
            var image = new BitmapImage
            {
                DecodePixelType = DecodePixelType.Logical,
                DecodePixelWidth = (int)Math.Clamp(Math.Ceiling(size * 3), 64, 512),
                UriSource = new Uri(path),
            };
            // UniformToFill crops a wide or tall photo to the middle square.
            holder.Children.Add(new Ellipse
            {
                Width = size,
                Height = size,
                Fill = new ImageBrush { ImageSource = image, Stretch = Stretch.UniformToFill },
            });
            return holder;
        }

        var name = settings.DisplayName;
        var (r, g, b) = Hues[Profile.Hue(name)];
        holder.Children.Add(new Ellipse { Width = size, Height = size, Fill = Ui.Brush(255, r, g, b) });
        holder.Children.Add(new TextBlock
        {
            Text = Profile.Initial(name),
            FontSize = size * 0.46,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = Ui.Brush(255, 255, 255, 255),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        });
        return holder;
    }

    /// <summary>
    /// Checks that <paramref name="source"/> is a picture Windows can read, then keeps a copy under a new name
    /// (so the old picture is never shown from a cache). Returns the new file name, or null with <paramref name="problem"/> set.
    /// </summary>
    public static async Task<(string? Name, string? Problem)> ImportAsync(string source)
    {
        try
        {
            var info = new FileInfo(source);
            if (!info.Exists) return (null, "Không tìm thấy file ảnh.");
            if (!Profile.IsPicture(source)) return (null, "Chọn một file ảnh (PNG, JPG, BMP, WebP, GIF).");
            if (info.Length > MaxBytes) return (null, "Ảnh lớn quá (tối đa 25 MB).");

            using (var stream = File.OpenRead(source))
                await BitmapDecoder.CreateAsync(stream.AsRandomAccessStream());

            Directory.CreateDirectory(AppPaths.Avatars);
            var name = $"avatar-{Guid.NewGuid():N}{Path.GetExtension(source).ToLowerInvariant()}";
            File.Copy(source, AppPaths.Avatar(name));
            return (name, null);
        }
        catch (Exception ex)
        {
            Log.Error("avatar import", ex);
            return (null, "Không đọc được ảnh này. Thử file khác nhé.");
        }
    }

    /// <summary>Removes every stored picture except <paramref name="keep"/>.</summary>
    public static void Cleanup(string? keep)
    {
        try
        {
            if (!Directory.Exists(AppPaths.Avatars)) return;
            foreach (var file in Directory.EnumerateFiles(AppPaths.Avatars))
                if (!string.Equals(Path.GetFileName(file), keep, StringComparison.OrdinalIgnoreCase))
                    File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("avatar cleanup", ex);
        }
    }
}

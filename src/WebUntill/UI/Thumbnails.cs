using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace WebUntill;

/// <summary>Asks Windows for the picture of a file, a few at a time, and remembers the latest ones.</summary>
public static class Thumbnails
{
    private const int Remembered = 400;
    private static readonly SemaphoreSlim Gate = new(3);
    private static readonly Dictionary<string, BitmapImage> Cache = new();
    private static readonly Queue<string> Order = new();

    /// <summary>Null when the file has no picture of its own or the request was cancelled. Call on the UI thread.</summary>
    public static async Task<BitmapImage?> LoadAsync(FinderEntry entry, uint size, CancellationToken cancel)
    {
        var key = $"{entry.FullPath}|{entry.Modified.Ticks}|{size}";
        if (Cache.TryGetValue(key, out var cached)) return cached;
        try
        {
            await Gate.WaitAsync(cancel);
            try
            {
                if (Cache.TryGetValue(key, out cached)) return cached;
                var file = await StorageFile.GetFileFromPathAsync(entry.FullPath).AsTask(cancel);
                using var thumbnail = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, size,
                    ThumbnailOptions.UseCurrentScale).AsTask(cancel);
                if (thumbnail is null || thumbnail.Size == 0) return null;
                // Windows hands back a plain file-type icon when there is no real picture: ours looks better,
                // except for programs and shortcuts, where the icon is the information.
                if (thumbnail.Type != ThumbnailType.Image && entry.Extension is not (".exe" or ".lnk")) return null;
                var image = new BitmapImage();
                await image.SetSourceAsync(thumbnail);
                Cache[key] = image;
                Order.Enqueue(key);
                while (Order.Count > Remembered) Cache.Remove(Order.Dequeue());
                return image;
            }
            finally
            {
                Gate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception)
        {
            return null; // unreadable, moved away meanwhile, or a format Windows cannot draw: keep the plain icon
        }
    }
}

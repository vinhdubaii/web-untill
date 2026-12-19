using Windows.Storage;
using Windows.Storage.FileProperties;

namespace WebUntill;

/// <summary>Asks Windows for the picture of a file, a few at a time, and remembers the latest ones.</summary>
public static class Thumbnails
{
    public sealed record Picture(byte[] Bytes, string MimeType);

    private const int Remembered = 300;
    private static readonly SemaphoreSlim Gate = new(3);
    private static readonly Dictionary<string, Picture?> Cache = new();
    private static readonly Queue<string> Order = new();

    /// <summary>Null when the file has no picture of its own (the page then draws a plain icon).</summary>
    public static async Task<Picture?> LoadAsync(FinderEntry entry, uint size)
    {
        var key = $"{entry.FullPath}|{entry.Modified.Ticks}|{size}";
        lock (Cache)
            if (Cache.TryGetValue(key, out var cached)) return cached;

        Picture? picture = null;
        await Gate.WaitAsync();
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(entry.FullPath);
            using var thumbnail = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, size, ThumbnailOptions.UseCurrentScale);
            // Windows hands back a plain file-type icon when there is no real picture: ours looks better,
            // except for programs and shortcuts, where the icon is the information.
            if (thumbnail is { Size: > 0 }
                && (thumbnail.Type == ThumbnailType.Image || entry.Extension is ".exe" or ".lnk"))
            {
                using var source = thumbnail.AsStreamForRead();
                using var copy = new MemoryStream();
                await source.CopyToAsync(copy);
                picture = new Picture(copy.ToArray(), string.IsNullOrEmpty(thumbnail.ContentType) ? "image/png" : thumbnail.ContentType);
            }
        }
        catch (Exception)
        {
            // Unreadable, moved away meanwhile, or a format Windows cannot draw: the plain icon stays.
        }
        finally
        {
            Gate.Release();
        }

        lock (Cache)
        {
            Cache[key] = picture;
            Order.Enqueue(key);
            while (Order.Count > Remembered) Cache.Remove(Order.Dequeue());
        }
        return picture;
    }
}

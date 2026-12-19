using System.Text;

namespace WebUntill;

public enum ViewKind { None, Image, Video, Audio, Pdf, Text }

/// <summary>
/// Which files the viewer window can show inside web-untill, and how they are described to the browser.
/// The answer comes only from the file's extension (and, for unknown ones, a look at the first bytes),
/// never from anything the page says.
/// </summary>
public static class ViewKinds
{
    /// <summary>Text bigger than this is not loaded into a page.</summary>
    public const long MaxTextBytes = 5 * 1024 * 1024;

    private static readonly Dictionary<string, (ViewKind Kind, string Mime)> Known = BuildKnown();

    private static Dictionary<string, (ViewKind, string)> BuildKnown()
    {
        var map = new Dictionary<string, (ViewKind, string)>(StringComparer.OrdinalIgnoreCase);
        void Add(ViewKind kind, string mime, params string[] extensions)
        {
            foreach (var extension in extensions) map["." + extension] = (kind, mime);
        }
        Add(ViewKind.Image, "image/png", "png");
        Add(ViewKind.Image, "image/jpeg", "jpg", "jpeg", "jfif");
        Add(ViewKind.Image, "image/gif", "gif");
        Add(ViewKind.Image, "image/bmp", "bmp");
        Add(ViewKind.Image, "image/webp", "webp");
        Add(ViewKind.Image, "image/avif", "avif");
        Add(ViewKind.Image, "image/x-icon", "ico");
        Add(ViewKind.Image, "image/svg+xml", "svg"); // only ever shown as a picture, never as a page
        Add(ViewKind.Video, "video/mp4", "mp4", "m4v");
        Add(ViewKind.Video, "video/webm", "webm");
        Add(ViewKind.Video, "video/ogg", "ogv");
        Add(ViewKind.Video, "video/quicktime", "mov");
        Add(ViewKind.Video, "video/x-matroska", "mkv");
        Add(ViewKind.Audio, "audio/mpeg", "mp3");
        Add(ViewKind.Audio, "audio/wav", "wav");
        Add(ViewKind.Audio, "audio/flac", "flac");
        Add(ViewKind.Audio, "audio/mp4", "m4a");
        Add(ViewKind.Audio, "audio/ogg", "ogg", "oga", "opus");
        Add(ViewKind.Audio, "audio/aac", "aac");
        Add(ViewKind.Pdf, "application/pdf", "pdf");
        // Served as plain text, so a .html or .js file is shown as source and never runs.
        Add(ViewKind.Text, "text/plain; charset=utf-8",
            "txt", "md", "markdown", "log", "json", "jsonc", "xml", "csv", "tsv", "html", "htm", "css", "js", "mjs", "ts", "tsx", "jsx",
            "cs", "csproj", "sln", "py", "java", "kt", "c", "h", "cpp", "hpp", "go", "rs", "rb", "php", "swift", "sh", "bat", "cmd",
            "ps1", "yml", "yaml", "toml", "ini", "cfg", "conf", "env", "gitignore", "sql", "srt", "vtt", "tex", "rtf", "xaml", "svelte", "vue");
        return map;
    }

    /// <summary>The kind by extension alone; None for anything not listed (the caller may still sniff).</summary>
    public static ViewKind ByExtension(string extension) =>
        Known.TryGetValue(extension, out var found) ? found.Kind : ViewKind.None;

    public static string MimeOf(string extension, ViewKind kind) =>
        Known.TryGetValue(extension, out var found) && found.Kind == kind
            ? found.Mime
            : kind == ViewKind.Text ? "text/plain; charset=utf-8" : "application/octet-stream";

    /// <summary>Text files have no NUL bytes. A file with no known extension is shown as text when its first bytes look like it.</summary>
    public static bool LooksLikeText(ReadOnlySpan<byte> sample)
    {
        if (sample.Length == 0) return true;
        if (sample.StartsWith(new byte[] { 0xFF, 0xFE }) || sample.StartsWith(new byte[] { 0xFE, 0xFF })) return true; // UTF-16 with a mark
        foreach (var b in sample)
            if (b == 0) return false;
        return true;
    }

    /// <summary>Turns file bytes into UTF-8 for the page: honours a UTF-8 or UTF-16 byte order mark, else assumes UTF-8.</summary>
    public static byte[] ToUtf8(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.UTF8.GetBytes(Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2));
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.UTF8.GetBytes(Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2));
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return bytes[3..];
        // Invalid sequences become the replacement character rather than breaking the page.
        return Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes));
    }
}

/// <summary>One "Range: bytes=…" request, as a video player makes when it seeks.</summary>
public static class ByteRange
{
    /// <summary>
    /// The first and last byte to send. Null when there is no usable single range (send the whole file);
    /// <paramref name="unsatisfiable"/> when the range lies beyond the end (answer 416).
    /// </summary>
    public static (long Start, long End)? Parse(string? header, long length, out bool unsatisfiable)
    {
        unsatisfiable = false;
        if (string.IsNullOrWhiteSpace(header) || length <= 0) return null;
        header = header.Trim();
        if (!header.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return null;
        var spec = header[6..].Trim();
        if (spec.Contains(',')) return null; // several ranges: the whole file is a valid answer
        var dash = spec.IndexOf('-');
        if (dash < 0) return null;
        var first = spec[..dash].Trim();
        var last = spec[(dash + 1)..].Trim();

        long start, end;
        if (first.Length == 0)
        {
            // "-500": the last 500 bytes
            if (!long.TryParse(last, out var count) || count <= 0) return null;
            start = Math.Max(0, length - count);
            end = length - 1;
        }
        else
        {
            if (!long.TryParse(first, out start) || start < 0) return null;
            if (last.Length == 0) end = length - 1;
            else if (!long.TryParse(last, out end) || end < start) return null;
            if (start >= length)
            {
                unsatisfiable = true;
                return null;
            }
            end = Math.Min(end, length - 1);
        }
        return (start, end);
    }
}

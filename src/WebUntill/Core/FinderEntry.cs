namespace WebUntill;

/// <summary>One thing in a Finder window: a file, a folder or (in "Ứng dụng") a Launchpad site.</summary>
public sealed record FinderEntry
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public bool IsFolder { get; init; }
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    /// <summary>A cloud file that is not on this machine yet. Reading it would download it.</summary>
    public bool IsPlaceholder { get; init; }
    /// <summary>What to show instead of <see cref="Name"/>, e.g. a shortcut without ".lnk".</summary>
    public string Label { get; init; } = "";
    public WebApp? App { get; init; }

    public string Display => Label.Length > 0 ? Label : Name;
    public string Extension => IsFolder || App != null ? "" : Path.GetExtension(Name).ToLowerInvariant();
}

public enum SortKey { Name, Modified, Size, Kind }

public static class FileSorting
{
    /// <summary>Folders first, then by the chosen column. Ties are broken by name.</summary>
    public static List<FinderEntry> Sort(IEnumerable<FinderEntry> items, SortKey key, bool ascending)
    {
        var folders = new List<FinderEntry>();
        var files = new List<FinderEntry>();
        foreach (var item in items) (item.IsFolder ? folders : files).Add(item);
        Order(folders, key == SortKey.Size ? SortKey.Name : key, ascending);
        Order(files, key, ascending);
        folders.AddRange(files);
        return folders;
    }

    private static void Order(List<FinderEntry> list, SortKey key, bool ascending)
    {
        int ByName(FinderEntry a, FinderEntry b) => NaturalComparer.Instance.Compare(a.Display, b.Display);
        Comparison<FinderEntry> compare = key switch
        {
            SortKey.Modified => (a, b) => a.Modified.CompareTo(b.Modified),
            SortKey.Size => (a, b) => a.Size.CompareTo(b.Size),
            SortKey.Kind => (a, b) => string.Compare(FileKinds.Kind(a), FileKinds.Kind(b), StringComparison.CurrentCultureIgnoreCase),
            _ => ByName,
        };
        var sign = ascending ? 1 : -1;
        list.Sort((a, b) =>
        {
            var result = compare(a, b) * sign;
            return result != 0 ? result : ByName(a, b);
        });
    }
}

public static class FileKinds
{
    private static readonly Dictionary<string, string> Names = new()
    {
        [".jpg"] = "Ảnh JPEG", [".jpeg"] = "Ảnh JPEG", [".png"] = "Ảnh PNG", [".gif"] = "Ảnh GIF",
        [".bmp"] = "Ảnh BMP", [".webp"] = "Ảnh WebP", [".heic"] = "Ảnh HEIC", [".avif"] = "Ảnh AVIF",
        [".tif"] = "Ảnh TIFF", [".tiff"] = "Ảnh TIFF", [".svg"] = "Ảnh SVG", [".ico"] = "Biểu tượng",
        [".mp4"] = "Video MP4", [".mkv"] = "Video MKV", [".mov"] = "Video QuickTime", [".avi"] = "Video AVI",
        [".webm"] = "Video WebM", [".wmv"] = "Video WMV", [".m4v"] = "Video M4V",
        [".mp3"] = "Âm thanh MP3", [".wav"] = "Âm thanh WAV", [".flac"] = "Âm thanh FLAC", [".m4a"] = "Âm thanh M4A",
        [".ogg"] = "Âm thanh OGG", [".aac"] = "Âm thanh AAC",
        [".pdf"] = "Tài liệu PDF", [".doc"] = "Tài liệu Word", [".docx"] = "Tài liệu Word",
        [".xls"] = "Bảng tính Excel", [".xlsx"] = "Bảng tính Excel", [".csv"] = "Bảng tính CSV",
        [".ppt"] = "Bản trình bày PowerPoint", [".pptx"] = "Bản trình bày PowerPoint",
        [".txt"] = "Văn bản", [".md"] = "Văn bản Markdown", [".json"] = "Tệp JSON", [".xml"] = "Tệp XML",
        [".zip"] = "Tệp nén ZIP", [".rar"] = "Tệp nén RAR", [".7z"] = "Tệp nén 7-Zip",
        [".exe"] = "Ứng dụng", [".msi"] = "Trình cài đặt", [".lnk"] = "Lối tắt", [".url"] = "Lối tắt web",
        [".gdoc"] = "Google Docs", [".gsheet"] = "Google Sheets", [".gslides"] = "Google Slides",
    };

    private static readonly HashSet<string> Thumbnailed = new()
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".avif", ".tif", ".tiff", ".ico",
        ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".m4v",
        ".mp3", ".m4a", ".flac",
        ".pdf", ".docx", ".xlsx", ".pptx", ".doc", ".xls", ".ppt",
        ".exe", ".lnk",
    };

    public static string Kind(FinderEntry entry)
    {
        if (entry.App != null) return "Web";
        if (entry.IsFolder) return "Thư mục";
        var extension = entry.Extension;
        if (extension.Length == 0) return "Tệp";
        if (Names.TryGetValue(extension, out var name)) return name;
        return "Tệp " + extension.TrimStart('.').ToUpperInvariant();
    }

    /// <summary>Worth asking Windows for a real picture of the file (otherwise a plain file icon is drawn).</summary>
    public static bool WantsThumbnail(FinderEntry entry) =>
        !entry.IsFolder && !entry.IsPlaceholder && entry.App == null && Thumbnailed.Contains(entry.Extension);

    /// <summary>The short label on a generic file icon: "PDF", "DOCX".</summary>
    public static string Badge(FinderEntry entry)
    {
        var extension = entry.Extension.TrimStart('.');
        return extension.Length is > 0 and <= 5 ? extension.ToUpperInvariant() : "";
    }
}

public static class SizeFormat
{
    private static readonly string[] Units = { "byte", "KB", "MB", "GB", "TB" };

    /// <summary>"340 KB", "1,2 MB". Vietnamese decimal comma.</summary>
    public static string Format(long bytes)
    {
        if (bytes < 0) bytes = 0;
        if (bytes < 1024) return bytes + " byte";
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        var text = value < 10 ? value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                              : Math.Round(value).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        return text.Replace('.', ',') + " " + Units[unit];
    }
}

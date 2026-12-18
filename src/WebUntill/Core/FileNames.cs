namespace WebUntill;

/// <summary>Rules for the names the user types: rename and new folder.</summary>
public static class FileNames
{
    private static readonly char[] Forbidden = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };
    private static readonly string[] Reserved =
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>Null when Windows accepts the name, otherwise a message for the user.</summary>
    public static string? Validate(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Tên không được để trống.";
        if (name.Length > 255) return "Tên quá dài (tối đa 255 ký tự).";
        if (name.IndexOfAny(Forbidden) >= 0 || name.Any(char.IsControl))
            return "Tên không được chứa các ký tự \\ / : * ? \" < > |";
        if (name.EndsWith('.') || name.EndsWith(' ')) return "Tên không được kết thúc bằng dấu chấm hoặc khoảng trắng.";
        if (name.StartsWith(' ')) return "Tên không được bắt đầu bằng khoảng trắng.";
        var stem = name.Split('.')[0].TrimEnd(' ');
        if (Reserved.Contains(stem, StringComparer.OrdinalIgnoreCase)) return $"\"{stem}\" là tên dành riêng của Windows.";
        return null;
    }

    /// <summary>
    /// A name that is not taken yet: "Thư mục mới", then "Thư mục mới 2", "Thư mục mới 3"…
    /// The extension of a file stays at the end ("báo cáo 2.docx").
    /// </summary>
    public static string Unique(string name, Func<string, bool> exists, bool isFolder)
    {
        if (!exists(name)) return name;
        var extension = isFolder ? "" : Path.GetExtension(name);
        var stem = name[..^extension.Length];
        for (var n = 2; ; n++)
        {
            var candidate = $"{stem} {n}{extension}";
            if (!exists(candidate)) return candidate;
        }
    }

    /// <summary>How much of the name to select when renaming: the name without its extension.</summary>
    public static int StemLength(string name, bool isFolder)
    {
        if (isFolder) return name.Length;
        var dot = name.LastIndexOf('.');
        return dot > 0 ? dot : name.Length;
    }
}

/// <summary>Checks on paths before anything is copied or moved.</summary>
public static class PathRules
{
    private static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? "";
        return full.Length > root.Length ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> itself or lies somewhere below it.</summary>
    public static bool IsSameOrInside(string folder, string path)
    {
        var (parent, child) = (Normalize(folder), Normalize(path));
        if (string.Equals(parent, child, StringComparison.OrdinalIgnoreCase)) return true;
        var prefix = parent.EndsWith(Path.DirectorySeparatorChar) ? parent : parent + Path.DirectorySeparatorChar;
        return child.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    public static bool SameFolder(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>The folder that holds <paramref name="path"/>, or null for a drive root.</summary>
    public static string? Parent(string path) => Path.GetDirectoryName(Normalize(path));

    /// <summary>
    /// Null when the items may go to <paramref name="destination"/>; otherwise why not.
    /// A folder can never be copied or moved into itself or into something inside it.
    /// </summary>
    public static string? CheckTransfer(IEnumerable<FinderEntry> items, string destination)
    {
        foreach (var item in items)
            if (item.IsFolder && IsSameOrInside(item.FullPath, destination))
                return $"Không thể đưa thư mục \"{item.Name}\" vào chính nó hoặc vào thư mục con của nó.";
        return null;
    }
}

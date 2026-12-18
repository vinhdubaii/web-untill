namespace WebUntill;

/// <summary>What Copy or Cut put aside. Shared by all Finder windows; paste decides copy or move.</summary>
public static class FinderClipboard
{
    public static IReadOnlyList<string> Paths { get; private set; } = Array.Empty<string>();
    public static bool Cut { get; private set; }
    public static bool HasItems => Paths.Count > 0;

    public static void Set(IEnumerable<string> paths, bool cut)
    {
        Paths = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Cut = cut;
    }

    /// <summary>After a move the paths no longer exist; a copy can be pasted again.</summary>
    public static void Clear()
    {
        Paths = Array.Empty<string>();
        Cut = false;
    }
}

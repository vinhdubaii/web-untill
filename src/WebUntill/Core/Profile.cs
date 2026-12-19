using System.Text;

namespace WebUntill;

/// <summary>The user's name and picture in Settings and on the top bar. No UI types here so it can be tested anywhere.</summary>
public static class Profile
{
    public const int MaxNameLength = 40;
    /// <summary>How many colors the letter placeholder cycles through.</summary>
    public const int Hues = 5;

    private static readonly HashSet<string> Pictures =
        new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif", ".tif", ".tiff" };

    /// <summary>Single spaces, no ends, not too long. Null becomes empty.</summary>
    public static string Clean(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var clean = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return clean.Length > MaxNameLength ? clean[..MaxNameLength].TrimEnd() : clean;
    }

    /// <summary>First letter or digit in capitals, for a user who has no picture.</summary>
    public static string Initial(string name)
    {
        foreach (var rune in name.EnumerateRunes())
            if (Rune.IsLetterOrDigit(rune)) return rune.ToString().ToUpperInvariant();
        return "?";
    }

    public static int Hue(string name) => name.Length == 0 ? 0 : name.Sum(c => c) % Hues;

    /// <summary>A plain file name: no folder part on any system, nothing Windows would reject.</summary>
    public static bool IsSafeFileName(string name) =>
        name.Length is > 0 and <= 120 && name is not ("." or "..")
        && name.IndexOfAny(new[] { '/', '\\', ':' }) < 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    public static bool IsPicture(string path) => Pictures.Contains(Path.GetExtension(path));
}

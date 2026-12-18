using System.Text.Json;
using System.Text.RegularExpressions;

namespace WebUntill;

public sealed record GoogleDoc(string Id, string Url, string Title);

/// <summary>
/// Google Drive for desktop leaves .gdoc, .gsheet and .gslides files: tiny JSON files that name a document.
/// They are opened in a web window. The address is always built here from the document id,
/// so a file can never send the window somewhere other than docs.google.com.
/// </summary>
public static partial class GoogleShortcut
{
    private const int MaxBytes = 64 * 1024;
    public const string Host = "docs.google.com";

    [GeneratedRegex("^[A-Za-z0-9_-]{10,200}$")]
    private static partial Regex IdPattern();

    private static string? Section(string extension) => extension.ToLowerInvariant() switch
    {
        ".gdoc" => "document",
        ".gsheet" => "spreadsheets",
        ".gslides" => "presentation",
        _ => null,
    };

    public static bool IsShortcut(string extension) => Section(extension) != null;

    public static bool IsValidId(string? id) => id != null && IdPattern().IsMatch(id);

    /// <summary>Only https on docs.google.com, nothing else.</summary>
    public static bool IsAllowed(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.Equals(Host, StringComparison.OrdinalIgnoreCase)
        && uri.IsDefaultPort
        && string.IsNullOrEmpty(uri.UserInfo);

    public static string BuildUrl(string section, string id) => $"https://{Host}/{section}/d/{id}/edit";

    /// <summary>Reads the shortcut file. Null when it is not a usable Google shortcut.</summary>
    public static GoogleDoc? Parse(string fileName, string json)
    {
        var extension = Path.GetExtension(fileName);
        if (Section(extension) is not { } section || json.Length > MaxBytes) return null;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            var root = document.RootElement;

            string? id = null;
            if (root.TryGetProperty("doc_id", out var field) && field.ValueKind == JsonValueKind.String)
                id = field.GetString();
            if (!IsValidId(id) && root.TryGetProperty("url", out var link) && link.ValueKind == JsonValueKind.String)
                id = IdFromUrl(link.GetString());
            if (!IsValidId(id)) return null;

            var url = BuildUrl(section, id!);
            return IsAllowed(url) ? new GoogleDoc(id!, url, Path.GetFileNameWithoutExtension(fileName)) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Only the id is taken from a url, and only when it points at Google Docs.
    private static string? IdFromUrl(string? url)
    {
        if (url is null || !IsAllowedHostOnly(url, out var uri)) return null;
        var marker = uri.AbsolutePath.IndexOf("/d/", StringComparison.Ordinal);
        if (marker >= 0)
        {
            var rest = uri.AbsolutePath[(marker + 3)..];
            return rest.Split('/')[0];
        }
        foreach (var pair in uri.Query.TrimStart('?').Split('&'))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && parts[0] == "id") return Uri.UnescapeDataString(parts[1]);
        }
        return null;
    }

    private static bool IsAllowedHostOnly(string url, out Uri uri)
    {
        uri = null!;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed)) return false;
        if (parsed.Scheme != Uri.UriSchemeHttps || !parsed.Host.Equals(Host, StringComparison.OrdinalIgnoreCase))
            return false;
        uri = parsed;
        return true;
    }
}

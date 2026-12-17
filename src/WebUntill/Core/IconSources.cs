using System.Net;
using System.Text.Json;

namespace WebUntill;

/// <summary>Finds where a site keeps its large icons.</summary>
public static class IconSources
{
    public readonly record struct Candidate(string Url, int Size);

    /// <summary>Reads the object produced by the page script: { manifest, links: [{href, rel, sizes}] }.</summary>
    public static (List<Candidate> Icons, string? Manifest) FromPage(string json)
    {
        var icons = new List<Candidate>();
        string? manifest = null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (icons, null);
            manifest = Web(Text(root, "manifest"), null);
            if (root.TryGetProperty("links", out var links) && links.ValueKind == JsonValueKind.Array)
                foreach (var link in links.EnumerateArray())
                {
                    if (link.ValueKind != JsonValueKind.Object) continue;
                    var apple = Text(link, "rel").Contains("apple-touch", StringComparison.OrdinalIgnoreCase);
                    Add(icons, Web(Text(link, "href"), null), Text(link, "sizes"), apple ? 180 : 32);
                }
        }
        catch (JsonException)
        {
            // The page controls this text; a bad one just means no icons.
        }
        return (icons, manifest);
    }

    public static List<Candidate> FromManifest(string json, string manifestUrl)
    {
        var icons = new List<Candidate>();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("icons", out var list)
                || list.ValueKind != JsonValueKind.Array) return icons;
            foreach (var icon in list.EnumerateArray())
            {
                if (icon.ValueKind != JsonValueKind.Object || Text(icon, "purpose") == "monochrome") continue;
                Add(icons, Web(Text(icon, "src"), manifestUrl), Text(icon, "sizes"), 48);
            }
        }
        catch (JsonException)
        {
        }
        return icons;
    }

    /// <summary>Largest first, without duplicates.</summary>
    public static List<Candidate> Rank(IEnumerable<Candidate> icons) =>
        icons.OrderByDescending(c => c.Size).DistinctBy(c => c.Url).ToList();

    /// <summary>Google's unofficial favicon service; null for hosts it cannot know.</summary>
    public static string? Google(string siteUrl)
    {
        if (!Uri.TryCreate(siteUrl, UriKind.Absolute, out var uri)) return null;
        var host = uri.Host;
        if (!host.Contains('.') || IPAddress.TryParse(host.Trim('[', ']'), out _)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)) return null;
        return $"https://www.google.com/s2/favicons?domain={Uri.EscapeDataString(host)}&sz=128";
    }

    /// <summary>True when both addresses are on the same host, ignoring "www.".</summary>
    public static bool SameSite(string a, string b)
    {
        static string? Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u)
            ? u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host
            : null;
        var x = Host(a);
        return x != null && string.Equals(x, Host(b), StringComparison.OrdinalIgnoreCase);
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static string? Web(string url, string? baseUrl)
    {
        if (url.Length == 0) return null;
        Uri? uri;
        var ok = baseUrl is null
            ? Uri.TryCreate(url, UriKind.Absolute, out uri)
            : Uri.TryCreate(new Uri(baseUrl), url, out uri);
        return ok && (uri!.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? uri.AbsoluteUri : null;
    }

    private static void Add(List<Candidate> icons, string? url, string sizes, int fallback)
    {
        // SVG cannot be decoded by the Windows imaging codecs used here.
        if (url is null || new Uri(url).AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) return;
        var size = sizes.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s.Split('x', 'X')[0], out var n) ? n : 0)
            .DefaultIfEmpty(0).Max();
        icons.Add(new Candidate(url, size > 0 ? size : fallback));
    }
}

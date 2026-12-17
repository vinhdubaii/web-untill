namespace WebUntill;

public static class UrlInput
{
    /// <summary>Turns what the user typed into an http(s) address, or null if it is not one.</summary>
    public static string? Normalize(string? input)
    {
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text) || text.Any(char.IsWhiteSpace)) return null;
        if (!text.Contains("://"))
        {
            var local = text.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)
                        || text.StartsWith("127.0.0.1");
            text = (local ? "http://" : "https://") + text;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        if (!uri.Host.Contains('.') && uri.Host != "localhost") return null;
        return uri.AbsoluteUri;
    }

    public static string DefaultName(string url)
    {
        var host = new Uri(url).Host;
        if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) host = host[4..];
        var first = host.Split('.')[0];
        return first.Length == 0 ? host : char.ToUpperInvariant(first[0]) + first[1..];
    }
}

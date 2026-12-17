using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace WebUntill;

/// <param name="Tag">Release tag, like 26.12.4.</param>
/// <param name="SetupUrl">The installer attached to the release.</param>
/// <param name="HashUrl">Its SHA-256, when the release has one.</param>
public sealed record ReleaseInfo(string Tag, string Notes, string PageUrl, string SetupName, string SetupUrl,
    long Size, string? HashUrl);

/// <summary>Finds a newer release on GitHub and runs its Inno Setup installer.</summary>
public static class Updater
{
    private const string Repo = "vinhdubaii/web-untill";
    /// <summary>The release this copy was built from; "dev" or 0.0.0 for local builds.</summary>
    public static string CurrentVersion { get; } =
        System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Updater).Assembly)
            ?.InformationalVersion ?? "dev";

    /// <summary>Local builds have no release number and must not offer to replace themselves.</summary>
    public static bool IsRelease => ReleaseVersion.Parse(CurrentVersion) is { Major: > 0 };

    // Declared after CurrentVersion: static fields are initialized in textual order.
    private static readonly HttpClient Http = Create();

    private static HttpClient Create()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        // A version string with odd characters must not break every update check.
        if (!http.DefaultRequestHeaders.UserAgent.TryParseAdd("web-untill/" + CurrentVersion))
            http.DefaultRequestHeaders.UserAgent.TryParseAdd("web-untill");
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return http;
    }

    /// <summary>The newest release when it is newer than this copy; null when up to date. Throws on network errors.</summary>
    public static async Task<ReleaseInfo?> CheckAsync(CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases/latest");
        using var response = await Http.SendAsync(request, cancel);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
        return Parse(json.RootElement, CurrentVersion);
    }

    /// <summary>Pure, so it can be tested: picks the installer out of a GitHub release.</summary>
    public static ReleaseInfo? Parse(JsonElement release, string current)
    {
        if (release.ValueKind != JsonValueKind.Object || Text(release, "tag_name") is not { } tag) return null;
        if (!ReleaseVersion.IsNewer(tag, current)) return null;
        if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) return null;
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;

        JsonElement? setup = null, hash = null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = Text(asset, "name") ?? "";
            if (name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase)) setup = asset;
            else if (name.EndsWith("-setup.exe.sha256", StringComparison.OrdinalIgnoreCase)) hash = asset;
        }
        if (setup is not { } file || Text(file, "browser_download_url") is not { } url
            || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;

        var size = file.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
        return new ReleaseInfo(tag, Text(release, "body") ?? "", Text(release, "html_url") ?? "",
            Text(file, "name") ?? "web-untill-setup.exe", url, size,
            hash is { } h ? Text(h, "browser_download_url") : null);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>Downloads the installer to a temporary folder and checks it against the release's SHA-256.</summary>
    public static async Task<string> DownloadAsync(ReleaseInfo release, IProgress<double>? progress,
        CancellationToken cancel = default)
    {
        var folder = Path.Combine(Path.GetTempPath(), "web-untill-update");
        Directory.CreateDirectory(folder);
        // Never trust a name from the network as a path.
        var path = Path.Combine(folder, Path.GetFileName(release.SetupName));

        using var response = await Http.GetAsync(release.SetupUrl, HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? release.Size;
        await using (var source = await response.Content.ReadAsStreamAsync(cancel))
        await using (var target = File.Create(path))
        {
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancel)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                done += read;
                if (total > 0) progress?.Report(Math.Min(1, (double)done / total));
            }
        }

        if (release.HashUrl is { } hashUrl)
        {
            var expected = (await Http.GetStringAsync(hashUrl, cancel)).Trim().Split(' ', '\t', '\r', '\n')[0];
            await using var file = File.OpenRead(path);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(file, cancel));
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
                throw new InvalidDataException("Bản tải về không khớp mã SHA-256 của bản phát hành.");
            }
        }
        return path;
    }

    /// <summary>
    /// Starts the installer; the caller must then quit. It closes what is left of this copy, upgrades in place
    /// (same folder, same per-user or all-users install) and starts the app again.
    /// </summary>
    public static void Install(string setupPath) => Process.Start(new ProcessStartInfo(setupPath,
        "/SILENT /SUPPRESSMSGBOXES /NOCANCEL /CLOSEAPPLICATIONS /RELAUNCH=1") { UseShellExecute = true });
}

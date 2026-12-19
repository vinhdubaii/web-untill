using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace WebUntill;

/// <summary>
/// The only way a page of ours (Settings, Finder) reaches C#. The page sends <c>{id, m, a}</c>; the answer
/// is <c>{id, ok, r}</c> or <c>{id, ok:false, e}</c>. Messages from any address other than our own host are dropped,
/// and a page can only call the methods registered here.
/// </summary>
public sealed class PageBridge
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly JsonElement NoArgs = JsonDocument.Parse("{}").RootElement.Clone();

    private readonly string _host;
    private readonly Dictionary<string, Func<JsonElement, Task<object?>>> _methods = new();
    private CoreWebView2? _core;

    public PageBridge(string host) => _host = host;

    public void On(string method, Func<JsonElement, object?> run) =>
        _methods[method] = args => Task.FromResult(run(args));

    public void OnAsync(string method, Func<JsonElement, Task<object?>> run) => _methods[method] = run;

    public void Attach(CoreWebView2 core)
    {
        _core = core;
        core.WebMessageReceived += OnMessage;
    }

    public void Detach()
    {
        if (_core is { } core) core.WebMessageReceived -= OnMessage;
        _core = null;
    }

    /// <summary>Tells the page something happened: it receives <c>{ev, d}</c>.</summary>
    public void Push(string name, object? data = null) => Post(new { ev = name, d = data });

    private async void OnMessage(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var source)
            || source.Scheme != Uri.UriSchemeHttps
            || !string.Equals(source.Host, _host, StringComparison.OrdinalIgnoreCase)) return;

        int id = 0;
        try
        {
            using var document = JsonDocument.Parse(e.WebMessageAsJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("id", out var idElement) || !idElement.TryGetInt32(out id)
                || !root.TryGetProperty("m", out var methodElement) || methodElement.GetString() is not { } method) return;
            var args = root.TryGetProperty("a", out var a) && a.ValueKind == JsonValueKind.Object ? a.Clone() : NoArgs;

            if (!_methods.TryGetValue(method, out var run))
            {
                Post(new { id, ok = false, e = "unknown method" });
                return;
            }
            var result = await run(args);
            Post(new { id, ok = true, r = result });
        }
        catch (Exception ex)
        {
            Log.Error("page bridge", ex);
            if (id != 0) Post(new { id, ok = false, e = "failed" });
        }
    }

    private void Post(object message)
    {
        try
        {
            _core?.PostWebMessageAsJson(JsonSerializer.Serialize(message, Json));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
        {
            // The window closed while the answer was on its way.
        }
    }
}

using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Windows.Storage.Streams;

namespace WebUntill;

/// <summary>
/// A window whose inside is one of our own HTML pages (the Web folder next to the exe) in a WebView2.
/// The pages talk to C# only through <see cref="Bridge"/>. The traffic lights stay XAML, laid over the
/// top-left corner of the page, and the page asks for a window move through the "window.drag" call.
/// </summary>
public abstract class HtmlWindow : DesktopWindow
{
    /// <summary>The address our pages are served from. Nothing else may be shown or send messages.</summary>
    public const string Host = "app.webuntill.local";
    protected const double BarHeight = 52;

    /// <summary>What an answer to a resource request is made of.</summary>
    /// <param name="Headers">Extra response headers, each line ending in \r\n.</param>
    protected sealed record Resource(Stream Content, string MimeType, int Status = 200, string Headers = "");

    private readonly WebView2 _view = new();
    private readonly string _page;
    private readonly List<string> _resourceHosts = new();
    private readonly Dictionary<string, Func<Uri, string?, Task<Resource?>>> _resources = new(StringComparer.OrdinalIgnoreCase);
    private bool _closed;

    protected PageBridge Bridge { get; } = new(Host);
    protected CoreWebView2? Core => _closed ? null : _view.CoreWebView2;
    protected bool IsClosed => _closed;

    /// <param name="page">Path of the start page inside the Web folder, for example "settings/index.html".</param>
    protected HtmlWindow(IShell shell, int number, string page) : base(shell, number)
    {
        _page = page;
        _view.Opacity = 0; // shown once the page has loaded, so there is no white flash

        var lights = CreateTrafficLights(new Thickness(16, 0, 12, 0));
        var lightsHost = new Grid
        {
            Height = BarHeight,
            Width = 76,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        lightsHost.Children.Add(lights);

        var root = new Grid();
        root.Children.Add(_view);
        root.Children.Add(lightsHost);
        Chrome.Background = Ui.Brush(255, 30, 30, 33);
        Chrome.Child = root;
        AddResizeGrips(0);

        Bridge.On("window.drag", _ => { BeginPointerDrag(); return null; });
        Bridge.On("window.zoom", _ => { Shell.ToggleZoom(this); return null; });
        Bridge.On("window.close", _ => { Shell.Close(this); return null; });
    }

    /// <summary>Answers requests for <c>https://{host}/…</c> from code: pictures that are not in the Web folder.</summary>
    protected void Serve(string host, Func<Uri, Task<Resource?>> answer) => ServeRanged(host, (uri, _) => answer(uri));

    /// <summary>Like <see cref="Serve"/>, and also hands over the Range header, which a video player sends when it seeks.</summary>
    protected void ServeRanged(string host, Func<Uri, string?, Task<Resource?>> answer)
    {
        _resources[host] = answer;
        _resourceHosts.Add(host);
    }

    public async Task StartAsync()
    {
        try
        {
            await _view.EnsureCoreWebView2Async();
            if (_closed)
            {
                WebViews.Teardown(_view); // closed while it was still starting: the browser exists now
                return;
            }
            var core = _view.CoreWebView2 ?? throw new InvalidOperationException("WebView2 did not start");

            var settings = core.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
#if !DEBUG
            settings.AreDevToolsEnabled = false;
#endif

            core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(AppContext.BaseDirectory, "Web"),
                CoreWebView2HostResourceAccessKind.Deny);
            foreach (var host in _resourceHosts)
                core.AddWebResourceRequestedFilter($"https://{host}/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnResourceRequested;

            // Our pages never leave their own address; a link out opens in the real browser.
            core.NavigationStarting += (_, e) =>
            {
                if (!IsOurs(e.Uri)) e.Cancel = true;
            };
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                OpenExternal(e.Uri);
            };
            core.NavigationCompleted += (_, _) => _view.Opacity = 1;
            core.ProcessFailed += (_, e) =>
            {
                Log.Write($"page process failed: {e.ProcessFailedKind}");
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) core.Reload();
            };
            Bridge.Attach(core);
            core.Navigate($"https://{Host}/{_page}");
        }
        catch (Exception ex)
        {
            Log.Error("html window start", ex);
            if (_closed) return;
            _view.Visibility = Visibility.Collapsed;
            var message = new TextBlock
            {
                Text = "Không mở được WebView2. Hãy kiểm tra WebView2 Runtime đã được cài.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(24, 60, 24, 24),
            };
            ((Grid)Chrome.Child).Children.Add(message);
        }
    }

    private static bool IsOurs(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && string.Equals(u.Host, Host, StringComparison.OrdinalIgnoreCase);

    private static async void OpenExternal(string uri)
    {
        try
        {
            if (Uri.TryCreate(uri, UriKind.Absolute, out var address) && address.Scheme is "http" or "https")
                await Windows.System.Launcher.LaunchUriAsync(address);
        }
        catch (Exception ex)
        {
            Log.Error("open link", ex);
        }
    }

    private async void OnResourceRequested(CoreWebView2 sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri)
            || !_resources.TryGetValue(uri.Host, out var answer)) return;
        var deferral = e.GetDeferral();
        try
        {
            var headers = e.Request.Headers;
            var resource = await answer(uri, headers.Contains("Range") ? headers.GetHeader("Range") : null);
            if (resource is null || _closed)
            {
                e.Response = sender.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
                return;
            }
            var reason = resource.Status switch { 206 => "Partial Content", 416 => "Range Not Satisfiable", _ => "OK" };
            e.Response = sender.Environment.CreateWebResourceResponse(
                resource.Content.AsRandomAccessStream(), resource.Status, reason,
                $"Content-Type: {resource.MimeType}\r\nX-Content-Type-Options: nosniff\r\n{resource.Headers}");
        }
        catch (Exception ex)
        {
            Log.Error("page resource", ex);
            try { e.Response = sender.Environment.CreateWebResourceResponse(null, 500, "Error", ""); }
            catch (Exception) { /* the window went away */ }
        }
        finally
        {
            deferral.Complete();
        }
    }

    public override void FocusContent() => _view.Focus(FocusState.Programmatic);

    public override async Task SuspendAsync()
    {
        try
        {
            if (Core is not { } core || core.IsSuspended) return;
            await core.TrySuspendAsync();
        }
        catch (Exception ex)
        {
            Log.Error("suspend", ex);
        }
    }

    public override void Resume()
    {
        if (Core is { IsSuspended: true } core) core.Resume();
    }

    // One picture of the page serves both the Stage strip and Magic Lamp.
    public override async Task CaptureAsync(bool fullSize = false)
    {
        Snapshot = null;
        if (Core is not { } core) return;
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            var format = fullSize ? CoreWebView2CapturePreviewImageFormat.Png : CoreWebView2CapturePreviewImageFormat.Jpeg;
            var capture = core.CapturePreviewAsync(format, stream).AsTask();
            if (await Task.WhenAny(capture, Task.Delay(800)) != capture) return;
            await capture;

            var thumbnail = new BitmapImage { DecodePixelWidth = 360 };
            stream.Seek(0);
            await thumbnail.SetSourceAsync(stream);
            Thumbnail = thumbnail;
            if (!fullSize) return;

            var page = new byte[stream.Size];
            stream.Seek(0);
            await stream.ReadAsync(page.AsBuffer(), (uint)page.Length, InputStreamOptions.None);
            Snapshot = new WindowSnapshot(Array.Empty<byte>(), 0, 0, 0, page);
        }
        catch (Exception ex)
        {
            Log.Error("page capture", ex);
        }
    }

    public override void Shutdown()
    {
        if (_closed) return;
        _closed = true;
        Bridge.Detach();
        ResetMotion();
        Snapshot = null;
        WebViews.Teardown(_view);
    }
}

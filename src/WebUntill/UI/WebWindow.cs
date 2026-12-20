using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace WebUntill;

/// <summary>One macOS-like window hosting a WebView2, positioned on the desktop canvas.</summary>
public sealed partial class WebWindow : DesktopWindow
{
    private const double TitleHeight = 36;

    private readonly WebView2 _view = new();
    private readonly Grid _titleBar;
    private readonly RowDefinition _titleRow = new() { Height = new GridLength(TitleHeight) };
    private readonly TextBlock _title;
    private readonly Button _back;
    private bool _closed;
    private bool _contentFullScreen;
    private bool _iconBusy;
    private int _iconAttempts;

    public WebApp Web { get; }
    public bool IsPopup { get; }
    public override bool IsContentFullScreen => _contentFullScreen;
    public override string Title => _title.Text;
    public override string DockKey => "app:" + Web.Id;
    public override string IconStamp => Icons.Stamp(Web);
    public override bool KeepAwake => Web.KeepAwake;
    public CoreWebView2? Core => _closed ? null : _view.CoreWebView2;

    public WebWindow(IShell shell, WebApp web, int number, bool isPopup) : base(shell, number)
    {
        Web = web;
        IsPopup = isPopup;

        var lights = CreateTrafficLights(new Thickness(12, 0, 12, 0));

        _title = new TextBlock
        {
            Text = web.Name,
            FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0) };
        _back = Tool("\uE72B", "Quay lại", () => { if (Core is { CanGoBack: true } c) c.GoBack(); });
        _back.IsEnabled = false;
        tools.Children.Add(_back);
        tools.Children.Add(Tool("\uE72C", "Tải lại", () => Core?.Reload()));
        tools.Children.Add(Tool("\uE80F", "Về trang chính", () => Core?.Navigate(web.Url)));

        _titleBar = new Grid { Background = Ui.Brush(255, 44, 44, 46) };
        _titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _titleBar.ColumnDefinitions.Add(new ColumnDefinition());
        _titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _titleBar.Children.Add(lights);
        _titleBar.Children.Add(_title);
        _titleBar.Children.Add(tools);
        Grid.SetColumn(_title, 1);
        Grid.SetColumn(tools, 2);
        MakeDraggable(_titleBar, Drag.Move);
        _titleBar.DoubleTapped += (_, _) => Shell.ToggleZoom(this);
        _titleBar.RightTapped += (_, e) => ShowTitleMenu(e);

        var body = new Grid();
        body.RowDefinitions.Add(_titleRow);
        body.RowDefinitions.Add(new RowDefinition());
        body.Children.Add(_titleBar);
        body.Children.Add(_view);
        Grid.SetRow(_view, 1);

        Chrome.Child = body;
        Chrome.Background = Ui.Brush(255, 30, 30, 30);
        AddResizeGrips(TitleHeight);
    }

    public async Task StartAsync(string? url)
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
            Hook(core);
            if (url != null) core.Navigate(url);
        }
        catch (Exception ex)
        {
            Log.Error("webview start", ex);
            if (_closed) return;
            _view.Visibility = Visibility.Collapsed;
            var message = new TextBlock
            {
                Text = "Không mở được WebView2. Hãy kiểm tra WebView2 Runtime đã được cài.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(24),
            };
            var body = (Grid)Chrome.Child;
            body.Children.Add(message);
            Grid.SetRow(message, 1);
        }
    }

    private void Hook(CoreWebView2 core)
    {
        core.DocumentTitleChanged += (_, _) =>
            _title.Text = string.IsNullOrWhiteSpace(core.DocumentTitle) ? Web.Name : core.DocumentTitle;
        core.HistoryChanged += (_, _) => _back.IsEnabled = core.CanGoBack;
        core.WindowCloseRequested += (_, _) => Shell.Close(this);
        core.ContainsFullScreenElementChanged += (_, _) =>
            Shell.SetContentFullScreen(this, core.ContainsFullScreenElement);
        core.NavigationCompleted += (_, _) => UpdateIcon(core);
        core.FaviconChanged += (_, _) => UpdateIcon(core);
        core.ProcessFailed += (_, e) =>
        {
            Log.Write($"web process failed: {e.ProcessFailedKind}");
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) core.Reload();
        };
        core.NewWindowRequested += OnNewWindow;
    }

    // Popups get one of our windows so sign-in flows keep their window.opener link.
    private async void OnNewWindow(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        var deferral = e.GetDeferral();
        try
        {
            var popup = await Shell.OpenPopupAsync(this);
            if (popup?.Core is { } core) e.NewWindow = core;
            e.Handled = true;
        }
        catch (Exception ex)
        {
            Log.Error("new window", ex);
        }
        finally
        {
            deferral.Complete();
        }
    }

    private async void UpdateIcon(CoreWebView2 core)
    {
        // A few tries per window: a site may only declare its icon after signing in.
        if (_closed || IsPopup || Web.Transient || _iconBusy || _iconAttempts >= 3) return;
        _iconBusy = true;
        try
        {
            _iconAttempts++;
            if (await Icons.RefreshAsync(Web, core)) Shell.IconChanged();
        }
        catch (Exception ex)
        {
            Log.Error("icon", ex);
        }
        finally
        {
            _iconBusy = false;
        }
    }

    public void RefreshIcon()
    {
        _iconAttempts = 0;
        if (Core is { } core) UpdateIcon(core);
    }

    public override async Task CaptureAsync(bool fullSize = false)
    {
        Snapshot = null;
        if (Core is not { } core) return;
        try
        {
            var stream = new InMemoryRandomAccessStream();
            // PNG keeps small text sharp in Magic Lamp; a thumbnail alone is fine with the faster JPEG.
            var format = fullSize
                ? CoreWebView2CapturePreviewImageFormat.Png
                : CoreWebView2CapturePreviewImageFormat.Jpeg;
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
            var title = new RenderTargetBitmap();
            await title.RenderAsync(_titleBar);
            var pixels = await title.GetPixelsAsync();
            Snapshot = new WindowSnapshot(pixels.ToArray(), title.PixelWidth, title.PixelHeight,
                _titleRow.Height.Value, page);
        }
        catch (Exception ex)
        {
            Log.Error("capture", ex);
        }
    }

    public override async Task SuspendAsync()
    {
        try
        {
            if (Core is not { } core || core.IsSuspended || core.IsDocumentPlayingAudio) return;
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

    public override void FocusContent() => _view.Focus(FocusState.Programmatic);

    // ---- commands for the menu bar ----

    public bool CanGoBack => Core is { CanGoBack: true };
    public bool CanGoForward => Core is { CanGoForward: true };

    public void GoBack()
    {
        if (Core is { CanGoBack: true } core) core.GoBack();
    }

    public void GoForward()
    {
        if (Core is { CanGoForward: true } core) core.GoForward();
    }

    public void Reload() => Core?.Reload();

    public void GoHome() => Core?.Navigate(Web.Url);

    public void CopyAddress()
    {
        if (Core is not { } core) return;
        try
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText(core.Source);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
        }
        catch (Exception ex)
        {
            Log.Error("copy address", ex); // another program may be holding the clipboard
        }
    }

    public async void OpenInBrowser()
    {
        try
        {
            if (Core is { } core && Uri.TryCreate(core.Source, UriKind.Absolute, out var address)
                && address.Scheme is "http" or "https")
                await Windows.System.Launcher.LaunchUriAsync(address);
        }
        catch (Exception ex)
        {
            Log.Error("open in browser", ex);
        }
    }

    /// <summary>Presses Ctrl plus <paramref name="key"/> inside the page, for Cut, Copy, Paste and so on.</summary>
    public async void PressControl(ushort key)
    {
        FocusContent();
        await Task.Delay(90); // the page needs a moment to take the keyboard back from the menu
        if (!_closed) KeyInput.Chord(KeyInput.Control, key);
    }

    public override FrameworkElement CreateIcon(double size) => Icons.Create(Web, size);

    public override void SetFocused(bool focused)
    {
        base.SetFocused(focused);
        _title.Opacity = focused ? 1 : 0.55;
    }

    public override bool SaveBounds(Settings settings)
    {
        if (IsPopup || Web.Transient) return false;
        Web.LastBounds = Bounds;
        return true;
    }

    public void SetContentFullScreen(bool on)
    {
        _contentFullScreen = on;
        _titleRow.Height = new GridLength(on ? 0 : TitleHeight);
        _titleBar.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        SetFrameless(on);
    }

    public override void Shutdown()
    {
        if (_closed) return;
        _closed = true;
        ResetMotion();
        Snapshot = null;
        WebViews.Teardown(_view);
        if (Chrome.Child is Grid body) body.Children.Remove(_view);
    }

    private static Button Tool(string glyph, string tip, Action run)
    {
        var button = Ui.Plain(new FontIcon { Glyph = glyph, FontSize = 12 }, hover: Ui.Brush(40, 255, 255, 255));
        button.Width = button.Height = 28;
        ToolTipService.SetToolTip(button, tip);
        button.Click += (_, _) => run();
        return button;
    }

    private void ShowTitleMenu(RightTappedRoutedEventArgs e)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Ui.Item("Tách thành nhóm riêng", () => Shell.Detach(this), Shell.CanDetach(this)));
        if (Shell.SpaceCount > 1)
        {
            var move = new MenuFlyoutSubItem { Text = "Chuyển sang Desktop" };
            var here = Shell.SpaceOf(this);
            for (var i = 0; i < Shell.SpaceCount; i++)
            {
                var target = i;
                move.Items.Add(Ui.Item($"Desktop {i + 1}", () => Shell.MoveToSpace(this, target), target != here));
            }
            menu.Items.Add(move);
        }
        menu.Items.Add(Ui.Item("Thu nhỏ", () => Shell.Minimize(this)));
        menu.Items.Add(Ui.Item("Đóng", () => Shell.Close(this)));
        menu.ShowAt(_titleBar, e.GetPosition(_titleBar));
        e.Handled = true;
    }
}

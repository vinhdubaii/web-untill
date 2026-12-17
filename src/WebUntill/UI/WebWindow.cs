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
public sealed partial class WebWindow : Grid
{
    private const double TitleHeight = 36;

    [Flags]
    private enum Drag { Move = 0, Left = 1, Right = 2, Bottom = 4 }

    private sealed partial class Grip : Grid
    {
        public Grip(InputSystemCursorShape cursor)
        {
            ProtectedCursor = InputSystemCursor.Create(cursor);
            Background = Ui.Clear;
        }
    }

    private readonly IShell _shell;
    private readonly WebView2 _view = new();
    private readonly Border _frame;
    private readonly Grid _titleBar;
    private readonly RowDefinition _titleRow = new() { Height = new GridLength(TitleHeight) };
    private readonly TextBlock _title;
    private readonly Button _back;
    private readonly List<Grip> _grips = new();
    private readonly Jelly _jelly;
    private bool _closed;
    private bool _iconBusy;
    private int _iconAttempts;

    public int Number { get; }
    public WebApp Web { get; }
    public bool IsPopup { get; }
    public Bounds Bounds { get; set; } = new(0, 0, 900, 600);
    public bool IsZoomed { get; set; }
    public bool IsContentFullScreen { get; private set; }
    public DateTime? HiddenSince { get; set; }
    public BitmapImage? Thumbnail { get; private set; }
    /// <summary>Full-size picture for Magic Lamp, kept only while minimized.</summary>
    public WindowSnapshot? Snapshot { get; set; }
    public bool IsClosing { get; set; }
    /// <summary>Animations move the window through this transform, never through its layout.</summary>
    public CompositeTransform Motion { get; } = new();
    public string Title => _title.Text;
    public CoreWebView2? Core => _closed ? null : _view.CoreWebView2;

    public WebWindow(IShell shell, WebApp web, int number, bool isPopup)
    {
        _shell = shell;
        Web = web;
        Number = number;
        IsPopup = isPopup;
        Visibility = Visibility.Collapsed;
        RenderTransform = Motion;
        _jelly = new Jelly(Motion);

        var lights = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(12, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        lights.Children.Add(Light(Ui.Brush(255, 255, 95, 87), "Đóng", () => shell.Close(this)));
        lights.Children.Add(Light(Ui.Brush(255, 254, 188, 46), "Thu nhỏ xuống Dock", () => shell.Minimize(this)));
        lights.Children.Add(Light(Ui.Brush(255, 40, 200, 64), "Phóng to / thu lại", () => shell.ToggleZoom(this)));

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
        _titleBar.DoubleTapped += (_, _) => shell.ToggleZoom(this);
        _titleBar.RightTapped += (_, e) => ShowTitleMenu(e);

        var body = new Grid();
        body.RowDefinitions.Add(_titleRow);
        body.RowDefinitions.Add(new RowDefinition());
        body.Children.Add(_titleBar);
        body.Children.Add(_view);
        Grid.SetRow(_view, 1);

        _frame = new Border
        {
            Child = body,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Background = Ui.Brush(255, 30, 30, 30),
        };
        Children.Add(_frame);

        AddGrip(Drag.Left, InputSystemCursorShape.SizeWestEast,
            HorizontalAlignment.Left, VerticalAlignment.Stretch, 6, double.NaN, new(0, TitleHeight, 0, 12));
        AddGrip(Drag.Right, InputSystemCursorShape.SizeWestEast,
            HorizontalAlignment.Right, VerticalAlignment.Stretch, 6, double.NaN, new(0, TitleHeight, 0, 12));
        AddGrip(Drag.Bottom, InputSystemCursorShape.SizeNorthSouth,
            HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 6, new(12, 0, 12, 0));
        AddGrip(Drag.Left | Drag.Bottom, InputSystemCursorShape.SizeNortheastSouthwest,
            HorizontalAlignment.Left, VerticalAlignment.Bottom, 12, 12, new(0));
        AddGrip(Drag.Right | Drag.Bottom, InputSystemCursorShape.SizeNorthwestSoutheast,
            HorizontalAlignment.Right, VerticalAlignment.Bottom, 12, 12, new(0));

        // Clicking anywhere, including inside the page, brings the window forward.
        AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => shell.Focus(this)), true);
        GotFocus += (_, _) => shell.Focus(this);
    }

    public async Task StartAsync(string? url)
    {
        try
        {
            await _view.EnsureCoreWebView2Async();
            if (_closed) return;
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
            var body = (Grid)_frame.Child;
            body.Children.Add(message);
            Grid.SetRow(message, 1);
        }
    }

    private void Hook(CoreWebView2 core)
    {
        core.DocumentTitleChanged += (_, _) =>
            _title.Text = string.IsNullOrWhiteSpace(core.DocumentTitle) ? Web.Name : core.DocumentTitle;
        core.HistoryChanged += (_, _) => _back.IsEnabled = core.CanGoBack;
        core.WindowCloseRequested += (_, _) => _shell.Close(this);
        core.ContainsFullScreenElementChanged += (_, _) =>
            _shell.SetContentFullScreen(this, core.ContainsFullScreenElement);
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
            var popup = await _shell.OpenPopupAsync(this);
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
        if (_closed || IsPopup || _iconBusy || _iconAttempts >= 3) return;
        _iconBusy = true;
        try
        {
            _iconAttempts++;
            if (await Icons.RefreshAsync(Web, core)) _shell.IconChanged();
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

    /// <summary>Stops any motion and puts the window back where its layout says.</summary>
    public void ResetMotion()
    {
        Animator.Cancel(this);
        _jelly.Stop();
        Motion.ScaleX = Motion.ScaleY = 1;
        Motion.TranslateX = Motion.TranslateY = 0;
        Opacity = 1;
    }

    /// <summary>Pictures for the Stage strip and Dock. Call while the window is still visible.</summary>
    public async Task CaptureAsync(bool fullSize = false)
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

    public async Task SuspendAsync()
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

    public void Resume()
    {
        if (Core is { IsSuspended: true } core) core.Resume();
    }

    public void FocusPage() => _view.Focus(FocusState.Programmatic);

    public void SetFocused(bool focused)
    {
        _frame.BorderBrush = focused ? Ui.Brush(120, 255, 255, 255) : Ui.Brush(50, 255, 255, 255);
        _title.Opacity = focused ? 1 : 0.55;
    }

    public void SetContentFullScreen(bool on)
    {
        IsContentFullScreen = on;
        _titleRow.Height = new GridLength(on ? 0 : TitleHeight);
        _titleBar.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        _frame.CornerRadius = new CornerRadius(on ? 0 : 10);
        _frame.BorderThickness = new Thickness(on ? 0 : 1);
        foreach (var grip in _grips) grip.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
    }

    public void Shutdown()
    {
        if (_closed) return;
        _closed = true;
        ResetMotion();
        Snapshot = null;
        _view.Close();
    }

    private static Button Light(Microsoft.UI.Xaml.Media.Brush color, string tip, Action run)
    {
        var button = Ui.Plain("", color);
        button.Width = button.Height = 13;
        button.CornerRadius = new CornerRadius(7);
        ToolTipService.SetToolTip(button, tip);
        button.Click += (_, _) => run();
        return button;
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
        menu.Items.Add(Ui.Item("Tách thành nhóm riêng", () => _shell.Detach(this), _shell.CanDetach(this)));
        menu.Items.Add(Ui.Item("Thu nhỏ", () => _shell.Minimize(this)));
        menu.Items.Add(Ui.Item("Đóng", () => _shell.Close(this)));
        menu.ShowAt(_titleBar, e.GetPosition(_titleBar));
        e.Handled = true;
    }

    private void AddGrip(Drag kind, InputSystemCursorShape cursor, HorizontalAlignment h, VerticalAlignment v,
        double width, double height, Thickness margin)
    {
        var grip = new Grip(cursor)
        {
            HorizontalAlignment = h,
            VerticalAlignment = v,
            Width = width,
            Height = height,
            Margin = margin,
        };
        MakeDraggable(grip, kind);
        _grips.Add(grip);
        Children.Add(grip);
    }

    private void MakeDraggable(FrameworkElement handle, Drag kind)
    {
        Point? start = null;
        Point last = default;
        var origin = Bounds;

        handle.PointerPressed += (_, e) =>
        {
            if (IsZoomed || IsContentFullScreen) return;
            var point = e.GetCurrentPoint(_shell.Surface);
            if (!point.Properties.IsLeftButtonPressed) return;
            origin = _shell.DisplayedBounds(this);
            if (!handle.CapturePointer(e.Pointer)) return;
            start = last = point.Position;
            if (kind != Drag.Move || !_shell.Wobbly) return;
            Animator.Cancel(this);
            _jelly.Grab(point.Position.X - origin.X);
        };
        handle.PointerMoved += (_, e) =>
        {
            if (start is not { } from) return;
            var now = e.GetCurrentPoint(_shell.Surface).Position;
            var (dx, dy) = (now.X - from.X, now.Y - from.Y);
            if (dx == 0 && dy == 0) return;
            _shell.Move(this, Apply(kind, origin, dx, dy));
            if (kind == Drag.Move && _shell.Wobbly) _jelly.Push(now.X - last.X, now.Y - last.Y);
            last = now;
        };
        void End()
        {
            if (start is null) return;
            start = null;
            _jelly.Release();
            _shell.MoveFinished(this);
        }
        handle.PointerReleased += (_, e) => { handle.ReleasePointerCapture(e.Pointer); End(); };
        handle.PointerCaptureLost += (_, _) => End();
    }

    private static Bounds Apply(Drag kind, Bounds o, double dx, double dy)
    {
        if (kind == Drag.Move) return o with { X = o.X + dx, Y = o.Y + dy };
        var (x, width, height) = (o.X, o.Width, o.Height);
        if (kind.HasFlag(Drag.Right)) width = Math.Max(WebUntill.Bounds.MinWidth, o.Width + dx);
        if (kind.HasFlag(Drag.Left))
        {
            width = Math.Max(WebUntill.Bounds.MinWidth, o.Width - dx);
            x = o.X + o.Width - width;
        }
        if (kind.HasFlag(Drag.Bottom)) height = Math.Max(WebUntill.Bounds.MinHeight, o.Height + dy);
        return new Bounds(x, o.Y, width, height);
    }
}

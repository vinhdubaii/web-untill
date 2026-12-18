using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace WebUntill;

/// <summary>The desktop: wallpaper, web windows, Stage strip, Launchpad and Dock, inside one full-screen window.</summary>
public sealed partial class MainWindow : Window, IShell
{
    private readonly SettingsStore _store = new(AppPaths.Settings);
    private readonly Settings _settings;
    private readonly StageModel _model = new();
    private readonly Dictionary<int, DesktopWindow> _windows = new();

    private readonly Grid _root = new() { RequestedTheme = ElementTheme.Dark };
    private readonly Canvas _desktop = new();
    private readonly Canvas _effects = new() { IsHitTestVisible = false }; // Magic Lamp, drawn above the Dock
    private readonly Wallpaper _wallpaper;
    private readonly StageStrip _strip;
    private readonly Dock _dock;
    private readonly Launchpad _launchpad;

    // Window changes are serialized because thumbnails are captured asynchronously.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly DispatcherTimer _hideDock = new() { Interval = TimeSpan.FromMilliseconds(600) };
    // Over a full-screen page the pointer has to rest on the edge for a moment ("push") to bring the Dock back.
    private readonly DispatcherTimer _push = new()
    {
        Interval = TimeSpan.FromSeconds(DockMotion.FullScreenPushSeconds),
    };
    private readonly Border _edge = new()
    {
        Height = 4,
        Background = Ui.Clear,
        VerticalAlignment = VerticalAlignment.Bottom,
    };
    private readonly DispatcherTimer _housekeeping = new() { Interval = TimeSpan.FromSeconds(30) };
    private Hotkeys? _hotkeys;
    private int _nextWindow = 1;
    private int _dockHolds;
    private bool _dockShown = true; // visible at start so it can be discovered
    private bool _dockOverFullScreen; // the Dock is hiding because a page is full screen
    private bool _updating;
    private bool _dialogOpen;
    private bool _loaded;
    private bool _closed;

    public UIElement Surface => _desktop;
    public IntPtr Handle => WinRT.Interop.WindowNative.GetWindowHandle(this);
    public IReadOnlyList<WebApp> Apps => _settings.Apps;

    public bool FinderListView
    {
        get => _settings.FinderListView;
        set
        {
            if (_settings.FinderListView == value) return;
            _settings.FinderListView = value;
            Save();
        }
    }
    public bool Wobbly => _settings.Effects && _settings.Wobbly;
    public bool StageManagerOn => _model.Enabled;
    private bool Lamp => _settings.Effects && _settings.MagicLamp;

    public MainWindow()
    {
        Title = "web-untill";
        _settings = _store.Load();
        _model.Enabled = _settings.StageManager;
        _wallpaper = new Wallpaper(_settings);
        _strip = new StageStrip(this);
        _dock = new Dock(this, () => _closed
            ? null
            : MouseCursor.PositionIn(WinRT.Interop.WindowNative.GetWindowHandle(this),
                _root.XamlRoot?.RasterizationScale ?? 1))
        { Magnify = _settings.Effects, Animated = _settings.Effects };
        _launchpad = new Launchpad(this, () => _settings.Apps) { Animated = _settings.Effects };
        _launchpad.Dismissed += CloseLaunchpad;
        _launchpad.Launched += app =>
        {
            CloseLaunchpad();
            Open(app);
        };

        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        gradient.GradientStops.Add(new GradientStop { Color = Ui.Brush(255, 28, 37, 65).Color, Offset = 0 });
        gradient.GradientStops.Add(new GradientStop { Color = Ui.Brush(255, 92, 52, 110).Color, Offset = 1 });
        _root.Background = gradient;

        var background = new Border { Background = Ui.Clear };
        var desktopMenu = new MenuFlyout();
        desktopMenu.Items.Add(Ui.Item("Thêm web…", AddApp));
        desktopMenu.Items.Add(Ui.Item("Mở Launchpad", OpenLaunchpad));
        desktopMenu.Items.Add(Ui.Item("Đổi hình nền", () => { _wallpaper.Next(); Save(); }));
        desktopMenu.Items.Add(Ui.Item("Cài đặt…", ShowSettings));
        background.ContextFlyout = desktopMenu;

        _edge.PointerEntered += (_, _) =>
        {
            if (_dockOverFullScreen) _push.Start();
            else ShowDock();
        };
        _edge.PointerExited += (_, _) =>
        {
            _push.Stop();
            _hideDock.Start();
        };
        _push.Tick += (_, _) =>
        {
            _push.Stop();
            ShowDock();
        };

        _dock.Root.PointerEntered += (_, _) => ShowDock();
        _dock.Root.PointerMoved += (_, _) => _hideDock.Stop();
        _dock.PointerLeft += () => _hideDock.Start();

        foreach (var layer in new FrameworkElement[]
                 { _wallpaper.Image, background, _desktop, _strip.Root, _launchpad.Root, _edge, _dock.Root, _effects })
            _root.Children.Add(layer);
        Content = _root;

        _hideDock.Tick += (_, _) =>
        {
            if (_dockHolds > 0) return;
            _hideDock.Stop();
            _dockShown = false;
            ApplyDock();
        };
        _housekeeping.Tick += (_, _) => SuspendHidden();
        _desktop.SizeChanged += (_, _) => Render();
        _root.Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            ApplyScreenMode();
            const uint ctrlAlt = Hotkeys.CtrlAlt;
            _hotkeys = new Hotkeys(WinRT.Interop.WindowNative.GetWindowHandle(this),
                new(0, 0x7A, ToggleFullScreen),                  // F11
                new(ctrlAlt, 'D', ToggleDock),
                new(ctrlAlt, 'S', ToggleStageManager),
                new(ctrlAlt, 'L', ToggleLaunchpad),
                new(ctrlAlt, 'F', OpenFinder),
                new(ctrlAlt, 'M', () => WithFocused(Minimize)),
                new(ctrlAlt, 'W', () => WithFocused(Close)),
                new(ctrlAlt, 'Q', () => DispatcherQueue.TryEnqueue(() => this.Close())));
            _housekeeping.Start();
            if (Lamp) MagicLamp.Warm();
            Render();
            _hideDock.Interval = TimeSpan.FromSeconds(3);
            _hideDock.Start();
            Autostart.Refresh();
            await _wallpaper.ReloadAsync();
            if (_settings.CheckUpdates && Updater.IsRelease) await CheckUpdateAsync(manual: false);
        }
        catch (Exception ex)
        {
            Log.Error("start", ex);
        }
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _closed = true; // XAML callbacks can still arrive while the window is being torn down
        _hideDock.Stop();
        _push.Stop();
        _housekeeping.Stop();
        _wallpaper.Stop();
        _hotkeys?.Dispose();
        Save();
        foreach (var window in _windows.Values) window.Shutdown();
        _windows.Clear();
    }

    public void BringToFront()
    {
        if (_closed) return;
        AppWindow.Show();
        Activate();
    }

    // ---- layout ----

    private DesktopWindow? ContentFullScreen =>
        _windows.Values.FirstOrDefault(w => w.IsContentFullScreen && _model.IsVisible(w.Number));

    private double StripInset => _strip.Root.Visibility == Visibility.Visible ? StageStrip.Width : 0;

    public Bounds DisplayedBounds(DesktopWindow window)
    {
        var (width, height) = (_desktop.ActualWidth, _desktop.ActualHeight);
        if (window.IsContentFullScreen) return new Bounds(0, 0, width, height);
        var usable = height - DockVisibility.Reserved(_settings.DockAutoHide, Dock.ReservedHeight);
        var inset = StripInset;
        if (window.IsZoomed) return new Bounds(inset, 0, Math.Max(0, width - inset), Math.Max(0, usable));
        var bounds = window.Bounds.Clamp(width, usable);
        return bounds.X < inset ? bounds with { X = inset } : bounds;
    }

    private void Place(DesktopWindow window)
    {
        var bounds = DisplayedBounds(window);
        Canvas.SetLeft(window, bounds.X);
        Canvas.SetTop(window, bounds.Y);
        window.Width = bounds.Width;
        window.Height = bounds.Height;
    }

    private void Render()
    {
        if (_closed || !_loaded) return;

        var stages = _model.Inactive
            .Select(s => (s.Id, (IReadOnlyList<DesktopWindow>)s.Windows
                .OrderBy(_model.ZIndex).Where(_windows.ContainsKey).Select(n => _windows[n]).ToList()))
            .ToList();
        _strip.Rebuild(stages);
        _strip.Root.Visibility = stages.Count > 0 && ContentFullScreen is null
            ? Visibility.Visible
            : Visibility.Collapsed;

        foreach (var window in _windows.Values)
        {
            if (_model.IsVisible(window.Number))
            {
                window.HiddenSince = null;
                Place(window);
                window.Visibility = Visibility.Visible;
                window.Resume();
            }
            else
            {
                window.HiddenSince ??= DateTime.UtcNow;
                window.Visibility = Visibility.Collapsed;
            }
        }
        RenderOrder();
        RefreshDock();
        ApplyDock();
    }

    private void RenderOrder()
    {
        var focused = _model.Focused;
        foreach (var window in _windows.Values)
        {
            Canvas.SetZIndex(window, window.IsContentFullScreen ? 100_000 : _model.ZIndex(window.Number));
            window.SetFocused(window.Number == focused);
        }
    }

    private void RefreshDock()
    {
        if (_closed) return;
        var running = _windows.Values.Where(w => w is not WebWindow { IsPopup: true }).Select(w => w.DockKey).ToHashSet();
        var minimized = _model.Minimized.Where(_windows.ContainsKey).Select(n => _windows[n]).ToList();
        // Like macOS: the pinned sites, then whatever else is open until its last window closes.
        var pinned = _settings.PinnedApps();
        var shown = pinned
            .Concat(_settings.Apps.Where(a => running.Contains("app:" + a.Id) && !pinned.Contains(a)))
            .ToList();
        _dock.Rebuild(shown, running, minimized);
    }

    // ---- Launchpad ----

    public void ToggleLaunchpad()
    {
        if (_launchpad.IsOpen) CloseLaunchpad();
        else OpenLaunchpad();
    }

    private void OpenLaunchpad()
    {
        if (_closed || !_loaded || _dialogOpen || _launchpad.IsOpen) return;
        HoldDock(true); // the Dock stays up for as long as the Launchpad is open
        ShowDock();
        _launchpad.Open();
    }

    private void CloseLaunchpad()
    {
        if (!_launchpad.IsOpen) return;
        _launchpad.Close();
        HoldDock(false);
        if (!_dialogOpen) WithFocused(window => window.FocusContent());
    }

    public bool IsPinned(WebApp app) => _settings.IsPinned(app);

    public void SetPinned(WebApp app, bool pinned)
    {
        if (!_settings.Apps.Contains(app)) return;
        if (pinned) _settings.Pin(app);
        else _settings.Unpin(app);
        Save();
        RefreshDock();
    }

    public void MovePinned(WebApp app, int delta)
    {
        _settings.MovePinned(app, delta);
        Save();
        RefreshDock();
    }

    // ---- Dock visibility ----

    private void ShowDock()
    {
        _hideDock.Stop();
        _hideDock.Interval = TimeSpan.FromMilliseconds(600);
        _dockShown = true;
        ApplyDock();
    }

    // Ctrl+Alt+D switches between Always Show and Auto-hide, like Option+Command+D on a Mac.
    private void ToggleDock()
    {
        _hideDock.Stop();
        Reflow(() =>
        {
            _settings.DockAutoHide = !_settings.DockAutoHide;
            _dockShown = !_settings.DockAutoHide;
        });
        Save();
        ApplyDock();
    }

    private void ApplyDock()
    {
        var fullScreen = ContentFullScreen is not null;
        var over = _settings.DockHideInFullScreen && fullScreen;
        if (over != _dockOverFullScreen)
        {
            // A page just went full screen (or left it): start from a Dock that has to be asked for.
            _dockOverFullScreen = over;
            _dockShown = false;
            _hideDock.Stop();
            _push.Stop();
            _edge.Height = over ? 2 : 4;
        }
        _dock.SetHidden(DockVisibility.IsHidden(
            _settings.DockAutoHide, _settings.DockHideInFullScreen, fullScreen, _dockShown));
    }

    public void HoldDock(bool hold)
    {
        _dockHolds = Math.Max(0, _dockHolds + (hold ? 1 : -1));
        if (!hold && _dockHolds == 0) _hideDock.Start();
    }

    // ---- window operations ----

    private async Task ChangeAsync(Action change)
    {
        await _gate.WaitAsync();
        try
        {
            if (_closed) return;
            var existed = _windows.Keys.ToHashSet();
            var before = _model.Visible.ToList();
            // Dock places of minimized windows, needed before they leave the Dock.
            var docked = _model.Minimized
                .ToDictionary(n => n, n => _dock.BoundsOf("win:" + n, _desktop));
            change();
            // A window about to fly out of the Dock keeps its slot there until it has landed.
            foreach (var (number, slot) in docked)
                if (Lamp && slot != null && _model.IsVisible(number)
                    && _windows.TryGetValue(number, out var back) && back.Snapshot != null)
                    _dock.Reserve(back);
            var leaving = before.Where(n => !_model.IsVisible(n) && _windows.ContainsKey(n))
                .Select(n => _windows[n]).ToList();

            // The screen still shows the old state here, so whatever is leaving can be captured.
            foreach (var window in leaving)
            {
                window.ResetMotion();
                await window.CaptureAsync(Lamp && _model.IsMinimized(window.Number));
            }
            if (_settings.Effects) await LeaveAsync(leaving);

            var entering = _model.Visible.Where(n => !before.Contains(n) && _windows.ContainsKey(n))
                .Select(n => _windows[n]).ToList();
            foreach (var window in entering)
            {
                window.ResetMotion();
                if (_settings.Effects) window.Opacity = 0; // no flash before the animation starts
            }
            Render();
            foreach (var window in leaving) window.ResetMotion();

            foreach (var window in entering)
            {
                var from = docked.GetValueOrDefault(window.Number);
                if (!_settings.Effects) continue;
                if (from is { } slot && Lamp && window.Snapshot is { } picture)
                {
                    await RestoreWithLampAsync(window, picture, slot);
                    _dock.Release(window);
                    RefreshDock(); // now the Dock can close the gap
                }
                else if (from is null && existed.Contains(window.Number))
                    _ = SlideInAsync(window);
                else
                    _ = PopOutAsync(window, from ?? _dock.BoundsOf(window.DockKey, _desktop));
            }
            foreach (var window in entering) window.Snapshot = null;

            if (!_dialogOpen && _model.Focused is int focused && !before.Contains(focused)
                && _windows.TryGetValue(focused, out var active))
                active.FocusContent();
        }
        catch (Exception ex)
        {
            Log.Error("window change", ex);
            _dock.ReleaseAll();
            foreach (var window in _windows.Values) window.ResetMotion();
            Render();
        }
        finally
        {
            _gate.Release();
        }
    }

    // ---- animations ----

    private async Task LeaveAsync(IReadOnlyList<DesktopWindow> leaving)
    {
        var lamped = leaving.Where(w => Lamp && w.Snapshot != null && _model.IsMinimized(w.Number)).ToList();
        var poured = new List<DesktopWindow>(); // those the lamp really animated; the rest just fade
        if (lamped.Count > 0)
        {
            foreach (var window in lamped) _dock.Reserve(window); // the slot fills when the window lands
            RefreshDock(); // the minimized item has to exist before we can aim at it
            HoldDock(true);
            ShowDock();
            try
            {
                foreach (var window in lamped)
                {
                    if (_dock.BoundsOf("win:" + window.Number, _desktop) is { } slot
                        && await MagicLamp.RunAsync(_effects, window.Snapshot!, DisplayedBounds(window), slot,
                            restoring: false, () => window.Visibility = Visibility.Collapsed))
                        poured.Add(window);
                    _dock.Release(window);
                    RefreshDock();
                }
            }
            finally
            {
                HoldDock(false);
            }
        }
        await Task.WhenAll(leaving.Except(poured).Select(window =>
        {
            var minimized = _model.IsMinimized(window.Number);
            return Animator.Run(window, 170, Ease.Smooth, t =>
            {
                window.Opacity = 1 - t;
                window.Motion.ScaleX = window.Motion.ScaleY = 1 - 0.12 * t;
                if (minimized) window.Motion.TranslateY = window.Height * 0.5 * t;
                else window.Motion.TranslateX = -90 * t; // towards the Stage strip
            });
        }));
    }

    private async Task RestoreWithLampAsync(DesktopWindow window, WindowSnapshot picture, Bounds slot)
    {
        try
        {
            await MagicLamp.RunAsync(_effects, picture, DisplayedBounds(window), slot,
                restoring: true, () => window.Opacity = 1);
        }
        finally
        {
            window.Opacity = 1;
        }
    }

    private Task SlideInAsync(DesktopWindow window) => Animator.Run(window, 240, Ease.OutCubic, t =>
    {
        window.Opacity = t;
        window.Motion.ScaleX = window.Motion.ScaleY = 0.9 + 0.1 * t;
        window.Motion.TranslateX = -120 * (1 - t);
    });

    // A new window grows out of its Dock icon.
    private Task PopOutAsync(DesktopWindow window, Bounds? icon)
    {
        var target = DisplayedBounds(window);
        var scale = 0.85;
        var (dx, dy) = (target.Width * (1 - scale) / 2, target.Height * (1 - scale) / 2);
        if (icon is { } from)
        {
            scale = Math.Max(0.08, from.Width / Math.Max(1, target.Width));
            dx = from.X + from.Width / 2 - (target.X + target.Width * scale / 2);
            dy = from.Y + from.Height / 2 - (target.Y + target.Height * scale / 2);
        }
        return Animator.Run(window, 320, Ease.OutBack, t =>
        {
            window.Opacity = Math.Clamp(t * 1.8, 0, 1);
            window.Motion.ScaleX = window.Motion.ScaleY = Ease.Lerp(scale, 1, t);
            window.Motion.TranslateX = dx * (1 - t);
            window.Motion.TranslateY = dy * (1 - t);
        });
    }

    private Bounds InitialBounds(WebApp app)
    {
        if (app.LastBounds is { } saved && _windows.Values.OfType<WebWindow>().All(w => w.Web.Id != app.Id)) return saved;
        var areaWidth = Math.Max(_desktop.ActualWidth, 800);
        var areaHeight = Math.Max(_desktop.ActualHeight, 600);
        var (width, height) = (areaWidth * 0.72, areaHeight * 0.8);
        var step = (_nextWindow % 6) * 28;
        return new Bounds((areaWidth - width) / 2 + step, areaHeight * 0.04 + step, width, height);
    }

    private async Task<WebWindow?> CreateWindowAsync(WebApp app, WebWindow? opener)
    {
        var bounds = InitialBounds(app);
        var window = new WebWindow(this, app, _nextWindow++, opener is not null) { Bounds = bounds };
        await ChangeAsync(() =>
        {
            _windows[window.Number] = window;
            _desktop.Children.Add(window);
            _model.Add(window.Number, opener?.Number);
        });
        // A popup is navigated by WebView2 itself once it is handed back to the opener.
        await window.StartAsync(opener is null ? app.Url : null);
        return window.Core is null ? null : window;
    }

    public Task<WebWindow?> OpenPopupAsync(WebWindow opener) => CreateWindowAsync(opener.Web, opener);

    private async Task LaunchAsync(WebApp app)
    {
        if (_settings.Effects) _dock.Bounce("app:" + app.Id);
        await CreateWindowAsync(app, null);
    }

    public async void Open(WebApp app)
    {
        CloseLaunchpad();
        var existing = _windows.Values.OfType<WebWindow>()
            .Where(w => w.Web.Id == app.Id && !w.IsPopup)
            .MaxBy(w => _model.ZIndex(w.Number));
        if (existing is null) await LaunchAsync(app);
        else await ChangeAsync(() => _model.Focus(existing.Number));
    }

    // ---- Finder and documents ----

    private Bounds InitialFinderBounds()
    {
        if (_settings.FinderBounds is { } saved && !_windows.Values.OfType<FinderWindow>().Any()) return saved;
        var areaWidth = Math.Max(_desktop.ActualWidth, 800);
        var areaHeight = Math.Max(_desktop.ActualHeight, 600);
        var (width, height) = (Math.Min(areaWidth * 0.62, 1000), Math.Min(areaHeight * 0.7, 660));
        var step = (_nextWindow % 6) * 28;
        return new Bounds((areaWidth - width) / 2 + step, areaHeight * 0.08 + step, width, height);
    }

    private async Task LaunchFinderAsync()
    {
        if (_settings.Effects) _dock.Bounce("finder");
        var window = new FinderWindow(this, _nextWindow++) { Bounds = InitialFinderBounds() };
        await ChangeAsync(() =>
        {
            _windows[window.Number] = window;
            _desktop.Children.Add(window);
            _model.Add(window.Number);
        });
        window.Start();
    }

    public async void OpenFinder()
    {
        CloseLaunchpad();
        var existing = _windows.Values.OfType<FinderWindow>().MaxBy(w => _model.ZIndex(w.Number));
        if (existing is null) await LaunchFinderAsync();
        else await ChangeAsync(() => _model.Focus(existing.Number));
    }

    public async void OpenFinderNew()
    {
        CloseLaunchpad();
        await LaunchFinderAsync();
    }

    // A Google Docs, Sheets or Slides shortcut becomes a web window of its own. It is not a site in the
    // Launchpad: it has no icon file, no pin and no saved position.
    public async void OpenDocument(GoogleDoc doc)
    {
        if (_closed || !GoogleShortcut.IsAllowed(doc.Url)) return;
        var existing = _windows.Values.OfType<WebWindow>()
            .Where(w => w.Web.Transient && w.Web.Url == doc.Url && !w.IsPopup)
            .MaxBy(w => _model.ZIndex(w.Number));
        if (existing != null)
        {
            await ChangeAsync(() => _model.Focus(existing.Number));
            return;
        }
        await CreateWindowAsync(new WebApp { Name = doc.Title, Url = doc.Url, Transient = true }, null);
    }

    public async void OpenNew(WebApp app)
    {
        CloseLaunchpad();
        await LaunchAsync(app);
    }

    public void Focus(DesktopWindow window)
    {
        if (_closed || !_model.IsVisible(window.Number) || _model.Focused == window.Number) return;
        _model.Focus(window.Number);
        RenderOrder();
    }

    private void WithFocused(Action<DesktopWindow> run)
    {
        if (_model.Focused is int n && _windows.TryGetValue(n, out var window)) run(window);
    }

    private void Destroy(DesktopWindow window)
    {
        _model.Close(window.Number);
        if (!_windows.Remove(window.Number)) return;
        window.Shutdown();
        _desktop.Children.Remove(window);
    }

    public async void Close(DesktopWindow window)
    {
        if (window.IsClosing) return;
        window.IsClosing = true;
        if (_settings.Effects && _model.IsVisible(window.Number))
        {
            window.ResetMotion();
            var (width, height) = (window.Width, window.Height);
            await Animator.Run(window, 160, Ease.Smooth, t =>
            {
                window.Opacity = 1 - t;
                window.Motion.ScaleX = window.Motion.ScaleY = 1 - 0.1 * t;
                window.Motion.TranslateX = width * 0.05 * t;
                window.Motion.TranslateY = height * 0.05 * t;
            });
        }
        await ChangeAsync(() => Destroy(window));
    }

    public async void Minimize(DesktopWindow window) => await ChangeAsync(() =>
    {
        if (window is WebWindow { IsContentFullScreen: true } web) web.SetContentFullScreen(false);
        _model.Minimize(window.Number);
    });

    public async void Restore(DesktopWindow window)
    {
        CloseLaunchpad();
        await ChangeAsync(() => _model.Restore(window.Number));
    }

    public void ToggleZoom(DesktopWindow window)
    {
        window.ResetMotion();
        var old = DisplayedBounds(window);
        window.IsZoomed = !window.IsZoomed;
        Place(window);
        AnimateBounds(window, old, DisplayedBounds(window), 260);
    }

    // Lay out once at the new size, then animate from the old rectangle with a transform.
    private void AnimateBounds(DesktopWindow window, Bounds old, Bounds now, double milliseconds)
    {
        if (!_settings.Effects || old == now) return;
        _ = Animator.Run(window, milliseconds, Ease.OutCubic, t =>
        {
            window.Motion.ScaleX = Ease.Lerp(old.Width / Math.Max(1, now.Width), 1, t);
            window.Motion.ScaleY = Ease.Lerp(old.Height / Math.Max(1, now.Height), 1, t);
            window.Motion.TranslateX = (old.X - now.X) * (1 - t);
            window.Motion.TranslateY = (old.Y - now.Y) * (1 - t);
        });
    }

    // The Dock reserving (or giving back) screen space moves maximized windows: let them glide there.
    private Dictionary<DesktopWindow, Bounds> VisibleBounds() => _windows.Values
        .Where(w => _model.IsVisible(w.Number))
        .ToDictionary(w => w, w => DisplayedBounds(w));

    private void Reflow(Action change)
    {
        var before = VisibleBounds();
        change();
        Reflow(before);
    }

    private void Reflow(Dictionary<DesktopWindow, Bounds> before)
    {
        foreach (var (window, old) in before)
        {
            if (!_windows.ContainsKey(window.Number) || window.IsClosing) continue;
            window.ResetMotion();
            Place(window);
            AnimateBounds(window, old, DisplayedBounds(window), 340);
        }
    }

    public bool CanDetach(DesktopWindow window) =>
        _model.Enabled && _model.StageOf(window.Number)?.Windows.Count > 1;

    public async void Detach(DesktopWindow window) => await ChangeAsync(() => _model.Detach(window.Number));

    public void Move(DesktopWindow window, Bounds bounds)
    {
        window.Bounds = bounds.Clamp(_desktop.ActualWidth, _desktop.ActualHeight);
        Place(window);
    }

    public void MoveFinished(DesktopWindow window)
    {
        if (window.SaveBounds(_settings)) Save();
    }

    public void SetContentFullScreen(WebWindow window, bool on)
    {
        window.ResetMotion();
        window.SetContentFullScreen(on);
        if (on) Focus(window);
        Render();
    }

    // ---- Stage Manager ----

    public async void ActivateStage(int stageId) => await ChangeAsync(() => _model.Activate(stageId));

    public async void MergeStage(int stageId) => await ChangeAsync(() => _model.Merge(stageId));

    public async void CloseStage(int stageId) => await ChangeAsync(() =>
    {
        var numbers = _model.Stages.FirstOrDefault(s => s.Id == stageId)?.Windows.ToList() ?? new();
        foreach (var number in numbers)
            if (_windows.TryGetValue(number, out var window))
                Destroy(window);
    });

    public async void ToggleStageManager()
    {
        await ChangeAsync(() =>
        {
            _model.Enabled = !_model.Enabled;
            _settings.StageManager = _model.Enabled;
        });
        Save();
    }

    // ---- pinned sites and settings ----

    public void IconChanged()
    {
        Save(); // the icon's size and style are stored with the site
        Render();
        _launchpad.Refresh();
    }

    private async Task DialogAsync(Func<Task> show)
    {
        if (_dialogOpen || _closed) return; // WinUI allows one ContentDialog at a time
        _dialogOpen = true;
        HoldDock(true);
        try
        {
            await show();
        }
        catch (Exception ex)
        {
            Log.Error("dialog", ex);
        }
        finally
        {
            _dialogOpen = false;
            HoldDock(false);
        }
    }

    public async void AddApp()
    {
        AppEdit? edit = null;
        await DialogAsync(async () => edit = await Dialogs.EditAppAsync(_root.XamlRoot, AppWindow.Id, null));
        if (edit is null) return;
        if (edit.IconFile != null) await Icons.SetCustomAsync(edit.App, edit.IconFile);
        _settings.Apps.Add(edit.App); // not pinned: a new site lives in the Launchpad
        Save();
        OpenLaunchpad();
        _launchpad.Reveal(edit.App);
    }

    public async void EditApp(WebApp app)
    {
        var oldUrl = app.Url;
        AppEdit? edit = null;
        await DialogAsync(async () => edit = await Dialogs.EditAppAsync(_root.XamlRoot, AppWindow.Id, app));
        if (edit is null) return;

        var moved = oldUrl != app.Url;
        var refetch = edit.ResetIcon || (moved && !app.CustomIcon);
        if (refetch) Icons.Reset(app);
        if (edit.IconFile != null) await Icons.SetCustomAsync(app, edit.IconFile);
        foreach (var window in _windows.Values.OfType<WebWindow>().Where(w => w.Web == app && !w.IsPopup))
        {
            if (moved) window.Core?.Navigate(app.Url); // the icon is fetched when the page loads
            if (refetch && !moved) window.RefreshIcon();
        }
        Save();
        RefreshDock();
        _launchpad.Refresh();
    }

    public async void RemoveApp(WebApp app)
    {
        var confirmed = false;
        await DialogAsync(async () => confirmed = await Dialogs.ConfirmAsync(_root.XamlRoot,
            $"Xóa {app.Name}?", "Web này sẽ bị xóa khỏi Launchpad và Dock, các cửa sổ của nó sẽ đóng.", "Xóa"));
        if (!confirmed || _closed) return;
        _settings.Unpin(app);
        _settings.Apps.Remove(app);
        _launchpad.Refresh();
        await ChangeAsync(() =>
        {
            foreach (var window in _windows.Values.OfType<WebWindow>().Where(w => w.Web == app).ToList()) Destroy(window);
        });
        try { File.Delete(AppPaths.Icon(app.Id)); }
        catch (IOException ex) { Log.Error("icon", ex); }
        Save();
    }

    public void MoveApp(WebApp app, int delta)
    {
        var from = _settings.Apps.IndexOf(app);
        var to = from + delta;
        if (from < 0 || to < 0 || to >= _settings.Apps.Count) return;
        (_settings.Apps[from], _settings.Apps[to]) = (_settings.Apps[to], _settings.Apps[from]);
        Save();
        _launchpad.Refresh();
    }

    public async void ShowSettings()
    {
        var result = SettingsResult.Cancel;
        var before = VisibleBounds(); // the dialog changes the settings that decide where windows may go
        var wasAutoHide = _settings.DockAutoHide;
        await DialogAsync(async () =>
            result = await Dialogs.SettingsAsync(_root.XamlRoot, AppWindow.Id, _settings, _wallpaper.Next));

        if (result == SettingsResult.Quit) this.Close();
        if (result is not (SettingsResult.Save or SettingsResult.CheckUpdate)) return;
        Save();
        ApplyScreenMode();
        _dock.Magnify = _settings.Effects;
        _dock.Animated = _settings.Effects;
        _launchpad.Animated = _settings.Effects;
        if (wasAutoHide != _settings.DockAutoHide) _dockShown = !_settings.DockAutoHide;
        Reflow(before);
        ApplyDock();
        _hideDock.Start();
        await ChangeAsync(() => _model.Enabled = _settings.StageManager);
        await _wallpaper.ReloadAsync();
        if (result == SettingsResult.CheckUpdate) await CheckUpdateAsync(manual: true);
    }

    // ---- updates (GitHub Releases + Inno Setup) ----

    private async Task CheckUpdateAsync(bool manual)
    {
        if (_updating || _closed) return;
        _updating = true;
        try
        {
            var release = await Updater.CheckAsync();
            if (release is null)
            {
                if (manual)
                    await DialogAsync(() => Dialogs.MessageAsync(_root.XamlRoot, "Đã là bản mới nhất",
                        $"Bạn đang dùng phiên bản {Updater.CurrentVersion}."));
                return;
            }

            string? setup = null;
            var ready = false;
            await DialogAsync(async () => ready = await Dialogs.UpdateAsync(_root.XamlRoot, release,
                Updater.CurrentVersion, async progress => setup = await Updater.DownloadAsync(release, progress)));
            if (!ready || setup is null || _closed) return;

            Updater.Install(setup);
            this.Close(); // the installer needs the files; it starts the new version when it is done
        }
        catch (Exception ex)
        {
            Log.Error("update", ex);
            if (manual && !_closed)
                await DialogAsync(() => Dialogs.MessageAsync(_root.XamlRoot, "Không kiểm tra được",
                    "Không kết nối được tới GitHub. Thử lại sau nhé."));
        }
        finally
        {
            _updating = false;
        }
    }

    private void ApplyScreenMode()
    {
        if (_settings.FullScreen)
        {
            AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
            return;
        }
        AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
        if (AppWindow.Presenter is OverlappedPresenter presenter) presenter.Maximize();
    }

    private void ToggleFullScreen()
    {
        _settings.FullScreen = !_settings.FullScreen;
        ApplyScreenMode();
        Save();
    }

    private async void SuspendHidden()
    {
        if (_settings.SuspendMinutes <= 0) return;
        var limit = DateTime.UtcNow.AddMinutes(-_settings.SuspendMinutes);
        foreach (var window in _windows.Values.ToList())
            if (window.HiddenSince < limit && !window.KeepAwake)
                await window.SuspendAsync();
    }

    private void Save()
    {
        try
        {
            _store.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("save settings", ex);
        }
    }
}

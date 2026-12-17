using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace WebUntill;

/// <summary>The desktop: wallpaper, web windows, Stage strip and Dock, inside one full-screen window.</summary>
public sealed partial class MainWindow : Window, IShell
{
    private readonly SettingsStore _store = new(AppPaths.Settings);
    private readonly Settings _settings;
    private readonly StageModel _model = new();
    private readonly Dictionary<int, WebWindow> _windows = new();

    private readonly Grid _root = new() { RequestedTheme = ElementTheme.Dark };
    private readonly Canvas _desktop = new();
    private readonly Wallpaper _wallpaper;
    private readonly StageStrip _strip;
    private readonly Dock _dock;

    // Window changes are serialized because thumbnails are captured asynchronously.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly DispatcherTimer _hideDock = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly DispatcherTimer _housekeeping = new() { Interval = TimeSpan.FromSeconds(30) };
    private Hotkeys? _hotkeys;
    private int _nextWindow = 1;
    private int _dockHolds;
    private bool _dockShown = true; // visible at start so it can be discovered
    private bool _dialogOpen;
    private bool _loaded;
    private bool _closed;

    public UIElement Surface => _desktop;

    public MainWindow()
    {
        Title = "web-untill";
        _settings = _store.Load();
        _model.Enabled = _settings.StageManager;
        _wallpaper = new Wallpaper(_settings);
        _strip = new StageStrip(this);
        _dock = new Dock(this);

        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        gradient.GradientStops.Add(new GradientStop { Color = Ui.Brush(255, 28, 37, 65).Color, Offset = 0 });
        gradient.GradientStops.Add(new GradientStop { Color = Ui.Brush(255, 92, 52, 110).Color, Offset = 1 });
        _root.Background = gradient;

        var background = new Border { Background = Ui.Clear };
        var desktopMenu = new MenuFlyout();
        desktopMenu.Items.Add(Ui.Item("Thêm web…", AddApp));
        desktopMenu.Items.Add(Ui.Item("Đổi hình nền", () => { _wallpaper.Next(); Save(); }));
        desktopMenu.Items.Add(Ui.Item("Cài đặt…", ShowSettings));
        background.ContextFlyout = desktopMenu;

        var edge = new Border
        {
            Height = 4,
            Background = Ui.Clear,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        edge.PointerEntered += (_, _) => ShowDock();
        edge.PointerExited += (_, _) => _hideDock.Start();

        _dock.Root.PointerEntered += (_, _) => ShowDock();
        _dock.Root.PointerMoved += (_, _) => _hideDock.Stop();
        _dock.Root.PointerExited += (_, e) =>
        {
            // Exited also bubbles up from the icons while the pointer is still on the Dock.
            var p = e.GetCurrentPoint(_dock.Root).Position;
            if (p.X > 0 && p.Y > 0 && p.X < _dock.Root.ActualWidth && p.Y < _dock.Root.ActualHeight) return;
            _hideDock.Start();
        };

        foreach (var layer in new FrameworkElement[]
                 { _wallpaper.Image, background, _desktop, _strip.Root, edge, _dock.Root })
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
                new(ctrlAlt, 'M', () => WithFocused(Minimize)),
                new(ctrlAlt, 'W', () => WithFocused(Close)),
                new(ctrlAlt, 'Q', () => DispatcherQueue.TryEnqueue(() => this.Close())));
            _housekeeping.Start();
            Render();
            _hideDock.Interval = TimeSpan.FromSeconds(3);
            _hideDock.Start();
            Autostart.Refresh();
            await _wallpaper.ReloadAsync();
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

    private WebWindow? ContentFullScreen =>
        _windows.Values.FirstOrDefault(w => w.IsContentFullScreen && _model.IsVisible(w.Number));

    private double StripInset => _strip.Root.Visibility == Visibility.Visible ? StageStrip.Width : 0;

    public Bounds DisplayedBounds(WebWindow window)
    {
        var (width, height) = (_desktop.ActualWidth, _desktop.ActualHeight);
        if (window.IsContentFullScreen) return new Bounds(0, 0, width, height);
        var usable = height - (_settings.DockAutoHide ? 0 : Dock.ReservedHeight);
        var inset = StripInset;
        if (window.IsZoomed) return new Bounds(inset, 0, Math.Max(0, width - inset), Math.Max(0, usable));
        var bounds = window.Bounds.Clamp(width, usable);
        return bounds.X < inset ? bounds with { X = inset } : bounds;
    }

    private void Place(WebWindow window)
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
            .Select(s => (s.Id, (IReadOnlyList<WebWindow>)s.Windows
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
        var running = _windows.Values.Where(w => !w.IsPopup).Select(w => w.Web.Id).ToHashSet();
        var minimized = _model.Minimized.Where(_windows.ContainsKey).Select(n => _windows[n]).ToList();
        _dock.Rebuild(_settings.Apps, running, minimized, _model.Enabled);
    }

    // ---- Dock visibility ----

    private void ShowDock()
    {
        _hideDock.Stop();
        _hideDock.Interval = TimeSpan.FromMilliseconds(600);
        _dockShown = true;
        ApplyDock();
    }

    private void ToggleDock()
    {
        _hideDock.Stop();
        _dockShown = !_dockShown;
        ApplyDock();
    }

    private void ApplyDock() =>
        _dock.SetHidden(ContentFullScreen is not null || (_settings.DockAutoHide && !_dockShown));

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
            var before = _model.Visible.ToList();
            change();
            // The screen still shows the old state here, so whatever is leaving can be captured.
            foreach (var number in before.Where(n => !_model.IsVisible(n)))
                if (_windows.TryGetValue(number, out var leaving))
                    await leaving.CaptureAsync();
            Render();
            if (!_dialogOpen && _model.Focused is int focused && !before.Contains(focused)
                && _windows.TryGetValue(focused, out var window))
                window.FocusPage();
        }
        catch (Exception ex)
        {
            Log.Error("window change", ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    private Bounds InitialBounds(WebApp app)
    {
        if (app.LastBounds is { } saved && _windows.Values.All(w => w.Web.Id != app.Id)) return saved;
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

    public async void Open(WebApp app)
    {
        var existing = _windows.Values
            .Where(w => w.Web.Id == app.Id && !w.IsPopup)
            .MaxBy(w => _model.ZIndex(w.Number));
        if (existing is null) await CreateWindowAsync(app, null);
        else await ChangeAsync(() => _model.Focus(existing.Number));
    }

    public async void OpenNew(WebApp app) => await CreateWindowAsync(app, null);

    public void Focus(WebWindow window)
    {
        if (_closed || !_model.IsVisible(window.Number) || _model.Focused == window.Number) return;
        _model.Focus(window.Number);
        RenderOrder();
    }

    private void WithFocused(Action<WebWindow> run)
    {
        if (_model.Focused is int n && _windows.TryGetValue(n, out var window)) run(window);
    }

    private void Destroy(WebWindow window)
    {
        _model.Close(window.Number);
        if (!_windows.Remove(window.Number)) return;
        window.Shutdown();
        _desktop.Children.Remove(window);
    }

    public async void Close(WebWindow window) => await ChangeAsync(() => Destroy(window));

    public async void Minimize(WebWindow window) => await ChangeAsync(() =>
    {
        if (window.IsContentFullScreen) window.SetContentFullScreen(false);
        _model.Minimize(window.Number);
    });

    public async void Restore(WebWindow window) => await ChangeAsync(() => _model.Restore(window.Number));

    public void ToggleZoom(WebWindow window)
    {
        window.IsZoomed = !window.IsZoomed;
        Place(window);
    }

    public bool CanDetach(WebWindow window) =>
        _model.Enabled && _model.StageOf(window.Number)?.Windows.Count > 1;

    public async void Detach(WebWindow window) => await ChangeAsync(() => _model.Detach(window.Number));

    public void Move(WebWindow window, Bounds bounds)
    {
        window.Bounds = bounds.Clamp(_desktop.ActualWidth, _desktop.ActualHeight);
        Place(window);
    }

    public void MoveFinished(WebWindow window)
    {
        if (window.IsPopup) return;
        window.Web.LastBounds = window.Bounds;
        Save();
    }

    public void SetContentFullScreen(WebWindow window, bool on)
    {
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

    public void IconChanged() => RefreshDock();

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
        WebApp? added = null;
        await DialogAsync(async () => added = await Dialogs.EditAppAsync(_root.XamlRoot, null));
        if (added is null) return;
        _settings.Apps.Add(added);
        Save();
        Open(added);
    }

    public async void EditApp(WebApp app) => await DialogAsync(async () =>
    {
        var oldUrl = app.Url;
        if (await Dialogs.EditAppAsync(_root.XamlRoot, app) is null) return;
        if (oldUrl != app.Url)
        {
            try { File.Delete(AppPaths.Icon(app.Id)); }
            catch (IOException ex) { Log.Error("icon", ex); }
            foreach (var window in _windows.Values.Where(w => w.Web == app && !w.IsPopup))
                window.Core?.Navigate(app.Url);
        }
        Save();
        RefreshDock();
    });

    public async void RemoveApp(WebApp app)
    {
        _settings.Apps.Remove(app);
        await ChangeAsync(() =>
        {
            foreach (var window in _windows.Values.Where(w => w.Web == app).ToList()) Destroy(window);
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
        RefreshDock();
    }

    public async void ShowSettings()
    {
        var result = SettingsResult.Cancel;
        await DialogAsync(async () =>
            result = await Dialogs.SettingsAsync(_root.XamlRoot, AppWindow.Id, _settings, _wallpaper.Next));

        if (result == SettingsResult.Quit) this.Close();
        if (result != SettingsResult.Save) return;
        Save();
        ApplyScreenMode();
        await ChangeAsync(() => _model.Enabled = _settings.StageManager);
        await _wallpaper.ReloadAsync();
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
            if (window.HiddenSince < limit && !window.Web.KeepAwake)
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

using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using Ellipse = Microsoft.UI.Xaml.Shapes.Ellipse;

namespace WebUntill;

/// <summary>The Launchpad, pinned and running sites and minimized windows, with macOS-style magnification.</summary>
public sealed class Dock
{
    public const double ReservedHeight = 96;
    public const double MaxScale = 1.65;
    private const double Radius = 135;
    private const double IconSize = 46;
    private const double Gap = 4; // each item keeps this much on both sides, so the gap closes with the item

    private sealed class Item
    {
        public required string Key;
        public required FrameworkElement Element;
        public Border? Visual;
        public Ellipse? Dot;
        public StackPanel? Content;
        public string Stamp = "";
        public readonly CompositeTransform Zoom = new();
        public double Scale = 1, Offset, TargetScale = 1, TargetOffset;
        // Growing in and shrinking out: 1 is a normal item, 0 takes no room at all.
        public double Presence = 1, PresenceFrom = 1, PresenceTo = 1, PresenceStart, PresenceSeconds;
        public double Natural; // width at Presence 1, needed while it is smaller
        public double Shift;   // eases to 0 after the layout moved this item (FLIP)
        public bool Hidden;    // its slot is kept free for a window that is flying in
        public bool Exiting, Rise;
    }

    private readonly IShell _shell;
    private readonly Dictionary<string, Item> _known = new();
    private List<Item> _shown = new();
    private readonly List<Item> _exiting = new(); // gone from the Dock, still closing their gap
    // Windows flying into or out of their slot: it stays open, but empty, until they land.
    private readonly HashSet<DesktopWindow> _reserved = new();
    private List<DesktopWindow> _windows = new(); // the window slots as last shown
    private readonly StackPanel _items = new()
    {
        Orientation = Orientation.Horizontal,
        Padding = new Thickness(12 - Gap, 9, 12 - Gap, 4),
    };
    // Light frosted glass: a small, blurry copy of the wallpaper placed exactly where the Dock stands, under a white tint.
    // (A live backdrop blur does not work here: it cannot sample the WebView2 windows correctly.)
    private readonly Border _background = new()
    {
        BorderBrush = Ui.Brush(110, 255, 255, 255),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(24),
        Child = new Border { Background = Ui.Brush(95, 255, 255, 255), CornerRadius = new CornerRadius(23) },
    };
    private readonly ImageBrush _glass = new() { Stretch = Stretch.Fill };
    private readonly CompositeTransform _glassMap = new();
    private double _glassAspect; // width over height of the blurred picture; 0 until it has loaded
    private readonly CompositeTransform _widen = new();
    private readonly CompositeTransform _slide = new(); // sliding in and out of the screen edge
    private readonly Grid _layers = new();
    private readonly Stopwatch _clock = new();
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private double _grewLeft, _grewRight, _targetLeft, _targetRight;
    private double _flipLeft, _flipRight; // the bar still stretching after its items changed
    private double _reveal = 1, _revealFrom = 1, _revealTo = 1, _revealStart, _revealSeconds;
    private bool _animating;
    private bool _primed; // the first build just appears; later changes animate
    // Exit events are not enough: the last one can come while the pointer is still close to the Dock,
    // and then nothing else arrives. So while it is hovered, look at where the mouse really is.
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(50) };

    /// <summary>The mouse has moved off the Dock and its magnified icons.</summary>
    public event Action? PointerLeft;

    /// <summary>Shrinks the whole Dock when there are more icons than the screen can hold.</summary>
    public Viewbox Root { get; }

    public bool Magnify { get; set; } = true;

    /// <summary>Slide, stretch and grow instead of jumping (the "motion effects" setting).</summary>
    public bool Animated { get; set; } = true;

    /// <param name="mouse">Where the mouse is in XAML root coordinates.</param>
    public Dock(IShell shell, Func<Point?> mouse)
    {
        _shell = shell;
        _watch.Tick += (_, _) =>
        {
            if (mouse() is not { } point || IsOver(point)) return;
            _watch.Stop();
            Relax();
            PointerLeft?.Invoke();
        };
        _background.RenderTransform = _widen;
        _glass.RelativeTransform = _glassMap;
        _background.Background = _glass;
        _layers.SizeChanged += (_, _) => AlignGlass();
        Root.Loaded += (_, _) =>
        {
            if (Root.Parent is FrameworkElement host) host.SizeChanged += (_, _) => AlignGlass();
            AlignGlass();
        };
        _layers.Children.Add(_background);
        _layers.Children.Add(_items);
        Root = new Viewbox
        {
            Child = _layers,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16, 0, 16, 8),
            RenderTransform = _slide,
        };
        Root.PointerEntered += (_, _) => _watch.Start();
        Root.PointerMoved += OnPointerMoved;
        Root.PointerCanceled += (_, _) => Relax();
    }

    /// <summary>The wallpaper the Dock's glass shows through. Call it every time the wallpaper changes.</summary>
    public void SetWallpaper(string? path)
    {
        _glassAspect = 0;
        if (path is null || !File.Exists(path))
        {
            _glass.ImageSource = null;
            return;
        }
        // Decoded very small: scaling it back up is what blurs it.
        var image = new BitmapImage { DecodePixelWidth = 96 };
        image.ImageOpened += (_, _) =>
        {
            if (!ReferenceEquals(_glass.ImageSource, image) || image.PixelHeight <= 0) return;
            _glassAspect = (double)image.PixelWidth / image.PixelHeight;
            AlignGlass();
        };
        image.UriSource = new Uri(path);
        _glass.ImageSource = image;
    }

    // The wallpaper covers the whole desktop (UniformToFill, centred). Map the blurry copy onto the Dock's background
    // so that each spot of glass shows the part of the wallpaper that lies behind it.
    private void AlignGlass()
    {
        if (_glassAspect <= 0 || Root.Parent is not FrameworkElement host) return;
        var (width, height) = (_layers.ActualWidth, _layers.ActualHeight);
        if (host.ActualWidth <= 0 || host.ActualHeight <= 0 || width <= 0 || height <= 0 || Root.ActualWidth <= 0) return;
        Point origin;
        try { origin = _layers.TransformToVisual(host).TransformPoint(new Point(0, 0)); }
        catch (ArgumentException) { return; } // not in the tree yet
        var viewbox = Root.ActualWidth / width;
        var left = origin.X;
        var top = origin.Y - _slide.TranslateY; // where it stands at rest, not halfway out of the screen

        var coverWidth = Math.Max(host.ActualWidth, host.ActualHeight * _glassAspect);
        var coverHeight = coverWidth / _glassAspect;
        var offsetX = (host.ActualWidth - coverWidth) / 2;
        var offsetY = (host.ActualHeight - coverHeight) / 2;
        var (boxWidth, boxHeight) = (width * viewbox, height * viewbox);

        _glassMap.ScaleX = coverWidth / boxWidth;
        _glassMap.ScaleY = coverHeight / boxHeight;
        _glassMap.TranslateX = (offsetX - left) / boxWidth;
        _glassMap.TranslateY = (offsetY - top) / boxHeight;
    }

    public void SetHidden(bool hidden)
    {
        Root.IsHitTestVisible = !hidden;
        if (hidden)
        {
            _watch.Stop();
            Relax();
        }
        var target = hidden ? 0.0 : 1.0;
        if (target == _revealTo) return;
        _revealTo = target;
        if (!Animated)
        {
            _reveal = _revealFrom = target;
            ApplyReveal();
            return;
        }
        // From wherever it is now, so turning around mid-slide never jumps.
        _revealFrom = _reveal;
        _revealStart = _time.Elapsed.TotalSeconds;
        _revealSeconds = Math.Max(0.05, DockMotion.SlideSeconds(_reveal, target));
        StartFrames();
    }

    private void ApplyReveal()
    {
        _slide.TranslateY = (1 - _reveal) * (Root.ActualHeight + Root.Margin.Bottom + 28);
        Root.Opacity = Math.Clamp(_reveal * 2.5, 0, 1);
    }

    public void Reserve(DesktopWindow window) => _reserved.Add(window);

    public void Release(DesktopWindow window) => _reserved.Remove(window);

    public void ReleaseAll() => _reserved.Clear();

    // Items are reused between updates so that hover and bounce animations survive.
    public void Rebuild(IReadOnlyList<WebApp> apps, ISet<string> running, IReadOnlyList<DesktopWindow> minimized)
    {
        var wanted = new List<Item>();

        // Like macOS: Finder first, then Launchpad.
        var finder = Get("finder", () => Entry("finder", _shell.OpenFinder, FinderMenu()));
        Update(finder, "Finder", "finder", () => AssetIcon("finder.png", "\uE8B7"), running.Contains("finder"));
        wanted.Add(finder);

        var launchpad = Get("launchpad", () => Entry("launchpad", _shell.ToggleLaunchpad, LaunchpadMenu()));
        Update(launchpad, "Launchpad", "launchpad", () => AssetIcon("lp.png", "\uE71D"), false);
        wanted.Add(launchpad);

        foreach (var app in apps)
        {
            var item = Get("app:" + app.Id, () => Entry("app:" + app.Id, () => _shell.Open(app), AppMenu(app)));
            Update(item, app.Name, Icons.Stamp(app), () => Icons.Create(app, IconSize), running.Contains("app:" + app.Id));
            wanted.Add(item);
        }

        // Settings has no pin: like an app that is not pinned, it is in the Dock while it is open.
        if (running.Contains("settings"))
        {
            var settings = Get("settings", () => Entry("settings", _shell.ShowSettings, SettingsMenu()));
            Update(settings, "Cài đặt", "settings", () => AssetIcon("settings.png", "\uE713"), true);
            wanted.Add(settings);
        }

        // A window on its way out of the Dock keeps its old place until it has landed.
        var slots = minimized.ToList();
        foreach (var window in _windows.Where(w => _reserved.Contains(w) && !slots.Contains(w)))
            slots.Insert(Math.Min(_windows.IndexOf(window), slots.Count), window);
        _windows = slots;

        // Like macOS: a divider, then minimized windows, then the Trash at the very end.
        wanted.Add(Get("sep:windows", () => Separator("sep:windows")));
        foreach (var window in slots)
        {
            var key = "win:" + window.Number;
            var item = Get(key, () => Entry(key, () => _shell.Restore(window), WindowMenu(window)));
            var stamp = $"{window.Thumbnail?.GetHashCode()}|{window.IconStamp}";
            Update(item, window.Title, stamp, () => Preview(window), false);
            var reserved = _reserved.Contains(window);
            item.Hidden = reserved;
            item.Element.IsHitTestVisible = !reserved;
            ApplyPresence(item);
            wanted.Add(item);
        }

        var trash = Get("trash", () => Entry("trash", RecycleBin.Open, TrashMenu()));
        Update(trash, "Thùng rác", "trash", () => AssetIcon("trash.png", "\uE74D"), false);
        wanted.Add(trash);

        foreach (var key in _known.Keys.Except(wanted.Select(i => i.Key)).ToList()) _known.Remove(key);
        if (wanted.SequenceEqual(_shown)) return;
        Transition(wanted);
        Relax();
    }

    // ---- changes: items grow in and shrink out, the bar stretches, the others slide over ----

    private readonly record struct DockFrame(double Left, double Scale, double Width, Dictionary<Item, double> Offsets);

    // Where the Dock stands on screen. Viewbox centres it, so the whole bar moves when its width changes.
    private DockFrame? Capture()
    {
        if (Root.XamlRoot is null || _layers.ActualWidth <= 0) return null;
        var left = Root.TransformToVisual(null).TransformPoint(new Point(0, 0)).X;
        var scale = Root.ActualWidth > 0 ? Root.ActualWidth / _layers.ActualWidth : 1;
        var offsets = _shown.Concat(_exiting).Distinct().ToDictionary(i => i, i => (double)i.Element.ActualOffset.X);
        return new DockFrame(left, scale, _layers.ActualWidth, offsets);
    }

    private void Transition(List<Item> wanted)
    {
        var animate = Animated && _primed && Root.XamlRoot is not null;
        var before = animate ? Capture() : null;
        var added = wanted.Where(i => !_shown.Contains(i)).ToList();
        var removed = _shown.Where(i => !wanted.Contains(i)).ToList();

        // Who sits where in the tree now, including items that are still closing.
        var byElement = _shown.Concat(_exiting).Distinct().ToDictionary(i => i.Element);
        var oldOrder = new List<Item>();
        foreach (var child in _items.Children)
            if (child is FrameworkElement element && byElement.TryGetValue(element, out var known))
                oldOrder.Add(known);
        var order = new List<Item>(wanted);
        if (animate)
        {
            // Leaving items keep their place until they have shrunk away.
            foreach (var gone in oldOrder.Where(i => !wanted.Contains(i)))
            {
                var prev = oldOrder.Take(oldOrder.IndexOf(gone)).LastOrDefault(order.Contains);
                order.Insert(prev is null ? 0 : order.IndexOf(prev) + 1, gone);
            }
        }
        else
        {
            foreach (var item in _exiting.Concat(removed)) item.Presence = item.PresenceTo = 0;
            _exiting.Clear();
        }

        for (var i = 0; i < order.Count; i++)
        {
            var element = order[i].Element;
            if (i < _items.Children.Count && ReferenceEquals(_items.Children[i], element)) continue;
            _items.Children.Remove(element);
            _items.Children.Insert(i, element);
        }
        while (_items.Children.Count > order.Count) _items.Children.RemoveAt(order.Count);

        foreach (var item in removed)
        {
            item.TargetScale = 1;
            item.TargetOffset = 0;
            if (!animate) continue;
            if (item.Presence >= 1) item.Natural = item.Element.ActualWidth;
            item.Exiting = true;
            item.Element.IsHitTestVisible = false;
            _exiting.Add(item);
            StartPresence(item, 0, DockMotion.ItemOutSeconds);
        }

        var fresh = new List<Item>();
        foreach (var item in added)
        {
            var wasLeaving = _exiting.Remove(item);
            item.Exiting = false;
            item.Element.IsHitTestVisible = !item.Hidden;
            if (!animate || item.Hidden)
            {
                // A slot held for a window flying in must be open right away: the lamp aims at it.
                item.Presence = item.PresenceTo = 1;
                ApplyPresence(item);
            }
            else if (wasLeaving) StartPresence(item, 1, DockMotion.ItemInSeconds);
            else fresh.Add(item);
        }

        if (fresh.Count > 0)
        {
            // Their natural width is only known once they have been laid out.
            _items.UpdateLayout();
            foreach (var item in fresh)
            {
                item.Natural = item.Element.ActualWidth;
                item.Presence = 0;
                ApplyPresence(item);
                StartPresence(item, 1, DockMotion.ItemInSeconds);
            }
        }

        _shown = wanted;
        _primed = true;
        if (!animate || before is not { } old) return;

        // Whatever the change moved without growing (a swap, a slot opened for a window) starts from where it was.
        _items.UpdateLayout();
        if (Capture() is not { } now) return;
        foreach (var item in _shown)
            if (old.Offsets.TryGetValue(item, out var was))
                item.Shift += (old.Left + old.Scale * was - (now.Left + now.Scale * item.Element.ActualOffset.X)) / now.Scale;

        var oldLeft = old.Left - old.Scale * _flipLeft;
        var oldRight = old.Left + old.Scale * (old.Width + _flipRight);
        _flipLeft = Math.Clamp((now.Left - oldLeft) / now.Scale, -2000, 2000);
        _flipRight = Math.Clamp((oldRight - now.Left) / now.Scale - now.Width, -2000, 2000);
        StartFrames();
    }

    private void StartPresence(Item item, double to, double seconds)
    {
        item.PresenceFrom = item.Presence;
        item.PresenceTo = to;
        item.PresenceStart = _time.Elapsed.TotalSeconds;
        item.PresenceSeconds = Math.Max(0.05, seconds * Math.Abs(to - item.Presence));
        StartFrames();
    }

    private static void ApplyPresence(Item item)
    {
        var element = item.Element;
        var p = Math.Clamp(item.Presence, 0, 1);
        if (p >= 1)
        {
            element.ClearValue(FrameworkElement.WidthProperty);
            element.Margin = new Thickness(Gap, 0, Gap, 0);
            if (item.Rise)
            {
                item.Zoom.TranslateY = 0;
                item.Rise = false;
            }
        }
        else
        {
            element.Width = item.Natural * p;
            element.Margin = new Thickness(Gap * p, 0, Gap * p, 0);
            item.Zoom.TranslateY = (1 - p) * 14; // rises out of, and sinks back into, the bar
            item.Rise = true;
        }
        element.Opacity = item.Hidden ? 0 : p * p;
    }

    /// <summary>Where an item sits, in the coordinates of <paramref name="relativeTo"/>.</summary>
    public Bounds? BoundsOf(string key, UIElement relativeTo)
    {
        if (!_known.TryGetValue(key, out var item)) return null;
        Root.UpdateLayout();
        if (item.Element.ActualWidth <= 0) return null;
        var visual = (FrameworkElement?)item.Visual ?? item.Element;
        var rect = visual.TransformToVisual(relativeTo)
            .TransformBounds(new Rect(0, 0, visual.ActualWidth, visual.ActualHeight));
        // The slot as it will be once the Dock has slid into view.
        return new Bounds(rect.X, rect.Y - _slide.TranslateY, rect.Width, rect.Height);
    }

    public void Bounce(string key)
    {
        if (!_known.TryGetValue(key, out var item)) return;
        // The whole button hops: content moving inside it would be clipped by the button's frame.
        _ = Animator.Run(item.Zoom, 900, t => t,
            t => item.Zoom.TranslateY = -20 * Math.Abs(Math.Sin(t * Math.PI * 3)) * (1 - t));
    }

    // ---- magnification ----

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        _watch.Start();
        if (!Magnify || _shown.Count == 0) return;
        var pointer = e.GetCurrentPoint(_items).Position.X;
        var slots = _shown.Select(i =>
            new DockMath.Slot(i.Element.ActualOffset.X, i.Element.ActualWidth, i.Content != null)).ToList();
        var results = DockMath.Magnify(slots, pointer, MaxScale, Radius, out _targetLeft, out _targetRight);
        for (var i = 0; i < _shown.Count; i++)
            (_shown[i].TargetScale, _shown[i].TargetOffset) = (results[i].Scale, results[i].Offset);
        StartFrames();
    }

    // On the bar (or between it and the screen edge), or on an icon that sticks out above it.
    private bool IsOver(Point point)
    {
        const double slack = 4;
        var bar = OnScreen(_background);
        if (point.X >= bar.Left - slack && point.X <= bar.Right + slack && point.Y >= bar.Top - slack)
            return true;
        return _shown.Any(item =>
        {
            var icon = OnScreen(item.Element);
            return point.X >= icon.Left - slack && point.X <= icon.Right + slack
                && point.Y >= icon.Top - slack && point.Y <= icon.Bottom + slack;
        });
    }

    // Includes the magnification and widening transforms.
    private static Rect OnScreen(FrameworkElement element) => element.TransformToVisual(null)
        .TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

    private void Relax()
    {
        foreach (var item in _shown) (item.TargetScale, item.TargetOffset) = (1, 0);
        _targetLeft = _targetRight = 0;
        StartFrames();
    }

    private void StartFrames()
    {
        if (_animating) return;
        _animating = true;
        _clock.Restart();
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, object e)
    {
        // Frame-rate independent easing towards the targets.
        var now = _time.Elapsed.TotalSeconds;
        var k = 1 - Math.Exp(-_clock.Elapsed.TotalSeconds * 20);
        _clock.Restart();
        var moving = false;
        double Toward(double value, double target)
        {
            if (Math.Abs(target - value) < 0.002) return target;
            moving = true;
            return value + (target - value) * k;
        }

        foreach (var item in _shown.Concat(_exiting).ToList())
        {
            item.Scale = Toward(item.Scale, item.TargetScale);
            item.Offset = Toward(item.Offset, item.TargetOffset);
            item.Shift = Toward(item.Shift, 0);
            item.Zoom.ScaleX = item.Zoom.ScaleY = item.Scale;
            item.Zoom.TranslateX = item.Offset + item.Shift;

            if (item.Presence == item.PresenceTo) continue;
            var t = (now - item.PresenceStart) / item.PresenceSeconds;
            item.Presence = t >= 1
                ? item.PresenceTo
                : Ease.Lerp(item.PresenceFrom, item.PresenceTo,
                    item.PresenceTo > item.PresenceFrom ? DockMotion.Out(t) : Ease.Smooth(t));
            ApplyPresence(item);
            if (item.Presence != item.PresenceTo) moving = true;
            else if (item.Exiting)
            {
                _exiting.Remove(item);
                _items.Children.Remove(item.Element);
            }
        }

        _grewLeft = Toward(_grewLeft, _targetLeft);
        _grewRight = Toward(_grewRight, _targetRight);
        _flipLeft = Toward(_flipLeft, 0);
        _flipRight = Toward(_flipRight, 0);
        var width = _background.ActualWidth;
        if (width > 0)
        {
            var (left, right) = (_grewLeft + _flipLeft, _grewRight + _flipRight);
            _widen.ScaleX = Math.Max(0.01, (width + left + right) / width);
            _widen.TranslateX = -left;
        }

        if (_reveal != _revealTo)
        {
            var elapsed = now - _revealStart;
            _reveal = elapsed >= _revealSeconds
                ? _revealTo
                : DockMotion.Slide(_revealFrom, _revealTo, elapsed, _revealSeconds);
            ApplyReveal();
            if (_reveal != _revealTo) moving = true;
        }

        if (moving) return;
        _animating = false;
        CompositionTarget.Rendering -= OnFrame;
        AlignGlass();
    }

    // ---- items ----

    private Item Get(string key, Func<Item> create) =>
        _known.TryGetValue(key, out var item) ? item : _known[key] = create();

    private static void Update(Item item, string tip, string stamp, Func<FrameworkElement> draw, bool dot)
    {
        ToolTipService.SetToolTip(item.Element, tip);
        if (item.Stamp != stamp)
        {
            item.Stamp = stamp;
            item.Visual!.Child = draw();
        }
        item.Dot!.Opacity = dot ? 1 : 0;
    }

    private Item Entry(string key, Action run, MenuFlyout? menu = null)
    {
        var visual = new Border { MinWidth = IconSize, Height = IconSize };
        var dot = new Ellipse
        {
            Width = 4,
            Height = 4,
            Fill = Ui.Brush(205, 25, 25, 30), // dark: the glass is light now
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var content = new StackPanel { Spacing = 3 };
        content.Children.Add(visual);
        content.Children.Add(dot);
        var button = Ui.Plain(content);
        button.Margin = new Thickness(Gap, 0, Gap, 0);
        button.Click += (_, _) => run();
        if (menu != null)
        {
            // The Dock must not slide away underneath an open menu.
            menu.Opened += (_, _) => _shell.HoldDock(true);
            menu.Closed += (_, _) => _shell.HoldDock(false);
            button.ContextFlyout = menu;
        }
        var item = new Item { Key = key, Element = button, Visual = visual, Dot = dot, Content = content };
        button.RenderTransform = item.Zoom;
        button.RenderTransformOrigin = new Point(0.5, 1); // grow upwards out of the Dock
        return item;
    }

    private static Item Separator(string key)
    {
        var line = new Rectangle
        {
            Width = 1,
            Height = 40,
            Fill = Ui.Brush(70, 20, 20, 26),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Gap, 0, Gap, 0),
        };
        var item = new Item { Key = key, Element = line, Natural = 1 };
        line.RenderTransform = item.Zoom;
        return item;
    }

    // Built each time it opens: the same icon can be pinned one moment and only running the next.
    private MenuFlyout AppMenu(WebApp app)
    {
        var menu = new MenuFlyout();
        void Fill()
        {
            menu.Items.Clear();
            menu.Items.Add(Ui.Item("Mở", () => _shell.Open(app)));
            menu.Items.Add(Ui.Item("Mở thêm cửa sổ", () => _shell.OpenNew(app)));
            menu.Items.Add(Ui.Item("Sửa…", () => _shell.EditApp(app)));
            menu.Items.Add(new MenuFlyoutSeparator());
            if (_shell.IsPinned(app))
            {
                menu.Items.Add(Ui.Item("Chuyển sang trái", () => _shell.MovePinned(app, -1)));
                menu.Items.Add(Ui.Item("Chuyển sang phải", () => _shell.MovePinned(app, 1)));
                menu.Items.Add(Ui.Item("Bỏ ghim khỏi Dock", () => _shell.SetPinned(app, false)));
            }
            else menu.Items.Add(Ui.Item("Ghim vào Dock", () => _shell.SetPinned(app, true)));
        }
        Fill();
        menu.Opening += (_, _) => Fill();
        return menu;
    }

    private MenuFlyout LaunchpadMenu()
    {
        var menu = new MenuFlyout();
        void Fill()
        {
            menu.Items.Clear();
            menu.Items.Add(Ui.Item("Mở Launchpad", _shell.ToggleLaunchpad));
            menu.Items.Add(Ui.Item("Thêm web…", _shell.AddApp));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Ui.Item(_shell.StageManagerOn ? "Tắt Stage Manager" : "Bật Stage Manager",
                _shell.ToggleStageManager));
            menu.Items.Add(Ui.Item("Cài đặt…", _shell.ShowSettings));
        }
        Fill();
        menu.Opening += (_, _) => Fill();
        return menu;
    }

    private MenuFlyout FinderMenu()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Ui.Item("Mở Finder", _shell.OpenFinder));
        menu.Items.Add(Ui.Item("Cửa sổ Finder mới", _shell.OpenFinderNew));
        return menu;
    }

    private static MenuFlyout TrashMenu()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Ui.Item("Mở Thùng rác", RecycleBin.Open));
        return menu;
    }

    private MenuFlyout SettingsMenu()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Ui.Item("Mở Cài đặt", _shell.ShowSettings, keys: "Ctrl+Alt+,"));
        return menu;
    }

    private MenuFlyout WindowMenu(DesktopWindow window)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Ui.Item("Mở lại", () => _shell.Restore(window)));
        menu.Items.Add(Ui.Item("Đóng", () => _shell.Close(window)));
        return menu;
    }

    // A picture in Assets next to the exe (lp.png, finder.png, settings.png); a plain glyph until that file is there.
    private static FrameworkElement AssetIcon(string file, string glyph)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", file);
        if (!File.Exists(path)) return Glyph(glyph);
        return new Image
        {
            Width = IconSize,
            Height = IconSize,
            Stretch = Stretch.Uniform,
            Source = new BitmapImage
            {
                DecodePixelType = DecodePixelType.Logical,
                DecodePixelWidth = (int)Math.Ceiling(IconSize * MaxScale),
                UriSource = new Uri(path),
            },
        };
    }

    private static FrameworkElement Glyph(string glyph) => new Border
    {
        Width = IconSize,
        Height = IconSize,
        CornerRadius = new CornerRadius(11),
        Background = Ui.Brush(165, 52, 52, 60),
        Child = new FontIcon { Glyph = glyph, FontSize = 20, Foreground = Ui.Brush(255, 255, 255, 255) },
    };

    private static FrameworkElement Preview(DesktopWindow window)
    {
        var grid = new Grid { Width = 72, Height = IconSize };
        grid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = window.Thumbnail is { } shot
                ? new ImageBrush { ImageSource = shot, Stretch = Stretch.UniformToFill }
                : Ui.Brush(255, 60, 60, 64),
        });
        var icon = window.CreateIcon(20);
        icon.HorizontalAlignment = HorizontalAlignment.Right;
        icon.VerticalAlignment = VerticalAlignment.Bottom;
        grid.Children.Add(icon);
        return grid;
    }
}

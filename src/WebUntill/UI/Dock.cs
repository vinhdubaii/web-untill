using System.Diagnostics;
using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using Ellipse = Microsoft.UI.Xaml.Shapes.Ellipse;

namespace WebUntill;

/// <summary>Pinned sites, minimized windows and the system buttons, with macOS-style magnification.</summary>
public sealed class Dock
{
    public const double ReservedHeight = 96;
    public const double MaxScale = 1.65;
    private const double Radius = 135;
    private const double IconSize = 46;
    private const double HiddenOffset = 220;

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
    }

    private readonly IShell _shell;
    private readonly Dictionary<string, Item> _known = new();
    private List<Item> _shown = new();
    // Windows flying into or out of their slot: it stays open, but empty, until they land.
    private readonly HashSet<WebWindow> _reserved = new();
    private List<WebWindow> _windows = new(); // the window slots as last shown
    private readonly StackPanel _items = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 8,
        Padding = new Thickness(12, 9, 12, 4),
    };
    private readonly Border _background = new()
    {
        Background = Ui.Brush(215, 40, 40, 44),
        BorderBrush = Ui.Brush(60, 255, 255, 255),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(20),
    };
    private readonly CompositeTransform _widen = new();
    private readonly Stopwatch _clock = new();
    private double _grewLeft, _grewRight, _targetLeft, _targetRight;
    private bool _animating;
    // Exit events are not enough: the last one can come while the pointer is still close to the Dock,
    // and then nothing else arrives. So while it is hovered, look at where the mouse really is.
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(50) };

    /// <summary>The mouse has moved off the Dock and its magnified icons.</summary>
    public event Action? PointerLeft;

    /// <summary>Shrinks the whole Dock when there are more icons than the screen can hold.</summary>
    public Viewbox Root { get; }

    public bool Magnify { get; set; } = true;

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
        var layers = new Grid();
        layers.Children.Add(_background);
        layers.Children.Add(_items);
        Root = new Viewbox
        {
            Child = layers,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16, 0, 16, 8),
            TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(220) },
        };
        Root.PointerEntered += (_, _) => _watch.Start();
        Root.PointerMoved += OnPointerMoved;
        Root.PointerCanceled += (_, _) => Relax();
    }

    public void SetHidden(bool hidden)
    {
        Root.Translation = new Vector3(0, hidden ? (float)HiddenOffset : 0, 0);
        Root.IsHitTestVisible = !hidden;
        if (!hidden) return;
        _watch.Stop();
        Relax();
    }

    public void Reserve(WebWindow window) => _reserved.Add(window);

    public void Release(WebWindow window) => _reserved.Remove(window);

    public void ReleaseAll() => _reserved.Clear();

    // Items are reused between updates so that hover and bounce animations survive.
    public void Rebuild(IReadOnlyList<WebApp> apps, ISet<string> running,
        IReadOnlyList<WebWindow> minimized, bool stageManager)
    {
        var wanted = new List<Item>();

        foreach (var app in apps)
        {
            var item = Get("app:" + app.Id, () => Entry("app:" + app.Id, () => _shell.Open(app), AppMenu(app)));
            Update(item, app.Name, Icons.Stamp(app), () => Icons.Create(app, IconSize), running.Contains(app.Id));
            wanted.Add(item);
        }

        var add = Get("add", () => Entry("add", _shell.AddApp));
        Update(add, "Thêm web", "add", () => Glyph("\uE710"), false);
        wanted.Add(add);

        // A window on its way out of the Dock keeps its old place until it has landed.
        var slots = minimized.ToList();
        foreach (var window in _windows.Where(w => _reserved.Contains(w) && !slots.Contains(w)))
            slots.Insert(Math.Min(_windows.IndexOf(window), slots.Count), window);
        _windows = slots;

        if (slots.Count > 0)
        {
            wanted.Add(Get("sep:windows", () => Separator("sep:windows")));
            foreach (var window in slots)
            {
                var key = "win:" + window.Number;
                var item = Get(key, () => Entry(key, () => _shell.Restore(window), WindowMenu(window)));
                var stamp = $"{window.Thumbnail?.GetHashCode()}|{Icons.Stamp(window.Web)}";
                Update(item, window.Title, stamp, () => Preview(window), false);
                var reserved = _reserved.Contains(window);
                item.Element.Opacity = reserved ? 0 : 1;
                item.Element.IsHitTestVisible = !reserved;
                wanted.Add(item);
            }
        }

        wanted.Add(Get("sep:system", () => Separator("sep:system")));
        var stage = Get("stage", () => Entry("stage", _shell.ToggleStageManager));
        Update(stage, stageManager ? "Tắt Stage Manager" : "Bật Stage Manager", "stage",
            () => Glyph("\uE8A9"), stageManager);
        wanted.Add(stage);
        var settings = Get("settings", () => Entry("settings", _shell.ShowSettings));
        Update(settings, "Cài đặt", "settings", () => Glyph("\uE713"), false);
        wanted.Add(settings);

        foreach (var key in _known.Keys.Except(wanted.Select(i => i.Key)).ToList()) _known.Remove(key);
        if (wanted.SequenceEqual(_shown)) return;
        _shown = wanted;
        _items.Children.Clear();
        foreach (var item in wanted) _items.Children.Add(item.Element);
        Relax();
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
        return new Bounds(rect.X, rect.Y, rect.Width, rect.Height);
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
        Animate();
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
        Animate();
    }

    private void Animate()
    {
        if (_animating) return;
        _animating = true;
        _clock.Restart();
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, object e)
    {
        // Frame-rate independent easing towards the targets.
        var k = 1 - Math.Exp(-_clock.Elapsed.TotalSeconds * 20);
        _clock.Restart();
        var moving = false;
        double Toward(double value, double target)
        {
            if (Math.Abs(target - value) < 0.002) return target;
            moving = true;
            return value + (target - value) * k;
        }

        foreach (var item in _shown)
        {
            item.Scale = Toward(item.Scale, item.TargetScale);
            item.Offset = Toward(item.Offset, item.TargetOffset);
            item.Zoom.ScaleX = item.Zoom.ScaleY = item.Scale;
            item.Zoom.TranslateX = item.Offset;
        }
        _grewLeft = Toward(_grewLeft, _targetLeft);
        _grewRight = Toward(_grewRight, _targetRight);
        var width = _background.ActualWidth;
        if (width > 0)
        {
            _widen.ScaleX = (width + _grewLeft + _grewRight) / width;
            _widen.TranslateX = -_grewLeft;
        }

        if (moving) return;
        _animating = false;
        CompositionTarget.Rendering -= OnFrame;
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
            Fill = Ui.Brush(230, 255, 255, 255),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var content = new StackPanel { Spacing = 3 };
        content.Children.Add(visual);
        content.Children.Add(dot);
        var button = Ui.Plain(content);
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
            Fill = Ui.Brush(70, 255, 255, 255),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var item = new Item { Key = key, Element = line };
        line.RenderTransform = item.Zoom;
        return item;
    }

    private MenuFlyout AppMenu(WebApp app)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Ui.Item("Mở", () => _shell.Open(app)));
        menu.Items.Add(Ui.Item("Mở thêm cửa sổ", () => _shell.OpenNew(app)));
        menu.Items.Add(Ui.Item("Sửa…", () => _shell.EditApp(app)));
        menu.Items.Add(Ui.Item("Chuyển sang trái", () => _shell.MoveApp(app, -1)));
        menu.Items.Add(Ui.Item("Chuyển sang phải", () => _shell.MoveApp(app, 1)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Ui.Item("Xóa khỏi Dock", () => _shell.RemoveApp(app)));
        return menu;
    }

    private MenuFlyout WindowMenu(WebWindow window)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Ui.Item("Mở lại", () => _shell.Restore(window)));
        menu.Items.Add(Ui.Item("Đóng", () => _shell.Close(window)));
        return menu;
    }

    private static FrameworkElement Glyph(string glyph) => new Border
    {
        Width = IconSize,
        Height = IconSize,
        CornerRadius = new CornerRadius(11),
        Background = Ui.Brush(40, 255, 255, 255),
        Child = new FontIcon { Glyph = glyph, FontSize = 20 },
    };

    private static FrameworkElement Preview(WebWindow window)
    {
        var grid = new Grid { Width = 72, Height = IconSize };
        grid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = window.Thumbnail is { } shot
                ? new ImageBrush { ImageSource = shot, Stretch = Stretch.UniformToFill }
                : Ui.Brush(255, 60, 60, 64),
        });
        var icon = Icons.Create(window.Web, 20);
        icon.HorizontalAlignment = HorizontalAlignment.Right;
        icon.VerticalAlignment = VerticalAlignment.Bottom;
        grid.Children.Add(icon);
        return grid;
    }
}

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;

namespace WebUntill;

/// <summary>
/// What every window on the desktop shares: position on the canvas, drag and resize grips,
/// the jelly wobble, the traffic lights and the pictures taken for the Dock and Stage strip.
/// Subclasses decide what is inside the frame.
/// </summary>
public abstract partial class DesktopWindow : Grid
{
    [Flags]
    protected enum Drag { Move = 0, Left = 1, Right = 2, Bottom = 4 }

    private sealed partial class Grip : Grid
    {
        public Grip(InputSystemCursorShape cursor)
        {
            ProtectedCursor = InputSystemCursor.Create(cursor);
            Background = Ui.Clear;
        }
    }

    private readonly List<Grip> _grips = new();
    private readonly Jelly _jelly;

    protected IShell Shell { get; }

    /// <summary>The rounded frame. Subclasses give it a background and a child.</summary>
    protected Border Chrome { get; }

    public int Number { get; }
    public Bounds Bounds { get; set; } = new(0, 0, 900, 600);
    public bool IsZoomed { get; set; }
    public virtual bool IsContentFullScreen => false;
    public DateTime? HiddenSince { get; set; }
    public BitmapImage? Thumbnail { get; protected set; }
    /// <summary>Full-size picture for Magic Lamp, kept only while minimized.</summary>
    public WindowSnapshot? Snapshot { get; set; }
    public bool IsClosing { get; set; }
    /// <summary>Animations move the window through this transform, never through its layout.</summary>
    public CompositeTransform Motion { get; } = new();

    public abstract string Title { get; }
    /// <summary>The Dock item this window belongs to: "app:&lt;id&gt;" or "finder".</summary>
    public abstract string DockKey { get; }
    /// <summary>Changes whenever <see cref="CreateIcon"/> would draw something else.</summary>
    public abstract string IconStamp { get; }
    /// <summary>Never suspend this window in the background.</summary>
    public virtual bool KeepAwake => false;

    protected DesktopWindow(IShell shell, int number)
    {
        Shell = shell;
        Number = number;
        Visibility = Visibility.Collapsed;
        RenderTransform = Motion;
        _jelly = new Jelly(Motion);
        Chrome = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
        };
        Children.Add(Chrome);

        // Clicking anywhere, including inside the page, brings the window forward.
        AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => shell.Focus(this)), true);
        GotFocus += (_, _) => shell.Focus(this);
    }

    public abstract FrameworkElement CreateIcon(double size);

    /// <summary>Pictures for the Stage strip and Dock. Call while the window is still visible.</summary>
    public abstract Task CaptureAsync(bool fullSize = false);

    /// <summary>Gives the keyboard focus to whatever is inside the window.</summary>
    public abstract void FocusContent();

    public virtual void SetFocused(bool focused) =>
        Chrome.BorderBrush = focused ? Ui.Brush(120, 255, 255, 255) : Ui.Brush(50, 255, 255, 255);

    public virtual void Resume() { }

    public virtual Task SuspendAsync() => Task.CompletedTask;

    public virtual void Shutdown() { }

    /// <summary>Remembers where the window is. Returns true when the settings changed.</summary>
    public virtual bool SaveBounds(Settings settings) => false;

    /// <summary>Stops any motion and puts the window back where its layout says.</summary>
    public void ResetMotion()
    {
        Animator.Cancel(this);
        _jelly.Stop();
        Motion.ScaleX = Motion.ScaleY = 1;
        Motion.TranslateX = Motion.TranslateY = 0;
        Opacity = 1;
    }

    /// <summary>Square, borderless and without grips: a page that went full screen.</summary>
    protected void SetFrameless(bool on)
    {
        Chrome.CornerRadius = new CornerRadius(on ? 0 : 10);
        Chrome.BorderThickness = new Thickness(on ? 0 : 1);
        foreach (var grip in _grips) grip.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The three round buttons, same colors and behavior in every window.</summary>
    protected StackPanel CreateTrafficLights(Thickness margin)
    {
        var lights = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = margin,
            VerticalAlignment = VerticalAlignment.Center,
        };
        lights.Children.Add(Light(Ui.Brush(255, 255, 95, 87), "Đóng", () => Shell.Close(this)));
        lights.Children.Add(Light(Ui.Brush(255, 254, 188, 46), "Thu nhỏ xuống Dock", () => Shell.Minimize(this)));
        lights.Children.Add(Light(Ui.Brush(255, 40, 200, 64), "Phóng to / thu lại", () => Shell.ToggleZoom(this)));
        return lights;
    }

    /// <summary>Left, right and bottom edges and the bottom corners. <paramref name="top"/> keeps the side grips off the title area.</summary>
    protected void AddResizeGrips(double top)
    {
        AddGrip(Drag.Left, InputSystemCursorShape.SizeWestEast,
            HorizontalAlignment.Left, VerticalAlignment.Stretch, 6, double.NaN, new(0, top, 0, 12));
        AddGrip(Drag.Right, InputSystemCursorShape.SizeWestEast,
            HorizontalAlignment.Right, VerticalAlignment.Stretch, 6, double.NaN, new(0, top, 0, 12));
        AddGrip(Drag.Bottom, InputSystemCursorShape.SizeNorthSouth,
            HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 6, new(12, 0, 12, 0));
        AddGrip(Drag.Left | Drag.Bottom, InputSystemCursorShape.SizeNortheastSouthwest,
            HorizontalAlignment.Left, VerticalAlignment.Bottom, 12, 12, new(0));
        AddGrip(Drag.Right | Drag.Bottom, InputSystemCursorShape.SizeNorthwestSoutheast,
            HorizontalAlignment.Right, VerticalAlignment.Bottom, 12, 12, new(0));
    }

    private static Button Light(Brush color, string tip, Action run)
    {
        var button = Ui.Plain("", color);
        button.Width = button.Height = 13;
        button.CornerRadius = new CornerRadius(7);
        ToolTipService.SetToolTip(button, tip);
        button.Click += (_, _) => run();
        return button;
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

    /// <summary>Makes <paramref name="handle"/> move the window (Drag.Move) or resize it from one edge.</summary>
    protected void MakeDraggable(FrameworkElement handle, Drag kind)
    {
        Point? start = null;
        Point last = default;
        var origin = Bounds;

        handle.PointerPressed += (_, e) =>
        {
            if (IsZoomed || IsContentFullScreen) return;
            var point = e.GetCurrentPoint(Shell.Surface);
            if (!point.Properties.IsLeftButtonPressed) return;
            origin = Shell.DisplayedBounds(this);
            if (!handle.CapturePointer(e.Pointer)) return;
            start = last = point.Position;
            if (kind != Drag.Move || !Shell.Wobbly) return;
            Animator.Cancel(this);
            _jelly.Grab(point.Position.X - origin.X);
        };
        handle.PointerMoved += (_, e) =>
        {
            if (start is not { } from) return;
            var now = e.GetCurrentPoint(Shell.Surface).Position;
            var (dx, dy) = (now.X - from.X, now.Y - from.Y);
            if (dx == 0 && dy == 0) return;
            Shell.Move(this, Apply(kind, origin, dx, dy));
            if (kind == Drag.Move && Shell.Wobbly) _jelly.Push(now.X - last.X, now.Y - last.Y);
            last = now;
        };
        void End()
        {
            if (start is null) return;
            start = null;
            _jelly.Release();
            Shell.MoveFinished(this);
        }
        handle.PointerReleased += (_, e) => { handle.ReleasePointerCapture(e.Pointer); End(); };
        handle.PointerCaptureLost += (_, _) => End();
    }

    private bool _pointerDragging;

    /// <summary>
    /// Moves the window with the mouse until the button is let go. For a page inside a WebView2: XAML gets no
    /// pointer events there, so the page asks for the move and the mouse is read from Windows frame by frame.
    /// </summary>
    protected void BeginPointerDrag()
    {
        if (_pointerDragging || IsZoomed || IsContentFullScreen || XamlRoot is null) return;
        var scale = XamlRoot.RasterizationScale;
        if (MouseCursor.PositionIn(Shell.Handle, scale) is not { } start) return;
        var origin = Shell.DisplayedBounds(this);
        var last = start;
        var moved = false;
        _pointerDragging = true;
        if (Shell.Wobbly)
        {
            Animator.Cancel(this);
            _jelly.Grab(start.X - origin.X);
        }

        void Step(object? sender, object e)
        {
            var now = MouseCursor.PositionIn(Shell.Handle, scale);
            if (!MouseCursor.IsPrimaryDown() || now is null)
            {
                CompositionTarget.Rendering -= Step;
                _pointerDragging = false;
                _jelly.Release();
                if (moved) Shell.MoveFinished(this);
                return;
            }
            var (dx, dy) = (now.Value.X - start.X, now.Value.Y - start.Y);
            if (dx == 0 && dy == 0) return;
            moved = true;
            Shell.Move(this, origin with { X = origin.X + dx, Y = origin.Y + dy });
            if (Shell.Wobbly) _jelly.Push(now.Value.X - last.X, now.Value.Y - last.Y);
            last = now.Value;
        }
        CompositionTarget.Rendering += Step;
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

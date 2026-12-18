using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace WebUntill;

/// <summary>
/// A scrolling grid or list that only ever creates elements for what is on screen (plus a row of margin),
/// and reuses them while scrolling. Ten thousand files cost the same as fifty.
/// </summary>
public sealed class VirtualPanel
{
    private const double Pad = 12;
    private readonly ScrollViewer _scroll;
    private readonly Canvas _canvas = new() { Background = Ui.Clear };
    private readonly Dictionary<int, FrameworkElement> _live = new();
    private readonly Stack<FrameworkElement> _pool = new();
    private int _count;

    public ScrollViewer Root => _scroll;
    public Canvas Surface => _canvas;
    public bool ListMode { get; private set; }
    public double CellWidth { get; set; } = 128;
    public double CellHeight { get; set; } = 134;
    public double RowHeight { get; set; } = 28;
    public int Count => _count;

    /// <summary>Makes an empty element for the current mode.</summary>
    public Func<bool, FrameworkElement> Create { get; set; } = _ => new Grid();

    /// <summary>Fills an element with item number <c>index</c>.</summary>
    public Action<int, FrameworkElement> Bind { get; set; } = (_, _) => { };

    /// <summary>An element leaves the screen: stop whatever it was loading.</summary>
    public Action<FrameworkElement>? Release { get; set; }

    public int Columns => ListMode ? 1 : Math.Max(1, (int)Math.Floor((Width - 2 * Pad) / CellWidth));

    private double Width => _scroll.ViewportWidth > 0 ? _scroll.ViewportWidth : _scroll.ActualWidth;
    private double ItemHeight => ListMode ? RowHeight : CellHeight;
    private double Margin => ListMode ? 0 : Pad;

    public VirtualPanel()
    {
        _scroll = new ScrollViewer
        {
            Content = _canvas,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            IsTabStop = false,
        };
        _scroll.ViewChanged += (_, _) => Update();
        _scroll.SizeChanged += (_, _) => Relayout();
    }

    public IEnumerable<KeyValuePair<int, FrameworkElement>> Realized => _live;

    public void SetMode(bool list)
    {
        if (ListMode == list) return;
        ListMode = list;
        Clear();
        Relayout();
    }

    public void SetCount(int count)
    {
        _count = count;
        Relayout();
        Refresh();
    }

    public void ScrollToTop() => _scroll.ChangeView(null, 0, null, true);

    /// <summary>Fills every visible element again, e.g. after the selection changed.</summary>
    public void Refresh()
    {
        foreach (var (index, element) in _live) Bind(index, element);
    }

    public void RefreshItem(int index)
    {
        if (_live.TryGetValue(index, out var element)) Bind(index, element);
    }

    public FrameworkElement? ElementAt(int index) => _live.GetValueOrDefault(index);

    public Rect ItemRect(int index)
    {
        if (ListMode) return new Rect(0, index * RowHeight, Width, RowHeight);
        var columns = Columns;
        return new Rect(Pad + index % columns * CellWidth, Pad + index / columns * CellHeight, CellWidth, CellHeight);
    }

    /// <summary>Which item lies at this point of the canvas, or -1.</summary>
    public int HitTest(Point point)
    {
        if (point.X < 0 || point.Y < Margin) return -1;
        int index;
        if (ListMode)
        {
            index = (int)(point.Y / RowHeight);
        }
        else
        {
            var column = (int)Math.Floor((point.X - Pad) / CellWidth);
            if (point.X < Pad || column >= Columns) return -1;
            index = (int)Math.Floor((point.Y - Pad) / CellHeight) * Columns + column;
        }
        return index >= 0 && index < _count ? index : -1;
    }

    public void ScrollIntoView(int index)
    {
        if (index < 0 || index >= _count) return;
        var rect = ItemRect(index);
        var (top, height) = (_scroll.VerticalOffset, _scroll.ViewportHeight);
        if (rect.Top < top) _scroll.ChangeView(null, Math.Max(0, rect.Top - Margin), null, true);
        else if (rect.Bottom > top + height) _scroll.ChangeView(null, rect.Bottom - height + Margin, null, true);
    }

    private void Clear()
    {
        foreach (var element in _live.Values)
        {
            Release?.Invoke(element);
            _canvas.Children.Remove(element);
        }
        _live.Clear();
        _pool.Clear();
    }

    private void Relayout()
    {
        var width = Width;
        if (width <= 0) return;
        _canvas.Width = width;
        var rows = _count == 0 ? 0 : (_count + Columns - 1) / Columns;
        _canvas.Height = rows * ItemHeight + 2 * Margin;
        foreach (var (index, element) in _live) Place(index, element);
        Update();
    }

    private void Place(int index, FrameworkElement element)
    {
        var rect = ItemRect(index);
        Canvas.SetLeft(element, rect.X);
        Canvas.SetTop(element, rect.Y);
        element.Width = rect.Width;
        element.Height = rect.Height;
    }

    private void Update()
    {
        var viewport = _scroll.ViewportHeight;
        if (viewport <= 0 || Width <= 0) return;
        var columns = Columns;
        var firstRow = Math.Max(0, (int)Math.Floor((_scroll.VerticalOffset - Margin) / ItemHeight) - 1);
        var lastRow = (int)Math.Floor((_scroll.VerticalOffset + viewport - Margin) / ItemHeight) + 1;
        var first = firstRow * columns;
        var last = Math.Min(_count - 1, (lastRow + 1) * columns - 1);

        foreach (var index in _live.Keys.Where(i => i < first || i > last || i >= _count).ToList())
        {
            var element = _live[index];
            _live.Remove(index);
            Release?.Invoke(element);
            _canvas.Children.Remove(element);
            _pool.Push(element);
        }
        for (var index = first; index <= last; index++)
        {
            if (_live.ContainsKey(index)) continue;
            var element = _pool.Count > 0 ? _pool.Pop() : Create(ListMode);
            _live[index] = element;
            Place(index, element);
            Bind(index, element);
            _canvas.Children.Add(element);
        }
    }
}

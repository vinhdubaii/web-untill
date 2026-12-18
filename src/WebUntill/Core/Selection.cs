namespace WebUntill;

/// <summary>Which items of a list are selected, with Ctrl and Shift behaving like in Explorer.</summary>
public sealed class Selection
{
    private readonly HashSet<int> _selected = new();

    /// <summary>Where a Shift-range starts.</summary>
    public int Anchor { get; private set; } = -1;

    /// <summary>The item the keyboard moves from.</summary>
    public int Active { get; private set; } = -1;

    public int Count => _selected.Count;

    public bool Contains(int index) => _selected.Contains(index);

    public IReadOnlyList<int> Indices => _selected.OrderBy(i => i).ToList();

    public void Clear()
    {
        _selected.Clear();
        Anchor = Active = -1;
    }

    public void Add(int index)
    {
        _selected.Add(index);
        if (Anchor < 0) Anchor = Active = index;
    }

    /// <summary>A click or an arrow key landing on <paramref name="index"/>.</summary>
    public void Click(int index, bool ctrl, bool shift)
    {
        if (index < 0) return;
        if (shift && Anchor >= 0)
        {
            if (!ctrl) _selected.Clear();
            for (var i = Math.Min(Anchor, index); i <= Math.Max(Anchor, index); i++) _selected.Add(i);
            Active = index;
            return;
        }
        if (ctrl)
        {
            if (!_selected.Remove(index)) _selected.Add(index);
        }
        else
        {
            _selected.Clear();
            _selected.Add(index);
        }
        Anchor = Active = index;
    }

    public void SelectAll(int count)
    {
        _selected.Clear();
        for (var i = 0; i < count; i++) _selected.Add(i);
        Anchor = count > 0 ? 0 : -1;
        Active = count - 1;
    }
}

namespace WebUntill;

public sealed class Stage
{
    public int Id { get; init; }
    public List<int> Windows { get; } = new();
}

/// <summary>
/// Which windows exist, how they are grouped, which are visible and their z-order.
/// No UI types here so it can be tested anywhere.
/// </summary>
public sealed class StageModel
{
    private readonly List<Stage> _stages = new();
    private readonly List<int> _order = new(); // back to front
    private readonly Dictionary<int, int> _minimized = new(); // window -> stage it came from
    private readonly List<int> _minimizedOrder = new();
    private int _nextStage = 1;
    private int? _active;

    /// <summary>Stage Manager. When off, every window that is not minimized is visible.</summary>
    public bool Enabled { get; set; } = true;

    public IReadOnlyList<Stage> Stages => _stages;
    public Stage? Active => _stages.FirstOrDefault(s => s.Id == _active);
    public IReadOnlyList<int> Minimized => _minimizedOrder;
    /// <summary>Every window of this model, minimized ones too, back to front.</summary>
    public IReadOnlyList<int> All => _order;
    public int? Focused => _order.Where(IsVisible).Select(w => (int?)w).LastOrDefault();

    public bool Has(int window) => _order.Contains(window);
    public Stage? StageOf(int window) => _stages.FirstOrDefault(s => s.Windows.Contains(window));
    public bool IsMinimized(int window) => _minimized.ContainsKey(window);
    public bool IsVisible(int window) =>
        !IsMinimized(window) && (!Enabled ? StageOf(window) != null : Active?.Windows.Contains(window) == true);
    public int ZIndex(int window) => _order.IndexOf(window);

    public IEnumerable<int> Visible => _order.Where(IsVisible);
    public IEnumerable<Stage> Inactive => Enabled ? _stages.Where(s => s.Id != _active) : Enumerable.Empty<Stage>();

    /// <summary>A new window gets its own stage, or joins the stage of <paramref name="opener"/>.</summary>
    public void Add(int window, int? opener = null)
    {
        var stage = opener is int o ? StageOf(o) : null;
        stage ??= NewStage();
        stage.Windows.Add(window);
        _active = stage.Id;
        Raise(window);
    }

    public void Focus(int window)
    {
        if (IsMinimized(window)) { Restore(window); return; }
        if (StageOf(window) is not { } stage) return;
        _active = stage.Id;
        Raise(window);
    }

    public void Activate(int stageId)
    {
        if (_stages.All(s => s.Id != stageId)) return;
        _active = stageId;
        // Bring the group forward so it stays on top when Stage Manager is turned off.
        var windows = _order.Where(w => Active!.Windows.Contains(w)).ToList();
        foreach (var window in windows) Raise(window);
    }

    public void Minimize(int window)
    {
        if (StageOf(window) is not { } stage) return;
        stage.Windows.Remove(window);
        _minimized[window] = stage.Id;
        _minimizedOrder.Add(window);
        DropIfEmpty(stage);
    }

    public void Restore(int window)
    {
        if (!_minimized.Remove(window, out var origin)) return;
        _minimizedOrder.Remove(window);
        var stage = _stages.FirstOrDefault(s => s.Id == origin) ?? NewStage();
        stage.Windows.Add(window);
        _active = stage.Id;
        Raise(window);
    }

    public void Close(int window)
    {
        _order.Remove(window);
        _minimized.Remove(window);
        _minimizedOrder.Remove(window);
        if (StageOf(window) is not { } stage) return;
        stage.Windows.Remove(window);
        DropIfEmpty(stage);
    }

    /// <summary>Moves every window of another stage into the current one.</summary>
    public void Merge(int stageId)
    {
        var source = _stages.FirstOrDefault(s => s.Id == stageId);
        var target = Active;
        if (source is null || source == target) return;
        if (target is null) { Activate(stageId); return; }
        target.Windows.AddRange(source.Windows);
        _stages.Remove(source);
        foreach (var window in _order.Where(w => source.Windows.Contains(w)).ToList()) Raise(window);
    }

    /// <summary>Splits one window out of its group into a stage of its own.</summary>
    public void Detach(int window)
    {
        if (StageOf(window) is not { } stage || stage.Windows.Count < 2) return;
        stage.Windows.Remove(window);
        var own = NewStage();
        own.Windows.Add(window);
        _active = own.Id;
        Raise(window);
    }

    private Stage NewStage()
    {
        var stage = new Stage { Id = _nextStage++ };
        _stages.Add(stage);
        return stage;
    }

    private void DropIfEmpty(Stage stage)
    {
        if (stage.Windows.Count > 0) return;
        _stages.Remove(stage);
        if (_active == stage.Id) _active = null; // show the bare desktop, like macOS
    }

    private void Raise(int window)
    {
        _order.Remove(window);
        _order.Add(window);
    }
}

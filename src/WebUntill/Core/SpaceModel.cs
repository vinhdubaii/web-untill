namespace WebUntill;

/// <summary>One virtual desktop. It has its own windows and its own Stage Manager groups.</summary>
public sealed class Space
{
    public int Id { get; init; }
    public StageModel Stage { get; } = new();
}

/// <summary>
/// The desktops (Spaces) and which one is showing. Every window belongs to exactly one Space.
/// No UI types here so it can be tested anywhere.
/// </summary>
public sealed class SpaceModel
{
    public const int Max = 12;

    private readonly List<Space> _spaces = new();
    private int _nextId = 1;
    private int _active;
    private bool _stageManager;

    public SpaceModel(int count = 1, bool stageManager = true)
    {
        _stageManager = stageManager;
        for (var i = 0; i < Math.Clamp(count, 1, Max); i++) Create();
    }

    public IReadOnlyList<Space> Spaces => _spaces;
    public int ActiveIndex => _active;
    public Space Active => _spaces[_active];

    /// <summary>The Stage Manager groups of the Space that is showing.</summary>
    public StageModel Stage => Active.Stage;

    public bool CanAdd => _spaces.Count < Max;
    public bool CanRemove => _spaces.Count > 1;

    /// <summary>Stage Manager is one switch for every Space.</summary>
    public bool StageManager
    {
        get => _stageManager;
        set
        {
            _stageManager = value;
            foreach (var space in _spaces) space.Stage.Enabled = value;
        }
    }

    public int IndexOf(Space space) => _spaces.IndexOf(space);

    public Space? SpaceOf(int window) => _spaces.FirstOrDefault(s => s.Stage.Has(window));

    /// <summary>Shows another Space. False when there is no such Space or it is showing already.</summary>
    public bool Switch(int index)
    {
        if (index < 0 || index >= _spaces.Count || index == _active) return false;
        _active = index;
        return true;
    }

    /// <summary>A new, empty Space at the end. Null when there are already <see cref="Max"/>.</summary>
    public Space? Add() => CanAdd ? Create() : null;

    /// <summary>
    /// A new window goes to the Space that is showing, or to the Space of the window that opened it
    /// (a page can open a popup while another Space is in front).
    /// </summary>
    public Space AddWindow(int window, int? opener = null)
    {
        var space = (opener is int o ? SpaceOf(o) : null) ?? Active;
        space.Stage.Add(window, opener);
        return space;
    }

    public void Close(int window) => SpaceOf(window)?.Stage.Close(window);

    /// <summary>Moves a window to another Space. It keeps being minimized if it was.</summary>
    public bool MoveWindow(int window, int index)
    {
        if (index < 0 || index >= _spaces.Count) return false;
        var from = SpaceOf(window);
        var to = _spaces[index];
        if (from is null || from == to) return false;
        var minimized = from.Stage.IsMinimized(window);
        from.Stage.Close(window);
        to.Stage.Add(window);
        if (minimized) to.Stage.Minimize(window);
        return true;
    }

    /// <summary>
    /// Removes a Space. Its windows move to the Space before it (or after it, for the first one), like macOS.
    /// Returns the Space that took them over, or null when it was the only one.
    /// </summary>
    public Space? Remove(int index)
    {
        if (!CanRemove || index < 0 || index >= _spaces.Count) return null;
        var removed = _spaces[index];
        var target = _spaces[index > 0 ? index - 1 : 1];
        var showing = Active == removed ? target : Active;
        foreach (var window in removed.Stage.All.ToList())
        {
            var minimized = removed.Stage.IsMinimized(window);
            target.Stage.Add(window);
            if (minimized) target.Stage.Minimize(window);
        }
        _spaces.RemoveAt(index);
        _active = _spaces.IndexOf(showing);
        return target;
    }

    private Space Create()
    {
        var space = new Space { Id = _nextId++ };
        space.Stage.Enabled = _stageManager;
        _spaces.Add(space);
        return space;
    }
}

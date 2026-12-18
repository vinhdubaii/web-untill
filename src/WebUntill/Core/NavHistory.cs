namespace WebUntill;

/// <summary>Back and forward through the places a window has been, like a browser.</summary>
public sealed class NavHistory<T> where T : notnull
{
    private const int Limit = 100;
    private readonly List<T> _items = new();
    private int _index = -1;

    public bool CanGoBack => _index > 0;
    public bool CanGoForward => _index >= 0 && _index < _items.Count - 1;

    public T Current => _index >= 0 ? _items[_index] : throw new InvalidOperationException("Nowhere yet");

    public bool HasCurrent => _index >= 0;

    /// <summary>Goes somewhere new. What was ahead of the current place is forgotten.</summary>
    public void Go(T place)
    {
        if (_index >= 0 && EqualityComparer<T>.Default.Equals(_items[_index], place)) return;
        if (_index < _items.Count - 1) _items.RemoveRange(_index + 1, _items.Count - _index - 1);
        _items.Add(place);
        if (_items.Count > Limit) _items.RemoveAt(0);
        _index = _items.Count - 1;
    }

    public bool Back()
    {
        if (!CanGoBack) return false;
        _index--;
        return true;
    }

    public bool Forward()
    {
        if (!CanGoForward) return false;
        _index++;
        return true;
    }
}

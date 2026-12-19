using System.Diagnostics;
using Microsoft.UI.Xaml.Media;

namespace WebUntill;

/// <summary>
/// The light version of Wobbly Windows: the live window leans and stretches on a spring while it is
/// dragged. The page keeps running because nothing is replaced by a picture.
/// </summary>
public sealed class Jelly
{
    private readonly CompositeTransform _transform;
    private readonly Stopwatch _clock = new();
    private Spring _lean;
    private Spring _stretch;
    private double _dx, _dy;
    private bool _running, _holding;

    public Jelly(CompositeTransform transform) => _transform = transform;

    /// <summary>The wobble is over and the window is back to normal.</summary>
    public event Action? Stopped;

    /// <param name="grabX">Where the title bar was grabbed; that spot stays under the pointer.</param>
    public void Grab(double grabX)
    {
        _transform.CenterX = grabX;
        _transform.CenterY = 0;
        _holding = true;
        if (_running) return;
        _running = true;
        _clock.Restart();
        CompositionTarget.Rendering += OnFrame;
    }

    public void Push(double dx, double dy)
    {
        _dx += dx;
        _dy += dy;
    }

    public void Release() => _holding = false;

    public void Stop()
    {
        var wasRunning = _running;
        if (wasRunning) CompositionTarget.Rendering -= OnFrame;
        _running = _holding = false;
        _lean = default;
        _stretch = default;
        _dx = _dy = 0;
        _transform.SkewX = 0;
        _transform.ScaleY = 1;
        _transform.CenterX = _transform.CenterY = 0;
        if (wasRunning) Stopped?.Invoke();
    }

    private void OnFrame(object? sender, object e)
    {
        var seconds = _clock.Elapsed.TotalSeconds;
        if (seconds < 0.001) return;
        _clock.Restart();

        // Pointer speed sets how far the spring is pulled. The bottom trails behind the title bar.
        var lean = Math.Clamp(-_dx / seconds * 0.004, -7, 7);
        var stretch = Math.Clamp(_dy / seconds * 0.02, -4, 4);
        _dx = _dy = 0;
        _lean.Step(lean, seconds);
        _stretch.Step(stretch, seconds);
        _transform.SkewX = _lean.Value;
        _transform.ScaleY = 1 + _stretch.Value / 100;

        if (!_holding && _lean.IsAtRest && _stretch.IsAtRest) Stop();
    }
}

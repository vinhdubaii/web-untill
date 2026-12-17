using System.Diagnostics;
using Microsoft.UI.Xaml.Media;

namespace WebUntill;

/// <summary>A tiny per-frame tween engine. One running tween per key.</summary>
public static class Animator
{
    private sealed class Tween
    {
        public required object Key;
        public required double Milliseconds;
        public required Func<double, double> Easing;
        public required Action<double> Step;
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        public readonly TaskCompletionSource Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static readonly List<Tween> Running = new();
    private static bool _hooked;

    /// <summary>Calls <paramref name="step"/> every frame with eased progress from 0 to 1.</summary>
    public static async Task Run(object key, double milliseconds, Func<double, double> easing, Action<double> step)
    {
        Cancel(key);
        var tween = new Tween { Key = key, Milliseconds = milliseconds, Easing = easing, Step = step };
        step(easing(0));
        Running.Add(tween);
        if (!_hooked)
        {
            _hooked = true;
            CompositionTarget.Rendering += OnFrame;
        }
        // Frames can stop (screen off, window hidden); never leave a caller waiting.
        if (await Task.WhenAny(tween.Done.Task, Task.Delay((int)milliseconds + 600)) != tween.Done.Task
            && Running.Remove(tween))
            step(easing(1));
    }

    public static void Cancel(object key)
    {
        foreach (var tween in Running.Where(t => ReferenceEquals(t.Key, key)).ToList())
        {
            Running.Remove(tween);
            tween.Done.TrySetResult();
        }
    }

    private static void OnFrame(object? sender, object e)
    {
        foreach (var tween in Running.ToList())
        {
            if (!Running.Contains(tween)) continue;
            var t = Math.Min(1, tween.Clock.Elapsed.TotalMilliseconds / tween.Milliseconds);
            try
            {
                tween.Step(tween.Easing(t));
            }
            catch (Exception ex)
            {
                Log.Error("animation", ex);
                t = 1;
            }
            if (t < 1) continue;
            Running.Remove(tween);
            tween.Done.TrySetResult();
        }
        if (Running.Count > 0) return;
        _hooked = false;
        CompositionTarget.Rendering -= OnFrame;
    }
}

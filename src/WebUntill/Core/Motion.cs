namespace WebUntill;

public static class Ease
{
    public static double OutCubic(double t) => 1 - Math.Pow(1 - t, 3);
    public static double Smooth(double t) => t * t * (3 - 2 * t);
    /// <summary>Half a cosine wave: slow, fast, slow.</summary>
    public static double Cosine(double t) => (1 - Math.Cos(Math.PI * t)) / 2;
    /// <summary>Overshoots a little before settling.</summary>
    public static double OutBack(double t)
    {
        const double s = 1.1;
        var u = t - 1;
        return 1 + (s + 1) * u * u * u + s * u * u;
    }
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;
}

/// <summary>macOS-style Dock magnification.</summary>
public static class DockMath
{
    public readonly record struct Slot(double Left, double Width, bool Grows);
    public readonly record struct Result(double Scale, double Offset);

    /// <param name="grewLeft">How far the Dock's left edge moves outwards.</param>
    /// <param name="grewRight">How far the right edge moves outwards.</param>
    public static Result[] Magnify(IReadOnlyList<Slot> slots, double pointer, double max, double radius,
        out double grewLeft, out double grewRight)
    {
        var scales = new double[slots.Count];
        var extra = new double[slots.Count];
        double total = 0, anchor = 0;
        for (var i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            var distance = Math.Abs(slot.Left + slot.Width / 2 - pointer);
            scales[i] = slot.Grows && distance < radius
                ? 1 + (max - 1) * (Math.Cos(Math.PI * distance / radius) + 1) / 2
                : 1;
            extra[i] = slot.Width * (scales[i] - 1);
            total += extra[i];
            // Keeps whatever is under the pointer from sliding away as its neighbours grow.
            anchor += extra[i] * Math.Clamp((pointer - slot.Left) / Math.Max(1, slot.Width), 0, 1);
        }

        var results = new Result[slots.Count];
        double before = 0;
        for (var i = 0; i < slots.Count; i++)
        {
            results[i] = new Result(scales[i], before + extra[i] / 2 - anchor);
            before += extra[i];
        }
        grewLeft = anchor;
        grewRight = total - anchor;
        return results;
    }
}

/// <summary>
/// Shape of the Magic Lamp effect: a window poured into a Dock slot.
/// UI/Genie.hlsl draws it pixel by pixel; the side curve there must match <see cref="Sides"/>.
/// </summary>
public static class Genie
{
    private const double BendEnd = 0.35;    // the sides have finished bending into a funnel
    private const double SlideStart = 0.25; // the window starts down, slightly before that
    private const double FadeStart = 0.75;
    private const double EndOpacity = 0.15;

    /// <summary>The poured window at one moment. <c>Pinch</c> is how far the sides have bent.</summary>
    public readonly record struct Frame(double Top, double Bottom, double Pinch, double Opacity);

    public static Frame At(Bounds window, Bounds slot, double t)
    {
        var pinch = Ease.Cosine(Phase(t, 0, BendEnd));
        var slide = Ease.Cosine(Phase(t, SlideStart, 1));
        return new Frame(
            Ease.Lerp(window.Y, slot.Y, slide),
            Ease.Lerp(window.Y + window.Height, slot.Y + slot.Height, pinch),
            pinch,
            Ease.Lerp(1, EndOpacity, Phase(t, FadeStart, 1)));
    }

    /// <summary>Left and right side of the funnel at screen height <paramref name="y"/>.</summary>
    public static (double Left, double Right) Sides(Bounds window, Bounds slot, double pinch, double y)
    {
        // An S-curve from the window's width at its top edge to the slot's width at the Dock.
        var depth = Math.Clamp((y - window.Y) / Math.Max(1, slot.Y - window.Y), 0, 1);
        var pull = pinch * Ease.Cosine(depth);
        return (Ease.Lerp(window.X, slot.X, pull),
            Ease.Lerp(window.X + window.Width, slot.X + slot.Width, pull));
    }

    private static double Phase(double t, double from, double to) => Math.Clamp((t - from) / (to - from), 0, 1);
}

/// <summary>Damped spring, used for the wobble while dragging.</summary>
public struct Spring
{
    public double Value;
    public double Velocity;

    public void Step(double target, double seconds, double stiffness = 220, double damping = 11)
    {
        // Small fixed steps stay stable when a frame arrives late.
        for (var left = Math.Min(seconds, 0.1); left > 0; left -= 0.004)
        {
            var dt = Math.Min(left, 0.004);
            Velocity += (stiffness * (target - Value) - damping * Velocity) * dt;
            Value += Velocity * dt;
        }
    }

    public readonly bool IsAtRest => Math.Abs(Value) < 0.02 && Math.Abs(Velocity) < 0.1;
}

/// <summary>Timing of the Dock sliding in and out, and of its items growing and shrinking.</summary>
public static class DockMotion
{
    public const double ShowSeconds = 0.38;
    public const double HideSeconds = 0.28;
    public const double ItemInSeconds = 0.34;
    public const double ItemOutSeconds = 0.22;
    /// <summary>How long the pointer has to rest on the screen edge to bring the Dock back over a full-screen page.</summary>
    public const double FullScreenPushSeconds = 0.45;

    /// <summary>Quintic ease-out: fast start, very soft landing.</summary>
    public static double Out(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 5);

    /// <summary>Ease-in-out for retracting.</summary>
    public static double InOut(double t) => Ease.Cosine(Math.Clamp(t, 0, 1));

    /// <summary>
    /// Where a slide that was aimed at <paramref name="to"/> now stands, after <paramref name="elapsed"/> seconds.
    /// A change of direction starts from the current position, so the Dock never jumps.
    /// </summary>
    public static double Slide(double from, double to, double elapsed, double seconds)
    {
        var t = seconds <= 0 ? 1 : Math.Clamp(elapsed / seconds, 0, 1);
        return Ease.Lerp(from, to, to > from ? Out(t) : InOut(t));
    }

    /// <summary>Seconds a slide from <paramref name="from"/> to <paramref name="to"/> should take (partial slides are shorter).</summary>
    public static double SlideSeconds(double from, double to) =>
        Math.Abs(to - from) * (to > from ? ShowSeconds : HideSeconds);
}

/// <summary>Whether the Dock is out of sight, given the settings and what is on screen.</summary>
public static class DockVisibility
{
    /// <param name="autoHide">Auto-hide mode (otherwise Always Show).</param>
    /// <param name="hideInFullScreen">Hide over full-screen pages.</param>
    /// <param name="fullScreen">A page is full screen right now.</param>
    /// <param name="revealed">The pointer asked for the Dock (edge, hover) and it has not been dismissed.</param>
    public static bool IsHidden(bool autoHide, bool hideInFullScreen, bool fullScreen, bool revealed) =>
        ((hideInFullScreen && fullScreen) || autoHide) && !revealed;

    /// <summary>Screen height the Dock takes from windows: nothing when it hides itself.</summary>
    public static double Reserved(bool autoHide, double height) => autoHide ? 0 : height;
}

/// <summary>Release numbers like 26.12.3 (year.month.build), as produced by scripts/next-version.sh.</summary>
public static class ReleaseVersion
{
    /// <summary>Parses "26.12.3", "v26.12.3" and "26.12.3+abc"; null when it is not a version.</summary>
    public static Version? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var core = text.Trim().TrimStart('v', 'V');
        var cut = core.IndexOfAny(new[] { '+', '-', ' ' });
        if (cut >= 0) core = core[..cut];
        var parts = core.Split('.');
        if (parts.Length is < 2 or > 4 || !parts.All(p => p.Length > 0 && p.All(char.IsAsciiDigit))) return null;
        try
        {
            return Version.Parse(core);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            return null;
        }
    }

    public static bool IsNewer(string? candidate, string? current) =>
        Parse(candidate) is { } a && Parse(current) is { } b && a > b;
}

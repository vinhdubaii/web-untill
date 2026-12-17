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

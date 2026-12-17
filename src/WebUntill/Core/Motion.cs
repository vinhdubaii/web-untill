namespace WebUntill;

public static class Ease
{
    public static double OutCubic(double t) => 1 - Math.Pow(1 - t, 3);
    public static double Smooth(double t) => t * t * (3 - 2 * t);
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

/// <summary>Shape of the Magic Lamp effect: a window poured into a Dock icon.</summary>
public static class Genie
{
    /// <summary>
    /// Where the horizontal slice between <paramref name="v0"/> and <paramref name="v1"/>
    /// (fractions of the window height) is at time <paramref name="t"/>.
    /// </summary>
    public static Bounds Slice(Bounds window, Bounds icon, double t, double v0, double v1)
    {
        var squeeze = Ease.Smooth(Math.Clamp(t / 0.5, 0, 1));
        var slide = Math.Clamp((t - 0.2) / 0.8, 0, 1);
        slide *= slide;

        var top = Ease.Lerp(window.Y, icon.Y, slide);
        var bottom = Ease.Lerp(window.Y + window.Height, icon.Y + icon.Height, squeeze);
        var y0 = Ease.Lerp(top, bottom, v0);
        var y1 = Ease.Lerp(top, bottom, v1);

        // The funnel: slices nearer the Dock are pulled in harder.
        var depth = ((y0 + y1) / 2 - window.Y) / Math.Max(1, icon.Y - window.Y);
        var pull = squeeze * Ease.Smooth(Math.Clamp(depth, 0, 1));
        var left = Ease.Lerp(window.X, icon.X, pull);
        var right = Ease.Lerp(window.X + window.Width, icon.X + icon.Width, pull);
        return new Bounds(left, y0, Math.Max(1, right - left), Math.Max(0.1, y1 - y0));
    }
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

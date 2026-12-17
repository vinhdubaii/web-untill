using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;

namespace WebUntill;

/// <summary>Pictures of a window: the XAML title bar and the web page are captured separately.</summary>
public sealed record WindowSnapshot(ImageSource Title, ImageSource Body, double TitleHeight);

/// <summary>
/// WebView2 content cannot be bent, so a picture of the window is cut into thin slices
/// and the slices are poured into the Dock icon.
/// </summary>
public static class MagicLamp
{
    private const int TitleSlices = 3;
    private const int BodySlices = 45;
    private const double Milliseconds = 520;

    private sealed record Slice(Rectangle Shape, CompositeTransform Move, double V0, double V1, double Height);

    public static async Task RunAsync(Canvas layer, WindowSnapshot snapshot, Bounds window, Bounds icon,
        bool restoring, Action whenCovered)
    {
        var slices = new List<Slice>();
        var split = Math.Clamp(snapshot.TitleHeight / Math.Max(1, window.Height), 0, 0.5);
        Add(slices, snapshot.Title, window, 0, split, TitleSlices);
        Add(slices, snapshot.Body, window, split, 1, BodySlices);

        void Place(double t)
        {
            foreach (var slice in slices)
            {
                var r = Genie.Slice(window, icon, t, slice.V0, slice.V1);
                slice.Move.TranslateX = r.X;
                slice.Move.TranslateY = r.Y;
                slice.Move.ScaleX = r.Width / window.Width;
                // A hair of overlap hides the seams between slices.
                slice.Move.ScaleY = (r.Height + 0.7) / slice.Height;
            }
        }

        try
        {
            Place(restoring ? 1 : 0);
            foreach (var slice in slices) layer.Children.Add(slice.Shape);
            await Task.Delay(34); // let the slices reach the screen before the real window goes
            if (!restoring) whenCovered();
            await Animator.Run(layer, Milliseconds, x => x, x => Place(restoring ? 1 - x : x));
            if (restoring)
            {
                whenCovered();
                await Task.Delay(34);
            }
        }
        finally
        {
            foreach (var slice in slices) layer.Children.Remove(slice.Shape);
        }
    }

    private static void Add(List<Slice> slices, ImageSource source, Bounds window, double from, double to, int count)
    {
        var height = window.Height * (to - from) / count;
        for (var i = 0; i < count; i++)
        {
            var move = new CompositeTransform();
            var shape = new Rectangle
            {
                Width = window.Width,
                Height = Math.Max(0.1, height),
                RenderTransform = move,
                Fill = new ImageBrush
                {
                    ImageSource = source,
                    Stretch = Stretch.Fill,
                    // Shows only band i of the picture.
                    RelativeTransform = new CompositeTransform { ScaleY = count, TranslateY = -i },
                },
            };
            var v0 = from + (to - from) * i / count;
            var v1 = from + (to - from) * (i + 1) / count;
            slices.Add(new Slice(shape, move, v0, v1, Math.Max(0.1, height)));
        }
    }
}

using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Color = Windows.UI.Color;

namespace WebUntill;

/// <summary>
/// Pictures of a minimized window, kept in ordinary memory until it comes back:
/// the XAML title bar as raw pixels and the web page as a PNG. GPU textures only exist while animating.
/// A window without a separate title bar (Finder) has <c>TitleHeight</c> 0 and one PNG of the whole window.
/// </summary>
public sealed record WindowSnapshot(byte[] TitlePixels, int TitleWidth, int TitlePixelHeight,
    double TitleHeight, byte[] Page);

/// <summary>
/// WebView2 content cannot be bent, so a picture of the window is bent instead,
/// by a pixel shader that draws the whole funnel in one pass.
/// </summary>
public static class MagicLamp
{
    private const double Milliseconds = 560;
    private const float CornerRadius = 10; // same as the frame of DesktopWindow

    private static readonly Lazy<byte[]> Shader = new(LoadShader);

    /// <summary>Compiles the shader ahead of time, so the first minimize does not wait for it.</summary>
    public static void Warm() => Task.Run(() =>
    {
        try
        {
            _ = Shader.Value;
        }
        catch (Exception ex)
        {
            Log.Error("genie shader", ex);
        }
    });

    /// <summary>False when the effect could not be drawn, so the caller can animate another way.</summary>
    public static async Task<bool> RunAsync(Canvas layer, WindowSnapshot snapshot, Bounds window, Bounds slot,
        bool restoring, Action whenCovered)
    {
        CanvasControl? canvas = null;
        CanvasRenderTarget? picture = null;
        PixelShaderEffect? effect = null;
        try
        {
            var scale = layer.XamlRoot.RasterizationScale;
            var dpi = (float)(96 * scale);
            var device = CanvasDevice.GetSharedDevice();
            var screen = new Size(layer.ActualWidth, layer.ActualHeight);
            picture = await ComposeAsync(device, snapshot, new Size(window.Width, window.Height), screen, dpi);

            // The shader works in physical pixels, snapped like XAML snaps the real window.
            var from = Pixels(window, scale);
            var to = Pixels(slot, scale);
            effect = new PixelShaderEffect(Shader.Value)
            {
                Source1 = picture,
                Source1Mapping = SamplerCoordinateMapping.Unknown, // the shader may read anywhere
            };
            effect.Properties["windowRect"] = Vector(from);
            effect.Properties["slotRect"] = Vector(to);

            var failed = false;
            var drawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var area = new Rect(0, 0, screen.Width, screen.Height);
            var shader = effect;
            var control = new CanvasControl { UseSharedDevice = true, Width = screen.Width, Height = screen.Height };
            canvas = control;
            control.Draw += (_, args) =>
            {
                try
                {
                    args.DrawingSession.DrawImage(shader, area, area);
                }
                catch (Exception ex)
                {
                    failed = true;
                    Log.Error("genie draw", ex);
                }
                drawn.TrySetResult();
            };

            void Show(double t)
            {
                var frame = Genie.At(from, to, t);
                shader.Properties["span"] = new Vector2((float)frame.Top, (float)frame.Bottom);
                shader.Properties["pinch"] = (float)frame.Pinch;
                shader.Properties["opacity"] = (float)frame.Opacity;
                control.Invalidate();
            }

            Show(restoring ? 1 : 0);
            layer.Children.Add(control);
            if (await Task.WhenAny(drawn.Task, Task.Delay(500)) != drawn.Task || failed) return false;

            if (!restoring)
            {
                await Task.Delay(34); // let the copy reach the screen before the real window goes
                whenCovered();
            }
            await Animator.Run(layer, Milliseconds, x => x, x => Show(restoring ? 1 - x : x));
            if (restoring)
            {
                whenCovered();
                await Task.Delay(34);
            }
            return !failed;
        }
        catch (Exception ex)
        {
            Log.Error("genie", ex);
            return false;
        }
        finally
        {
            // Free the textures as soon as the effect ends.
            if (canvas != null)
            {
                layer.Children.Remove(canvas);
                canvas.RemoveFromVisualTree();
            }
            effect?.Dispose();
            picture?.Dispose();
            if (picture != null) CanvasDevice.GetSharedDevice().Trim();
        }
    }

    // The texture the shader reads: the window at the top left of a surface at least as big as the screen.
    private static async Task<CanvasRenderTarget> ComposeAsync(CanvasDevice device, WindowSnapshot snapshot,
        Size window, Size screen, float dpi)
    {
        using var stream = new MemoryStream(snapshot.Page).AsRandomAccessStream();
        using var page = await CanvasBitmap.LoadAsync(device, stream, dpi);
        var hasTitle = snapshot.TitleHeight > 0 && snapshot.TitlePixels.Length > 0;
        using var title = hasTitle
            ? CanvasBitmap.CreateFromBytes(device, snapshot.TitlePixels, snapshot.TitleWidth,
                snapshot.TitlePixelHeight, DirectXPixelFormat.B8G8R8A8UIntNormalized, dpi)
            : null;
        var titleHeight = hasTitle ? snapshot.TitleHeight : 0;

        var picture = new CanvasRenderTarget(device, (float)Math.Max(screen.Width, window.Width),
            (float)Math.Max(screen.Height, window.Height), dpi);
        using var drawing = picture.CreateDrawingSession();
        drawing.Clear(Colors.Transparent);

        // Laid out like the real window: rounded frame, 1px border, title bar (if it has one), then the body.
        var frame = new Rect(0, 0, window.Width, window.Height);
        using var corners = CanvasGeometry.CreateRoundedRectangle(drawing, frame, CornerRadius, CornerRadius);
        using var clip = drawing.CreateLayer(1, corners);
        drawing.FillRectangle(frame, Color.FromArgb(255, 30, 30, 30));

        var width = Math.Max(1, window.Width - 2);
        var titleBar = new Rect(1, 1, width, titleHeight);
        var body = new Rect(1, 1 + titleHeight, width, Math.Max(1, window.Height - titleHeight - 2));
        if (title != null)
            drawing.DrawImage(title, titleBar, title.Bounds, 1, CanvasImageInterpolation.HighQualityCubic);
        drawing.DrawImage(page, body, page.Bounds, 1, CanvasImageInterpolation.HighQualityCubic);
        return picture;
    }

    private static Bounds Pixels(Bounds b, double scale) => new(
        Math.Round(b.X * scale), Math.Round(b.Y * scale), Math.Round(b.Width * scale), Math.Round(b.Height * scale));

    private static Vector4 Vector(Bounds b) => new((float)b.X, (float)b.Y, (float)b.Width, (float)b.Height);

    private static byte[] LoadShader()
    {
        using var resource = typeof(MagicLamp).Assembly.GetManifestResourceStream("Genie.hlsl")
            ?? throw new InvalidOperationException("Genie.hlsl is not embedded");
        using var source = new MemoryStream();
        resource.CopyTo(source);
        return ShaderCompiler.Compile(source.ToArray(), "Genie.hlsl", "ps_4_0");
    }
}

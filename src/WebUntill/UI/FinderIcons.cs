using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;

namespace WebUntill;

/// <summary>Folder and file pictures drawn from shapes, so no image files are needed.</summary>
public static class FinderIcons
{
    public static readonly Windows.UI.Color Accent = Ui.Brush(255, 10, 132, 255).Color;

    private static LinearGradientBrush Vertical(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        brush.GradientStops.Add(new GradientStop { Color = Ui.Brush(255, r1, g1, b1).Color, Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = Ui.Brush(255, r2, g2, b2).Color, Offset = 1 });
        return brush;
    }

    private static Rectangle Box(double x, double y, double width, double height, double radius, Brush fill) => new()
    {
        Width = width,
        Height = height,
        RadiusX = radius,
        RadiusY = radius,
        Fill = fill,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(x, y, 0, 0),
    };

    // Everything is drawn on a 72 x 72 sheet and scaled to the size asked for.
    private static FrameworkElement Scaled(Grid sheet, double size) =>
        new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform, Child = sheet };

    public static FrameworkElement Folder(double size)
    {
        var sheet = new Grid { Width = 72, Height = 72 };
        sheet.Children.Add(Box(4, 12, 30, 16, 6, Vertical(90, 165, 235, 58, 134, 214)));   // tab
        sheet.Children.Add(Box(4, 18, 64, 44, 7, Vertical(90, 165, 235, 58, 134, 214)));   // back
        sheet.Children.Add(Box(4, 26, 64, 38, 7, Vertical(120, 192, 250, 61, 143, 224)));  // front
        sheet.Children.Add(Box(6, 27, 60, 1, 0.5, Ui.Brush(110, 255, 255, 255)));          // top highlight
        return Scaled(sheet, size);
    }

    public static FrameworkElement File(double size, string badge)
    {
        var sheet = new Grid { Width = 72, Height = 72 };
        sheet.Children.Add(Box(11, 3, 50, 66, 6, Vertical(246, 246, 248, 206, 206, 212)));
        for (var i = 0; i < 3; i++)
            sheet.Children.Add(Box(19, 14 + i * 7, i == 2 ? 20 : 34, 2.5, 1.25, Ui.Brush(70, 90, 90, 100)));
        if (badge.Length > 0)
        {
            sheet.Children.Add(new Border
            {
                Background = Ui.Brush(255, 110, 118, 130),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 12),
                Child = new TextBlock
                {
                    Text = badge,
                    FontSize = 10,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = Ui.Brush(255, 255, 255, 255),
                },
            });
        }
        return Scaled(sheet, size);
    }

    /// <summary>A Windows thumbnail with a thin outline so a white picture does not vanish on the plate.</summary>
    public static FrameworkElement Picture(Microsoft.UI.Xaml.Media.ImageSource source, double width, double height) =>
        new Border
        {
            Width = width,
            Height = height,
            Child = new Image
            {
                Source = source,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = width,
                MaxHeight = height,
            },
        };
}

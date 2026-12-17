using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using Ellipse = Microsoft.UI.Xaml.Shapes.Ellipse;

namespace WebUntill;

/// <summary>Pinned sites, minimized windows and the system buttons.</summary>
public sealed class Dock
{
    public const double ReservedHeight = 96;
    private const double HiddenOffset = 180;

    private readonly IShell _shell;
    private readonly StackPanel _items = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 8,
        Padding = new Thickness(12, 14, 12, 4), // headroom for the hover magnification
    };

    public Border Root { get; }

    public Dock(IShell shell)
    {
        _shell = shell;
        Root = new Border
        {
            Child = new ScrollViewer
            {
                Content = _items,
                HorizontalScrollMode = ScrollMode.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollMode = ScrollMode.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            },
            Background = Ui.Brush(215, 40, 40, 44),
            BorderBrush = Ui.Brush(60, 255, 255, 255),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16, 0, 16, 8),
            TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(180) },
        };
    }

    public void SetHidden(bool hidden)
    {
        Root.Translation = new Vector3(0, hidden ? (float)HiddenOffset : 0, 0);
        Root.IsHitTestVisible = !hidden;
    }

    public void Rebuild(IReadOnlyList<WebApp> apps, ISet<string> running,
        IReadOnlyList<WebWindow> minimized, bool stageManager)
    {
        _items.Children.Clear();

        foreach (var app in apps)
        {
            var button = Entry(Icon(app, 46), app.Name, running.Contains(app.Id), () => _shell.Open(app));
            var menu = new MenuFlyout();
            menu.Items.Add(Ui.Item("Mở", () => _shell.Open(app)));
            menu.Items.Add(Ui.Item("Mở thêm cửa sổ", () => _shell.OpenNew(app)));
            menu.Items.Add(Ui.Item("Sửa…", () => _shell.EditApp(app)));
            menu.Items.Add(Ui.Item("Chuyển sang trái", () => _shell.MoveApp(app, -1)));
            menu.Items.Add(Ui.Item("Chuyển sang phải", () => _shell.MoveApp(app, 1)));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Ui.Item("Xóa khỏi Dock", () => _shell.RemoveApp(app)));
            Attach(button, menu);
            _items.Children.Add(button);
        }

        _items.Children.Add(Entry(Glyph("\uE710"), "Thêm web", false, _shell.AddApp));

        if (minimized.Count > 0)
        {
            _items.Children.Add(Separator());
            foreach (var window in minimized)
            {
                var button = Entry(Preview(window), window.Title, false, () => _shell.Restore(window));
                var menu = new MenuFlyout();
                menu.Items.Add(Ui.Item("Mở lại", () => _shell.Restore(window)));
                menu.Items.Add(Ui.Item("Đóng", () => _shell.Close(window)));
                Attach(button, menu);
                _items.Children.Add(button);
            }
        }

        _items.Children.Add(Separator());
        _items.Children.Add(Entry(Glyph("\uE8A9"),
            stageManager ? "Tắt Stage Manager" : "Bật Stage Manager", stageManager, _shell.ToggleStageManager));
        _items.Children.Add(Entry(Glyph("\uE713"), "Cài đặt", false, _shell.ShowSettings));
    }

    public static FrameworkElement Icon(WebApp app, double size)
    {
        var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.23) };
        var path = AppPaths.Icon(app.Id);
        if (File.Exists(path))
        {
            tile.Background = Ui.Brush(255, 245, 245, 247);
            tile.Child = new Image
            {
                Width = size * 0.68,
                Height = size * 0.68,
                Source = new BitmapImage { CreateOptions = BitmapCreateOptions.IgnoreImageCache, UriSource = new Uri(path) },
            };
            return tile;
        }
        var hue = app.Name.Sum(c => c) % 5;
        tile.Background = hue switch
        {
            0 => Ui.Brush(255, 10, 132, 255),
            1 => Ui.Brush(255, 48, 160, 90),
            2 => Ui.Brush(255, 191, 90, 242),
            3 => Ui.Brush(255, 230, 120, 20),
            _ => Ui.Brush(255, 220, 60, 80),
        };
        tile.Child = new TextBlock
        {
            Text = app.Name.Length == 0 ? "?" : app.Name[..1].ToUpperInvariant(),
            FontSize = size * 0.48,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return tile;
    }

    private static FrameworkElement Glyph(string glyph) => new Border
    {
        Width = 46,
        Height = 46,
        CornerRadius = new CornerRadius(11),
        Background = Ui.Brush(40, 255, 255, 255),
        Child = new FontIcon { Glyph = glyph, FontSize = 20 },
    };

    private static FrameworkElement Preview(WebWindow window)
    {
        var grid = new Grid { Width = 72, Height = 46 };
        grid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = window.Thumbnail is { } shot
                ? new ImageBrush { ImageSource = shot, Stretch = Stretch.UniformToFill }
                : Ui.Brush(255, 60, 60, 64),
        });
        var icon = Icon(window.Web, 20);
        icon.HorizontalAlignment = HorizontalAlignment.Right;
        icon.VerticalAlignment = VerticalAlignment.Bottom;
        grid.Children.Add(icon);
        return grid;
    }

    private static FrameworkElement Separator() => new Rectangle
    {
        Width = 1,
        Height = 40,
        Fill = Ui.Brush(70, 255, 255, 255),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Button Entry(FrameworkElement visual, string tip, bool dot, Action run)
    {
        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(visual);
        stack.Children.Add(new Ellipse
        {
            Width = 4,
            Height = 4,
            Fill = Ui.Brush(230, 255, 255, 255),
            Opacity = dot ? 1 : 0,
        });
        var button = Ui.Plain(stack);
        ToolTipService.SetToolTip(button, tip);
        button.Click += (_, _) => run();
        button.RenderTransformOrigin = new Point(0.5, 1);
        button.PointerEntered += (_, _) => button.RenderTransform = new ScaleTransform { ScaleX = 1.22, ScaleY = 1.22 };
        button.PointerExited += (_, _) => button.RenderTransform = null;
        return button;
    }

    // The Dock must not slide away underneath an open menu.
    private void Attach(Button button, MenuFlyout menu)
    {
        menu.Opened += (_, _) => _shell.HoldDock(true);
        menu.Closed += (_, _) => _shell.HoldDock(false);
        button.ContextFlyout = menu;
    }
}

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace WebUntill;

/// <summary>The groups of windows that are waiting on the left edge.</summary>
public sealed class StageStrip
{
    public const double Width = 176;

    private readonly IShell _shell;
    private readonly StackPanel _items = new() { Spacing = 18, Padding = new Thickness(14, 24, 14, 24) };

    public ScrollViewer Root { get; }

    public StageStrip(IShell shell)
    {
        _shell = shell;
        Root = new ScrollViewer
        {
            Content = _items,
            Width = Width,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Visibility = Visibility.Collapsed,
        };
    }

    public void Rebuild(IReadOnlyList<(int StageId, IReadOnlyList<WebWindow> Windows)> stages)
    {
        _items.Children.Clear();
        foreach (var (id, windows) in Enumerable.Reverse(stages))
        {
            var pile = new Grid { Width = 148, Height = 104 };
            var shown = windows.TakeLast(3).ToList();
            for (var i = 0; i < shown.Count; i++)
            {
                var offset = (shown.Count - 1 - i) * 8;
                var card = new Border
                {
                    Width = 132,
                    Height = 86,
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                    BorderBrush = Ui.Brush(90, 255, 255, 255),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(offset, 16 - offset, 0, 0),
                    Background = shown[i].Thumbnail is { } shot
                        ? new ImageBrush { ImageSource = shot, Stretch = Stretch.UniformToFill }
                        : Ui.Brush(255, 60, 60, 64),
                };
                pile.Children.Add(card);
            }

            var icons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 3,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
            };
            foreach (var window in shown) icons.Children.Add(Icons.Create(window.Web, 24));
            pile.Children.Add(icons);

            var button = Ui.Plain(pile, hover: Ui.Brush(30, 255, 255, 255));
            ToolTipService.SetToolTip(button, string.Join("\n", windows.Select(w => w.Title)));
            button.Click += (_, _) => _shell.ActivateStage(id);
            var menu = new MenuFlyout();
            menu.Items.Add(Ui.Item("Gộp vào nhóm đang mở", () => _shell.MergeStage(id)));
            menu.Items.Add(Ui.Item("Đóng nhóm", () => _shell.CloseStage(id)));
            button.ContextFlyout = menu;
            _items.Children.Add(button);
        }
    }
}

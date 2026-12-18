using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;

namespace WebUntill;

/// <summary>A window and where it is on the desktop, for the small pictures of a Space.</summary>
public sealed record MissionWindow(DesktopWindow Window, Bounds Bounds);

/// <summary>The windows of one Space, back to front. Minimized windows are not in it: they are in the Dock.</summary>
public sealed record MissionSpace(IReadOnlyList<MissionWindow> Windows);

/// <summary>
/// All Spaces as small pictures along the top, and the windows of the one in front below them.
/// Click a Space to go there, click a window to bring it forward, drag a window onto a Space to move it.
/// </summary>
public sealed class MissionControl
{
    private const double ThumbWidth = 196;
    private const double CardAspect = 1.6;
    private const double CardGap = 28;
    private const double CardMaxWidth = 560;
    private const string DragPrefix = "web-untill:window:";

    private readonly IShell _shell;
    private readonly Func<IReadOnlyList<MissionSpace>> _spaces;
    private readonly StackPanel _strip = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 18,
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, 22, 0, 10),
    };
    // Has a background so that clicks between the cards land on it and close Mission Control.
    private readonly Grid _area = new() { Background = Ui.Clear, Margin = new Thickness(56, 8, 56, 0) };
    private readonly Canvas _cards = new();
    private readonly Grid _content = new();
    private readonly Button _keys = new() { Width = 1, Height = 1, Opacity = 0 }; // takes the keyboard from the page
    private readonly CompositeTransform _zoom = new();
    private readonly Dictionary<int, DesktopWindow> _byNumber = new();

    public Grid Root { get; } = new() { Visibility = Visibility.Collapsed };

    public bool IsOpen { get; private set; }

    public bool Animated { get; set; } = true;

    /// <summary>The user clicked the empty space or pressed Esc.</summary>
    public event Action? Dismissed;

    public MissionControl(IShell shell, Func<IReadOnlyList<MissionSpace>> spaces)
    {
        _shell = shell;
        _spaces = spaces;

        Root.Background = new AcrylicBrush
        {
            TintColor = Ui.Brush(255, 16, 16, 22).Color,
            TintOpacity = 0.55,
            FallbackColor = Ui.Brush(215, 16, 16, 22).Color,
        };

        _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _content.RowDefinitions.Add(new RowDefinition());
        // Clear of the Dock, which stays on screen while Mission Control is open.
        _content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Dock.ReservedHeight) });
        _area.Children.Add(_cards);
        Grid.SetRow(_area, 1);
        _content.Children.Add(_strip);
        _content.Children.Add(_area);
        _content.RenderTransform = _zoom;
        _content.RenderTransformOrigin = new Point(0.5, 0.5);
        Root.Children.Add(_content);
        Root.Children.Add(_keys);

        _area.SizeChanged += (_, _) => Refresh();
        Root.Tapped += (_, e) =>
        {
            var source = e.OriginalSource;
            if (ReferenceEquals(source, Root) || ReferenceEquals(source, _content)
                || ReferenceEquals(source, _area) || ReferenceEquals(source, _cards))
                Dismissed?.Invoke();
        };
        Root.PreviewKeyDown += (_, e) =>
        {
            if (!IsOpen || e.Key != VirtualKey.Escape) return;
            e.Handled = true;
            Dismissed?.Invoke();
        };
    }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        Root.Visibility = Visibility.Visible;
        Root.IsHitTestVisible = true;
        Refresh();
        // It can only take the focus once it has been laid out. This also takes the keys away from the web page.
        Root.DispatcherQueue.TryEnqueue(() =>
        {
            if (IsOpen) _keys.Focus(FocusState.Programmatic);
        });
        if (!Animated)
        {
            Animator.Cancel(this);
            Apply(1);
            return;
        }
        var from = Root.Opacity < 1 ? Root.Opacity : 0;
        _ = Animator.Run(this, 260, Ease.OutCubic, t => Apply(Ease.Lerp(from, 1, t)));
    }

    public async void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Root.IsHitTestVisible = false;
        if (Animated)
        {
            var from = Root.Opacity;
            await Animator.Run(this, 170, Ease.Smooth, t => Apply(Ease.Lerp(from, 0, t)));
        }
        else Animator.Cancel(this);
        if (IsOpen) return; // it was opened again while fading out
        Root.Visibility = Visibility.Collapsed;
        Apply(0);
        // Let go of the pictures while nobody looks at them.
        _strip.Children.Clear();
        _cards.Children.Clear();
        _byNumber.Clear();
    }

    /// <summary>Draws everything again from the current state of the Spaces.</summary>
    public void Refresh()
    {
        if (!IsOpen) return;
        var spaces = _spaces();
        var active = Math.Clamp(_shell.ActiveSpace, 0, Math.Max(0, spaces.Count - 1));

        _byNumber.Clear();
        foreach (var space in spaces)
            foreach (var item in space.Windows)
                _byNumber[item.Window.Number] = item.Window;

        // The Spaces are drawn at the shape of the screen, which is the shape of this area plus the Dock's room.
        var width = Math.Max(1, Root.ActualWidth);
        var height = Math.Max(1, Root.ActualHeight);
        _strip.Children.Clear();
        for (var i = 0; i < spaces.Count; i++) _strip.Children.Add(CreateSpace(i, spaces[i], i == active, width, height));
        if (spaces.Count < SpaceModel.Max) _strip.Children.Add(CreateAdd(width, height));

        _cards.Children.Clear();
        if (spaces.Count == 0) return;
        var windows = spaces[active].Windows.OrderBy(w => w.Window.Number).ToList();
        var cells = MissionLayout.Cards(windows.Count, _area.ActualWidth, _area.ActualHeight, CardAspect, CardGap,
            CardMaxWidth);
        for (var i = 0; i < cells.Count; i++)
        {
            var card = CreateCard(windows[i].Window, cells[i]);
            Canvas.SetLeft(card, cells[i].X);
            Canvas.SetTop(card, cells[i].Y);
            _cards.Children.Add(card);
        }
    }

    private void Apply(double shown)
    {
        Root.Opacity = shown;
        _zoom.ScaleX = _zoom.ScaleY = 1.05 - 0.05 * shown;
    }

    // ---- Spaces ----

    private FrameworkElement CreateSpace(int index, MissionSpace space, bool active, double width, double height)
    {
        var scale = ThumbWidth / width;
        var thumbHeight = height * scale;
        var mini = new Canvas { Width = ThumbWidth, Height = thumbHeight };
        foreach (var item in space.Windows)
        {
            var card = new Border
            {
                Width = Math.Max(4, item.Bounds.Width * scale),
                Height = Math.Max(4, item.Bounds.Height * scale),
                CornerRadius = new CornerRadius(3),
                BorderThickness = new Thickness(1),
                BorderBrush = Ui.Brush(90, 255, 255, 255),
                Background = Picture(item.Window, Stretch.UniformToFill),
            };
            Canvas.SetLeft(card, item.Bounds.X * scale);
            Canvas.SetTop(card, item.Bounds.Y * scale);
            mini.Children.Add(card);
        }

        var frame = new Border
        {
            Width = ThumbWidth + 4,
            Height = thumbHeight + 4,
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(active ? 2.5 : 1),
            BorderBrush = Ui.Brush(active ? (byte)235 : (byte)70, 255, 255, 255),
            Background = Ui.Brush(255, 30, 40, 66),
            Child = mini,
        };

        var remove = Ui.Plain(new FontIcon { Glyph = "\uE711", FontSize = 9 }, Ui.Brush(215, 40, 40, 44),
            Ui.Brush(255, 90, 40, 40));
        remove.Width = remove.Height = 20;
        remove.CornerRadius = new CornerRadius(10);
        remove.HorizontalAlignment = HorizontalAlignment.Left;
        remove.VerticalAlignment = VerticalAlignment.Top;
        remove.Margin = new Thickness(-6, -6, 0, 0);
        remove.Visibility = Visibility.Collapsed;
        ToolTipService.SetToolTip(remove, "Xóa Desktop này (cửa sổ chuyển sang Desktop bên cạnh)");
        remove.Click += (_, _) => _shell.RemoveSpace(index);
        remove.Tapped += (_, e) => e.Handled = true; // the click is for the button, not for the Space under it

        var holder = new Grid { Background = Ui.Clear };
        holder.Children.Add(frame);
        if (_shell.SpaceCount > 1) holder.Children.Add(remove);
        holder.PointerEntered += (_, _) => remove.Visibility = Visibility.Visible;
        holder.PointerExited += (_, _) => remove.Visibility = Visibility.Collapsed;

        holder.AllowDrop = true;
        holder.DragOver += (_, e) => e.AcceptedOperation = DataPackageOperation.Move;
        holder.Drop += async (_, e) =>
        {
            if (!e.DataView.Contains(StandardDataFormats.Text)) return;
            var deferral = e.GetDeferral();
            try
            {
                var text = await e.DataView.GetTextAsync();
                if (text.StartsWith(DragPrefix, StringComparison.Ordinal)
                    && int.TryParse(text[DragPrefix.Length..], out var number)
                    && _byNumber.TryGetValue(number, out var window))
                    _shell.MoveToSpace(window, index);
            }
            catch (Exception ex)
            {
                Log.Error("drop on space", ex);
            }
            finally
            {
                deferral.Complete();
            }
        };
        holder.Tapped += (_, _) =>
        {
            if (active) Dismissed?.Invoke();
            else _shell.SwitchSpace(index);
        };

        var column = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        column.Children.Add(holder);
        column.Children.Add(new TextBlock
        {
            Text = $"Desktop {index + 1}",
            FontSize = 12,
            Opacity = active ? 1 : 0.7,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        return column;
    }

    private FrameworkElement CreateAdd(double width, double height)
    {
        var plus = new Border
        {
            Width = ThumbWidth + 4,
            Height = height * ThumbWidth / width + 4,
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            BorderBrush = Ui.Brush(70, 255, 255, 255),
            Background = Ui.Brush(28, 255, 255, 255),
            Child = new FontIcon { Glyph = "\uE710", FontSize = 26, Opacity = 0.8 },
        };
        ToolTipService.SetToolTip(plus, "Thêm Desktop");
        plus.Tapped += (_, _) => _shell.AddSpace();
        var column = new StackPanel { Spacing = 8 };
        column.Children.Add(plus);
        column.Children.Add(new TextBlock { Text = " ", FontSize = 12 }); // as tall as the label of a Space
        return column;
    }

    // ---- windows ----

    private FrameworkElement CreateCard(DesktopWindow window, MissionLayout.Cell cell)
    {
        var inner = new Grid { Width = cell.Width - 6, Height = cell.Height - 6, Background = Ui.Brush(255, 34, 34, 38) };
        if (window.Thumbnail is { } shot)
        {
            inner.Children.Add(new Image { Source = shot, Stretch = Stretch.Uniform });
        }
        else
        {
            var icon = window.CreateIcon(56);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            inner.Children.Add(icon);
        }

        var caption = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(10, 6, 10, 6),
        };
        caption.Children.Add(window.CreateIcon(18));
        caption.Children.Add(new TextBlock
        {
            Text = window.Title,
            FontSize = 12,
            MaxWidth = Math.Max(40, cell.Width - 60),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        });
        inner.Children.Add(new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Background = Ui.Brush(175, 0, 0, 0),
            Child = caption,
        });

        var card = new Border
        {
            Width = cell.Width,
            Height = cell.Height,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(3),
            BorderBrush = Ui.Clear,
            Child = inner,
            CanDrag = true,
        };
        card.PointerEntered += (_, _) => card.BorderBrush = Ui.Brush(235, 255, 255, 255);
        card.PointerExited += (_, _) => card.BorderBrush = Ui.Clear;
        card.Tapped += (_, _) => _shell.Reveal(window);
        card.DragStarting += (_, e) =>
        {
            e.Data.SetText(DragPrefix + window.Number);
            e.Data.RequestedOperation = DataPackageOperation.Move;
        };

        var menu = new MenuFlyout();
        for (var i = 0; i < _shell.SpaceCount; i++)
        {
            var target = i;
            menu.Items.Add(Ui.Item($"Chuyển sang Desktop {i + 1}", () => _shell.MoveToSpace(window, target),
                target != _shell.SpaceOf(window)));
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Ui.Item("Đóng cửa sổ", () => _shell.Close(window)));
        card.ContextFlyout = menu;
        return card;
    }

    private static Brush Picture(DesktopWindow window, Stretch stretch) => window.Thumbnail is { } shot
        ? new ImageBrush { ImageSource = shot, Stretch = stretch }
        : Ui.Brush(255, 62, 62, 68);
}

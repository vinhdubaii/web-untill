using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Ellipse = Microsoft.UI.Xaml.Shapes.Ellipse;

namespace WebUntill;

/// <summary>Every added site in a full-screen grid with search and pages, like the macOS Launchpad.</summary>
public sealed class Launchpad
{
    private const double IconSize = 88;

    private readonly IShell _shell;
    private readonly Func<IReadOnlyList<WebApp>> _apps;
    private readonly TextBox _search = new()
    {
        PlaceholderText = "Tìm kiếm",
        Width = 280,
        CornerRadius = new CornerRadius(10),
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, 48, 0, 24),
    };
    // Has a background so that clicks between the icons land on it and close the Launchpad.
    private readonly Grid _area = new() { Background = Ui.Clear, Margin = new Thickness(48, 0, 48, 0) };
    private readonly Grid _tiles = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Top,
    };
    private readonly TextBlock _empty = new()
    {
        FontSize = 16,
        Opacity = 0.7,
        IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly StackPanel _dots = new()
    {
        Orientation = Orientation.Horizontal,
        HorizontalAlignment = HorizontalAlignment.Center,
        Height = 28,
        // Clear of the Dock, which stays on screen while the Launchpad is open.
        Margin = new Thickness(0, 8, 0, Dock.ReservedHeight + 8),
    };
    private readonly CompositeTransform _zoom = new();
    private readonly Grid _content = new();
    private readonly Stopwatch _sinceWheel = Stopwatch.StartNew();
    private List<WebApp> _found = new();
    private int _page, _perPage = 35;
    private string _query = "";
    private WebApp? _reveal; // turn to its page as soon as we know how many icons fit on one

    public Grid Root { get; } = new() { Visibility = Visibility.Collapsed };

    public bool IsOpen { get; private set; }

    public bool Animated { get; set; } = true;

    /// <summary>The user clicked the empty space or pressed Esc.</summary>
    public event Action? Dismissed;

    /// <summary>The user picked a site to open.</summary>
    public event Action<WebApp>? Launched;

    public Launchpad(IShell shell, Func<IReadOnlyList<WebApp>> apps)
    {
        _shell = shell;
        _apps = apps;

        Root.Background = new AcrylicBrush
        {
            TintColor = Ui.Brush(255, 16, 16, 22).Color,
            TintOpacity = 0.55,
            FallbackColor = Ui.Brush(215, 16, 16, 22).Color,
        };

        _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _content.RowDefinitions.Add(new RowDefinition());
        _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _area.Children.Add(_tiles);
        _area.Children.Add(_empty);
        Grid.SetRow(_area, 1);
        Grid.SetRow(_dots, 2);
        _content.Children.Add(_search);
        _content.Children.Add(_area);
        _content.Children.Add(_dots);
        _content.RenderTransform = _zoom;
        _content.RenderTransformOrigin = new Point(0.5, 0.5);
        Root.Children.Add(_content);

        var menu = new MenuFlyout();
        menu.Items.Add(Ui.Item("Thêm web…", _shell.AddApp));
        Root.ContextFlyout = menu;

        _search.TextChanged += (_, _) =>
        {
            // This event arrives late, also for text we set ourselves.
            if (_search.Text == _query) return;
            _query = _search.Text;
            _page = 0;
            Refresh();
        };
        _area.SizeChanged += (_, _) => Refresh();
        _area.PointerWheelChanged += (_, e) =>
        {
            e.Handled = true;
            var delta = e.GetCurrentPoint(_area).Properties.MouseWheelDelta;
            // One page per flick: touchpads send a burst of small deltas.
            if (delta == 0 || _sinceWheel.ElapsedMilliseconds < 350) return;
            _sinceWheel.Restart();
            Go(_page + (delta < 0 ? 1 : -1));
        };
        Root.Tapped += (_, e) =>
        {
            var source = e.OriginalSource;
            if (ReferenceEquals(source, Root) || ReferenceEquals(source, _content)
                || ReferenceEquals(source, _area) || ReferenceEquals(source, _tiles))
                Dismissed?.Invoke();
        };
        Root.PreviewKeyDown += OnKey;
    }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        _query = _search.Text = "";
        _reveal = null;
        _page = 0;
        Root.Visibility = Visibility.Visible;
        Root.IsHitTestVisible = true;
        Refresh();
        // It can only take the focus once it has been laid out. This also takes the keys away from the web page.
        Root.DispatcherQueue.TryEnqueue(() =>
        {
            if (IsOpen) _search.Focus(FocusState.Programmatic);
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
            await Animator.Run(this, 180, Ease.Smooth, t => Apply(Ease.Lerp(from, 0, t)));
        }
        else Animator.Cancel(this);
        if (IsOpen) return; // it was opened again while fading out
        Root.Visibility = Visibility.Collapsed;
        Apply(0);
    }

    /// <summary>Turns to the page that holds <paramref name="app"/>.</summary>
    public void Reveal(WebApp app)
    {
        _query = _search.Text = "";
        _reveal = app;
        Refresh();
    }

    public void Refresh()
    {
        if (!IsOpen) return;
        var all = _apps();
        _found = all.Where(a => LaunchpadLayout.Matches(a, _query)).ToList();
        _empty.Text = all.Count == 0 ? "Chưa có web nào. Chuột phải để thêm web." : "Không tìm thấy web nào.";
        _empty.Visibility = _found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var (columns, rows) = LaunchpadLayout.Grid(_area.ActualWidth, _area.ActualHeight);
        _perPage = columns * rows;
        var pages = LaunchpadLayout.Pages(_found.Count, _perPage);
        if (_reveal is not null && _area.ActualWidth > 0)
        {
            var index = _found.IndexOf(_reveal);
            if (index >= 0) _page = index / _perPage;
            _reveal = null;
        }
        _page = Math.Clamp(_page, 0, pages - 1);

        _tiles.Children.Clear();
        _tiles.ColumnDefinitions.Clear();
        _tiles.RowDefinitions.Clear();
        for (var i = 0; i < columns; i++)
            _tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LaunchpadLayout.CellWidth) });
        for (var i = 0; i < rows; i++)
            _tiles.RowDefinitions.Add(new RowDefinition { Height = new GridLength(LaunchpadLayout.CellHeight) });
        var shown = _found.Skip(_page * _perPage).Take(_perPage).ToList();
        for (var i = 0; i < shown.Count; i++)
        {
            var tile = Tile(shown[i]);
            Grid.SetColumn(tile, i % columns);
            Grid.SetRow(tile, i / columns);
            _tiles.Children.Add(tile);
        }

        _dots.Children.Clear();
        if (pages < 2) return;
        for (var i = 0; i < pages; i++)
        {
            var target = i;
            var dot = Ui.Plain(new Border
            {
                Width = 24,
                Height = 24,
                Background = Ui.Clear,
                Child = new Ellipse
                {
                    Width = 8,
                    Height = 8,
                    Fill = Ui.Brush(i == _page ? (byte)235 : (byte)85, 255, 255, 255),
                },
            });
            dot.Click += (_, _) => Go(target);
            _dots.Children.Add(dot);
        }
    }

    private void Go(int page)
    {
        var target = Math.Clamp(page, 0, LaunchpadLayout.Pages(_found.Count, _perPage) - 1);
        if (target == _page) return;
        _page = target;
        Refresh();
    }

    private void Apply(double shown)
    {
        Root.Opacity = shown;
        _zoom.ScaleX = _zoom.ScaleY = 1.08 - 0.08 * shown;
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (!IsOpen) return;
        switch (e.Key)
        {
            case VirtualKey.Escape:
                // First Esc clears the search, the next one closes, as on a Mac.
                if (_search.Text.Length > 0) _search.Text = "";
                else Dismissed?.Invoke();
                break;
            case VirtualKey.PageDown:
                Go(_page + 1);
                break;
            case VirtualKey.PageUp:
                Go(_page - 1);
                break;
            case VirtualKey.Enter when _search.Text.Length > 0 && _found.Count > 0
                                       && ReferenceEquals(e.OriginalSource, _search):
                Launched?.Invoke(_found[0]);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private Button Tile(WebApp app)
    {
        var icon = Icons.Create(app, IconSize);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var content = new StackPanel { Spacing = 8, Width = LaunchpadLayout.CellWidth - 12 };
        content.Children.Add(icon);
        content.Children.Add(new TextBlock
        {
            Text = app.Name,
            FontSize = 13,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        var button = Ui.Plain(content, hover: Ui.Brush(25, 255, 255, 255));
        button.Padding = new Thickness(0, 10, 0, 8);
        button.CornerRadius = new CornerRadius(16);
        button.HorizontalAlignment = HorizontalAlignment.Center;
        button.VerticalAlignment = VerticalAlignment.Top;
        ToolTipService.SetToolTip(button, app.Name);
        button.Click += (_, _) => Launched?.Invoke(app);

        var menu = new MenuFlyout();
        void Fill()
        {
            var all = _apps();
            var index = all.ToList().IndexOf(app);
            menu.Items.Clear();
            menu.Items.Add(Ui.Item("Mở", () => Launched?.Invoke(app)));
            menu.Items.Add(Ui.Item("Mở thêm cửa sổ", () => _shell.OpenNew(app)));
            var pinned = _shell.IsPinned(app);
            menu.Items.Add(Ui.Item(pinned ? "Bỏ ghim khỏi Dock" : "Ghim vào Dock",
                () => _shell.SetPinned(app, !pinned)));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Ui.Item("Sửa…", () => _shell.EditApp(app)));
            menu.Items.Add(Ui.Item("Chuyển lên trước", () => _shell.MoveApp(app, -1), index > 0));
            menu.Items.Add(Ui.Item("Chuyển ra sau", () => _shell.MoveApp(app, 1),
                index >= 0 && index < all.Count - 1));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Ui.Item("Xóa web…", () => _shell.RemoveApp(app)));
        }
        Fill();
        menu.Opening += (_, _) => Fill();
        button.ContextFlyout = menu;
        return button;
    }
}

using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.System;

namespace WebUntill;

/// <summary>
/// The settings of the desktop in a window of its own, like System Settings on a Mac: a sidebar with search
/// and your profile, and one page at a time. There is no Save button; every change applies at once.
/// </summary>
public sealed partial class SettingsWindow : DesktopWindow
{
    private const double SidebarWidth = 240;
    private const double BarHeight = 52;

    private static readonly Windows.UI.Color Accent = Ui.Brush(255, 10, 132, 255).Color;
    private static readonly Windows.UI.Color SidebarColor = Ui.Brush(255, 42, 42, 46).Color;

    private readonly Grid _body = new();
    private readonly NavHistory<SettingsPage> _history = new();
    private readonly TextBox _search;
    private readonly StackPanel _sidebar = new() { Padding = new Thickness(10, 2, 10, 12), Spacing = 1 };
    private readonly ScrollViewer _scroll;
    private readonly TextBlock _heading;
    private readonly Button _back, _forward;
    private string _query = "";
    private string? _profileProblem;
    private bool _closed;

    private Settings Config => Shell.Settings;

    public override string Title => "Cài đặt";
    public override string DockKey => "settings";
    public override string IconStamp => "settings";
    protected override bool CacheWhileWobbling => true;

    public SettingsWindow(IShell shell, int number) : base(shell, number)
    {
        // ---- right side: title bar with back and forward, then the page ----
        _back = Tool("\uE72B", "Quay lại (Alt+←)", GoBack);
        _forward = Tool("\uE72A", "Tiến tới (Alt+→)", GoForward);
        _heading = new TextBlock
        {
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 12, 0),
        };
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
        navigation.Children.Add(_back);
        navigation.Children.Add(_forward);

        var toolbar = new Grid { Background = Ui.Brush(255, 38, 38, 41), Height = BarHeight };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition());
        toolbar.Children.Add(navigation);
        toolbar.Children.Add(_heading);
        Grid.SetColumn(_heading, 1);
        MakeDraggable(toolbar, Drag.Move);
        toolbar.DoubleTapped += (_, _) => Shell.ToggleZoom(this);

        _scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsTabStop = true,
        };
        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition());
        content.Children.Add(toolbar);
        content.Children.Add(_scroll);
        Grid.SetRow(_scroll, 1);

        // ---- left side: lights, search, profile and the pages; full height like System Settings ----
        var lights = CreateTrafficLights(new Thickness(16, 0, 12, 0));
        lights.HorizontalAlignment = HorizontalAlignment.Left;
        var sideTop = new Grid { Height = BarHeight, Background = Ui.Clear };
        sideTop.Children.Add(lights);
        MakeDraggable(sideTop, Drag.Move);
        sideTop.DoubleTapped += (_, _) => Shell.ToggleZoom(this);

        _search = new TextBox
        {
            PlaceholderText = "Tìm kiếm",
            Height = 32,
            MinHeight = 0,
            FontSize = 13,
            Margin = new Thickness(12, 0, 12, 8),
        };
        _search.TextChanged += (_, _) =>
        {
            _query = _search.Text.Trim();
            BuildSidebar();
        };

        var side = new Grid { Background = new SolidColorBrush(SidebarColor), Width = SidebarWidth };
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition());
        var list = new ScrollViewer
        {
            Content = _sidebar,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            IsTabStop = false,
        };
        side.Children.Add(sideTop);
        side.Children.Add(_search);
        side.Children.Add(list);
        Grid.SetRow(_search, 1);
        Grid.SetRow(list, 2);
        var divider = new Border { Width = 1, Background = Ui.Brush(28, 255, 255, 255), HorizontalAlignment = HorizontalAlignment.Right };
        side.Children.Add(divider);
        Grid.SetRowSpan(divider, 3);

        _body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _body.ColumnDefinitions.Add(new ColumnDefinition());
        _body.Children.Add(side);
        _body.Children.Add(content);
        Grid.SetColumn(content, 1);

        Chrome.Background = Ui.Brush(255, 30, 30, 33);
        Chrome.Child = _body;
        AddResizeGrips(0);

        PreviewKeyDown += OnKey;
        GoTo(SettingsPage.General);
    }

    // ---- navigation ----

    public void GoTo(SettingsPage page)
    {
        _history.Go(page);
        Show();
    }

    private void GoBack()
    {
        if (_history.Back()) Show();
    }

    private void GoForward()
    {
        if (_history.Forward()) Show();
    }

    /// <summary>Draws the current page again, for example after a change that alters what the page shows.</summary>
    private void Rebuild() => Show(keepScroll: true);

    private void Show(bool keepScroll = false)
    {
        if (_closed || !_history.HasCurrent) return;
        var page = _history.Current;
        var offset = keepScroll ? _scroll.VerticalOffset : 0;
        _heading.Text = SettingsCatalog.All.First(entry => entry.Page == page).Title;
        _scroll.Content = Build(page);
        if (offset > 0)
        {
            _scroll.UpdateLayout(); // the new page has to be measured before it can be scrolled
            _scroll.ChangeView(null, offset, null, true);
        }
        BuildSidebar();
        _back.IsEnabled = _history.CanGoBack;
        _forward.IsEnabled = _history.CanGoForward;
    }

    private FrameworkElement Build(SettingsPage page) => page switch
    {
        SettingsPage.Profile => ProfilePage(),
        SettingsPage.General => GeneralPage(),
        SettingsPage.Desktop => DesktopPage(),
        SettingsPage.Dock => DockPage(),
        SettingsPage.Wallpaper => WallpaperPage(),
        SettingsPage.Effects => EffectsPage(),
        SettingsPage.Shortcuts => ShortcutsPage(),
        _ => AboutPage(),
    };

    // ---- sidebar ----

    private void BuildSidebar()
    {
        _sidebar.Children.Clear();
        var current = _history.HasCurrent ? _history.Current : SettingsPage.General;
        var searching = _query.Length > 0;
        // While searching, the profile is just another result.
        if (!searching) _sidebar.Children.Add(ProfileRow(current == SettingsPage.Profile));

        var entries = searching
            ? SettingsCatalog.Search(_query)
            : SettingsCatalog.All.Where(entry => entry.Page != SettingsPage.Profile).ToList();
        if (entries.Count == 0)
        {
            _sidebar.Children.Add(new TextBlock
            {
                Text = "Không tìm thấy mục nào.",
                FontSize = 13,
                Opacity = 0.6,
                Margin = new Thickness(10, 8, 10, 0),
            });
            return;
        }

        int? group = null;
        foreach (var entry in entries)
        {
            if (group is { } previous && previous != entry.Group) _sidebar.Children.Add(new Border { Height = 14 });
            group = entry.Group;
            _sidebar.Children.Add(SideRow(entry, entry.Page == current));
        }
    }

    private Border ProfileRow(bool selected)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        text.Children.Add(new TextBlock
        {
            Text = Config.DisplayName,
            FontSize = 14,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        text.Children.Add(new TextBlock
        {
            Text = "Ảnh và tên của bạn",
            FontSize = 11,
            Opacity = selected ? 0.85 : 0.6,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(Avatars.Create(Config, 40));
        grid.Children.Add(text);
        Grid.SetColumn(text, 1);

        var row = new Border
        {
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 0, 0, 10),
            Child = grid,
        };
        row.Tapped += (_, _) => GoTo(SettingsPage.Profile);
        return Selectable(row, selected);
    }

    private Border SideRow(SettingsEntry entry, bool selected)
    {
        var (r, g, b) = TileColor(entry.Page);
        var tile = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(6),
            Background = Ui.Brush(255, r, g, b),
            Child = new FontIcon
            {
                Glyph = entry.Glyph,
                FontSize = 13,
                Foreground = Ui.Brush(255, 255, 255, 255),
            },
        };
        var label = new TextBlock
        {
            Text = entry.Title,
            FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(tile);
        grid.Children.Add(label);
        Grid.SetColumn(label, 1);

        var row = new Border
        {
            Height = 34,
            Padding = new Thickness(8, 0, 8, 0),
            CornerRadius = new CornerRadius(8),
            Child = grid,
        };
        ToolTipService.SetToolTip(row, entry.Title);
        var page = entry.Page;
        row.Tapped += (_, _) => GoTo(page);
        return Selectable(row, selected);
    }

    // The rows are built again whenever the page changes, so the selection is fixed when a row is made.
    private static Border Selectable(Border row, bool selected)
    {
        row.Background = selected ? new SolidColorBrush(Accent) : Ui.Clear;
        if (selected) return row;
        row.PointerEntered += (_, _) => row.Background = Ui.Brush(16, 255, 255, 255);
        row.PointerExited += (_, _) => row.Background = Ui.Clear;
        return row;
    }

    private static (byte R, byte G, byte B) TileColor(SettingsPage page) => page switch
    {
        SettingsPage.Profile => (10, 132, 255),
        SettingsPage.Desktop => (10, 132, 255),
        SettingsPage.Dock => (72, 72, 80),
        SettingsPage.Wallpaper => (50, 173, 230),
        SettingsPage.Effects => (175, 82, 222),
        _ => (134, 134, 142),
    };

    private static Button Tool(string glyph, string tip, Action run)
    {
        var button = Ui.Plain(new FontIcon { Glyph = glyph, FontSize = 14 }, hover: Ui.Brush(40, 255, 255, 255));
        button.Width = 32;
        button.Height = 30;
        button.CornerRadius = new CornerRadius(6);
        ToolTipService.SetToolTip(button, tip);
        button.Click += (_, _) => run();
        return button;
    }

    // ---- keys ----

    private static bool Down(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = Down(VirtualKey.Control);
        var alt = Down(VirtualKey.Menu);
        if (e.Key == VirtualKey.F && ctrl && !alt)
        {
            _search.Focus(FocusState.Programmatic);
            _search.SelectAll();
        }
        else if (e.Key == VirtualKey.Left && alt && !ctrl) GoBack();
        else if (e.Key == VirtualKey.Right && alt && !ctrl) GoForward();
        else if (e.Key == VirtualKey.Escape && _query.Length > 0) _search.Text = "";
        else if (e.Key == VirtualKey.Enter && _search.FocusState != FocusState.Unfocused
                 && SettingsCatalog.Search(_query).FirstOrDefault() is { } first)
        {
            GoTo(first.Page);
            FocusContent();
        }
        else return;
        e.Handled = true;
    }

    // ---- window plumbing ----

    public override void FocusContent() => _scroll.Focus(FocusState.Programmatic);

    public override bool SaveBounds(Settings settings)
    {
        settings.SettingsBounds = Bounds;
        return true;
    }

    public override void Shutdown()
    {
        if (_closed) return;
        _closed = true;
        ResetMotion();
        Snapshot = null;
    }

    public override FrameworkElement CreateIcon(double size)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "settings.png");
        if (!File.Exists(path))
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.23),
                Background = Ui.Brush(255, 110, 110, 118),
                Child = new FontIcon { Glyph = "\uE713", FontSize = size * 0.55, Foreground = Ui.Brush(255, 255, 255, 255) },
            };
        return new Image
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Source = new BitmapImage
            {
                DecodePixelType = DecodePixelType.Logical,
                DecodePixelWidth = (int)Math.Ceiling(size * Dock.MaxScale),
                UriSource = new Uri(path),
            },
        };
    }

    // The whole window is XAML, so one picture of it serves both the Stage strip and Magic Lamp.
    public override async Task CaptureAsync(bool fullSize = false)
    {
        Snapshot = null;
        try
        {
            var bitmap = new RenderTargetBitmap();
            if (fullSize) await bitmap.RenderAsync(_body);
            else await bitmap.RenderAsync(_body, 360, 0);
            var pixels = (await bitmap.GetPixelsAsync()).ToArray();
            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels);
            await encoder.FlushAsync();

            var thumbnail = new BitmapImage { DecodePixelWidth = 360 };
            stream.Seek(0);
            await thumbnail.SetSourceAsync(stream);
            Thumbnail = thumbnail;
            if (!fullSize) return;

            var png = new byte[stream.Size];
            stream.Seek(0);
            await stream.ReadAsync(png.AsBuffer(), (uint)png.Length, InputStreamOptions.None);
            Snapshot = new WindowSnapshot(Array.Empty<byte>(), 0, 0, 0, png);
        }
        catch (Exception ex)
        {
            Log.Error("settings capture", ex);
        }
    }
}

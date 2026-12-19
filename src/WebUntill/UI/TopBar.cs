using System.Globalization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace WebUntill;

/// <summary>
/// The bar along the top edge, like the macOS menu bar. On the left: the system menu, the name of the
/// window in front and its File, Edit and View menus. On the right: Desktop number, sound, Wi-Fi, battery,
/// quick settings and the clock. It never hides.
/// </summary>
public sealed class TopBar
{
    public const double Height = 28;

    private static readonly Windows.UI.Color Green = Ui.Brush(255, 48, 209, 88).Color;
    private static readonly Windows.UI.Color Red = Ui.Brush(255, 255, 69, 58).Color;

    private readonly IShell _shell;
    private const double LogoSize = 18;

    private readonly TextBlock _appName = Label("Desktop", 13, FontWeights.SemiBold);
    private Button? _logo;
    private readonly TextBlock _spaceText = Label("1/1", 12);
    private readonly Button _spaceChip;
    private readonly FontIcon _volumeIcon = new() { Glyph = "\uE767", FontSize = 14 };
    private readonly FontIcon _wifiIcon = new() { Glyph = "\uE701", FontSize = 14 };
    private readonly Button _wifiButton;
    private readonly StackPanel _battery = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 4,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(6, 0, 6, 0),
        Visibility = Visibility.Collapsed,
    };
    private readonly Border _batteryFill = new()
    {
        Height = 8,
        Width = 16,
        Margin = new Thickness(2),
        CornerRadius = new CornerRadius(2),
        HorizontalAlignment = HorizontalAlignment.Left,
    };
    private readonly FontIcon _bolt = new() { Glyph = "\uE945", FontSize = 10, Visibility = Visibility.Collapsed };
    private readonly TextBlock _batteryText = Label("", 12);
    private readonly TextBlock _clock = Label("", 13);
    private readonly WifiScanner _wifi = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _ticks;

    public Grid Root { get; }

    public TopBar(IShell shell)
    {
        _shell = shell;

        var left = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
        };
        left.Children.Add(CreateLogo());
        _appName.Margin = new Thickness(8, 0, 10, 0);
        left.Children.Add(_appName);
        left.Children.Add(Menu("File", FillFile));
        left.Children.Add(Menu("Edit", FillEdit));
        left.Children.Add(Menu("View", FillView));

        _spaceChip = Bar(_spaceText, 7);
        _spaceChip.Visibility = Visibility.Collapsed;
        ToolTipService.SetToolTip(_spaceChip, "Mission Control (Ctrl+Alt+↑)");
        _spaceChip.Click += (_, _) => _shell.ToggleMissionControl();

        var volume = Bar(_volumeIcon);
        volume.Flyout = CreateVolumeFlyout();
        ToolTipService.SetToolTip(volume, "Âm thanh");

        _wifiButton = Bar(_wifiIcon);
        _wifiButton.Flyout = CreateWifiFlyout();

        CreateBattery();

        var control = Bar(CreateControlIcon());
        control.Flyout = CreateControlCenter();
        ToolTipService.SetToolTip(control, "Trung tâm điều khiển");

        var clock = Bar(_clock, 8);
        clock.Flyout = new Flyout
        {
            Content = new CalendarView { SelectionMode = CalendarViewSelectionMode.None },
            Placement = FlyoutPlacementMode.BottomEdgeAlignedRight,
        };

        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        right.Children.Add(_spaceChip);
        right.Children.Add(volume);
        right.Children.Add(_wifiButton);
        right.Children.Add(_battery);
        right.Children.Add(control);
        right.Children.Add(clock);

        Root = new Grid
        {
            Height = Height,
            VerticalAlignment = VerticalAlignment.Top,
            // No panel at all, like macOS: the wallpaper shows through. Only a faint shade at the very top keeps
            // the white text readable on a bright picture. A brush (even a clear one) makes clicks stop here.
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops =
                {
                    new GradientStop { Color = Ui.Brush(50, 0, 0, 0).Color, Offset = 0 },
                    new GradientStop { Color = Ui.Brush(0, 0, 0, 0).Color, Offset = 1 },
                },
            },
        };
        Root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Root.ColumnDefinitions.Add(new ColumnDefinition());
        Root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Root.Children.Add(left);
        Root.Children.Add(right);
        Grid.SetColumn(right, 2);

        _timer.Tick += (_, _) =>
        {
            UpdateClock();
            if (++_ticks % 15 == 0) RefreshStatus();
        };
    }

    public void Start()
    {
        UpdateClock();
        RefreshStatus();
        Refresh();
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    /// <summary>Call when the window in front or the number of Spaces changes.</summary>
    public void Refresh()
    {
        _appName.Text = _shell.FocusedWindow switch
        {
            WebWindow web => web.Web.Name,
            FinderWindow => "Finder",
            SettingsWindow => "Cài đặt",
            ViewerWindow viewer => viewer.Title,
            _ => "Desktop",
        };
        _spaceChip.Visibility = _shell.SpaceCount > 1 ? Visibility.Visible : Visibility.Collapsed;
        _spaceText.Text = $"{_shell.ActiveSpace + 1}/{_shell.SpaceCount}";
    }

    // ---- pieces ----

    private static TextBlock Label(string text, double size, Windows.UI.Text.FontWeight? weight = null) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight ?? FontWeights.Normal,
        Foreground = Ui.Brush(255, 255, 255, 255),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Button Bar(object content, double padding = 8)
    {
        var button = Ui.Plain(content, hover: Ui.Brush(45, 255, 255, 255));
        button.Height = 22;
        button.Padding = new Thickness(padding, 0, padding, 0);
        button.CornerRadius = new CornerRadius(5);
        button.VerticalAlignment = VerticalAlignment.Center;
        button.Margin = new Thickness(1, 0, 1, 0);
        return button;
    }

    private static Button Menu(string title, Action<MenuFlyout> fill)
    {
        var button = Bar(Label(title, 13), 9);
        var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        // Built each time it opens: the items depend on the window in front.
        flyout.Opening += (_, _) =>
        {
            flyout.Items.Clear();
            fill(flyout);
        };
        button.Flyout = flyout;
        return button;
    }

    // The user's picture takes the place of the Apple logo; it opens the system menu.
    private Button CreateLogo()
    {
        var button = Bar(Avatars.Create(_shell.Settings, LogoSize), 7);
        ToolTipService.SetToolTip(button, _shell.Settings.DisplayName);
        _logo = button;
        var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        flyout.Opening += (_, _) =>
        {
            flyout.Items.Clear();
            FillSystem(flyout);
        };
        button.Flyout = flyout;
        return button;
    }

    /// <summary>Call when the user's picture or name changed.</summary>
    public void RefreshAvatar()
    {
        if (_logo is null) return;
        _logo.Content = Avatars.Create(_shell.Settings, LogoSize);
        ToolTipService.SetToolTip(_logo, _shell.Settings.DisplayName);
    }

    /// <summary>Two switches, like the Control Center icon of macOS.</summary>
    private static FrameworkElement CreateControlIcon()
    {
        Grid Pill(bool dotOnRight)
        {
            var pill = new Grid { Width = 16, Height = 7 };
            pill.Children.Add(new Border
            {
                BorderBrush = Ui.Brush(255, 255, 255, 255),
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(3.5),
            });
            pill.Children.Add(new Border
            {
                Width = 4,
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = Ui.Brush(255, 255, 255, 255),
                HorizontalAlignment = dotOnRight ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(1.5, 0, 1.5, 0),
            });
            return pill;
        }

        var icon = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        icon.Children.Add(Pill(true));
        icon.Children.Add(Pill(false));
        return icon;
    }

    private void CreateBattery()
    {
        var body = new Grid { Width = 24, Height = 12 };
        body.Children.Add(new Border
        {
            Width = 22,
            Height = 12,
            CornerRadius = new CornerRadius(3.5),
            BorderBrush = Ui.Brush(150, 255, 255, 255),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
        });
        body.Children.Add(_batteryFill);
        body.Children.Add(new Border
        {
            Width = 2,
            Height = 5,
            CornerRadius = new CornerRadius(1),
            Background = Ui.Brush(150, 255, 255, 255),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        });
        _battery.Children.Add(_batteryText);
        _battery.Children.Add(_bolt);
        _battery.Children.Add(body);
    }

    // ---- menus ----

    private void FillSystem(MenuFlyout menu)
    {
        menu.Items.Add(Ui.Item("Giới thiệu về web-untill", _shell.ShowAbout));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Ui.Item("Cài đặt…", _shell.ShowSettings));
        menu.Items.Add(Ui.Item("Kiểm tra cập nhật…", _shell.CheckForUpdates));
        menu.Items.Add(Ui.Item("Đổi hình nền", _shell.NextWallpaper));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Ui.Item("Thoát web-untill", _shell.Quit, keys: "Ctrl+Alt+Q"));
    }

    private void FillFile(MenuFlyout menu)
    {
        var window = _shell.FocusedWindow;
        var web = window as WebWindow;

        menu.Items.Add(Ui.Item("Thêm web…", _shell.AddApp));
        menu.Items.Add(Ui.Item("Cửa sổ Finder mới", _shell.OpenFinderNew));
        if (web is { IsPopup: false, Web.Transient: false })
        {
            var app = web.Web;
            menu.Items.Add(Ui.Item($"Cửa sổ mới của {app.Name}", () => _shell.OpenNew(app)));
        }

        if (web != null)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Ui.Item("Sao chép địa chỉ trang", web.CopyAddress));
            menu.Items.Add(Ui.Item("Mở trong trình duyệt mặc định", web.OpenInBrowser));
        }

        menu.Items.Add(new MenuFlyoutSeparator());
        if (_shell.SpaceCount > 1)
        {
            var move = new MenuFlyoutSubItem { Text = "Chuyển cửa sổ sang Desktop", IsEnabled = window != null };
            var here = window is null ? -1 : _shell.SpaceOf(window);
            for (var i = 0; i < _shell.SpaceCount; i++)
            {
                var target = i;
                move.Items.Add(Ui.Item($"Desktop {i + 1}", () =>
                {
                    if (window != null) _shell.MoveToSpace(window, target);
                }, target != here));
            }
            menu.Items.Add(move);
        }
        menu.Items.Add(Ui.Item("Thu nhỏ", () =>
        {
            if (window != null) _shell.Minimize(window);
        }, window != null, "Ctrl+Alt+M"));
        menu.Items.Add(Ui.Item("Đóng cửa sổ", () =>
        {
            if (window != null) _shell.Close(window);
        }, window != null, "Ctrl+Alt+W"));
    }

    // The page only acts on real key presses, so these type the shortcut into it.
    private void FillEdit(MenuFlyout menu)
    {
        var web = _shell.FocusedWindow as WebWindow;

        void Add(string text, char key, string shortcut) =>
            menu.Items.Add(Ui.Item(text, () => web?.PressControl((ushort)key), web != null, shortcut));

        Add("Hoàn tác", 'Z', "Ctrl+Z");
        Add("Làm lại", 'Y', "Ctrl+Y");
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Cắt", 'X', "Ctrl+X");
        Add("Sao chép", 'C', "Ctrl+C");
        Add("Dán", 'V', "Ctrl+V");
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Chọn tất cả", 'A', "Ctrl+A");
    }

    private void FillView(MenuFlyout menu)
    {
        if (_shell.FocusedWindow is WebWindow web)
        {
            menu.Items.Add(Ui.Item("Quay lại", web.GoBack, web.CanGoBack));
            menu.Items.Add(Ui.Item("Tiến tới", web.GoForward, web.CanGoForward));
            menu.Items.Add(Ui.Item("Tải lại trang", web.Reload));
            menu.Items.Add(Ui.Item("Về trang chính", web.GoHome));
            menu.Items.Add(new MenuFlyoutSeparator());
        }

        menu.Items.Add(Ui.Item("Mission Control", _shell.ToggleMissionControl, keys: "Ctrl+Alt+↑"));
        menu.Items.Add(Ui.Item("Launchpad", _shell.ToggleLaunchpad, keys: "Ctrl+Alt+L"));
        menu.Items.Add(Ui.Item("Desktop mới", _shell.AddSpace, _shell.SpaceCount < SpaceModel.Max));
        if (_shell.SpaceCount > 1)
        {
            var go = new MenuFlyoutSubItem { Text = "Chuyển Desktop" };
            for (var i = 0; i < _shell.SpaceCount; i++)
            {
                var target = i;
                go.Items.Add(Ui.Check($"Desktop {i + 1}", i == _shell.ActiveSpace, () => _shell.SwitchSpace(target),
                    i < 9 ? $"Ctrl+Alt+{i + 1}" : null));
            }
            menu.Items.Add(go);
        }

        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Ui.Check("Stage Manager", _shell.StageManagerOn, _shell.ToggleStageManager, "Ctrl+Alt+S"));
        menu.Items.Add(Ui.Check("Dock tự ẩn", _shell.DockAutoHide, _shell.ToggleDock, "Ctrl+Alt+D"));
        menu.Items.Add(Ui.Check("Toàn màn hình", _shell.IsFullScreen, _shell.ToggleFullScreen, "F11"));
    }

    // ---- right side ----

    private Flyout CreateVolumeFlyout()
    {
        var syncing = false;
        var slider = new Slider { Minimum = 0, Maximum = 100, StepFrequency = 1, Width = 230 };
        var mute = new ToggleSwitch { Header = "Tắt tiếng" };
        var panel = new StackPanel { Spacing = 10, Width = 250, Padding = new Thickness(4) };
        panel.Children.Add(Heading("Âm thanh"));
        panel.Children.Add(slider);
        panel.Children.Add(mute);
        var flyout = new Flyout { Content = panel, Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };

        flyout.Opening += (_, _) =>
        {
            syncing = true;
            var state = SystemAudio.Read();
            slider.IsEnabled = mute.IsEnabled = state != null;
            if (state is { } now)
            {
                slider.Value = now.Percent;
                mute.IsOn = now.Muted;
            }
            syncing = false;
        };
        slider.ValueChanged += (_, e) =>
        {
            if (syncing) return;
            SystemAudio.SetVolume((int)Math.Round(e.NewValue));
            UpdateVolumeIcon();
        };
        mute.Toggled += (_, _) =>
        {
            if (syncing) return;
            SystemAudio.SetMuted(mute.IsOn);
            UpdateVolumeIcon();
        };
        return flyout;
    }

    private Flyout CreateWifiFlyout()
    {
        var known = false;
        var scan = 0;             // a scan that ends after a newer request started is thrown away
        WifiNetwork? asking = null; // the secured network whose password is being typed

        var toggle = new ToggleSwitch { Header = "Wi-Fi", IsEnabled = false };
        var network = new TextBlock { FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
        var list = new StackPanel { Spacing = 2 };
        var scroller = new ScrollViewer
        {
            Content = list,
            MaxHeight = 240,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var status = new TextBlock { FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap };

        var ask = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        var password = new PasswordBox { PlaceholderText = "Mật khẩu" };
        var join = new Button { Content = "Kết nối" };
        var cancel = new Button { Content = "Hủy" };
        var formButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        formButtons.Children.Add(join);
        formButtons.Children.Add(cancel);
        var form = new StackPanel { Spacing = 8, Visibility = Visibility.Collapsed };
        form.Children.Add(ask);
        form.Children.Add(password);
        form.Children.Add(formButtons);

        var rescan = new Button { Content = "Quét lại" };
        var more = new Button { Content = "Cài đặt mạng…" };
        more.Click += (_, _) => _ = Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:network-wifi"));
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        tools.Children.Add(rescan);
        tools.Children.Add(more);
        var disconnect = new Button { Content = "Ngắt kết nối", Visibility = Visibility.Collapsed };

        var panel = new StackPanel { Spacing = 10, Width = 300, Padding = new Thickness(4) };
        panel.Children.Add(toggle);
        panel.Children.Add(network);
        panel.Children.Add(scroller);
        panel.Children.Add(status);
        panel.Children.Add(form);
        panel.Children.Add(tools);
        panel.Children.Add(disconnect);
        var flyout = new Flyout { Content = panel, Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };

        void Say(string? text)
        {
            status.Text = text ?? "";
            status.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        }

        void Clear(string? text)
        {
            scan++;
            list.Children.Clear();
            form.Visibility = Visibility.Collapsed;
            disconnect.Visibility = Visibility.Collapsed;
            asking = null;
            Say(text);
        }

        Button Row(WifiNetwork item)
        {
            var line = new Grid { ColumnSpacing = 8 };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var signal = new FontIcon { Glyph = "\uE701", FontSize = 14, Opacity = 0.35 + 0.13 * item.Bars };
            var name = new TextBlock
            {
                Text = item.Ssid,
                FontSize = 13,
                FontWeight = item.Connected ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            line.Children.Add(signal);
            line.Children.Add(name);
            Grid.SetColumn(name, 1);
            if (item.Secured)
            {
                var lockIcon = new FontIcon { Glyph = "\uE72E", FontSize = 11, Opacity = 0.7 };
                line.Children.Add(lockIcon);
                Grid.SetColumn(lockIcon, 2);
            }
            if (item.Connected)
            {
                var check = new FontIcon { Glyph = "\uE73E", FontSize = 12 };
                line.Children.Add(check);
                Grid.SetColumn(check, 3);
            }
            var button = Ui.Plain(line, hover: Ui.Brush(40, 255, 255, 255));
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(8, 6, 8, 6);
            button.CornerRadius = new CornerRadius(5);
            button.Click += async (_, _) =>
            {
                if (!item.Connected) await JoinAsync(item, null);
            };
            return button;
        }

        async Task ScanAsync()
        {
            Clear("Đang quét…");
            var mine = scan;
            var found = await _wifi.ScanAsync();
            if (mine != scan) return;
            if (found is null)
            {
                Say("Không quét được mạng Wi-Fi. Thử \"Cài đặt mạng…\".");
                return;
            }
            foreach (var item in found) list.Children.Add(Row(item));
            disconnect.Visibility = found.Any(n => n.Connected) ? Visibility.Visible : Visibility.Collapsed;
            Say(found.Count == 0 ? "Không thấy mạng nào." : null);
        }

        // Windows connects to open networks and to the ones it knows without a password; otherwise ask for one.
        async Task JoinAsync(WifiNetwork item, string? secret)
        {
            scan++;
            form.Visibility = Visibility.Collapsed;
            Say($"Đang kết nối {item.Ssid}…");
            var connected = await _wifi.ConnectAsync(item, secret);
            if (connected)
            {
                RefreshStatus();
                network.Text = DescribeNetwork(SystemStatus.Network());
                await ScanAsync();
                return;
            }
            if (!item.Secured)
            {
                Say($"Không kết nối được {item.Ssid}.");
                return;
            }
            asking = item;
            ask.Text = secret is null
                ? $"Nhập mật khẩu của {item.Ssid}"
                : $"Mật khẩu sai hoặc không kết nối được {item.Ssid}. Nhập lại:";
            password.Password = "";
            Say(null);
            form.Visibility = Visibility.Visible;
            password.Focus(FocusState.Programmatic);
        }

        async Task SubmitAsync()
        {
            if (asking is { } target && password.Password.Length > 0) await JoinAsync(target, password.Password);
        }

        join.Click += async (_, _) => await SubmitAsync();
        password.KeyDown += async (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            e.Handled = true;
            await SubmitAsync();
        };
        cancel.Click += (_, _) =>
        {
            asking = null;
            form.Visibility = Visibility.Collapsed;
        };
        rescan.Click += async (_, _) =>
        {
            if (toggle.IsOn) await ScanAsync();
        };
        disconnect.Click += async (_, _) =>
        {
            _wifi.Disconnect();
            await Task.Delay(800);
            RefreshStatus();
            network.Text = DescribeNetwork(SystemStatus.Network());
            if (toggle.IsOn) await ScanAsync();
        };

        flyout.Opening += async (_, _) =>
        {
            network.Text = DescribeNetwork(SystemStatus.Network());
            toggle.IsEnabled = false;
            if (await SystemStatus.WifiIsOnAsync() is not { } radioOn)
            {
                Clear("Máy không có bộ phát Wi-Fi.");
                return;
            }
            known = radioOn;
            toggle.IsOn = radioOn;
            toggle.IsEnabled = true;
            if (radioOn) await ScanAsync();
            else Clear("Wi-Fi đang tắt.");
        };
        toggle.Toggled += async (_, _) =>
        {
            // Setting IsOn from code raises this too; only a change of the radio is a request.
            if (!toggle.IsEnabled || toggle.IsOn == known) return;
            var wanted = toggle.IsOn;
            toggle.IsEnabled = false;
            if (await SystemStatus.SetWifiAsync(wanted)) known = wanted;
            else toggle.IsOn = known;
            toggle.IsEnabled = true;
            if (known) Say("Đang bật Wi-Fi…");
            else Clear("Wi-Fi đang tắt.");
            await Task.Delay(1800); // Windows takes a moment to find networks and connect
            RefreshStatus();
            network.Text = DescribeNetwork(SystemStatus.Network());
            if (known) await ScanAsync();
        };
        return flyout;
    }

    private Flyout CreateControlCenter()
    {
        var stage = new ToggleSwitch { Header = "Stage Manager" };
        var dock = new ToggleSwitch { Header = "Dock tự ẩn" };
        var full = new ToggleSwitch { Header = "Toàn màn hình" };
        var panel = new StackPanel { Spacing = 8, Width = 270, Padding = new Thickness(4) };
        var flyout = new Flyout { Content = panel, Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };

        Button Command(string text, Action run)
        {
            var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch };
            button.Click += (_, _) =>
            {
                flyout.Hide();
                run();
            };
            return button;
        }

        // Each switch compares with the real state: setting IsOn from code raises Toggled as well.
        stage.Toggled += (_, _) => { if (stage.IsOn != _shell.StageManagerOn) _shell.ToggleStageManager(); };
        dock.Toggled += (_, _) => { if (dock.IsOn != _shell.DockAutoHide) _shell.ToggleDock(); };
        full.Toggled += (_, _) => { if (full.IsOn != _shell.IsFullScreen) _shell.ToggleFullScreen(); };

        var row1 = new Grid { ColumnSpacing = 8 };
        row1.ColumnDefinitions.Add(new ColumnDefinition());
        row1.ColumnDefinitions.Add(new ColumnDefinition());
        var mission = Command("Mission Control", _shell.ToggleMissionControl);
        var launchpad = Command("Launchpad", _shell.ToggleLaunchpad);
        row1.Children.Add(mission);
        row1.Children.Add(launchpad);
        Grid.SetColumn(launchpad, 1);

        var row2 = new Grid { ColumnSpacing = 8 };
        row2.ColumnDefinitions.Add(new ColumnDefinition());
        row2.ColumnDefinitions.Add(new ColumnDefinition());
        var wallpaper = Command("Đổi hình nền", _shell.NextWallpaper);
        var settings = Command("Cài đặt…", _shell.ShowSettings);
        row2.Children.Add(wallpaper);
        row2.Children.Add(settings);
        Grid.SetColumn(settings, 1);

        panel.Children.Add(Heading("Trung tâm điều khiển"));
        panel.Children.Add(stage);
        panel.Children.Add(dock);
        panel.Children.Add(full);
        panel.Children.Add(row1);
        panel.Children.Add(row2);

        flyout.Opening += (_, _) =>
        {
            stage.IsOn = _shell.StageManagerOn;
            dock.IsOn = _shell.DockAutoHide;
            full.IsOn = _shell.IsFullScreen;
        };
        return flyout;
    }

    private static TextBlock Heading(string text) => new()
    {
        Text = text,
        FontSize = 15,
        FontWeight = FontWeights.SemiBold,
    };

    // ---- status ----

    private void UpdateClock()
    {
        var text = DateTime.Now.ToString("ddd MMM d  h:mm tt", CultureInfo.InvariantCulture);
        if (_clock.Text != text) _clock.Text = text;
    }

    private void RefreshStatus()
    {
        UpdateVolumeIcon();

        var network = SystemStatus.Network();
        _wifiIcon.Glyph = network.Connected && !network.Wireless ? "\uE839" : "\uE701";
        _wifiIcon.Opacity = network.Connected ? 1 : 0.4;
        ToolTipService.SetToolTip(_wifiButton, DescribeNetwork(network));

        if (SystemStatus.Battery() is not { } battery)
        {
            _battery.Visibility = Visibility.Collapsed;
            return;
        }
        _battery.Visibility = Visibility.Visible;
        _batteryText.Text = $"{battery.Percent}%";
        _batteryFill.Width = Math.Max(2, 16 * battery.Percent / 100.0);
        _batteryFill.Background = Ui.Brush(255, 255, 255, 255);
        if (battery.PluggedIn) _batteryFill.Background = new SolidColorBrush(Green);
        else if (battery.Percent <= 20) _batteryFill.Background = new SolidColorBrush(Red);
        _bolt.Visibility = battery.PluggedIn ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(_battery, battery.PluggedIn ? "Đang cắm sạc" : "Đang dùng pin");
    }

    private void UpdateVolumeIcon()
    {
        var state = SystemAudio.Read();
        _volumeIcon.Glyph = state is { Muted: true } or { Percent: 0 } ? "\uE74F" : "\uE767";
        _volumeIcon.Opacity = state is null ? 0.4 : 1;
    }

    private static string DescribeNetwork(SystemStatus.NetworkInfo network)
    {
        if (!network.Connected) return "Không có kết nối";
        var name = string.IsNullOrWhiteSpace(network.Name) ? "Đã kết nối" : network.Name;
        return network.Wireless ? name : name + " (có dây)";
    }
}

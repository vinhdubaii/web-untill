using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;

namespace WebUntill;

// The pages of the Settings window. Each one is built fresh when it is shown, so it always starts from the current settings.
public sealed partial class SettingsWindow
{
    private const string RepoUrl = "https://github.com/vinhdubaii/web-untill";

    // Applies a change to the settings and lets the desktop react (Dock, windows, wallpaper, saving).
    private void Apply(Action<Settings> change) => Shell.ApplySettings(() => change(Config));

    private Microsoft.UI.WindowId OwnerId() => Microsoft.UI.Win32Interop.GetWindowIdFromWindow(Shell.Handle);

    // ---- pages ----

    private FrameworkElement ProfilePage()
    {
        var page = Column();

        var head = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 6) };
        var avatar = Avatars.Create(Config, 96);
        avatar.HorizontalAlignment = HorizontalAlignment.Center;
        head.Children.Add(avatar);
        head.Children.Add(new TextBlock
        {
            Text = Config.DisplayName,
            FontSize = 20,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
        });
        head.Children.Add(new TextBlock
        {
            Text = $"Tài khoản Windows: {Environment.UserName}",
            FontSize = 12,
            Opacity = 0.55,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        page.Children.Add(head);

        var pick = Btn("Chọn ảnh…", ChooseAvatar);
        var remove = Btn("Xóa ảnh", RemoveAvatar);
        remove.IsEnabled = Avatars.PathOf(Config) != null;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(pick);
        buttons.Children.Add(remove);
        page.Children.Add(Section("Ảnh đại diện",
            Row("Ảnh", "Chọn một ảnh từ bất kỳ thư mục nào (PNG, JPG, BMP, WebP, GIF). Ảnh được cắt vuông ở giữa và hiện hình tròn.", buttons)));
        if (_profileProblem is { } problem)
            page.Children.Add(new TextBlock
            {
                Text = problem,
                FontSize = 12,
                Foreground = Ui.Brush(255, 255, 105, 97),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6, -8, 0, 0),
            });

        var name = new TextBox
        {
            Text = Config.UserName ?? "",
            PlaceholderText = Profile.Clean(Environment.UserName),
            MaxLength = Profile.MaxNameLength,
            Width = 220,
        };
        void Commit()
        {
            var clean = Profile.Clean(name.Text);
            if (clean == (Config.UserName ?? "")) return;
            Config.UserName = clean.Length == 0 ? null : clean;
            Shell.ProfileChanged();
            Rebuild();
        }
        name.LostFocus += (_, _) => Commit();
        name.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Enter) return;
            Commit();
            e.Handled = true;
        };
        page.Children.Add(Section("Tên",
            Row("Tên hiển thị", "Hiện khi rê chuột lên ảnh ở góc trên bên trái. Để trống sẽ dùng tên tài khoản Windows.", name)));
        return page;
    }

    private async void ChooseAvatar()
    {
        try
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(OwnerId());
            foreach (var type in new[] { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif" }) picker.FileTypeFilter.Add(type);
            var picked = await picker.PickSingleFileAsync();
            if (picked is null || _closed) return;

            var (file, problem) = await Avatars.ImportAsync(picked.Path);
            if (_closed) return;
            _profileProblem = problem;
            if (file != null)
            {
                Config.AvatarFile = file;
                Avatars.Cleanup(file); // keeps only the new picture
                Shell.ProfileChanged();
            }
            Rebuild();
        }
        catch (Exception ex)
        {
            Log.Error("avatar picker", ex);
        }
    }

    private void RemoveAvatar()
    {
        _profileProblem = null;
        Config.AvatarFile = null;
        Avatars.Cleanup(null);
        Shell.ProfileChanged();
        Rebuild();
    }

    private FrameworkElement GeneralPage()
    {
        var page = Column();
        page.Children.Add(Section(null,
            Row("Tự khởi động khi Windows mở", "web-untill chạy sau khi bạn đăng nhập Windows.",
                Toggle(Autostart.IsEnabled, on =>
                {
                    try { Autostart.Set(on); }
                    catch (Exception ex) { Log.Error("autostart", ex); }
                })),
            Row("Toàn màn hình", "Phủ cả thanh tác vụ của Windows. Phím tắt: F11.",
                Toggle(Config.FullScreen, on => Apply(s => s.FullScreen = on)))));
        page.Children.Add(Section("Cập nhật",
            Row("Tự kiểm tra bản mới khi mở", null,
                Toggle(Config.CheckUpdates, on => Apply(s => s.CheckUpdates = on))),
            Row($"Phiên bản {Updater.CurrentVersion}", "Bản mới tải từ GitHub Releases, đối chiếu mã SHA-256 rồi cài đè. Web và đăng nhập được giữ nguyên.",
                Btn("Kiểm tra ngay", Shell.CheckForUpdates))));
        return page;
    }

    private FrameworkElement DesktopPage()
    {
        var page = Column();
        page.Children.Add(Section("Stage Manager",
            Row("Stage Manager", "Gom cửa sổ thành nhóm; các nhóm khác nằm ở cạnh trái. Phím tắt: Ctrl+Alt+S.",
                Toggle(Config.StageManager, on => Apply(s => s.StageManager = on)))));
        page.Children.Add(Section("Hiệu năng",
            Row("Tạm ngưng web bị ẩn sau (phút)", "0 là không bao giờ. Web đang phát nhạc không bị tạm ngưng.",
                Minutes(Config.SuspendMinutes, v => Apply(s => s.SuspendMinutes = v)))));
        page.Children.Add(Note("Muốn một web luôn chạy nền (nhạc, thông báo): chuột phải vào web → Sửa… → Giữ chạy nền."));
        return page;
    }

    private FrameworkElement DockPage()
    {
        var mode = new RadioButtons();
        mode.Items.Add("Luôn hiện (cửa sổ không đè lên Dock)");
        mode.Items.Add("Tự ẩn và hiện (rê chuột xuống mép dưới)");
        mode.SelectedIndex = Config.DockAutoHide ? 1 : 0;
        mode.SelectionChanged += (_, _) =>
        {
            if (mode.SelectedIndex < 0) return;
            var autoHide = mode.SelectedIndex == 1;
            Apply(s => s.DockAutoHide = autoHide);
        };

        var page = Column();
        page.Children.Add(Section("Hiển thị", new Border { Padding = new Thickness(14, 10, 14, 10), Child = mode }));
        page.Children.Add(Section(null,
            Row("Ẩn Dock khi trang web toàn màn hình", "Đẩy chuột xuống mép dưới và giữ một chút để gọi Dock lại.",
                Toggle(Config.DockHideInFullScreen, on => Apply(s => s.DockHideInFullScreen = on)))));
        page.Children.Add(Note("Ctrl+Alt+D đổi nhanh giữa hai kiểu. Ghim hoặc bỏ ghim web: chuột phải vào web trong Launchpad hoặc trên Dock."));
        return page;
    }

    private FrameworkElement WallpaperPage()
    {
        var preview = new Border
        {
            Width = 320,
            Height = 180,
            CornerRadius = new CornerRadius(10),
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Ui.Brush(255, 52, 52, 58),
        };
        var current = Config.CurrentWallpaper;
        var hasPicture = !string.IsNullOrEmpty(current) && File.Exists(current);
        if (hasPicture)
            preview.Background = new ImageBrush
            {
                ImageSource = new BitmapImage { DecodePixelWidth = 640, UriSource = new Uri(current!) },
                Stretch = Stretch.UniformToFill,
            };

        var page = Column();
        page.Children.Add(preview);
        page.Children.Add(new TextBlock
        {
            Text = hasPicture ? Path.GetFileName(current!) : "Chưa có hình nền nào. Thêm một thư mục ảnh bên dưới.",
            FontSize = 12,
            Opacity = 0.55,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 460,
            Margin = new Thickness(0, -8, 0, 0),
        });
        page.Children.Add(Section(null,
            Row("Đổi hình nền ngay", null, Btn("Đổi", () =>
            {
                Shell.NextWallpaper();
                Rebuild();
            })),
            Row("Tự đổi hình nền mỗi (phút)", "0 là không tự đổi.",
                Minutes(Config.WallpaperMinutes, v => Apply(s => s.WallpaperMinutes = v)))));

        var rows = new List<UIElement>();
        foreach (var folder in Config.WallpaperFolders)
        {
            var path = folder;
            rows.Add(Row(path, null, Btn("Bỏ", () =>
            {
                Apply(s => s.WallpaperFolders = s.WallpaperFolders.Where(f => f != path).ToList());
                Rebuild();
            })));
        }
        rows.Add(Row("Thêm thư mục hình nền…", @"Không chọn thư mục nào thì dùng Pictures\web-untill, rồi tới ảnh có sẵn của Windows.",
            Btn("Thêm…", AddWallpaperFolder)));
        page.Children.Add(Section("Thư mục hình nền", rows.ToArray()));
        return page;
    }

    private async void AddWallpaperFolder()
    {
        try
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(OwnerId());
            var picked = await picker.PickSingleFolderAsync();
            if (picked is null || _closed || Config.WallpaperFolders.Contains(picked.Path)) return;
            var folder = picked.Path;
            Apply(s => s.WallpaperFolders = s.WallpaperFolders.Append(folder).ToList());
            Rebuild();
        }
        catch (Exception ex)
        {
            Log.Error("folder picker", ex);
        }
    }

    private FrameworkElement EffectsPage()
    {
        var lamp = Toggle(Config.MagicLamp, on => Apply(s => s.MagicLamp = on));
        var wobbly = Toggle(Config.Wobbly, on => Apply(s => s.Wobbly = on));
        lamp.IsEnabled = wobbly.IsEnabled = Config.Effects;

        var page = Column();
        page.Children.Add(Section(null,
            Row("Hiệu ứng chuyển động", "Tắt thì mọi thứ hiện ra tức thì và Dock không phóng to. Nên tắt trên máy yếu.",
                Toggle(Config.Effects, on =>
                {
                    Apply(s => s.Effects = on);
                    Rebuild();
                }))));
        page.Children.Add(Section("Chi tiết",
            Row("Magic Lamp khi thu nhỏ", "Cửa sổ bị hút xuống Dock như đèn thần.", lamp),
            Row("Wobbly khi kéo cửa sổ", "Cửa sổ lắc nhẹ như thạch khi kéo.", wobbly)));
        return page;
    }

    private FrameworkElement ShortcutsPage()
    {
        var page = Column();
        page.Children.Add(Section(null, SettingsCatalog.Shortcuts.Select(s => Row(s.What, null, KeyCap(s.Keys))).ToArray()));
        page.Children.Add(Note("Phím tắt chỉ chạy khi web-untill đang ở phía trước, nên không chiếm phím của chương trình khác."));
        return page;
    }

    private FrameworkElement AboutPage()
    {
        var page = Column();
        var head = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 8) };
        var icon = CreateIcon(84);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        head.Children.Add(icon);
        head.Children.Add(new TextBlock
        {
            Text = "web-untill",
            FontSize = 22,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0),
        });
        head.Children.Add(new TextBlock { Text = $"Phiên bản {Updater.CurrentVersion}", FontSize = 12, Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Center });
        head.Children.Add(new TextBlock
        {
            Text = "Màn hình desktop kiểu macOS cho các trang web.",
            FontSize = 13,
            Opacity = 0.8,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
        });
        head.Children.Add(new HyperlinkButton
        {
            Content = "github.com/vinhdubaii/web-untill",
            NavigateUri = new Uri(RepoUrl),
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        page.Children.Add(head);

        page.Children.Add(Section(null,
            Row("Kiểm tra cập nhật", null, Btn("Kiểm tra", Shell.CheckForUpdates)),
            Row("Thư mục dữ liệu", @"%LOCALAPPDATA%\web-untill: danh sách web, đăng nhập, ảnh đại diện, log.", Btn("Mở", OpenDataFolder)),
            Row("Thoát web-untill", "Đóng toàn bộ desktop và các cửa sổ đang mở.", Btn("Thoát", Shell.Quit))));
        return page;
    }

    private static void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Data);
            Process.Start(new ProcessStartInfo(AppPaths.Data) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("open data folder", ex);
        }
    }

    // ---- building blocks ----

    // One centered column, like the pages of System Settings.
    private static StackPanel Column() => new()
    {
        Spacing = 20,
        MaxWidth = 620,
        Margin = new Thickness(24, 8, 24, 28),
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    /// <summary>A small caption over a rounded group of rows with thin lines between them.</summary>
    private static StackPanel Section(string? caption, params UIElement[] rows)
    {
        var section = new StackPanel { Spacing = 6 };
        if (caption != null)
            section.Children.Add(new TextBlock
            {
                Text = caption,
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Opacity = 0.55,
                Margin = new Thickness(6, 0, 0, 0),
            });
        var list = new StackPanel();
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0) list.Children.Add(new Border { Height = 1, Background = Ui.Brush(20, 255, 255, 255), Margin = new Thickness(14, 0, 0, 0) });
            list.Children.Add(rows[i]);
        }
        section.Children.Add(new Border
        {
            Background = Ui.Brush(255, 44, 44, 48),
            BorderBrush = Ui.Brush(24, 255, 255, 255),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Child = list,
        });
        return section;
    }

    /// <summary>Text on the left (a title and a smaller hint), a control on the right.</summary>
    private static Border Row(string title, string? hint, FrameworkElement control)
    {
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        if (hint != null)
            text.Children.Add(new TextBlock { Text = hint, FontSize = 12, Opacity = 0.55, TextWrapping = TextWrapping.Wrap });

        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(text);
        control.HorizontalAlignment = HorizontalAlignment.Right;
        control.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(control);
        Grid.SetColumn(control, 1);
        return new Border { MinHeight = 44, Padding = new Thickness(14, 8, 14, 8), Child = grid };
    }

    private static TextBlock Note(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Opacity = 0.55,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(6, 0, 6, 0),
    };

    private static Button Btn(string text, Action run)
    {
        var button = new Button { Content = text, MinWidth = 72 };
        button.Click += (_, _) => run();
        return button;
    }

    // The handler is attached after the starting value is set, so building a page never counts as a change.
    private static ToggleSwitch Toggle(bool on, Action<bool> changed)
    {
        var toggle = new ToggleSwitch { IsOn = on, OnContent = "", OffContent = "", MinWidth = 0 };
        toggle.Toggled += (_, _) => changed(toggle.IsOn);
        return toggle;
    }

    private static NumberBox Minutes(int value, Action<int> changed)
    {
        var box = new NumberBox
        {
            Value = value,
            Minimum = 0,
            Maximum = 1440,
            Width = 130,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
        };
        box.ValueChanged += (_, e) =>
        {
            if (!double.IsNaN(e.NewValue)) changed((int)Math.Clamp(e.NewValue, 0, 1440));
        };
        return box;
    }

    private static Border KeyCap(string keys) => new()
    {
        Background = Ui.Brush(28, 255, 255, 255),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(8, 3, 8, 3),
        Child = new TextBlock { Text = keys, FontSize = 12 },
    };
}

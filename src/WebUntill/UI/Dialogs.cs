using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WebUntill;

public enum SettingsResult { Cancel, Save, Quit, CheckUpdate }

/// <param name="IconFile">A picture the user chose, if any.</param>
/// <param name="ResetIcon">Go back to the automatic icon.</param>
public sealed record AppEdit(WebApp App, string? IconFile, bool ResetIcon);

public static class Dialogs
{
    /// <summary>Adds a site, or edits <paramref name="app"/> in place. Null when cancelled.</summary>
    public static async Task<AppEdit?> EditAppAsync(XamlRoot root, WindowId window, WebApp? app)
    {
        var url = new TextBox { Header = "Địa chỉ web", PlaceholderText = "vd: youtube.com", Text = app?.Url ?? "" };
        var name = new TextBox { Header = "Tên (để trống sẽ tự đặt)", Text = app?.Name ?? "" };
        var awake = new CheckBox { Content = "Giữ chạy nền (nhạc, thông báo)", IsChecked = app?.KeepAwake ?? false };
        var error = new TextBlock { Text = "Địa chỉ chưa đúng.", Visibility = Visibility.Collapsed };
        var panel = new StackPanel { Spacing = 12, MinWidth = 360 };
        string? iconFile = null;
        var resetIcon = false;
        var iconNote = new TextBlock
        {
            Text = app?.CustomIcon == true ? "Đang dùng ảnh bạn chọn." : "Icon được lấy tự động.",
            Opacity = 0.7,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var choose = new Button { Content = "Chọn ảnh làm icon…" };
        choose.Click += async (_, _) =>
        {
            try
            {
                var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window);
                foreach (var type in new[] { ".png", ".jpg", ".jpeg", ".ico", ".webp", ".bmp" })
                    picker.FileTypeFilter.Add(type);
                var picked = await picker.PickSingleFileAsync();
                if (picked is null) return;
                (iconFile, resetIcon) = (picked.Path, false);
                iconNote.Text = "Icon mới: " + Path.GetFileName(picked.Path);
            }
            catch (Exception ex)
            {
                Log.Error("icon picker", ex);
            }
        };
        var automatic = new Button { Content = "Lấy tự động" };
        automatic.Click += (_, _) =>
        {
            (iconFile, resetIcon) = (null, true);
            iconNote.Text = "Sẽ lấy lại icon tự động.";
        };
        var iconButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        iconButtons.Children.Add(choose);
        iconButtons.Children.Add(automatic);

        foreach (var child in new UIElement[] { url, name, awake, iconButtons, iconNote, error })
            panel.Children.Add(child);

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = app is null ? "Thêm web" : "Sửa web",
            Content = panel,
            PrimaryButtonText = app is null ? "Thêm" : "Lưu",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.PrimaryButtonClick += (_, e) =>
        {
            if (UrlInput.Normalize(url.Text) is not null) return;
            error.Visibility = Visibility.Visible;
            e.Cancel = true;
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;

        var address = UrlInput.Normalize(url.Text)!;
        app ??= new WebApp();
        app.Url = address;
        app.Name = string.IsNullOrWhiteSpace(name.Text) ? UrlInput.DefaultName(address) : name.Text.Trim();
        app.KeepAwake = awake.IsChecked == true;
        return new AppEdit(app, iconFile, resetIcon);
    }

    public static async Task<SettingsResult> SettingsAsync(XamlRoot root, WindowId window, Settings settings,
        Action nextWallpaper)
    {
        var autostart = Switch("Tự khởi động khi Windows mở", Autostart.IsEnabled);
        var fullScreen = Switch("Toàn màn hình (F11)", settings.FullScreen);
        var stage = Switch("Stage Manager", settings.StageManager);
        var dockMode = new RadioButtons { Header = "Dock" };
        dockMode.Items.Add("Luôn hiện (cửa sổ không đè lên Dock)");
        dockMode.Items.Add("Tự ẩn và hiện (rê chuột xuống mép dưới)");
        dockMode.SelectedIndex = settings.DockAutoHide ? 1 : 0;
        var fullScreenDock = Switch("Ẩn Dock khi trang web toàn màn hình (đẩy chuột xuống mép dưới để hiện lại)",
            settings.DockHideInFullScreen);
        var updates = Switch("Tự kiểm tra bản mới khi mở", settings.CheckUpdates);
        var effects = Switch("Hiệu ứng chuyển động", settings.Effects);
        var lamp = Switch("Magic Lamp khi thu nhỏ", settings.MagicLamp);
        var wobbly = Switch("Wobbly khi kéo cửa sổ", settings.Wobbly);
        var rotate = Number("Đổi hình nền mỗi (phút, 0 = tắt)", settings.WallpaperMinutes);
        var suspend = Number("Tạm ngưng web bị ẩn sau (phút, 0 = tắt)", settings.SuspendMinutes);

        var folders = settings.WallpaperFolders.ToList();
        var list = new StackPanel { Spacing = 4 };
        void Refresh()
        {
            list.Children.Clear();
            foreach (var folder in folders)
            {
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock
                {
                    Text = folder,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                });
                var remove = new Button { Content = "Bỏ" };
                remove.Click += (_, _) => { folders.Remove(folder); Refresh(); };
                Grid.SetColumn(remove, 1);
                row.Children.Add(remove);
                list.Children.Add(row);
            }
        }
        Refresh();

        var add = new Button { Content = "Thêm thư mục hình nền…" };
        add.Click += async (_, _) =>
        {
            try
            {
                var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(window);
                var picked = await picker.PickSingleFolderAsync();
                if (picked is null || folders.Contains(picked.Path)) return;
                folders.Add(picked.Path);
                Refresh();
            }
            catch (Exception ex)
            {
                Log.Error("folder picker", ex);
            }
        };
        var next = new Button { Content = "Đổi hình nền ngay" };
        next.Click += (_, _) => nextWallpaper();
        var checkNow = new Button { Content = "Lưu và kiểm tra cập nhật ngay" };
        var checkRequested = false;

        var panel = new StackPanel { Spacing = 10, MinWidth = 420 };
        foreach (var child in new UIElement[] { autostart, fullScreen, stage, dockMode, fullScreenDock, effects, lamp, wobbly, rotate, suspend, list, add, next, updates, checkNow })
            panel.Children.Add(child);
        panel.Children.Add(new TextBlock
        {
            Text = $"Phiên bản {Version} · Ctrl+Alt+D: luôn hiện / tự ẩn Dock · Ctrl+Alt+S: Stage Manager · Ctrl+Alt+L: Launchpad · Ctrl+Alt+F: Finder\n" +
                   "Ctrl+Alt+M: thu nhỏ · Ctrl+Alt+W: đóng · Ctrl+Alt+Q: thoát",
            FontSize = 12,
            Opacity = 0.7,
            TextWrapping = TextWrapping.Wrap,
        });

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = "Cài đặt",
            Content = new ScrollViewer { Content = panel },
            PrimaryButtonText = "Lưu",
            SecondaryButtonText = "Thoát web-untill",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
        };

        checkNow.Click += (_, _) =>
        {
            checkRequested = true;
            dialog.Hide();
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Secondary) return SettingsResult.Quit;
        if (result != ContentDialogResult.Primary && !checkRequested) return SettingsResult.Cancel;

        try { Autostart.Set(autostart.IsOn); }
        catch (Exception ex) { Log.Error("autostart", ex); }
        settings.FullScreen = fullScreen.IsOn;
        settings.StageManager = stage.IsOn;
        settings.DockAutoHide = dockMode.SelectedIndex == 1;
        settings.DockHideInFullScreen = fullScreenDock.IsOn;
        settings.CheckUpdates = updates.IsOn;
        settings.Effects = effects.IsOn;
        settings.MagicLamp = lamp.IsOn;
        settings.Wobbly = wobbly.IsOn;
        settings.WallpaperMinutes = Whole(rotate, settings.WallpaperMinutes);
        settings.SuspendMinutes = Whole(suspend, settings.SuspendMinutes);
        settings.WallpaperFolders = folders;
        return checkRequested ? SettingsResult.CheckUpdate : SettingsResult.Save;
    }

    private static string Version =>
        System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Dialogs).Assembly)
            ?.InformationalVersion ?? "dev";

    private static ToggleSwitch Switch(string header, bool on) => new() { Header = header, IsOn = on };

    private static NumberBox Number(string header, int value) => new()
    {
        Header = header,
        Value = value,
        Minimum = 0,
        Maximum = 1440,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
    };

    private static int Whole(NumberBox box, int fallback) =>
        double.IsNaN(box.Value) ? fallback : (int)Math.Clamp(box.Value, 0, 1440);

    public static async Task MessageAsync(XamlRoot root, string title, string text) =>
        await new ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
            CloseButtonText = "Đóng",
        }.ShowAsync();

    public static async Task<bool> ConfirmAsync(XamlRoot root, string title, string text, string action) =>
        await new ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
            PrimaryButtonText = action,
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Close,
        }.ShowAsync() == ContentDialogResult.Primary;

    /// <summary>
    /// Offers a new release. "Cập nhật" keeps the dialog open as a progress bar while <paramref name="download"/> runs.
    /// True when the installer has been downloaded and is ready to start.
    /// </summary>
    public static async Task<bool> UpdateAsync(XamlRoot root, ReleaseInfo release, string current,
        Func<IProgress<double>, Task> download)
    {
        var notes = release.Notes.Trim();
        if (notes.Length > 700) notes = notes[..700] + "…";
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Visibility = Visibility.Collapsed };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
        var panel = new StackPanel { Spacing = 10, MinWidth = 380, MaxWidth = 460 };
        panel.Children.Add(new TextBlock
        {
            Text = $"Có bản mới {release.Tag} (đang dùng {current}). Cập nhật xong app sẽ tự mở lại.",
            TextWrapping = TextWrapping.Wrap,
        });
        if (notes.Length > 0)
            panel.Children.Add(new ScrollViewer
            {
                MaxHeight = 160,
                Content = new TextBlock { Text = notes, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75 },
            });
        panel.Children.Add(bar);
        panel.Children.Add(status);

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = "Cập nhật web-untill",
            Content = panel,
            PrimaryButtonText = "Cập nhật",
            CloseButtonText = "Để sau",
            DefaultButton = ContentDialogButton.Primary,
        };
        var ready = false;
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            var deferral = e.GetDeferral();
            dialog.IsPrimaryButtonEnabled = false;
            bar.Visibility = Visibility.Visible;
            status.Text = "Đang tải bản cài đặt…";
            try
            {
                await download(new Progress<double>(value => bar.Value = value));
                ready = true;
            }
            catch (Exception ex)
            {
                Log.Error("update download", ex);
                status.Text = "Tải không được: " + ex.Message;
                bar.Visibility = Visibility.Collapsed;
                dialog.IsPrimaryButtonEnabled = true;
                e.Cancel = true;
            }
            finally
            {
                deferral.Complete();
            }
        };
        await dialog.ShowAsync();
        return ready;
    }
}

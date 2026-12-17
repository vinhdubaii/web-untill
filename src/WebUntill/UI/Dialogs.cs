using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WebUntill;

public enum SettingsResult { Cancel, Save, Quit }

public static class Dialogs
{
    /// <summary>Adds a site, or edits <paramref name="app"/> in place. Null when cancelled.</summary>
    public static async Task<WebApp?> EditAppAsync(XamlRoot root, WebApp? app)
    {
        var url = new TextBox { Header = "Địa chỉ web", PlaceholderText = "vd: youtube.com", Text = app?.Url ?? "" };
        var name = new TextBox { Header = "Tên (để trống sẽ tự đặt)", Text = app?.Name ?? "" };
        var awake = new CheckBox { Content = "Giữ chạy nền (nhạc, thông báo)", IsChecked = app?.KeepAwake ?? false };
        var error = new TextBlock { Text = "Địa chỉ chưa đúng.", Visibility = Visibility.Collapsed };
        var panel = new StackPanel { Spacing = 12, MinWidth = 360 };
        foreach (var child in new UIElement[] { url, name, awake, error }) panel.Children.Add(child);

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
        return app;
    }

    public static async Task<SettingsResult> SettingsAsync(XamlRoot root, WindowId window, Settings settings,
        Action nextWallpaper)
    {
        var autostart = Switch("Tự khởi động khi Windows mở", Autostart.IsEnabled);
        var fullScreen = Switch("Toàn màn hình (F11)", settings.FullScreen);
        var stage = Switch("Stage Manager", settings.StageManager);
        var autoHide = Switch("Tự ẩn Dock", settings.DockAutoHide);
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

        var panel = new StackPanel { Spacing = 10, MinWidth = 420 };
        foreach (var child in new UIElement[] { autostart, fullScreen, stage, autoHide, rotate, suspend, list, add, next })
            panel.Children.Add(child);
        panel.Children.Add(new TextBlock
        {
            Text = $"Phiên bản {Version} · Ctrl+Alt+D: Dock · Ctrl+Alt+S: Stage Manager\n" +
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

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Secondary) return SettingsResult.Quit;
        if (result != ContentDialogResult.Primary) return SettingsResult.Cancel;

        try { Autostart.Set(autostart.IsOn); }
        catch (Exception ex) { Log.Error("autostart", ex); }
        settings.FullScreen = fullScreen.IsOn;
        settings.StageManager = stage.IsOn;
        settings.DockAutoHide = autoHide.IsOn;
        settings.WallpaperMinutes = Whole(rotate, settings.WallpaperMinutes);
        settings.SuspendMinutes = Whole(suspend, settings.SuspendMinutes);
        settings.WallpaperFolders = folders;
        return SettingsResult.Save;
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
}

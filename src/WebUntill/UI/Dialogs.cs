using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WebUntill;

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

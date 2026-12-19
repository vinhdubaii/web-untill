namespace WebUntill;

public enum SettingsPage { Profile, General, Desktop, Dock, Wallpaper, Effects, Shortcuts, About }

/// <param name="Glyph">Segoe Fluent Icons character for the sidebar.</param>
/// <param name="Keywords">Other words that should find this page, Vietnamese or English.</param>
/// <param name="Group">Pages of one group sit together, with a gap between groups.</param>
public sealed record SettingsEntry(SettingsPage Page, string Title, string Glyph, string Keywords, int Group);

public sealed record Shortcut(string Keys, string What);

/// <summary>The pages of the Settings window and the search over them. No UI types here so it can be tested anywhere.</summary>
public static class SettingsCatalog
{
    public static IReadOnlyList<SettingsEntry> All { get; } = new SettingsEntry[]
    {
        new(SettingsPage.Profile, "Hồ sơ", "\uE77B", "ảnh đại diện avatar tên người dùng tài khoản profile logo", 0),
        new(SettingsPage.General, "Chung", "\uE713", "khởi động tự động autostart toàn màn hình f11 cập nhật bản mới update", 1),
        new(SettingsPage.Desktop, "Desktop & Stage Manager", "\uE8A9", "stage manager tạm ngưng web nền giữ chạy suspend hiệu năng bộ nhớ", 1),
        new(SettingsPage.Dock, "Dock", "\uE7F4", "tự ẩn luôn hiện toàn màn hình mép dưới", 1),
        new(SettingsPage.Wallpaper, "Hình nền", "\uE91B", "wallpaper thư mục ảnh đổi nền xoay", 1),
        new(SettingsPage.Effects, "Hiệu ứng", "\uE945", "chuyển động magic lamp wobbly animation phóng to", 1),
        new(SettingsPage.Shortcuts, "Phím tắt", "\uE765", "bàn phím hotkey keyboard ctrl alt", 2),
        new(SettingsPage.About, "Giới thiệu", "\uE946", "phiên bản version cập nhật thoát dữ liệu about", 2),
    };

    /// <summary>The pages whose name or keywords contain every word typed, ignoring case and accents.</summary>
    public static IReadOnlyList<SettingsEntry> Search(string query)
    {
        var words = LaunchpadLayout.Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return All;
        return All.Where(entry =>
        {
            var text = LaunchpadLayout.Fold(entry.Title + " " + entry.Keywords);
            return words.All(text.Contains);
        }).ToList();
    }

    /// <summary>Keep in step with the keys registered in MainWindow.OnLoaded.</summary>
    public static IReadOnlyList<Shortcut> Shortcuts { get; } = new Shortcut[]
    {
        new("F11", "Toàn màn hình"),
        new("Ctrl+Alt+D", "Dock luôn hiện / tự ẩn"),
        new("Ctrl+Alt+S", "Bật / tắt Stage Manager"),
        new("Ctrl+Alt+L", "Mở Launchpad"),
        new("Ctrl+Alt+F", "Mở Finder"),
        new("Ctrl+Alt+,", "Mở Cài đặt"),
        new("Ctrl+Alt+M", "Thu nhỏ cửa sổ đang chọn"),
        new("Ctrl+Alt+W", "Đóng cửa sổ đang chọn"),
        new("Ctrl+Alt+↑", "Mission Control"),
        new("Ctrl+Alt+← / →", "Chuyển Desktop"),
        new("Ctrl+Alt+1…9", "Đến Desktop số 1…9"),
        new("Ctrl+Alt+Q", "Thoát web-untill"),
    };
}

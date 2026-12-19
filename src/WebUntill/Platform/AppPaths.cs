namespace WebUntill;

public static class AppPaths
{
    public static string Data { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "web-untill");

    public static string Settings => Path.Combine(Data, "settings.json");
    public static string LogFile => Path.Combine(Data, "app.log");
    public static string Icons => Path.Combine(Data, "icons");
    public static string Icon(string appId) => Path.Combine(Icons, appId + ".png");

    /// <summary>The user's picture, copied here so it still shows when the original is moved or deleted.</summary>
    public static string Avatars => Path.Combine(Data, "avatar");
    public static string Avatar(string file) => Path.Combine(Avatars, Path.GetFileName(file));

    /// <summary>Drop pictures here to use them as wallpapers.</summary>
    public static string UserWallpapers => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "web-untill");

    public static string WindowsWallpapers => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Web");
}

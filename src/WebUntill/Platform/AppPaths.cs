namespace WebUntill;

public static class AppPaths
{
    public static string Data { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "web-untill");

    public static string Settings => Path.Combine(Data, "settings.json");
    public static string LogFile => Path.Combine(Data, "app.log");
    public static string Icons => Path.Combine(Data, "icons");
    public static string Icon(string appId) => Path.Combine(Icons, appId + ".png");

    /// <summary>Drop pictures here to use them as wallpapers.</summary>
    public static string UserWallpapers => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "web-untill");

    public static string WindowsWallpapers => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Web");
}

namespace WebUntill;

public sealed record Bounds(double X, double Y, double Width, double Height)
{
    public const double MinWidth = 360;
    public const double MinHeight = 240;
    private const double Reachable = 80;

    /// <summary>Keeps the size sane and enough of the title bar on screen to grab it again.</summary>
    public Bounds Clamp(double areaWidth, double areaHeight)
    {
        var width = Math.Clamp(Width, MinWidth, Math.Max(MinWidth, areaWidth));
        var height = Math.Clamp(Height, MinHeight, Math.Max(MinHeight, areaHeight));
        var x = Math.Clamp(X, Math.Min(0, Reachable - width), Math.Max(0, areaWidth - Reachable));
        var y = Math.Clamp(Y, 0, Math.Max(0, areaHeight - Reachable));
        return new Bounds(x, y, width, height);
    }
}

public sealed class WebApp
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    /// <summary>Never suspend this app in the background (music, chat notifications).</summary>
    public bool KeepAwake { get; set; }
    public Bounds? LastBounds { get; set; }
    /// <summary>Pixel size of the cached icon; small ones are fetched again.</summary>
    public int IconSize { get; set; }
    /// <summary>The icon has its own background and fills the Dock tile.</summary>
    public bool IconFull { get; set; }
    /// <summary>The user picked this icon, so never replace it.</summary>
    public bool CustomIcon { get; set; }
}

public sealed class Settings
{
    public List<WebApp> Apps { get; set; } = new();
    public List<string> WallpaperFolders { get; set; } = new();
    public string? CurrentWallpaper { get; set; }
    /// <summary>0 turns rotation off.</summary>
    public int WallpaperMinutes { get; set; } = 30;
    /// <summary>0 turns suspending off.</summary>
    public int SuspendMinutes { get; set; } = 5;
    public bool StageManager { get; set; } = true;
    /// <summary>false: Always Show (windows never cover the Dock). true: Auto-hide.</summary>
    public bool DockAutoHide { get; set; } = true;
    /// <summary>Hide the Dock while a page is full screen, even when it is set to Always Show.</summary>
    public bool DockHideInFullScreen { get; set; } = true;
    /// <summary>Look for a new release on GitHub when the app starts.</summary>
    public bool CheckUpdates { get; set; } = true;
    public bool FullScreen { get; set; } = true;
    /// <summary>Master switch for all motion.</summary>
    public bool Effects { get; set; } = true;
    public bool MagicLamp { get; set; } = true;
    public bool Wobbly { get; set; } = true;

    public static Settings CreateDefault() => new()
    {
        Apps =
        {
            new WebApp { Name = "Google", Url = "https://www.google.com/" },
            new WebApp { Name = "YouTube", Url = "https://www.youtube.com/" },
        },
    };
}

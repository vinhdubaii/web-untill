using System.Text.Json.Serialization;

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
    /// <summary>A page opened for one document (a Google shortcut from Finder). Never in the Launchpad, Dock or settings.</summary>
    [JsonIgnore]
    public bool Transient { get; set; }
}

public sealed class Settings
{
    /// <summary>Every site that was added. This is what the Launchpad shows.</summary>
    public List<WebApp> Apps { get; set; } = new();
    /// <summary>Ids of the sites pinned to the Dock, in Dock order. Null in files from before the Launchpad.</summary>
    public List<string>? DockApps { get; set; }
    public List<string> WallpaperFolders { get; set; } = new();
    public string? CurrentWallpaper { get; set; }
    /// <summary>0 turns rotation off.</summary>
    public int WallpaperMinutes { get; set; } = 30;
    /// <summary>0 turns suspending off.</summary>
    public int SuspendMinutes { get; set; } = 5;
    public bool StageManager { get; set; } = true;
    /// <summary>How many desktops (Spaces) there are. Their windows are not kept between runs.</summary>
    public int SpaceCount { get; set; } = 1;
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
    /// <summary>Where the Finder window was last left.</summary>
    public Bounds? FinderBounds { get; set; }
    /// <summary>Finder shows a list instead of icons.</summary>
    public bool FinderListView { get; set; }
    /// <summary>Where the Settings window was last left.</summary>
    public Bounds? SettingsBounds { get; set; }
    /// <summary>The name shown in Settings. Empty means the Windows user name.</summary>
    public string? UserName { get; set; }
    /// <summary>File name of the avatar inside the avatar folder, or null for the initial letter.</summary>
    public string? AvatarFile { get; set; }

    [JsonIgnore]
    public string DisplayName => Profile.Clean(UserName) is { Length: > 0 } name ? name : Profile.Clean(Environment.UserName);

    public bool IsPinned(WebApp app) => DockApps?.Contains(app.Id) == true;

    public void Pin(WebApp app)
    {
        DockApps ??= new();
        if (!DockApps.Contains(app.Id)) DockApps.Add(app.Id);
    }

    public void Unpin(WebApp app) => DockApps?.Remove(app.Id);

    public IReadOnlyList<WebApp> PinnedApps() => (DockApps ?? new())
        .Select(id => Apps.FirstOrDefault(a => a.Id == id)).OfType<WebApp>().ToList();

    /// <summary>Moves a pinned site along the Dock. The order in the Launchpad stays as it is.</summary>
    public void MovePinned(WebApp app, int delta)
    {
        var from = DockApps?.IndexOf(app.Id) ?? -1;
        var to = from + delta;
        if (from < 0 || to < 0 || to >= DockApps!.Count) return;
        (DockApps[from], DockApps[to]) = (DockApps[to], DockApps[from]);
    }

    /// <summary>Fills in the pins of an older settings file and drops ids that no longer exist.</summary>
    public Settings Normalize()
    {
        Apps ??= new();
        WallpaperFolders ??= new();
        SpaceCount = Math.Clamp(SpaceCount, 1, SpaceModel.Max);
        UserName = Profile.Clean(UserName) is { Length: > 0 } user ? user : null;
        // The file name is joined onto a folder, so a hand-edited path must never get through.
        if (AvatarFile is not null && !Profile.IsSafeFileName(AvatarFile)) AvatarFile = null;
        // Before the Launchpad every site was in the Dock, so an old list stays pinned.
        DockApps ??= Apps.Select(a => a.Id).ToList();
        var known = Apps.Select(a => a.Id).ToHashSet();
        DockApps = DockApps.Where(known.Contains).Distinct().ToList();
        return this;
    }

    public static Settings CreateDefault() => new Settings
    {
        Apps =
        {
            new WebApp { Name = "Google", Url = "https://www.google.com/" },
            new WebApp { Name = "YouTube", Url = "https://www.youtube.com/" },
        },
    }.Normalize();
}

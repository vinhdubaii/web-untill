using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace WebUntill;

/// <summary>What the windows, Dock and Stage strip can ask the desktop to do.</summary>
public interface IShell
{
    UIElement Surface { get; }
    /// <summary>Handle of the desktop window, the owner of Windows' own file dialogs.</summary>
    IntPtr Handle { get; }
    bool Wobbly { get; }
    IReadOnlyList<WebApp> Apps { get; }
    bool FinderListView { get; set; }
    /// <summary>The settings the Settings window shows. Change them through <see cref="ApplySettings"/>.</summary>
    Settings Settings { get; }
    Bounds DisplayedBounds(DesktopWindow window);
    void Focus(DesktopWindow window);
    void Close(DesktopWindow window);
    void Minimize(DesktopWindow window);
    void Restore(DesktopWindow window);
    void ToggleZoom(DesktopWindow window);
    void Detach(DesktopWindow window);
    bool CanDetach(DesktopWindow window);
    void Move(DesktopWindow window, Bounds bounds);
    void MoveFinished(DesktopWindow window);
    Task<WebWindow?> OpenPopupAsync(WebWindow opener);
    void SetContentFullScreen(WebWindow window, bool on);
    void IconChanged();

    void Open(WebApp app);
    void OpenNew(WebApp app);
    void AddApp();
    void EditApp(WebApp app);
    void RemoveApp(WebApp app);
    void MoveApp(WebApp app, int delta);
    void MovePinned(WebApp app, int delta);
    bool IsPinned(WebApp app);
    void SetPinned(WebApp app, bool pinned);
    void OpenFinder();
    void OpenFinderNew();
    void OpenDocument(GoogleDoc doc);
    /// <summary>Shows a picture, video, sound, PDF or text in a window of its own. False when web-untill cannot show this file.</summary>
    Task<bool> ViewFileAsync(string path);
    void ToggleLaunchpad();
    bool StageManagerOn { get; }
    void ActivateStage(int stageId);
    void MergeStage(int stageId);
    void CloseStage(int stageId);
    void ToggleStageManager();
    /// <summary>Opens the Settings window, or brings it to the front.</summary>
    void ShowSettings();
    /// <summary>Runs <paramref name="change"/> on the settings, saves them and lets the Dock, windows and wallpaper follow.</summary>
    void ApplySettings(Action change);
    /// <summary>The user's name or picture changed (already stored in the settings): save and redraw the top bar.</summary>
    void ProfileChanged();
    void HoldDock(bool hold);

    // Top bar
    /// <summary>The window in front on the Space that is showing, or null for the bare desktop.</summary>
    DesktopWindow? FocusedWindow { get; }
    bool DockAutoHide { get; }
    bool IsFullScreen { get; }
    void ToggleDock();
    void ToggleFullScreen();
    void ShowAbout();
    void CheckForUpdates();
    void NextWallpaper();
    void Quit();

    // Spaces and Mission Control
    int SpaceCount { get; }
    /// <summary>Position of the Space that is showing, starting at 0.</summary>
    int ActiveSpace { get; }
    /// <summary>Position of the Space that holds <paramref name="window"/>, or -1.</summary>
    int SpaceOf(DesktopWindow window);
    void SwitchSpace(int index);
    void AddSpace();
    void RemoveSpace(int index);
    void MoveToSpace(DesktopWindow window, int index);
    /// <summary>Brings a window to the front, going to its Space and taking it out of the Dock if needed.</summary>
    void Reveal(DesktopWindow window);
    void ToggleMissionControl();
}

public static class Ui
{
    public static SolidColorBrush Brush(byte a, byte r, byte g, byte b) =>
        new(ColorHelper.FromArgb(a, r, g, b));

    public static SolidColorBrush Clear => new(Colors.Transparent);

    /// <summary>A button with no chrome of its own, including on hover and press.</summary>
    public static Button Plain(object content, Brush? background = null, Brush? hover = null)
    {
        var button = new Button
        {
            Content = content,
            Background = background ?? Clear,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
        };
        button.Resources["ButtonBackgroundPointerOver"] = hover ?? background ?? Clear;
        button.Resources["ButtonBackgroundPressed"] = hover ?? background ?? Clear;
        return button;
    }

    /// <param name="keys">Shortcut shown at the right of the item, for example "Ctrl+Alt+W".</param>
    public static MenuFlyoutItem Item(string text, Action run, bool enabled = true, string? keys = null)
    {
        var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
        if (keys != null) item.KeyboardAcceleratorTextOverride = keys;
        item.Click += (_, _) => run();
        return item;
    }

    public static ToggleMenuFlyoutItem Check(string text, bool on, Action run, string? keys = null)
    {
        var item = new ToggleMenuFlyoutItem { Text = text, IsChecked = on };
        if (keys != null) item.KeyboardAcceleratorTextOverride = keys;
        item.Click += (_, _) => run();
        return item;
    }
}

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
    void ToggleLaunchpad();
    bool StageManagerOn { get; }
    void ActivateStage(int stageId);
    void MergeStage(int stageId);
    void CloseStage(int stageId);
    void ToggleStageManager();
    void ShowSettings();
    void HoldDock(bool hold);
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

    public static MenuFlyoutItem Item(string text, Action run, bool enabled = true)
    {
        var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
        item.Click += (_, _) => run();
        return item;
    }
}

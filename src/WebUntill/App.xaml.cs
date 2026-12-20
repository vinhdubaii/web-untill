using Microsoft.UI.Xaml;

namespace WebUntill;

public partial class App : Application
{
    private MainWindow? _window;
    private SingleInstance? _instance;

    public App()
    {
        InitializeComponent();
        // Logged only: hiding an unknown XAML failure would leave the app in a broken state.
        UnhandledException += (_, e) => Log.Error("unhandled", e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _instance = SingleInstance.Claim();
        if (_instance is null)
        {
            Environment.Exit(0);
            return;
        }

        // One shared, persistent web profile. Must be set before the first WebView2 is created;
        // the default location is next to the exe and would be lost on every update.
        var profile = System.IO.Path.Combine(AppPaths.Data, "webview");
        Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", profile);
        // Browser processes left over from a run that did not end cleanly would keep playing the old pages.
        WebViewOrphans.Kill(profile);

        _window = new MainWindow();
        _window.Activate();

        var window = _window;
        _instance.OnSecondLaunch(() => window.DispatcherQueue.TryEnqueue(window.BringToFront));
    }
}

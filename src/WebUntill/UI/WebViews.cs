using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Controls;

namespace WebUntill;

/// <summary>Closing a window must end its page: no sound, no timers, no process left behind.</summary>
internal static class WebViews
{
    public static void Teardown(WebView2 view)
    {
        try
        {
            if (view.CoreWebView2 is { } core)
            {
                // A suspended page cannot be told anything, and a playing one would go on after its window is gone.
                if (core.IsSuspended) core.Resume();
                core.IsMuted = true;
                core.Stop();
                core.Navigate("about:blank"); // drops the page, its scripts, sockets and media at once
            }
        }
        catch (Exception ex) when (Expected(ex))
        {
            Log.Error("webview stop", ex);
        }

        try
        {
            view.Close(); // releases the browser; the last one to close lets the shared browser process end
        }
        catch (Exception ex) when (Expected(ex))
        {
            Log.Error("webview close", ex);
        }
    }

    private static bool Expected(Exception ex) =>
        ex is COMException or InvalidOperationException or ObjectDisposedException or ArgumentException;
}

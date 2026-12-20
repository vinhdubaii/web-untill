using System.Diagnostics;
using System.Text;

namespace WebUntill;

/// <summary>
/// WebView2 browser processes that outlived the app (it was killed, or crashed) keep running the old pages, and a new
/// WebView on the same profile would join them. They are ended before the first WebView of this run is created.
/// </summary>
public static class WebViewOrphans
{
    public static void Kill(string dataFolder)
    {
        try
        {
            // Cheap check first: most of the time there is nothing, and starting PowerShell costs a second.
            if (Process.GetProcessesByName("msedgewebview2").Length == 0) return;

            // Only what started before this run, and only what uses our profile folder (other apps keep theirs).
            var limit = new DateTimeOffset(Process.GetCurrentProcess().StartTime).ToUnixTimeMilliseconds();
            var script =
                $"$dir = '{dataFolder.Replace("'", "''")}'\n" +
                $"$limit = [DateTimeOffset]::FromUnixTimeMilliseconds({limit}).UtcDateTime\n" +
                "Get-CimInstance Win32_Process -Filter \"Name='msedgewebview2.exe'\" | " +
                "Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($dir, [StringComparison]::OrdinalIgnoreCase) -ge 0 " +
                "-and $_.CreationDate.ToUniversalTime() -lt $limit } | " +
                "ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }";
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            using var shell = Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -NonInteractive -EncodedCommand {encoded}")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            });
            if (shell is null || shell.WaitForExit(8000)) return;
            shell.Kill();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException
                                       or UnauthorizedAccessException)
        {
            Log.Error("webview orphans", ex);
        }
    }
}

using System.ComponentModel;
using System.Diagnostics;

namespace WebUntill;

/// <summary>The Windows Recycle Bin, shown in Explorer.</summary>
public static class RecycleBin
{
    public static void Open()
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Log.Error("recycle bin", ex);
        }
    }
}

using System.Runtime.InteropServices;

namespace WebUntill;

/// <summary>Where Windows keeps the user's usual folders.</summary>
public static class KnownFolders
{
    private static readonly Guid DownloadsId = new("374DE290-123F-4565-9164-39C4925E467B");

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags,
        IntPtr token, out IntPtr path);

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr pointer);

    public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    public static string Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    public static string Recent => Environment.GetFolderPath(Environment.SpecialFolder.Recent);

    public static string Downloads
    {
        get
        {
            try
            {
                if (SHGetKnownFolderPath(DownloadsId, 0, IntPtr.Zero, out var pointer) == 0)
                {
                    try { if (Marshal.PtrToStringUni(pointer) is { Length: > 0 } path) return path; }
                    finally { CoTaskMemFree(pointer); }
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                Log.Error("known folder", ex);
            }
            return Path.Combine(Home, "Downloads");
        }
    }

    /// <summary>The OneDrive folder, if OneDrive is set up for this user.</summary>
    public static string? OneDrive
    {
        get
        {
            foreach (var name in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
                if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } path && Directory.Exists(path))
                    return path;
            return null;
        }
    }

    /// <summary>Google Drive for desktop in "mirror" mode keeps a plain folder in the user's profile.</summary>
    public static string? GoogleDriveFolder
    {
        get
        {
            foreach (var name in new[] { "My Drive", "Google Drive" })
            {
                var path = Path.Combine(Home, name);
                if (Directory.Exists(path)) return path;
            }
            return null;
        }
    }
}

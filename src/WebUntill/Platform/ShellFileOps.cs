using System.Runtime.InteropServices;

namespace WebUntill;

public enum ShellResult { Done, Cancelled, Failed }

/// <summary>
/// Copy, move and delete through the Windows shell, the way Explorer does: its progress and conflict
/// dialogs ask before anything is replaced, and deleting goes to the Recycle Bin. Nothing here ever
/// deletes or overwrites on its own.
/// </summary>
public static class ShellFileOps
{
    public enum Operation : uint { Move = 1, Copy = 2, Delete = 3 }

    private const ushort AllowUndo = 0x0040;          // FOF_ALLOWUNDO: to the Recycle Bin
    private const ushort RenameOnCollision = 0x0008;  // FOF_RENAMEONCOLLISION: "name - Copy" instead of asking
    private const ushort WantNukeWarning = 0x4000;    // FOF_WANTNUKEWARNING: warn when it cannot be recycled
    private const int ErrorCancelled = 0x75;          // DE_OPCANCELLED

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr Window;
        public uint Function;
        [MarshalAs(UnmanagedType.LPWStr)] public string From;
        [MarshalAs(UnmanagedType.LPWStr)] public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool AnyAborted;
        public IntPtr NameMappings;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Title;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref ShFileOpStruct operation);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileExW(string existing, string target, uint flags);

    /// <summary>
    /// Renames within one folder. Never replaces anything: with no flags Windows fails when the target exists,
    /// and it still accepts a change of letter case only ("a" to "A"), which Directory.Move refuses.
    /// </summary>
    public static bool Rename(string from, string to, out int error)
    {
        error = 0;
        if (Refuse(from) != null || Refuse(to) != null) return false;
        if (MoveFileExW(from, to, 0)) return true;
        error = Marshal.GetLastWin32Error();
        return false;
    }

    /// <summary>Why an item must not be handed to the shell, or null. Wildcards and drive roots are never allowed.</summary>
    public static string? Refuse(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return "Đường dẫn không hợp lệ.";
        if (path.IndexOfAny(new[] { '*', '?', '\0' }) >= 0) return "Đường dẫn không hợp lệ.";
        var root = Path.GetPathRoot(path);
        if (root != null && string.Equals(root.TrimEnd('\\', '/'), path.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            return "Không thể thao tác trên cả một ổ đĩa.";
        return null;
    }

    /// <param name="folder">Destination for copy and move; null for delete.</param>
    /// <param name="renameOnCollision">Pasting a copy into its own folder: make "name - Copy" rather than ask.</param>
    public static Task<ShellResult> RunAsync(Operation operation, IReadOnlyList<string> paths, string? folder,
        IntPtr owner, bool renameOnCollision = false)
    {
        var source = new TaskCompletionSource<ShellResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (paths.Count == 0 || paths.Any(p => Refuse(p) != null) || (operation != Operation.Delete && folder is null))
        {
            source.SetResult(ShellResult.Failed);
            return source.Task;
        }

        // The shell wants a single-threaded apartment; the UI thread must stay free while its dialogs are open.
        var thread = new Thread(() =>
        {
            try
            {
                var flags = operation == Operation.Delete ? (ushort)(AllowUndo | WantNukeWarning) : AllowUndo;
                if (renameOnCollision) flags |= RenameOnCollision;
                var op = new ShFileOpStruct
                {
                    Window = owner,
                    Function = (uint)operation,
                    From = string.Join('\0', paths) + '\0', // the marshaller adds the second terminator
                    To = folder is null ? null : folder + '\0',
                    Flags = flags,
                };
                var code = SHFileOperationW(ref op);
                if (code == 0 && !op.AnyAborted) source.SetResult(ShellResult.Done);
                else if (code == ErrorCancelled || op.AnyAborted) source.SetResult(ShellResult.Cancelled);
                else
                {
                    Log.Write($"shell file operation {operation} failed with 0x{code:X}");
                    source.SetResult(ShellResult.Failed);
                }
            }
            catch (Exception ex)
            {
                Log.Error("shell file operation", ex);
                source.SetResult(ShellResult.Failed);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return source.Task;
    }
}

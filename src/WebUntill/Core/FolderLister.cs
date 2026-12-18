using System.IO.Enumeration;

namespace WebUntill;

public enum ListError { None, AccessDenied, NotFound, Other }

public sealed record ListResult(IReadOnlyList<FinderEntry> Entries, ListError Error, string? Message = null);

/// <summary>Reads one folder. Meant to run off the UI thread; a network or removable drive can take its time.</summary>
public static class FolderLister
{
    private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
    private const FileAttributes OfflineFile = FileAttributes.Offline;

    /// <summary>True for a cloud file that is not on this machine: reading it would download it.</summary>
    public static bool IsPlaceholder(FileAttributes attributes) =>
        (attributes & (RecallOnOpen | RecallOnDataAccess | OfflineFile)) != 0;

    public static ListResult List(string folder, CancellationToken cancel)
    {
        try
        {
            // Non-recursive, so nothing below an entry is ever opened (junctions and links included).
            // IgnoreInaccessible stays off: with it, a folder we may not read would just look empty.
            var options = new EnumerationOptions
            {
                IgnoreInaccessible = false,
                RecurseSubdirectories = false,
                ReturnSpecialDirectories = false,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            };
            var entries = new List<FinderEntry>();
            var listing = new FileSystemEnumerable<FinderEntry>(folder, Transform, options);
            foreach (var entry in listing)
            {
                if ((entries.Count & 255) == 0) cancel.ThrowIfCancellationRequested();
                entries.Add(entry);
            }
            cancel.ThrowIfCancellationRequested();
            return new ListResult(entries, ListError.None);
        }
        catch (UnauthorizedAccessException)
        {
            return new ListResult(Array.Empty<FinderEntry>(), ListError.AccessDenied,
                "Bạn không có quyền mở thư mục này.");
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            return new ListResult(Array.Empty<FinderEntry>(), ListError.NotFound,
                "Không tìm thấy thư mục này. Có thể nó đã bị đổi tên, xóa hoặc ổ đĩa đã được rút ra.");
        }
        catch (Exception ex) when (ex is IOException or System.Security.SecurityException)
        {
            return new ListResult(Array.Empty<FinderEntry>(), ListError.Other,
                "Không đọc được thư mục này: " + ex.Message);
        }
    }

    /// <summary>The Windows "Recent" folder: shortcuts to recently used items, newest first.</summary>
    public static ListResult ListRecent(string folder, CancellationToken cancel, int limit = 200)
    {
        var result = List(folder, cancel);
        if (result.Error != ListError.None) return result;
        var shortcuts = result.Entries
            .Where(e => !e.IsFolder && e.Extension == ".lnk")
            .Select(e => e with { Label = Path.GetFileNameWithoutExtension(e.Name) })
            .OrderByDescending(e => e.Modified)
            .Take(limit)
            .ToList();
        return new ListResult(shortcuts, ListError.None);
    }

    private static FinderEntry Transform(ref FileSystemEntry entry)
    {
        var directory = entry.IsDirectory;
        return new FinderEntry
        {
            Name = entry.FileName.ToString(),
            FullPath = entry.ToFullPath(),
            IsFolder = directory,
            Size = directory ? 0 : entry.Length,
            Modified = entry.LastWriteTimeUtc.LocalDateTime,
            IsPlaceholder = !directory && IsPlaceholder(entry.Attributes),
        };
    }
}

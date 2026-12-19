using System.ComponentModel;
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WebUntill;

/// <summary>
/// Shows one file inside web-untill: a picture, a video, a sound, a PDF or a text. The page (Web/viewer)
/// is ours and the file is served to it by this window from a made-up address, so the file is never
/// opened as a web page: text is sent as plain text, and a .html file is shown as source.
/// The window serves only the one file it was opened for, whatever the page asks for.
/// </summary>
public sealed class ViewerWindow : HtmlWindow
{
    private const string FileHost = "file.webuntill.local";

    private readonly ViewKind _kind;
    private readonly string _extension;

    public string FilePath { get; }

    public override string Title => Path.GetFileName(FilePath);
    public override string DockKey => "viewer:" + Number;
    public override string IconStamp => "viewer:" + FilePath;

    public ViewerWindow(IShell shell, int number, string path, ViewKind kind) : base(shell, number, "viewer/index.html")
    {
        FilePath = path;
        _kind = kind;
        _extension = Path.GetExtension(path);
        ServeRanged(FileHost, FileAsync);

        Bridge.On("viewer.info", _ =>
        {
            var info = new FileInfo(FilePath);
            var name = Path.GetFileName(FilePath);
            return new
            {
                name,
                kind = _kind.ToString().ToLowerInvariant(),
                mime = ViewKinds.MimeOf(_extension, _kind),
                size = info.Exists ? info.Length : 0,
                modified = info.Exists ? new DateTimeOffset(info.LastWriteTime).ToUnixTimeMilliseconds() : 0,
                tooBig = _kind == ViewKind.Text && info.Exists && info.Length > ViewKinds.MaxTextBytes,
                url = $"https://{FileHost}/{Uri.EscapeDataString(name)}",
            };
        });
        // Only "show in Explorer": opening the file with its own program would run a script or a program.
        Bridge.On("viewer.explorer", _ =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"/select,\"{FilePath}\"" });
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                Log.Error("viewer explorer", ex);
            }
            return null;
        });
    }

    /// <summary>What this file can be shown as; None when it cannot be shown here.</summary>
    public static ViewKind Classify(string path)
    {
        try
        {
            var kind = ViewKinds.ByExtension(Path.GetExtension(path));
            if (kind != ViewKind.None) return kind;
            // No known extension: a small file whose first bytes are text is shown as text.
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > ViewKinds.MaxTextBytes || Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".dll" or ".msi" or ".lnk") return ViewKind.None;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var sample = new byte[4096];
            var read = file.Read(sample, 0, sample.Length);
            return ViewKinds.LooksLikeText(sample.AsSpan(0, read)) ? ViewKind.Text : ViewKind.None;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ViewKind.None;
        }
    }

    // The path after the host is ignored: this window serves its own file and nothing else.
    private async Task<Resource?> FileAsync(Uri uri, string? range)
    {
        var mime = ViewKinds.MimeOf(_extension, _kind);
        if (_kind == ViewKind.Text)
        {
            var info = new FileInfo(FilePath);
            if (!info.Exists || info.Length > ViewKinds.MaxTextBytes) return null;
            var text = ViewKinds.ToUtf8(await File.ReadAllBytesAsync(FilePath));
            return new Resource(new MemoryStream(text), mime);
        }

        var file = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = file.Length;
        var parsed = ByteRange.Parse(range, length, out var unsatisfiable);
        if (parsed is null)
        {
            if (!unsatisfiable) return new Resource(file, mime, 200, "Accept-Ranges: bytes\r\n");
            file.Dispose();
            return new Resource(new MemoryStream(), mime, 416, $"Content-Range: bytes */{length}\r\n");
        }
        var (start, end) = parsed.Value;
        var count = end - start + 1;
        return new Resource(new SliceStream(file, start, count), mime, 206,
            $"Accept-Ranges: bytes\r\nContent-Range: bytes {start}-{end}/{length}\r\nContent-Length: {count}\r\n");
    }

    public override FrameworkElement CreateIcon(double size) => new Border
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size * 0.23),
        Background = Ui.Brush(255, 235, 235, 240),
        Child = new FontIcon { Glyph = "\uE7C3", FontSize = size * 0.5, Foreground = Ui.Brush(255, 90, 90, 100) },
    };
}

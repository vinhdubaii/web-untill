using System.ComponentModel;
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Windows.System;

namespace WebUntill;

/// <summary>
/// What the user can do to files: copy, cut, paste, move to the Recycle Bin, rename, new folder.
/// Nothing here deletes or overwrites by itself: Windows does the work (and asks) through
/// <see cref="ShellFileOps"/>, and a rename never replaces an existing item.
/// </summary>
public sealed partial class FinderWindow
{
    private bool _busy;
    private string? _pendingRename;

    // Only a real folder can be changed. "Gần đây" and "Ứng dụng" are views, not places.
    private bool IsWritable => _history.HasCurrent && _history.Current.Kind == Place.Folder;

    private void WireCell(FinderCell cell)
    {
        cell.RenameCommitted += OnRenameCommitted;
        cell.RenameCancelled += _ =>
        {
            _renameIndex = -1;
            _panel.Refresh();
            FocusContent();
        };
    }

    private bool HandleOpsKey(VirtualKey key, bool ctrl, bool shift)
    {
        switch (key)
        {
            case VirtualKey.C when ctrl: CopySelection(cut: false); return true;
            case VirtualKey.X when ctrl: CopySelection(cut: true); return true;
            case VirtualKey.V when ctrl: PasteHere(); return true;
            case VirtualKey.N when ctrl && shift: NewFolder(); return true;
            case VirtualKey.Delete: DeleteSelection(); return true;
            case VirtualKey.F2: BeginRename(); return true;
        }
        return false;
    }

    // ---- copy, cut, paste ----

    private List<FinderEntry> ChangeableSelection() =>
        IsWritable ? SelectedEntries().Where(e => e.App == null).ToList() : new List<FinderEntry>();

    private void CopySelection(bool cut)
    {
        var chosen = ChangeableSelection();
        if (chosen.Count == 0) return;
        FinderClipboard.Set(chosen.Select(e => e.FullPath), cut);
        ShowNotice(cut ? $"Đã cắt {chosen.Count} mục. Mở thư mục đích và bấm Ctrl+V."
                       : $"Đã sao chép {chosen.Count} mục. Mở thư mục đích và bấm Ctrl+V.");
    }

    private async void PasteHere()
    {
        if (_busy || !IsWritable || !FinderClipboard.HasItems) return;
        var destination = _history.Current.Path;
        var paths = FinderClipboard.Paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (paths.Count == 0)
        {
            FinderClipboard.Clear();
            ShowNotice("Các mục đã chép không còn nữa.");
            return;
        }

        var items = paths.Select(p => new FinderEntry
        {
            Name = Path.GetFileName(p),
            FullPath = p,
            IsFolder = Directory.Exists(p),
        }).ToList();
        if (PathRules.CheckTransfer(items, destination) is { } problem)
        {
            ShowNotice(problem);
            return;
        }

        var cut = FinderClipboard.Cut;
        // Moving something into the folder it is already in changes nothing.
        if (cut) paths = paths.Where(p => !PathRules.SameFolder(PathRules.Parent(p) ?? "", destination)).ToList();
        if (paths.Count == 0) return;
        // A copy pasted next to its original becomes "name - Copy"; anywhere else Windows asks before replacing.
        var sameFolder = !cut && paths.All(p => PathRules.SameFolder(PathRules.Parent(p) ?? "", destination));

        _busy = true;
        try
        {
            var result = await ShellFileOps.RunAsync(cut ? ShellFileOps.Operation.Move : ShellFileOps.Operation.Copy,
                paths, destination, Shell.Handle, sameFolder);
            if (result == ShellResult.Failed) ShowNotice("Không dán được một số mục. Xem app.log để biết thêm.");
            if (cut && result == ShellResult.Done) FinderClipboard.Clear();
        }
        finally
        {
            _busy = false;
        }
        if (!_closed) Reload();
    }

    // ---- Recycle Bin ----

    private async void DeleteSelection()
    {
        if (_busy) return;
        var chosen = ChangeableSelection();
        if (chosen.Count == 0) return;

        _busy = true;
        try
        {
            // To the Recycle Bin, never "delete for good"; Windows warns by itself when it cannot recycle.
            var result = await ShellFileOps.RunAsync(ShellFileOps.Operation.Delete,
                chosen.Select(e => e.FullPath).ToList(), null, Shell.Handle);
            if (result == ShellResult.Failed) ShowNotice("Không chuyển được một số mục vào Thùng rác.");
        }
        finally
        {
            _busy = false;
        }
        if (!_closed) Reload(new HashSet<string>());
    }

    // ---- rename and new folder ----

    private void BeginRename()
    {
        var chosen = ChangeableSelection();
        if (chosen.Count != 1) return;
        _renameIndex = _view.IndexOf(chosen[0]);
        if (_renameIndex < 0) return;
        _panel.ScrollIntoView(_renameIndex);
        _panel.Refresh();
    }

    private void StartPendingRename()
    {
        if (_pendingRename is not { } path) return;
        var index = _view.FindIndex(e => string.Equals(e.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return; // not listed yet: the reload that follows will find it
        _pendingRename = null;
        _sel.Clear();
        _sel.Click(index, false, false);
        _renameIndex = index;
        _panel.ScrollIntoView(index);
        _panel.Refresh();
        UpdateStatus();
    }

    private void OnRenameCommitted(FinderEntry entry, string typed)
    {
        _renameIndex = -1;
        var name = typed.Trim();
        if (name == entry.Name || !IsWritable)
        {
            _panel.Refresh();
            FocusContent();
            return;
        }
        if (FileNames.Validate(name) is { } invalid)
        {
            ShowNotice(invalid);
            _panel.Refresh();
            return;
        }
        var parent = PathRules.Parent(entry.FullPath);
        if (parent is null)
        {
            _panel.Refresh();
            return;
        }
        var target = Path.Combine(parent, name);
        var onlyCase = string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase);
        if (!onlyCase && (File.Exists(target) || Directory.Exists(target)))
        {
            ShowNotice($"Đã có một mục tên \"{name}\" trong thư mục này.");
            _panel.Refresh();
            return;
        }
        if (!ShellFileOps.Rename(entry.FullPath, target, out var error))
        {
            ShowNotice("Không đổi tên được: " + new Win32Exception(error).Message);
            _panel.Refresh();
            return;
        }
        Reload(new HashSet<string> { target });
        FocusContent();
    }

    private void NewFolder()
    {
        if (!IsWritable) return;
        var parent = _history.Current.Path;
        try
        {
            var name = FileNames.Unique("Thư mục mới", n => File.Exists(Path.Combine(parent, n)) || Directory.Exists(Path.Combine(parent, n)), true);
            var path = Path.Combine(parent, name);
            Directory.CreateDirectory(path);
            _pendingRename = path;
            _search.Text = ""; // a filter would hide the new folder
            Reload();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowNotice("Không tạo được thư mục: " + ex.Message);
        }
    }

    // ---- menus ----

    private static void ShowInExplorer(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"/select,\"{path}\"" });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Log.Error("explorer", ex);
        }
    }

    private static void OpenFolderInExplorer(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Log.Error("explorer", ex);
        }
    }

    private void ShowMenu(Point position)
    {
        var menu = new MenuFlyout();
        var hit = _panel.HitTest(position);
        var chosen = SelectedEntries();
        var writable = IsWritable;

        if (hit >= 0 && chosen.Count > 0)
        {
            menu.Items.Add(Ui.Item("Mở", OpenSelection));
            if (writable)
            {
                if (chosen.Count == 1) menu.Items.Add(Ui.Item("Hiện trong Explorer", () => ShowInExplorer(chosen[0].FullPath)));
                menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(Ui.Item("Đổi tên", BeginRename, chosen.Count == 1));
                menu.Items.Add(Ui.Item("Sao chép", () => CopySelection(cut: false)));
                menu.Items.Add(Ui.Item("Cắt", () => CopySelection(cut: true)));
                menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(Ui.Item("Chuyển vào Thùng rác", DeleteSelection));
            }
        }
        else
        {
            if (writable)
            {
                menu.Items.Add(Ui.Item("Thư mục mới", NewFolder));
                menu.Items.Add(Ui.Item("Dán", PasteHere, FinderClipboard.HasItems));
                menu.Items.Add(new MenuFlyoutSeparator());
            }
            var sort = new MenuFlyoutSubItem { Text = "Sắp xếp theo" };
            foreach (var (key, text) in new[]
                     { (SortKey.Name, "Tên"), (SortKey.Modified, "Ngày sửa đổi"), (SortKey.Size, "Kích thước"), (SortKey.Kind, "Loại") })
            {
                var chosenKey = key;
                sort.Items.Add(Ui.Item((key == _sortKey ? "✓ " : "    ") + text, () =>
                {
                    _sortKey = chosenKey;
                    ApplyView(SelectedPaths());
                }));
            }
            sort.Items.Add(new MenuFlyoutSeparator());
            sort.Items.Add(Ui.Item((_ascending ? "✓ " : "    ") + "Tăng dần", () => { _ascending = true; ApplyView(SelectedPaths()); }));
            sort.Items.Add(Ui.Item((!_ascending ? "✓ " : "    ") + "Giảm dần", () => { _ascending = false; ApplyView(SelectedPaths()); }));
            menu.Items.Add(sort);
            menu.Items.Add(Ui.Item(_listMode ? "Xem dạng biểu tượng" : "Xem dạng danh sách", () => SetListMode(!_listMode)));
            if (writable)
            {
                menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(Ui.Item("Mở thư mục trong Explorer", () => OpenFolderInExplorer(_history.Current.Path)));
            }
        }
        // The Dock must not slide away under an open menu.
        menu.Opened += (_, _) => Shell.HoldDock(true);
        menu.Closed += (_, _) => Shell.HoldDock(false);
        menu.ShowAt(_panel.Surface, position);
    }
}

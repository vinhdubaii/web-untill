using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace WebUntill;

public readonly record struct CellState(FinderEntry Entry, bool Selected, bool Hover, bool Renaming);

/// <summary>Column widths shared by the list rows and the list header, so they line up.</summary>
public static class FinderColumns
{
    public const double Date = 168, Size = 84, Kind = 150, Icon = 34;

    public static void Apply(Grid grid)
    {
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Icon) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Date) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Size) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Kind) });
    }
}

/// <summary>One item on screen. Cells are reused while scrolling, so <see cref="Bind"/> must set everything.</summary>
public abstract partial class FinderCell : Grid
{
    private CancellationTokenSource? _picture;
    private string _iconKey = "";
    private string? _editingPath;

    protected FinderEntry? Entry { get; private set; }
    protected TextBox Editor { get; }

    /// <summary>The user finished typing a new name (Enter or clicking elsewhere).</summary>
    public event Action<FinderEntry, string>? RenameCommitted;
    public event Action<FinderEntry>? RenameCancelled;

    protected FinderCell()
    {
        Editor = new TextBox
        {
            Visibility = Visibility.Collapsed,
            FontSize = 12.5,
            MinHeight = 0,
            Padding = new Thickness(4, 2, 4, 2),
            AcceptsReturn = false,
        };
        Editor.KeyDown += OnEditorKey;
        Editor.LostFocus += (_, _) => FinishEdit(commit: true);
    }

    public abstract void Bind(CellState state);

    /// <summary>Called when the cell leaves the screen.</summary>
    public void Detach()
    {
        _picture?.Cancel();
        _picture = null;
        _iconKey = "";
        _editingPath = null;
        Editor.Visibility = Visibility.Collapsed;
        Entry = null;
    }

    protected abstract void SetIcon(FrameworkElement icon);

    protected abstract void ShowEditor(bool on);

    protected void Prepare(FinderEntry entry, double iconSize, double pictureWidth, double pictureHeight, uint pixels)
    {
        Entry = entry;
        var key = entry.FullPath + "|" + entry.Modified.Ticks + "|" + entry.IsPlaceholder + "|" + entry.App?.Name;
        if (key == _iconKey) return;
        _iconKey = key;
        _picture?.Cancel();
        _picture = null;
        SetIcon(entry.App != null ? Icons.Create(entry.App, iconSize * 0.9)
              : entry.IsFolder ? FinderIcons.Folder(iconSize)
              : FinderIcons.File(iconSize, FileKinds.Badge(entry)));
        if (!FileKinds.WantsThumbnail(entry)) return;

        var cancel = _picture = new CancellationTokenSource();
        _ = ShowPictureAsync(entry, key, pictureWidth, pictureHeight, pixels, cancel.Token);
    }

    private async Task ShowPictureAsync(FinderEntry entry, string key, double width, double height, uint pixels,
        CancellationToken cancel)
    {
        var image = await Thumbnails.LoadAsync(entry, pixels, cancel);
        if (image is null || cancel.IsCancellationRequested || key != _iconKey) return;
        SetIcon(FinderIcons.Picture(image, width, height));
    }

    // ---- renaming ----

    protected void SyncEditor(CellState state)
    {
        if (!state.Renaming)
        {
            if (_editingPath != null) FinishEdit(commit: false, silent: true);
            return;
        }
        if (_editingPath == state.Entry.FullPath) return;
        _editingPath = state.Entry.FullPath;
        Editor.Text = state.Entry.Name;
        ShowEditor(true);
        var (entry, name) = (state.Entry, state.Entry.Name);
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_editingPath != entry.FullPath) return;
            Editor.Focus(FocusState.Programmatic);
            Editor.Select(0, FileNames.StemLength(name, entry.IsFolder));
        });
    }

    private void OnEditorKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            FinishEdit(commit: true);
        }
        else if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            FinishEdit(commit: false);
        }
    }

    private void FinishEdit(bool commit, bool silent = false)
    {
        if (_editingPath is null || Entry is null) return;
        var entry = Entry;
        var text = Editor.Text;
        _editingPath = null;
        ShowEditor(false);
        if (silent) return;
        if (commit) RenameCommitted?.Invoke(entry, text);
        else RenameCancelled?.Invoke(entry);
    }
}

/// <summary>Icon view: a big picture with the name underneath.</summary>
public sealed partial class GridCell : FinderCell
{
    private readonly Border _plate;
    private readonly Grid _iconHost = new();
    private readonly Border _pill;
    private readonly TextBlock _name;
    private readonly FontIcon _cloud;

    public GridCell()
    {
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(88) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _cloud = new FontIcon
        {
            Glyph = "\uE753",
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 6, 4),
            Visibility = Visibility.Collapsed,
        };
        var content = new Grid
        {
            Width = 80,
            Height = 72,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _iconHost.HorizontalAlignment = HorizontalAlignment.Center;
        _iconHost.VerticalAlignment = VerticalAlignment.Center;
        content.Children.Add(_iconHost);
        _plate = new Border
        {
            Width = 96,
            Height = 84,
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 0, 0),
            Child = content,
        };
        Children.Add(_plate);
        Children.Add(_cloud);
        _cloud.Margin = new Thickness(0, 0, 18, 8);

        _name = new TextBlock
        {
            FontSize = 12.5,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 2,
        };
        _pill = new Border
        {
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 2, 6, 2),
            MaxWidth = 118,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Child = _name,
        };
        Children.Add(_pill);
        Grid.SetRow(_pill, 1);
        Editor.MaxWidth = 118;
        Editor.Width = 116;
        Editor.HorizontalAlignment = HorizontalAlignment.Center;
        Editor.VerticalAlignment = VerticalAlignment.Top;
        Editor.TextAlignment = TextAlignment.Center;
        Children.Add(Editor);
        Grid.SetRow(Editor, 1);
    }

    protected override void SetIcon(FrameworkElement icon)
    {
        _iconHost.Children.Clear();
        _iconHost.Children.Add(icon);
    }

    protected override void ShowEditor(bool on)
    {
        Editor.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _pill.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
    }

    public override void Bind(CellState state)
    {
        var entry = state.Entry;
        Prepare(entry, 64, 76, 64, 160);
        _name.Text = entry.Display;
        _plate.Background = state.Selected ? Ui.Brush(46, 255, 255, 255) : Ui.Clear;
        _pill.Background = state.Selected ? Ui.Brush(255, 10, 100, 220) : Ui.Clear;
        _iconHost.Opacity = entry.IsPlaceholder ? 0.55 : 1;
        _cloud.Visibility = entry.IsPlaceholder ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(this, entry.Display);
        SyncEditor(state);
    }
}

/// <summary>List view: a small icon, the name, date modified, size and kind.</summary>
public sealed partial class ListRow : FinderCell
{
    private readonly Border _background = new() { CornerRadius = new CornerRadius(5), Margin = new Thickness(6, 1, 6, 1) };
    private readonly Grid _iconHost = new() { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _name = new() { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _date = new() { FontSize = 12, Opacity = 0.65 };
    private readonly TextBlock _size = new() { FontSize = 12, Opacity = 0.65, TextAlignment = TextAlignment.Right };
    private readonly TextBlock _kind = new() { FontSize = 12, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis };

    public ListRow()
    {
        FinderColumns.Apply(this);
        Children.Add(_background);
        Grid.SetColumnSpan(_background, 5);
        Add(_iconHost, 0, new Thickness(6, 0, 0, 0));
        Add(_name, 1, new Thickness(2, 0, 10, 0));
        Add(_date, 2, new Thickness(0, 0, 8, 0));
        Add(_size, 3, new Thickness(0, 0, 14, 0));
        Add(_kind, 4, new Thickness(0, 0, 14, 0));
        Editor.VerticalAlignment = VerticalAlignment.Center;
        Editor.Margin = new Thickness(0, 0, 10, 0);
        Editor.FontSize = 13;
        Add(Editor, 1, new Thickness(0));
    }

    private void Add(FrameworkElement element, int column, Thickness margin)
    {
        element.VerticalAlignment = VerticalAlignment.Center;
        if (element != _iconHost && element != Editor) element.HorizontalAlignment = element == _size
            ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        if (element != Editor) element.Margin = margin;
        Children.Add(element);
        Grid.SetColumn(element, column);
    }

    protected override void SetIcon(FrameworkElement icon)
    {
        _iconHost.Children.Clear();
        _iconHost.Children.Add(icon);
    }

    protected override void ShowEditor(bool on)
    {
        Editor.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _name.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
    }

    public override void Bind(CellState state)
    {
        var entry = state.Entry;
        Prepare(entry, 20, 20, 20, 48);
        _name.Text = entry.Display;
        _date.Text = entry.Modified == default ? "--" : entry.Modified.ToString("dd/MM/yyyy HH:mm");
        _size.Text = entry.IsFolder || entry.App != null ? "--" : SizeFormat.Format(entry.Size);
        _kind.Text = FileKinds.Kind(entry);
        _background.Background = state.Selected ? Ui.Brush(200, 10, 100, 220)
            : state.Hover ? Ui.Brush(16, 255, 255, 255) : Ui.Clear;
        _iconHost.Opacity = entry.IsPlaceholder ? 0.55 : 1;
        SyncEditor(state);
    }
}

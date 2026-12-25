using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>Side-by-side chapter history snapshot manager &amp; line diff viewer.</summary>
public sealed class ChapterSnapshotWindow : Window
{
    private readonly Book book;
    private readonly Entry chapter;
    private readonly string snapshotsRoot;
    private readonly Action<Entry> onChapterRestored;

    public TextBox NoteBox { get; } = new() { MinWidth = 180, Margin = new Thickness(0, 0, 8, 0) };
    public ListBox SnapshotList { get; } = new() { MinWidth = 220 };
    public CheckBox DiffOnlyCheck { get; } = new() { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    public TextBlock SummaryText { get; } = new() { VerticalAlignment = VerticalAlignment.Center };
    public TextBlock StatusText { get; } = new() { VerticalAlignment = VerticalAlignment.Center };
    public ItemsControl DiffRowsControl { get; } = new();

    private readonly TextBlock storageHint = new() { FontSize = 11, Margin = new Thickness(0, 2, 0, 8) };
    private readonly TextBlock emptyHint = new() { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly TextBlock colLeftHeader = new() { FontWeight = FontWeights.SemiBold };
    private readonly TextBlock colRightHeader = new() { FontWeight = FontWeights.SemiBold };
    private readonly Button createButton = new();
    private readonly Button deleteButton = new();
    private readonly Button restoreButton = new();
    private readonly Button closeButton = new();

    private List<ChapterSnapshot> snapshots = new();

    internal Func<string, bool>? ConfirmRestore { get; set; }
    internal Func<string, bool>? ConfirmDelete { get; set; }

    public ChapterSnapshotWindow(
        Book book,
        Entry chapter,
        string snapshotsRoot,
        Action<Entry> onChapterRestored)
    {
        this.book = book;
        this.chapter = chapter;
        this.snapshotsRoot = snapshotsRoot;
        this.onChapterRestored = onChapterRestored;

        Width = 920;
        Height = 600;
        MinWidth = 680;
        MinHeight = 440;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel { Margin = new Thickness(14) };
        Content = root;

        var top = new StackPanel();
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        var createRow = new DockPanel();
        createButton.Padding = new Thickness(10, 4, 10, 4);
        createButton.Click += (_, _) => CreateManualSnapshot();
        DockPanel.SetDock(createButton, Dock.Right);
        createRow.Children.Add(createButton);
        createRow.Children.Add(NoteBox);
        top.Children.Add(createRow);

        storageHint.Foreground = Theme("Muted");
        top.Children.Add(storageHint);

        var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        closeButton.Padding = new Thickness(12, 4, 12, 4);
        closeButton.Margin = new Thickness(8, 0, 0, 0);
        closeButton.Click += (_, _) => Close();
        restoreButton.Padding = new Thickness(12, 4, 12, 4);
        restoreButton.Click += (_, _) => RestoreSelectedSnapshot();
        DockPanel.SetDock(closeButton, Dock.Right);
        DockPanel.SetDock(restoreButton, Dock.Right);
        bottom.Children.Add(closeButton);
        bottom.Children.Add(restoreButton);
        StatusText.Foreground = Theme("Muted");
        bottom.Children.Add(StatusText);
        root.Children.Add(bottom);

        var mainGrid = new Grid();
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250), MinWidth = 180 });
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
        root.Children.Add(mainGrid);

        var leftPane = new DockPanel();
        deleteButton.Padding = new Thickness(8, 4, 8, 4);
        deleteButton.Margin = new Thickness(0, 6, 0, 0);
        deleteButton.Click += (_, _) => DeleteSelectedSnapshot();
        DockPanel.SetDock(deleteButton, Dock.Bottom);
        leftPane.Children.Add(deleteButton);

        var listLayer = new Grid();
        SnapshotList.SelectionChanged += (_, _) => RefreshDiff();
        emptyHint.Foreground = Theme("Muted");
        listLayer.Children.Add(SnapshotList);
        listLayer.Children.Add(emptyHint);
        leftPane.Children.Add(listLayer);
        Grid.SetColumn(leftPane, 0);
        mainGrid.Children.Add(leftPane);

        var splitter = new GridSplitter
        {
            Width = 5,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = Theme("Line")
        };
        Grid.SetColumn(splitter, 1);
        mainGrid.Children.Add(splitter);

        var rightPane = new DockPanel();
        var diffTop = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DiffOnlyCheck.Checked += (_, _) => RefreshDiff();
        DiffOnlyCheck.Unchecked += (_, _) => RefreshDiff();
        DockPanel.SetDock(DiffOnlyCheck, Dock.Right);
        diffTop.Children.Add(DiffOnlyCheck);
        SummaryText.Foreground = Theme("Muted");
        diffTop.Children.Add(SummaryText);
        DockPanel.SetDock(diffTop, Dock.Top);
        rightPane.Children.Add(diffTop);

        var headerRow = new Grid { Background = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xE8)), Margin = new Thickness(0, 0, 0, 2) };
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        colLeftHeader.Margin = new Thickness(8, 4, 8, 4);
        colRightHeader.Margin = new Thickness(8, 4, 8, 4);
        Grid.SetColumn(colLeftHeader, 0);
        Grid.SetColumn(colRightHeader, 1);
        headerRow.Children.Add(colLeftHeader);
        headerRow.Children.Add(colRightHeader);
        DockPanel.SetDock(headerRow, Dock.Top);
        rightPane.Children.Add(headerRow);

        var diffBorder = new Border { BorderBrush = Theme("Line"), BorderThickness = new Thickness(1) };
        var diffScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        diffScroll.Content = DiffRowsControl;
        diffBorder.Child = diffScroll;
        rightPane.Children.Add(diffBorder);

        Grid.SetColumn(rightPane, 2);
        mainGrid.Children.Add(rightPane);

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        ApplyLanguage();
        ReloadSnapshots();
    }

    public ChapterSnapshot? SelectedSnapshot =>
        SnapshotList.SelectedIndex >= 0 && SnapshotList.SelectedIndex < snapshots.Count
            ? snapshots[SnapshotList.SelectedIndex]
            : null;

    public void ReloadSnapshots(Guid? selectId = null)
    {
        snapshots = ChapterSnapshotStore.ListSnapshots(snapshotsRoot, book.Id, chapter.Id);
        SnapshotList.Items.Clear();
        int targetIndex = -1;
        for (int i = 0; i < snapshots.Count; i++)
        {
            ChapterSnapshot s = snapshots[i];
            string tag = T(s.IsAuto ? "Snap.TagAuto" : "Snap.TagManual");
            string noteSuffix = string.IsNullOrWhiteSpace(s.Note) ? "" : $" · {s.Note}";
            SnapshotList.Items.Add(T("Snap.ItemFormat", tag, s.CreatedAt.LocalDateTime.ToString("MM-dd HH:mm:ss"), s.WordCount, noteSuffix));
            if (selectId is { } id && s.Id == id) targetIndex = i;
        }

        emptyHint.Visibility = snapshots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (snapshots.Count > 0)
            SnapshotList.SelectedIndex = targetIndex >= 0 ? targetIndex : 0;
        else
            RefreshDiff();
    }

    public ChapterSnapshot? CreateManualSnapshot(string? noteOverride = null)
    {
        string note = noteOverride ?? NoteBox.Text.Trim();
        ChapterSnapshot? created = ChapterSnapshotStore.CreateSnapshot(snapshotsRoot, book.Id, chapter, note, isAuto: false);
        if (created != null)
        {
            NoteBox.Clear();
            StatusText.Text = T("Snap.Created", created.WordCount);
            ReloadSnapshots(created.Id);
        }
        return created;
    }

    public bool RestoreSelectedSnapshot()
    {
        ChapterSnapshot? snap = SelectedSnapshot;
        if (snap == null) return false;

        string prompt = T("Snap.ConfirmRestore", snap.CreatedAt.LocalDateTime.ToString("MM-dd HH:mm:ss"), snap.WordCount);
        bool ok = ConfirmRestore != null
            ? ConfirmRestore(prompt)
            : MessageBox.Show(this, prompt, T("Snap.RestoreButton"), MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
        if (!ok) return false;

        ChapterSnapshotStore.RestoreSnapshot(snapshotsRoot, book.Id, chapter, snap, T("Snap.AutoBackupNote"));
        onChapterRestored(chapter);
        StatusText.Text = T("Snap.Restored");
        ReloadSnapshots(snap.Id);
        return true;
    }

    public bool DeleteSelectedSnapshot()
    {
        ChapterSnapshot? snap = SelectedSnapshot;
        if (snap == null) return false;

        string prompt = T("Snap.ConfirmDelete");
        bool ok = ConfirmDelete != null
            ? ConfirmDelete(prompt)
            : MessageBox.Show(this, prompt, T("Snap.DeleteButton"), MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK;
        if (!ok) return false;

        if (ChapterSnapshotStore.DeleteSnapshot(snapshotsRoot, snap))
        {
            StatusText.Text = T("Snap.Deleted");
            ReloadSnapshots();
            return true;
        }
        return false;
    }

    public void RefreshDiff()
    {
        DiffRowsControl.Items.Clear();
        ChapterSnapshot? snap = SelectedSnapshot;
        restoreButton.IsEnabled = snap != null;
        deleteButton.IsEnabled = snap != null;

        if (snap == null)
        {
            SummaryText.Text = "";
            return;
        }

        var (rows, summary) = LineDiffEngine.Compare(snap.Text, chapter.Text);
        SummaryText.Text = T("Snap.SummaryFormat", summary.ModifiedLines, summary.AddedLines, summary.RemovedLines,
            summary.WordDelta >= 0 ? $"+{summary.WordDelta}" : summary.WordDelta.ToString());

        bool diffOnly = DiffOnlyCheck.IsChecked == true;
        var filtered = diffOnly ? rows.Where(r => r.Kind != DiffKind.Unchanged).ToList() : rows;

        if (filtered.Count == 0 && diffOnly)
        {
            DiffRowsControl.Items.Add(new TextBlock
            {
                Text = T("Snap.NoDiff"),
                Foreground = Theme("Muted"),
                Margin = new Thickness(12)
            });
            return;
        }

        Brush unchangedBg = Brushes.Transparent;
        Brush removedBg = new SolidColorBrush(Color.FromRgb(0xFC, 0xEC, 0xEC));
        Brush addedBg = new SolidColorBrush(Color.FromRgb(0xE9, 0xF7, 0xEC));
        Brush modifiedLeftBg = new SolidColorBrush(Color.FromRgb(0xFF, 0xF4, 0xDF));
        Brush modifiedRightBg = new SolidColorBrush(Color.FromRgb(0xE9, 0xF7, 0xEC));

        foreach (DiffRow row in filtered)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Brush lBg = row.Kind switch
            {
                DiffKind.Removed => removedBg,
                DiffKind.Modified => modifiedLeftBg,
                _ => unchangedBg
            };
            Brush rBg = row.Kind switch
            {
                DiffKind.Added => addedBg,
                DiffKind.Modified => modifiedRightBg,
                _ => unchangedBg
            };

            var leftCell = new Border
            {
                Background = lBg,
                BorderBrush = Theme("Line"),
                BorderThickness = new Thickness(0, 0, 1, 1),
                Padding = new Thickness(6, 2, 6, 2),
                Child = new TextBlock
                {
                    Text = row.LeftLine is { } ln ? $"{ln,3} | {row.LeftText}" : "",
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 12
                }
            };
            var rightCell = new Border
            {
                Background = rBg,
                BorderBrush = Theme("Line"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(6, 2, 6, 2),
                Child = new TextBlock
                {
                    Text = row.RightLine is { } rn ? $"{rn,3} | {row.RightText}" : "",
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 12
                }
            };

            Grid.SetColumn(leftCell, 0);
            Grid.SetColumn(rightCell, 1);
            g.Children.Add(leftCell);
            g.Children.Add(rightCell);
            DiffRowsControl.Items.Add(g);
        }
    }

    public void ApplyLanguage()
    {
        Title = $"{T("Snap.WindowTitle")} — {chapter.Title}";
        storageHint.Text = T("Snap.StorageHint");
        NoteBox.ToolTip = T("Snap.NotePlaceholder");
        createButton.Content = T("Snap.CreateButton");
        deleteButton.Content = T("Snap.DeleteButton");
        restoreButton.Content = T("Snap.RestoreButton");
        DiffOnlyCheck.Content = T("Snap.DiffOnly");
        closeButton.Content = T("Snap.CloseButton");
        emptyHint.Text = T("Snap.EmptyList");
        colLeftHeader.Text = T("Snap.ColumnSnapshot");
        colRightHeader.Text = T("Snap.ColumnCurrent");
        ReloadSnapshots(SelectedSnapshot?.Id);
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
}

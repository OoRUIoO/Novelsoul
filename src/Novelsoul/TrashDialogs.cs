using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Confirmation for taking a book off the shelf. The result is false unless the author explicitly
/// chooses to move the file to the local trash, so Enter and Escape both cancel.
/// </summary>
internal sealed class DeleteBookDialog : Window
{
    internal readonly TextBlock heading = new();
    internal readonly TextBlock message = new();
    internal readonly Button deleteButton;
    internal readonly Button cancelButton;
    private readonly Book book;

    internal DeleteBookDialog(Book book, int chapterCount)
    {
        this.book = book;
        Title = T("W.DeleteTitle");
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)Application.Current.FindResource("Paper");
        Foreground = (Brush)Application.Current.FindResource("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 14;

        var root = new StackPanel { Margin = new Thickness(20, 18, 20, 16) };
        heading.Text = T("W.DeleteBook");
        heading.FontSize = 20;
        heading.FontWeight = FontWeights.SemiBold;
        heading.Margin = new Thickness(0, 0, 0, 10);
        root.Children.Add(heading);
        message.Text = T("W.DeleteConfirm", book.Title, chapterCount);
        message.TextWrapping = TextWrapping.Wrap;
        message.Margin = new Thickness(0, 0, 0, 18);
        root.Children.Add(message);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        cancelButton = new Button
        {
            Content = T("W.Cancel"), Padding = new Thickness(14, 5, 14, 5), IsCancel = true, IsDefault = true,
            Margin = new Thickness(0, 0, 8, 0)
        };
        cancelButton.SetValue(AutomationProperties.NameProperty, T("W.Cancel"));
        deleteButton = new Button
        {
            Content = T("W.DeleteConfirmButton"), Padding = new Thickness(14, 5, 14, 5), IsDefault = false
        };
        deleteButton.SetValue(AutomationProperties.NameProperty, T("W.DeleteConfirmButton"));
        deleteButton.Click += (_, _) => { DialogResult = true; };
        actions.Children.Add(cancelButton);
        actions.Children.Add(deleteButton);
        root.Children.Add(actions);
        Content = root;

        var localizer = new LocalizedWindow();
        localizer.Capture(this);
        localizer.Add(() =>
        {
            message.Text = T("W.DeleteConfirm", book.Title, chapterCount);
            cancelButton.IsDefault = true;
        });
        Localization.Changed += localizer.Refresh;
        Closed += (_, _) => Localization.Changed -= localizer.Refresh;
        Loaded += (_, _) => cancelButton.Focus();
    }
}

/// <summary>
/// Read-only list of deleted book versions. Restoring moves the exact file back and refuses to
/// overwrite a book that is already on the shelf again.
/// </summary>
internal sealed class TrashWindow : Window
{
    internal readonly ListBox list = new();
    internal readonly Button restoreButton;
    internal readonly Button closeButton;
    internal readonly TextBlock statusText = new();
    internal readonly TextBlock summaryText = new();
    internal readonly TextBlock emptyText = new();
    internal readonly List<TrashEntry> entries;
    private readonly BookStore store;
    private readonly LocalizedWindow localizer = new();
    internal Action<Book>? Restored;

    private sealed class Row
    {
        public required TrashEntry Entry { get; init; }
        public string Display { get; init; } = "";
    }

    internal TrashWindow(BookStore store)
    {
        this.store = store;
        Title = T("W.TrashTitle");
        Width = 560;
        Height = 420;
        MinWidth = 420;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)Application.Current.FindResource("Paper");
        Foreground = (Brush)Application.Current.FindResource("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 14;

        var root = new DockPanel { Margin = new Thickness(18, 14, 18, 14) };
        summaryText.Foreground = (Brush)Application.Current.FindResource("Muted");
        summaryText.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(summaryText, Dock.Top);
        root.Children.Add(summaryText);

        var help = new TextBlock
        {
            Text = T("W.TrashHelp"), Foreground = (Brush)Application.Current.FindResource("Muted"),
            TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 8)
        };
        DockPanel.SetDock(help, Dock.Top);
        root.Children.Add(help);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        DockPanel.SetDock(actions, Dock.Bottom);
        restoreButton = new Button { Content = T("W.TrashRestore"), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
        closeButton = new Button { Content = T("W.TrashClose"), Padding = new Thickness(12, 5, 12, 5), IsCancel = true };
        restoreButton.Click += (_, _) => RestoreSelected();
        closeButton.Click += (_, _) => Close();
        actions.Children.Add(restoreButton);
        actions.Children.Add(closeButton);
        root.Children.Add(actions);

        statusText.Foreground = (Brush)Application.Current.FindResource("Muted");
        statusText.TextWrapping = TextWrapping.Wrap;
        statusText.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(statusText, Dock.Bottom);
        root.Children.Add(statusText);

        var layer = new Grid();
        list.DisplayMemberPath = nameof(Row.Display);
        list.SetValue(AutomationProperties.NameProperty, T("W.TrashItemAutomation"));
        list.SelectionChanged += (_, _) => UpdateActions();
        list.MouseDoubleClick += (_, _) => RestoreSelected();
        emptyText.Foreground = (Brush)Application.Current.FindResource("Muted");
        emptyText.TextWrapping = TextWrapping.Wrap;
        emptyText.VerticalAlignment = VerticalAlignment.Top;
        emptyText.Margin = new Thickness(4, 12, 4, 4);
        layer.Children.Add(list);
        layer.Children.Add(emptyText);
        root.Children.Add(layer);
        Content = root;

        entries = store.ListTrash();
        localizer.Capture(this);
        localizer.Add(() => { Rebuild(); statusText.Text = ""; });
        Localization.Changed += localizer.Refresh;
        Closed += (_, _) => Localization.Changed -= localizer.Refresh;
        Rebuild();
    }

    private void Rebuild()
    {
        string? keep = (list.SelectedItem as Row)?.Entry.BookPath;
        var rows = entries.Select(entry => new Row
        {
            Entry = entry,
            Display = T("W.TrashRow", entry.Title, entry.ChapterCount,
                entry.DeletedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"))
        }).ToList();
        list.ItemsSource = rows;
        list.SelectedItem = rows.FirstOrDefault(row => row.Entry.BookPath == keep) ?? rows.FirstOrDefault();
        summaryText.Text = T("W.TrashCount", entries.Count);
        emptyText.Text = T("W.TrashEmpty");
        emptyText.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        list.Visibility = entries.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        UpdateActions();
    }

    private void UpdateActions()
    {
        restoreButton.IsEnabled = list.SelectedItem is Row;
        restoreButton.ToolTip = restoreButton.IsEnabled ? T("W.TrashRestore") : T("W.TrashHelp");
    }

    private void RestoreSelected()
    {
        if (list.SelectedItem is not Row row) return;
        try
        {
            var book = store.RestoreTrash(row.Entry);
            entries.Remove(row.Entry);
            Rebuild();
            statusText.Text = T("W.TrashRestored", book.Title);
            Restored?.Invoke(book);
        }
        catch (Exception ex)
        {
            statusText.Text = File.Exists(Path.Combine(store.Root, row.Entry.BookId.ToString("N") + ".json"))
                ? T("W.TrashOverwriteBlocked")
                : T("W.TrashRestoreFailed", ex.Message);
        }
    }
}

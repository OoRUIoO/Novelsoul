using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Read-only view of the material that left the main window in day16: the old generic setting
/// entries and the knowledge cards that are not shown as characters. It never edits or deletes
/// anything, so the original entries keep their IDs, kinds, and text unchanged.
/// </summary>
public sealed class OldDataWindow : Window
{
    private readonly Book _book;
    private readonly ListBox _list = new();
    private readonly TextBlock _detail = new();
    private readonly TextBlock _hint = new();

    public ListBox EntryList => _list;

    public OldDataWindow(Book book)
    {
        _book = book;
        Title = T("Old.Title");
        Width = 640;
        Height = 520;
        MinWidth = 460;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)Application.Current.FindResource("Paper");
        Content = Build();
        Fill();
    }

    private DockPanel Build()
    {
        var root = new DockPanel { Margin = new Thickness(14) };
        _hint.Text = T("Old.Hint");
        _hint.Foreground = (Brush)Application.Current.FindResource("Muted");
        _hint.TextWrapping = TextWrapping.Wrap;
        _hint.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(_hint, Dock.Top);
        root.Children.Add(_hint);

        var close = new Button { Content = T("Old.Close"), Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();
        close.SetValue(AutomationProperties.NameProperty, T("Old.Close"));
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(close);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        _list.DisplayMemberPath = nameof(OldRow.Label);
        _list.Margin = new Thickness(0, 0, 10, 0);
        _list.SelectionChanged += (_, _) => ShowDetail();
        _list.SetValue(AutomationProperties.NameProperty, T("Old.Title"));
        Grid.SetColumn(_list, 0);
        body.Children.Add(_list);

        var detailHost = new Border
        {
            Background = (Brush)Application.Current.FindResource("Paper"), BorderBrush = (Brush)Application.Current.FindResource("Line"), BorderThickness = new Thickness(1),
            Padding = new Thickness(10)
        };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _detail.TextWrapping = TextWrapping.Wrap;
        _detail.Foreground = (Brush)Application.Current.FindResource("Ink");
        scroll.Content = _detail;
        detailHost.Child = scroll;
        Grid.SetColumn(detailHost, 1);
        body.Children.Add(detailHost);
        root.Children.Add(body);
        return root;
    }

    private void Fill()
    {
        var rows = new List<OldRow>();
        foreach (Entry entry in _book.Entries.Where(entry => entry.Kind != "章节"))
            rows.Add(new OldRow(T("Old.Roles") + " · " + entry.Kind, entry.Title, entry.Text));
        if (_book.Knowledge is { } kb)
        {
            foreach (KbCard card in kb.Cards)
            {
                if (CharacterModel.IsCharacter(_book, card)) continue;
                var lines = new List<string>();
                if (!string.IsNullOrWhiteSpace(card.Notes)) lines.Add(card.Notes);
                foreach (KbValue value in card.Values)
                {
                    if (kb.FindField(value.FieldId) is not { } field) continue;
                    string stored = CharacterModel.DescribeValue(kb, field, value);
                    if (stored.Length > 0) lines.Add(field.Name + "：" + stored);
                }
                KbType? type = kb.FindType(card.TypeId);
                rows.Add(new OldRow(T("Old.Cards") + " · " + (type?.Name ?? ""), card.Title, string.Join("\n", lines)));
            }
        }
        if (rows.Count == 0)
        {
            _detail.Text = T("Old.Empty");
            return;
        }
        _list.ItemsSource = rows;
        _list.SelectedIndex = 0;
    }

    private void ShowDetail()
    {
        if (_list.SelectedItem is not OldRow row)
        {
            _detail.Text = T("Old.Empty");
            return;
        }
        _detail.Inlines.Clear();
        _detail.Inlines.Add(new Run(row.Label) { FontWeight = FontWeights.SemiBold });
        _detail.Inlines.Add(new LineBreak());
        _detail.Inlines.Add(new Run(row.Title) { FontSize = 16 });
        _detail.Inlines.Add(new LineBreak());
        _detail.Inlines.Add(new LineBreak());
        _detail.Inlines.Add(new Run(row.Text));
    }

    private sealed record OldRow(string Label, string Title, string Text);
}


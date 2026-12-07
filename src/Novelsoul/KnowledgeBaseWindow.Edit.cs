using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Novelsoul;

public sealed partial class KnowledgeBaseWindow
{
    private UIElement BuildEdit(KbCard card, KbType type)
    {
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Background = Wash,
            Padding = new Thickness(32, 24, 32, 36)
        };

        var paper = new Border
        {
            Background = Paper,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(26, 22, 26, 24),
            MaxWidth = 860,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        scroll.Content = paper;

        var panel = new StackPanel();
        paper.Child = panel;

        var heading = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        heading.Children.Add(new TextBlock
        {
            Text = T("K.EditHeading"),
            FontSize = 21,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink
        });
        editIndicatorInline = new TextBlock
        {
            Text = changed ? T("K.EditIndicator") : T("K.EditIndicatorClean"),
            FontSize = 11.5,
            Foreground = AccentText,
            Margin = new Thickness(12, 4, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        heading.Children.Add(editIndicatorInline);
        panel.Children.Add(heading);

        var typeLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        typeLine.Children.Add(new TextBlock { Text = T("K.EditType"), FontSize = 12, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center });
        typeLine.Children.Add(new Border
        {
            Background = AccentSoft,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(7, 2, 7, 2),
            Margin = new Thickness(8, 0, 0, 0),
            Child = new TextBlock { Text = type.Name, FontSize = 11.5, Foreground = AccentText }
        });
        panel.Children.Add(typeLine);

        panel.Children.Add(new TextBlock
        {
            Text = T("K.EditTitle"),
            FontSize = 12,
            Foreground = Muted,
            Margin = new Thickness(0, 18, 0, 4)
        });
        cardTitle = Input(T("K.EditTitle"), 34);
        cardTitle.Text = card.Title;
        cardTitle.FontSize = 15;
        cardTitle.TextChanged += (_, _) =>
        {
            if (loading || selectedCard == null) return;
            if (selectedCard.Title == cardTitle.Text) return;
            selectedCard.Title = cardTitle.Text;
            MarkChanged();
            UpdateSummary();
        };
        panel.Children.Add(cardTitle);

        panel.Children.Add(new TextBlock
        {
            Text = T("K.EditNotes"),
            FontSize = 12,
            Foreground = Muted,
            Margin = new Thickness(0, 14, 0, 4)
        });
        cardNotes = Input(T("K.EditNotes"), 96, multiline: true);
        cardNotes.Text = card.Notes;
        cardNotes.TextChanged += (_, _) =>
        {
            if (loading || selectedCard == null) return;
            if (selectedCard.Notes == cardNotes.Text) return;
            selectedCard.Notes = cardNotes.Text;
            MarkChanged();
        };
        panel.Children.Add(cardNotes);

        panel.Children.Add(new TextBlock
        {
            Text = T("K.EditHint"),
            FontSize = 11,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        });

        panel.Children.Add(new Border
        {
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(0, 22, 0, 0),
            Padding = new Thickness(0, 14, 0, 0),
            Child = new TextBlock
            {
                Text = T("K.EditValues"),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Ink
            }
        });

        valuesPanel = new StackPanel();
        panel.Children.Add(valuesPanel);
        BuildValueEditors(card, type);

        BuildSourcesEditor(card);
        if (sources != null) panel.Children.Add(sources);

        var footer = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 24, 0, 0) };
        deleteCard = MakeButton(T("K.DeleteCard"), DeleteCurrentCard, FlatButtonStyle());
        deleteCard.Foreground = Danger;
        deleteCard.FontSize = 12;
        deleteCard.Padding = new Thickness(4, 4, 4, 4);
        footer.Children.Add(deleteCard);
        panel.Children.Add(footer);

        if (type.Fields.Count == 0)
            panel.Children.Add(new TextBlock
            {
                Text = T("K.EditNoFields"),
                FontSize = 12,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            });

        return scroll;
    }

    private void CollectEditForm()
    {
        if (selectedCard == null) return;
        if (cardTitle != null && selectedCard.Title != cardTitle.Text)
        {
            selectedCard.Title = cardTitle.Text;
            changed = true;
        }
        if (cardNotes != null && selectedCard.Notes != cardNotes.Text)
        {
            selectedCard.Notes = cardNotes.Text;
            changed = true;
        }
    }

    private void BuildValueEditors(KbCard card, KbType type)
    {
        if (valuesPanel == null) return;
        valuesPanel.Children.Clear();
        if (type.Fields.Count == 0)
        {
            valuesPanel.Children.Add(new TextBlock
            {
                Text = T("K.ValuesNoFields"),
                FontSize = 12,
                Foreground = Muted,
                Margin = new Thickness(0, 8, 0, 0)
            });
            return;
        }
        foreach (KbField field in type.Fields)
        {
            var row = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            var label = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
            label.Children.Add(new TextBlock
            {
                Text = field.Name,
                FontSize = 12,
                Foreground = Ink,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            if (field.Required)
                label.Children.Add(new TextBlock { Text = " *", FontSize = 12, Foreground = Danger });
            label.Children.Add(new TextBlock
            {
                Text = "  · " + KbFieldKindLabels.Of(field.Kind),
                FontSize = 10.5,
                Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(label);
            if (!string.IsNullOrWhiteSpace(field.Description))
                row.Children.Add(new TextBlock
                {
                    Text = field.Description,
                    FontSize = 11,
                    Foreground = Muted,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 3)
                });
            row.Children.Add(CreateValueEditor(card, field));
            valuesPanel.Children.Add(row);
        }
    }

    private UIElement CreateValueEditor(KbCard card, KbField field)
    {
        KbValue? current = card.Values.FirstOrDefault(value => value.FieldId == field.Id);
        switch (field.Kind)
        {
            case KbFieldKind.Multiline:
                return TextEditor(card, field, current, 74, multiline: true);
            case KbFieldKind.Number:
                return NumberEditor(card, field, current);
            case KbFieldKind.Boolean:
                return BooleanEditor(card, field, current);
            case KbFieldKind.Choice:
                return ChoiceEditor(card, field, current);
            case KbFieldKind.Reference:
                return ReferenceEditor(card, field, current);
            default:
                return TextEditor(card, field, current, 0, multiline: false);
        }
    }

    private UIElement TextEditor(KbCard card, KbField field, KbValue? current, int height, bool multiline)
    {
        var box = Input(T("K.FieldValueAutomation", field.Name), height, multiline);
        box.Text = current?.Text ?? string.Empty;
        box.TextChanged += (_, _) =>
        {
            if (loading) return;
            StoreText(card, field, box.Text);
            MarkChanged();
        };
        return box;
    }

    private UIElement NumberEditor(KbCard card, KbField field, KbValue? current)
    {
        var dock = new DockPanel();
        var box = Input(T("K.FieldValueAutomation", field.Name), 0, false);
        box.Text = current?.Text ?? (current?.Number is { } number
            ? number.ToString(CultureInfo.CurrentCulture)
            : string.Empty);
        box.TextChanged += (_, _) =>
        {
            if (loading) return;
            StoreText(card, field, box.Text);
            MarkChanged();
        };
        dock.Children.Add(box);
        if (!string.IsNullOrWhiteSpace(field.Unit))
        {
            var unit = new TextBlock
            {
                Text = field.Unit,
                FontSize = 12,
                Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            DockPanel.SetDock(unit, Dock.Right);
            dock.Children.Add(unit);
        }
        return dock;
    }

    private UIElement BooleanEditor(KbCard card, KbField field, KbValue? current)
    {
        var combo = new ComboBox { FontSize = 13, Height = 30 };
        combo.Items.Add(T("K.Unfilled"));
        combo.Items.Add(T("K.Yes"));
        combo.Items.Add(T("K.No"));
        combo.SelectedIndex = current?.Flag == true ? 1 : current?.Flag == false ? 2 : 0;
        AutomationProperties.SetName(combo, T("K.FieldValueAutomation", field.Name));
        bool updating = false;
        combo.SelectionChanged += (_, _) =>
        {
            if (loading || updating) return;
            updating = true;
            KbValue value = EnsureValue(card, field);
            value.Flag = combo.SelectedIndex switch { 1 => true, 2 => false, _ => null };
            MarkChanged();
            updating = false;
        };
        return combo;
    }

    private UIElement ChoiceEditor(KbCard card, KbField field, KbValue? current)
    {
        var combo = new ComboBox { FontSize = 13, Height = 30 };
        combo.Items.Add(T("K.Unfilled"));
        foreach (KbOption option in field.Options) combo.Items.Add(option.Label);
        int index = field.Options.FindIndex(option => option.Id == current?.OptionId);
        combo.SelectedIndex = index >= 0 ? index + 1 : 0;
        AutomationProperties.SetName(combo, T("K.FieldValueAutomation", field.Name));
        bool updating = false;
        combo.SelectionChanged += (_, _) =>
        {
            if (loading || updating) return;
            updating = true;
            KbValue value = EnsureValue(card, field);
            int selected = combo.SelectedIndex - 1;
            value.OptionId = selected >= 0 && selected < field.Options.Count ? field.Options[selected].Id : null;
            MarkChanged();
            updating = false;
        };
        return combo;
    }

    private UIElement ReferenceEditor(KbCard card, KbField field, KbValue? current)
    {
        var type = field.TargetTypeId is Guid targetId ? draft.FindType(targetId) : null;
        if (type == null)
            return new TextBlock { Text = T("K.ReferenceNoTarget"), FontSize = 12, Foreground = Muted };
        var targets = draft.CardsOf(type.Id).ToList();
        if (targets.Count == 0)
            return new TextBlock { Text = T("K.ReferenceTargetEmpty"), FontSize = 12, Foreground = Muted };

        if (field.Multiple)
        {
            var wrap = new WrapPanel();
            foreach (KbCard target in targets)
            {
                bool isChecked = current?.References?.Contains(target.Id) == true;
                var check = new CheckBox
                {
                    Content = target.Title,
                    IsChecked = isChecked,
                    FontSize = 12.5,
                    Margin = new Thickness(0, 2, 14, 2),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(check, T("K.ReferenceAutomation", target.Title));
                check.Checked += (_, _) =>
                {
                    if (loading) return;
                    ToggleReference(card, field, target.Id, true);
                    MarkChanged();
                };
                check.Unchecked += (_, _) =>
                {
                    if (loading) return;
                    ToggleReference(card, field, target.Id, false);
                    MarkChanged();
                };
                wrap.Children.Add(check);
            }
            return wrap;
        }

        var combo = new ComboBox { FontSize = 13, Height = 30 };
        combo.Items.Add(new RefChoice(null, T("K.NotSelected")));
        foreach (KbCard target in targets) combo.Items.Add(new RefChoice(target.Id, target.Title));
        Guid? selectedId = current?.References?.FirstOrDefault();
        combo.SelectedItem = combo.Items.OfType<RefChoice>().FirstOrDefault(choice => choice.CardId == selectedId)
            ?? combo.Items[0];
        AutomationProperties.SetName(combo, T("K.FieldValueAutomation", field.Name));
        bool updating = false;
        combo.SelectionChanged += (_, _) =>
        {
            if (loading || updating) return;
            updating = true;
            KbValue value = EnsureValue(card, field);
            value.References = combo.SelectedItem is RefChoice { CardId: Guid id }
                ? new List<Guid> { id }
                : new List<Guid>();
            if (value.References.Count == 0) value.References = null;
            MarkChanged();
            updating = false;
        };
        return combo;
    }

    private void StoreText(KbCard card, KbField field, string text)
    {
        KbValue value = EnsureValue(card, field);
        value.Text = text;
        value.Number = KnowledgeRules.TryParseNumber(text, out decimal number) ? number : null;
    }

    private void ToggleReference(KbCard card, KbField field, Guid targetId, bool add)
    {
        KbValue value = EnsureValue(card, field);
        value.References ??= new List<Guid>();
        if (add && !value.References.Contains(targetId)) value.References.Add(targetId);
        if (!add) value.References.Remove(targetId);
        if (value.References.Count == 0) value.References = null;
    }

    private static KbValue EnsureValue(KbCard card, KbField field)
    {
        KbValue? value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
        if (value != null) return value;
        value = new KbValue { FieldId = field.Id };
        card.Values.Add(value);
        return value;
    }

    private void DeleteCurrentCard()
    {
        if (selectedCard == null) return;
        string? blocked = MapRules.CardDeleteBlock(book, selectedCard);
        if (blocked != null)
        {
            UpdateStatus(blocked);
            return;
        }
        blocked = KnowledgeRules.CardDeleteBlock(draft, selectedCard);
        if (blocked != null)
        {
            UpdateStatus(blocked);
            return;
        }
        KbType? type = draft.FindType(selectedCard.TypeId);
        draft.Cards.Remove(selectedCard);
        changed = true;
        selectedCard = null;
        editing = false;
        selectedType = type;
        UpdateSummary();
        UpdateSaveState();
        RenderCurrentView();
        RefreshTree();
        UpdateStatus(T("K.CardDeleted"));
    }

    private void UpdateEditControls()
    {
        if (cardTitle != null && selectedCard != null) cardTitle.Text = selectedCard.Title;
        if (cardNotes != null && selectedCard != null) cardNotes.Text = selectedCard.Notes;
    }
}

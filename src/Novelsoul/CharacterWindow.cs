using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Novelsoul;

/// <summary>
/// One character form. The window edits a private clone of the book's knowledge base; nothing
/// reaches the book until <see cref="SaveRequested"/> accepts the draft. The host supplies that
/// callback (WriterWindow saves its current book) so a failed store write keeps the draft intact.
/// </summary>
public sealed class CharacterWindow : Window
{
    private static string T(string key, params object?[] args) => CharacterUi.T(key, args);

    private readonly Book book;
    private readonly Guid cardId;
    private readonly TextBlock titleText;
    private readonly TextBlock dirtyText;
    private readonly TextBlock statusText;
    private readonly StackPanel sections;
    private readonly Button editButton;
    private readonly Button saveButton;
    private readonly Button cancelButton;
    private readonly Button closeButton;
    private readonly Button deleteButton;
    private readonly Button imagePromptButton;
    private readonly Button graphButton;
    private readonly TextBox nameBox;
    private readonly ComboBox factionBox;
    private readonly TextBox tagsBox;
    private readonly TextBox notesBox;
    private readonly Dictionary<string, TextBox> roleBoxes = new();
    private readonly HashSet<Guid> shownEmptyFields = new();
    private readonly List<(KbField Field, TextBox Box)> attributeEditors = new();
    private StackPanel attributeHost = new();
    private WrapPanel tagChipBar = new();

    private KnowledgeBase draft;
    private KbCard? card;
    private bool editing;
    private bool dirty;
    private bool silent;
    private string? baselineSignature;

    /// <summary>Optional workspace state path so graph opened from this form persists layouts.</summary>
    public string? WorkspaceStatePath { get; set; }

    /// <summary>Test seam: answers the delete confirmation without an OS dialog.</summary>
    public Func<string, bool>? ConfirmDelete { get; set; }

    public CharacterWindow(Book book, Guid cardId)
    {
        this.book = book;
        this.cardId = cardId;
        Width = 780;
        Height = 760;
        MinWidth = 560;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        Background = CharacterUi.Paper;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        ShowInTaskbar = false;

        draft = (book.Knowledge ?? new KnowledgeBase()).Clone();
        card = draft.FindCard(cardId);
        if (card != null) EnsureBaseFields();
        CaptureBaseline();

        nameBox = CharacterUi.Input(T("Char.Name"));
        factionBox = new ComboBox
        {
            IsEditable = true,
            FontSize = 13,
            Padding = new Thickness(6, 4, 6, 4),
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            ToolTip = T("Char.FactionHint")
        };
        AutomationProperties.SetName(factionBox, T("Char.Faction"));
        tagsBox = CharacterUi.Input(T("Char.Tags"));
        tagsBox.ToolTip = T("Char.TagsHint");
        notesBox = CharacterUi.Input(T("Char.Notes"));
        notesBox.AcceptsReturn = true;
        notesBox.TextWrapping = TextWrapping.Wrap;
        notesBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        notesBox.MinHeight = 70;
        nameBox.TextChanged += (_, _) => MarkDirty();
        factionBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
            new TextChangedEventHandler((_, _) => MarkDirty()));
        factionBox.SelectionChanged += (_, _) => MarkDirty();
        tagsBox.TextChanged += (_, _) => MarkDirty();
        notesBox.TextChanged += (_, _) => MarkDirty();
        foreach ((string key, _, _) in RoleFields.Base)
        {
            TextBox box = CharacterUi.Input(RoleLabel(key));
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            box.MinHeight = key == RoleFields.Alias ? 0 : 60;
            box.TextChanged += (_, _) => MarkDirty();
            roleBoxes[key] = box;
        }

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        titleText = new TextBlock
        {
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = CharacterUi.Ink,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        dirtyText = new TextBlock
        {
            Text = T("Char.Unsaved"),
            FontSize = 11.5,
            Foreground = CharacterUi.Danger,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0)
        };
        imagePromptButton = CharacterUi.MakeButton(T("AiImg.CharWindowBtn"), RequestImagePrompt, CharacterUi.OutlineButtonStyle());
        imagePromptButton.Padding = new Thickness(10, 4, 10, 4);
        imagePromptButton.Margin = new Thickness(0, 0, 8, 0);
        imagePromptButton.ToolTip = T("AiImg.CharWindowBtnTip");
        graphButton = CharacterUi.MakeButton(T("Char.Graph"), OpenGraphWindow, CharacterUi.OutlineButtonStyle());
        graphButton.Padding = new Thickness(10, 4, 10, 4);
        header = new Border
        {
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(18, 12, 18, 12)
        };
        var headerDock = new DockPanel { LastChildFill = true };
        var titlePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        titlePanel.Children.Add(titleText);
        titlePanel.Children.Add(dirtyText);
        DockPanel.SetDock(titlePanel, Dock.Left);
        headerDock.Children.Add(titlePanel);
        var headerRightTools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        headerRightTools.Children.Add(imagePromptButton);
        headerRightTools.Children.Add(graphButton);
        DockPanel.SetDock(headerRightTools, Dock.Right);
        headerDock.Children.Add(headerRightTools);
        header.Child = headerDock;
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        sections = new StackPanel();
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(20, 16, 20, 16),
            Content = sections
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        var footer = new Border
        {
            Background = CharacterUi.NavWash,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(18, 10, 18, 10)
        };
        var footerGrid = new Grid();
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        deleteButton = CharacterUi.MakeButton(T("Char.Delete"), DeleteCharacter, CharacterUi.OutlineButtonStyle());
        deleteButton.Foreground = CharacterUi.Danger;
        deleteButton.MinWidth = 96;
        footerGrid.Children.Add(deleteButton);

        statusText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 12, 0)
        };
        Grid.SetColumn(statusText, 1);
        footerGrid.Children.Add(statusText);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        editButton = CharacterUi.MakeButton(T("K.EditCard"), BeginEdit, CharacterUi.PrimaryButtonStyle());
        editButton.MinWidth = 96;
        editButton.Margin = new Thickness(0, 0, 8, 0);
        saveButton = CharacterUi.MakeButton(T("Char.Save"), () => SaveDraft(), CharacterUi.PrimaryButtonStyle());
        saveButton.MinWidth = 96;
        saveButton.Margin = new Thickness(0, 0, 8, 0);
        cancelButton = CharacterUi.MakeButton(T("Char.Cancel"), CancelEdit, CharacterUi.OutlineButtonStyle());
        cancelButton.MinWidth = 96;
        cancelButton.Margin = new Thickness(0, 0, 8, 0);
        closeButton = CharacterUi.MakeButton(T("Char.Close"), Close, CharacterUi.OutlineButtonStyle());
        closeButton.MinWidth = 96;
        actions.Children.Add(editButton);
        actions.Children.Add(saveButton);
        actions.Children.Add(cancelButton);
        actions.Children.Add(closeButton);
        Grid.SetColumn(actions, 2);
        footerGrid.Children.Add(actions);
        footer.Child = footerGrid;
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = root;
        Closing += OnClosing;
        Localization.Changed += OnLanguageChanged;

        PopulateFromDraft();
        Rebuild();
    }

    private readonly Border header;

    /// <summary>The book whose knowledge base this form edits.</summary>
    public Book? Book => book;

    /// <summary>The card being edited, or null when it disappeared from the book.</summary>
    public KbCard? Card => card;

    /// <summary>
    /// Persists the applied draft. Return null on success or an error message; the host owns the
    /// store and rollback policy. When unset the draft stays applied to the book in memory.
    /// </summary>
    public Func<string?>? SaveRequested { get; set; }

    /// <summary>Optional host hook to open the relationship graph for a character.</summary>
    public Action<Guid>? OpenGraph { get; set; }

    /// <summary>Optional host hook to open the AI Image Prompt Generator for this character.</summary>
    public Action<Guid>? OpenImagePromptRequested { get; set; }

    /// <summary>Character card ID requested for image prompt generation right before modal close.</summary>
    public Guid? PendingImagePromptCardId { get; private set; }

    /// <summary>Header shortcut button to open the AI Image Prompt Generator for this character.</summary>
    public Button ImagePromptButton => imagePromptButton;

    /// <summary>Optional host hook to jump back to a source chapter from this character card.</summary>
    public Action<Guid, KbSource>? OpenSourceRequested { get; set; }

    /// <summary>Source chosen just before the window closes to jump to the manuscript.</summary>
    public KbSource? PendingJumpSource { get; private set; }

    /// <summary>True when the editor holds text not yet written into the draft/saved.</summary>
    public bool HasUnsavedChanges => dirty;

    /// <summary>Name editor. Valid after construction; used in edit mode.</summary>
    public TextBox NameBox => nameBox;

    /// <summary>Faction editor. Editable ComboBox offering existing factions.</summary>
    public ComboBox FactionBox => factionBox;

    /// <summary>Comma/ideographic-comma separated tags editor.</summary>
    public TextBox TagsBox => tagsBox;

    /// <summary>Summary (简介) editor.</summary>
    public TextBox SummaryBox => roleBoxes[RoleFields.Summary];

    /// <summary>Host panel holding the editable other-attribute rows.</summary>
    public StackPanel AttributeHost => attributeHost;

    /// <summary>Switches the form into edit mode.</summary>
    public void BeginEdit()
    {
        if (card == null || editing) return;
        editing = true;
        dirty = false;
        PopulateFromDraft();
        Rebuild();
        nameBox.Focus();
        nameBox.SelectAll();
    }

    /// <summary>Applies pending editor text and saves. Returns false when the draft is invalid or saving failed.</summary>
    public bool FlushNow()
    {
        if (card == null) return true;
        if (!editing) return true;
        if (!dirty)
        {
            editing = false;
            Rebuild();
            return true;
        }
        return SaveDraft();
    }

    private void MarkDirty()
    {
        if (silent || !editing) return;
        if (dirty) return;
        dirty = true;
        UpdateChrome();
    }

    private void EnsureBaseFields()
    {
        if (card == null || draft.FindType(card.TypeId) is not { } type) return;
        foreach ((string key, string name, KbFieldKind kind) in RoleFields.Base)
            CharacterModel.EnsureBaseField(type, key, name, kind);
    }

    private void PopulateFromDraft()
    {
        silent = true;
        try
        {
            nameBox.Text = card?.Title ?? "";
            factionBox.Items.Clear();
            foreach (string existing in CharacterModel.AllFactions(draft))
                factionBox.Items.Add(existing);
            factionBox.Text = CharacterModel.GetFaction(card);
            tagsBox.Text = CharacterModel.FormatTags(card);
            notesBox.Text = card?.Notes ?? "";
            if (card != null)
            {
                foreach ((string key, _, _) in RoleFields.Base)
                {
                    KbField? field = CharacterModel.RoleField(draft, card, key);
                    roleBoxes[key].Text = field == null ? "" : CharacterModel.ReadText(card, field);
                }
            }
            else
            {
                foreach (TextBox box in roleBoxes.Values) box.Text = "";
            }
        }
        finally
        {
            silent = false;
        }
    }

    private void Rebuild()
    {
        if (editing && CollectEditorValues() is string error)
        {
            // Keep typing possible: invalid numbers stay visible until the author commits.
            _ = error;
        }
        foreach (TextBox box in roleBoxes.Values) Detach(box);
        Detach(nameBox);
        Detach(factionBox);
        Detach(tagsBox);
        Detach(tagChipBar);
        Detach(notesBox);
        Detach(attributeHost);

        sections.Children.Clear();
        sections.Children.Add(BuildBasicsPane());
        sections.Children.Add(BuildAttributesPane());
        sections.Children.Add(BuildRelationsPane());
        sections.Children.Add(BuildSourcesPane());
        UpdateChrome();
    }

    private FrameworkElement BuildBasicsPane()
    {
        var stack = new StackPanel();
        stack.Children.Add(CharacterUi.SectionHeader(T("Char.Base"), out _));
        if (editing)
        {
            stack.Children.Add(Labeled(T("Char.Name"), nameBox));
            stack.Children.Add(Labeled(T("Char.Faction"), factionBox));
            var tagStack = new StackPanel();
            tagStack.Children.Add(tagsBox);
            tagChipBar = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            List<string> bookTags = CharacterModel.AllTags(draft);
            if (bookTags.Count > 0)
            {
                foreach (string existingTag in bookTags)
                {
                    string captured = existingTag;
                    Button chip = CharacterUi.MakeButton("#" + captured, () => ToggleTagInBox(captured),
                        CharacterUi.OutlineButtonStyle());
                    chip.FontSize = 11;
                    chip.Padding = new Thickness(7, 2, 7, 2);
                    chip.Margin = new Thickness(0, 0, 5, 4);
                    tagChipBar.Children.Add(chip);
                }
                tagStack.Children.Add(tagChipBar);
            }
            else
            {
                tagStack.Children.Add(CharacterUi.Caption(T("Char.TagsHint")));
            }
            stack.Children.Add(Labeled(T("Char.Tags"), tagStack));
            foreach ((string key, _, _) in RoleFields.Base)
                stack.Children.Add(Labeled(RoleLabel(key), roleBoxes[key]));
            stack.Children.Add(Labeled(T("Char.Notes"), notesBox));
        }
        else if (card != null)
        {
            stack.Children.Add(ReadRow(T("Char.Name"), card.Title));
            string faction = CharacterModel.GetFaction(card);
            if (faction.Length > 0)
            {
                (byte R, byte G, byte B) rgb = CharacterModel.FactionRgb(faction);
                var badge = new Border
                {
                    Background = CharacterUi.SoftTint(rgb),
                    BorderBrush = CharacterUi.FromRgb(rgb),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(8, 2, 8, 2),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock
                    {
                        Text = faction,
                        FontSize = 12,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = CharacterUi.FromRgb(rgb)
                    }
                };
                stack.Children.Add(ReadWidgetRow(T("Char.Faction"), badge));
            }
            IReadOnlyList<string> tags = CharacterModel.GetTags(card);
            if (tags.Count > 0)
            {
                var chips = new WrapPanel();
                foreach (string tag in tags)
                {
                    chips.Children.Add(new Border
                    {
                        Background = CharacterUi.Wash,
                        BorderBrush = CharacterUi.Line,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(7, 1, 7, 1),
                        Margin = new Thickness(0, 0, 5, 4),
                        Child = new TextBlock { Text = "#" + tag, FontSize = 11.5, Foreground = CharacterUi.Ink }
                    });
                }
                stack.Children.Add(ReadWidgetRow(T("Char.Tags"), chips));
            }
            foreach ((string key, _, _) in RoleFields.Base)
            {
                KbField? field = CharacterModel.RoleField(draft, card, key);
                string text = field == null ? "" : CharacterModel.ReadText(card, field);
                if (string.IsNullOrWhiteSpace(text)) continue;
                stack.Children.Add(ReadRow(RoleLabel(key), text));
            }
            if (!string.IsNullOrWhiteSpace(card.Notes)) stack.Children.Add(ReadRow(T("Char.Notes"), card.Notes));
        }
        else
        {
            stack.Children.Add(CharacterUi.Caption(T("Char.DeletedType")));
        }
        return Frame(stack);
    }

    private void ToggleTagInBox(string tag)
    {
        List<string> current = CharacterModel.ParseTags(tagsBox.Text);
        int existing = current.FindIndex(item => string.Equals(item, tag, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0) current.RemoveAt(existing);
        else current.Add(tag);
        tagsBox.Text = string.Join("、", current);
    }

    private FrameworkElement BuildAttributesPane()
    {
        var stack = new StackPanel();
        stack.Children.Add(CharacterUi.SectionHeader(T("Char.Attributes"), out WrapPanel tools));
        attributeEditors.Clear();
        attributeHost = new StackPanel();
        if (card == null)
        {
            attributeHost.Children.Add(CharacterUi.Caption(T("Char.AttributesEmpty")));
            stack.Children.Add(attributeHost);
            return Frame(stack);
        }

        if (editing)
        {
            Button add = CharacterUi.MakeButton(T("Char.AddAttribute"), AddAttribute, CharacterUi.OutlineButtonStyle());
            add.Padding = new Thickness(10, 4, 10, 4);
            tools.Children.Add(add);

            foreach (CharacterAttribute attribute in CharacterModel.Attributes(draft, card))
            {
                if (!attribute.Editable)
                {
                    attributeHost.Children.Add(ReadRow(attribute.Field.Name, attribute.Text));
                    continue;
                }
                attributeHost.Children.Add(BuildAttributeEditor(attribute.Field,
                    CharacterModel.ReadText(card, attribute.Field)));
            }
            foreach (Guid fieldId in shownEmptyFields)
            {
                if (draft.FindType(card.TypeId)?.Fields.FirstOrDefault(field => field.Id == fieldId) is not { } empty) continue;
                if (attributeEditors.Any(entry => entry.Field.Id == fieldId)) continue;
                attributeHost.Children.Add(BuildAttributeEditor(empty, ""));
            }
            if (attributeEditors.Count == 0) attributeHost.Children.Add(CharacterUi.Caption(T("Char.AttributesEmpty")));
        }
        else
        {
            foreach (CharacterAttribute attribute in CharacterModel.Attributes(draft, card))
                attributeHost.Children.Add(ReadRow(attribute.Field.Name, attribute.Text));
            if (attributeHost.Children.Count == 0)
                attributeHost.Children.Add(CharacterUi.Caption(T("Char.AttributesEmpty")));
        }
        stack.Children.Add(attributeHost);
        return Frame(stack);
    }

    private FrameworkElement BuildAttributeEditor(KbField field, string text)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var label = new TextBlock
        {
            Text = field.Name,
            FontSize = 12.5,
            Foreground = CharacterUi.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        row.Children.Add(label);

        var valueBox = CharacterUi.Input(field.Name);
        valueBox.Text = text;
        valueBox.TextChanged += (_, _) => MarkDirty();
        Grid.SetColumn(valueBox, 1);
        row.Children.Add(valueBox);
        attributeEditors.Add((field, valueBox));

        if (field.Kind == KbFieldKind.Number && !string.IsNullOrWhiteSpace(field.Unit))
        {
            var unit = CharacterUi.Caption(field.Unit);
            unit.Margin = new Thickness(6, 0, 6, 0);
            unit.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(unit, 2);
            row.Children.Add(unit);
        }

        Button remove = CharacterUi.SmallActionButton("×", () => RemoveAttribute(field), CharacterUi.Danger);
        remove.Width = 24;
        remove.Height = 24;
        remove.Padding = new Thickness(0);
        remove.VerticalAlignment = VerticalAlignment.Center;
        remove.ToolTip = T("Char.AttributeDelete");
        AutomationProperties.SetName(remove, T("Char.AttributeDelete"));
        Grid.SetColumn(remove, 3);
        row.Children.Add(remove);
        return row;
    }

    private FrameworkElement BuildRelationsPane()
    {
        var stack = new StackPanel();
        stack.Children.Add(CharacterUi.SectionHeader(T("Char.Relations"), out WrapPanel tools));
        if (editing && card != null)
        {
            Button add = CharacterUi.MakeButton(T("Char.AddRelation"), AddRelation, CharacterUi.OutlineButtonStyle());
            add.Padding = new Thickness(10, 4, 10, 4);
            tools.Children.Add(add);
        }

        List<CharacterRelation> outgoing = OutgoingRows();
        List<CharacterRelation> incoming = IncomingRows();
        if (outgoing.Count == 0 && incoming.Count == 0)
        {
            stack.Children.Add(CharacterUi.Caption(T("Char.RelationsEmpty")));
            return Frame(stack);
        }

        if (outgoing.Count > 0)
        {
            stack.Children.Add(CharacterUi.Caption(T("Char.Outgoing")));
            foreach (CharacterRelation relation in outgoing)
                stack.Children.Add(BuildRelationRow(relation, true));
        }
        if (incoming.Count > 0)
        {
            var incomingCaption = CharacterUi.Caption(T("Char.Incoming"));
            incomingCaption.Margin = new Thickness(0, 8, 0, 4);
            stack.Children.Add(incomingCaption);
            foreach (CharacterRelation relation in incoming)
            {
                stack.Children.Add(BuildRelationDisplayRow(relation, outgoing: false));
            }
        }
        return Frame(stack);
    }

    private FrameworkElement BuildSourcesPane()
    {
        var stack = new StackPanel();
        stack.Children.Add(CharacterUi.SectionHeader(T("Char.Sources"), out _));
        if (card == null || card.Sources.Count == 0)
        {
            stack.Children.Add(CharacterUi.Caption(T("Char.SourcesEmpty")));
            return Frame(stack);
        }

        foreach (KbSource source in card.Sources.ToList())
        {
            var box = new Border
            {
                Background = CharacterUi.Wash,
                BorderBrush = CharacterUi.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel();
            string entryTitle = book.Entries.FirstOrDefault(e => e.Id == source.EntryId)?.Title ?? source.Title;
            info.Children.Add(new TextBlock
            {
                Text = $"[{source.Kind}] {entryTitle}",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = CharacterUi.AccentText,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            string excerpt = string.IsNullOrWhiteSpace(source.Text) ? "" : source.Text.Trim();
            if (excerpt.Length > 140) excerpt = excerpt[..140] + "…";
            if (excerpt.Length > 0)
            {
                info.Children.Add(new TextBlock
                {
                    Text = excerpt,
                    FontSize = 12,
                    Foreground = CharacterUi.Ink,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 8, 0)
                });
            }
            row.Children.Add(info);

            KbSource captured = source;
            Button jump = CharacterUi.MakeButton(T("Char.JumpSource"), () => JumpToSource(captured), CharacterUi.OutlineButtonStyle());
            jump.Padding = new Thickness(8, 3, 8, 3);
            jump.FontSize = 11.5;
            jump.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(jump, 1);
            row.Children.Add(jump);

            if (editing)
            {
                Button remove = CharacterUi.SmallActionButton("×", () => RemoveSource(captured), CharacterUi.Danger);
                remove.Width = 24;
                remove.Height = 24;
                remove.Margin = new Thickness(6, 0, 0, 0);
                remove.VerticalAlignment = VerticalAlignment.Center;
                remove.ToolTip = T("Char.SourceRemove");
                AutomationProperties.SetName(remove, T("Char.SourceRemove"));
                Grid.SetColumn(remove, 2);
                row.Children.Add(remove);
            }

            box.Child = row;
            stack.Children.Add(box);
        }
        return Frame(stack);
    }

    private void JumpToSource(KbSource source)
    {
        if (card == null) return;
        if (editing && dirty)
        {
            SetStatus(T("Char.SaveBeforeJump"), true);
            return;
        }
        PendingJumpSource = source;
        if (OpenSourceRequested != null)
        {
            OpenSourceRequested(card.Id, source);
            return;
        }
        Close();
    }

    private void RemoveSource(KbSource source)
    {
        if (card == null) return;
        if (CollectEditorValues() is string error)
        {
            SetStatus(error, true);
            return;
        }
        if (card.Sources.Remove(source))
        {
            dirty = true;
            SetStatus(T("Char.SourceRemove"), false);
            Rebuild();
        }
    }

    private FrameworkElement BuildRelationDisplayRow(CharacterRelation relation, bool outgoing)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        (byte R, byte G, byte B) catRgb = CharacterModel.CategoryRgb(relation.Category);
        line.Children.Add(new Border
        {
            Width = 8,
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Background = CharacterUi.FromRgb(catRgb),
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        string mainText = outgoing
            ? relation.Name + " → " + relation.TargetName
            : relation.TargetName + " · " + relation.Name;
        line.Children.Add(new TextBlock
        {
            Text = mainText,
            FontSize = 12.5,
            Foreground = CharacterUi.Ink,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (relation.Category != RelationCategory.Neutral || relation.Strength != RelationStrength.Medium)
        {
            line.Children.Add(new Border
            {
                Background = CharacterUi.SoftTint(catRgb),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 0, 5, 0),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = CharacterModel.CategoryLabel(relation.Category) + " · " +
                        CharacterModel.StrengthLabel(relation.Strength),
                    FontSize = 10.5,
                    Foreground = CharacterUi.FromRgb(catRgb)
                }
            });
        }
        panel.Children.Add(line);
        if (!string.IsNullOrWhiteSpace(relation.Note))
        {
            panel.Children.Add(new TextBlock
            {
                Text = relation.Note,
                FontSize = 11.5,
                Foreground = CharacterUi.Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(14, 2, 0, 0)
            });
        }
        return panel;
    }

    private FrameworkElement BuildRelationRow(CharacterRelation relation, bool outgoing)
    {
        if (!editing)
        {
            return BuildRelationDisplayRow(relation, outgoing);
        }

        var row = new Grid { Margin = new Thickness(0, 2, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(BuildRelationDisplayRow(relation, outgoing));

        Button edit = CharacterUi.SmallActionButton("✎", () => EditRelation(relation), CharacterUi.AccentText);
        edit.Width = 26;
        edit.Height = 24;
        edit.Padding = new Thickness(0);
        edit.ToolTip = T("Char.EditRelation");
        AutomationProperties.SetName(edit, T("Char.EditRelation"));
        Grid.SetColumn(edit, 1);
        row.Children.Add(edit);

        Button remove = CharacterUi.SmallActionButton("×", () => RemoveRelation(relation), CharacterUi.Danger);
        remove.Width = 24;
        remove.Height = 24;
        remove.Padding = new Thickness(0);
        remove.ToolTip = T("Char.RelationRemove");
        AutomationProperties.SetName(remove, T("Char.RelationRemove"));
        Grid.SetColumn(remove, 2);
        row.Children.Add(remove);
        return row;
    }

    private void UpdateChrome()
    {
        titleText.Text = card == null ? T("Char.Tab") : card.Title;
        dirtyText.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
        Title = card == null ? T("Char.Tab") : card.Title + " — " + T("Char.Tab");
        editButton.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        closeButton.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        saveButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        cancelButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        bool usable = card != null;
        editButton.IsEnabled = usable;
        deleteButton.IsEnabled = usable;
        imagePromptButton.IsEnabled = usable;
        imagePromptButton.Content = T("AiImg.CharWindowBtn");
        imagePromptButton.ToolTip = T("AiImg.CharWindowBtnTip");
        AutomationProperties.SetName(imagePromptButton, T("AiImg.CharWindowBtn"));
        graphButton.IsEnabled = usable;
        graphButton.Content = T("Char.Graph");
    }

    private void SetStatus(string message, bool error)
    {
        statusText.Text = message ?? "";
        statusText.Foreground = error ? CharacterUi.Danger : CharacterUi.Muted;
    }

    private bool SaveDraft()
    {
        if (card == null) return false;
        if (!editing)
        {
            return true;
        }
        if (CollectEditorValues() is string error)
        {
            SetStatus(error, true);
            return false;
        }
        SetStatus(T("Char.Saving"), false);
        KnowledgeBase live = book.EnsureKnowledge();
        KnowledgeBase previous = live.Clone();
        try
        {
            // Merge this one card into the live book instead of swapping the whole snapshot out:
            // another character edited from the graph while this window was open stays saved.
            // The baseline catches a second editor for *this* card, so nothing silently wins.
            CharacterModel.MergeOutcome outcome =
                CharacterModel.MergeCard(live, draft, card, baselineSignature, out _);
            if (outcome == CharacterModel.MergeOutcome.Missing)
            {
                book.Knowledge = previous;
                SetStatus(T("Char.DeletedElsewhere") + " " + T("Char.SaveDraftKept"), true);
                return false;
            }
            if (outcome == CharacterModel.MergeOutcome.Stale)
            {
                book.Knowledge = previous;
                SetStatus(T("Char.ModifiedElsewhere") + " " + T("Char.SaveDraftKept"), true);
                return false;
            }
            if (outcome == CharacterModel.MergeOutcome.FieldConflict)
            {
                book.Knowledge = previous;
                SetStatus(T("Char.FieldConflict", card.Title) + " " + T("Char.SaveDraftKept"), true);
                return false;
            }
        }
        catch (Exception ex)
        {
            book.Knowledge = previous;
            SetStatus(T("Char.SaveFailed", ex.Message) + " " + T("Char.SaveDraftKept"), true);
            return false;
        }
        string? failure;
        try
        {
            failure = SaveRequested?.Invoke();
        }
        catch (Exception ex)
        {
            book.Knowledge = previous;
            SetStatus(T("Char.SaveFailed", ex.Message) + " " + T("Char.SaveDraftKept"), true);
            return false;
        }
        if (failure != null)
        {
            book.Knowledge = previous;
            SetStatus(T("Char.SaveFailed", failure) + " " + T("Char.SaveDraftKept"), true);
            return false;
        }
        draft = book.EnsureKnowledge().Clone();
        card = draft.FindCard(cardId);
        if (card != null) EnsureBaseFields();
        CaptureBaseline();
        editing = false;
        dirty = false;
        SetStatus(T("Char.Saved", DateTime.Now.ToString("HH:mm:ss")), false);
        Rebuild();
        return true;
    }

    /// <summary>
    /// Remembers the live card as it looked when this editor opened. A later save compares
    /// against it to notice that another editor already changed (or deleted) the same card.
    /// </summary>
    private void CaptureBaseline()
    {
        KbCard? liveCard = book.Knowledge?.FindCard(cardId);
        baselineSignature = liveCard == null ? null : CharacterModel.Signature(liveCard);
    }

    private void CancelEdit()
    {
        if (!editing) return;
        if (dirty && !ConfirmDiscard()) return;
        draft = (book.Knowledge ?? new KnowledgeBase()).Clone();
        card = draft.FindCard(cardId);
        if (card != null) EnsureBaseFields();
        CaptureBaseline();
        editing = false;
        dirty = false;
        SetStatus("", false);
        PopulateFromDraft();
        Rebuild();
    }

    private bool ConfirmDiscard()
    {
        return MessageBox.Show(this, T("K.DiscardPrompt"), T("K.DiscardCaption"),
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    private string? CollectEditorValues()
    {
        if (card == null) return null;
        string name = nameBox.Text.Trim();
        if (name.Length == 0) return T("Char.NameRequired");
        card.Title = name;
        CharacterModel.SetFaction(card, factionBox.Text);
        CharacterModel.SetTagsFromText(card, tagsBox.Text);
        foreach ((string key, _, _) in RoleFields.Base)
        {
            if (CharacterModel.RoleField(draft, card, key) is { } field)
                CharacterModel.WriteText(card, field, roleBoxes[key].Text);
        }
        card.Notes = notesBox.Text.Trim();
        foreach ((KbField field, TextBox box) in attributeEditors)
        {
            if (field.Kind == KbFieldKind.Number && !string.IsNullOrWhiteSpace(box.Text) &&
                !decimal.TryParse(box.Text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture,
                    out _))
                return T("Kb.NumberInvalid", card.Title, field.Name, box.Text.Trim());
            CharacterModel.WriteText(card, field, box.Text);
        }
        return null;
    }

    private void AddAttribute()
    {
        if (card == null || draft.FindType(card.TypeId) is not { } type) return;
        var result = AttributeDialog.Ask(this, name =>
        {
            if (type.Fields.Any(field => field.Name == name && (field.RoleKey != null || field.Kind == KbFieldKind.Reference)))
                return T("Kb.FieldNameDuplicate", type.Name, name);
            return null;
        });
        if (result == null) return;
        (string attributeName, string value, string unit, bool isNumber) = result.Value;
        if (CollectEditorValues() is string error)
        {
            SetStatus(error, true);
            return;
        }
        KbField field = CharacterModel.EnsureAttribute(type, attributeName,
            isNumber ? KbFieldKind.Number : KbFieldKind.SingleLine, unit);
        CharacterModel.WriteText(card, field, value);
        if (string.IsNullOrWhiteSpace(value)) shownEmptyFields.Add(field.Id);
        dirty = true;
        SetStatus(T("Char.AttributeAdded"), false);
        Rebuild();
    }

    private void RemoveAttribute(KbField field)
    {
        if (card == null) return;
        if (CollectEditorValues() is string error)
        {
            SetStatus(error, true);
            return;
        }
        // Drop the row before rebuilding: Rebuild() collects the visible editors first, and a
        // stale row would immediately write the removed value back into the card.
        attributeEditors.RemoveAll(entry => entry.Field.Id == field.Id);
        KbValue? value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
        if (value != null) card.Values.Remove(value);
        shownEmptyFields.Remove(field.Id);
        dirty = true;
        SetStatus(T("Char.AttributeDelete"), false);
        Rebuild();
    }

    private void AddRelation()
    {
        if (card == null) return;
        List<KbCard> targets = CharacterModel.Characters(draft)
            .Where(other => other.Id != card.Id)
            .ToList();
        if (targets.Count == 0)
        {
            SetStatus(T("Char.RelationsEmpty"), true);
            return;
        }
        var result = RelationDialog.AskRich(this, T("Char.AddRelation"), null, card.Id, targets,
            CharacterModel.CommonNames(draft), null, "",
            RelationCategory.Neutral, RelationStrength.Medium, "",
            (_, targetId, name) =>
            {
                if (targetId is not Guid id || draft.FindCard(id) is not { } target)
                    return T("Char.RelationInvalid");
                return ProbeRelation(target, name) switch
                {
                    RelationAddResult.InvalidName => T("Char.RelationInvalid"),
                    RelationAddResult.NameConflict => T("Char.RelationNameConflict"),
                    RelationAddResult.Duplicate => T("Char.RelationDuplicate"),
                    _ => null
                };
            });
        if (result == null) return;
        if (CollectEditorValues() is string error)
        {
            SetStatus(error, true);
            return;
        }
        if (draft.FindCard(result.TargetId) is not { } targetCard) return;
        KbRelationMeta? meta = CharacterModel.NormalizeMeta(result.Category, result.Strength, result.Note);
        RelationAddResult added = CharacterModel.AddRelation(draft, card, targetCard, result.Name, meta);
        ShowRelationResult(added);
        if (added == RelationAddResult.Added) dirty = true;
        Rebuild();
    }

    private void EditRelation(CharacterRelation relation)
    {
        if (card == null) return;
        List<KbCard> targets = CharacterModel.Characters(draft)
            .Where(other => other.Id != card.Id)
            .ToList();
        var result = RelationDialog.AskRich(this, T("Char.EditRelation"), null, card.Id, targets,
            CharacterModel.CommonNames(draft), relation.TargetId, relation.Name,
            relation.Category, relation.Strength, relation.Note,
            (_, targetId, name) =>
            {
                if (targetId is not Guid id || draft.FindCard(id) is not { } target)
                    return T("Char.RelationInvalid");
                if (id != relation.TargetId || !string.Equals(name.Trim(), relation.Name, StringComparison.Ordinal))
                {
                    RelationAddResult probe = CharacterModel.CheckRelation(draft, card, target, name);
                    if (probe == RelationAddResult.NameConflict) return T("Char.RelationNameConflict");
                    if (probe == RelationAddResult.InvalidName) return T("Char.RelationInvalid");
                }
                return null;
            });
        if (result == null) return;
        if (CollectEditorValues() is string error)
        {
            SetStatus(error, true);
            return;
        }
        if (draft.FindCard(result.TargetId) is not { } newTarget) return;
        // Replace in one step: the check runs against the post-replacement state, so changing a
        // single-valued field from 乙 to 丙 is a valid edit (not "already filled"), and a rejected
        // edit leaves 乙 untouched because nothing has been mutated yet.
        KbRelationMeta? meta = CharacterModel.NormalizeMeta(result.Category, result.Strength, result.Note);
        RelationAddResult added = CharacterModel.SetRelation(
            draft, card, relation.FieldId, relation.TargetId, newTarget, result.Name, meta);
        ShowRelationResult(added);
        if (added == RelationAddResult.Added) dirty = true;
        Rebuild();
    }

    private void RemoveRelation(CharacterRelation relation)
    {
        if (card == null) return;
        CharacterModel.RemoveRelation(draft, card, relation.FieldId, relation.TargetId);
        dirty = true;
        SetStatus(T("Char.RelationRemoved"), false);
        Rebuild();
    }

    private RelationAddResult ProbeRelation(KbCard target, string name) =>
        card == null ? RelationAddResult.InvalidName : CharacterModel.CheckRelation(draft, card, target, name);

    private void ShowRelationResult(RelationAddResult result)
    {
        switch (result)
        {
            case RelationAddResult.Added:
                SetStatus(T("Char.RelationAdded"), false);
                break;
            case RelationAddResult.Duplicate:
                SetStatus(T("Char.RelationDuplicate"), true);
                break;
            case RelationAddResult.NameConflict:
                SetStatus(T("Char.RelationNameConflict"), true);
                break;
            case RelationAddResult.LimitReached:
                SetStatus(T("Char.RelationLimit"), true);
                break;
            case RelationAddResult.WrongType:
                SetStatus(T("Char.RelationWrongType"), true);
                break;
            default:
                SetStatus(T("Char.RelationInvalid"), true);
                break;
        }
    }

    private List<CharacterRelation> OutgoingRows()
    {
        var rows = new List<CharacterRelation>();
        if (card == null || draft.FindType(card.TypeId) is not { } type) return rows;
        HashSet<Guid> characters = CharacterModel.Characters(draft).Select(other => other.Id).ToHashSet();
        foreach (KbField field in type.Fields.Where(field => field.Kind == KbFieldKind.Reference))
        {
            KbValue? value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
            if (value?.References == null) continue;
            foreach (Guid targetId in value.References.Distinct())
            {
                if (!characters.Contains(targetId) || draft.FindCard(targetId) is not { } target) continue;
                KbRelationMeta meta = CharacterModel.GetRelationMeta(card, field.Id, target.Id);
                rows.Add(new CharacterRelation(field.Id, field.Name, target.Id, target.Title,
                    meta.Category, meta.EffectiveStrength, meta.Note ?? string.Empty));
            }
        }
        return rows;
    }

    private List<CharacterRelation> IncomingRows()
    {
        var rows = new List<CharacterRelation>();
        if (card == null) return rows;
        foreach (KbCard source in CharacterModel.Characters(draft))
        {
            if (source.Id == card.Id) continue;
            if (draft.FindType(source.TypeId) is not { } type) continue;
            foreach (KbField field in type.Fields.Where(field => field.Kind == KbFieldKind.Reference))
            {
                KbValue? value = source.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
                if (value?.References?.Contains(card.Id) != true) continue;
                KbRelationMeta meta = CharacterModel.GetRelationMeta(source, field.Id, card.Id);
                rows.Add(new CharacterRelation(field.Id, field.Name, source.Id, source.Title,
                    meta.Category, meta.EffectiveStrength, meta.Note ?? string.Empty));
            }
        }
        return rows;
    }

    private void DeleteCharacter()
    {
        if (card == null) return;
        // Delete against the *live* knowledge base, looked up by id: this window may hold a draft
        // taken before another editor saved B, and rebuilding the book from that draft would roll
        // B back. Reference checks therefore also run against the live state.
        KnowledgeBase live = book.EnsureKnowledge();
        KbCard? target = live.FindCard(cardId);
        if (target == null)
        {
            SetStatus(T("Char.DeletedElsewhere"), true);
            return;
        }
        var reasons = new List<string>();
        if (KnowledgeRules.CardDeleteBlock(live, target) is { } knowledgeBlock) reasons.Add(knowledgeBlock);
        if (MapRules.CardDeleteBlock(book, target) is { } mapBlock) reasons.Add(mapBlock);
        if (reasons.Count > 0)
        {
            MessageBox.Show(this, T("Char.DeleteBlocked", string.Join(" ", reasons)), T("Char.Delete"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        string prompt = T("Char.Delete") + " · " + target.Title;
        bool confirmed = ConfirmDelete?.Invoke(prompt) ?? MessageBox.Show(this, prompt, T("Char.Delete"),
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        if (!confirmed) return;

        if (!CharacterModel.TryDelete(book, cardId, SaveRequested, out string? failure))
        {
            SetStatus(T("Char.SaveFailed", failure) + " " + T("Char.SaveDraftKept"), true);
            return;
        }
        dirty = false;
        editing = false;
        Close();
    }

    private void RequestImagePrompt()
    {
        if (card == null) return;
        if (editing && dirty && !FlushNow()) return;
        PendingImagePromptCardId = card.Id;
        if (OpenImagePromptRequested != null)
        {
            OpenImagePromptRequested(card.Id);
            return;
        }
        Close();
    }

    private void OpenGraphWindow()
    {
        if (card == null) return;
        if (OpenGraph != null)
        {
            OpenGraph(card.Id);
            return;
        }
        var window = new CharacterGraphWindow(book, card.Id, WorkspaceStatePath)
        {
            Owner = this,
            SaveRequested = SaveRequested
        };
        window.OpenCard = id =>
        {
            if (card != null && id == card.Id)
            {
                Activate();
                return;
            }
            var other = new CharacterWindow(book, id)
            {
                Owner = window,
                SaveRequested = SaveRequested,
                WorkspaceStatePath = WorkspaceStatePath
            };
            other.ShowDialog();
        };
        window.ShowDialog();
        if (!dirty)
        {
            draft = (book.Knowledge ?? new KnowledgeBase()).Clone();
            card = draft.FindCard(cardId);
            if (card != null) EnsureBaseFields();
            CaptureBaseline();
            PopulateFromDraft();
            Rebuild();
        }
    }

    private void OnLanguageChanged()
    {
        if (editing && CollectEditorValues() is string error) _ = error;
        Rebuild();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (HasUnsavedChanges && !ConfirmDiscard())
        {
            e.Cancel = true;
            return;
        }
        Localization.Changed -= OnLanguageChanged;
    }

    private static FrameworkElement Frame(UIElement child) => new Border
    {
        Child = CharacterUi.Pane(child),
        Margin = new Thickness(0, 0, 0, 12)
    };

    private static FrameworkElement Labeled(string label, UIElement editor)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        stack.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            Margin = new Thickness(0, 0, 0, 3)
        });
        stack.Children.Add(editor);
        return stack;
    }

    private static FrameworkElement ReadRow(string label, string value)
    {
        var text = new TextBlock
        {
            Text = value,
            FontSize = 12.5,
            Foreground = CharacterUi.Ink,
            TextWrapping = TextWrapping.Wrap
        };
        return ReadWidgetRow(label, text);
    }

    private static FrameworkElement ReadWidgetRow(string label, UIElement widget)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var key = new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = CharacterUi.Muted,
            TextWrapping = TextWrapping.Wrap
        };
        grid.Children.Add(key);
        Grid.SetColumn(widget, 1);
        grid.Children.Add(widget);
        return grid;
    }

    private static string RoleLabel(string key) => key switch
    {
        RoleFields.Alias => T("Char.Alias"),
        RoleFields.Summary => T("Char.Summary"),
        RoleFields.Appearance => T("Char.Appearance"),
        RoleFields.Personality => T("Char.Personality"),
        RoleFields.History => T("Char.History"),
        _ => key
    };

    private static void Detach(FrameworkElement? element)
    {
        switch (element?.Parent)
        {
            case Panel panel:
                panel.Children.Remove(element);
                break;
            case Decorator decorator:
                decorator.Child = null;
                break;
            case ContentControl content:
                content.Content = null;
                break;
        }
    }
}

/// <summary>Adds one free attribute (name, value, optional unit, text/number) without editing the schema.</summary>
internal static class AttributeDialog
{
    private static string T(string key, params object?[] args) => CharacterUi.T(key, args);

    /// <summary>Test seam: replaces the modal attribute dialog when set.</summary>
    public static Func<(string Name, string Value, string Unit, bool IsNumber)?>? Override = null;

    public static (string Name, string Value, string Unit, bool IsNumber)? Ask(
        Window owner, Func<string, string?> validateName)
    {
        if (Override is { } hook) return hook();
        (string, string, string, bool)? result = null;
        Window dialog = CharacterUi.CreateDialogWindow(owner, T("Char.AddAttribute"), 420);
        var panel = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };

        TextBox name = CharacterUi.Input(T("Char.AttributeName"));
        panel.Children.Add(Labeled(T("Char.AttributeName"), name));
        TextBox value = CharacterUi.Input(T("Char.AttributeValue"));
        panel.Children.Add(Labeled(T("Char.AttributeValue"), value));
        TextBox unit = CharacterUi.Input(T("Char.AttributeUnit"));
        panel.Children.Add(Labeled(T("Char.AttributeUnit"), unit));

        var kindPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var textRadio = new RadioButton
        {
            Content = T("Char.AttributeText"),
            GroupName = "attributekind",
            IsChecked = true,
            Margin = new Thickness(0, 0, 14, 0)
        };
        var numberRadio = new RadioButton
        {
            Content = T("Char.AttributeNumber"),
            GroupName = "attributekind"
        };
        kindPanel.Children.Add(textRadio);
        kindPanel.Children.Add(numberRadio);
        panel.Children.Add(kindPanel);
        unit.IsEnabled = false;
        numberRadio.Checked += (_, _) => unit.IsEnabled = true;
        textRadio.Checked += (_, _) => unit.IsEnabled = false;

        var error = new TextBlock
        {
            FontSize = 11.5,
            Foreground = CharacterUi.Danger,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 2, 0, 4)
        };
        panel.Children.Add(error);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        Button ok = CharacterUi.MakeButton(T("Char.AddAttribute"), () =>
        {
            string trimmed = name.Text.Trim();
            if (trimmed.Length == 0)
            {
                Show(error, T("Char.AttributeNameRequired"));
                name.Focus();
                return;
            }
            if (validateName(trimmed) is string conflict)
            {
                Show(error, conflict);
                name.Focus();
                return;
            }
            bool isNumber = numberRadio.IsChecked == true;
            string raw = value.Text.Trim();
            if (isNumber && raw.Length > 0 &&
                !decimal.TryParse(raw, NumberStyles.Number, CultureInfo.CurrentCulture, out _))
            {
                Show(error, T("Kb.NumberInvalid", T("Char.Tab"), trimmed, raw));
                value.Focus();
                return;
            }
            result = (trimmed, raw, unit.Text.Trim(), isNumber);
            dialog.DialogResult = true;
        }, CharacterUi.PrimaryButtonStyle());
        ok.IsDefault = true;
        ok.MinWidth = 96;
        ok.Margin = new Thickness(0, 0, 8, 0);
        Button cancel = CharacterUi.MakeButton(T("Char.Cancel"), () => dialog.Close(),
            CharacterUi.OutlineButtonStyle());
        cancel.IsCancel = true;
        cancel.MinWidth = 84;
        actions.Children.Add(ok);
        actions.Children.Add(cancel);
        panel.Children.Add(actions);

        dialog.Content = panel;
        dialog.Loaded += (_, _) => name.Focus();
        dialog.ShowDialog();
        return result;
    }

    private static void Show(TextBlock error, string message)
    {
        error.Text = message;
        error.Visibility = Visibility.Visible;
    }

    private static FrameworkElement Labeled(string label, UIElement editor)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        stack.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            Margin = new Thickness(0, 0, 0, 3)
        });
        stack.Children.Add(editor);
        return stack;
    }
}

internal sealed record RelationEditInput(
    Guid SourceId,
    Guid TargetId,
    string Name,
    RelationCategory Category,
    RelationStrength Strength,
    string Note);

/// <summary>Picks characters, relation name, category, strength and optional note.</summary>
internal static class RelationDialog
{
    private static string T(string key, params object?[] args) => CharacterUi.T(key, args);

    /// <summary>Test seam: replaces the modal relation dialog when set (legacy 2-tuple signature).</summary>
    public static Func<IReadOnlyList<KbCard>, (Guid TargetId, string Name)?>? Override = null;

    /// <summary>Extended test seam supporting source, category, strength and note.</summary>
    public static Func<IReadOnlyList<KbCard>, RelationEditInput?>? RichOverride = null;

    public static (Guid TargetId, string Name)? Ask(
        Window owner, string title, IReadOnlyList<KbCard> targets, IReadOnlyList<string> quickNames,
        Guid? initialTarget, string initialName, Func<Guid?, string, string?> validate)
    {
        RelationEditInput? rich = AskRich(owner, title, null, Guid.Empty, targets, quickNames,
            initialTarget, initialName, RelationCategory.Neutral, RelationStrength.Medium, "",
            (_, targetId, name) => validate(targetId, name));
        return rich == null ? null : (rich.TargetId, rich.Name);
    }

    public static RelationEditInput? AskRich(
        Window owner,
        string title,
        IReadOnlyList<KbCard>? sources,
        Guid initialSource,
        IReadOnlyList<KbCard> targets,
        IReadOnlyList<string> quickNames,
        Guid? initialTarget,
        string initialName,
        RelationCategory initialCategory,
        RelationStrength initialStrength,
        string initialNote,
        Func<Guid?, Guid?, string, string?> validate)
    {
        if (RichOverride is { } richHook) return richHook(targets);
        if (Override is { } hook)
        {
            (Guid TargetId, string Name)? legacy = hook(targets);
            return legacy == null
                ? null
                : new RelationEditInput(initialSource, legacy.Value.TargetId, legacy.Value.Name,
                    initialCategory, initialStrength, initialNote);
        }

        RelationEditInput? result = null;
        Window dialog = CharacterUi.CreateDialogWindow(owner, title, 470);
        var panel = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };

        ComboBox? sourceCombo = null;
        if (sources != null && sources.Count > 0)
        {
            sourceCombo = new ComboBox
            {
                FontSize = 13,
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 0, 2)
            };
            AutomationProperties.SetName(sourceCombo, T("Char.RelationSource"));
            foreach (KbCard src in sources)
            {
                sourceCombo.Items.Add(new ComboBoxItem { Content = src.Title, Tag = src.Id });
            }
            ComboBoxItem? matchedSource = sourceCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => item.Tag is Guid id && id == initialSource);
            if (matchedSource != null) sourceCombo.SelectedItem = matchedSource;
            else if (sourceCombo.Items.Count > 0) sourceCombo.SelectedIndex = 0;
            panel.Children.Add(Labeled(T("Char.RelationSource"), sourceCombo));
        }

        var targetCombo = new ComboBox
        {
            FontSize = 13,
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(0, 0, 0, 2)
        };
        AutomationProperties.SetName(targetCombo, T("Char.RelationTarget"));
        foreach (KbCard target in targets)
        {
            targetCombo.Items.Add(new ComboBoxItem { Content = target.Title, Tag = target.Id });
        }
        if (initialTarget is Guid initial)
        {
            foreach (object item in targetCombo.Items)
            {
                if (item is ComboBoxItem { Tag: Guid id } entry && id == initial)
                {
                    targetCombo.SelectedItem = entry;
                    break;
                }
            }
        }
        else if (targetCombo.Items.Count > 0)
        {
            targetCombo.SelectedIndex = 0;
        }
        panel.Children.Add(Labeled(T("Char.RelationTarget"), targetCombo));

        TextBox name = CharacterUi.Input(T("Char.RelationName"));
        name.Text = initialName;
        panel.Children.Add(Labeled(T("Char.RelationName"), name));

        if (quickNames.Count > 0)
        {
            var quickTitle = CharacterUi.Caption(T("Char.RelationQuick"));
            quickTitle.Margin = new Thickness(0, 0, 0, 4);
            panel.Children.Add(quickTitle);
            var quick = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            foreach (string quickName in quickNames)
            {
                Button chip = CharacterUi.MakeButton(quickName, () => name.Text = quickName,
                    CharacterUi.OutlineButtonStyle());
                chip.FontSize = 11.5;
                chip.Padding = new Thickness(8, 3, 8, 3);
                chip.Margin = new Thickness(0, 0, 6, 6);
                quick.Children.Add(chip);
            }
            panel.Children.Add(quick);
        }

        var metaGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var categoryCombo = new ComboBox
        {
            FontSize = 12.5,
            Padding = new Thickness(6, 4, 6, 4)
        };
        AutomationProperties.SetName(categoryCombo, T("Char.RelationCategory"));
        foreach (RelationCategory cat in Enum.GetValues<RelationCategory>())
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border
            {
                Width = 9,
                Height = 9,
                CornerRadius = new CornerRadius(4.5),
                Background = CharacterUi.FromRgb(CharacterModel.CategoryRgb(cat)),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new TextBlock { Text = CharacterModel.CategoryLabel(cat) });
            var item = new ComboBoxItem { Content = row, Tag = cat };
            categoryCombo.Items.Add(item);
            if (cat == initialCategory) categoryCombo.SelectedItem = item;
        }
        if (categoryCombo.SelectedItem == null && categoryCombo.Items.Count > 0) categoryCombo.SelectedIndex = 0;
        var catLabeled = Labeled(T("Char.RelationCategory"), categoryCombo);
        metaGrid.Children.Add(catLabeled);

        var strengthCombo = new ComboBox
        {
            FontSize = 12.5,
            Padding = new Thickness(6, 4, 6, 4)
        };
        AutomationProperties.SetName(strengthCombo, T("Char.RelationStrength"));
        foreach (RelationStrength str in Enum.GetValues<RelationStrength>())
        {
            var item = new ComboBoxItem { Content = CharacterModel.StrengthLabel(str), Tag = str };
            strengthCombo.Items.Add(item);
            if (str == initialStrength) strengthCombo.SelectedItem = item;
        }
        if (strengthCombo.SelectedItem == null && strengthCombo.Items.Count > 0) strengthCombo.SelectedIndex = 0;
        var strLabeled = Labeled(T("Char.RelationStrength"), strengthCombo);
        Grid.SetColumn(strLabeled, 2);
        metaGrid.Children.Add(strLabeled);
        panel.Children.Add(metaGrid);

        TextBox noteBox = CharacterUi.Input(T("Char.RelationNote"), height: 54, multiline: true);
        noteBox.Text = initialNote ?? "";
        panel.Children.Add(Labeled(T("Char.RelationNote"), noteBox));

        var error = new TextBlock
        {
            FontSize = 11.5,
            Foreground = CharacterUi.Danger,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 2, 0, 4)
        };
        panel.Children.Add(error);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        Button ok = CharacterUi.MakeButton(T("Char.RelationAdd"), () =>
        {
            Guid? sourceId = sourceCombo != null
                ? (sourceCombo.SelectedItem as ComboBoxItem)?.Tag as Guid?
                : initialSource;
            if ((targetCombo.SelectedItem as ComboBoxItem)?.Tag is not Guid targetId)
            {
                Show(error, T("Char.RelationInvalid"));
                return;
            }
            if (validate(sourceId, targetId, name.Text) is string message)
            {
                Show(error, message);
                name.Focus();
                return;
            }
            RelationCategory cat = (categoryCombo.SelectedItem as ComboBoxItem)?.Tag is RelationCategory c
                ? c : RelationCategory.Neutral;
            RelationStrength str = (strengthCombo.SelectedItem as ComboBoxItem)?.Tag is RelationStrength s
                ? s : RelationStrength.Medium;
            result = new RelationEditInput(sourceId ?? Guid.Empty, targetId, name.Text.Trim(),
                cat, str, noteBox.Text.Trim());
            dialog.DialogResult = true;
        }, CharacterUi.PrimaryButtonStyle());
        ok.IsDefault = true;
        ok.MinWidth = 96;
        ok.Margin = new Thickness(0, 0, 8, 0);
        Button cancel = CharacterUi.MakeButton(T("Char.Cancel"), () => dialog.Close(),
            CharacterUi.OutlineButtonStyle());
        cancel.IsCancel = true;
        cancel.MinWidth = 84;
        actions.Children.Add(ok);
        actions.Children.Add(cancel);
        panel.Children.Add(actions);

        dialog.Content = panel;
        dialog.Loaded += (_, _) =>
        {
            name.Focus();
            name.SelectAll();
        };
        dialog.ShowDialog();
        return result;
    }

    private static void Show(TextBlock error, string message)
    {
        error.Text = message;
        error.Visibility = Visibility.Visible;
    }

    private static FrameworkElement Labeled(string label, UIElement editor)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        stack.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            Margin = new Thickness(0, 0, 0, 3)
        });
        stack.Children.Add(editor);
        return stack;
    }
}

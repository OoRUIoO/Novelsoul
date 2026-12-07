using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Novelsoul;

public sealed partial class KnowledgeBaseWindow
{
    private Guid? cardBeforeManage;
    private Button? manageBack;

    private Grid BuildManageView()
    {
        var grid = new Grid { Background = Wash };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Border
        {
            Background = Paper,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(18, 10, 18, 10)
        };
        var head = new StackPanel();
        var backRow = new StackPanel { Orientation = Orientation.Horizontal };
        manageBack = MakeButton(T("K.ManageBack"), () => SetStructureMode(false), FlatButtonStyle());
        manageBack.Padding = new Thickness(0, 2, 0, 2);
        manageBack.Foreground = AccentText;
        manageBack.FontSize = 12;
        backRow.Children.Add(manageBack);
        head.Children.Add(backRow);
        manageHeading = new TextBlock
        {
            Text = T("K.ManageHeading"),
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            Margin = new Thickness(0, 2, 0, 0)
        };
        manageIntro = new TextBlock
        {
            Text = T("K.ManageIntro"),
            FontSize = 11.5,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0)
        };
        head.Children.Add(manageHeading);
        head.Children.Add(manageIntro);
        header.Child = head;
        grid.Children.Add(header);

        var body = new Grid { Margin = new Thickness(12) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(BuildTypeColumn());
        body.Children.Add(BuildFieldColumn());
        // Keep the legacy card-pane fields initialized for compatibility, but management is
        // intentionally about types and fields; cards stay in the reading and edit surfaces.
        _ = BuildCardPane();
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        return grid;
    }

    private UIElement BuildTypeColumn()
    {
        var stack = new StackPanel();
        var header = SectionHeader(T("K.Types"), out var buttons);
        newType = SmallButton("＋", T("K.NewType"), () => { SetStructureMode(true); AddType(); });
        deleteType = SmallButton("−", T("K.DeleteType"), DeleteType);
        typeUp = SmallButton("↑", T("K.TypeUpTip"), () => MoveType(-1));
        typeDown = SmallButton("↓", T("K.TypeDownTip"), () => MoveType(1));
        buttons.Children.Add(newType);
        buttons.Children.Add(typeUp);
        buttons.Children.Add(typeDown);
        buttons.Children.Add(deleteType);
        stack.Children.Add(header);

        typeList = new ListBox { Height = 132, DisplayMemberPath = nameof(KbType.Name), BorderBrush = Line };
        AutomationProperties.SetName(typeList, T("K.Types"));
        typeList.SelectionChanged += (_, _) => SelectType(typeList.SelectedItem as KbType);
        stack.Children.Add(typeList);

        typeDetails = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        typeDetails.Children.Add(Caption(T("K.TypeName")));
        typeName = Input(T("K.TypeName"));
        typeName.TextChanged += (_, _) =>
        {
            if (loading || selectedType == null) return;
            if (selectedType.Name == typeName.Text) return;
            selectedType.Name = typeName.Text;
            typeList.Items.Refresh();
            MarkChanged();
            UpdateSummary();
            RefreshTree();
        };
        typeDetails.Children.Add(typeName);
        typeDetails.Children.Add(Caption(T("K.TypeDescription")));
        typeDescription = Input(T("K.TypeDescription"), 54, multiline: true);
        typeDescription.TextChanged += (_, _) =>
        {
            if (loading || selectedType == null) return;
            if (selectedType.Description == typeDescription.Text) return;
            selectedType.Description = typeDescription.Text;
            MarkChanged();
        };
        typeDetails.Children.Add(typeDescription);
        stack.Children.Add(typeDetails);

        var fieldHeader = SectionHeader(T("K.Fields"), out var fieldButtons);
        fieldHeader.Margin = new Thickness(0, 12, 0, 6);
        newField = SmallButton("＋", T("K.NewField"), AddField);
        deleteField = SmallButton("−", T("K.DeleteField"), DeleteField);
        fieldUp = SmallButton("↑", T("K.FieldUpAutomation"), () => MoveField(-1));
        fieldDown = SmallButton("↓", T("K.FieldDownAutomation"), () => MoveField(1));
        fieldButtons.Children.Add(newField);
        fieldButtons.Children.Add(fieldUp);
        fieldButtons.Children.Add(fieldDown);
        fieldButtons.Children.Add(deleteField);
        stack.Children.Add(fieldHeader);

        fieldList = new ListBox { DisplayMemberPath = nameof(KbField.Name), BorderBrush = Line };
        AutomationProperties.SetName(fieldList, T("K.Fields"));
        fieldList.SelectionChanged += (_, _) => SelectField(fieldList.SelectedItem as KbField);
        stack.Children.Add(fieldList);
        return Pane(stack);
    }

    private UIElement BuildFieldColumn()
    {
        fieldPane = new Border();
        var stack = new StackPanel();
        stack.Children.Add(Caption(T("K.FieldName")));
        fieldName = Input(T("K.FieldName"));
        fieldName.TextChanged += (_, _) =>
        {
            if (loading || selectedField == null) return;
            if (selectedField.Name == fieldName.Text) return;
            selectedField.Name = fieldName.Text;
            fieldList.Items.Refresh();
            MarkChanged();
        };
        stack.Children.Add(fieldName);

        stack.Children.Add(Caption(T("K.FieldKind")));
        fieldKind = new ComboBox { FontSize = 13, Height = 30 };
        AutomationProperties.SetName(fieldKind, T("K.FieldKind"));
        foreach (KbFieldKind kind in Enum.GetValues<KbFieldKind>())
            kindChoices.Add(new KindChoice(kind));
        fieldKind.ItemsSource = kindChoices;
        fieldKind.SelectionChanged += (_, _) => FieldKindChanged();
        stack.Children.Add(fieldKind);

        fieldRequired = new CheckBox { Content = T("K.Required"), FontSize = 12.5, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetName(fieldRequired, T("K.RequiredAutomation"));
        fieldRequired.Checked += (_, _) => SetRequired(true);
        fieldRequired.Unchecked += (_, _) => SetRequired(false);
        stack.Children.Add(fieldRequired);

        stack.Children.Add(Caption(T("K.FieldDescription")));
        fieldDescription = Input(T("K.FieldDescription"), 54, multiline: true);
        fieldDescription.TextChanged += (_, _) =>
        {
            if (loading || selectedField == null) return;
            if (selectedField.Description == fieldDescription.Text) return;
            selectedField.Description = fieldDescription.Text;
            MarkChanged();
        };
        stack.Children.Add(fieldDescription);

        numberPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        numberPanel.Children.Add(Caption(T("K.Unit")));
        fieldUnit = Input(T("K.Unit"));
        fieldUnit.TextChanged += (_, _) =>
        {
            if (loading || selectedField == null) return;
            if (selectedField.Unit == fieldUnit.Text) return;
            selectedField.Unit = fieldUnit.Text;
            if (numberUnitText != null) numberUnitText.Text = T("K.UnitDisplay", fieldUnit.Text);
            MarkChanged();
        };
        numberPanel.Children.Add(fieldUnit);
        numberUnitText = new TextBlock { FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
        numberPanel.Children.Add(numberUnitText);
        var minMax = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        minMax.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        minMax.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        minMax.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var minStack = new StackPanel();
        minStack.Children.Add(Caption(T("K.Min")));
        fieldMin = Input(T("K.Min"));
        fieldMin.TextChanged += (_, _) => NumberConfigChanged(fieldMin, (field, value) => field.Min = value);
        minStack.Children.Add(fieldMin);
        minMax.Children.Add(minStack);
        var maxStack = new StackPanel();
        maxStack.Children.Add(Caption(T("K.Max")));
        fieldMax = Input(T("K.Max"));
        fieldMax.TextChanged += (_, _) => NumberConfigChanged(fieldMax, (field, value) => field.Max = value);
        maxStack.Children.Add(fieldMax);
        Grid.SetColumn(maxStack, 2);
        minMax.Children.Add(maxStack);
        numberPanel.Children.Add(minMax);
        var decimalsStack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        decimalsStack.Children.Add(Caption(T("K.Decimals")));
        fieldDecimals = Input(T("K.Decimals"));
        fieldDecimals.TextChanged += (_, _) => NumberConfigChanged(fieldDecimals, (field, value) =>
            field.Decimals = value is { } number ? (int)number : null);
        decimalsStack.Children.Add(fieldDecimals);
        numberPanel.Children.Add(decimalsStack);
        stack.Children.Add(numberPanel);

        choicePanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        choicePanel.Children.Add(Caption(T("K.Options")));
        optionList = new ListBox { Height = 96, DisplayMemberPath = nameof(KbOption.Label), BorderBrush = Line };
        AutomationProperties.SetName(optionList, T("K.Options"));
        choicePanel.Children.Add(optionList);
        var optionButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
        addOption = SmallButton("＋", T("K.AddOption"), AddOption);
        renameOption = SmallButton("✎", T("K.RenameOption"), RenameOption);
        deleteOption = SmallButton("−", T("K.DeleteOption"), DeleteOption);
        optionButtons.Children.Add(addOption);
        optionButtons.Children.Add(renameOption);
        optionButtons.Children.Add(deleteOption);
        choicePanel.Children.Add(optionButtons);
        optionName = Input(T("K.Option1"));
        optionName.Margin = new Thickness(0, 5, 0, 0);
        choicePanel.Children.Add(optionName);
        stack.Children.Add(choicePanel);

        referencePanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        referencePanel.Children.Add(Caption(T("K.ReferenceOneType")));
        targetType = new ComboBox { FontSize = 13, Height = 30, DisplayMemberPath = nameof(KbType.Name) };
        AutomationProperties.SetName(targetType, T("K.ReferenceTargetAutomation"));
        targetType.SelectionChanged += (_, _) => ReferenceConfigChanged(false);
        referencePanel.Children.Add(targetType);
        fieldMultiple = new CheckBox { Content = T("K.AllowMultiple"), FontSize = 12.5, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetName(fieldMultiple, T("K.MultipleAutomation"));
        fieldMultiple.Checked += (_, _) => ReferenceConfigChanged(true);
        fieldMultiple.Unchecked += (_, _) => ReferenceConfigChanged(true);
        referencePanel.Children.Add(fieldMultiple);
        referenceHint = new TextBlock { FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        referencePanel.Children.Add(referenceHint);
        stack.Children.Add(referencePanel);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = stack, Padding = new Thickness(2, 2, 8, 2) };
        ((Border)fieldPane).Child = scroll;
        ((Border)fieldPane).Background = Paper;
        ((Border)fieldPane).BorderBrush = Line;
        ((Border)fieldPane).BorderThickness = new Thickness(1);
        ((Border)fieldPane).CornerRadius = new CornerRadius(6);
        ((Border)fieldPane).Padding = new Thickness(10);
        Grid.SetColumn((Border)fieldPane, 1);
        ((Border)fieldPane).MaxWidth = 680;
        ((Border)fieldPane).HorizontalAlignment = HorizontalAlignment.Stretch;
        return (Border)fieldPane;
    }

    private UIElement BuildCardPane()
    {
        // The card column is kept for compatibility with the previous management surface but the
        // article cards themselves are edited in the reading/edit views.
        cardListPane = new Border { Visibility = Visibility.Collapsed };
        cardList = new ListBox { DisplayMemberPath = nameof(KbCard.Title), Height = 1, Visibility = Visibility.Collapsed };
        cardHeading = new TextBlock { Text = T("K.Cards"), FontSize = 13, FontWeight = FontWeights.SemiBold };
        cardEmpty = new TextBlock { Text = T("K.CardEmptyNone"), FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
        newCard = MakeButton(T("K.NewCard"), () => StartNewCard(selectedType ?? draft.Types.FirstOrDefault()!),
            OutlineButtonStyle());
        newCard.Visibility = Visibility.Collapsed;
        cardForm = new StackPanel { Visibility = Visibility.Collapsed };

        var info = new StackPanel();
        info.Children.Add(new TextBlock
        {
            Text = T("K.ManageNoField"),
            FontSize = 12,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap
        });
        info.Children.Add(cardHeading);
        info.Children.Add(cardEmpty);
        info.Children.Add(cardList);
        info.Children.Add(newCard);
        info.Children.Add(cardForm);

        cardPane = Pane(info);
        Grid.SetColumn(cardPane, 2);
        return cardPane;
    }

    private void UpdateManageChrome()
    {
        if (manageHeading != null) manageHeading.Text = T("K.ManageHeading");
        if (manageIntro != null) manageIntro.Text = T("K.ManageIntro");
        if (manageBack != null) manageBack.Content = T("K.ManageBack");
        if (newType != null) newType.ToolTip = T("K.NewType");
        if (deleteType != null) deleteType.ToolTip = T("K.DeleteType");
        if (typeUp != null) typeUp.ToolTip = T("K.TypeUpTip");
        if (typeDown != null) typeDown.ToolTip = T("K.TypeDownTip");
        if (newField != null) newField.ToolTip = T("K.NewField");
        if (deleteField != null) deleteField.ToolTip = T("K.DeleteField");
        if (fieldUp != null) fieldUp.ToolTip = T("K.FieldUpAutomation");
        if (fieldDown != null) fieldDown.ToolTip = T("K.FieldDownAutomation");
        if (addOption != null) addOption.ToolTip = T("K.AddOption");
        if (renameOption != null) renameOption.ToolTip = T("K.RenameOption");
        if (deleteOption != null) deleteOption.ToolTip = T("K.DeleteOption");
        if (cardEmpty != null) cardEmpty.Text = T("K.CardEmptyNone");
        if (cardHeading != null) cardHeading.Text = T("K.Cards");
        if (saveButton != null) saveButton.Content = changed ? T("K.SaveAllDirty") : T("K.Save");
    }

    private static Button SmallButton(string glyph, string tip, Action action)
    {
        var button = MakeButton(glyph, action, FlatButtonStyle());
        button.Padding = new Thickness(5, 1, 5, 1);
        button.FontSize = 12;
        button.ToolTip = tip;
        AutomationProperties.SetName(button, tip);
        button.Margin = new Thickness(1, 0, 0, 0);
        return button;
    }

    internal void SetStructureMode(bool on)
    {
        if (on == structureMode)
        {
            if (on) UpdateManageChrome();
            return;
        }
        if (on)
        {
            CollectEditForm();
            cardBeforeManage = selectedCard?.Id;
            graphMode = false;
            structureMode = true;
            editing = false;
            ShowManageChrome();
            RebuildTypes(selectedType ?? draft.Types.FirstOrDefault());
            UpdateManageChrome();
            UpdateStatus(T("K.StatusManage"));
        }
        else
        {
            structureMode = false;
            KbCard? restore = cardBeforeManage is Guid id ? draft.FindCard(id) : null;
            if (restore != null)
            {
                selectedCard = restore;
                selectedType = draft.FindType(restore.TypeId);
                if (selectedType != null) expandedTypes.Add(selectedType.Id);
            }
            else if (selectedCard != null)
            {
                selectedCard = null;
            }
            editing = false;
            ShowBrowseChrome();
            RenderCurrentView();
            RefreshTree();
            UpdateStatus(T("K.StatusBrowse"));
        }
        cardBeforeManage = on ? cardBeforeManage : null;
        ApplyChrome();
        UpdateSummary();
    }

    // ---------------------------------------------------------------- types

    private void RebuildTypes(KbType? select)
    {
        loading = true;
        typeList.ItemsSource = null;
        typeList.ItemsSource = draft.Types;
        if (select != null) typeList.SelectedItem = select;
        else if (draft.Types.Count > 0) typeList.SelectedIndex = 0;
        loading = false;
        if (typeList.SelectedItem is KbType type) SelectType(type);
        else ClearTypeDetails();
        UpdateTypeButtons();
        UpdateSaveState();
    }

    private void ClearTypeDetails()
    {
        loading = true;
        selectedType = null;
        selectedField = null;
        typeName.Text = string.Empty;
        typeDescription.Text = string.Empty;
        fieldList.ItemsSource = null;
        fieldPane?.IsEnabled = false;
        loading = false;
        UpdateFieldButtons();
    }

    private void SelectType(KbType? type)
    {
        if (type == null) return;
        loading = true;
        selectedType = type;
        selectedField = null;
        typeName.Text = type.Name;
        typeDescription.Text = type.Description;
        fieldList.ItemsSource = null;
        fieldList.ItemsSource = type.Fields;
        fieldList.SelectedIndex = type.Fields.Count > 0 ? 0 : -1;
        loading = false;
        fieldPane?.IsEnabled = true;
        if (fieldList.SelectedItem is KbField field) SelectField(field);
        else ClearFieldDetails();
        UpdateTypeButtons();
        UpdateFieldButtons();
        UpdateSaveState();
    }

    private void AddType()
    {
        var type = new KbType { Name = UniqueTypeName(T("K.DefaultTypeName")) };
        draft.Types.Add(type);
        changed = true;
        expandedTypes.Add(type.Id);
        RebuildTypes(type);
        RefreshTree();
        UpdateSummary();
        UpdateStatus(T("K.TypeCreated"));
    }

    private void DeleteType()
    {
        if (selectedType == null) return;
        string? blocked = KnowledgeRules.TypeDeleteBlock(draft, selectedType);
        if (blocked != null)
        {
            UpdateStatus(blocked);
            return;
        }
        draft.Types.Remove(selectedType);
        selectedType = null;
        changed = true;
        RebuildTypes(draft.Types.FirstOrDefault());
        RefreshTree();
        UpdateSummary();
        UpdateStatus(T("K.TypeDeletedEmpty"));
    }

    private void MoveType(int direction)
    {
        if (selectedType == null) return;
        int index = draft.Types.IndexOf(selectedType);
        int target = index + direction;
        if (index < 0 || target < 0 || target >= draft.Types.Count) return;
        (draft.Types[index], draft.Types[target]) = (draft.Types[target], draft.Types[index]);
        changed = true;
        RebuildTypes(selectedType);
        RefreshTree();
        UpdateStatus(T("K.TypeMoved"));
    }

    private void UpdateTypeButtons()
    {
        if (deleteType == null) return;
        bool has = selectedType != null;
        deleteType.IsEnabled = has;
        typeUp.IsEnabled = has && draft.Types.IndexOf(selectedType!) > 0;
        typeDown.IsEnabled = has && draft.Types.IndexOf(selectedType!) < draft.Types.Count - 1;
        newField.IsEnabled = has;
    }

    // ---------------------------------------------------------------- fields

    private void ClearFieldDetails()
    {
        loading = true;
        selectedField = null;
        fieldName.Text = string.Empty;
        fieldDescription.Text = string.Empty;
        fieldRequired.IsChecked = false;
        fieldKind.SelectedIndex = -1;
        numberPanel.Visibility = Visibility.Collapsed;
        choicePanel.Visibility = Visibility.Collapsed;
        referencePanel.Visibility = Visibility.Collapsed;
        loading = false;
        UpdateFieldButtons();
    }

    private void SelectField(KbField? field)
    {
        if (field == null) { ClearFieldDetails(); return; }
        loading = true;
        selectedField = field;
        fieldName.Text = field.Name;
        fieldDescription.Text = field.Description;
        fieldRequired.IsChecked = field.Required;
        fieldKind.SelectedItem = kindChoices.FirstOrDefault(choice => choice.Kind == field.Kind);
        numberPanel.Visibility = field.Kind == KbFieldKind.Number ? Visibility.Visible : Visibility.Collapsed;
        choicePanel.Visibility = field.Kind == KbFieldKind.Choice ? Visibility.Visible : Visibility.Collapsed;
        referencePanel.Visibility = field.Kind == KbFieldKind.Reference ? Visibility.Visible : Visibility.Collapsed;
        fieldUnit.Text = field.Unit;
        fieldMin.Text = field.Min?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        fieldMax.Text = field.Max?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        fieldDecimals.Text = field.Decimals?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        numberUnitText.Text = T("K.UnitDisplay", field.Unit);
        fieldMultiple.IsChecked = field.Multiple;
        loading = false;
        RebuildOptions();
        RebuildTargets();
        UpdateReferenceHint();
        UpdateFieldButtons();
        UpdateOptionButtons();
        UpdateSaveState();
    }

    private void AddField()
    {
        if (selectedType == null) return;
        var field = new KbField
        {
            Name = UniqueFieldName(selectedType, T("K.DefaultFieldName")),
            Kind = KbFieldKind.SingleLine
        };
        selectedType.Fields.Add(field);
        changed = true;
        fieldList.ItemsSource = null;
        fieldList.ItemsSource = selectedType.Fields;
        fieldList.SelectedItem = field;
        UpdateSummary();
        UpdateStatus(T("K.FieldCreated"));
        UpdateFieldButtons();
    }

    private void DeleteField()
    {
        if (selectedType == null || selectedField == null) return;
        string? blocked = KnowledgeRules.FieldDeleteBlock(draft, selectedType, selectedField);
        if (blocked != null)
        {
            UpdateStatus(blocked);
            return;
        }
        selectedType.Fields.Remove(selectedField);
        selectedField = null;
        changed = true;
        fieldList.ItemsSource = null;
        fieldList.ItemsSource = selectedType.Fields;
        if (selectedType.Fields.Count > 0) fieldList.SelectedIndex = 0;
        else ClearFieldDetails();
        UpdateSummary();
        UpdateStatus(T("K.FieldDeleted"));
    }

    private void MoveField(int direction)
    {
        if (selectedType == null || selectedField == null) return;
        int index = selectedType.Fields.IndexOf(selectedField);
        int target = index + direction;
        if (index < 0 || target < 0 || target >= selectedType.Fields.Count) return;
        (selectedType.Fields[index], selectedType.Fields[target]) = (selectedType.Fields[target], selectedType.Fields[index]);
        changed = true;
        fieldList.ItemsSource = null;
        fieldList.ItemsSource = selectedType.Fields;
        fieldList.SelectedItem = selectedField;
        UpdateSummary();
        UpdateStatus(T("K.FieldMoved"));
    }

    private void UpdateFieldButtons()
    {
        bool has = selectedField != null;
        deleteField.IsEnabled = has;
        fieldUp.IsEnabled = has && selectedType != null && selectedType.Fields.IndexOf(selectedField!) > 0;
        fieldDown.IsEnabled = has && selectedType != null &&
                              selectedType.Fields.IndexOf(selectedField!) < selectedType.Fields.Count - 1;
        newField.IsEnabled = selectedType != null;
    }

    private void SetRequired(bool value)
    {
        if (loading || selectedField == null) return;
        if (selectedField.Required == value) return;
        selectedField.Required = value;
        MarkChanged();
    }

    private void FieldKindChanged()
    {
        if (loading || selectedField == null || fieldKind.SelectedItem is not KindChoice choice) return;
        KbFieldKind previous = selectedField.Kind;
        if (previous == choice.Kind) return;
        string? blocked = selectedType == null ? null : KnowledgeRules.KindChangeBlock(draft, selectedType, selectedField, choice.Kind);
        if (blocked != null)
        {
            loading = true;
            fieldKind.SelectedItem = kindChoices.FirstOrDefault(item => item.Kind == previous);
            loading = false;
            UpdateStatus(blocked);
            return;
        }
        selectedField.Kind = choice.Kind;
        if (choice.Kind == KbFieldKind.Choice && selectedField.Options.Count == 0)
        {
            selectedField.Options.Add(new KbOption { Label = T("K.Option1") });
            selectedField.Options.Add(new KbOption { Label = T("K.Option2") });
        }
        if (choice.Kind == KbFieldKind.Number && selectedField.Decimals == null) selectedField.Decimals = 2;
        if (choice.Kind == KbFieldKind.Reference)
        {
            selectedField.TargetTypeId ??= draft.Types.FirstOrDefault(type => type.Id != selectedType?.Id)?.Id;
            selectedField.Multiple = false;
        }
        numberPanel.Visibility = choice.Kind == KbFieldKind.Number ? Visibility.Visible : Visibility.Collapsed;
        choicePanel.Visibility = choice.Kind == KbFieldKind.Choice ? Visibility.Visible : Visibility.Collapsed;
        referencePanel.Visibility = choice.Kind == KbFieldKind.Reference ? Visibility.Visible : Visibility.Collapsed;
        changed = true;
        RebuildOptions();
        RebuildTargets();
        UpdateStatus(T("K.FieldKindChanged"));
        MarkChanged();
    }

    private void NumberConfigChanged(TextBox box, Action<KbField, decimal?> apply)
    {
        if (loading || selectedField == null) return;
        decimal? value = KnowledgeRules.TryParseNumber(box.Text, out decimal parsed) ? parsed : null;
        apply(selectedField, value);
        MarkChanged();
    }

    private void ReferenceConfigChanged(bool multipleChanged)
    {
        if (loading || selectedField == null) return;
        if (multipleChanged)
        {
            selectedField.Multiple = fieldMultiple.IsChecked == true;
            changed = true;
            UpdateReferenceHint();
            MarkChanged();
            return;
        }
        if (targetType.SelectedItem is not KbType selected || selectedField.TargetTypeId == selected.Id) return;
        string? blocked = KnowledgeRules.ReferenceTargetChangeBlock(draft, selectedField, selected.Id, selectedField.Multiple);
        if (blocked != null)
        {
            loading = true;
            targetType.SelectedItem = draft.Types.FirstOrDefault(type => type.Id == selectedField.TargetTypeId);
            loading = false;
            UpdateStatus(blocked);
            return;
        }
        selectedField.TargetTypeId = selected.Id;
        UpdateReferenceHint();
        MarkChanged();
        UpdateStatus(T("K.ReferenceUpdated"));
    }

    private void RebuildTargets()
    {
        if (targetType == null) return;
        loading = true;
        targetType.ItemsSource = null;
        targetType.ItemsSource = draft.Types;
        if (selectedField?.TargetTypeId is Guid id)
            targetType.SelectedItem = draft.Types.FirstOrDefault(type => type.Id == id);
        else if (selectedField != null)
            targetType.SelectedItem = draft.Types.FirstOrDefault(type => type.Id != selectedType?.Id);
        loading = false;
    }

    private void UpdateReferenceHint()
    {
        if (referenceHint == null || selectedField == null) return;
        referenceHint.Text = selectedField.Multiple ? T("K.ReferenceHintMultiple") : T("K.ReferenceHintSingle");
    }

    // ---------------------------------------------------------------- options

    private void RebuildOptions()
    {
        if (optionList == null) return;
        loading = true;
        optionList.ItemsSource = null;
        optionList.ItemsSource = selectedField?.Options;
        optionList.SelectedIndex = selectedField?.Options.Count > 0 ? 0 : -1;
        optionName.Text = string.Empty;
        loading = false;
        UpdateOptionButtons();
    }

    private void AddOption()
    {
        if (selectedField == null) return;
        string label = optionName.Text.Trim();
        if (label.Length == 0) { UpdateStatus(T("K.OptionNameRequired")); return; }
        if (selectedField.Options.Any(option => option.Label == label)) { UpdateStatus(T("K.OptionExists")); return; }
        var option = new KbOption { Label = label };
        selectedField.Options.Add(option);
        changed = true;
        optionList.ItemsSource = null;
        optionList.ItemsSource = selectedField.Options;
        optionList.SelectedItem = option;
        UpdateStatus(T("K.OptionAdded"));
        MarkChanged();
    }

    private void RenameOption()
    {
        if (selectedField == null || optionList.SelectedItem is not KbOption option) { UpdateStatus(T("K.OptionEmpty")); return; }
        string label = optionName.Text.Trim();
        if (label.Length == 0) { UpdateStatus(T("K.OptionNameRequired")); return; }
        if (selectedField.Options.Any(item => item.Id != option.Id && item.Label == label)) { UpdateStatus(T("K.OptionExists")); return; }
        option.Label = label;
        optionList.Items.Refresh();
        UpdateStatus(T("K.OptionRenamed"));
        MarkChanged();
    }

    private void DeleteOption()
    {
        if (selectedField == null || optionList.SelectedItem is not KbOption option) { UpdateStatus(T("K.OptionEmpty")); return; }
        string? blocked = KnowledgeRules.OptionDeleteBlock(draft, selectedField, option);
        if (blocked != null) { UpdateStatus(blocked); return; }
        selectedField.Options.Remove(option);
        changed = true;
        optionList.ItemsSource = null;
        optionList.ItemsSource = selectedField.Options;
        UpdateStatus(T("K.OptionDeleted"));
        SelectField(selectedField);
        MarkChanged();
    }

    private void UpdateOptionButtons()
    {
        bool has = selectedField?.Kind == KbFieldKind.Choice;
        addOption.IsEnabled = has;
        renameOption.IsEnabled = has && optionList?.SelectedItem != null;
        deleteOption.IsEnabled = has && optionList?.SelectedItem != null;
    }

    // ---------------------------------------------------------------- sources (edit view)

    private void BuildSourcesEditor(KbCard card)
    {
        sources = new Expander
        {
            Margin = new Thickness(0, 22, 0, 0),
            IsExpanded = card.Sources.Count > 0,
            Header = T("K.SourceHeader", card.Sources.Count)
        };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = T("K.SourceNone"),
            FontSize = 11.5,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap
        });
        sourceCombo = new ComboBox { FontSize = 12.5, Height = 30, Margin = new Thickness(0, 6, 0, 0) };
        AutomationProperties.SetName(sourceCombo, T("K.SourceHeader", card.Sources.Count));
        panel.Children.Add(sourceCombo);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
        addSource = MakeButton(T("K.AddSource"), () => AddSourceTo(card), FlatButtonStyle());
        addSource.Padding = new Thickness(6, 3, 6, 3);
        addSource.FontSize = 11.5;
        removeSource = MakeButton(T("K.RemoveSource"), () => RemoveSourceFrom(card), FlatButtonStyle());
        removeSource.Padding = new Thickness(6, 3, 6, 3);
        removeSource.FontSize = 11.5;
        buttons.Children.Add(addSource);
        buttons.Children.Add(removeSource);
        panel.Children.Add(buttons);
        sourceList = new ListBox
        {
            Height = 80,
            ItemsSource = card.Sources,
            DisplayMemberPath = nameof(KbSource.Display),
            BorderBrush = Line,
            Margin = new Thickness(0, 6, 0, 0)
        };
        AutomationProperties.SetName(sourceList, T("K.SourceHeader", card.Sources.Count));
        panel.Children.Add(sourceList);
        sourceHint = new TextBlock { FontSize = 10.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
        panel.Children.Add(sourceHint);
        sources.Content = panel;
        RebuildSourceChoices(card);
        UpdateSourceButtons(card);
    }

    private void RebuildSourceChoices(KbCard card)
    {
        if (sourceCombo == null) return;
        sourceCombo.ItemsSource = null;
        sourceCombo.ItemsSource = book.Entries
            .Where(entry => card.Sources.All(source => source.EntryId != entry.Id))
            .Select(entry => new SourceChoice(entry, entry.ToString()))
            .ToList();
        if (sourceCombo.Items.Count > 0) sourceCombo.SelectedIndex = 0;
    }

    private void AddSourceTo(KbCard card)
    {
        if (sourceCombo?.SelectedItem is not SourceChoice choice) return;
        if (card.Sources.Any(source => source.EntryId == choice.Entry.Id))
        {
            UpdateStatus(T("K.SourceDuplicate"));
            return;
        }
        card.Sources.Add(new KbSource
        {
            EntryId = choice.Entry.Id,
            Kind = choice.Entry.Kind,
            Title = choice.Entry.Title,
            Text = choice.Entry.Text
        });
        changed = true;
        if (sourceList != null)
        {
            sourceList.ItemsSource = null;
            sourceList.ItemsSource = card.Sources;
        }
        if (sources != null) sources.Header = T("K.SourceHeader", card.Sources.Count);
        RebuildSourceChoices(card);
        UpdateSourceButtons(card);
        UpdateStatus(T("K.SourceAdded"));
        MarkChanged();
    }

    private void RemoveSourceFrom(KbCard card)
    {
        if (sourceList?.SelectedItem is not KbSource source) return;
        card.Sources.Remove(source);
        changed = true;
        sourceList.ItemsSource = null;
        sourceList.ItemsSource = card.Sources;
        if (sources != null) sources.Header = T("K.SourceHeader", card.Sources.Count);
        RebuildSourceChoices(card);
        UpdateSourceButtons(card);
        UpdateStatus(T("K.SourceRemoved"));
        MarkChanged();
    }

    private void UpdateSourceButtons(KbCard card)
    {
        if (removeSource != null) removeSource.IsEnabled = card.Sources.Count > 0;
        if (addSource != null) addSource.IsEnabled = book.Entries.Any(entry => card.Sources.All(source => source.EntryId != entry.Id));
    }
}


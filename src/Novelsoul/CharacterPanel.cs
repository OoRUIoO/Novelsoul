using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Novelsoul;

/// <summary>
/// Shared visual language for the character surfaces. The knowledge-base window keeps its own
/// private copies of these helpers; this class is the character module's copy so the three new
/// files never depend on another window's private implementation.
/// </summary>
internal static class CharacterUi
{
    public static readonly Brush Ink = ColorBrush(0x20242B);
    public static readonly Brush Muted = ColorBrush(0x68727D);
    public static readonly Brush Accent = ColorBrush(0x315A42);
    public static readonly Brush AccentSoft = ColorBrush(0xE7EFE9);
    public static readonly Brush AccentText = ColorBrush(0x28553D);
    public static readonly Brush Paper = Brushes.White;
    public static readonly Brush Wash = ColorBrush(0xF6F7F9);
    public static readonly Brush NavWash = ColorBrush(0xFAFBFC);
    public static readonly Brush Line = ColorBrush(0xE5E7EB);
    public static readonly Brush Hover = ColorBrush(0xF0F2F4);
    public static readonly Brush Pressed = ColorBrush(0xE8EBEE);
    public static readonly Brush Danger = ColorBrush(0x9B2C2C);

    public static string T(string key, params object?[] args) => Localization.T(key, args);

    public static Brush ColorBrush(int rgb) => new SolidColorBrush(Color.FromRgb(
        (byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF)));

    public static Brush FromRgb((byte R, byte G, byte B) rgb) =>
        new SolidColorBrush(Color.FromRgb(rgb.R, rgb.G, rgb.B));

    public static Brush SoftTint((byte R, byte G, byte B) rgb) =>
        new SolidColorBrush(Color.FromArgb(30, rgb.R, rgb.G, rgb.B));

    public static Style FocusRing()
    {
        var style = new Style(typeof(Control));
        var template = new ControlTemplate(typeof(Control));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BorderBrushProperty, Accent);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        border.SetValue(Border.MarginProperty, new Thickness(-3));
        template.VisualTree = border;
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    public static Style FlatButtonStyle()
    {
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Left));
        style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
        style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, FocusRing()));
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "bg");
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        border.SetValue(Border.SnapsToDevicePixelsProperty, true);
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,
            new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Hover, "bg"));
        template.Triggers.Add(hover);
        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, Pressed, "bg"));
        template.Triggers.Add(pressed);
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    public static Style PrimaryButtonStyle()
    {
        var style = new Style(typeof(Button), FlatButtonStyle());
        style.Setters.Add(new Setter(Control.BackgroundProperty, Accent));
        style.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
        style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
        style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, FocusRing()));
        return style;
    }

    public static Style OutlineButtonStyle()
    {
        var style = new Style(typeof(Button), FlatButtonStyle());
        style.Setters.Add(new Setter(Control.BorderBrushProperty, Line));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
        style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, FocusRing()));
        return style;
    }

    public static Style RowButtonStyle()
    {
        var style = new Style(typeof(Button), FlatButtonStyle());
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 7, 8, 7)));
        return style;
    }

    public static Style IconButtonStyle()
    {
        var style = new Style(typeof(Button), FlatButtonStyle());
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
        style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        return style;
    }

    public static Button MakeButton(string label, Action action, Style? style = null)
    {
        var button = new Button { Content = label };
        button.Style = style ?? FlatButtonStyle();
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => action();
        return button;
    }

    public static Button SmallActionButton(string label, Action action, Brush? foreground = null)
    {
        Button button = MakeButton(label, action, IconButtonStyle());
        button.FontSize = 12;
        button.Padding = new Thickness(6, 3, 6, 3);
        button.MinWidth = 24;
        if (foreground != null) button.Foreground = foreground;
        return button;
    }

    public static TextBlock Caption(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = Muted,
        Margin = new Thickness(0, 0, 0, 4),
        TextWrapping = TextWrapping.Wrap
    };

    public static TextBox Input(string name, int height = 0, bool multiline = false)
    {
        var box = new TextBox
        {
            FontSize = 13,
            Padding = new Thickness(6, 4, 6, 4),
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            Background = Paper
        };
        if (height > 0) box.Height = height;
        if (multiline)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            box.VerticalContentAlignment = VerticalAlignment.Top;
        }
        AutomationProperties.SetName(box, name);
        return box;
    }

    public static Border Pane(UIElement child) => new()
    {
        Background = Paper,
        BorderBrush = Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(14, 12, 14, 12),
        Child = child
    };

    public static FrameworkElement SectionHeader(string title, out WrapPanel buttons)
    {
        var panel = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 8) };
        var label = new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(label, Dock.Left);
        panel.Children.Add(label);
        buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Right);
        panel.Children.Add(buttons);
        return panel;
    }

    public static Window CreateDialogWindow(Window? owner, string title, double width)
    {
        var dialog = new Window
        {
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Paper,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 13,
            UseLayoutRounding = true,
            ShowInTaskbar = false
        };
        if (owner is { IsVisible: true }) dialog.Owner = owner;
        return dialog;
    }

    /// <summary>
    /// Test seam: when set, the modal prompts return this value instead of showing a dialog. The
    /// window checks run without an interactive desktop, so they drive the same code path this way.
    /// </summary>
    public static Func<string, string?>? PromptOverride = null;

    /// <summary>Small modal name prompt; returns the trimmed name or null when cancelled.</summary>
    public static string? Prompt(Window? owner, string title, string label, string initial,
        string requiredMessage, string confirmLabel)
    {
        if (PromptOverride is { } hook) return hook(initial);
        string? result = null;
        Window dialog = CreateDialogWindow(owner, title, 380);
        var panel = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = Muted,
            Margin = new Thickness(0, 0, 0, 6)
        });
        TextBox input = Input(label);
        input.Text = initial;
        input.Margin = new Thickness(0, 0, 0, 4);
        panel.Children.Add(input);
        var error = new TextBlock
        {
            FontSize = 11.5,
            Foreground = Danger,
            Visibility = Visibility.Collapsed,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 4)
        };
        panel.Children.Add(error);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        Button ok = MakeButton(confirmLabel, () =>
        {
            if (string.IsNullOrWhiteSpace(input.Text))
            {
                error.Text = requiredMessage;
                error.Visibility = Visibility.Visible;
                input.Focus();
                return;
            }
            result = input.Text.Trim();
            dialog.DialogResult = true;
        }, PrimaryButtonStyle());
        ok.IsDefault = true;
        ok.MinWidth = 84;
        ok.Margin = new Thickness(0, 0, 8, 0);
        Button cancel = MakeButton(T("Char.Cancel"), () => dialog.Close(), OutlineButtonStyle());
        cancel.IsCancel = true;
        cancel.MinWidth = 84;
        actions.Children.Add(ok);
        actions.Children.Add(cancel);
        panel.Children.Add(actions);
        dialog.Content = panel;
        dialog.Loaded += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };
        dialog.ShowDialog();
        return result;
    }
}

/// <summary>
/// Right-rail character browser. Width-flexible (works at 260-300 px), keyboard reachable and free
/// of any window chrome: the host decides where it lives. The panel owns no draft of its own; a
/// new character is written into the book immediately and persisted through <see cref="SaveRequested"/>.
/// </summary>
public sealed class CharacterPanel : Grid
{
    private static string T(string key, params object?[] args) => CharacterUi.T(key, args);

    private Book? book;
    private readonly TextBlock titleText;
    private readonly TextBlock placeholderText;
    private readonly StackPanel emptyPanel;
    private readonly TextBlock emptyText;
    private readonly Button emptyAction;
    private readonly Button noMatchText;
    private readonly Border mappingBanner;
    private readonly TextBlock mappingText;
    private readonly Button mappingLink;
    private readonly TextBlock statusText;
    private readonly TextBlock countText;

    private string filter = "";
    private string? factionFilter;
    private string? tagFilter;
    private bool syncingFilters;
    private Guid? selectedId;
    private bool opening;
    private readonly DockPanel filterBar;
    private readonly Button clearFilterButton;

    /// <summary>
    /// Persists the book after the panel writes to it. Return null on success, or an error message;
    /// the host (WriterWindow) owns the store and the undo/rollback policy.
    /// </summary>
    public Func<string?>? SaveRequested { get; set; }

    /// <summary>Confirmation hook for destructive actions; returns true when the author agrees.</summary>
    public Func<string, bool>? ConfirmHook { get; set; }

    /// <summary>Opens the character form for a card id. Assigned by the host window.</summary>
    public Action<Guid>? OpenCharacter { get; set; }

    /// <summary>Opens the relationship graph focused on a card (Guid.Empty opens it unfocused).</summary>
    public Action<Guid>? OpenCharacterGraph { get; set; }

    /// <summary>Jumps to a recorded manuscript source for a character card.</summary>
    public Action<Guid, KbSource>? OpenSourceRequested { get; set; }

    /// <summary>Notifies host after creating, deleting, or remapping characters so CodexWindow stays in sync.</summary>
    public Action? CharactersChanged { get; set; }

    /// <summary>The book currently browsed, or null when no novel is selected.</summary>
    public Book? CurrentBook => book;

    /// <summary>
    /// The panel applies author actions to the book immediately and saves through
    /// <see cref="SaveRequested"/>, so it never holds unsaved UI-only edits.
    /// </summary>
    public bool HasUnsavedChanges => false;

    /// <summary>Character list rows. Items carry the card id in <see cref="FrameworkElement.Tag"/>.</summary>
    public ListBox CharacterList { get; }

    /// <summary>Title/alias/summary/faction/tag filter box.</summary>
    public TextBox CharacterSearch { get; }

    /// <summary>Quick faction filter dropdown.</summary>
    public ComboBox FactionFilterBox { get; }

    /// <summary>Quick tag filter dropdown.</summary>
    public ComboBox TagFilterBox { get; }

    public string? SelectedFactionFilter => factionFilter;
    public string? SelectedTagFilter => tagFilter;

    public void ClearFilters()
    {
        syncingFilters = true;
        try
        {
            filter = "";
            CharacterSearch.Text = "";
            placeholderText.Visibility = Visibility.Visible;
            factionFilter = null;
            tagFilter = null;
            if (FactionFilterBox.Items.Count > 0) FactionFilterBox.SelectedIndex = 0;
            if (TagFilterBox.Items.Count > 0) TagFilterBox.SelectedIndex = 0;
        }
        finally { syncingFilters = false; }
        RefreshList();
    }

    /// <summary>Creates a character (asks for a name, then opens the form).</summary>
    public Button NewCharacter { get; }

    /// <summary>Opens the character relationship graph.</summary>
    public Button GraphButton { get; }

    public Button OpenButton { get; }
    public Button DeleteButton { get; }
    public Button SourceJumpButton { get; }
    private readonly MenuItem openMenuItem = new();
    private readonly MenuItem deleteMenuItem = new();

    public CharacterPanel()
    {
        Background = CharacterUi.Paper;

        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 48 });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var heading = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 10) };
        titleText = new TextBlock
        {
            Text = T("Char.Tab"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = CharacterUi.Ink,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(titleText, Dock.Left);
        heading.Children.Add(titleText);
        countText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        DockPanel.SetDock(countText, Dock.Right);
        heading.Children.Add(countText);
        SetRow(heading, 0);
        Children.Add(heading);

        var searchFrame = new Border
        {
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            Background = CharacterUi.Paper,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(8, 3, 6, 3),
            Margin = new Thickness(0, 0, 0, 8)
        };
        var searchGrid = new Grid();
        CharacterSearch = new TextBox
        {
            FontSize = 12.5,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(CharacterSearch, T("Char.SearchAutomation"));
        placeholderText = new TextBlock
        {
            Text = T("Char.SearchHint"),
            FontSize = 12.5,
            Foreground = CharacterUi.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Margin = new Thickness(1, 0, 22, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        CharacterSearch.TextChanged += (_, _) =>
        {
            filter = CharacterSearch.Text.Trim();
            placeholderText.Visibility =
                CharacterSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshList();
        };
        searchGrid.Children.Add(CharacterSearch);
        searchGrid.Children.Add(placeholderText);
        Button clear = CharacterUi.SmallActionButton("×", () => CharacterSearch.Text = "", CharacterUi.Muted);
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        clear.VerticalAlignment = VerticalAlignment.Center;
        clear.Width = 20;
        clear.Height = 20;
        clear.Padding = new Thickness(0);
        clear.ToolTip = T("Char.SearchHint");
        searchGrid.Children.Add(clear);
        searchFrame.Child = searchGrid;
        SetRow(searchFrame, 1);
        Children.Add(searchFrame);

        filterBar = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
        clearFilterButton = CharacterUi.SmallActionButton("×", ClearFilters, CharacterUi.Muted);
        clearFilterButton.Width = 22;
        clearFilterButton.Height = 24;
        clearFilterButton.Padding = new Thickness(0);
        clearFilterButton.Margin = new Thickness(4, 0, 0, 0);
        clearFilterButton.ToolTip = T("Char.FilterClear");
        AutomationProperties.SetName(clearFilterButton, T("Char.FilterClear"));
        clearFilterButton.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(clearFilterButton, Dock.Right);
        filterBar.Children.Add(clearFilterButton);

        var filterGrid = new UniformGrid { Rows = 1, Columns = 2 };
        FactionFilterBox = new ComboBox
        {
            FontSize = 11.5,
            Height = 24,
            Margin = new Thickness(0, 0, 4, 0),
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            Padding = new Thickness(6, 2, 4, 2)
        };
        AutomationProperties.SetName(FactionFilterBox, T("Char.Faction"));
        FactionFilterBox.SelectionChanged += (_, _) =>
        {
            if (syncingFilters) return;
            factionFilter = (FactionFilterBox.SelectedItem as ComboBoxItem)?.Tag as string;
            RefreshList();
        };
        TagFilterBox = new ComboBox
        {
            FontSize = 11.5,
            Height = 24,
            Margin = new Thickness(0),
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            Padding = new Thickness(6, 2, 4, 2)
        };
        AutomationProperties.SetName(TagFilterBox, T("Char.Tags"));
        TagFilterBox.SelectionChanged += (_, _) =>
        {
            if (syncingFilters) return;
            tagFilter = (TagFilterBox.SelectedItem as ComboBoxItem)?.Tag as string;
            RefreshList();
        };
        filterGrid.Children.Add(FactionFilterBox);
        filterGrid.Children.Add(TagFilterBox);
        filterBar.Children.Add(filterGrid);
        SetRow(filterBar, 2);
        Children.Add(filterBar);

        NewCharacter = CharacterUi.MakeButton(T("Char.New"), CreateCharacter, CharacterUi.PrimaryButtonStyle());
        NewCharacter.HorizontalAlignment = HorizontalAlignment.Stretch;
        NewCharacter.HorizontalContentAlignment = HorizontalAlignment.Center;
        NewCharacter.Margin = new Thickness(0, 0, 0, 8);
        SetRow(NewCharacter, 3);
        Children.Add(NewCharacter);

        var mappingHost = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        mappingBanner = new Border
        {
            Background = CharacterUi.AccentSoft,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(9, 7, 9, 7)
        };
        var mappingPanel = new StackPanel();
        mappingText = new TextBlock
        {
            Text = T("Char.MappingNeeded"),
            FontSize = 11.5,
            Foreground = CharacterUi.AccentText,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 5)
        };
        mappingPanel.Children.Add(mappingText);
        mappingLink = CharacterUi.MakeButton(T("Char.MappingLink"), OpenMappingDialog, CharacterUi.FlatButtonStyle());
        mappingLink.FontSize = 11.5;
        mappingLink.Padding = new Thickness(0);
        mappingLink.Foreground = CharacterUi.AccentText;
        mappingLink.HorizontalContentAlignment = HorizontalAlignment.Left;
        mappingPanel.Children.Add(mappingLink);
        mappingBanner.Child = mappingPanel;
        mappingHost.Children.Add(mappingBanner);
        SetRow(mappingHost, 4);
        Children.Add(mappingHost);

        var listHost = new Grid();
        CharacterList = new ListBox
        {
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(CharacterList, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(CharacterList, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(CharacterList, T("K.GraphNodeList"));
        CharacterList.SelectionChanged += (_, _) =>
        {
            if (opening) return;
            if (CharacterList.SelectedItem is ListBoxItem { Tag: KbCard card })
            {
                selectedId = card.Id;
            }
            else selectedId = null;
            UpdateSelectionActions();
        };
        CharacterList.MouseDoubleClick += (_, _) => OpenSelected();
        CharacterList.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { OpenSelected(); e.Handled = true; }
            else if (e.Key == Key.Delete) { DeleteSelected(); e.Handled = true; }
        };
        openMenuItem.Click += (_, _) => OpenSelected();
        deleteMenuItem.Click += (_, _) => DeleteSelected();
        var listMenu = new ContextMenu();
        listMenu.Items.Add(openMenuItem);
        listMenu.Items.Add(deleteMenuItem);
        CharacterList.ContextMenu = listMenu;
        listHost.Children.Add(CharacterList);

        emptyPanel = new StackPanel
        {
            Margin = new Thickness(2, 12, 2, 8),
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed
        };
        emptyText = new TextBlock
        {
            Text = T("Char.Empty"),
            FontSize = 12,
            Foreground = CharacterUi.Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        emptyPanel.Children.Add(emptyText);
        emptyAction = CharacterUi.MakeButton(T("Char.EmptyAction"), CreateCharacter,
            CharacterUi.OutlineButtonStyle());
        emptyAction.HorizontalAlignment = HorizontalAlignment.Left;
        emptyPanel.Children.Add(emptyAction);
        listHost.Children.Add(emptyPanel);
        noMatchText = CharacterUi.MakeButton(T("Char.NoMatch"), ClearFilters,
            CharacterUi.FlatButtonStyle());
        noMatchText.HorizontalContentAlignment = HorizontalAlignment.Left;
        noMatchText.VerticalAlignment = VerticalAlignment.Top;
        noMatchText.Margin = new Thickness(0, 8, 0, 0);
        noMatchText.FontSize = 12;
        noMatchText.Foreground = CharacterUi.Muted;
        noMatchText.Visibility = Visibility.Collapsed;
        listHost.Children.Add(noMatchText);

        SetRow(listHost, 5);
        Children.Add(listHost);

        var footer = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        statusText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 6)
        };
        footer.Children.Add(statusText);
        var actions = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 6) };
        OpenButton = CharacterUi.MakeButton(T("Char.Open"), OpenSelected, CharacterUi.OutlineButtonStyle());
        OpenButton.Margin = new Thickness(0, 0, 4, 0);
        DeleteButton = CharacterUi.MakeButton(T("Char.Delete"), DeleteSelected, CharacterUi.OutlineButtonStyle());
        DeleteButton.Foreground = CharacterUi.Danger;
        actions.Children.Add(OpenButton);
        actions.Children.Add(DeleteButton);
        footer.Children.Add(actions);
        SetActionLabels();
        SourceJumpButton = CharacterUi.MakeButton(T("Char.JumpSource"), JumpToCharacterSource, CharacterUi.OutlineButtonStyle());
        SourceJumpButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        SourceJumpButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        SourceJumpButton.Margin = new Thickness(0, 0, 0, 6);
        SourceJumpButton.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(SourceJumpButton, T("Char.JumpSource"));
        footer.Children.Add(SourceJumpButton);
        GraphButton = CharacterUi.MakeButton(T("Char.Graph"), OpenGraph, CharacterUi.OutlineButtonStyle());
        GraphButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        GraphButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetName(GraphButton, T("Char.Graph"));
        footer.Children.Add(GraphButton);
        SetRow(footer, 6);
        Children.Add(footer);

        Localization.Changed += ApplyLanguage;
        Refresh();
    }

    /// <summary>Switches books (null clears the rail). Unsaved panel state does not exist.</summary>
    public void SetBook(Book? value)
    {
        if (ReferenceEquals(book, value)) return;
        book = value;
        selectedId = null;
        syncingFilters = true;
        try
        {
            filter = "";
            factionFilter = null;
            tagFilter = null;
            CharacterSearch.Text = "";
            placeholderText.Visibility = Visibility.Visible;
        }
        finally { syncingFilters = false; }
        SetStatus("", false);
        Refresh();
    }

    /// <summary>Re-reads the current book after external edits.</summary>
    public void ReloadFromBook()
    {
        Refresh();
    }

    /// <summary>The panel writes through immediately; nothing is buffered, so this always succeeds.</summary>
    public bool FlushNow() => true;

    /// <summary>Reapplies localisation after a language switch.</summary>
    public void ApplyLanguage()
    {
        titleText.Text = T("Char.Tab");
        placeholderText.Text = T("Char.SearchHint");
        CharacterSearch.SetValue(AutomationProperties.NameProperty, T("Char.SearchAutomation"));
        NewCharacter.Content = T("Char.New");
        AutomationProperties.SetName(NewCharacter, T("Char.New"));
        GraphButton.Content = T("Char.Graph");
        SetActionLabels();
        AutomationProperties.SetName(GraphButton, T("Char.Graph"));
        mappingText.Text = T("Char.MappingNeeded");
        mappingLink.Content = T("Char.MappingLink");
        emptyText.Text = T("Char.Empty");
        emptyAction.Content = T("Char.EmptyAction");
        noMatchText.Content = T("Char.NoMatch");
        AutomationProperties.SetName(CharacterList, T("K.GraphNodeList"));
        AutomationProperties.SetName(FactionFilterBox, T("Char.Faction"));
        AutomationProperties.SetName(TagFilterBox, T("Char.Tags"));
        clearFilterButton.ToolTip = T("Char.FilterClear");
        AutomationProperties.SetName(clearFilterButton, T("Char.FilterClear"));
        Refresh();
    }

    /// <summary>Selects a card when it is visible under the current filter.</summary>
    public void Select(Guid? cardId)
    {
        selectedId = cardId;
        SyncSelection();
    }

    /// <summary>Focuses the search box and selects its text.</summary>
    public void FocusSearch()
    {
        CharacterSearch.Focus();
        CharacterSearch.SelectAll();
    }

    private Book? ActiveBook => book;

    private void Refresh()
    {
        countText.Text = book == null ? "" : T("Char.Count", CharacterModel.Characters(book).Count);
        // The entry stays available after the first mapping so a renamed or wrongly mapped
        // category can be corrected without editing files by hand.
        mappingBanner.Visibility = book != null && (book.Knowledge?.Types.Count ?? 0) > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        mappingText.Visibility = CharacterModel.NeedsMapping(book?.Knowledge) ? Visibility.Visible : Visibility.Collapsed;
        RefreshFilterOptions();
        RefreshList();
    }

    private void RefreshFilterOptions()
    {
        List<string> factions = CharacterModel.AllFactions(book?.Knowledge);
        List<string> tags = CharacterModel.AllTags(book?.Knowledge);
        bool hasAnyUnassigned = book?.Knowledge != null &&
            CharacterModel.Characters(book.Knowledge).Any(card => CharacterModel.GetFaction(card).Length == 0);
        bool showFaction = factions.Count > 0;
        bool showTag = tags.Count > 0;

        syncingFilters = true;
        try
        {
            FactionFilterBox.Items.Clear();
            var allFactions = new ComboBoxItem { Content = T("Char.FilterFactionAll"), Tag = null };
            FactionFilterBox.Items.Add(allFactions);
            foreach (string faction in factions)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = CharacterUi.FromRgb(CharacterModel.FactionRgb(faction)),
                    Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                row.Children.Add(new TextBlock { Text = faction, TextTrimming = TextTrimming.CharacterEllipsis });
                FactionFilterBox.Items.Add(new ComboBoxItem { Content = row, Tag = faction });
            }
            if (showFaction && hasAnyUnassigned)
            {
                FactionFilterBox.Items.Add(new ComboBoxItem
                {
                    Content = T("Char.FactionUnassigned"),
                    Tag = CharacterModel.UnassignedFactionSentinel
                });
            }

            if (factionFilter != null)
            {
                ComboBoxItem? match = FactionFilterBox.Items.OfType<ComboBoxItem>()
                    .FirstOrDefault(item => string.Equals(item.Tag as string, factionFilter, StringComparison.OrdinalIgnoreCase));
                if (match != null) FactionFilterBox.SelectedItem = match;
                else { factionFilter = null; FactionFilterBox.SelectedIndex = 0; }
            }
            else FactionFilterBox.SelectedIndex = 0;

            TagFilterBox.Items.Clear();
            TagFilterBox.Items.Add(new ComboBoxItem { Content = T("Char.FilterTagAll"), Tag = null });
            foreach (string tag in tags)
            {
                TagFilterBox.Items.Add(new ComboBoxItem { Content = "#" + tag, Tag = tag });
            }
            if (tagFilter != null)
            {
                ComboBoxItem? match = TagFilterBox.Items.OfType<ComboBoxItem>()
                    .FirstOrDefault(item => string.Equals(item.Tag as string, tagFilter, StringComparison.OrdinalIgnoreCase));
                if (match != null) TagFilterBox.SelectedItem = match;
                else { tagFilter = null; TagFilterBox.SelectedIndex = 0; }
            }
            else TagFilterBox.SelectedIndex = 0;

            FactionFilterBox.Visibility = showFaction ? Visibility.Visible : Visibility.Collapsed;
            TagFilterBox.Visibility = showTag ? Visibility.Visible : Visibility.Collapsed;
            if (filterBar.Children.OfType<UniformGrid>().FirstOrDefault() is { } grid)
            {
                grid.Columns = showFaction && showTag ? 2 : 1;
                FactionFilterBox.Margin = showFaction && showTag ? new Thickness(0, 0, 4, 0) : new Thickness(0);
            }
            filterBar.Visibility = showFaction || showTag ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { syncingFilters = false; }
    }

    private void RefreshList()
    {
        double offset = CharacterList.Items.Count == 0 ? 0 : FindScrollOffset();
        Guid? keep = selectedId;
        opening = true;
        CharacterList.Items.Clear();

        if (book == null)
        {
            emptyPanel.Visibility = Visibility.Collapsed;
            noMatchText.Visibility = Visibility.Collapsed;
            clearFilterButton.Visibility = Visibility.Collapsed;
            opening = false;
            UpdateSelectionActions();
            return;
        }

        List<KbCard> all = CharacterModel.Characters(book);
        bool hasActiveFilter = filter.Length > 0 || !string.IsNullOrEmpty(factionFilter) || !string.IsNullOrEmpty(tagFilter);
        List<KbCard> shown = !hasActiveFilter
            ? all
            : all.Where(card => CharacterModel.MatchesFilter(book.Knowledge, card, filter, factionFilter, tagFilter))
                .ToList();

        countText.Text = hasActiveFilter
            ? T("Char.CountFiltered", shown.Count, all.Count)
            : T("Char.Count", all.Count);
        clearFilterButton.Visibility = !string.IsNullOrEmpty(factionFilter) || !string.IsNullOrEmpty(tagFilter)
            ? Visibility.Visible
            : Visibility.Collapsed;

        foreach (KbCard card in shown) CharacterList.Items.Add(BuildItem(card));

        bool isEmpty = all.Count == 0;
        bool noMatch = !isEmpty && shown.Count == 0;
        emptyPanel.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        noMatchText.Visibility = noMatch ? Visibility.Visible : Visibility.Collapsed;
        CharacterList.Visibility = shown.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        if (keep is Guid id && all.All(card => card.Id != id)) selectedId = null;
        opening = false;
        SyncSelection();
        if (offset > 0)
        {
            Dispatcher.BeginInvoke(new Action(() => ScrollTo(offset)), DispatcherPriority.Loaded);
        }
    }

    private ListBoxItem BuildItem(KbCard card)
    {
        var stack = new StackPanel();
        string faction = CharacterModel.GetFaction(card);
        IReadOnlyList<string> tags = CharacterModel.GetTags(card);

        var titleRow = new DockPanel { LastChildFill = true };
        if (faction.Length > 0)
        {
            (byte R, byte G, byte B) rgb = CharacterModel.FactionRgb(faction);
            var factionBadge = new Border
            {
                Background = CharacterUi.SoftTint(rgb),
                BorderBrush = CharacterUi.FromRgb(rgb),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 88,
                Child = new TextBlock
                {
                    Text = faction,
                    FontSize = 10.5,
                    Foreground = CharacterUi.FromRgb(rgb),
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            DockPanel.SetDock(factionBadge, Dock.Right);
            titleRow.Children.Add(factionBadge);

            var dot = new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = CharacterUi.FromRgb(rgb),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(dot, Dock.Left);
            titleRow.Children.Add(dot);
        }
        titleRow.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(card.Title) ? T("Char.NameRequired") : card.Title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = CharacterUi.Ink,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        stack.Children.Add(titleRow);

        string summary = "";
        if (book != null)
        {
            if (CharacterModel.RoleField(book.Knowledge, card, RoleFields.Summary) is { } field)
                summary = CharacterModel.ReadText(card, field);
            if (string.IsNullOrWhiteSpace(summary) &&
                CharacterModel.RoleField(book.Knowledge, card, RoleFields.Alias) is { } alias)
                summary = CharacterModel.ReadText(card, alias);
        }
        stack.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(summary) ? T("Char.SelectAny") : summary,
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            Margin = new Thickness(0, 2, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        if (tags.Count > 0)
        {
            var tagRow = new WrapPanel { Margin = new Thickness(0, 3, 0, 0) };
            int shownTags = Math.Min(3, tags.Count);
            for (int i = 0; i < shownTags; i++)
            {
                tagRow.Children.Add(new Border
                {
                    Background = CharacterUi.Wash,
                    BorderBrush = CharacterUi.Line,
                    BorderThickness = new Thickness(0.8),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(4, 0, 4, 0),
                    Margin = new Thickness(0, 0, 4, 2),
                    Child = new TextBlock
                    {
                        Text = "#" + tags[i],
                        FontSize = 10,
                        Foreground = CharacterUi.Muted
                    }
                });
            }
            if (tags.Count > shownTags)
            {
                tagRow.Children.Add(new TextBlock
                {
                    Text = "+" + (tags.Count - shownTags),
                    FontSize = 10,
                    Foreground = CharacterUi.Muted,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            stack.Children.Add(tagRow);
        }

        string autoName = card.Title + " · " + summary;
        if (faction.Length > 0) autoName += " · " + faction;
        if (tags.Count > 0) autoName += " · " + string.Join(", ", tags);

        var item = new ListBoxItem
        {
            Content = stack,
            Tag = card,
            Padding = new Thickness(8, 7, 8, 7),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ToolTip = autoName
        };
        AutomationProperties.SetName(item, autoName);
        return item;
    }

    private void SyncSelection()
    {
        try
        {
        if (selectedId is not Guid id)
        {
            if (CharacterList.SelectedItem != null) CharacterList.SelectedItem = null;
            return;
        }
        foreach (object entry in CharacterList.Items)
        {
            if (entry is ListBoxItem { Tag: KbCard card } item && card.Id == id)
            {
                if (!ReferenceEquals(CharacterList.SelectedItem, item))
                {
                    opening = true;
                    CharacterList.SelectedItem = item;
                    opening = false;
                }
                return;
            }
        }
        }
        finally { UpdateSelectionActions(); }
    }

    private KbCard? SelectedCard => CharacterList.SelectedItem is ListBoxItem { Tag: KbCard card }
        ? book?.Knowledge?.FindCard(card.Id) : null;

    private void UpdateSelectionActions()
    {
        bool hasSelection = SelectedCard != null;
        OpenButton.IsEnabled = DeleteButton.IsEnabled = hasSelection;
        openMenuItem.IsEnabled = deleteMenuItem.IsEnabled = hasSelection;
        if (SourceJumpButton != null)
        {
            List<KbSource> sources = SelectedCard?.Sources ?? new List<KbSource>();
            SourceJumpButton.Visibility = sources.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            SourceJumpButton.IsEnabled = sources.Count > 0;
            SourceJumpButton.Content = sources.Count > 1
                ? T("Char.JumpSource") + " (" + sources.Count + ")"
                : T("Char.JumpSource");
        }
    }

    private void JumpToCharacterSource()
    {
        if (SelectedCard is not { } card || card.Sources.Count == 0) return;
        if (card.Sources.Count == 1)
        {
            OpenSourceRequested?.Invoke(card.Id, card.Sources[0]);
            return;
        }

        var menu = new ContextMenu();
        foreach (KbSource source in card.Sources)
        {
            string entryTitle = book?.Entries.FirstOrDefault(e => e.Id == source.EntryId)?.Title ?? source.Title;
            string excerpt = string.Join(" ", (source.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (excerpt.Length > 28) excerpt = excerpt[..28] + "…";
            var item = new MenuItem
            {
                Header = string.IsNullOrEmpty(excerpt) ? entryTitle : $"{entryTitle} — {excerpt}"
            };
            KbSource captured = source;
            item.Click += (_, _) => OpenSourceRequested?.Invoke(card.Id, captured);
            menu.Items.Add(item);
        }
        menu.PlacementTarget = SourceJumpButton;
        menu.Placement = PlacementMode.Top;
        menu.IsOpen = true;
    }

    private void SetActionLabels()
    {
        foreach ((Button button, string key) in new[] { (OpenButton, "Char.Open"), (DeleteButton, "Char.Delete") })
        {
            button.Content = new TextBlock { Text = T(key), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            AutomationProperties.SetName(button, T(key));
        }
        openMenuItem.Header = T("Char.Open");
        deleteMenuItem.Header = T("Char.Delete");
        UpdateSelectionActions();
    }

    private void OpenSelected()
    {
        if (SelectedCard is { } card) OpenCharacter?.Invoke(card.Id);
    }

    private void DeleteSelected()
    {
        if (book == null || SelectedCard is not { } card) return;
        if (CharacterModel.DeleteProblem(book, card.Id) is { } problem)
        {
            SetStatus(T("Char.DeleteBlocked", problem), true);
            return;
        }
        string prompt = T("Char.Delete") + " · " + card.Title;
        bool confirmed = ConfirmHook?.Invoke(prompt) ?? MessageBox.Show(Window.GetWindow(this)!, prompt,
            T("Char.Delete"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        if (!confirmed) return;
        if (!CharacterModel.TryDelete(book, card.Id, SaveRequested, out string? error))
        {
            SetStatus(T("Char.SaveFailed", error), true);
            return;
        }
        selectedId = null;
        SetStatus(T("Char.Deleted"), false);
        Refresh();
        CharactersChanged?.Invoke();
    }

    private double FindScrollOffset()
    {
        if (VisualTreeHelper.GetChildrenCount(CharacterList) == 0) return 0;
        return FindScrollViewer(CharacterList)?.VerticalOffset ?? 0;
    }

    private void ScrollTo(double offset)
    {
        FindScrollViewer(CharacterList)?.ScrollToVerticalOffset(offset);
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);
            if (child is ScrollViewer viewer) return viewer;
            ScrollViewer? nested = FindScrollViewer(child);
            if (nested != null) return nested;
        }
        return null;
    }

    private void CreateCharacter()
    {
        if (book is not { } current)
        {
            SetStatus(T("Char.SelectAny"), true);
            return;
        }
        Window? owner = Window.GetWindow(this);
        string? name = CharacterUi.Prompt(owner, T("Char.New"), T("Char.Name"), "",
            T("Char.NameRequired"), T("Char.New"));
        if (name == null) return;

        // Remember the state before the draft card exists: a failed save must not leave a card that
        // blocks every later save of the whole book.
        KnowledgeBase previous = current.EnsureKnowledge().Clone();
        try
        {
            KbType roleType = CharacterModel.EnsureRoleType(current);
            KbCard card = CharacterModel.Create(current, name, roleType);
            string? error = SaveRequested?.Invoke();
            if (error != null)
            {
                current.Knowledge = previous;
                SetStatus(T("Char.SaveFailed", error) + " " + T("Char.NewAborted"), true);
                selectedId = null;
                Refresh();
                return;
            }

            SetStatus(T("Char.Saved", DateTime.Now.ToString("HH:mm:ss")), false);
            selectedId = card.Id;
            Refresh();
            CharactersChanged?.Invoke();
            OpenCharacter?.Invoke(card.Id);
        }
        catch (Exception ex)
        {
            current.Knowledge = previous;
            SetStatus(T("Char.SaveFailed", ex.Message) + " " + T("Char.NewAborted"), true);
            Refresh();
        }
    }

    private void OpenMappingDialog()
    {
        if (book is not { } current) return;
        IReadOnlyList<KbType> types = current.Knowledge?.Types is { } existing ? existing : Array.Empty<KbType>();
        if (types.Count == 0)
        {
            SetStatus(T("Char.MappingNone"), true);
            return;
        }

        // Every existing category is offered, so a renamed legacy category stays reachable and the
        // author can adjust the choice later instead of being locked into the first mapping.
        var dialog = new CharacterMappingDialog(types, types.Where(type => type.IsCharacter).Select(type => type.Id))
        {
            Owner = Window.GetWindow(this)
        };
        if (dialog.ShowDialog() != true) return;
        KnowledgeBase previous = current.EnsureKnowledge().Clone();
        try
        {
            if (dialog.CreateNew) CharacterModel.EnsureRoleType(current);
            else CharacterModel.Map(current, dialog.SelectedIds);
            string? error = SaveRequested?.Invoke();
            if (error != null)
            {
                current.Knowledge = previous;
                SetStatus(T("Char.SaveFailed", error), true);
            }
            else
            {
                SetStatus(T("Char.MappingDone"), false);
                CharactersChanged?.Invoke();
            }
            Refresh();
        }
        catch (Exception ex)
        {
            current.Knowledge = previous;
            SetStatus(T("Char.SaveFailed", ex.Message), true);
        }
    }

    private void OpenGraph()
    {
        Guid focus = selectedId ?? Guid.Empty;
        OpenCharacterGraph?.Invoke(focus);
    }

    private void SetStatus(string message, bool error)
    {
        statusText.Text = message;
        statusText.Foreground = error ? CharacterUi.Danger : CharacterUi.Muted;
        statusText.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }
}

/// <summary>Mapping dialog: choose which of this book's categories are character categories.</summary>
internal sealed class CharacterMappingDialog : Window
{
    private static string T(string key, params object?[] args) => CharacterUi.T(key, args);

    private readonly List<(Guid Id, CheckBox Box)> candidates = new();
    private readonly Button apply;

    public CharacterMappingDialog(IReadOnlyList<KbType> types, IEnumerable<Guid>? preselected = null)
    {
        var checkedIds = new HashSet<Guid>(preselected ?? Array.Empty<Guid>());
        Title = T("Char.MappingTitle");
        Width = 460;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 620;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = CharacterUi.Paper;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        ShowInTaskbar = false;

        var panel = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
        panel.Children.Add(new TextBlock
        {
            Text = T("Char.MappingHint"),
            FontSize = 12,
            Foreground = CharacterUi.Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        });

        var list = new StackPanel();
        foreach (KbType type in types)
        {
            var box = new CheckBox
            {
                Content = type.IsCharacter ? T("Char.MappingMarked", type.Name) : type.Name,
                IsChecked = checkedIds.Contains(type.Id),
                Margin = new Thickness(0, 0, 0, 6),
                FontSize = 13
            };
            box.Checked += (_, _) => UpdateApply();
            box.Unchecked += (_, _) => UpdateApply();
            candidates.Add((type.Id, box));
            list.Children.Add(box);
        }
        if (candidates.Count == 0)
            list.Children.Add(CharacterUi.Caption(T("Char.MappingNone")));

        var scroll = new ScrollViewer
        {
            MaxHeight = 280,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = list
        };
        panel.Children.Add(scroll);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        apply = CharacterUi.MakeButton(T("Char.MappingApply"), () =>
        {
            if (SelectedIds.Count == 0) return;
            DialogResult = true;
        }, CharacterUi.PrimaryButtonStyle());
        apply.MinWidth = 108;
        apply.Margin = new Thickness(0, 0, 8, 0);
        Button newCategory = CharacterUi.MakeButton(T("Char.NewCategory"), () =>
        {
            CreateNew = true;
            DialogResult = true;
        }, CharacterUi.OutlineButtonStyle());
        newCategory.Margin = new Thickness(0, 0, 8, 0);
        Button cancel = CharacterUi.MakeButton(T("Char.Cancel"), () => Close(), CharacterUi.OutlineButtonStyle());
        cancel.IsCancel = true;
        actions.Children.Add(apply);
        actions.Children.Add(newCategory);
        actions.Children.Add(cancel);
        panel.Children.Add(actions);

        Content = panel;
        UpdateApply();
    }

    public IReadOnlyList<Guid> SelectedIds =>
        candidates.Where(entry => entry.Box.IsChecked == true).Select(entry => entry.Id).ToList();

    public bool CreateNew { get; private set; }

    private void UpdateApply() => apply.IsEnabled = candidates.Count > 0 && SelectedIds.Count > 0;
}


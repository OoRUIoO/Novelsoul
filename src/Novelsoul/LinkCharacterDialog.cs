using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Novelsoul;

/// <summary>Result of <see cref="LinkCharacterDialog"/>: either an existing card id or a new character name.</summary>
public sealed record LinkCharacterChoice(Guid? ExistingCardId, string? NewCharacterName);

/// <summary>
/// Modal picker shown when linking a manuscript selection to a character card: lets the author
/// search and pick an existing character or create a new character on the spot.
/// </summary>
public sealed class LinkCharacterDialog : Window
{
    /// <summary>Test seam: replaces the modal dialog when set.</summary>
    public static Func<IReadOnlyList<KbCard>, string, LinkCharacterChoice?>? Override { get; set; }

    private readonly IReadOnlyList<KbCard> characters;
    private readonly RadioButton pickExistingRadio = new();
    private readonly RadioButton createNewRadio = new();
    private readonly TextBox searchBox = new();
    private readonly ListBox listBox = new();
    private readonly TextBox newNameBox = new();
    private readonly TextBlock errorText = new();
    private readonly Button confirmButton = new();
    private readonly Button cancelButton = new();

    public LinkCharacterDialog(IReadOnlyList<KbCard> characters, string entryTitle, string excerpt)
    {
        this.characters = characters ?? Array.Empty<KbCard>();

        Title = Localization.T("Char.LinkDialogTitle");
        Width = 440;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = CharacterUi.Paper;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;

        var root = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };

        root.Children.Add(new TextBlock
        {
            Text = Localization.T("Char.LinkExcerptLabel", entryTitle),
            FontSize = 12,
            Foreground = CharacterUi.Muted,
            Margin = new Thickness(0, 0, 0, 4)
        });

        string preview = string.Join(" ", (excerpt ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (preview.Length > 140) preview = preview[..140] + "…";
        root.Children.Add(new Border
        {
            Background = CharacterUi.Wash,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 12),
            Child = new TextBlock
            {
                Text = preview,
                FontSize = 12,
                Foreground = CharacterUi.Ink,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 56,
                TextTrimming = TextTrimming.CharacterEllipsis
            }
        });

        bool hasExisting = this.characters.Count > 0;
        pickExistingRadio.Content = Localization.T("Char.LinkPickExisting");
        pickExistingRadio.GroupName = "linkMode";
        pickExistingRadio.IsEnabled = hasExisting;
        pickExistingRadio.IsChecked = hasExisting;
        pickExistingRadio.Margin = new Thickness(0, 0, 0, 6);
        pickExistingRadio.Checked += (_, _) => UpdateModeChrome();
        root.Children.Add(pickExistingRadio);

        var existingPanel = new StackPanel { Margin = new Thickness(20, 0, 0, 10) };
        searchBox = CharacterUi.Input(Localization.T("Char.LinkSearchHint"));
        searchBox.ToolTip = Localization.T("Char.LinkSearchHint");
        searchBox.Margin = new Thickness(0, 0, 0, 6);
        searchBox.TextChanged += (_, _) => RefreshList();
        existingPanel.Children.Add(searchBox);

        listBox.Height = 140;
        listBox.DisplayMemberPath = nameof(KbCard.Title);
        listBox.BorderBrush = CharacterUi.Line;
        listBox.BorderThickness = new Thickness(1);
        listBox.MouseDoubleClick += (_, _) =>
        {
            if (listBox.SelectedItem is KbCard) TryConfirm();
        };
        existingPanel.Children.Add(listBox);
        existingPanel.Visibility = hasExisting ? Visibility.Visible : Visibility.Collapsed;
        root.Children.Add(existingPanel);

        createNewRadio.Content = Localization.T("Char.LinkCreateNew");
        createNewRadio.GroupName = "linkMode";
        createNewRadio.IsChecked = !hasExisting;
        createNewRadio.Margin = new Thickness(0, 0, 0, 6);
        createNewRadio.Checked += (_, _) => UpdateModeChrome();
        root.Children.Add(createNewRadio);

        var createPanel = new StackPanel { Margin = new Thickness(20, 0, 0, 10) };
        newNameBox = CharacterUi.Input(Localization.T("Char.LinkNewNameHint"));
        newNameBox.ToolTip = Localization.T("Char.LinkNewNameHint");
        string trimmedExcerpt = (excerpt ?? "").Trim();
        if (trimmedExcerpt.Length is > 0 and <= 20 && !trimmedExcerpt.Contains('\n') && !trimmedExcerpt.Contains('\r'))
            newNameBox.Text = trimmedExcerpt;
        createPanel.Children.Add(newNameBox);
        root.Children.Add(createPanel);

        errorText.FontSize = 11.5;
        errorText.Foreground = CharacterUi.Danger;
        errorText.TextWrapping = TextWrapping.Wrap;
        errorText.Visibility = Visibility.Collapsed;
        errorText.Margin = new Thickness(0, 0, 0, 6);
        root.Children.Add(errorText);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 0, 0)
        };
        confirmButton = CharacterUi.MakeButton(Localization.T("Char.LinkConfirm"), TryConfirm, CharacterUi.PrimaryButtonStyle());
        confirmButton.IsDefault = true;
        confirmButton.MinWidth = 90;
        confirmButton.Margin = new Thickness(0, 0, 8, 0);
        cancelButton = CharacterUi.MakeButton(Localization.T("Char.Cancel"), () => Close(), CharacterUi.OutlineButtonStyle());
        cancelButton.IsCancel = true;
        cancelButton.MinWidth = 84;
        actions.Children.Add(confirmButton);
        actions.Children.Add(cancelButton);
        root.Children.Add(actions);

        Content = root;

        RefreshList(preselectExcerpt: excerpt);
        UpdateModeChrome();

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };

        Loaded += (_, _) =>
        {
            if (createNewRadio.IsChecked == true)
            {
                newNameBox.Focus();
                newNameBox.SelectAll();
            }
            else if (listBox.SelectedItem != null)
            {
                listBox.Focus();
            }
            else
            {
                searchBox.Focus();
            }
        };
    }

    public LinkCharacterChoice? Result { get; private set; }
    public RadioButton PickExistingRadio => pickExistingRadio;
    public RadioButton CreateNewRadio => createNewRadio;
    public TextBox SearchBox => searchBox;
    public ListBox ExistingList => listBox;
    public TextBox NewNameBox => newNameBox;
    public Button ConfirmButton => confirmButton;

    public static LinkCharacterChoice? Ask(Window? owner, IReadOnlyList<KbCard> characters, string entryTitle, string excerpt)
    {
        if (Override is { } hook) return hook(characters, excerpt);
        var dialog = new LinkCharacterDialog(characters, entryTitle, excerpt);
        if (owner is { IsVisible: true }) dialog.Owner = owner;
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }

    private void RefreshList(string? preselectExcerpt = null)
    {
        string query = searchBox.Text.Trim();
        Guid? keepId = (listBox.SelectedItem as KbCard)?.Id;
        List<KbCard> filtered = query.Length == 0
            ? characters.ToList()
            : characters.Where(card => card.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
        listBox.ItemsSource = filtered;

        KbCard? match = keepId is { } id ? filtered.FirstOrDefault(c => c.Id == id) : null;
        if (match == null && !string.IsNullOrWhiteSpace(preselectExcerpt))
        {
            match = filtered
                .Where(c => !string.IsNullOrWhiteSpace(c.Title) &&
                            preselectExcerpt.Contains(c.Title, StringComparison.CurrentCultureIgnoreCase))
                .OrderByDescending(c => c.Title.Length)
                .FirstOrDefault();
        }
        listBox.SelectedItem = match ?? filtered.FirstOrDefault();
    }

    private void UpdateModeChrome()
    {
        bool existingMode = pickExistingRadio.IsChecked == true;
        searchBox.IsEnabled = existingMode;
        listBox.IsEnabled = existingMode;
        newNameBox.IsEnabled = !existingMode;
        errorText.Visibility = Visibility.Collapsed;
    }

    private void TryConfirm()
    {
        if (pickExistingRadio.IsChecked == true)
        {
            if (listBox.SelectedItem is not KbCard card)
            {
                errorText.Text = Localization.T("Char.LinkPickRequired");
                errorText.Visibility = Visibility.Visible;
                return;
            }
            Result = new LinkCharacterChoice(card.Id, null);
            DialogResult = true;
            return;
        }

        string name = newNameBox.Text.Trim();
        if (name.Length == 0)
        {
            errorText.Text = Localization.T("Char.LinkPickRequired");
            errorText.Visibility = Visibility.Visible;
            newNameBox.Focus();
            return;
        }
        Result = new LinkCharacterChoice(null, name);
        DialogResult = true;
    }
}

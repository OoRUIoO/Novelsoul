using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Novelsoul;

/// <summary>
/// Non-modal per-book window for Skill 1: Character &amp; Scene AI Image Prompt Generator.
/// Reads character/map/codex/selected-scene context strictly from the active book, generates structured
/// bilingual prompts via local Ollama, supports one-click copy, and archives into Codex "📁 视觉与改编".
/// </summary>
public sealed class AiImagePromptWindow : Window
{
    private sealed record OptionItem<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record CharacterOption(KbCard Card)
    {
        public override string ToString()
        {
            string faction = CharacterModel.GetFaction(Card);
            return faction.Length > 0 ? $"{Card.Title}（{faction}）" : Card.Title;
        }
    }

    private static readonly SolidColorBrush WindowBg = new(Color.FromRgb(0xF4, 0xF3, 0xEC));
    private static readonly SolidColorBrush CardBg = new(Color.FromRgb(0xFF, 0xFD, 0xF8));
    private static readonly SolidColorBrush LineBrush = new(Color.FromRgb(0xD8, 0xDC, 0xD2));
    private static readonly SolidColorBrush MutedBrush = new(Color.FromRgb(0x58, 0x63, 0x5A));
    private static readonly SolidColorBrush AccentBrush = new(Color.FromRgb(0x2E, 0x5A, 0x44));
    private static readonly SolidColorBrush DangerBrush = new(Color.FromRgb(0xB8, 0x3B, 0x3B));

    private readonly Book book;
    private readonly Func<OllamaClient> getClient;
    private readonly Func<AiSettings> getSettings;
    private readonly Func<(Entry? Chapter, string Excerpt, int? StartOffset, int? Length)> getEditorSelection;

    private readonly TextBlock subjectKindLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox subjectKindCombo = new() { Width = 155, Margin = new Thickness(0, 0, 10, 4) };
    private readonly TextBlock targetLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox characterCombo = new() { MinWidth = 175, MaxWidth = 260, Margin = new Thickness(0, 0, 8, 4) };
    private readonly ComboBox mapPlaceCombo = new() { MinWidth = 200, MaxWidth = 300, Margin = new Thickness(0, 0, 8, 4), Visibility = Visibility.Collapsed };
    private readonly ComboBox codexPlaceCombo = new() { MinWidth = 185, MaxWidth = 280, Margin = new Thickness(0, 0, 8, 4), Visibility = Visibility.Collapsed };
    private readonly Button refreshSelectionButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 8, 4), Visibility = Visibility.Collapsed };

    private readonly TextBlock styleLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox artStyleCombo = new() { Width = 140, Margin = new Thickness(0, 0, 10, 4) };
    private readonly TextBlock compLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox compositionCombo = new() { Width = 170, Margin = new Thickness(0, 0, 10, 4) };
    private readonly Button generateButton = new() { Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button stopButton = new() { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 0, 4), IsEnabled = false };

    private readonly TextBlock sceneExcerptLabel = new() { FontSize = 11.5, Foreground = MutedBrush, Margin = new Thickness(0, 4, 0, 2), Visibility = Visibility.Collapsed };
    private readonly TextBox sceneExcerptBox = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        Height = 62,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Padding = new Thickness(6, 4, 6, 4),
        Visibility = Visibility.Collapsed
    };
    private readonly TextBlock contextPreviewLabel = new() { FontSize = 11.5, Foreground = MutedBrush, Margin = new Thickness(0, 4, 0, 2) };
    private readonly TextBox contextPreviewBox = new()
    {
        IsReadOnly = true,
        TextWrapping = TextWrapping.Wrap,
        Height = 62,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xF9, 0xF4)),
        Padding = new Thickness(6, 4, 6, 4),
        FontSize = 11.5
    };
    private readonly TextBlock customNoteLabel = new() { FontSize = 11.5, Foreground = MutedBrush, Margin = new Thickness(0, 4, 0, 2) };
    private readonly TextBox customNoteBox = new() { Padding = new Thickness(6, 3, 6, 3) };

    private readonly TextBlock anchorLabel = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 2, 0, 2) };
    private readonly TextBox characterAnchorBox = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 36, MaxHeight = 70, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6, 4, 6, 4) };

    private readonly TextBlock zhDescLabel = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 8, 0, 2) };
    private readonly TextBox visualDescriptionZhBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 64, MaxHeight = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6, 4, 6, 4) };

    private readonly TextBlock posEnLabel = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 8, 0, 2) };
    private readonly TextBox positivePromptEnBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 76, MaxHeight = 140, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6, 4, 6, 4) };

    private readonly TextBlock negEnLabel = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush, Margin = new Thickness(0, 8, 0, 2) };
    private readonly TextBox negativePromptEnBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 48, MaxHeight = 96, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6, 4, 6, 4) };

    private readonly Button copyPosButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button copyPosMjButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button copyNegButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button copyZhButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button copyAllButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 4) };
    private readonly Button saveToCodexButton = new() { Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock statusText = new() { FontSize = 11.5, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };

    private CancellationTokenSource? activeCts;
    private bool isGenerating;
    private bool suppressEvents;
    private AiImageSubjectKind currentSubjectKind = AiImageSubjectKind.Character;
    private AiArtStylePreset currentStyle = AiArtStylePreset.ClassicalChinese;
    private AiCompositionPreset currentComposition = AiCompositionPreset.FullBodyPortrait;
    private Entry? sceneChapter;
    private int? sceneStartOffset;
    private int? sceneLength;

    public AiImagePromptWindow(
        Book book,
        Func<OllamaClient> getClient,
        Func<AiSettings> getSettings,
        Func<(Entry? Chapter, string Excerpt, int? StartOffset, int? Length)> getEditorSelection)
    {
        this.book = book;
        this.getClient = getClient;
        this.getSettings = getSettings;
        this.getEditorSelection = getEditorSelection;

        Width = 880;
        Height = 680;
        MinWidth = 660;
        MinHeight = 480;
        Background = WindowBg;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 12.5;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new Grid { Margin = new Thickness(12) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // top input card
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // scrollable output card
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // footer actions + status

        // Row 0: Subject & Preset controls
        var inputCard = new Border
        {
            Background = CardBg,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 8)
        };
        var inputStack = new StackPanel();

        var subjectRow = new WrapPanel { Orientation = Orientation.Horizontal };
        subjectKindCombo.SelectionChanged += (_, _) =>
        {
            if (suppressEvents) return;
            if (subjectKindCombo.SelectedItem is OptionItem<AiImageSubjectKind> opt)
                SetSubjectKind(opt.Value);
        };
        characterCombo.SelectionChanged += (_, _) => { if (!suppressEvents) RefreshContextPreview(); };
        mapPlaceCombo.SelectionChanged += (_, _) => { if (!suppressEvents) RefreshContextPreview(); };
        codexPlaceCombo.SelectionChanged += (_, _) => { if (!suppressEvents) RefreshContextPreview(); };
        refreshSelectionButton.Click += (_, _) => LoadFromEditorSelection();
        sceneExcerptBox.TextChanged += (_, _) => { if (!suppressEvents) RefreshContextPreview(); };

        subjectRow.Children.Add(subjectKindLabel);
        subjectRow.Children.Add(subjectKindCombo);
        subjectRow.Children.Add(targetLabel);
        subjectRow.Children.Add(characterCombo);
        subjectRow.Children.Add(mapPlaceCombo);
        subjectRow.Children.Add(codexPlaceCombo);
        subjectRow.Children.Add(refreshSelectionButton);
        inputStack.Children.Add(subjectRow);

        var presetRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        artStyleCombo.SelectionChanged += (_, _) =>
        {
            if (!suppressEvents && artStyleCombo.SelectedItem is OptionItem<AiArtStylePreset> opt)
                currentStyle = opt.Value;
        };
        compositionCombo.SelectionChanged += (_, _) =>
        {
            if (!suppressEvents && compositionCombo.SelectedItem is OptionItem<AiCompositionPreset> opt)
                currentComposition = opt.Value;
        };
        generateButton.Click += async (_, _) => await GeneratePromptAsync();
        stopButton.Click += (_, _) => CancelGeneration();

        presetRow.Children.Add(styleLabel);
        presetRow.Children.Add(artStyleCombo);
        presetRow.Children.Add(compLabel);
        presetRow.Children.Add(compositionCombo);
        presetRow.Children.Add(generateButton);
        presetRow.Children.Add(stopButton);
        inputStack.Children.Add(presetRow);

        inputStack.Children.Add(sceneExcerptLabel);
        inputStack.Children.Add(sceneExcerptBox);
        inputStack.Children.Add(contextPreviewLabel);
        inputStack.Children.Add(contextPreviewBox);
        inputStack.Children.Add(customNoteLabel);
        inputStack.Children.Add(customNoteBox);
        inputCard.Child = inputStack;
        Grid.SetRow(inputCard, 0);
        root.Children.Add(inputCard);

        // Row 1: Output prompt fields
        var outputCard = new Border
        {
            Background = CardBg,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8)
        };
        var outputStack = new StackPanel();
        outputStack.Children.Add(anchorLabel);
        outputStack.Children.Add(characterAnchorBox);
        outputStack.Children.Add(zhDescLabel);
        outputStack.Children.Add(visualDescriptionZhBox);
        outputStack.Children.Add(posEnLabel);
        outputStack.Children.Add(positivePromptEnBox);
        outputStack.Children.Add(negEnLabel);
        outputStack.Children.Add(negativePromptEnBox);
        outputCard.Child = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = outputStack
        };
        Grid.SetRow(outputCard, 1);
        root.Children.Add(outputCard);

        // Row 2: Copy & Save actions + Status
        var footerStack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var actionBar = new WrapPanel { Orientation = Orientation.Horizontal };
        copyPosButton.Click += (_, _) => CopyTextSafe(positivePromptEnBox.Text);
        copyPosMjButton.Click += (_, _) => CopyTextSafe(AiImagePromptGenerator.FormatMidjourneyPositive(BuildCurrentPromptData(), currentComposition));
        copyNegButton.Click += (_, _) => CopyTextSafe(negativePromptEnBox.Text);
        copyZhButton.Click += (_, _) => CopyTextSafe(visualDescriptionZhBox.Text);
        copyAllButton.Click += (_, _) => CopyTextSafe(AiImagePromptGenerator.FormatCopyAllText(BuildCurrentPromptData(), currentStyle, currentComposition));
        saveToCodexButton.Click += (_, _) => SaveCurrentToCodex();

        actionBar.Children.Add(copyPosButton);
        actionBar.Children.Add(copyPosMjButton);
        actionBar.Children.Add(copyNegButton);
        actionBar.Children.Add(copyZhButton);
        actionBar.Children.Add(copyAllButton);
        actionBar.Children.Add(saveToCodexButton);
        footerStack.Children.Add(actionBar);
        footerStack.Children.Add(statusText);
        Grid.SetRow(footerStack, 2);
        root.Children.Add(footerStack);

        Content = root;

        Localization.Changed += OnLanguageChanged;
        Closing += (_, _) => CancelGeneration();
        Closed += (_, _) =>
        {
            CancelGeneration();
            Localization.Changed -= OnLanguageChanged;
        };

        RefreshBookTargets();
        ApplyLanguage();
        SetStatus(Localization.T("AiImg.StatusReady"), isError: false);
    }

    public Guid BookId => book.Id;
    public bool IsGenerating => isGenerating;

    // Public UI properties for automation checks
    public ComboBox SubjectKindCombo => subjectKindCombo;
    public ComboBox CharacterCombo => characterCombo;
    public ComboBox MapPlaceCombo => mapPlaceCombo;
    public ComboBox CodexPlaceCombo => codexPlaceCombo;
    public ComboBox ArtStyleCombo => artStyleCombo;
    public ComboBox CompositionCombo => compositionCombo;
    public TextBox SceneExcerptBox => sceneExcerptBox;
    public TextBox ContextPreviewBox => contextPreviewBox;
    public TextBox CustomNoteBox => customNoteBox;
    public TextBox CharacterAnchorBox => characterAnchorBox;
    public TextBox VisualDescriptionZhBox => visualDescriptionZhBox;
    public TextBox PositivePromptEnBox => positivePromptEnBox;
    public TextBox NegativePromptEnBox => negativePromptEnBox;
    public Button GenerateButton => generateButton;
    public Button StopButton => stopButton;
    public Button CopyPositiveButton => copyPosButton;
    public Button CopyPositiveMjButton => copyPosMjButton;
    public Button CopyNegativeButton => copyNegButton;
    public Button CopyChineseButton => copyZhButton;
    public Button CopyAllButton => copyAllButton;
    public Button SaveToCodexButton => saveToCodexButton;
    public TextBlock StatusText => statusText;

    /// <summary>Host callback to persist the book after saving into Codex. Returns null on success or error message.</summary>
    public Func<string?>? SaveBookRequested { get; set; }

    /// <summary>Notifies WriterWindow/MemoPanel/CodexWindow after a prompt card is archived.</summary>
    public Action<Guid>? MemoSaved { get; set; }

    /// <summary>Optional test seam to capture copied clipboard text without requiring OS clipboard access.</summary>
    public Action<string>? ClipboardHook { get; set; }

    public void RefreshBookTargets()
    {
        suppressEvents = true;
        try
        {
            Guid? keepCharId = (characterCombo.SelectedItem as CharacterOption)?.Card.Id;
            characterCombo.Items.Clear();
            foreach (KbCard c in CharacterModel.Characters(book))
                characterCombo.Items.Add(new CharacterOption(c));
            if (characterCombo.Items.Count > 0)
            {
                CharacterOption? matched = keepCharId != null
                    ? characterCombo.Items.OfType<CharacterOption>().FirstOrDefault(o => o.Card.Id == keepCharId)
                    : null;
                characterCombo.SelectedItem = matched ?? characterCombo.Items[0];
            }

            Guid? keepMapMarkerId = (mapPlaceCombo.SelectedItem as AiMapPlaceOption)?.MarkerId;
            mapPlaceCombo.Items.Clear();
            foreach (AiMapPlaceOption mp in AiImagePromptGenerator.CollectMapPlaces(book))
                mapPlaceCombo.Items.Add(mp);
            if (mapPlaceCombo.Items.Count > 0)
            {
                AiMapPlaceOption? matched = keepMapMarkerId != null
                    ? mapPlaceCombo.Items.OfType<AiMapPlaceOption>().FirstOrDefault(o => o.MarkerId == keepMapMarkerId)
                    : null;
                mapPlaceCombo.SelectedItem = matched ?? mapPlaceCombo.Items[0];
            }

            Guid? keepCodexId = (codexPlaceCombo.SelectedItem as AiCodexPlaceOption)?.Id;
            codexPlaceCombo.Items.Clear();
            foreach (AiCodexPlaceOption cp in AiImagePromptGenerator.CollectCodexPlaces(book))
                codexPlaceCombo.Items.Add(cp);
            if (codexPlaceCombo.Items.Count > 0)
            {
                AiCodexPlaceOption? matched = keepCodexId != null
                    ? codexPlaceCombo.Items.OfType<AiCodexPlaceOption>().FirstOrDefault(o => o.Id == keepCodexId)
                    : null;
                codexPlaceCombo.SelectedItem = matched ?? codexPlaceCombo.Items[0];
            }
        }
        finally
        {
            suppressEvents = false;
        }
        RefreshContextPreview();
    }

    public void SelectCharacter(Guid cardId)
    {
        RefreshBookTargets();
        SetSubjectKind(AiImageSubjectKind.Character);
        CharacterOption? match = characterCombo.Items.OfType<CharacterOption>().FirstOrDefault(o => o.Card.Id == cardId);
        if (match != null) characterCombo.SelectedItem = match;
        RefreshContextPreview();
    }

    public void SelectSceneExcerpt(Entry? chapter, string? excerpt, int? startOffset, int? length)
    {
        SetSubjectKind(AiImageSubjectKind.SceneExcerpt);
        sceneChapter = chapter;
        sceneStartOffset = startOffset;
        sceneLength = length;
        sceneExcerptBox.Text = (excerpt ?? "").Trim();
        RefreshContextPreview();
    }

    public void SetSubjectKind(AiImageSubjectKind kind)
    {
        currentSubjectKind = kind;
        suppressEvents = true;
        try
        {
            OptionItem<AiImageSubjectKind>? item = subjectKindCombo.Items
                .OfType<OptionItem<AiImageSubjectKind>>()
                .FirstOrDefault(i => i.Value == kind);
            if (item != null) subjectKindCombo.SelectedItem = item;
        }
        finally
        {
            suppressEvents = false;
        }

        characterCombo.Visibility = kind == AiImageSubjectKind.Character ? Visibility.Visible : Visibility.Collapsed;
        mapPlaceCombo.Visibility = kind == AiImageSubjectKind.MapPlace ? Visibility.Visible : Visibility.Collapsed;
        codexPlaceCombo.Visibility = kind == AiImageSubjectKind.CodexPlace ? Visibility.Visible : Visibility.Collapsed;
        refreshSelectionButton.Visibility = kind == AiImageSubjectKind.SceneExcerpt ? Visibility.Visible : Visibility.Collapsed;
        sceneExcerptLabel.Visibility = kind == AiImageSubjectKind.SceneExcerpt ? Visibility.Visible : Visibility.Collapsed;
        sceneExcerptBox.Visibility = kind == AiImageSubjectKind.SceneExcerpt ? Visibility.Visible : Visibility.Collapsed;
        targetLabel.Visibility = kind == AiImageSubjectKind.SceneExcerpt ? Visibility.Collapsed : Visibility.Visible;

        if (kind == AiImageSubjectKind.SceneExcerpt && string.IsNullOrWhiteSpace(sceneExcerptBox.Text))
            LoadFromEditorSelection();
        else
            RefreshContextPreview();
    }

    public void LoadFromEditorSelection()
    {
        (Entry? ch, string excerpt, int? start, int? len) = getEditorSelection();
        sceneChapter = ch;
        sceneStartOffset = start;
        sceneLength = len;
        if (!string.IsNullOrWhiteSpace(excerpt))
            sceneExcerptBox.Text = excerpt.Trim();
        else if (ch != null && !string.IsNullOrWhiteSpace(ch.Text))
            sceneExcerptBox.Text = ch.Text.Length > 400 ? ch.Text[..400].Trim() : ch.Text.Trim();
        RefreshContextPreview();
    }

    public async Task GeneratePromptAsync()
    {
        if (isGenerating) return;
        AiImagePromptInput input = BuildInput();
        string preview = AiImagePromptGenerator.BuildSubjectContextSummary(input, out _);
        if (string.IsNullOrWhiteSpace(preview))
        {
            SetStatus(Localization.T("AiImg.NoTarget"), isError: true);
            return;
        }

        var cts = new CancellationTokenSource();
        activeCts = cts;
        SetGeneratingState(true);
        SetStatus(Localization.T("AiImg.StatusGenerating"), isError: false);

        try
        {
            AiImagePromptResult result = await AiImagePromptGenerator.GenerateAsync(
                getClient(), getSettings(), input, cts.Token);

            if (result.Success && result.Data != null)
            {
                characterAnchorBox.Text = result.Data.CharacterAnchor;
                visualDescriptionZhBox.Text = result.Data.VisualDescriptionZh;
                positivePromptEnBox.Text = result.Data.PositivePromptEn;
                negativePromptEnBox.Text = result.Data.NegativePromptEn;
                SetStatus(Localization.T("AiImg.StatusDone"), isError: false);
            }
            else if (result.ErrorKind == AiErrorKind.Canceled)
            {
                SetStatus(Localization.T("AiImg.StatusCanceled"), isError: false);
            }
            else
            {
                SetStatus(result.WarningOrError ?? Localization.T("Ai.Err.InvalidResponse", ""), isError: true);
            }
        }
        finally
        {
            if (ReferenceEquals(activeCts, cts))
            {
                activeCts = null;
                SetGeneratingState(false);
            }
            cts.Dispose();
        }
    }

    public void CancelGeneration()
    {
        CancellationTokenSource? cts = activeCts;
        if (cts != null)
        {
            try { cts.Cancel(); } catch { }
        }
    }

    public void CloseAndCancel()
    {
        CancelGeneration();
        Close();
    }

    public bool SaveCurrentToCodex()
    {
        AiImagePromptData data = BuildCurrentPromptData();
        AiImagePromptInput input = BuildInput();
        bool ok = AiImagePromptGenerator.SaveToCodex(
            book, data, input, SaveBookRequested, out Memo? memo, out string? error);

        if (!ok || memo == null)
        {
            SetStatus(Localization.T("AiImg.SaveFailed", error ?? ""), isError: true);
            return false;
        }

        MemoSaved?.Invoke(memo.Id);
        SetStatus(Localization.T("AiImg.SavedToCodex", AiImagePromptGenerator.VisualAdaptationFolderName, memo.Title), isError: false);
        return true;
    }

    public void ApplyLanguage()
    {
        Title = Localization.T("AiImg.Title", book.Title);
        subjectKindLabel.Text = Localization.T("AiImg.SubjectKind");
        targetLabel.Text = Localization.T("AiImg.Target");
        styleLabel.Text = Localization.T("AiImg.Style");
        compLabel.Text = Localization.T("AiImg.Composition");
        refreshSelectionButton.Content = Localization.T("AiImg.RefreshSelection");
        sceneExcerptLabel.Text = Localization.T("AiImg.Kind.SceneExcerpt");
        contextPreviewLabel.Text = Localization.T("AiImg.ContextPreview");
        customNoteLabel.Text = Localization.T("AiImg.CustomNote");
        generateButton.Content = Localization.T("AiImg.Generate");
        stopButton.Content = Localization.T("AiImg.Stop");
        anchorLabel.Text = Localization.T("AiImg.AnchorLabel");
        zhDescLabel.Text = Localization.T("AiImg.ZhDescLabel");
        posEnLabel.Text = Localization.T("AiImg.PosEnLabel");
        negEnLabel.Text = Localization.T("AiImg.NegEnLabel");
        copyPosButton.Content = Localization.T("AiImg.CopyPos");
        copyPosMjButton.Content = Localization.T("AiImg.CopyPosMj");
        copyNegButton.Content = Localization.T("AiImg.CopyNeg");
        copyZhButton.Content = Localization.T("AiImg.CopyZh");
        copyAllButton.Content = Localization.T("AiImg.CopyAll");
        saveToCodexButton.Content = Localization.T("AiImg.SaveCodex");

        AutomationProperties.SetName(generateButton, Localization.T("AiImg.Generate"));
        AutomationProperties.SetName(stopButton, Localization.T("AiImg.Stop"));
        AutomationProperties.SetName(saveToCodexButton, Localization.T("AiImg.SaveCodex"));

        suppressEvents = true;
        try
        {
            subjectKindCombo.Items.Clear();
            subjectKindCombo.Items.Add(new OptionItem<AiImageSubjectKind>(AiImageSubjectKind.Character, Localization.T("AiImg.Kind.Character")));
            subjectKindCombo.Items.Add(new OptionItem<AiImageSubjectKind>(AiImageSubjectKind.MapPlace, Localization.T("AiImg.Kind.MapPlace")));
            subjectKindCombo.Items.Add(new OptionItem<AiImageSubjectKind>(AiImageSubjectKind.CodexPlace, Localization.T("AiImg.Kind.CodexPlace")));
            subjectKindCombo.Items.Add(new OptionItem<AiImageSubjectKind>(AiImageSubjectKind.SceneExcerpt, Localization.T("AiImg.Kind.SceneExcerpt")));
            subjectKindCombo.SelectedItem = subjectKindCombo.Items.OfType<OptionItem<AiImageSubjectKind>>().FirstOrDefault(i => i.Value == currentSubjectKind);

            artStyleCombo.Items.Clear();
            foreach (AiArtStyleInfo s in AiImagePromptGenerator.StylePresets)
                artStyleCombo.Items.Add(new OptionItem<AiArtStylePreset>(s.Preset, Localization.T(s.NameKey)));
            artStyleCombo.SelectedItem = artStyleCombo.Items.OfType<OptionItem<AiArtStylePreset>>().FirstOrDefault(i => i.Value == currentStyle);

            compositionCombo.Items.Clear();
            foreach (AiCompositionInfo c in AiImagePromptGenerator.CompositionPresets)
                compositionCombo.Items.Add(new OptionItem<AiCompositionPreset>(c.Preset, Localization.T(c.NameKey)));
            compositionCombo.SelectedItem = compositionCombo.Items.OfType<OptionItem<AiCompositionPreset>>().FirstOrDefault(i => i.Value == currentComposition);
        }
        finally
        {
            suppressEvents = false;
        }
    }

    private AiImagePromptInput BuildInput()
    {
        AiSettings s = getSettings();
        return new AiImagePromptInput
        {
            Book = book,
            SubjectKind = currentSubjectKind,
            CharacterCardId = (characterCombo.SelectedItem as CharacterOption)?.Card.Id,
            MapPlace = mapPlaceCombo.SelectedItem as AiMapPlaceOption,
            CodexPlace = codexPlaceCombo.SelectedItem as AiCodexPlaceOption,
            SceneChapter = sceneChapter,
            SceneExcerpt = sceneExcerptBox.Text,
            SceneStartOffset = sceneStartOffset,
            SceneLength = sceneLength,
            StylePreset = currentStyle,
            CompositionPreset = currentComposition,
            CustomDetailNote = customNoteBox.Text,
            Tier = s.Tier
        };
    }

    private AiImagePromptData BuildCurrentPromptData() => new()
    {
        CharacterAnchor = characterAnchorBox.Text.Trim(),
        VisualDescriptionZh = visualDescriptionZhBox.Text.Trim(),
        PositivePromptEn = positivePromptEnBox.Text.Trim(),
        NegativePromptEn = negativePromptEnBox.Text.Trim()
    };

    private void RefreshContextPreview()
    {
        string summary = AiImagePromptGenerator.BuildSubjectContextSummary(BuildInput(), out _);
        contextPreviewBox.Text = string.IsNullOrWhiteSpace(summary)
            ? Localization.T("AiImg.EmptyListHint")
            : summary;
    }

    private void SetGeneratingState(bool generating)
    {
        isGenerating = generating;
        generateButton.IsEnabled = !generating;
        stopButton.IsEnabled = generating;
    }

    private void SetStatus(string text, bool isError)
    {
        statusText.Text = text;
        statusText.Foreground = isError ? DangerBrush : MutedBrush;
    }

    private void CopyTextSafe(string? text)
    {
        string trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0) return;

        if (ClipboardHook != null)
        {
            ClipboardHook(trimmed);
            SetStatus(Localization.T("AiImg.Copied"), isError: false);
            return;
        }

        try
        {
            Clipboard.SetText(trimmed);
            SetStatus(Localization.T("AiImg.Copied"), isError: false);
        }
        catch (Exception ex) when (ex is ExternalException or SecurityException or UnauthorizedAccessException)
        {
            SetStatus(Localization.T("AiImg.CopyFailed", ex.Message), isError: true);
        }
    }

    private void OnLanguageChanged()
    {
        if (Dispatcher.CheckAccess()) ApplyLanguage();
        else Dispatcher.Invoke(ApplyLanguage);
    }
}

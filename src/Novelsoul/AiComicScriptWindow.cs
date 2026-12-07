using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Novelsoul;

/// <summary>
/// Non-modal per-book workbench for Skill 2: AI Comic Storyboard Script Generator.
/// Supports chapter/excerpt adaptation with tier-based long-text segmentation, character anchor injection,
/// editable Card &amp; Table views, single-shot image prompt generation, Codex archival ("📁 视觉与改编"
/// as StatTable or FormattedText with MemoSource jump), and TXT/CSV export.
/// </summary>
public sealed class AiComicScriptWindow : Window
{
    private sealed record OptionItem<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ChapterOption(Entry Entry, int Index)
    {
        public override string ToString() => $"{Index + 1}. {Entry.Title}";
    }

    private static readonly SolidColorBrush WindowBg = new(Color.FromRgb(0xF4, 0xF3, 0xEC));
    private static readonly SolidColorBrush SurfaceBg = new(Color.FromRgb(0xFA, 0xF9, 0xF4));
    private static readonly SolidColorBrush CardBg = new(Color.FromRgb(0xFF, 0xFD, 0xF8));
    private static readonly SolidColorBrush HeaderBg = new(Color.FromRgb(0xEE, 0xF3, 0xEC));
    private static readonly SolidColorBrush LineBrush = new(Color.FromRgb(0xD8, 0xDC, 0xD2));
    private static readonly SolidColorBrush MutedBrush = new(Color.FromRgb(0x58, 0x63, 0x5A));
    private static readonly SolidColorBrush AccentBrush = new(Color.FromRgb(0x2E, 0x5A, 0x44));
    private static readonly SolidColorBrush DangerBrush = new(Color.FromRgb(0xB8, 0x3B, 0x3B));

    private readonly Book book;
    private readonly Func<OllamaClient> getClient;
    private readonly Func<AiSettings> getSettings;
    private readonly Func<Entry?> getCurrentChapter;
    private readonly Func<(Entry? Chapter, string Excerpt, int? StartOffset, int? Length)> getEditorSelection;

    private readonly TextBlock sourceModeLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox sourceModeCombo = new() { Width = 140, Margin = new Thickness(0, 0, 8, 4) };
    private readonly TextBlock chapterLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox chapterCombo = new() { Width = 200, Margin = new Thickness(0, 0, 8, 4) };
    private readonly TextBlock styleLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox artStyleCombo = new() { Width = 130, Margin = new Thickness(0, 0, 8, 4) };
    private readonly Button generateButton = new() { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button cancelButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 4), IsEnabled = false };
    private readonly Button jumpSourceButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 0, 4) };

    private readonly ProgressBar progressBar = new() { Height = 8, Minimum = 0, Maximum = 1, Value = 0, Margin = new Thickness(0, 4, 0, 2) };
    private readonly TextBlock progressText = new() { FontSize = 11.5, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock anchorsText = new() { FontSize = 11, Foreground = AccentBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };

    private readonly Button cardViewButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 4, 4) };
    private readonly Button tableViewButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 8, 4) };
    private readonly Button addShotButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 10, 4) };
    private readonly TextBlock saveFormatLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox codexFormatCombo = new() { Width = 175, Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button saveToCodexButton = new() { Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button exportTxtButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button exportCsvButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 0, 4) };

    private readonly ScrollViewer workspaceScroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    private readonly StackPanel shotsHost = new() { Margin = new Thickness(2) };
    private readonly TextBlock statusText = new() { FontSize = 11.5, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

    private AiComicScript currentScript;
    private AiComicSourceMode sourceMode = AiComicSourceMode.Chapter;
    private AiArtStylePreset currentStyle = AiArtStylePreset.Anime2D;
    private AiComicCodexSaveFormat saveFormat = AiComicCodexSaveFormat.StatTable;
    private bool tableViewMode;
    private bool isGenerating;
    private bool suppressEvents;
    private CancellationTokenSource? activeCts;

    private Entry? selectionChapter;
    private string selectedExcerptText = "";
    private int? selectedStartOffset;
    private int? selectedLength;

    public AiComicScriptWindow(
        Book book,
        Func<OllamaClient> getClient,
        Func<AiSettings> getSettings,
        Func<Entry?> getCurrentChapter,
        Func<(Entry? Chapter, string Excerpt, int? StartOffset, int? Length)> getEditorSelection)
    {
        this.book = book;
        this.getClient = getClient;
        this.getSettings = getSettings;
        this.getCurrentChapter = getCurrentChapter;
        this.getEditorSelection = getEditorSelection;

        currentScript = new AiComicScript
        {
            BookId = book.Id,
            Title = $"{book.Title} · 漫剧分镜",
            PreferredStyle = currentStyle
        };

        Width = 1040;
        Height = 720;
        MinWidth = 740;
        MinHeight = 500;
        Background = WindowBg;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 12.5;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new Grid { Margin = new Thickness(12) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // source + generate + progress
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // view & export bar
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // shots workspace
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // status footer

        // Row 0: Source & Generation card
        var topCard = new Border
        {
            Background = CardBg,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 8)
        };
        var topStack = new StackPanel();
        var topRow = new WrapPanel { Orientation = Orientation.Horizontal };
        sourceModeCombo.SelectionChanged += (_, _) =>
        {
            if (suppressEvents) return;
            if (sourceModeCombo.SelectedItem is OptionItem<AiComicSourceMode> opt)
                SetSourceMode(opt.Value);
        };
        artStyleCombo.SelectionChanged += (_, _) =>
        {
            if (!suppressEvents && artStyleCombo.SelectedItem is OptionItem<AiArtStylePreset> opt)
            {
                currentStyle = opt.Value;
                currentScript.PreferredStyle = currentStyle;
            }
        };
        generateButton.Click += async (_, _) => await GenerateScriptAsync();
        cancelButton.Click += (_, _) => CancelGeneration();
        jumpSourceButton.Click += (_, _) => JumpToSourceChapter();

        topRow.Children.Add(sourceModeLabel);
        topRow.Children.Add(sourceModeCombo);
        topRow.Children.Add(chapterLabel);
        topRow.Children.Add(chapterCombo);
        topRow.Children.Add(styleLabel);
        topRow.Children.Add(artStyleCombo);
        topRow.Children.Add(generateButton);
        topRow.Children.Add(cancelButton);
        topRow.Children.Add(jumpSourceButton);
        topStack.Children.Add(topRow);
        topStack.Children.Add(progressBar);
        topStack.Children.Add(progressText);
        topStack.Children.Add(anchorsText);
        topCard.Child = topStack;
        Grid.SetRow(topCard, 0);
        root.Children.Add(topCard);

        // Row 1: View switch, add shot, archive & export
        var toolBar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        cardViewButton.Click += (_, _) => SetViewMode(tableMode: false);
        tableViewButton.Click += (_, _) => SetViewMode(tableMode: true);
        addShotButton.Click += (_, _) => AddEmptyShot();
        codexFormatCombo.SelectionChanged += (_, _) =>
        {
            if (!suppressEvents && codexFormatCombo.SelectedItem is OptionItem<AiComicCodexSaveFormat> opt)
                saveFormat = opt.Value;
        };
        saveToCodexButton.Click += (_, _) => SaveScriptToCodex();
        exportTxtButton.Click += (_, _) => ExportScript(isCsv: false);
        exportCsvButton.Click += (_, _) => ExportScript(isCsv: true);

        toolBar.Children.Add(cardViewButton);
        toolBar.Children.Add(tableViewButton);
        toolBar.Children.Add(addShotButton);
        toolBar.Children.Add(saveFormatLabel);
        toolBar.Children.Add(codexFormatCombo);
        toolBar.Children.Add(saveToCodexButton);
        toolBar.Children.Add(exportTxtButton);
        toolBar.Children.Add(exportCsvButton);
        Grid.SetRow(toolBar, 1);
        root.Children.Add(toolBar);

        // Row 2: Shots workspace
        var listBorder = new Border
        {
            Background = SurfaceBg,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6)
        };
        workspaceScroll.Content = shotsHost;
        listBorder.Child = workspaceScroll;
        Grid.SetRow(listBorder, 2);
        root.Children.Add(listBorder);

        // Row 3: Status footer
        Grid.SetRow(statusText, 3);
        root.Children.Add(statusText);

        Content = root;

        Localization.Changed += OnLanguageChanged;
        Closing += (_, _) => CancelGeneration();
        Closed += (_, _) =>
        {
            CancelGeneration();
            Localization.Changed -= OnLanguageChanged;
        };

        SyncChaptersFromBook();
        ApplyLanguage();
        RebuildShotsView();
        progressText.Text = Localization.T("AiComic.StatusReady");
    }

    public Guid BookId => book.Id;
    public AiComicScript CurrentScript => currentScript;
    public bool IsGenerating => isGenerating;
    public bool IsTableView => tableViewMode;

    // Public UI hooks for automated window checks
    public ComboBox SourceModeCombo => sourceModeCombo;
    public ComboBox ChapterCombo => chapterCombo;
    public ComboBox ArtStyleCombo => artStyleCombo;
    public ComboBox CodexFormatCombo => codexFormatCombo;
    public Button GenerateButton => generateButton;
    public Button CancelButton => cancelButton;
    public Button JumpSourceButton => jumpSourceButton;
    public Button CardViewButton => cardViewButton;
    public Button TableViewButton => tableViewButton;
    public Button AddShotButton => addShotButton;
    public Button SaveToCodexButton => saveToCodexButton;
    public Button ExportTxtButton => exportTxtButton;
    public Button ExportCsvButton => exportCsvButton;
    public ProgressBar ScriptProgressBar => progressBar;
    public TextBlock ProgressText => progressText;
    public StackPanel ShotsHost => shotsHost;
    public TextBlock StatusText => statusText;

    /// <summary>Optional test override for maximum characters per chunk to trigger deterministic multi-chunk tests.</summary>
    public int? MaxChunkCharsOverride { get; set; }

    /// <summary>Host callback to persist the book after saving into Codex. Returns null on success or error message.</summary>
    public Func<string?>? SaveBookRequested { get; set; }

    /// <summary>Notifies WriterWindow/MemoPanel/CodexWindow after a script or shot prompt is saved.</summary>
    public Action<Guid>? MemoSaved { get; set; }

    /// <summary>Host callback to jump back to the source chapter/excerpt in WriterWindow.</summary>
    public Action<Guid, string?, int?, int?>? JumpToSourceRequested { get; set; }

    /// <summary>Optional test seam for export file path selection (receives defaultFileName, extension).</summary>
    public Func<string, string, string?>? PickExportPath { get; set; }

    /// <summary>Optional test seam to capture clipboard text without touching OS clipboard.</summary>
    public Action<string>? ClipboardHook { get; set; }

    public void SyncChaptersFromBook()
    {
        suppressEvents = true;
        try
        {
            Guid? currentId = (chapterCombo.SelectedItem as ChapterOption)?.Entry.Id ?? getCurrentChapter()?.Id;
            chapterCombo.Items.Clear();
            List<Entry> chapters = book.Entries.Where(e => e.Kind == MemoModel.ChapterKind).ToList();
            for (int i = 0; i < chapters.Count; i++)
                chapterCombo.Items.Add(new ChapterOption(chapters[i], i));
            if (chapterCombo.Items.Count > 0)
            {
                ChapterOption? matched = currentId != null
                    ? chapterCombo.Items.OfType<ChapterOption>().FirstOrDefault(c => c.Entry.Id == currentId)
                    : null;
                chapterCombo.SelectedItem = matched ?? chapterCombo.Items[0];
            }
        }
        finally
        {
            suppressEvents = false;
        }
        UpdateJumpSourceButton();
    }

    public void LoadSelectionSource(Entry? chapter, string? excerpt, int? startOffset, int? length)
    {
        selectionChapter = chapter;
        selectedExcerptText = (excerpt ?? "").Trim();
        selectedStartOffset = startOffset;
        selectedLength = length;
        SetSourceMode(AiComicSourceMode.SelectedExcerpt);
    }

    public void SetSourceMode(AiComicSourceMode mode)
    {
        sourceMode = mode;
        suppressEvents = true;
        try
        {
            OptionItem<AiComicSourceMode>? item = sourceModeCombo.Items
                .OfType<OptionItem<AiComicSourceMode>>()
                .FirstOrDefault(i => i.Value == mode);
            if (item != null) sourceModeCombo.SelectedItem = item;
        }
        finally
        {
            suppressEvents = false;
        }
        chapterLabel.Visibility = mode == AiComicSourceMode.Chapter ? Visibility.Visible : Visibility.Collapsed;
        chapterCombo.Visibility = mode == AiComicSourceMode.Chapter ? Visibility.Visible : Visibility.Collapsed;
    }

    public void SetViewMode(bool tableMode)
    {
        tableViewMode = tableMode;
        UpdateViewToggleChrome();
        RebuildShotsView();
    }

    public async Task GenerateScriptAsync()
    {
        if (isGenerating) return;

        Entry? sourceChapter;
        string sourceText;
        int? startOffset = null;
        int? length = null;

        if (sourceMode == AiComicSourceMode.SelectedExcerpt)
        {
            if (string.IsNullOrWhiteSpace(selectedExcerptText))
            {
                (Entry? ch, string ex, int? s, int? l) = getEditorSelection();
                selectionChapter = ch;
                selectedExcerptText = (ex ?? "").Trim();
                selectedStartOffset = s;
                selectedLength = l;
            }
            sourceChapter = selectionChapter ?? getCurrentChapter();
            sourceText = selectedExcerptText;
            startOffset = selectedStartOffset;
            length = selectedLength;
        }
        else
        {
            sourceChapter = (chapterCombo.SelectedItem as ChapterOption)?.Entry ?? getCurrentChapter();
            sourceText = sourceChapter?.Text ?? "";
        }

        if (string.IsNullOrWhiteSpace(sourceText))
        {
            SetStatus(Localization.T("AiComic.StatusNoSource"), isError: true);
            return;
        }

        var cts = new CancellationTokenSource();
        activeCts = cts;
        SetGeneratingState(true);
        progressBar.Value = 0;
        progressBar.Maximum = 1;
        SetStatus(Localization.T("AiComic.ProgressChunk", 1, 1, 0), isError: false);

        try
        {
            AiComicScriptResult result = await AiComicScriptGenerator.GenerateScriptAsync(
                getClient(),
                getSettings(),
                book,
                sourceChapter,
                sourceText,
                sourceMode,
                startOffset,
                length,
                currentStyle,
                onProgress: p =>
                {
                    void ApplyProgress()
                    {
                        progressBar.Maximum = Math.Max(1, p.TotalChunks);
                        progressBar.Value = Math.Clamp(p.CompletedChunks, 0, Math.Max(1, p.TotalChunks));
                        if (p.IsCanceled)
                            progressText.Text = Localization.T("AiComic.ProgressCanceled", p.ShotsGenerated);
                        else if (!p.IsCompleted)
                            progressText.Text = Localization.T("AiComic.ProgressChunk",
                                Math.Min(p.CompletedChunks + 1, Math.Max(1, p.TotalChunks)),
                                Math.Max(1, p.TotalChunks),
                                p.ShotsGenerated);
                    }
                    if (Dispatcher.CheckAccess()) ApplyProgress();
                    else Dispatcher.Invoke(ApplyProgress);
                },
                maxChunkCharsOverride: MaxChunkCharsOverride,
                ct: cts.Token);

            if (result.Script != null)
            {
                currentScript = result.Script;
                RebuildShotsView();
                UpdateAnchorsDisplay();
                UpdateJumpSourceButton();
            }

            if (result.Success && result.Script != null)
            {
                string done = Localization.T("AiComic.ProgressDone",
                    result.Script.Shots.Count,
                    result.Script.TotalDurationSeconds,
                    result.Script.CharacterAnchors.Count);
                progressText.Text = done;
                SetStatus(string.IsNullOrWhiteSpace(result.WarningOrError) ? done : $"{done} ({result.WarningOrError})", isError: false);
            }
            else if (result.ErrorKind == AiErrorKind.Canceled)
            {
                string msg = Localization.T("AiComic.ProgressCanceled", currentScript.Shots.Count);
                progressText.Text = msg;
                SetStatus(msg, isError: false);
            }
            else
            {
                string err = result.WarningOrError ?? Localization.T("Ai.Err.InvalidResponse", "");
                progressText.Text = err;
                SetStatus(err, isError: true);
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

    public async Task GenerateShotPromptAsync(AiComicShot shot)
    {
        if (isGenerating || shot == null) return;

        var cts = new CancellationTokenSource();
        activeCts = cts;
        SetGeneratingState(true);
        SetStatus(Localization.T("AiComic.ShotGeneratingPrompt", shot.ShotNumber), isError: false);

        try
        {
            AiImagePromptResult res = await AiComicScriptGenerator.GenerateShotImagePromptAsync(
                getClient(), getSettings(), book, currentScript, shot, currentStyle, ct: cts.Token);

            if (res.Success && res.Data != null)
            {
                RebuildShotsView();
                SetStatus(Localization.T("AiComic.ShotPromptDone", shot.ShotNumber), isError: false);
            }
            else if (res.ErrorKind == AiErrorKind.Canceled)
            {
                SetStatus(Localization.T("AiImg.StatusCanceled"), isError: false);
            }
            else
            {
                SetStatus(res.WarningOrError ?? Localization.T("Ai.Err.InvalidResponse", ""), isError: true);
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

    public bool SaveScriptToCodex()
    {
        bool ok = AiComicScriptGenerator.SaveScriptToCodex(
            book, currentScript, saveFormat, SaveBookRequested, out Memo? memo, out string? error);

        if (!ok || memo == null)
        {
            SetStatus(Localization.T("AiImg.SaveFailed", error ?? ""), isError: true);
            return false;
        }

        MemoSaved?.Invoke(memo.Id);
        SetStatus(Localization.T("AiComic.SavedCodex", AiImagePromptGenerator.VisualAdaptationFolderName, memo.Title), isError: false);
        return true;
    }

    public bool ExportScript(bool isCsv)
    {
        if (currentScript.Shots.Count == 0)
        {
            SetStatus(Localization.T("AiComic.NoShotsToSave"), isError: true);
            return false;
        }

        string ext = isCsv ? ".csv" : ".txt";
        string safeBase = SanitizeFileName(string.IsNullOrWhiteSpace(currentScript.Title) ? book.Title : currentScript.Title);
        string defaultName = safeBase + ext;

        string? path;
        if (PickExportPath != null)
        {
            path = PickExportPath(defaultName, ext);
        }
        else
        {
            var dlg = new SaveFileDialog
            {
                Filter = Localization.T(isCsv ? "AiComic.ExportCsvFilter" : "AiComic.ExportTxtFilter"),
                DefaultExt = ext,
                AddExtension = true,
                OverwritePrompt = true,
                FileName = defaultName
            };
            path = dlg.ShowDialog(this) == true ? dlg.FileName : null;
        }
        if (string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            if (isCsv) AiComicScriptGenerator.ExportCsv(path, currentScript);
            else AiComicScriptGenerator.ExportPlainText(path, currentScript);
            SetStatus(Localization.T("AiComic.ExportDone", path), isError: false);
            return true;
        }
        catch (Exception ex)
        {
            SetStatus(Localization.T("AiComic.ExportFailed", ex.Message), isError: true);
            return false;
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

    public void ApplyLanguage()
    {
        Title = Localization.T("AiComic.Title", book.Title);
        sourceModeLabel.Text = Localization.T("AiComic.SourceMode");
        chapterLabel.Text = Localization.T("AiComic.Chapter");
        styleLabel.Text = Localization.T("AiImg.Style");
        generateButton.Content = Localization.T("AiComic.Generate");
        cancelButton.Content = Localization.T("AiComic.Cancel");
        jumpSourceButton.Content = Localization.T("AiComic.JumpSource");
        cardViewButton.Content = Localization.T("AiComic.ViewCards");
        tableViewButton.Content = Localization.T("AiComic.ViewTable");
        addShotButton.Content = Localization.T("AiComic.AddShot");
        saveFormatLabel.Text = Localization.T("AiComic.SaveFormat");
        saveToCodexButton.Content = Localization.T("AiComic.SaveCodex");
        exportTxtButton.Content = Localization.T("AiComic.ExportTxt");
        exportCsvButton.Content = Localization.T("AiComic.ExportCsv");

        AutomationProperties.SetName(generateButton, Localization.T("AiComic.Generate"));
        AutomationProperties.SetName(cancelButton, Localization.T("AiComic.Cancel"));
        AutomationProperties.SetName(saveToCodexButton, Localization.T("AiComic.SaveCodex"));
        AutomationProperties.SetName(exportTxtButton, Localization.T("AiComic.ExportTxt"));
        AutomationProperties.SetName(exportCsvButton, Localization.T("AiComic.ExportCsv"));

        suppressEvents = true;
        try
        {
            sourceModeCombo.Items.Clear();
            sourceModeCombo.Items.Add(new OptionItem<AiComicSourceMode>(AiComicSourceMode.Chapter, Localization.T("AiComic.Mode.Chapter")));
            sourceModeCombo.Items.Add(new OptionItem<AiComicSourceMode>(AiComicSourceMode.SelectedExcerpt, Localization.T("AiComic.Mode.Selection")));
            sourceModeCombo.SelectedItem = sourceModeCombo.Items.OfType<OptionItem<AiComicSourceMode>>().FirstOrDefault(i => i.Value == sourceMode);

            artStyleCombo.Items.Clear();
            foreach (AiArtStyleInfo s in AiImagePromptGenerator.StylePresets)
                artStyleCombo.Items.Add(new OptionItem<AiArtStylePreset>(s.Preset, Localization.T(s.NameKey)));
            artStyleCombo.SelectedItem = artStyleCombo.Items.OfType<OptionItem<AiArtStylePreset>>().FirstOrDefault(i => i.Value == currentStyle);

            codexFormatCombo.Items.Clear();
            codexFormatCombo.Items.Add(new OptionItem<AiComicCodexSaveFormat>(AiComicCodexSaveFormat.StatTable, Localization.T("AiComic.Format.StatTable")));
            codexFormatCombo.Items.Add(new OptionItem<AiComicCodexSaveFormat>(AiComicCodexSaveFormat.FormattedText, Localization.T("AiComic.Format.Text")));
            codexFormatCombo.SelectedItem = codexFormatCombo.Items.OfType<OptionItem<AiComicCodexSaveFormat>>().FirstOrDefault(i => i.Value == saveFormat);
        }
        finally
        {
            suppressEvents = false;
        }

        UpdateViewToggleChrome();
        UpdateAnchorsDisplay();
        RebuildShotsView();
    }

    private void RebuildShotsView()
    {
        shotsHost.Children.Clear();
        currentScript.RenumberShots();

        if (currentScript.Shots.Count == 0)
        {
            shotsHost.Children.Add(new TextBlock
            {
                Text = Localization.T("AiComic.EmptyShots"),
                Foreground = MutedBrush,
                Margin = new Thickness(8, 12, 8, 12),
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        if (tableViewMode)
            shotsHost.Children.Add(BuildTableView());
        else
            BuildCardsView();
    }

    private void BuildCardsView()
    {
        for (int i = 0; i < currentScript.Shots.Count; i++)
        {
            int idx = i;
            AiComicShot shot = currentScript.Shots[idx];
            var card = new Border
            {
                Background = CardBg,
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var stack = new StackPanel();

            // Header bar: shot number, scale, camera, duration + action buttons
            var header = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 6) };
            var rightTools = new WrapPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(rightTools, Dock.Right);

            var genPromptBtn = new Button
            {
                Content = Localization.T("AiComic.ShotGenPrompt"),
                Padding = new Thickness(8, 2, 8, 2),
                FontSize = 11,
                Margin = new Thickness(0, 0, 4, 0),
                Tag = "GenerateShotPrompt",
                DataContext = shot,
                IsEnabled = !isGenerating
            };
            genPromptBtn.Click += async (_, _) => await GenerateShotPromptAsync(shot);

            var upBtn = new Button
            {
                Content = Localization.T("AiComic.MoveUp"),
                Padding = new Thickness(6, 2, 6, 2),
                FontSize = 11,
                Margin = new Thickness(0, 0, 4, 0),
                IsEnabled = idx > 0
            };
            upBtn.Click += (_, _) => MoveShot(idx, -1);

            var downBtn = new Button
            {
                Content = Localization.T("AiComic.MoveDown"),
                Padding = new Thickness(6, 2, 6, 2),
                FontSize = 11,
                Margin = new Thickness(0, 0, 4, 0),
                IsEnabled = idx < currentScript.Shots.Count - 1
            };
            downBtn.Click += (_, _) => MoveShot(idx, 1);

            var delBtn = new Button
            {
                Content = Localization.T("AiComic.DeleteShot"),
                Padding = new Thickness(6, 2, 6, 2),
                FontSize = 11,
                Foreground = DangerBrush
            };
            delBtn.Click += (_, _) => DeleteShot(idx);

            rightTools.Children.Add(genPromptBtn);
            rightTools.Children.Add(upBtn);
            rightTools.Children.Add(downBtn);
            rightTools.Children.Add(delBtn);
            header.Children.Add(rightTools);

            var leftMeta = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            leftMeta.Children.Add(new TextBlock
            {
                Text = Localization.T("AiComic.ShotHeader", shot.ShotNumber),
                FontWeight = FontWeights.SemiBold,
                Foreground = AccentBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });

            leftMeta.Children.Add(MakeInlineLabel(Localization.T("AiComic.Col.Scale")));
            var scaleBox = new TextBox { Text = shot.ShotScale, Width = 72, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 8, 0), Tag = "ShotScale", DataContext = shot };
            scaleBox.TextChanged += (_, _) => shot.ShotScale = scaleBox.Text;
            leftMeta.Children.Add(scaleBox);

            leftMeta.Children.Add(MakeInlineLabel(Localization.T("AiComic.Col.Camera")));
            var cameraBox = new TextBox { Text = shot.CameraMovement, Width = 96, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 8, 0), Tag = "ShotCamera", DataContext = shot };
            cameraBox.TextChanged += (_, _) => shot.CameraMovement = cameraBox.Text;
            leftMeta.Children.Add(cameraBox);

            leftMeta.Children.Add(MakeInlineLabel(Localization.T("AiComic.Col.Duration")));
            var durBox = new TextBox { Text = shot.DurationSeconds.ToString(CultureInfo.InvariantCulture), Width = 44, Padding = new Thickness(4, 2, 4, 2), Tag = "ShotDuration", DataContext = shot };
            durBox.TextChanged += (_, _) =>
            {
                if (int.TryParse(durBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sec) && sec > 0)
                    shot.DurationSeconds = Math.Clamp(sec, 1, 120);
            };
            leftMeta.Children.Add(durBox);
            header.Children.Add(leftMeta);
            stack.Children.Add(header);

            // Body 2-column grid for the 5 text fields
            var bodyGrid = new Grid();
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var leftCol = new StackPanel();
            leftCol.Children.Add(MakeLabeledEditor(Localization.T("AiComic.Col.Visual"), shot.VisualDescription, v => shot.VisualDescription = v, "ShotVisual", shot, 48));
            leftCol.Children.Add(MakeLabeledEditor(Localization.T("AiComic.Col.Action"), shot.CharactersAndAction, v => shot.CharactersAndAction = v, "ShotAction", shot, 42));
            leftCol.Children.Add(MakeLabeledEditor(Localization.T("AiComic.Col.Sound"), shot.SoundBgm, v => shot.SoundBgm = v, "ShotSound", shot, 30));
            Grid.SetColumn(leftCol, 0);
            bodyGrid.Children.Add(leftCol);

            var rightCol = new StackPanel();
            rightCol.Children.Add(MakeLabeledEditor(Localization.T("AiComic.Col.Dialogue"), shot.Dialogue, v => shot.Dialogue = v, "ShotDialogue", shot, 48));
            rightCol.Children.Add(MakeLabeledEditor(Localization.T("AiComic.Col.Narration"), shot.Narration, v => shot.Narration = v, "ShotNarration", shot, 48));
            Grid.SetColumn(rightCol, 2);
            bodyGrid.Children.Add(rightCol);
            stack.Children.Add(bodyGrid);

            // Generated single-shot image prompt panel (if generated)
            if (shot.GeneratedImagePrompt is { } prompt)
            {
                var promptBox = new Border
                {
                    Background = HeaderBg,
                    BorderBrush = LineBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(8, 6, 8, 6),
                    Margin = new Thickness(0, 6, 0, 0)
                };
                var pStack = new StackPanel();
                var pBar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                pBar.Children.Add(new TextBlock
                {
                    Text = Localization.T("AiComic.Col.Prompt"),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = AccentBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                });
                var copyShotPos = new Button { Content = Localization.T("AiImg.CopyPos"), Padding = new Thickness(6, 1, 6, 1), FontSize = 10.5, Margin = new Thickness(0, 0, 4, 0) };
                copyShotPos.Click += (_, _) => CopyTextSafe(prompt.PositivePromptEn);
                var saveShotBtn = new Button { Content = Localization.T("AiComic.ShotSavePrompt"), Padding = new Thickness(6, 1, 6, 1), FontSize = 10.5 };
                saveShotBtn.Click += (_, _) => SaveSingleShotPromptToCodex(shot, prompt);
                pBar.Children.Add(copyShotPos);
                pBar.Children.Add(saveShotBtn);
                pStack.Children.Add(pBar);

                pStack.Children.Add(MakeLabeledEditor(Localization.T("AiImg.PosEnLabel"), prompt.PositivePromptEn, v => prompt.PositivePromptEn = v, "ShotPromptPos", shot, 38));
                pStack.Children.Add(MakeLabeledEditor(Localization.T("AiImg.NegEnLabel"), prompt.NegativePromptEn, v => prompt.NegativePromptEn = v, "ShotPromptNeg", shot, 28));
                promptBox.Child = pStack;
                stack.Children.Add(promptBox);
            }

            card.Child = stack;
            shotsHost.Children.Add(card);
        }
    }

    private Grid BuildTableView()
    {
        var grid = new Grid { Background = CardBg };
        (string Header, double Width)[] cols =
        {
            (Localization.T("AiComic.Col.ShotNo"), 46),
            (Localization.T("AiComic.Col.Scale"), 64),
            (Localization.T("AiComic.Col.Camera"), 82),
            (Localization.T("AiComic.Col.Visual"), 190),
            (Localization.T("AiComic.Col.Action"), 150),
            (Localization.T("AiComic.Col.Dialogue"), 140),
            (Localization.T("AiComic.Col.Narration"), 130),
            (Localization.T("AiComic.Col.Sound"), 110),
            (Localization.T("AiComic.Col.Duration"), 54),
            (Localization.T("AiComic.Col.Prompt"), 150)
        };

        foreach ((_, double w) in cols)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });

        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int c = 0; c < cols.Length; c++)
        {
            var hdr = new Border
            {
                Background = HeaderBg,
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(c == 0 ? 1 : 0, 1, 1, 1),
                Padding = new Thickness(5, 4, 5, 4),
                Child = new TextBlock { Text = cols[c].Header, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = AccentBrush }
            };
            Grid.SetRow(hdr, 0);
            Grid.SetColumn(hdr, c);
            grid.Children.Add(hdr);
        }

        for (int r = 0; r < currentScript.Shots.Count; r++)
        {
            AiComicShot shot = currentScript.Shots[r];
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int rowIdx = r + 1;

            var numCell = new Border
            {
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(1, 0, 1, 1),
                Padding = new Thickness(4),
                Child = new TextBlock
                {
                    Text = shot.ShotNumber.ToString(CultureInfo.InvariantCulture),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = FontWeights.SemiBold
                }
            };
            Grid.SetRow(numCell, rowIdx);
            Grid.SetColumn(numCell, 0);
            grid.Children.Add(numCell);

            AddTableEditCell(grid, rowIdx, 1, shot.ShotScale, v => shot.ShotScale = v, "ShotScale", shot);
            AddTableEditCell(grid, rowIdx, 2, shot.CameraMovement, v => shot.CameraMovement = v, "ShotCamera", shot);
            AddTableEditCell(grid, rowIdx, 3, shot.VisualDescription, v => shot.VisualDescription = v, "ShotVisual", shot);
            AddTableEditCell(grid, rowIdx, 4, shot.CharactersAndAction, v => shot.CharactersAndAction = v, "ShotAction", shot);
            AddTableEditCell(grid, rowIdx, 5, shot.Dialogue, v => shot.Dialogue = v, "ShotDialogue", shot);
            AddTableEditCell(grid, rowIdx, 6, shot.Narration, v => shot.Narration = v, "ShotNarration", shot);
            AddTableEditCell(grid, rowIdx, 7, shot.SoundBgm, v => shot.SoundBgm = v, "ShotSound", shot);
            AddTableEditCell(grid, rowIdx, 8, shot.DurationSeconds.ToString(CultureInfo.InvariantCulture), v =>
            {
                if (int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sec) && sec > 0)
                    shot.DurationSeconds = Math.Clamp(sec, 1, 120);
            }, "ShotDuration", shot);

            // Column 9: Single-shot image prompt button + summary
            var promptPanel = new StackPanel { Margin = new Thickness(3) };
            var genBtn = new Button
            {
                Content = Localization.T("AiComic.ShotGenPrompt"),
                FontSize = 10.5,
                Padding = new Thickness(5, 2, 5, 2),
                Tag = "GenerateShotPrompt",
                DataContext = shot,
                IsEnabled = !isGenerating
            };
            genBtn.Click += async (_, _) => await GenerateShotPromptAsync(shot);
            promptPanel.Children.Add(genBtn);
            if (shot.GeneratedImagePrompt != null && !string.IsNullOrWhiteSpace(shot.GeneratedImagePrompt.PositivePromptEn))
            {
                promptPanel.Children.Add(new TextBlock
                {
                    Text = shot.GeneratedImagePrompt.PositivePromptEn,
                    FontSize = 10.5,
                    Foreground = MutedBrush,
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 46,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 3, 0, 0)
                });
            }
            var promptCell = new Border
            {
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(0, 0, 1, 1),
                Child = promptPanel
            };
            Grid.SetRow(promptCell, rowIdx);
            Grid.SetColumn(promptCell, 9);
            grid.Children.Add(promptCell);
        }

        return grid;
    }

    private static void AddTableEditCell(Grid grid, int row, int col, string initial, Action<string> setter, string tag, AiComicShot shot)
    {
        var box = new TextBox
        {
            Text = initial ?? "",
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            FontSize = 11.5,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(0, 0, 1, 1),
            Padding = new Thickness(4, 3, 4, 3),
            Background = CardBg,
            Tag = tag,
            DataContext = shot
        };
        box.TextChanged += (_, _) => setter(box.Text);
        Grid.SetRow(box, row);
        Grid.SetColumn(box, col);
        grid.Children.Add(box);
    }

    private static FrameworkElement MakeLabeledEditor(string label, string value, Action<string> onChange, string tag, AiComicShot shot, double minHeight)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 5) };
        panel.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = MutedBrush, Margin = new Thickness(0, 0, 0, 1) });
        var box = new TextBox
        {
            Text = value ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = minHeight,
            MaxHeight = 110,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(5, 3, 5, 3),
            FontSize = 12,
            Tag = tag,
            DataContext = shot
        };
        box.TextChanged += (_, _) => onChange(box.Text);
        panel.Children.Add(box);
        return panel;
    }

    private static TextBlock MakeInlineLabel(string text) => new()
    {
        Text = text + "：",
        FontSize = 11.5,
        Foreground = MutedBrush,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 3, 0)
    };

    private void AddEmptyShot()
    {
        currentScript.Shots.Add(new AiComicShot
        {
            ShotNumber = currentScript.Shots.Count + 1,
            ShotScale = "中景",
            CameraMovement = "固定",
            DurationSeconds = 4
        });
        currentScript.RenumberShots();
        RebuildShotsView();
    }

    private void MoveShot(int idx, int delta)
    {
        int target = idx + delta;
        if (idx < 0 || target < 0 || target >= currentScript.Shots.Count) return;
        (currentScript.Shots[idx], currentScript.Shots[target]) = (currentScript.Shots[target], currentScript.Shots[idx]);
        currentScript.RenumberShots();
        RebuildShotsView();
    }

    private void DeleteShot(int idx)
    {
        if (idx < 0 || idx >= currentScript.Shots.Count) return;
        currentScript.Shots.RemoveAt(idx);
        currentScript.RenumberShots();
        RebuildShotsView();
    }

    private void SaveSingleShotPromptToCodex(AiComicShot shot, AiImagePromptData prompt)
    {
        Entry? ch = currentScript.SourceEntryId is { } eid ? book.Entries.FirstOrDefault(e => e.Id == eid) : null;
        var input = new AiImagePromptInput
        {
            Book = book,
            SubjectKind = AiImageSubjectKind.SceneExcerpt,
            SceneChapter = ch,
            SceneExcerpt = shot.VisualDescription,
            SceneStartOffset = currentScript.SourceStartOffset,
            SceneLength = currentScript.SourceLength,
            StylePreset = currentStyle,
            CompositionPreset = AiComicScriptGenerator.InferCompositionForShotScale(shot.ShotScale),
            Tier = getSettings().Tier
        };
        string title = $"{currentScript.Title} · 第{shot.ShotNumber}镜提示词";
        bool ok = AiImagePromptGenerator.SaveToCodex(book, prompt, input, SaveBookRequested, out Memo? memo, out string? error, title);
        if (!ok || memo == null)
        {
            SetStatus(Localization.T("AiImg.SaveFailed", error ?? ""), isError: true);
            return;
        }
        MemoSaved?.Invoke(memo.Id);
        SetStatus(Localization.T("AiImg.SavedToCodex", AiImagePromptGenerator.VisualAdaptationFolderName, memo.Title), isError: false);
    }

    private void JumpToSourceChapter()
    {
        Guid? entryId = currentScript.SourceEntryId ?? (chapterCombo.SelectedItem as ChapterOption)?.Entry.Id;
        if (entryId is not { } id) return;
        JumpToSourceRequested?.Invoke(id, currentScript.SourceExcerpt, currentScript.SourceStartOffset, currentScript.SourceLength);
    }

    private void UpdateJumpSourceButton()
    {
        Guid? entryId = currentScript.SourceEntryId ?? (chapterCombo.SelectedItem as ChapterOption)?.Entry.Id;
        jumpSourceButton.IsEnabled = entryId != null && book.Entries.Any(e => e.Id == entryId.Value);
    }

    private void UpdateAnchorsDisplay()
    {
        if (currentScript.CharacterAnchors.Count == 0)
            anchorsText.Text = Localization.T("AiComic.AnchorsNone");
        else
            anchorsText.Text = Localization.T("AiComic.AnchorsSummary",
                string.Join("、", currentScript.CharacterAnchors.Select(a => a.Name)));
    }

    private void UpdateViewToggleChrome()
    {
        cardViewButton.FontWeight = !tableViewMode ? FontWeights.SemiBold : FontWeights.Normal;
        tableViewButton.FontWeight = tableViewMode ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private void SetGeneratingState(bool generating)
    {
        isGenerating = generating;
        generateButton.IsEnabled = !generating;
        cancelButton.IsEnabled = generating;
        RebuildShotsView();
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

    private static string SanitizeFileName(string raw)
    {
        char[] invalid = System.IO.Path.GetInvalidFileNameChars();
        var sb = new System.Text.StringBuilder(raw.Length);
        foreach (char ch in raw)
            sb.Append(invalid.Contains(ch) ? '_' : ch);
        string cleaned = sb.ToString().Trim();
        return cleaned.Length == 0 ? "storyboard" : cleaned;
    }

    private void OnLanguageChanged()
    {
        if (Dispatcher.CheckAccess()) ApplyLanguage();
        else Dispatcher.Invoke(ApplyLanguage);
    }
}

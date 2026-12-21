using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Single-book training dataset export &amp; custom Ollama model guide window (DSH Task 23).
/// Strictly read-only: never modifies the active book, entries, or shelf JSON files.
/// </summary>
public sealed class AiDatasetExportWindow : Window
{
    private readonly Book book;
    private readonly AiSettings settings;
    private readonly string? skillsRootDir;

    private readonly TextBlock subtitleText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) };

    private readonly TextBlock formatSectionLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 4, 0, 4) };
    private readonly RadioButton shareGptRadio = new() { GroupName = "DatasetFormat", IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
    private readonly RadioButton alpacaRadio = new() { GroupName = "DatasetFormat", Margin = new Thickness(0, 2, 0, 6) };

    private readonly TextBlock categoriesSectionLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 4) };
    private readonly CheckBox charactersCheck = new() { IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
    private readonly CheckBox relationsCheck = new() { IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
    private readonly CheckBox codexCheck = new() { IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
    private readonly CheckBox visualCheck = new() { IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
    private readonly CheckBox provenanceCheck = new() { IsChecked = true, Margin = new Thickness(0, 2, 0, 6) };

    private readonly TextBlock summaryCountText = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) };
    private readonly TextBlock noSamplesWarningText = new() { Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B)), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6), Visibility = Visibility.Collapsed };

    private readonly TextBlock previewSectionLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 4) };
    private readonly TextBox previewBox = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        FontFamily = new FontFamily("Consolas"),
        FontSize = 11.5,
        Height = 165,
        Padding = new Thickness(8)
    };

    private readonly CheckBox generateModelfileCheck = new() { IsChecked = true, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) };
    private readonly TextBlock baseModelLabel = new() { FontSize = 12, Margin = new Thickness(0, 2, 0, 2) };
    private readonly TextBox baseModelBox = new() { Padding = new Thickness(6, 4, 6, 4) };
    private readonly TextBlock customModelLabel = new() { FontSize = 12, Margin = new Thickness(0, 6, 0, 2) };
    private readonly TextBox customModelBox = new() { Padding = new Thickness(6, 4, 6, 4) };
    private readonly TextBlock ggufPathLabel = new() { FontSize = 12, Margin = new Thickness(0, 6, 0, 2) };
    private readonly TextBox ggufPathBox = new() { Padding = new Thickness(6, 4, 6, 4) };
    private readonly TextBlock commandLabel = new() { FontSize = 12, Margin = new Thickness(0, 6, 0, 2) };
    private readonly TextBox commandBox = new() { IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(6, 4, 6, 4) };
    private readonly Button copyCommandButton = new() { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0) };

    private readonly TextBlock guideTitleText = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock guideBodyText = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };

    private readonly TextBlock statusText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button exportButton = new() { Padding = new Thickness(14, 6, 14, 6), IsDefault = true };
    private readonly Button closeButton = new() { Padding = new Thickness(12, 6, 12, 6), IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };

    private AiDatasetBuildResult? currentResult;
    private bool isClosing;

    public AiDatasetExportWindow(Book book, AiSettings currentSettings, string? skillsRootDir = null)
    {
        this.book = book ?? throw new ArgumentNullException(nameof(book));
        settings = (currentSettings ?? new AiSettings()).Clone();
        this.skillsRootDir = skillsRootDir;

        Width = 720;
        Height = 760;
        MinWidth = 580;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;

        var root = new Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var stack = new StackPanel();
        scroll.Content = stack;
        Grid.SetRow(scroll, 0);
        root.Children.Add(scroll);

        subtitleText.Foreground = Theme("Muted");
        stack.Children.Add(subtitleText);

        // Format card
        var formatCard = CreateCard();
        var formatStack = new StackPanel();
        formatSectionLabel.Foreground = Theme("Accent");
        shareGptRadio.Checked += (_, _) => RefreshPreview();
        alpacaRadio.Checked += (_, _) => RefreshPreview();
        formatStack.Children.Add(formatSectionLabel);
        formatStack.Children.Add(shareGptRadio);
        formatStack.Children.Add(alpacaRadio);
        formatCard.Child = formatStack;
        stack.Children.Add(formatCard);

        // Categories card
        var catCard = CreateCard();
        catCard.Margin = new Thickness(0, 8, 0, 0);
        var catStack = new StackPanel();
        categoriesSectionLabel.Foreground = Theme("Accent");
        charactersCheck.Checked += (_, _) => RefreshPreview();
        charactersCheck.Unchecked += (_, _) => RefreshPreview();
        relationsCheck.Checked += (_, _) => RefreshPreview();
        relationsCheck.Unchecked += (_, _) => RefreshPreview();
        codexCheck.Checked += (_, _) => RefreshPreview();
        codexCheck.Unchecked += (_, _) => RefreshPreview();
        visualCheck.Checked += (_, _) => RefreshPreview();
        visualCheck.Unchecked += (_, _) => RefreshPreview();
        provenanceCheck.Checked += (_, _) => RefreshPreview();
        provenanceCheck.Unchecked += (_, _) => RefreshPreview();

        catStack.Children.Add(categoriesSectionLabel);
        catStack.Children.Add(charactersCheck);
        catStack.Children.Add(relationsCheck);
        catStack.Children.Add(codexCheck);
        catStack.Children.Add(visualCheck);
        catStack.Children.Add(provenanceCheck);
        catStack.Children.Add(summaryCountText);
        catStack.Children.Add(noSamplesWarningText);
        catCard.Child = catStack;
        stack.Children.Add(catCard);

        // Preview
        previewSectionLabel.Foreground = Theme("Accent");
        previewBox.Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF6, 0xF0));
        previewBox.BorderBrush = Theme("Line");
        stack.Children.Add(previewSectionLabel);
        stack.Children.Add(previewBox);

        // Modelfile section
        var mfCard = CreateCard();
        mfCard.Margin = new Thickness(0, 10, 0, 0);
        var mfStack = new StackPanel();
        generateModelfileCheck.Checked += (_, _) => UpdateModelfileControlsState();
        generateModelfileCheck.Unchecked += (_, _) => UpdateModelfileControlsState();
        mfStack.Children.Add(generateModelfileCheck);

        baseModelBox.Text = string.IsNullOrWhiteSpace(settings.Model) ? "qwen3:8b" : settings.Model.Trim();
        customModelBox.Text = AiDatasetExporter.SanitizeModelName("novelsoul-" + book.Title, "novelsoul-custom");
        ggufPathBox.Text = "./novelsoul-lora-q4_k_m.gguf";
        baseModelBox.TextChanged += (_, _) => UpdateCommandPreview();
        customModelBox.TextChanged += (_, _) => UpdateCommandPreview();
        ggufPathBox.TextChanged += (_, _) => UpdateCommandPreview();

        mfStack.Children.Add(baseModelLabel);
        mfStack.Children.Add(baseModelBox);
        mfStack.Children.Add(customModelLabel);
        mfStack.Children.Add(customModelBox);
        mfStack.Children.Add(ggufPathLabel);
        mfStack.Children.Add(ggufPathBox);
        mfStack.Children.Add(commandLabel);

        var cmdRow = new DockPanel { LastChildFill = true };
        copyCommandButton.Click += (_, _) => CopyCommand();
        DockPanel.SetDock(copyCommandButton, Dock.Right);
        cmdRow.Children.Add(copyCommandButton);
        commandBox.Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF6, 0xF0));
        cmdRow.Children.Add(commandBox);
        mfStack.Children.Add(cmdRow);
        mfCard.Child = mfStack;
        stack.Children.Add(mfCard);

        // Guide card
        var guideCard = CreateCard();
        guideCard.Margin = new Thickness(0, 10, 0, 4);
        var guideStack = new StackPanel();
        guideTitleText.Foreground = Theme("Accent");
        guideBodyText.Foreground = Theme("Muted");
        guideStack.Children.Add(guideTitleText);
        guideStack.Children.Add(guideBodyText);
        guideCard.Child = guideStack;
        stack.Children.Add(guideCard);

        // Footer
        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 12, 0, 0) };
        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        exportButton.Click += (_, _) => ExportWithSaveDialog();
        closeButton.Click += (_, _) => Close();
        btnRow.Children.Add(exportButton);
        btnRow.Children.Add(closeButton);
        DockPanel.SetDock(btnRow, Dock.Right);
        footer.Children.Add(btnRow);
        statusText.Foreground = Theme("Muted");
        footer.Children.Add(statusText);
        Grid.SetRow(footer, 1);
        root.Children.Add(footer);

        ApplyLanguage();
        RefreshPreview();
        UpdateModelfileControlsState();
        UpdateCommandPreview();

        Localization.Changed += OnLanguageChanged;
        Closed += (_, _) =>
        {
            isClosing = true;
            Localization.Changed -= OnLanguageChanged;
        };
    }

    public Guid BookId => book.Id;
    public RadioButton ShareGptRadio => shareGptRadio;
    public RadioButton AlpacaRadio => alpacaRadio;
    public CheckBox CharactersCheck => charactersCheck;
    public CheckBox RelationsCheck => relationsCheck;
    public CheckBox CodexCheck => codexCheck;
    public CheckBox VisualCheck => visualCheck;
    public CheckBox ProvenanceCheck => provenanceCheck;
    public TextBlock SummaryCountText => summaryCountText;
    public TextBlock NoSamplesWarningText => noSamplesWarningText;
    public TextBox PreviewBox => previewBox;
    public CheckBox GenerateModelfileCheck => generateModelfileCheck;
    public TextBox BaseModelBox => baseModelBox;
    public TextBox CustomModelBox => customModelBox;
    public TextBox GgufPathBox => ggufPathBox;
    public TextBox CommandBox => commandBox;
    public Button ExportButton => exportButton;
    public Button CloseButton => closeButton;
    public TextBlock StatusText => statusText;

    public AiDatasetExportOptions BuildOptions() => new()
    {
        Format = alpacaRadio.IsChecked == true ? AiDatasetFormat.AlpacaJsonl : AiDatasetFormat.ShareGptJsonl,
        IncludeCharacters = charactersCheck.IsChecked == true,
        IncludeRelations = relationsCheck.IsChecked == true,
        IncludeCodex = codexCheck.IsChecked == true,
        IncludeVisualAndStoryboard = visualCheck.IsChecked == true,
        IncludeProvenance = provenanceCheck.IsChecked == true,
        SkillsRootDir = skillsRootDir
    };

    public void RefreshPreview()
    {
        if (isClosing) return;

        AiDatasetExportOptions opts = BuildOptions();
        AiDatasetBuildResult result = AiDatasetExporter.BuildSamples(book, opts);
        currentResult = result;

        UpdateCategoryLabels(result.CategoryCounts);
        summaryCountText.Text = T("Ai23.Export.SummaryCount", result.Samples.Count);

        bool hasSamples = result.Samples.Count > 0;
        exportButton.IsEnabled = hasSamples;
        noSamplesWarningText.Visibility = hasSamples ? Visibility.Collapsed : Visibility.Visible;

        if (!hasSamples)
        {
            previewBox.Text = T("Ai23.Export.PreviewEmpty");
            return;
        }

        IReadOnlyList<string> lines = AiDatasetExporter.FormatJsonlLines(result.Samples.Take(5).ToList(), opts.Format);
        var sb = new StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            sb.Append("// ").Append(i + 1).Append(". ").AppendLine(result.Samples[i].PreviewTitle);
            sb.AppendLine(lines[i]);
            if (i + 1 < lines.Count) sb.AppendLine();
        }
        previewBox.Text = sb.ToString().TrimEnd();
    }

    public bool ExportToPath(string jsonlPath, out string? error)
    {
        AiDatasetExportOptions opts = BuildOptions();
        if (!AiDatasetExporter.ExportToFile(book, opts, jsonlPath, out AiDatasetBuildResult result, out error))
        {
            statusText.Text = T("Ai23.Export.Failed", error ?? "");
            statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B));
            return false;
        }

        if (generateModelfileCheck.IsChecked == true)
        {
            string? dir = Path.GetDirectoryName(Path.GetFullPath(jsonlPath));
            string modelfilePath = string.IsNullOrEmpty(dir) ? "Modelfile" : Path.Combine(dir, "Modelfile");
            AiModelfileResult mf = BuildModelfileResult();
            if (!AiDatasetExporter.WriteModelfile(modelfilePath, mf, out string? mfErr))
            {
                error = mfErr;
                statusText.Text = T("Ai23.Export.Failed", mfErr ?? "");
                statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B));
                return false;
            }

            statusText.Text = T("Ai23.Export.SuccessWithModelfile", result.Samples.Count, jsonlPath, modelfilePath);
            statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x85, 0x55));
            return true;
        }

        statusText.Text = T("Ai23.Export.Success", result.Samples.Count, jsonlPath);
        statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x85, 0x55));
        return true;
    }

    public void CloseAndCancel()
    {
        isClosing = true;
        try { Close(); } catch { }
    }

    private void ExportWithSaveDialog()
    {
        string safeBook = string.Join("_", (book.Title ?? "novelsoul").Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        if (string.IsNullOrWhiteSpace(safeBook)) safeBook = "novelsoul";
        string suffix = alpacaRadio.IsChecked == true ? "alpaca" : "sharegpt";

        var dialog = new SaveFileDialog
        {
            Title = T("Ai23.Export.SaveDialogTitle"),
            Filter = "JSONL (*.jsonl)|*.jsonl",
            FileName = $"{safeBook}-{suffix}.jsonl",
            DefaultExt = ".jsonl"
        };

        if (dialog.ShowDialog(this) == true)
        {
            ExportToPath(dialog.FileName, out _);
        }
    }

    private AiModelfileResult BuildModelfileResult()
    {
        AiTierPreset preset = AiSettingsRules.GetPreset(settings.Tier);
        return AiDatasetExporter.GenerateModelfile(new AiModelfileOptions(
            BaseModel: baseModelBox.Text,
            CustomModelName: customModelBox.Text,
            GgufPathPlaceholder: ggufPathBox.Text,
            Temperature: Math.Clamp(settings.Temperature, AiSkillRegistry.MinAllowedTemperature, AiSkillRegistry.MaxAllowedTemperature),
            NumCtx: preset.OllamaNumCtx));
    }

    private void UpdateModelfileControlsState()
    {
        bool enabled = generateModelfileCheck.IsChecked == true;
        baseModelBox.IsEnabled = enabled;
        customModelBox.IsEnabled = enabled;
        ggufPathBox.IsEnabled = enabled;
        commandBox.IsEnabled = enabled;
        copyCommandButton.IsEnabled = enabled;
    }

    private void UpdateCommandPreview()
    {
        if (isClosing) return;
        commandBox.Text = BuildModelfileResult().CreateCommand;
    }

    private void CopyCommand()
    {
        try
        {
            Clipboard.SetText(commandBox.Text);
            statusText.Text = T("Ai.Copied");
            statusText.Foreground = Theme("Muted");
        }
        catch (Exception ex) when (ex is ExternalException or SecurityException or UnauthorizedAccessException)
        {
        }
    }

    private void UpdateCategoryLabels(IReadOnlyDictionary<AiDatasetCategory, int> counts)
    {
        charactersCheck.Content = T("Ai23.Export.CatCharacters", counts.GetValueOrDefault(AiDatasetCategory.Characters));
        relationsCheck.Content = T("Ai23.Export.CatRelations", counts.GetValueOrDefault(AiDatasetCategory.Relations));
        codexCheck.Content = T("Ai23.Export.CatCodex", counts.GetValueOrDefault(AiDatasetCategory.Codex));
        visualCheck.Content = T("Ai23.Export.CatVisual", counts.GetValueOrDefault(AiDatasetCategory.VisualAndStoryboard));
        provenanceCheck.Content = T("Ai23.Export.CatProvenance", counts.GetValueOrDefault(AiDatasetCategory.Provenance));
    }

    private void OnLanguageChanged() => ApplyLanguage();

    public void ApplyLanguage()
    {
        Title = T("Ai23.Export.Title");
        subtitleText.Text = T("Ai23.Export.Subtitle", book.Title);
        formatSectionLabel.Text = T("Ai23.Export.FormatSection");
        shareGptRadio.Content = T("Ai23.Export.FormatShareGpt");
        alpacaRadio.Content = T("Ai23.Export.FormatAlpaca");
        categoriesSectionLabel.Text = T("Ai23.Export.CategoriesSection");
        noSamplesWarningText.Text = T("Ai23.Export.NoSamples");
        previewSectionLabel.Text = T("Ai23.Export.PreviewSection", 5);
        generateModelfileCheck.Content = T("Ai23.Export.ModelfileCheck");
        baseModelLabel.Text = T("Ai23.Export.BaseModelLabel");
        customModelLabel.Text = T("Ai23.Export.CustomModelLabel");
        ggufPathLabel.Text = T("Ai23.Export.GgufPathLabel");
        commandLabel.Text = T("Ai23.Export.CommandLabel");
        copyCommandButton.Content = T("Ai23.Export.CopyCmd");
        guideTitleText.Text = T("Ai23.Export.GuideTitle");
        guideBodyText.Text = T("Ai23.Export.GuideBody");
        exportButton.Content = T("Ai23.Export.ExportBtn");
        closeButton.Content = T("Ai23.Export.CloseBtn");

        if (currentResult != null)
        {
            UpdateCategoryLabels(currentResult.CategoryCounts);
            summaryCountText.Text = T("Ai23.Export.SummaryCount", currentResult.Samples.Count);
            if (currentResult.Samples.Count == 0)
                previewBox.Text = T("Ai23.Export.PreviewEmpty");
        }
        else
        {
            var zero = new Dictionary<AiDatasetCategory, int>();
            UpdateCategoryLabels(zero);
            summaryCountText.Text = T("Ai23.Export.SummaryCount", 0);
        }

        AutomationProperties.SetName(exportButton, T("Ai23.Export.ExportBtn"));
        AutomationProperties.SetName(previewBox, T("Ai23.Export.PreviewSection", 5));
    }

    private static Border CreateCard() => new()
    {
        Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF6, 0xF0)),
        BorderBrush = Theme("Line"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(12, 10, 12, 10)
    };

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
}

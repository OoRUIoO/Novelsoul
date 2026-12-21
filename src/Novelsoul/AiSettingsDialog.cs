using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Local Ollama AI configuration dialog: hardware auto-detection &amp; re-detect, 3-tier presets,
/// endpoint + LAN opt-in, live /api/tags probe &amp; model list, pull command copy, and persistence.
/// </summary>
public sealed class AiSettingsDialog : Window
{
    private readonly OllamaClient client;
    private readonly string settingsPath;
    private readonly AiSettings draft;
    private readonly List<string> detectedModels = new();

    private readonly TextBlock hardwareHeading = new() { FontWeight = FontWeights.SemiBold, FontSize = 13 };
    private readonly TextBlock hardwareSummaryText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) };
    private readonly Button detectHardwareButton = new() { Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly RadioButton lightTierRadio = new() { GroupName = "AiHardwareTier", Margin = new Thickness(0, 4, 0, 2) };
    private readonly RadioButton standardTierRadio = new() { GroupName = "AiHardwareTier", Margin = new Thickness(0, 2, 0, 2) };
    private readonly RadioButton enhancedTierRadio = new() { GroupName = "AiHardwareTier", Margin = new Thickness(0, 2, 0, 4) };

    private readonly TextBlock endpointLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) };
    private readonly TextBox endpointBox = new() { Padding = new Thickness(6, 4, 6, 4) };
    private readonly CheckBox allowLanCheck = new() { Margin = new Thickness(0, 6, 0, 6) };
    private readonly Button testConnectionButton = new() { Padding = new Thickness(10, 4, 10, 4) };
    private readonly TextBlock connectionStatusText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };

    private readonly TextBlock modelLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) };
    private readonly ComboBox modelCombo = new() { IsEditable = true, Padding = new Thickness(6, 4, 6, 4) };
    private readonly TextBlock embedModelLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) };
    private readonly TextBox embedModelBox = new() { Padding = new Thickness(6, 4, 6, 4) };
    private readonly TextBlock embedModelHint = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
    private readonly TextBlock pullHintLabel = new() { FontSize = 11.5, Margin = new Thickness(0, 6, 0, 3) };
    private readonly TextBox pullCommandBox = new() { IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(6, 4, 6, 4) };
    private readonly Button copyPullCommandButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(6, 0, 0, 0) };

    private readonly TextBlock temperatureLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) };
    private readonly Slider temperatureSlider = new() { Minimum = 0.0, Maximum = 1.5, TickFrequency = 0.1, IsSnapToTickEnabled = true, Width = 220, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock temperatureValueText = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };

    private readonly TextBlock errorText = new() { Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B)), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button exportDatasetButton = new() { Padding = new Thickness(12, 6, 12, 6) };
    private readonly Button saveButton = new() { Padding = new Thickness(14, 6, 14, 6), IsDefault = true };
    private readonly Button cancelButton = new() { Padding = new Thickness(12, 6, 12, 6), IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };

    private readonly Action? openDatasetExport;
    private AiHardwareReport? lastHardwareReport;
    private bool loadingControls;
    private CancellationTokenSource? probeCts;

    public AiSettingsDialog(AiSettings currentSettings, OllamaClient client, string settingsPath, Action? openDatasetExport = null)
    {
        this.client = client;
        this.settingsPath = settingsPath;
        this.openDatasetExport = openDatasetExport;
        draft = currentSettings.Clone();
        AiSettingsRules.Normalize(draft);

        Width = 620;
        Height = 600;
        MinWidth = 520;
        MinHeight = 500;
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
        var contentStack = new StackPanel();
        scroll.Content = contentStack;
        Grid.SetRow(scroll, 0);
        root.Children.Add(scroll);

        // Hardware & Tier Card
        var hwCard = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF6, 0xF0)),
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 10, 12, 10)
        };
        var hwStack = new StackPanel();
        hardwareHeading.Foreground = Theme("Accent");
        hardwareSummaryText.Foreground = Theme("Muted");
        detectHardwareButton.Click += (_, _) => RunHardwareDetection(applyRecommendation: true);
        hwStack.Children.Add(hardwareHeading);
        hwStack.Children.Add(hardwareSummaryText);
        hwStack.Children.Add(detectHardwareButton);

        lightTierRadio.Checked += (_, _) => OnTierSelected(AiHardwareTier.Light);
        standardTierRadio.Checked += (_, _) => OnTierSelected(AiHardwareTier.Standard);
        enhancedTierRadio.Checked += (_, _) => OnTierSelected(AiHardwareTier.Enhanced);
        hwStack.Children.Add(lightTierRadio);
        hwStack.Children.Add(standardTierRadio);
        hwStack.Children.Add(enhancedTierRadio);
        hwCard.Child = hwStack;
        contentStack.Children.Add(hwCard);

        // Endpoint & LAN
        contentStack.Children.Add(endpointLabel);
        contentStack.Children.Add(endpointBox);
        contentStack.Children.Add(allowLanCheck);

        var probeRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 2, 0, 0) };
        testConnectionButton.Click += async (_, _) => await TestConnectionAsync();
        DockPanel.SetDock(testConnectionButton, Dock.Left);
        probeRow.Children.Add(testConnectionButton);
        connectionStatusText.Foreground = Theme("Muted");
        probeRow.Children.Add(connectionStatusText);
        contentStack.Children.Add(probeRow);

        // Model & Pull hint
        contentStack.Children.Add(modelLabel);
        modelCombo.SelectionChanged += (_, _) => UpdatePullCommand();
        modelCombo.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => UpdatePullCommand()));
        contentStack.Children.Add(modelCombo);

        pullHintLabel.Foreground = Theme("Muted");
        contentStack.Children.Add(pullHintLabel);

        var pullRow = new DockPanel { LastChildFill = true };
        copyPullCommandButton.Click += (_, _) => CopyPullCommand();
        DockPanel.SetDock(copyPullCommandButton, Dock.Right);
        pullRow.Children.Add(copyPullCommandButton);
        pullCommandBox.Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF6, 0xF0));
        pullRow.Children.Add(pullCommandBox);
        contentStack.Children.Add(pullRow);

        // Optional Embedding Model for Ask-Book RAG
        contentStack.Children.Add(embedModelLabel);
        contentStack.Children.Add(embedModelBox);
        embedModelHint.Foreground = Theme("Muted");
        contentStack.Children.Add(embedModelHint);

        // Temperature
        contentStack.Children.Add(temperatureLabel);
        var tempRow = new StackPanel { Orientation = Orientation.Horizontal };
        temperatureSlider.ValueChanged += (_, _) =>
        {
            temperatureValueText.Text = temperatureSlider.Value.ToString("0.0", CultureInfo.InvariantCulture);
        };
        tempRow.Children.Add(temperatureSlider);
        tempRow.Children.Add(temperatureValueText);
        contentStack.Children.Add(tempRow);

        contentStack.Children.Add(errorText);

        // Footer
        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 14, 0, 0) };
        exportDatasetButton.Click += (_, _) => openDatasetExport?.Invoke();
        exportDatasetButton.Visibility = openDatasetExport != null ? Visibility.Visible : Visibility.Collapsed;
        DockPanel.SetDock(exportDatasetButton, Dock.Left);
        footer.Children.Add(exportDatasetButton);

        var rightButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        saveButton.Click += (_, _) => SaveAndClose();
        cancelButton.Click += (_, _) => CloseWithResult(false);
        rightButtons.Children.Add(saveButton);
        rightButtons.Children.Add(cancelButton);
        footer.Children.Add(rightButtons);
        Grid.SetRow(footer, 1);
        root.Children.Add(footer);

        LoadFromDraft();
        ApplyLanguage();

        Loaded += (_, _) =>
        {
            if (!draft.HardwareDetectedOnce)
            {
                RunHardwareDetection(applyRecommendation: false);
                draft.HardwareDetectedOnce = true;
            }
        };

        Localization.Changed += OnLanguageChanged;
        Closed += (_, _) =>
        {
            Localization.Changed -= OnLanguageChanged;
            probeCts?.Cancel();
            probeCts?.Dispose();
            probeCts = null;
        };
    }

    public TextBlock HardwareSummaryText => hardwareSummaryText;
    public Button DetectHardwareButton => detectHardwareButton;
    public RadioButton LightTierRadio => lightTierRadio;
    public RadioButton StandardTierRadio => standardTierRadio;
    public RadioButton EnhancedTierRadio => enhancedTierRadio;
    public TextBox EndpointBox => endpointBox;
    public CheckBox AllowLanCheck => allowLanCheck;
    public Button TestConnectionButton => testConnectionButton;
    public TextBlock ConnectionStatusText => connectionStatusText;
    public ComboBox ModelCombo => modelCombo;
    public TextBox PullCommandBox => pullCommandBox;
    public Button CopyPullCommandButton => copyPullCommandButton;
    public Slider TemperatureSlider => temperatureSlider;
    public TextBlock ErrorText => errorText;
    public Button ExportDatasetButton => exportDatasetButton;
    public Button SaveButton => saveButton;
    public Button CancelButton => cancelButton;

    /// <summary>Optional test hook to return deterministic hardware detection results offline.</summary>
    public Func<AiHardwareReport>? HardwareDetectorOverride { get; set; }

    public AiSettings ResultSettings { get; private set; } = new();
    public bool Confirmed { get; private set; }

    public void RunHardwareDetection(bool applyRecommendation)
    {
        AiHardwareReport report = (HardwareDetectorOverride ?? AiHardwareDetector.Detect)();
        lastHardwareReport = report;
        hardwareSummaryText.Text = report.Summary;
        draft.HardwareDetectedOnce = true;
        if (applyRecommendation)
        {
            SelectTier(report.RecommendedTier, resetModel: true);
        }
    }

    public void SelectTier(AiHardwareTier tier, bool resetModel = true)
    {
        loadingControls = true;
        try
        {
            lightTierRadio.IsChecked = tier == AiHardwareTier.Light;
            standardTierRadio.IsChecked = tier == AiHardwareTier.Standard;
            enhancedTierRadio.IsChecked = tier == AiHardwareTier.Enhanced;
            draft.Tier = tier;
            if (resetModel)
            {
                string recommended = AiSettingsRules.GetPreset(tier).RecommendedModel;
                modelCombo.Text = recommended;
            }
            UpdatePullCommand();
        }
        finally
        {
            loadingControls = false;
        }
    }

    public async Task<AiProbeResult> TestConnectionAsync()
    {
        probeCts?.Cancel();
        probeCts?.Dispose();
        probeCts = new CancellationTokenSource();

        testConnectionButton.IsEnabled = false;
        connectionStatusText.Text = T("Ai.StatusChecking");
        connectionStatusText.Foreground = Theme("Muted");

        try
        {
            AiProbeResult result = await client.ProbeAsync(
                endpointBox.Text.Trim(),
                allowLanCheck.IsChecked == true,
                probeCts.Token);

            connectionStatusText.Text = result.Message;
            connectionStatusText.Foreground = result.IsOnline
                ? new SolidColorBrush(Color.FromRgb(0x2E, 0x85, 0x55))
                : new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B));

            if (result.IsOnline)
            {
                detectedModels.Clear();
                detectedModels.AddRange(result.Models);
                RefreshModelChoices();
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.Canceled, "");
        }
        finally
        {
            testConnectionButton.IsEnabled = true;
        }
    }

    public bool SaveAndClose()
    {
        string endpoint = endpointBox.Text.Trim();
        bool allowLan = allowLanCheck.IsChecked == true;
        if (!AiSettingsRules.ValidateEndpoint(endpoint, allowLan, out Uri? normalizedUri, out string err))
        {
            errorText.Text = err;
            errorText.Visibility = Visibility.Visible;
            endpointBox.Focus();
            return false;
        }

        string model = (modelCombo.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(model))
        {
            errorText.Text = T("Ai.Cfg.ModelRequired");
            errorText.Visibility = Visibility.Visible;
            modelCombo.Focus();
            return false;
        }

        AiHardwareTier tier = lightTierRadio.IsChecked == true ? AiHardwareTier.Light
            : enhancedTierRadio.IsChecked == true ? AiHardwareTier.Enhanced
            : AiHardwareTier.Standard;

        var saved = draft.Clone();
        saved.Endpoint = normalizedUri!.ToString().TrimEnd('/');
        saved.AllowLanEndpoint = allowLan;
        saved.Tier = tier;
        saved.Model = model;
        saved.EmbeddingModel = (embedModelBox.Text ?? "").Trim();
        saved.Temperature = Math.Round(temperatureSlider.Value, 2);
        saved.HardwareDetectedOnce = true;

        try
        {
            AiSettingsStore.Save(settingsPath, saved);
        }
        catch (Exception ex)
        {
            errorText.Text = T("Ai.Cfg.SaveFailed", ex.Message);
            errorText.Visibility = Visibility.Visible;
            return false;
        }

        errorText.Visibility = Visibility.Collapsed;
        ResultSettings = saved;
        CloseWithResult(true);
        return true;
    }

    private void LoadFromDraft()
    {
        loadingControls = true;
        try
        {
            endpointBox.Text = draft.Endpoint;
            allowLanCheck.IsChecked = draft.AllowLanEndpoint;
            lightTierRadio.IsChecked = draft.Tier == AiHardwareTier.Light;
            standardTierRadio.IsChecked = draft.Tier == AiHardwareTier.Standard;
            enhancedTierRadio.IsChecked = draft.Tier == AiHardwareTier.Enhanced;
            temperatureSlider.Value = Math.Clamp(draft.Temperature, temperatureSlider.Minimum, temperatureSlider.Maximum);
            temperatureValueText.Text = temperatureSlider.Value.ToString("0.0", CultureInfo.InvariantCulture);
            RefreshModelChoices();
            modelCombo.Text = draft.Model;
            embedModelBox.Text = draft.EmbeddingModel ?? AiSettings.DefaultEmbeddingModel;
            UpdatePullCommand();
        }
        finally
        {
            loadingControls = false;
        }
    }

    private void RefreshModelChoices()
    {
        string currentText = modelCombo.Text;
        var merged = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string m in detectedModels)
        {
            if (seen.Add(m)) merged.Add(m);
        }
        foreach (string m in AiSettingsRules.RecommendedModels)
        {
            if (seen.Add(m)) merged.Add(m);
        }
        if (!string.IsNullOrWhiteSpace(draft.Model) && seen.Add(draft.Model))
            merged.Insert(0, draft.Model);

        modelCombo.ItemsSource = merged;
        if (!string.IsNullOrWhiteSpace(currentText))
            modelCombo.Text = currentText;
    }

    private void OnTierSelected(AiHardwareTier tier)
    {
        if (loadingControls) return;
        draft.Tier = tier;
        modelCombo.Text = AiSettingsRules.GetPreset(tier).RecommendedModel;
        UpdatePullCommand();
    }

    private void UpdatePullCommand()
    {
        string model = string.IsNullOrWhiteSpace(modelCombo.Text)
            ? AiSettingsRules.GetPreset(draft.Tier).RecommendedModel
            : modelCombo.Text.Trim();
        pullCommandBox.Text = $"ollama pull {model}";
    }

    private void CopyPullCommand()
    {
        try
        {
            Clipboard.SetText(pullCommandBox.Text);
            connectionStatusText.Text = T("Ai.Copied");
        }
        catch (Exception ex) when (ex is ExternalException or SecurityException or UnauthorizedAccessException)
        {
        }
    }

    private void OnLanguageChanged() => ApplyLanguage();

    public void ApplyLanguage()
    {
        Title = T("Ai.Cfg.Title");
        hardwareHeading.Text = T("Ai.Cfg.HardwareSection");
        detectHardwareButton.Content = T("Ai.Cfg.Redetect");
        lightTierRadio.Content = AiSettingsRules.TierDescription(AiHardwareTier.Light);
        standardTierRadio.Content = AiSettingsRules.TierDescription(AiHardwareTier.Standard);
        enhancedTierRadio.Content = AiSettingsRules.TierDescription(AiHardwareTier.Enhanced);
        endpointLabel.Text = T("Ai.Cfg.EndpointLabel");
        allowLanCheck.Content = T("Ai.Cfg.AllowLan");
        testConnectionButton.Content = T("Ai.Cfg.TestConn");
        modelLabel.Text = T("Ai.Cfg.ModelLabel");
        embedModelLabel.Text = T("Ai22.Cfg.EmbedModelLabel");
        embedModelHint.Text = T("Ai22.Cfg.EmbedModelHint");
        pullHintLabel.Text = T("Ai.Cfg.PullHintLabel");
        copyPullCommandButton.Content = T("Ai.Cfg.CopyCmd");
        temperatureLabel.Text = T("Ai.Cfg.TemperatureLabel");
        exportDatasetButton.Content = T("Ai23.Settings.ExportDatasetBtn");
        saveButton.Content = T("Ai.Cfg.Save");
        cancelButton.Content = T("W.Cancel");

        if (lastHardwareReport != null)
        {
            lastHardwareReport = AiHardwareDetector.BuildReport(
                lastHardwareReport.GpuName, lastHardwareReport.VramMegabytes, lastHardwareReport.SystemMemoryMegabytes);
            hardwareSummaryText.Text = lastHardwareReport.Summary;
        }
        else if (string.IsNullOrWhiteSpace(hardwareSummaryText.Text))
        {
            hardwareSummaryText.Text = AiSettingsRules.TierDescription(draft.Tier);
        }

        AutomationProperties.SetName(endpointBox, T("Ai.Cfg.EndpointLabel"));
        AutomationProperties.SetName(modelCombo, T("Ai.Cfg.ModelLabel"));
        AutomationProperties.SetName(saveButton, T("Ai.Cfg.Save"));
    }

    private void CloseWithResult(bool accepted)
    {
        Confirmed = accepted;
        if (ComponentDispatcher.IsThreadModal)
        {
            try
            {
                DialogResult = accepted;
                return;
            }
            catch (InvalidOperationException)
            {
            }
        }
        Close();
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
}

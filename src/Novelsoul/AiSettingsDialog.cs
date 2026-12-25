using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// AI provider &amp; profile configuration dialog: supports local Ollama (hardware auto-detection &amp; 3-tier presets),
/// cloud / OpenAI-compatible HTTP APIs (OpenAI/Codex, DeepSeek, Google Gemini API) with DPAPI encrypted keys
/// or environment variables, and local read-only CLIs (Codex CLI / Gemini CLI).
/// </summary>
public sealed class AiSettingsDialog : Window
{
    private sealed record ProviderOption(AiProviderKind Kind, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly OllamaClient client;
    private readonly string settingsPath;
    private readonly AiSettings draft;
    private readonly List<string> detectedModels = new();
    private AiProfile activeProfile;

    // Profile bar
    private readonly TextBlock profileHeading = new() { FontWeight = FontWeights.SemiBold, FontSize = 13 };
    private readonly ComboBox profileCombo = new() { MinWidth = 180, Padding = new Thickness(6, 3, 6, 3) };
    private readonly Button addProfileButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(6, 0, 0, 0) };
    private readonly ContextMenu addProfileMenu = new();
    private readonly Button duplicateProfileButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(4, 0, 0, 0) };
    private readonly Button deleteProfileButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(4, 0, 0, 0) };
    private readonly TextBlock profileNameLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 8, 0, 3) };
    private readonly TextBox profileNameBox = new() { Padding = new Thickness(6, 4, 6, 4) };
    private readonly TextBlock providerLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 8, 0, 3) };
    private readonly ComboBox providerCombo = new() { Padding = new Thickness(6, 4, 6, 4) };

    // Privacy / sandbox notices
    private readonly Border cloudNoticeBanner = new()
    {
        Background = new SolidColorBrush(Color.FromRgb(0xFD, 0xF5, 0xE6)),
        BorderBrush = new SolidColorBrush(Color.FromRgb(0xDF, 0xC6, 0x90)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(5),
        Padding = new Thickness(10, 7, 10, 7),
        Margin = new Thickness(0, 8, 0, 2),
        Visibility = Visibility.Collapsed
    };
    private readonly TextBlock cloudNoticeText = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };

    // Ollama Hardware & Tier Card
    private readonly Border hwCard = new()
    {
        Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF6, 0xF0)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(12, 10, 12, 10),
        Margin = new Thickness(0, 8, 0, 0)
    };
    private readonly TextBlock hardwareHeading = new() { FontWeight = FontWeights.SemiBold, FontSize = 13 };
    private readonly TextBlock hardwareSummaryText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) };
    private readonly Button detectHardwareButton = new() { Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly RadioButton lightTierRadio = new() { GroupName = "AiHardwareTier", Margin = new Thickness(0, 4, 0, 2) };
    private readonly RadioButton standardTierRadio = new() { GroupName = "AiHardwareTier", Margin = new Thickness(0, 2, 0, 2) };
    private readonly RadioButton enhancedTierRadio = new() { GroupName = "AiHardwareTier", Margin = new Thickness(0, 2, 0, 4) };

    // HTTP Endpoint section (Ollama + Cloud/OpenAI-compatible + Gemini API)
    private readonly StackPanel endpointSection = new();
    private readonly TextBlock endpointLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) };
    private readonly TextBox endpointBox = new() { Padding = new Thickness(6, 4, 6, 4) };
    private readonly CheckBox allowLanCheck = new() { Margin = new Thickness(0, 6, 0, 6) };

    // API Key section (Cloud / OpenAI-compatible / Gemini API)
    private readonly StackPanel apiKeySection = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock apiKeyLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 8, 0, 4) };
    private readonly PasswordBox apiKeyBox = new() { Padding = new Thickness(6, 4, 6, 4) };
    private readonly TextBlock apiKeyStatusText = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) };
    private readonly Button clearApiKeyButton = new() { Padding = new Thickness(8, 3, 8, 3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
    private readonly CheckBox preferEnvCheck = new() { Margin = new Thickness(0, 2, 0, 4) };
    private readonly TextBlock envVarLabel = new() { FontSize = 11.5, Margin = new Thickness(0, 2, 0, 2) };
    private readonly TextBox envVarBox = new() { Padding = new Thickness(6, 3, 6, 3), FontFamily = new FontFamily("Consolas"), FontSize = 12 };

    // CLI section (Codex CLI / Gemini CLI)
    private readonly StackPanel cliSection = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock cliPathLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) };
    private readonly TextBox cliPathBox = new() { Padding = new Thickness(6, 4, 6, 4), FontFamily = new FontFamily("Consolas"), FontSize = 12 };
    private readonly Button cliBrowseButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(6, 0, 0, 0) };

    // Test connection / detect CLI row
    private readonly Button testConnectionButton = new() { Padding = new Thickness(10, 4, 10, 4) };
    private readonly TextBlock connectionStatusText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };

    // Model & Ollama pull hint
    private readonly TextBlock modelLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) };
    private readonly ComboBox modelCombo = new() { IsEditable = true, Padding = new Thickness(6, 4, 6, 4) };
    private readonly StackPanel pullHintSection = new();
    private readonly TextBlock pullHintLabel = new() { FontSize = 11.5, Margin = new Thickness(0, 6, 0, 3) };
    private readonly TextBox pullCommandBox = new() { IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(6, 4, 6, 4) };
    private readonly Button copyPullCommandButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(6, 0, 0, 0) };

    // Embedding model (HTTP providers)
    private readonly StackPanel embedSection = new();
    private readonly TextBlock embedModelLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) };
    private readonly TextBox embedModelBox = new() { Padding = new Thickness(6, 4, 6, 4) };
    private readonly TextBlock embedModelHint = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };

    // Context budget (non-Ollama providers)
    private readonly StackPanel budgetSection = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock budgetLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) };
    private readonly TextBox budgetBox = new() { Padding = new Thickness(6, 4, 6, 4), Width = 160, HorizontalAlignment = HorizontalAlignment.Left };

    // Temperature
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
        activeProfile = draft.GetActiveProfile();

        Width = 660;
        Height = 680;
        MinWidth = 540;
        MinHeight = 520;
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

        // Profile selector card
        var profileCard = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF5, 0xF0)),
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 10, 12, 10)
        };
        var profileStack = new StackPanel();
        profileHeading.Foreground = Theme("Accent");
        profileStack.Children.Add(profileHeading);

        var profileRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 6, 0, 0) };
        var profileButtons = new StackPanel { Orientation = Orientation.Horizontal };
        addProfileButton.Click += (_, _) => OpenAddProfileMenu();
        duplicateProfileButton.Click += (_, _) => DuplicateCurrentProfile();
        deleteProfileButton.Click += (_, _) => DeleteCurrentProfile();
        profileButtons.Children.Add(addProfileButton);
        profileButtons.Children.Add(duplicateProfileButton);
        profileButtons.Children.Add(deleteProfileButton);
        DockPanel.SetDock(profileButtons, Dock.Right);
        profileRow.Children.Add(profileButtons);
        profileCombo.SelectionChanged += (_, _) => OnProfileSelected();
        profileRow.Children.Add(profileCombo);
        profileStack.Children.Add(profileRow);

        var metaGrid = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var nameStack = new StackPanel();
        nameStack.Children.Add(profileNameLabel);
        profileNameBox.TextChanged += (_, _) => OnProfileNameChanged();
        nameStack.Children.Add(profileNameBox);
        Grid.SetColumn(nameStack, 0);
        metaGrid.Children.Add(nameStack);

        var providerStack = new StackPanel();
        providerStack.Children.Add(providerLabel);
        providerCombo.SelectionChanged += (_, _) => OnProviderChanged();
        providerStack.Children.Add(providerCombo);
        Grid.SetColumn(providerStack, 2);
        metaGrid.Children.Add(providerStack);

        profileStack.Children.Add(metaGrid);
        profileCard.Child = profileStack;
        contentStack.Children.Add(profileCard);

        // Cloud / CLI privacy banner
        cloudNoticeBanner.Child = cloudNoticeText;
        contentStack.Children.Add(cloudNoticeBanner);

        // Hardware & Tier Card (Ollama only)
        hwCard.BorderBrush = Theme("Line");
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

        // Endpoint & LAN section
        endpointSection.Children.Add(endpointLabel);
        endpointSection.Children.Add(endpointBox);
        endpointSection.Children.Add(allowLanCheck);
        contentStack.Children.Add(endpointSection);

        // API Key section (Cloud / OpenAI-compatible / Gemini API)
        apiKeySection.Children.Add(apiKeyLabel);
        apiKeySection.Children.Add(apiKeyBox);
        apiKeyStatusText.Foreground = Theme("Muted");
        apiKeySection.Children.Add(apiKeyStatusText);
        clearApiKeyButton.Click += (_, _) => ClearStoredApiKey();
        apiKeySection.Children.Add(clearApiKeyButton);
        apiKeySection.Children.Add(preferEnvCheck);
        envVarLabel.Foreground = Theme("Muted");
        apiKeySection.Children.Add(envVarLabel);
        apiKeySection.Children.Add(envVarBox);
        contentStack.Children.Add(apiKeySection);

        // CLI section (Codex CLI / Gemini CLI)
        cliSection.Children.Add(cliPathLabel);
        var cliRow = new DockPanel { LastChildFill = true };
        cliBrowseButton.Click += (_, _) => BrowseCliExecutable();
        DockPanel.SetDock(cliBrowseButton, Dock.Right);
        cliRow.Children.Add(cliBrowseButton);
        cliRow.Children.Add(cliPathBox);
        cliSection.Children.Add(cliRow);
        contentStack.Children.Add(cliSection);

        // Probe row
        var probeRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 8, 0, 0) };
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
        pullHintSection.Children.Add(pullHintLabel);
        var pullRow = new DockPanel { LastChildFill = true };
        copyPullCommandButton.Click += (_, _) => CopyPullCommand();
        DockPanel.SetDock(copyPullCommandButton, Dock.Right);
        pullRow.Children.Add(copyPullCommandButton);
        pullCommandBox.Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF6, 0xF0));
        pullRow.Children.Add(pullCommandBox);
        pullHintSection.Children.Add(pullRow);
        contentStack.Children.Add(pullHintSection);

        // Optional Embedding Model
        embedSection.Children.Add(embedModelLabel);
        embedSection.Children.Add(embedModelBox);
        embedModelHint.Foreground = Theme("Muted");
        embedSection.Children.Add(embedModelHint);
        contentStack.Children.Add(embedSection);

        // Context budget (non-Ollama)
        budgetSection.Children.Add(budgetLabel);
        budgetSection.Children.Add(budgetBox);
        contentStack.Children.Add(budgetSection);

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

        PopulateProviderChoices();
        RefreshProfileCombo();
        LoadActiveProfileToControls();
        ApplyLanguage();

        Loaded += (_, _) =>
        {
            if (!draft.HardwareDetectedOnce && activeProfile.Provider == AiProviderKind.Ollama)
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

    public ComboBox ProfileCombo => profileCombo;
    public Button AddProfileButton => addProfileButton;
    public ContextMenu AddProfileMenu => addProfileMenu;
    public Button DuplicateProfileButton => duplicateProfileButton;
    public Button DeleteProfileButton => deleteProfileButton;
    public TextBox ProfileNameBox => profileNameBox;
    public ComboBox ProviderCombo => providerCombo;
    public PasswordBox ApiKeyBox => apiKeyBox;
    public CheckBox PreferEnvCheck => preferEnvCheck;
    public TextBox EnvVarBox => envVarBox;
    public TextBox CliPathBox => cliPathBox;
    public TextBox BudgetBox => budgetBox;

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

    /// <summary>Optional test hook to bypass the modal MessageBox when confirming cloud/CLI privacy.</summary>
    public Func<AiProfile, bool>? ConfirmCloudPrivacyOverride { get; set; }

    public AiSettings ResultSettings { get; private set; } = new();
    public bool Confirmed { get; private set; }

    public void AddProfileOfKind(AiProviderKind kind, string? customName = null)
    {
        FlushControlsToActiveProfile(out _);
        AiProfile created = AiSettingsRules.CreatePresetProfile(kind, customName);
        draft.Profiles!.Add(created);
        activeProfile = created;
        draft.ActiveProfileId = created.Id;
        RefreshProfileCombo();
        LoadActiveProfileToControls();
    }

    public void RunHardwareDetection(bool applyRecommendation)
    {
        AiHardwareReport report = (HardwareDetectorOverride ?? AiHardwareDetector.Detect)();
        lastHardwareReport = report;
        hardwareSummaryText.Text = report.Summary;
        draft.HardwareDetectedOnce = true;
        if (applyRecommendation)
            SelectTier(report.RecommendedTier, resetModel: true);
    }

    public void SelectTier(AiHardwareTier tier, bool resetModel = true)
    {
        loadingControls = true;
        try
        {
            lightTierRadio.IsChecked = tier == AiHardwareTier.Light;
            standardTierRadio.IsChecked = tier == AiHardwareTier.Standard;
            enhancedTierRadio.IsChecked = tier == AiHardwareTier.Enhanced;
            activeProfile.Tier = tier;
            draft.Tier = tier;
            if (resetModel)
            {
                string recommended = AiSettingsRules.GetPreset(tier).RecommendedModel;
                modelCombo.Text = recommended;
                activeProfile.Model = recommended;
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

        FlushControlsToActiveProfile(out _);

        testConnectionButton.IsEnabled = false;
        connectionStatusText.Text = T("Ai.StatusChecking");
        connectionStatusText.Foreground = Theme("Muted");

        try
        {
            AiProbeResult result = await client.ProbeProfileAsync(activeProfile, envGetter: null, probeCts.Token);
            connectionStatusText.Text = result.Message;
            connectionStatusText.Foreground = result.IsOnline
                ? new SolidColorBrush(Color.FromRgb(0x2E, 0x85, 0x55))
                : new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B));

            if (result.IsOnline && !AiSettingsRules.IsCliProvider(activeProfile.Provider))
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
        if (!FlushControlsToActiveProfile(out string validationError))
        {
            errorText.Text = validationError;
            errorText.Visibility = Visibility.Visible;
            return false;
        }

        if (AiSettingsRules.IsRemoteOrCli(activeProfile) && !draft.CloudPrivacyAccepted)
        {
            bool accepted = ConfirmCloudPrivacyOverride != null
                ? ConfirmCloudPrivacyOverride(activeProfile)
                : MessageBox.Show(
                    this,
                    T("Ai.Profile.PrivacyPrompt", activeProfile.Name, AiSettingsRules.ProviderDisplayName(activeProfile.Provider)),
                    T("Ai.Profile.PrivacyTitle"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information) == MessageBoxResult.Yes;

            if (!accepted) return false;
            draft.CloudPrivacyAccepted = true;
        }

        var saved = draft.Clone();
        saved.ActiveProfileId = activeProfile.Id;
        saved.HardwareDetectedOnce = true;
        AiSettingsRules.Normalize(saved);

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

    private bool FlushControlsToActiveProfile(out string errorMessage)
    {
        errorMessage = "";
        AiProviderKind provider = GetSelectedProvider();
        activeProfile.Provider = provider;

        string name = (profileNameBox.Text ?? "").Trim();
        activeProfile.Name = string.IsNullOrWhiteSpace(name) ? AiSettingsRules.CreatePresetProfile(provider).Name : name;

        if (!AiSettingsRules.IsCliProvider(provider))
        {
            string endpoint = (endpointBox.Text ?? "").Trim();
            bool allowLan = allowLanCheck.IsChecked == true;
            if (!AiSettingsRules.ValidateProviderEndpoint(provider, endpoint, allowLan, out Uri? normalizedUri, out string err))
            {
                errorMessage = err;
                endpointBox.Focus();
                return false;
            }
            activeProfile.Endpoint = normalizedUri!.ToString().TrimEnd('/');
            activeProfile.AllowLanEndpoint = allowLan;
            activeProfile.EmbeddingModel = (embedModelBox.Text ?? "").Trim();
        }
        else
        {
            activeProfile.Endpoint = "";
            activeProfile.CliExecutablePath = string.IsNullOrWhiteSpace(cliPathBox.Text) ? null : cliPathBox.Text.Trim();
        }

        string model = (modelCombo.Text ?? "").Trim();
        if (!AiSettingsRules.IsCliProvider(provider) && string.IsNullOrWhiteSpace(model))
        {
            errorMessage = T("Ai.Cfg.ModelRequired");
            modelCombo.Focus();
            return false;
        }
        activeProfile.Model = model;

        if (provider == AiProviderKind.Ollama)
        {
            activeProfile.Tier = lightTierRadio.IsChecked == true ? AiHardwareTier.Light
                : enhancedTierRadio.IsChecked == true ? AiHardwareTier.Enhanced
                : AiHardwareTier.Standard;
            activeProfile.ContextBudgetChars = 0;
        }
        else
        {
            if (int.TryParse((budgetBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int budget) && budget > 0)
                activeProfile.ContextBudgetChars = Math.Clamp(budget, 512, AiProfile.MaxContextBudgetChars);
            else
                activeProfile.ContextBudgetChars = AiProfile.DefaultRemoteContextBudgetChars;
        }

        if (AiSettingsRules.RequiresApiKey(provider))
        {
            string enteredKey = (apiKeyBox.Password ?? "").Trim();
            if (!string.IsNullOrEmpty(enteredKey))
            {
                activeProfile.EncryptedApiKey = SecretProtector.Protect(enteredKey);
                apiKeyBox.Clear();
            }
            activeProfile.PreferEnvVar = preferEnvCheck.IsChecked == true;
            string customEnv = (envVarBox.Text ?? "").Trim();
            activeProfile.EnvVarName = string.IsNullOrEmpty(customEnv)
                ? SecretProtector.DefaultEnvVarName(provider)
                : customEnv;
        }

        activeProfile.Temperature = Math.Round(temperatureSlider.Value, 2);
        draft.ActiveProfileId = activeProfile.Id;
        draft.SyncActiveProfileToTopLevel();
        return true;
    }

    private void OpenAddProfileMenu()
    {
        RebuildAddProfileMenu();
        addProfileMenu.PlacementTarget = addProfileButton;
        addProfileMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        addProfileMenu.IsOpen = true;
    }

    private void RebuildAddProfileMenu()
    {
        addProfileMenu.Items.Clear();
        foreach (AiProviderKind kind in Enum.GetValues<AiProviderKind>())
        {
            AiProviderKind captured = kind;
            var item = new MenuItem { Header = AiSettingsRules.ProviderDisplayName(captured) };
            item.Click += (_, _) => AddProfileOfKind(captured);
            addProfileMenu.Items.Add(item);
        }
    }

    private void DuplicateCurrentProfile()
    {
        FlushControlsToActiveProfile(out _);
        AiProfile copy = activeProfile.Clone();
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name = activeProfile.Name + T("Ai.Profile.NewCopySuffix");
        draft.Profiles!.Add(copy);
        activeProfile = copy;
        draft.ActiveProfileId = copy.Id;
        RefreshProfileCombo();
        LoadActiveProfileToControls();
    }

    private void DeleteCurrentProfile()
    {
        if (draft.Profiles == null || draft.Profiles.Count <= 1)
        {
            errorText.Text = T("Ai.Profile.DeleteLast");
            errorText.Visibility = Visibility.Visible;
            return;
        }
        errorText.Visibility = Visibility.Collapsed;
        int idx = draft.Profiles.IndexOf(activeProfile);
        draft.Profiles.Remove(activeProfile);
        activeProfile = draft.Profiles[Math.Clamp(idx, 0, draft.Profiles.Count - 1)];
        draft.ActiveProfileId = activeProfile.Id;
        RefreshProfileCombo();
        LoadActiveProfileToControls();
    }

    private void OnProfileSelected()
    {
        if (loadingControls) return;
        if (profileCombo.SelectedItem is not AiProfile selected || ReferenceEquals(selected, activeProfile)) return;

        FlushControlsToActiveProfile(out _);
        activeProfile = selected;
        draft.ActiveProfileId = selected.Id;
        detectedModels.Clear();
        connectionStatusText.Text = "";
        errorText.Visibility = Visibility.Collapsed;
        LoadActiveProfileToControls();
    }

    private void OnProfileNameChanged()
    {
        if (loadingControls) return;
        activeProfile.Name = profileNameBox.Text ?? "";
    }

    private void OnProviderChanged()
    {
        if (loadingControls) return;
        AiProviderKind nextKind = GetSelectedProvider();
        if (nextKind == activeProfile.Provider) return;

        activeProfile.Provider = nextKind;
        activeProfile.Endpoint = AiSettingsRules.DefaultEndpointFor(nextKind);
        activeProfile.Model = AiSettingsRules.DefaultModelFor(nextKind, activeProfile.Tier);
        activeProfile.EmbeddingModel = nextKind == AiProviderKind.Ollama ? AiSettings.DefaultEmbeddingModel : "";
        activeProfile.ContextBudgetChars = nextKind == AiProviderKind.Ollama ? 0 : AiProfile.DefaultRemoteContextBudgetChars;
        activeProfile.EnvVarName = AiSettingsRules.RequiresApiKey(nextKind) ? SecretProtector.DefaultEnvVarName(nextKind) : null;
        if (AiSettingsRules.RequiresApiKey(nextKind))
            activeProfile.PreferEnvVar = true;
        detectedModels.Clear();
        connectionStatusText.Text = "";
        errorText.Visibility = Visibility.Collapsed;
        LoadActiveProfileToControls();
    }

    private void ClearStoredApiKey()
    {
        activeProfile.EncryptedApiKey = null;
        apiKeyBox.Clear();
        UpdateApiKeyStatusText();
    }

    private void BrowseCliExecutable()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Executable (*.exe;*.cmd;*.bat)|*.exe;*.cmd;*.bat|All files (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true)
            cliPathBox.Text = dialog.FileName;
    }

    private void PopulateProviderChoices()
    {
        loadingControls = true;
        try
        {
            providerCombo.ItemsSource = Enum.GetValues<AiProviderKind>()
                .Select(k => new ProviderOption(k, AiSettingsRules.ProviderDisplayName(k)))
                .ToList();
        }
        finally
        {
            loadingControls = false;
        }
    }

    private AiProviderKind GetSelectedProvider() =>
        providerCombo.SelectedItem is ProviderOption opt ? opt.Kind : activeProfile.Provider;

    private void RefreshProfileCombo()
    {
        loadingControls = true;
        try
        {
            draft.EnsureDefaultProfiles();
            profileCombo.ItemsSource = null;
            profileCombo.ItemsSource = draft.Profiles;
            profileCombo.SelectedItem = activeProfile;
        }
        finally
        {
            loadingControls = false;
        }
    }

    private void LoadActiveProfileToControls()
    {
        loadingControls = true;
        try
        {
            profileNameBox.Text = activeProfile.Name;
            if (providerCombo.ItemsSource is IEnumerable<ProviderOption> opts)
                providerCombo.SelectedItem = opts.FirstOrDefault(o => o.Kind == activeProfile.Provider);

            endpointBox.Text = activeProfile.Endpoint;
            allowLanCheck.IsChecked = activeProfile.AllowLanEndpoint;
            lightTierRadio.IsChecked = activeProfile.Tier == AiHardwareTier.Light;
            standardTierRadio.IsChecked = activeProfile.Tier == AiHardwareTier.Standard;
            enhancedTierRadio.IsChecked = activeProfile.Tier == AiHardwareTier.Enhanced;
            temperatureSlider.Value = Math.Clamp(activeProfile.Temperature, temperatureSlider.Minimum, temperatureSlider.Maximum);
            temperatureValueText.Text = temperatureSlider.Value.ToString("0.0", CultureInfo.InvariantCulture);
            RefreshModelChoices();
            modelCombo.Text = activeProfile.Model;
            embedModelBox.Text = activeProfile.EmbeddingModel ?? "";
            cliPathBox.Text = activeProfile.CliExecutablePath ?? "";
            budgetBox.Text = activeProfile.EffectiveContextBudgetChars().ToString(CultureInfo.InvariantCulture);
            apiKeyBox.Clear();
            preferEnvCheck.IsChecked = activeProfile.PreferEnvVar;
            envVarBox.Text = activeProfile.EnvVarName ?? SecretProtector.DefaultEnvVarName(activeProfile.Provider);
            UpdatePullCommand();
            UpdateProviderVisibility();
            UpdateApiKeyStatusText();
        }
        finally
        {
            loadingControls = false;
        }
    }

    private void UpdateProviderVisibility()
    {
        AiProviderKind p = activeProfile.Provider;
        bool isOllama = p == AiProviderKind.Ollama;
        bool isCli = AiSettingsRules.IsCliProvider(p);
        bool needsKey = AiSettingsRules.RequiresApiKey(p);

        hwCard.Visibility = isOllama ? Visibility.Visible : Visibility.Collapsed;
        pullHintSection.Visibility = isOllama ? Visibility.Visible : Visibility.Collapsed;
        endpointSection.Visibility = isCli ? Visibility.Collapsed : Visibility.Visible;
        embedSection.Visibility = isCli ? Visibility.Collapsed : Visibility.Visible;
        apiKeySection.Visibility = needsKey ? Visibility.Visible : Visibility.Collapsed;
        cliSection.Visibility = isCli ? Visibility.Visible : Visibility.Collapsed;
        budgetSection.Visibility = isOllama ? Visibility.Collapsed : Visibility.Visible;

        if (isOllama)
        {
            Title = T("Ai.Cfg.Title");
            endpointLabel.Text = T("Ai.Cfg.EndpointLabel");
            allowLanCheck.Content = new TextBlock { Text = T("Ai.Cfg.AllowLan") };
            allowLanCheck.Visibility = Visibility.Visible;
            cloudNoticeBanner.Visibility = Visibility.Collapsed;
            testConnectionButton.Content = T("Ai.Cfg.TestConn");
            modelLabel.Text = T("Ai.Cfg.ModelLabel");
        }
        else if (isCli)
        {
            Title = T("Ai.Cfg.TitleMulti");
            allowLanCheck.Visibility = Visibility.Collapsed;
            cloudNoticeText.Text = T("Ai.Profile.CliNotice");
            cloudNoticeBanner.Visibility = Visibility.Visible;
            testConnectionButton.Content = T("Ai.Profile.CliProbe");
            modelLabel.Text = T("Ai.Profile.ModelHintOptional");
        }
        else
        {
            Title = T("Ai.Cfg.TitleMulti");
            endpointLabel.Text = T("Ai.Profile.EndpointLabel");
            if (p == AiProviderKind.OpenAiCompatible)
            {
                allowLanCheck.Content = new TextBlock { Text = T("Ai.Profile.AllowLanHttp") };
                allowLanCheck.Visibility = Visibility.Visible;
            }
            else
            {
                allowLanCheck.Visibility = Visibility.Collapsed;
            }
            cloudNoticeText.Text = T("Ai.Profile.CloudNotice");
            cloudNoticeBanner.Visibility = Visibility.Visible;
            testConnectionButton.Content = T("Ai.Cfg.TestConn");
            modelLabel.Text = T("Ai.Cfg.ModelLabel");
        }

        string defaultEnv = SecretProtector.DefaultEnvVarName(p);
        preferEnvCheck.Content = new TextBlock
        {
            Text = T("Ai.Profile.PreferEnv", string.IsNullOrEmpty(defaultEnv) ? "API_KEY" : defaultEnv)
        };
    }

    private void UpdateApiKeyStatusText()
    {
        if (SecretProtector.TryUnprotect(activeProfile.EncryptedApiKey, out string plain))
        {
            apiKeyStatusText.Text = T("Ai.Profile.ApiKeySaved", SecretProtector.MaskSecret(plain));
            clearApiKeyButton.IsEnabled = true;
        }
        else
        {
            apiKeyStatusText.Text = T("Ai.Profile.ApiKeyEmpty");
            clearApiKeyButton.IsEnabled = false;
        }
    }

    private void RefreshModelChoices()
    {
        string currentText = modelCombo.Text;
        var merged = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string m in detectedModels)
            if (seen.Add(m)) merged.Add(m);

        IEnumerable<string> recommended = activeProfile.Provider switch
        {
            AiProviderKind.Ollama => AiSettingsRules.RecommendedModels,
            AiProviderKind.DeepSeek => ["deepseek-chat", "deepseek-reasoner"],
            AiProviderKind.GeminiApi => ["gemini-2.5-flash", "gemini-2.5-pro"],
            AiProviderKind.OpenAiCompatible => ["gpt-5-codex", "gpt-4.1", "gpt-4o-mini"],
            _ => []
        };
        foreach (string m in recommended)
            if (seen.Add(m)) merged.Add(m);

        if (!string.IsNullOrWhiteSpace(activeProfile.Model) && seen.Add(activeProfile.Model))
            merged.Insert(0, activeProfile.Model);

        modelCombo.ItemsSource = merged;
        if (!string.IsNullOrWhiteSpace(currentText))
            modelCombo.Text = currentText;
    }

    private void OnTierSelected(AiHardwareTier tier)
    {
        if (loadingControls) return;
        activeProfile.Tier = tier;
        draft.Tier = tier;
        string rec = AiSettingsRules.GetPreset(tier).RecommendedModel;
        modelCombo.Text = rec;
        activeProfile.Model = rec;
        UpdatePullCommand();
    }

    private void UpdatePullCommand()
    {
        string model = string.IsNullOrWhiteSpace(modelCombo.Text)
            ? AiSettingsRules.GetPreset(activeProfile.Tier).RecommendedModel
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
        profileHeading.Text = T("Ai.Profile.Heading");
        addProfileButton.Content = T("Ai.Profile.Add");
        duplicateProfileButton.Content = T("Ai.Profile.Duplicate");
        deleteProfileButton.Content = T("Ai.Profile.Delete");
        profileNameLabel.Text = T("Ai.Profile.Name");
        providerLabel.Text = T("Ai.Profile.Provider");
        apiKeyLabel.Text = T("Ai.Profile.ApiKey");
        clearApiKeyButton.Content = T("Ai.Profile.ClearKey");
        envVarLabel.Text = T("Ai.Profile.EnvVarName");
        cliPathLabel.Text = T("Ai.Profile.CliPath");
        cliBrowseButton.Content = T("Ai.Profile.CliBrowse");
        budgetLabel.Text = T("Ai.Profile.ContextBudget");

        hardwareHeading.Text = T("Ai.Cfg.HardwareSection");
        detectHardwareButton.Content = T("Ai.Cfg.Redetect");
        lightTierRadio.Content = AiSettingsRules.TierDescription(AiHardwareTier.Light);
        standardTierRadio.Content = AiSettingsRules.TierDescription(AiHardwareTier.Standard);
        enhancedTierRadio.Content = AiSettingsRules.TierDescription(AiHardwareTier.Enhanced);
        endpointLabel.Text = T("Ai.Cfg.EndpointLabel");
        allowLanCheck.Content = T("Ai.Cfg.AllowLan");
        embedModelLabel.Text = T("Ai22.Cfg.EmbedModelLabel");
        embedModelHint.Text = T("Ai22.Cfg.EmbedModelHint");
        pullHintLabel.Text = T("Ai.Cfg.PullHintLabel");
        copyPullCommandButton.Content = T("Ai.Cfg.CopyCmd");
        temperatureLabel.Text = T("Ai.Cfg.TemperatureLabel");
        exportDatasetButton.Content = T("Ai23.Settings.ExportDatasetBtn");
        saveButton.Content = T("Ai.Cfg.Save");
        cancelButton.Content = T("W.Cancel");

        AiProviderKind currentKind = activeProfile.Provider;
        PopulateProviderChoices();
        loadingControls = true;
        try
        {
            if (providerCombo.ItemsSource is IEnumerable<ProviderOption> opts)
                providerCombo.SelectedItem = opts.FirstOrDefault(o => o.Kind == currentKind);
        }
        finally
        {
            loadingControls = false;
        }

        UpdateProviderVisibility();
        RebuildAddProfileMenu();
        UpdateApiKeyStatusText();

        if (lastHardwareReport != null)
        {
            lastHardwareReport = AiHardwareDetector.BuildReport(
                lastHardwareReport.GpuName, lastHardwareReport.VramMegabytes, lastHardwareReport.SystemMemoryMegabytes);
            hardwareSummaryText.Text = lastHardwareReport.Summary;
        }
        else if (string.IsNullOrWhiteSpace(hardwareSummaryText.Text))
        {
            hardwareSummaryText.Text = AiSettingsRules.TierDescription(activeProfile.Tier);
        }

        AutomationProperties.SetName(profileCombo, T("Ai.Profile.Heading"));
        AutomationProperties.SetName(providerCombo, T("Ai.Profile.Provider"));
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

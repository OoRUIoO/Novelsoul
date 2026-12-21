using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Interactive AI Map Planner &amp; Procedural Terrain Generator window.
/// Generates structured <see cref="AiMapPlan"/> via local Ollama, renders live preview on
/// <see cref="MapSurface"/>, supports instant seed rerolling without re-calling AI, and applies
/// changes through the caller's undoable callback.
/// </summary>
public sealed class AiMapPlanWindow : Window
{
    private readonly Book book;
    private readonly OllamaClient client;
    private readonly Func<AiSettings> getSettings;
    private readonly bool canCreateSubMap;

    private readonly TextBlock headerText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock promptLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBox promptBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 84, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6, 4, 6, 4) };
    private readonly Button fillCodexButton = new() { Padding = new Thickness(8, 3, 8, 3), FontSize = 11.5, Margin = new Thickness(0, 4, 0, 6), HorizontalAlignment = HorizontalAlignment.Left };

    private readonly TextBlock styleLabel = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly ComboBox styleCombo = new() { MinWidth = 170, Height = 26 };
    private readonly TextBlock sizeLabel = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) };
    private readonly ComboBox sizeCombo = new() { Width = 78, Height = 26 };
    private readonly TextBlock seedLabel = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) };
    private readonly TextBox seedBox = new() { Width = 72, Height = 26, Padding = new Thickness(5, 3, 5, 3), VerticalContentAlignment = VerticalAlignment.Center };

    private readonly Button generateButton = new() { Padding = new Thickness(12, 5, 12, 5), FontWeight = FontWeights.SemiBold };
    private readonly Button rerollButton = new() { Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };

    private readonly TextBlock markersHeading = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) };
    private readonly ListBox markersList = new() { BorderThickness = new Thickness(1), Padding = new Thickness(4) };

    private readonly TextBlock applyModeLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 8, 0, 4) };
    private readonly RadioButton replaceRadio = new() { GroupName = "AiMapApplyMode", IsChecked = true, Margin = new Thickness(0, 0, 0, 3) };
    private readonly RadioButton subMapRadio = new() { GroupName = "AiMapApplyMode" };

    private readonly MapSurface previewSurface = new();
    private readonly TextBlock previewHintText = new() { FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock statusText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

    private readonly Button applyButton = new() { Padding = new Thickness(14, 6, 14, 6), IsEnabled = false };
    private readonly Button cancelButton = new() { Padding = new Thickness(12, 6, 12, 6), IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };

    private CancellationTokenSource? activeCts;
    private AiMapPlan? currentPlan;
    private NovelMap? previewMap;
    private bool busy;

    public AiMapPlanWindow(
        Book book,
        OllamaClient client,
        Func<AiSettings> getSettings,
        bool canCreateSubMap = false)
    {
        this.book = book ?? throw new ArgumentNullException(nameof(book));
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        this.getSettings = getSettings ?? throw new ArgumentNullException(nameof(getSettings));
        this.canCreateSubMap = canCreateSubMap;

        Width = 980;
        Height = 680;
        MinWidth = 780;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;

        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        headerText.Foreground = Theme("Muted");
        Grid.SetRow(headerText, 0);
        root.Children.Add(headerText);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(410) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left controls
        var leftGrid = new Grid();
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 110 });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var promptStack = new StackPanel();
        promptStack.Children.Add(promptLabel);
        promptStack.Children.Add(promptBox);
        fillCodexButton.Click += (_, _) => FillFromBookCodex();
        promptStack.Children.Add(fillCodexButton);
        Grid.SetRow(promptStack, 0);
        leftGrid.Children.Add(promptStack);

        var optionsWrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
        PopulateCombos();
        var styleRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 4) };
        styleRow.Children.Add(styleLabel);
        styleRow.Children.Add(styleCombo);
        optionsWrap.Children.Add(styleRow);

        var sizeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 4) };
        sizeRow.Children.Add(sizeLabel);
        sizeRow.Children.Add(sizeCombo);
        optionsWrap.Children.Add(sizeRow);

        var seedRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        seedBox.Text = "2026";
        seedRow.Children.Add(seedLabel);
        seedRow.Children.Add(seedBox);
        optionsWrap.Children.Add(seedRow);
        Grid.SetRow(optionsWrap, 1);
        leftGrid.Children.Add(optionsWrap);

        var genRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        generateButton.Click += async (_, _) => await GeneratePlanAsync();
        rerollButton.Click += (_, _) => RerollTerrain();
        genRow.Children.Add(generateButton);
        genRow.Children.Add(rerollButton);
        Grid.SetRow(genRow, 2);
        leftGrid.Children.Add(genRow);

        Grid.SetRow(statusText, 3);
        leftGrid.Children.Add(statusText);

        Grid.SetRow(markersHeading, 4);
        leftGrid.Children.Add(markersHeading);

        markersList.BorderBrush = Theme("Line");
        markersList.Background = Brushes.White;
        Grid.SetRow(markersList, 5);
        leftGrid.Children.Add(markersList);

        var applyStack = new StackPanel();
        applyStack.Children.Add(applyModeLabel);
        applyStack.Children.Add(replaceRadio);
        subMapRadio.IsEnabled = canCreateSubMap;
        applyStack.Children.Add(subMapRadio);
        Grid.SetRow(applyStack, 6);
        leftGrid.Children.Add(applyStack);

        Grid.SetColumn(leftGrid, 0);
        body.Children.Add(leftGrid);

        // Right preview
        var rightGrid = new Grid();
        rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var previewFrame = new Border
        {
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xF4, 0xEE)),
            ClipToBounds = true,
            Child = previewSurface
        };
        Grid.SetRow(previewFrame, 0);
        rightGrid.Children.Add(previewFrame);

        previewHintText.Foreground = Theme("Muted");
        Grid.SetRow(previewHintText, 1);
        rightGrid.Children.Add(previewHintText);

        Grid.SetColumn(rightGrid, 2);
        body.Children.Add(rightGrid);

        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        applyButton.Click += (_, _) => ConfirmApply();
        cancelButton.Click += (_, _) => CloseAndCancel();
        footer.Children.Add(applyButton);
        footer.Children.Add(cancelButton);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        ApplyLanguage();
        Localization.Changed += OnLanguageChanged;
        Closed += (_, _) =>
        {
            Localization.Changed -= OnLanguageChanged;
            CancelActive();
        };
    }

    public Guid BookId => book.Id;
    public AiMapPlan? CurrentPlan => currentPlan;
    public NovelMap? PreviewMap => previewMap;
    public TextBox PromptBox => promptBox;
    public Button GenerateButton => generateButton;
    public Button RerollButton => rerollButton;
    public Button ApplyButton => applyButton;

    /// <summary>Callback invoked when the author confirms applying the generated map.</summary>
    public Func<NovelMap, AiMapApplyMode, bool>? ApplyRequested { get; set; }

    public void CloseAndCancel()
    {
        CancelActive();
        Close();
    }

    public async Task<bool> GeneratePlanAsync()
    {
        if (busy) return false;
        string prompt = promptBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(prompt))
        {
            statusText.Foreground = ErrorBrush();
            statusText.Text = T("Ai22.Map.NeedPrompt");
            return false;
        }

        CancelActive();
        activeCts = new CancellationTokenSource();
        CancellationToken ct = activeCts.Token;

        AiMapStyle style = (styleCombo.SelectedItem as ComboBoxItem)?.Tag is AiMapStyle s ? s : AiMapStyle.Continent;
        int size = (sizeCombo.SelectedItem as ComboBoxItem)?.Tag is int sz ? sz : 48;
        int seed = ParseSeed();
        var req = new AiMapPlanRequest(prompt, style, size, seed, IncludeCodexContext: true);

        SetBusy(true);
        statusText.Foreground = Theme("Muted");
        statusText.Text = T("Ai22.Map.Generating");

        try
        {
            AiSettings settings = getSettings();
            AiMapPlanResult res = await AiMapPlanner.GeneratePlanAsync(client, settings, book, req, ct);
            if (!res.Success || res.Plan == null)
            {
                statusText.Foreground = ErrorBrush();
                statusText.Text = res.ErrorMessage;
                return false;
            }

            currentPlan = res.Plan;
            currentPlan.Width = size;
            currentPlan.Height = size;
            currentPlan.Seed = seed;
            RebuildMarkerList();
            RebuildPreview(seed, size);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            SetBusy(false);
        }
    }

    public void RerollTerrain()
    {
        if (currentPlan == null) return;
        int nextSeed = ParseSeed() + 1;
        seedBox.Text = nextSeed.ToString(CultureInfo.InvariantCulture);
        int size = (sizeCombo.SelectedItem as ComboBoxItem)?.Tag is int sz ? sz : currentPlan.Width;
        RebuildPreview(nextSeed, size);
    }

    public bool ConfirmApply()
    {
        if (previewMap == null)
        {
            statusText.Foreground = ErrorBrush();
            statusText.Text = T("Ai22.Map.NeedPlan");
            return false;
        }

        AiMapApplyMode mode = subMapRadio.IsChecked == true ? AiMapApplyMode.CreateSubMap : AiMapApplyMode.ReplaceCurrentLayer;
        if (mode == AiMapApplyMode.CreateSubMap && !canCreateSubMap)
        {
            statusText.Foreground = ErrorBrush();
            statusText.Text = T("Ai22.Map.NoParentMarker");
            return false;
        }

        bool ok = ApplyRequested?.Invoke(previewMap.Clone(), mode) ?? false;
        if (ok) Close();
        return ok;
    }

    private void RebuildPreview(int seed, int size)
    {
        if (currentPlan == null) return;
        previewMap = ProceduralMapGenerator.Generate(currentPlan, seed, size, book);
        previewSurface.Map = previewMap;
        previewSurface.RefreshTerrainCache();
        rerollButton.IsEnabled = true;
        applyButton.IsEnabled = true;
        statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x85, 0x55));
        statusText.Text = T("Ai22.Map.ReadySummary", size, size, previewMap.Markers.Count, seed);
    }

    private void RebuildMarkerList()
    {
        markersList.Items.Clear();
        if (currentPlan == null) return;
        foreach (AiMapMarkerPlan mk in currentPlan.Markers)
        {
            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(2, 3, 2, 3) };
            var check = new CheckBox { IsChecked = mk.Included, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            check.Checked += (_, _) => { mk.Included = true; RebuildPreview(ParseSeed(), SelectedSize()); };
            check.Unchecked += (_, _) => { mk.Included = false; RebuildPreview(ParseSeed(), SelectedSize()); };
            DockPanel.SetDock(check, Dock.Left);
            row.Children.Add(check);

            var kindTag = new TextBlock
            {
                Text = MapIcons.Label(mk.Kind),
                FontSize = 11,
                Foreground = Theme("Muted"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };
            DockPanel.SetDock(kindTag, Dock.Right);
            row.Children.Add(kindTag);

            var nameBox = new TextBox
            {
                Text = mk.Name,
                FontSize = 12,
                Padding = new Thickness(4, 2, 4, 2),
                BorderThickness = new Thickness(0, 0, 0, 1),
                BorderBrush = Theme("Line"),
                Background = Brushes.Transparent
            };
            nameBox.TextChanged += (_, _) =>
            {
                mk.Name = nameBox.Text;
            };
            row.Children.Add(nameBox);

            markersList.Items.Add(row);
        }
    }

    private void FillFromBookCodex()
    {
        string geo = AiMapPlanner.BuildBookGeoContext(book, getSettings().Tier);
        if (string.IsNullOrWhiteSpace(geo))
        {
            Entry? ch = book.Entries.FirstOrDefault(e => e.Kind == "章节" && !string.IsNullOrWhiteSpace(e.Text));
            if (ch != null)
            {
                string snippet = ch.Text.Trim();
                if (snippet.Length > 240) snippet = snippet[..240] + "…";
                promptBox.Text = $"《{book.Title}》{ch.Title}：{snippet}";
            }
            else
            {
                promptBox.Text = $"《{book.Title}》世界地理与核心城镇布局";
            }
        }
        else
        {
            promptBox.Text = geo;
        }
    }

    private void PopulateCombos()
    {
        styleCombo.Items.Clear();
        styleCombo.Items.Add(new ComboBoxItem { Tag = AiMapStyle.Continent, Content = T("Ai22.Map.Style.Continent") });
        styleCombo.Items.Add(new ComboBoxItem { Tag = AiMapStyle.Archipelago, Content = T("Ai22.Map.Style.Archipelago") });
        styleCombo.Items.Add(new ComboBoxItem { Tag = AiMapStyle.Valley, Content = T("Ai22.Map.Style.Valley") });
        styleCombo.Items.Add(new ComboBoxItem { Tag = AiMapStyle.Coastline, Content = T("Ai22.Map.Style.Coastline") });
        styleCombo.Items.Add(new ComboBoxItem { Tag = AiMapStyle.InlandBasin, Content = T("Ai22.Map.Style.InlandBasin") });
        styleCombo.Items.Add(new ComboBoxItem { Tag = AiMapStyle.CityDistrict, Content = T("Ai22.Map.Style.CityDistrict") });
        styleCombo.SelectedIndex = 0;

        sizeCombo.Items.Clear();
        foreach (int sz in new[] { 32, 48, 64, 96 })
            sizeCombo.Items.Add(new ComboBoxItem { Tag = sz, Content = $"{sz}×{sz}" });
        sizeCombo.SelectedIndex = 1;
    }

    private int SelectedSize() => (sizeCombo.SelectedItem as ComboBoxItem)?.Tag is int sz ? sz : 48;

    private int ParseSeed() => int.TryParse(seedBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) ? s : 2026;

    private void SetBusy(bool value)
    {
        busy = value;
        generateButton.IsEnabled = !value;
        rerollButton.IsEnabled = !value && currentPlan != null;
        applyButton.IsEnabled = !value && previewMap != null;
    }

    private void CancelActive()
    {
        activeCts?.Cancel();
        activeCts?.Dispose();
        activeCts = null;
    }

    private void OnLanguageChanged() => ApplyLanguage();

    public void ApplyLanguage()
    {
        Title = T("Ai22.Map.Title");
        headerText.Text = T("Ai22.Map.Header");
        promptLabel.Text = T("Ai22.Map.PromptLabel");
        fillCodexButton.Content = T("Ai22.Map.FillFromCodex");
        styleLabel.Text = T("Ai22.Map.StyleLabel");
        sizeLabel.Text = T("Ai22.Map.SizeLabel");
        seedLabel.Text = T("Ai22.Map.SeedLabel");
        generateButton.Content = T("Ai22.Map.GenerateBtn");
        rerollButton.Content = T("Ai22.Map.RerollBtn");
        markersHeading.Text = T("Ai22.Map.MarkersHeading");
        applyModeLabel.Text = T("Ai22.Map.ApplyModeLabel");
        replaceRadio.Content = T("Ai22.Map.ApplyReplace");
        subMapRadio.Content = T("Ai22.Map.ApplySubMap");
        applyButton.Content = T("Ai22.Map.ApplyBtn");
        cancelButton.Content = T("W.Cancel");
        previewHintText.Text = T("Ai22.Map.PreviewHint");

        int prevStyle = styleCombo.SelectedIndex;
        if (styleCombo.Items.Count >= 6)
        {
            ((ComboBoxItem)styleCombo.Items[0]).Content = T("Ai22.Map.Style.Continent");
            ((ComboBoxItem)styleCombo.Items[1]).Content = T("Ai22.Map.Style.Archipelago");
            ((ComboBoxItem)styleCombo.Items[2]).Content = T("Ai22.Map.Style.Valley");
            ((ComboBoxItem)styleCombo.Items[3]).Content = T("Ai22.Map.Style.Coastline");
            ((ComboBoxItem)styleCombo.Items[4]).Content = T("Ai22.Map.Style.InlandBasin");
            ((ComboBoxItem)styleCombo.Items[5]).Content = T("Ai22.Map.Style.CityDistrict");
            styleCombo.SelectedIndex = Math.Max(0, prevStyle);
        }

        AutomationProperties.SetName(promptBox, T("Ai22.Map.PromptLabel"));
        AutomationProperties.SetName(generateButton, T("Ai22.Map.GenerateBtn"));
        AutomationProperties.SetName(applyButton, T("Ai22.Map.ApplyBtn"));
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
    private static Brush ErrorBrush() => new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B));
}

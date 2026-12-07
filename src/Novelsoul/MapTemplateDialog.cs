using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>Dialog to save the current map's terrain and preset markers as a reusable template.</summary>
internal sealed class SaveMapTemplateDialog : Window
{
    private readonly TextBox nameBox = new();
    private readonly TextBox authorBox = new();
    private readonly TextBox descriptionBox = new();
    private readonly TextBlock errorText = new();

    public string TemplateName => nameBox.Text.Trim();
    public string TemplateAuthor => authorBox.Text.Trim();
    public string TemplateDescription => descriptionBox.Text.Trim();
    public bool ExportAfterSave { get; private set; }

    public SaveMapTemplateDialog(NovelMap sourceMap, string defaultName)
    {
        Title = T("M.Tpl.SaveTitle");
        Width = 580;
        Height = 420;
        MinWidth = 500;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13.5;

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        var heading = new TextBlock
        {
            Text = T("M.Tpl.SaveTitle"),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme("Accent"),
            Margin = new Thickness(0, 0, 0, 12)
        };
        root.Children.Add(heading);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(196) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var previewStack = new StackPanel();
        var thumb = new Image
        {
            Source = MapPngExporter.RenderMapBitmap(sourceMap, 180, drawMarkers: true, showLabels: true),
            Width = 180,
            Height = 180,
            Stretch = Stretch.Fill
        };
        RenderOptions.SetBitmapScalingMode(thumb, BitmapScalingMode.NearestNeighbor);
        previewStack.Children.Add(new Border
        {
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = thumb
        });
        string summary = sourceMap.Terrain != null
            ? T("M.Tpl.Summary", sourceMap.Terrain.Width, sourceMap.Terrain.Height, sourceMap.Markers.Count)
            : T("M.Tpl.SummaryNoTerrain", sourceMap.Markers.Count);
        previewStack.Children.Add(new TextBlock
        {
            Text = summary,
            Foreground = Theme("Muted"),
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        });
        body.Children.Add(previewStack);

        var form = new StackPanel();
        Grid.SetColumn(form, 2);
        body.Children.Add(form);

        form.Children.Add(LabelText(T("M.Tpl.Name")));
        nameBox.Text = defaultName;
        nameBox.Margin = new Thickness(0, 0, 0, 8);
        nameBox.SetValue(AutomationProperties.NameProperty, T("M.Tpl.Name"));
        form.Children.Add(nameBox);

        form.Children.Add(LabelText(T("M.Tpl.Author")));
        authorBox.Margin = new Thickness(0, 0, 0, 8);
        authorBox.SetValue(AutomationProperties.NameProperty, T("M.Tpl.Author"));
        form.Children.Add(authorBox);

        form.Children.Add(LabelText(T("M.Tpl.Description")));
        descriptionBox.AcceptsReturn = true;
        descriptionBox.TextWrapping = TextWrapping.Wrap;
        descriptionBox.Height = 82;
        descriptionBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        descriptionBox.SetValue(AutomationProperties.NameProperty, T("M.Tpl.Description"));
        form.Children.Add(descriptionBox);

        errorText.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B));
        errorText.FontSize = 12;
        errorText.TextWrapping = TextWrapping.Wrap;
        errorText.Margin = new Thickness(0, 8, 0, 0);
        form.Children.Add(errorText);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        var saveOnlyButton = new Button { Content = T("M.Tpl.SaveOnly"), Padding = new Thickness(12, 6, 12, 6) };
        saveOnlyButton.Click += (_, _) => Confirm(export: false);
        footer.Children.Add(saveOnlyButton);

        var saveExportButton = new Button { Content = T("M.Tpl.SaveAndExport"), Padding = new Thickness(12, 6, 12, 6) };
        saveExportButton.Click += (_, _) => Confirm(export: true);
        footer.Children.Add(saveExportButton);

        var cancelButton = new Button { Content = T("M.Cancel"), Padding = new Thickness(12, 6, 12, 6) };
        cancelButton.Click += (_, _) => { DialogResult = false; Close(); };
        footer.Children.Add(cancelButton);

        Loaded += (_, _) =>
        {
            nameBox.Focus();
            nameBox.SelectAll();
        };
    }

    private void Confirm(bool export)
    {
        if (string.IsNullOrWhiteSpace(nameBox.Text))
        {
            errorText.Text = T("M.Tpl.Validation.NameRequired");
            nameBox.Focus();
            return;
        }
        if (nameBox.Text.Trim().Length > MapTemplate.MaxNameLength)
        {
            errorText.Text = T("M.Tpl.Validation.NameTooLong", MapTemplate.MaxNameLength);
            nameBox.Focus();
            return;
        }
        ExportAfterSave = export;
        DialogResult = true;
        Close();
    }

    private static TextBlock LabelText(string text) => new()
    {
        Text = text,
        Foreground = Theme("Muted"),
        FontSize = 12,
        Margin = new Thickness(0, 0, 0, 3)
    };

    private static Brush Theme(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Black;
}

/// <summary>Browse built-in and custom map templates, import/export `.novelsoul-map.json`, and apply one to the map.</summary>
internal sealed class MapTemplateDialog : Window
{
    private readonly MapTemplateStore store;
    private readonly ListBox templateList = new();
    private readonly Image previewImage = new();
    private readonly TextBlock previewTitle = new();
    private readonly TextBlock previewMeta = new();
    private readonly TextBlock previewDesc = new();
    private readonly TextBlock previewMarkers = new();
    private readonly TextBlock statusText = new();
    private readonly Button applyButton = new();
    private readonly Button exportButton = new();
    private readonly Button deleteButton = new();
    private readonly List<TemplateRow> rows = new();

    public MapTemplate? SelectedToApply { get; private set; }

    private sealed class TemplateRow
    {
        public required MapTemplate Template { get; init; }
        public string Display
        {
            get
            {
                string badge = Template.IsBuiltIn ? $"[{T("M.Tpl.BuiltInBadge")}] " : $"[{T("M.Tpl.CustomBadge")}] ";
                string size = Template.Terrain != null ? $" ({Template.Terrain.Width}×{Template.Terrain.Height})" : "";
                return badge + Template.Name + size;
            }
        }
    }

    public MapTemplateDialog(MapTemplateStore store)
    {
        this.store = store;
        Title = T("M.Tpl.Title");
        Width = 760;
        Height = 540;
        MinWidth = 620;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13.5;

        var root = new Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        root.Children.Add(new TextBlock
        {
            Text = T("M.Tpl.Title"),
            FontSize = 19,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme("Accent"),
            Margin = new Thickness(0, 0, 0, 10)
        });

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        templateList.DisplayMemberPath = nameof(TemplateRow.Display);
        templateList.BorderBrush = Theme("Line");
        templateList.BorderThickness = new Thickness(1);
        templateList.SelectionChanged += (_, _) => UpdatePreview();
        templateList.SetValue(AutomationProperties.NameProperty, T("M.Tpl.Title"));
        body.Children.Add(templateList);

        var previewScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(previewScroll, 2);
        body.Children.Add(previewScroll);

        var previewPanel = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        previewScroll.Content = previewPanel;

        previewImage.Width = 220;
        previewImage.Height = 220;
        previewImage.Stretch = Stretch.Fill;
        RenderOptions.SetBitmapScalingMode(previewImage, BitmapScalingMode.NearestNeighbor);
        previewPanel.Children.Add(new Border
        {
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10),
            Child = previewImage
        });

        previewTitle.FontSize = 17;
        previewTitle.FontWeight = FontWeights.SemiBold;
        previewTitle.Foreground = Theme("Accent");
        previewTitle.TextWrapping = TextWrapping.Wrap;
        previewPanel.Children.Add(previewTitle);

        previewMeta.Foreground = Theme("Muted");
        previewMeta.FontSize = 12;
        previewMeta.TextWrapping = TextWrapping.Wrap;
        previewMeta.Margin = new Thickness(0, 4, 0, 8);
        previewPanel.Children.Add(previewMeta);

        previewDesc.TextWrapping = TextWrapping.Wrap;
        previewDesc.Margin = new Thickness(0, 0, 0, 8);
        previewPanel.Children.Add(previewDesc);

        previewMarkers.Foreground = Theme("Muted");
        previewMarkers.FontSize = 12;
        previewMarkers.TextWrapping = TextWrapping.Wrap;
        previewPanel.Children.Add(previewMarkers);

        statusText.Foreground = Theme("Muted");
        statusText.FontSize = 12;
        statusText.TextWrapping = TextWrapping.Wrap;
        statusText.Margin = new Thickness(0, 10, 0, 4);
        Grid.SetRow(statusText, 2);
        root.Children.Add(statusText);

        var footer = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        Grid.SetRow(footer, 3);
        root.Children.Add(footer);

        var importButton = new Button { Content = T("M.Tpl.Import"), Padding = new Thickness(10, 5, 10, 5) };
        importButton.SetValue(AutomationProperties.NameProperty, T("M.Tpl.Import"));
        importButton.Click += (_, _) => ImportTemplate();
        footer.Children.Add(importButton);

        exportButton.Content = T("M.Tpl.Export");
        exportButton.Padding = new Thickness(10, 5, 10, 5);
        exportButton.SetValue(AutomationProperties.NameProperty, T("M.Tpl.Export"));
        exportButton.Click += (_, _) => ExportSelected();
        footer.Children.Add(exportButton);

        deleteButton.Content = T("M.Tpl.Delete");
        deleteButton.Padding = new Thickness(10, 5, 10, 5);
        deleteButton.SetValue(AutomationProperties.NameProperty, T("M.Tpl.Delete"));
        deleteButton.Click += (_, _) => DeleteSelected();
        footer.Children.Add(deleteButton);

        applyButton.Content = T("M.Tpl.Apply");
        applyButton.Padding = new Thickness(12, 5, 12, 5);
        applyButton.FontWeight = FontWeights.SemiBold;
        applyButton.SetValue(AutomationProperties.NameProperty, T("M.Tpl.Apply"));
        applyButton.Click += (_, _) => ApplySelected();
        footer.Children.Add(applyButton);

        var closeButton = new Button { Content = T("Char.Close"), Padding = new Thickness(10, 5, 10, 5) };
        closeButton.Click += (_, _) => { DialogResult = false; Close(); };
        footer.Children.Add(closeButton);

        Reload(selectId: null);
    }

    private void Reload(Guid? selectId)
    {
        var errors = new List<string>();
        var list = store.LoadAll(errors);
        rows.Clear();
        rows.AddRange(list.Select(item => new TemplateRow { Template = item }));
        templateList.ItemsSource = null;
        templateList.ItemsSource = rows;
        if (errors.Count > 0) statusText.Text = string.Join("；", errors.Take(2));

        var match = selectId is { } id
            ? rows.FirstOrDefault(row => row.Template.Id == id)
            : rows.FirstOrDefault();
        templateList.SelectedItem = match ?? rows.FirstOrDefault();
        UpdatePreview();
    }

    private MapTemplate? Selected => (templateList.SelectedItem as TemplateRow)?.Template;

    private void UpdatePreview()
    {
        var template = Selected;
        bool hasSelection = template != null;
        applyButton.IsEnabled = hasSelection;
        exportButton.IsEnabled = hasSelection;
        deleteButton.IsEnabled = template is { IsBuiltIn: false };

        if (template == null)
        {
            previewImage.Source = null;
            previewTitle.Text = "";
            previewMeta.Text = "";
            previewDesc.Text = "";
            previewMarkers.Text = "";
            return;
        }

        previewImage.Source = MapPngExporter.RenderTemplateThumbnail(template, 220);
        previewTitle.Text = template.Name;
        string sizeText = template.Terrain != null
            ? T("M.Tpl.Summary", template.Terrain.Width, template.Terrain.Height, template.Markers.Count)
            : T("M.Tpl.SummaryNoTerrain", template.Markers.Count);
        string author = string.IsNullOrWhiteSpace(template.Author) ? "" : template.Author.Trim() + " · ";
        previewMeta.Text = author + sizeText;
        previewDesc.Text = string.IsNullOrWhiteSpace(template.Description) ? "" : template.Description.Trim();
        previewMarkers.Text = template.Markers.Count == 0
            ? T("M.Tpl.NoMarkers")
            : T("M.Tpl.MarkerList", string.Join("、", template.Markers.Select(m => $"{m.Name}({m.DisplayIcon})")));
    }

    private void ImportTemplate()
    {
        var dialog = new OpenFileDialog
        {
            Title = T("M.Tpl.Import"),
            Filter = T("M.Tpl.Filter", MapTemplate.FileExtension)
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var imported = store.ImportFromFile(dialog.FileName, saveToLibrary: true);
            Reload(imported.Id);
            statusText.Text = T("M.Tpl.Imported", imported.Name);
        }
        catch (Exception ex)
        {
            statusText.Text = T("M.Tpl.ImportFailed", ex.Message);
            MessageBox.Show(this, T("M.Tpl.ImportFailed", ex.Message), T("M.Tpl.Title"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ExportSelected()
    {
        if (Selected is not { } template) return;
        var dialog = new SaveFileDialog
        {
            Title = T("M.Tpl.Export"),
            Filter = T("M.Tpl.Filter", MapTemplate.FileExtension),
            FileName = SanitizeFileName(template.Name) + MapTemplate.FileExtension,
            DefaultExt = MapTemplate.FileExtension
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            MapTemplateStore.ExportTemplate(template, dialog.FileName);
            statusText.Text = T("M.Tpl.Exported", dialog.FileName);
        }
        catch (Exception ex)
        {
            statusText.Text = T("M.Tpl.ExportFailed", ex.Message);
            MessageBox.Show(this, T("M.Tpl.ExportFailed", ex.Message), T("M.Tpl.Title"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void DeleteSelected()
    {
        if (Selected is not { IsBuiltIn: false } template) return;
        if (MessageBox.Show(this, T("M.Tpl.DeleteConfirm", template.Name), T("M.Tpl.Title"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        store.DeleteUserTemplate(template.Id);
        statusText.Text = T("M.Tpl.Deleted", template.Name);
        Reload(selectId: null);
    }

    private void ApplySelected()
    {
        if (Selected is not { } template) return;
        SelectedToApply = template;
        DialogResult = true;
        Close();
    }

    internal static string SanitizeFileName(string name)
    {
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        string cleaned = new string(name.Trim().Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "map-template" : cleaned;
    }

    private static Brush Theme(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Black;
}

/// <summary>Dialog to pick a preset or custom grid dimension (16..512).</summary>
internal sealed class MapSizeDialog : Window
{
    private readonly TextBox widthBox = new();
    private readonly TextBox heightBox = new();
    private readonly TextBlock errorText = new();

    public int SelectedWidth { get; private set; }
    public int SelectedHeight { get; private set; }

    public MapSizeDialog(int currentWidth, int currentHeight)
    {
        Title = T("M.ResizeTitle");
        Width = 440;
        Height = 310;
        MinWidth = 380;
        MinHeight = 270;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13.5;

        var root = new StackPanel { Margin = new Thickness(18) };
        Content = root;

        root.Children.Add(new TextBlock
        {
            Text = T("M.ResizeTitle"),
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme("Accent"),
            Margin = new Thickness(0, 0, 0, 10)
        });

        var presets = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (int size in new[] { 32, 64, 128, 256, 512 })
        {
            int captured = size;
            var presetButton = new Button
            {
                Content = $"{size} × {size}",
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 6, 4)
            };
            presetButton.Click += (_, _) =>
            {
                widthBox.Text = captured.ToString();
                heightBox.Text = captured.ToString();
            };
            presets.Children.Add(presetButton);
        }
        root.Children.Add(presets);

        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var leftPanel = new StackPanel();
        leftPanel.Children.Add(new TextBlock { Text = T("M.ResizeWidth"), Foreground = Theme("Muted"), FontSize = 12, Margin = new Thickness(0, 0, 0, 3) });
        widthBox.Text = currentWidth.ToString();
        leftPanel.Children.Add(widthBox);
        row.Children.Add(leftPanel);

        var rightPanel = new StackPanel();
        rightPanel.Children.Add(new TextBlock { Text = T("M.ResizeHeight"), Foreground = Theme("Muted"), FontSize = 12, Margin = new Thickness(0, 0, 0, 3) });
        heightBox.Text = currentHeight.ToString();
        rightPanel.Children.Add(heightBox);
        Grid.SetColumn(rightPanel, 2);
        row.Children.Add(rightPanel);
        root.Children.Add(row);

        root.Children.Add(new TextBlock
        {
            Text = T("M.ResizeHint"),
            Foreground = Theme("Muted"),
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });

        errorText.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B));
        errorText.FontSize = 12;
        errorText.TextWrapping = TextWrapping.Wrap;
        root.Children.Add(errorText);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        var okButton = new Button { Content = T("M.ResizeCanvas"), Padding = new Thickness(12, 5, 12, 5) };
        okButton.Click += (_, _) => Confirm();
        actions.Children.Add(okButton);
        var cancelButton = new Button { Content = T("M.Cancel"), Padding = new Thickness(12, 5, 12, 5) };
        cancelButton.Click += (_, _) => { DialogResult = false; Close(); };
        actions.Children.Add(cancelButton);
        root.Children.Add(actions);
    }

    private void Confirm()
    {
        if (!int.TryParse(widthBox.Text.Trim(), out int w) ||
            !int.TryParse(heightBox.Text.Trim(), out int h) ||
            w < TerrainLayer.MinSize || w > TerrainLayer.MaxSize ||
            h < TerrainLayer.MinSize || h > TerrainLayer.MaxSize ||
            (long)w * h > TerrainLayer.MaxCells)
        {
            errorText.Text = T("M.ResizeInvalid");
            return;
        }
        SelectedWidth = w;
        SelectedHeight = h;
        DialogResult = true;
        Close();
    }

    private static Brush Theme(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Black;
}

/// <summary>Result specification for creating a depth-2 or depth-3 child sub-map.</summary>
internal sealed record SubMapCreateSpec(int Width, int Height, MapTemplate? Template);

/// <summary>Lightweight dialog to create a level-2 or level-3 sub-map from blank canvas or template library.</summary>
internal sealed class CreateSubMapDialog : Window
{
    private readonly RadioButton blankRadio = new();
    private readonly RadioButton templateRadio = new();
    private readonly StackPanel blankPanel = new();
    private readonly Grid templatePanel = new();
    private readonly TextBox widthBox = new();
    private readonly TextBox heightBox = new();
    private readonly ListBox templateList = new();
    private readonly Image previewImage = new();
    private readonly TextBlock previewDesc = new();
    private readonly TextBlock errorText = new();
    private readonly List<TemplateChoice> choices = new();

    public SubMapCreateSpec? Result { get; private set; }

    private sealed class TemplateChoice
    {
        public required MapTemplate Template { get; init; }
        public string Display
        {
            get
            {
                string badge = Template.IsBuiltIn ? $"[{T("M.Tpl.BuiltInBadge")}] " : $"[{T("M.Tpl.CustomBadge")}] ";
                string size = Template.Terrain != null ? $" ({Template.Terrain.Width}×{Template.Terrain.Height})" : "";
                return badge + Template.Name + size;
            }
        }
    }

    public CreateSubMapDialog(MapTemplateStore store, string markerName, int nextDepth)
    {
        Title = T("M.SubMap.CreateTitle", markerName, nextDepth);
        Width = 600;
        Height = 460;
        MinWidth = 480;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13.5;

        var root = new Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        root.Children.Add(new TextBlock
        {
            Text = Title,
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme("Accent"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        });

        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        blankRadio.Content = T("M.SubMap.ModeBlank");
        blankRadio.IsChecked = true;
        blankRadio.Margin = new Thickness(0, 0, 16, 0);
        blankRadio.Checked += (_, _) => UpdateModeVisibility();
        templateRadio.Content = T("M.SubMap.ModeTemplate");
        templateRadio.Checked += (_, _) => UpdateModeVisibility();
        modeRow.Children.Add(blankRadio);
        modeRow.Children.Add(templateRadio);
        Grid.SetRow(modeRow, 1);
        root.Children.Add(modeRow);

        var bodyHost = new Grid();
        Grid.SetRow(bodyHost, 2);
        root.Children.Add(bodyHost);

        // Blank size panel
        var presets = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (int size in new[] { 32, 64, 128, 256, 512 })
        {
            int captured = size;
            var btn = new Button
            {
                Content = $"{size} × {size}",
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 6, 4)
            };
            btn.Click += (_, _) =>
            {
                widthBox.Text = captured.ToString();
                heightBox.Text = captured.ToString();
            };
            presets.Children.Add(btn);
        }
        blankPanel.Children.Add(presets);

        var dimGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        dimGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        dimGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        dimGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var wStack = new StackPanel();
        wStack.Children.Add(new TextBlock { Text = T("M.ResizeWidth"), Foreground = Theme("Muted"), FontSize = 12, Margin = new Thickness(0, 0, 0, 3) });
        widthBox.Text = "64";
        wStack.Children.Add(widthBox);
        dimGrid.Children.Add(wStack);
        var hStack = new StackPanel();
        hStack.Children.Add(new TextBlock { Text = T("M.ResizeHeight"), Foreground = Theme("Muted"), FontSize = 12, Margin = new Thickness(0, 0, 0, 3) });
        heightBox.Text = "64";
        hStack.Children.Add(heightBox);
        Grid.SetColumn(hStack, 2);
        dimGrid.Children.Add(hStack);
        blankPanel.Children.Add(dimGrid);
        bodyHost.Children.Add(blankPanel);

        // Template picker panel
        templatePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        templatePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        templatePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        templateList.DisplayMemberPath = nameof(TemplateChoice.Display);
        templateList.BorderBrush = Theme("Line");
        templateList.BorderThickness = new Thickness(1);
        templateList.SelectionChanged += (_, _) => UpdateTemplatePreview();
        templatePanel.Children.Add(templateList);

        var tplPreview = new StackPanel();
        Grid.SetColumn(tplPreview, 2);
        previewImage.Width = 176;
        previewImage.Height = 176;
        previewImage.Stretch = Stretch.Fill;
        RenderOptions.SetBitmapScalingMode(previewImage, BitmapScalingMode.NearestNeighbor);
        tplPreview.Children.Add(new Border
        {
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 8),
            Child = previewImage
        });
        previewDesc.Foreground = Theme("Muted");
        previewDesc.FontSize = 12;
        previewDesc.TextWrapping = TextWrapping.Wrap;
        tplPreview.Children.Add(previewDesc);
        templatePanel.Children.Add(tplPreview);
        templatePanel.Visibility = Visibility.Collapsed;
        bodyHost.Children.Add(templatePanel);

        var loaded = store.LoadAll(new List<string>());
        choices.AddRange(loaded.Select(t => new TemplateChoice { Template = t }));
        templateList.ItemsSource = choices;
        if (choices.Count > 0) templateList.SelectedIndex = 0;

        errorText.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B));
        errorText.FontSize = 12;
        errorText.TextWrapping = TextWrapping.Wrap;
        errorText.Margin = new Thickness(0, 6, 0, 4);
        Grid.SetRow(errorText, 3);
        root.Children.Add(errorText);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        Grid.SetRow(footer, 4);
        root.Children.Add(footer);

        var okBtn = new Button { Content = T("M.SubMap.CreateConfirm"), Padding = new Thickness(12, 5, 12, 5), FontWeight = FontWeights.SemiBold };
        okBtn.Click += (_, _) => Confirm();
        footer.Children.Add(okBtn);
        var cancelBtn = new Button { Content = T("M.Cancel"), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 0, 0) };
        cancelBtn.Click += (_, _) => { DialogResult = false; Close(); };
        footer.Children.Add(cancelBtn);

        UpdateModeVisibility();
    }

    private void UpdateModeVisibility()
    {
        bool isBlank = blankRadio.IsChecked == true;
        blankPanel.Visibility = isBlank ? Visibility.Visible : Visibility.Collapsed;
        templatePanel.Visibility = isBlank ? Visibility.Collapsed : Visibility.Visible;
        errorText.Text = "";
        if (!isBlank) UpdateTemplatePreview();
    }

    private void UpdateTemplatePreview()
    {
        if (templateList.SelectedItem is not TemplateChoice choice)
        {
            previewImage.Source = null;
            previewDesc.Text = "";
            return;
        }
        previewImage.Source = MapPngExporter.RenderTemplateThumbnail(choice.Template, 176);
        previewDesc.Text = string.IsNullOrWhiteSpace(choice.Template.Description)
            ? choice.Template.Name
            : choice.Template.Description;
    }

    private void Confirm()
    {
        if (templateRadio.IsChecked == true)
        {
            if (templateList.SelectedItem is not TemplateChoice choice)
            {
                errorText.Text = T("M.Tpl.Validation.Null");
                return;
            }
            int tw = choice.Template.Terrain?.Width ?? TerrainLayer.DefaultSize;
            int th = choice.Template.Terrain?.Height ?? TerrainLayer.DefaultSize;
            Result = new SubMapCreateSpec(tw, th, choice.Template);
            DialogResult = true;
            Close();
            return;
        }

        if (!int.TryParse(widthBox.Text.Trim(), out int w) ||
            !int.TryParse(heightBox.Text.Trim(), out int h) ||
            w < TerrainLayer.MinSize || w > TerrainLayer.MaxSize ||
            h < TerrainLayer.MinSize || h > TerrainLayer.MaxSize ||
            (long)w * h > TerrainLayer.MaxCells)
        {
            errorText.Text = T("M.ResizeInvalid");
            return;
        }
        Result = new SubMapCreateSpec(w, h, null);
        DialogResult = true;
        Close();
    }

    private static Brush Theme(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Black;
}

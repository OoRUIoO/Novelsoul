using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Optional template chooser. It only folds a plan into the given draft when the author presses
/// apply, and the plan never rewrites a same-named type or field. Closing the window changes nothing.
/// </summary>
internal sealed class TemplatePickerDialog : Window
{
    internal readonly ListBox templateList = new();
    internal readonly TextBlock previewTitle = new();
    internal readonly TextBlock previewBody = new();
    internal readonly ScrollViewer previewScroll = new();
    internal readonly TextBlock noteText = new();
    internal readonly Button applyButton;
    internal readonly Button skipButton;

    private readonly KnowledgeBase target;
    private readonly List<Row> rows;
    private TemplatePlan? plan;

    private sealed class Row
    {
        public required NovelTemplate Template { get; init; }
        public string Display => Template.DisplayName;
    }

    internal NovelTemplate? Applied { get; private set; }

    internal TemplatePickerDialog(KnowledgeBase target)
    {
        this.target = target;
        Title = T("K.TemplateTitle");
        Width = 680;
        Height = 520;
        MinWidth = 560;
        MinHeight = 440;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)Application.Current.FindResource("Paper");
        Foreground = (Brush)Application.Current.FindResource("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 14;

        var root = new Grid { Margin = new Thickness(22, 18, 22, 16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var heading = new TextBlock
        {
            Text = T("K.TemplateTitle"), FontSize = 20, FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.FindResource("Accent"), Margin = new Thickness(0, 0, 0, 4)
        };
        root.Children.Add(heading);

        var lead = new TextBlock
        {
            Text = T("K.TemplateLead"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14),
            Foreground = (Brush)Application.Current.FindResource("Muted"), MaxWidth = 620,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Grid.SetRow(lead, 1);
        root.Children.Add(lead);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 2);
        root.Children.Add(body);

        rows = NovelTemplates.All.Select(template => new Row { Template = template }).ToList();
        templateList.ItemsSource = rows;
        templateList.DisplayMemberPath = nameof(Row.Display);
        templateList.SelectionChanged += (_, _) => UpdatePreview();
        templateList.Margin = new Thickness(0, 0, 0, 0);
        templateList.SetValue(AutomationProperties.NameProperty, T("K.TemplateTitle"));
        body.Children.Add(templateList);

        var previewPanel = new Grid();
        previewPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        previewPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        previewTitle.FontSize = 17;
        previewTitle.FontWeight = FontWeights.SemiBold;
        previewTitle.Margin = new Thickness(0, 2, 0, 8);
        previewPanel.Children.Add(previewTitle);
        previewScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        previewScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        previewScroll.Content = previewBody;
        previewScroll.Focusable = true;
        previewScroll.IsTabStop = true;
        previewScroll.Padding = new Thickness(0, 0, 10, 0);
        previewScroll.SetValue(AutomationProperties.NameProperty, T("K.TemplateTitle"));
        Grid.SetRow(previewScroll, 1);
        previewBody.TextWrapping = TextWrapping.Wrap;
        previewBody.LineHeight = 21;
        previewPanel.Children.Add(previewScroll);
        Grid.SetColumn(previewPanel, 2);
        body.Children.Add(previewPanel);

        var footer = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetRow(footer, 3);
        root.Children.Add(footer);

        noteText.Text = T("K.TemplateNote");
        noteText.TextWrapping = TextWrapping.Wrap;
        noteText.FontSize = 12;
        noteText.Foreground = (Brush)Application.Current.FindResource("Muted");
        noteText.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(noteText);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(actions, 1);
        footer.Children.Add(actions);
        skipButton = new Button
        {
            Content = T("K.TemplateSkip"), Padding = new Thickness(14, 5, 14, 5), IsCancel = true,
            IsDefault = true, Margin = new Thickness(14, 0, 8, 0)
        };
        skipButton.SetValue(AutomationProperties.NameProperty, T("K.TemplateSkip"));
        applyButton = new Button
        {
            Content = T("K.TemplateApply"), Padding = new Thickness(14, 5, 14, 5), IsDefault = false
        };
        applyButton.SetValue(AutomationProperties.NameProperty, T("K.TemplateApply"));
        applyButton.Click += (_, _) => ApplySelection();
        actions.Children.Add(skipButton);
        actions.Children.Add(applyButton);
        Content = root;

        var localizer = new LocalizedWindow();
        localizer.Capture(this);
        localizer.Add(() =>
        {
            int index = templateList.SelectedIndex;
            templateList.Items.Refresh();
            templateList.SelectedIndex = index;
            lead.Text = T("K.TemplateLead");
            noteText.Text = T("K.TemplateNote");
            UpdatePreview();
        });
        Localization.Changed += localizer.Refresh;
        Closed += (_, _) => Localization.Changed -= localizer.Refresh;

        Loaded += (_, _) =>
        {
            templateList.SelectedIndex = rows.Count > 0 ? 0 : -1;
            templateList.Focus();
        };
    }

    private void UpdatePreview()
    {
        if (templateList.SelectedItem is not Row row)
        {
            plan = null;
            previewTitle.Text = "";
            previewBody.Text = T("K.TemplatePreviewEmpty");
            applyButton.IsEnabled = false;
            previewScroll.ScrollToTop();
            return;
        }
        plan = TemplateInstaller.Plan(target, row.Template);
        previewScroll.ScrollToTop();
        previewTitle.Text = $"{row.Template.DisplayName} · v{row.Template.Version}";
        var lines = new List<string> { row.Template.Description, "" };
        foreach (TemplatePlanItem item in plan.Items)
        {
            lines.Add(item.IsNewType
                ? T("K.TemplateNewType", item.Target.Name)
                : T("K.TemplateExistingType", item.Target.Name));
            if (item.Fields.Count > 0)
                lines.Add(T("K.TemplateFieldNames",
                    string.Join("、", item.Fields.Select(field => $"{field.Name}（{T("Kb.Kind." + field.Kind)}）"))));
        }
        if (plan.AlreadyApplied)
        {
            lines.Clear();
            lines.Add(T("K.TemplateAlreadyApplied", plan.AppliedVersion));
        }
        else if (!plan.HasChanges)
        {
            lines.Add("");
            lines.Add(T("K.TemplateNoChanges"));
        }
        previewBody.Text = string.Join(Environment.NewLine, lines);
        applyButton.IsEnabled = plan.HasChanges;
    }

    private void ApplySelection()
    {
        if (plan is not { HasChanges: true } current) return;
        TemplateInstaller.Apply(target, current.Template);
        Applied = current.Template;
        DialogResult = true;
    }
}

using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Novelsoul;

/// <summary>
/// 右栏花笺灵感便签面板：每本书独立存储，轻量化纸色卡片展示，防抖自动保存，支持纸色筛选、
/// 快捷灵感窗随呼随记、独立磁贴浮窗对照写作以及软删除恢复（不做 Markdown）。
/// 旧版文字设定以原始条目编号和类别出现在同一列表中，编辑会写回原条目。
/// </summary>
public sealed class MemoPanel : Grid
{
    private const int DebounceMilliseconds = 700;

    private static readonly string ItemTemplateXaml = """
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Border Background="{Binding BackgroundBrush}" BorderBrush="{Binding BorderBrush}"
                  BorderThickness="1" CornerRadius="7" Padding="8,6,8,6" Margin="0,0,0,5">
            <Grid>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width="3"/>
                <ColumnDefinition Width="*"/>
              </Grid.ColumnDefinitions>
              <Border Grid.Column="0" Background="{Binding AccentBrush}" CornerRadius="2" Margin="0,1,7,1"/>
              <StackPanel Grid.Column="1">
                <DockPanel LastChildFill="True">
                  <TextBlock DockPanel.Dock="Right" Text="{Binding TimeBadge}" Foreground="#68727D"
                             FontSize="10" Margin="6,1,0,0" VerticalAlignment="Center"/>
                  <TextBlock Text="{Binding Header}" FontWeight="SemiBold" FontSize="12.5"
                             Foreground="#20242B" TextTrimming="CharacterEllipsis"/>
                </DockPanel>
                <TextBlock Text="{Binding Snippet}" Foreground="#58635A" FontSize="11" Margin="0,2,0,0"
                           MaxHeight="30" TextWrapping="Wrap" TextTrimming="CharacterEllipsis"
                           Visibility="{Binding SnippetVisibility}"/>
              </StackPanel>
            </Grid>
          </Border>
        </DataTemplate>
        """;

    private static readonly string ItemContainerStyleXaml = """
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ListBoxItem">
          <Setter Property="HorizontalContentAlignment" Value="Stretch"/>
          <Setter Property="Padding" Value="0"/>
          <Setter Property="Margin" Value="0"/>
          <Setter Property="Background" Value="Transparent"/>
          <Setter Property="BorderThickness" Value="1.5"/>
          <Setter Property="BorderBrush" Value="Transparent"/>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="ListBoxItem">
                <Border Background="Transparent" BorderBrush="{TemplateBinding BorderBrush}"
                        BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="8">
                  <ContentPresenter/>
                </Border>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
          <Style.Triggers>
            <Trigger Property="IsSelected" Value="True">
              <Setter Property="BorderBrush" Value="#315A42"/>
            </Trigger>
          </Style.Triggers>
        </Style>
        """;

    private readonly TextBlock heading = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = MemoTheme.InkBrush, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock countBadge = new() { FontSize = 11, Foreground = MemoTheme.MutedBrush, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Button newButton = new();
    private readonly Button expandCodexButton = new();
    private readonly Button quickButton = new();
    private readonly Button deletedButton = new();
    private readonly TextBox search = new();
    private readonly TextBlock searchHint = new() { FontSize = 12, Foreground = MemoTheme.MutedBrush, Opacity = 0.65, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button clearSearchButton = new();
    private readonly Border filterRow = new();
    private readonly ListBox list = new();
    private readonly GridSplitter editorSplitter = new();
    private readonly Border editorFrame = new();
    private readonly Grid editor = new();
    private readonly TextBox titleBox = new();
    private readonly TextBlock titleHint = new() { FontSize = 13, Foreground = MemoTheme.MutedBrush, Opacity = 0.6, IsHitTestVisible = false };
    private readonly TextBox bodyBox = new();
    private readonly TextBlock bodyHint = new() { FontSize = 12.5, Foreground = MemoTheme.MutedBrush, Opacity = 0.6, IsHitTestVisible = false };
    private readonly DockPanel sourceBar = new() { LastChildFill = true, Margin = new Thickness(0, 3, 0, 1), Visibility = Visibility.Collapsed };
    private readonly TextBlock sourceLabel = new() { FontSize = 11, Foreground = MemoTheme.MutedBrush, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button jumpSourceButton = new();
    private readonly TextBlock status = new() { FontSize = 11, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock legacyHint = new() { FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly Button pinButton = new();
    private readonly Button floatButton = new();
    private readonly Button openInCodexButton = new();
    private readonly Button copyButton = new();
    private readonly Button deleteButton = new();
    private readonly Button retryButton = new();
    private readonly MenuItem openInCodexMenuItem = new();
    private readonly MenuItem floatMenuItem = new();
    private readonly MenuItem pinMenuItem = new();
    private readonly MenuItem deleteMenuItem = new();
    private readonly Brush deleteDefaultForeground;
    private readonly UIElement editorSwatchStrip;
    private readonly List<(string? Key, Border Ring, Ellipse Dot)> filterSwatches = new();
    private readonly List<(string? Key, Border Ring, Ellipse Dot)> editorSwatches = new();
    private readonly TextBlock emptyText = new();
    private readonly Button emptyAction = new();
    private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(DebounceMilliseconds) };
    private readonly StackPanel _emptyPanel;

    private Book? book;
    private Guid? currentId;
    /// <summary>The memo the text boxes belong to. It outlives list filtering and view switches.</summary>
    private Guid? editingId;
    private string? colorFilter;
    private bool loading;
    private bool dirty;
    private bool showDeleted;
    private string lastSavedText = string.Empty;

    public MemoPanel()
    {
        Background = Brushes.Transparent;
        deleteDefaultForeground = deleteButton.Foreground;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.2, GridUnitType.Star), MinHeight = 50 });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 152 });

        var header = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 6) };
        deletedButton.Padding = new Thickness(7, 3, 7, 3);
        deletedButton.FontSize = 11.5;
        deletedButton.Cursor = Cursors.Hand;
        deletedButton.Click += (_, _) => ToggleDeleted();
        DockPanel.SetDock(deletedButton, Dock.Right);
        header.Children.Add(deletedButton);

        quickButton.Content = "⚡";
        quickButton.Padding = new Thickness(6, 3, 6, 3);
        quickButton.Margin = new Thickness(0, 0, 4, 0);
        quickButton.FontSize = 11.5;
        quickButton.Cursor = Cursors.Hand;
        quickButton.Click += (_, _) => QuickCaptureRequested?.Invoke();
        DockPanel.SetDock(quickButton, Dock.Right);
        header.Children.Add(quickButton);

        newButton.Padding = new Thickness(7, 3, 7, 3);
        newButton.Margin = new Thickness(0, 0, 3, 0);
        newButton.FontSize = 11.5;
        newButton.FontWeight = FontWeights.SemiBold;
        newButton.Background = MemoTheme.ActiveRingBrush;
        newButton.Foreground = Brushes.White;
        newButton.BorderThickness = new Thickness(0);
        newButton.Cursor = Cursors.Hand;
        newButton.Click += (_, _) => CreateMemo();
        DockPanel.SetDock(newButton, Dock.Right);
        header.Children.Add(newButton);

        expandCodexButton.Padding = new Thickness(6, 3, 6, 3);
        expandCodexButton.Margin = new Thickness(0, 0, 3, 0);
        expandCodexButton.FontSize = 11.5;
        expandCodexButton.FontWeight = FontWeights.SemiBold;
        expandCodexButton.Foreground = MemoTheme.ActiveRingBrush;
        expandCodexButton.Background = Brushes.White;
        expandCodexButton.BorderBrush = MemoTheme.ActiveRingBrush;
        expandCodexButton.BorderThickness = new Thickness(1);
        expandCodexButton.Cursor = Cursors.Hand;
        expandCodexButton.Click += (_, _) => OpenCodex(currentId);
        DockPanel.SetDock(expandCodexButton, Dock.Right);
        header.Children.Add(expandCodexButton);

        var titleGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleGroup.Children.Add(heading);
        titleGroup.Children.Add(countBadge);
        header.Children.Add(titleGroup);
        SetRow(header, 0);
        Children.Add(header);

        var searchAndFilter = new StackPanel { Margin = new Thickness(0, 0, 0, 5) };
        var searchFrame = new Border
        {
            Background = Brushes.White,
            BorderBrush = MemoTheme.SubtleBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 3, 5, 3)
        };
        var searchGrid = new Grid();
        search.BorderThickness = new Thickness(0);
        search.Background = Brushes.Transparent;
        search.Padding = new Thickness(0, 0, 18, 0);
        search.FontSize = 12;
        search.VerticalContentAlignment = VerticalAlignment.Center;
        search.TextChanged += (_, _) =>
        {
            UpdateSearchChrome();
            RefreshList(keepSelection: true);
        };
        searchHint.Margin = new Thickness(2, 0, 18, 0);
        clearSearchButton.Content = "×";
        clearSearchButton.Width = 18;
        clearSearchButton.Height = 18;
        clearSearchButton.Padding = new Thickness(0);
        clearSearchButton.FontSize = 12;
        clearSearchButton.Background = Brushes.Transparent;
        clearSearchButton.BorderThickness = new Thickness(0);
        clearSearchButton.Foreground = MemoTheme.MutedBrush;
        clearSearchButton.HorizontalAlignment = HorizontalAlignment.Right;
        clearSearchButton.VerticalAlignment = VerticalAlignment.Center;
        clearSearchButton.Visibility = Visibility.Collapsed;
        clearSearchButton.Cursor = Cursors.Hand;
        clearSearchButton.Click += (_, _) => search.Text = string.Empty;
        searchGrid.Children.Add(search);
        searchGrid.Children.Add(searchHint);
        searchGrid.Children.Add(clearSearchButton);
        searchFrame.Child = searchGrid;
        searchAndFilter.Children.Add(searchFrame);

        filterRow.Margin = new Thickness(1, 5, 0, 0);
        filterRow.Child = MemoTheme.BuildSwatchStrip(filterSwatches, SetColorFilter, includeAllOption: true, dotSize: 12);
        searchAndFilter.Children.Add(filterRow);
        SetRow(searchAndFilter, 1);
        Children.Add(searchAndFilter);

        list.BorderThickness = new Thickness(0);
        list.Background = Brushes.Transparent;
        list.Padding = new Thickness(0);
        list.ItemTemplate = (DataTemplate)XamlReader.Parse(ItemTemplateXaml);
        list.ItemContainerStyle = (Style)XamlReader.Parse(ItemContainerStyleXaml);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        list.SelectionChanged += (_, _) => OnListSelection();
        list.MouseDoubleClick += (_, _) => OpenSelectedTile();
        list.Margin = new Thickness(0, 0, 0, 5);

        openInCodexMenuItem.Click += (_, _) => OpenCodex(currentId);
        floatMenuItem.Click += (_, _) => OpenSelectedTile();
        pinMenuItem.Click += (_, _) => TogglePin();
        deleteMenuItem.Click += (_, _) => DeleteCurrent();
        var listMenu = new ContextMenu();
        listMenu.Items.Add(openInCodexMenuItem);
        listMenu.Items.Add(floatMenuItem);
        listMenu.Items.Add(pinMenuItem);
        listMenu.Items.Add(deleteMenuItem);
        list.ContextMenu = listMenu;
        SetRow(list, 2);
        Children.Add(list);

        var emptyPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8) };
        emptyText.TextWrapping = TextWrapping.Wrap;
        emptyText.TextAlignment = TextAlignment.Center;
        emptyText.FontSize = 12;
        emptyText.Foreground = MemoTheme.MutedBrush;
        emptyText.Margin = new Thickness(0, 0, 0, 8);
        emptyAction.Padding = new Thickness(10, 4, 10, 4);
        emptyAction.Cursor = Cursors.Hand;
        emptyAction.Click += (_, _) => CreateMemo();
        emptyPanel.Children.Add(emptyText);
        emptyPanel.Children.Add(emptyAction);
        SetRow(emptyPanel, 2);
        Children.Add(emptyPanel);
        emptyPanel.Visibility = Visibility.Collapsed;
        _emptyPanel = emptyPanel;

        editorFrame.CornerRadius = new CornerRadius(8);
        editorFrame.BorderThickness = new Thickness(1);
        editorFrame.Padding = new Thickness(8, 6, 8, 6);
        editorFrame.Child = editor;

        editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        editor.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 40 });
        editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var titleHost = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        titleBox.Padding = new Thickness(2, 2, 2, 3);
        titleBox.FontSize = 13;
        titleBox.FontWeight = FontWeights.SemiBold;
        titleBox.Foreground = MemoTheme.InkBrush;
        titleBox.Background = Brushes.Transparent;
        titleBox.BorderThickness = new Thickness(0, 0, 0, 1);
        titleBox.TextChanged += (_, _) => OnEditorChanged();
        titleHint.Margin = new Thickness(4, 2, 2, 3);
        titleHost.Children.Add(titleBox);
        titleHost.Children.Add(titleHint);
        SetRow(titleHost, 0);
        editor.Children.Add(titleHost);

        var bodyHost = new Grid();
        bodyBox.Padding = new Thickness(2, 2, 2, 2);
        bodyBox.FontSize = 12.5;
        bodyBox.Foreground = MemoTheme.InkBrush;
        bodyBox.Background = Brushes.Transparent;
        bodyBox.BorderThickness = new Thickness(0);
        bodyBox.AcceptsReturn = true;
        bodyBox.TextWrapping = TextWrapping.Wrap;
        bodyBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        bodyBox.TextChanged += (_, _) => OnEditorChanged();
        bodyHint.Margin = new Thickness(4, 2, 2, 2);
        bodyHost.Children.Add(bodyBox);
        bodyHost.Children.Add(bodyHint);
        SetRow(bodyHost, 1);
        editor.Children.Add(bodyHost);

        jumpSourceButton.Padding = new Thickness(6, 1, 6, 1);
        jumpSourceButton.Margin = new Thickness(6, 0, 0, 0);
        jumpSourceButton.FontSize = 11;
        jumpSourceButton.Cursor = Cursors.Hand;
        jumpSourceButton.Click += (_, _) => JumpToSelectedSource();
        DockPanel.SetDock(jumpSourceButton, Dock.Right);
        sourceBar.Children.Add(jumpSourceButton);
        sourceBar.Children.Add(sourceLabel);
        SetRow(sourceBar, 2);
        editor.Children.Add(sourceBar);

        var metaRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 4, 0, 2) };
        editorSwatchStrip = MemoTheme.BuildSwatchStrip(editorSwatches, PickEditorColor, includeAllOption: false, dotSize: 12);
        if (editorSwatchStrip is FrameworkElement swatchElement)
        {
            swatchElement.Margin = new Thickness(0, 0, 6, 0);
            swatchElement.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(swatchElement, Dock.Left);
        }
        metaRow.Children.Add(editorSwatchStrip);
        status.Foreground = MemoTheme.MutedBrush;
        metaRow.Children.Add(status);
        SetRow(metaRow, 3);
        editor.Children.Add(metaRow);

        var actions = new WrapPanel { Margin = new Thickness(0, 3, 0, 0) };
        foreach (Button btn in new[] { pinButton, floatButton, openInCodexButton, copyButton, deleteButton, retryButton })
        {
            btn.Padding = new Thickness(6, 2, 6, 2);
            btn.Margin = new Thickness(0, 0, 4, 2);
            btn.FontSize = 11.5;
            btn.Cursor = Cursors.Hand;
        }
        pinButton.Click += (_, _) => TogglePin();
        actions.Children.Add(pinButton);
        floatButton.Click += (_, _) => OpenSelectedTile();
        actions.Children.Add(floatButton);
        openInCodexButton.Visibility = Visibility.Collapsed;
        openInCodexButton.Foreground = MemoTheme.ActiveRingBrush;
        openInCodexButton.Click += (_, _) => OpenCodex(currentId);
        actions.Children.Add(openInCodexButton);
        copyButton.Click += (_, _) => CopyCurrent();
        actions.Children.Add(copyButton);
        deleteButton.Click += (_, _) => DeleteCurrent();
        actions.Children.Add(deleteButton);
        retryButton.Visibility = Visibility.Collapsed;
        retryButton.Click += (_, _) => FlushNow();
        actions.Children.Add(retryButton);
        SetRow(actions, 4);
        editor.Children.Add(actions);

        legacyHint.Foreground = MemoTheme.MutedBrush;
        legacyHint.Margin = new Thickness(0, 2, 0, 0);
        SetRow(legacyHint, 5);
        editor.Children.Add(legacyHint);

        editorSplitter.ResizeDirection = GridResizeDirection.Rows;
        editorSplitter.ResizeBehavior = GridResizeBehavior.PreviousAndNext;
        editorSplitter.HorizontalAlignment = HorizontalAlignment.Stretch;
        editorSplitter.VerticalAlignment = VerticalAlignment.Center;
        editorSplitter.Height = 6;
        editorSplitter.Background = Brushes.Transparent;
        editorSplitter.Cursor = Cursors.SizeNS;
        editorSplitter.ShowsPreview = false;
        editorSplitter.Template = (ControlTemplate)XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="GridSplitter">
              <Border Background="Transparent" Height="6">
                <Border Height="2" Width="36" CornerRadius="1" Background="#D0D5CB"
                        HorizontalAlignment="Center" VerticalAlignment="Center"/>
              </Border>
            </ControlTemplate>
            """);
        AutomationProperties.SetName(editorSplitter, "调节便签列表与编辑区高度");
        SetRow(editorSplitter, 3);
        Children.Add(editorSplitter);

        SetRow(editorFrame, 4);
        Children.Add(editorFrame);

        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            FlushNow();
        };
        Localization.Changed += OnLanguageChanged;
        Unloaded += (_, _) => Localization.Changed -= OnLanguageChanged;
        ApplyEditorPaperTheme(null);
        ApplyLanguage();
    }

    /// <summary>由宿主提供保存动作；返回 null 表示成功，否则返回错误文本。</summary>
    public Func<string?>? SaveRequested { get; set; }

    /// <summary>测试/宿主钩子：确认对话框。默认使用 MessageBox。</summary>
    public Func<string, bool>? ConfirmHook { get; set; }

    /// <summary>宿主回调：弹出指定便签的独立花笺磁贴窗口。</summary>
    public Action<Guid>? OpenTileRequested { get; set; }

    /// <summary>宿主回调：便签内容、颜色、置顶或删除发生变化时触发，用于同步独立磁贴。</summary>
    public Action<Guid?>? MemoChanged { get; set; }

    /// <summary>宿主回调：打开随呼随记快捷灵感窗。</summary>
    public Action? QuickCaptureRequested { get; set; }

    /// <summary>宿主回调：从带来源的便签跳回原文章节。</summary>
    public Action<Guid, MemoSource>? JumpToSourceRequested { get; set; }

    /// <summary>宿主回调：打开或激活独立设定集大页面，可选定位到指定条目。</summary>
    public Action<Guid?>? OpenCodexRequested { get; set; }

    public Book? CurrentBook => book;

    public Guid? CurrentMemoId => currentId;

    public string? ActiveColorFilter => colorFilter;

    public bool HasUnsavedChanges => dirty;

    public bool IsShowingDeleted => showDeleted;

    public ListBox MemoList => list;

    public TextBox MemoTitleBox => titleBox;

    public TextBox MemoBodyBox => bodyBox;

    public TextBlock MemoStatus => status;

    public Button ExpandCodexButton => expandCodexButton;

    public Button OpenInCodexButton => openInCodexButton;

    public Button FloatButton => floatButton;

    public Button CopyButton => copyButton;

    public Button JumpSourceButton => jumpSourceButton;

    public void SetBook(Book? value)
    {
        if (ReferenceEquals(book, value))
        {
            RefreshAll();
            return;
        }

        // Keep the draft of the old book before switching: a failed save must not silently drop it.
        if (!FlushNow() && dirty) return;
        book = value;
        currentId = null;
        editingId = null;
        colorFilter = null;
        dirty = false;
        showDeleted = false;
        lastSavedText = string.Empty;
        MemoTheme.HighlightSwatch(filterSwatches, colorFilter, matchDefaultAsNull: false);
        RefreshAll();
    }

    public void SetColorFilter(string? colorKey)
    {
        string? normalized = string.IsNullOrWhiteSpace(colorKey) ? null : colorKey.Trim().ToLowerInvariant();
        if (string.Equals(colorFilter, normalized, StringComparison.Ordinal)) return;
        colorFilter = normalized;
        MemoTheme.HighlightSwatch(filterSwatches, colorFilter, matchDefaultAsNull: false);
        RefreshList(keepSelection: true);
    }

    public void SelectMemoById(Guid id)
    {
        if (book == null) return;
        if (!FlushNow() && dirty) return;
        showDeleted = false;
        ApplyHeader();
        currentId = id;
        RefreshList(keepSelection: true);
        LoadEditor();
    }

    /// <summary>
    /// Refreshes the list and editor when a floating tile updates or recolours a memo.
    /// An unrelated unsaved draft in this panel is never overwritten.
    /// </summary>
    public void RefreshAfterTileChange(Guid memoId)
    {
        if (book == null) return;
        if (dirty && editingId != memoId)
        {
            RefreshList(keepSelection: true);
            return;
        }
        if (currentId == memoId) dirty = false;
        RefreshAll();
        if (currentId == memoId) LoadEditor();
    }

    /// <summary>
    /// Writes the editor into the model and saves. A clean panel counts as success; when the save
    /// fails the draft stays in the model, <see cref="HasUnsavedChanges"/> stays true and the retry
    /// button stays visible, so the text is never dropped.
    /// </summary>
    public bool FlushNow()
    {
        debounce.Stop();
        if (book == null)
        {
            dirty = false;
            return true;
        }

        CommitEditor();
        if (!dirty)
        {
            return true;
        }

        Guid? savedId = editingId;
        status.Text = T("Memo.Saving");
        status.Foreground = MemoTheme.MutedBrush;
        retryButton.Visibility = Visibility.Collapsed;
        string? error = SaveRequested?.Invoke();
        if (error == null)
        {
            dirty = false;
            lastSavedText = bodyBox.Text;
            status.Text = T("Memo.Saved", DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture));
            RefreshList(keepSelection: true);
            MemoChanged?.Invoke(savedId);
            return true;
        }

        status.Text = T("Memo.SaveFailed", error);
        status.Foreground = MemoTheme.DangerBrush;
        retryButton.Visibility = Visibility.Visible;
        retryButton.Content = T("Memo.Retry");
        return false;
    }

    public void ReloadFromBook()
    {
        dirty = false;
        RefreshAll();
        if (currentId != null) LoadEditor();
    }

    private void RefreshAll()
    {
        bool hasBook = book != null;
        newButton.IsEnabled = hasBook;
        expandCodexButton.IsEnabled = hasBook;
        quickButton.IsEnabled = hasBook;
        deletedButton.IsEnabled = hasBook;
        search.IsEnabled = hasBook;
        editor.IsEnabled = hasBook && currentId != null;
        RefreshList(keepSelection: true);
    }

    private void RefreshList(bool keepSelection)
    {
        if (book == null)
        {
            list.ItemsSource = null;
            countBadge.Text = string.Empty;
            EmptyState(false);
            UpdateActions();
            return;
        }

        List<MemoRow> rows = showDeleted
            ? MemoModel.ListDeleted(book, search.Text)
            : MemoModel.List(book, search.Text, deletedToo: false, colorFilter: colorFilter);
        var items = new List<MemoItem>(rows.Count);
        foreach (MemoRow row in rows)
        {
            items.Add(new MemoItem(book, row, showDeleted));
        }

        int totalCount = showDeleted
            ? rows.Count
            : MemoModel.List(book, string.Empty, deletedToo: false).Count;
        countBadge.Text = totalCount > 0 ? totalCount.ToString(CultureInfo.InvariantCulture) : string.Empty;

        Guid? keep = keepSelection ? currentId : null;
        loading = true;
        list.ItemsSource = items;
        if (keep != null)
        {
            MemoItem? match = items.FirstOrDefault(i => i.Id == keep.Value);
            if (match != null)
            {
                list.SelectedItem = match;
            }
        }

        loading = false;

        // 当前便签被搜索或纸色筛选隐藏时不清空编辑目标，避免输入写到另一条便签。
        bool hasRows = items.Count > 0;
        bool filtered = !string.IsNullOrWhiteSpace(search.Text) || colorFilter != null;
        EmptyState(!hasRows);
        if (!hasRows)
        {
            emptyText.Text = T(showDeleted ? "Memo.DeletedEmpty" : filtered ? "Memo.NoMatch" : "Memo.Empty");
            emptyAction.Content = T("Memo.EmptyAction");
            emptyAction.Visibility = !showDeleted && !filtered && book != null ? Visibility.Visible : Visibility.Collapsed;
        }

        if (currentId == null && items.Count > 0 && !showDeleted)
        {
            list.SelectedIndex = 0;
        }

        if (currentId == null) LoadEditor();

        UpdateActions();
    }

    private void EmptyState(bool show)
    {
        _emptyPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        list.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnListSelection()
    {
        if (loading)
        {
            return;
        }

        if (list.SelectedItem is not MemoItem item)
        {
            return;
        }

        if (currentId == item.Id)
        {
            return;
        }

        // Save the previous draft first; keep the old row selected when that save fails so the
        // author sees the failure together with the text they typed.
        if (!FlushNow() && dirty)
        {
            loading = true;
            list.SelectedItem = list.Items.OfType<MemoItem>()
                .FirstOrDefault(entry => entry.Id == currentId);
            loading = false;
            return;
        }

        currentId = item.Id;
        LoadEditor();
    }

    private void LoadEditor()
    {
        if (book == null || currentId is not { } id)
        {
            loading = true;
            editingId = null;
            titleBox.Text = string.Empty;
            bodyBox.Text = string.Empty;
            UpdateEditorHints();
            ApplyEditorPaperTheme(null);
            loading = false;
            status.Text = T("Memo.SelectAny");
            status.Foreground = MemoTheme.MutedBrush;
            editor.IsEnabled = false;
            UpdateActions();
            return;
        }

        MemoRow? row = MemoModel.List(book, string.Empty, deletedToo: true).FirstOrDefault(r => r.Id == id);
        if (row == null)
        {
            currentId = null;
            editingId = null;
            editor.IsEnabled = false;
            ApplyEditorPaperTheme(null);
            UpdateActions();
            return;
        }

        loading = true;
        titleBox.Text = row.Title;
        bodyBox.Text = row.Text;
        lastSavedText = row.Text;
        editingId = id;
        UpdateEditorHints();
        ApplyEditorPaperTheme(row.ColorKey);
        loading = false;
        dirty = false;
        editor.IsEnabled = true;
        bool readable = !showDeleted;
        titleBox.IsReadOnly = !readable;
        bodyBox.IsReadOnly = !readable;
        legacyHint.Visibility = row.Legacy && !showDeleted ? Visibility.Visible : Visibility.Collapsed;
        legacyHint.Text = T("Memo.LegacyHint");
        status.Foreground = MemoTheme.MutedBrush;
        status.Text = row.UpdatedAt is { } updated
            ? T("Memo.Saved", updated.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture))
            : string.Empty;
        retryButton.Visibility = Visibility.Collapsed;
        UpdateActions();
    }

    private void ApplyEditorPaperTheme(string? colorKey)
    {
        MemoColorStyle style = MemoColors.Resolve(colorKey);
        editorFrame.Background = MemoTheme.BrushFromHex(style.Background);
        editorFrame.BorderBrush = MemoTheme.BrushFromHex(style.Border);
        titleBox.BorderBrush = MemoTheme.BrushFromHex(style.Border);
        MemoTheme.HighlightSwatch(editorSwatches, colorKey);
    }

    private void UpdateActions()
    {
        bool editable = currentId != null && !showDeleted;
        bool legacy = book != null && currentId is { } id && MemoModel.IsLegacy(book, id);
        Memo? currentMemo = book != null && currentId is { } cid && !legacy ? MemoModel.Find(book, cid) : null;
        editorSwatchStrip.Visibility = editable && !legacy ? Visibility.Visible : Visibility.Collapsed;
        pinButton.Visibility = editable && !legacy ? Visibility.Visible : Visibility.Collapsed;
        floatButton.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        openInCodexButton.Visibility = editable && currentMemo?.Structure != null ? Visibility.Visible : Visibility.Collapsed;
        openInCodexButton.Content = T("Codex.EditInWindow");
        AutomationProperties.SetName(openInCodexButton, T("Codex.EditInWindow"));
        copyButton.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        deleteButton.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        deleteButton.Foreground = MemoTheme.DangerBrush;
        deleteButton.Content = T(showDeleted ? "Memo.Purge" : "Memo.Delete");
        AutomationProperties.SetName(deleteButton, deleteButton.Content as string ?? string.Empty);

        floatButton.Content = T("Memo.Float");
        floatButton.ToolTip = T("Memo.FloatTip");
        AutomationProperties.SetName(floatButton, T("Memo.Float"));

        copyButton.Content = T("Memo.Copy");
        AutomationProperties.SetName(copyButton, T("Memo.Copy"));

        if (book != null && currentId is { } pinId && !legacy)
        {
            bool pinned = MemoModel.Find(book, pinId)?.Pinned ?? false;
            pinButton.Content = T(pinned ? "Memo.Unpin" : "Memo.Pin");
            AutomationProperties.SetName(pinButton, T(pinned ? "Memo.UnpinAutomation" : "Memo.PinAutomation"));
            pinMenuItem.Header = pinButton.Content;
        }
        else
        {
            pinMenuItem.Header = T("Memo.Pin");
        }

        if (showDeleted && currentId != null)
        {
            deleteButton.Content = T("Memo.Restore");
            deleteButton.Foreground = deleteDefaultForeground;
            AutomationProperties.SetName(deleteButton, T("Memo.Restore"));
            deleteButton.Visibility = Visibility.Visible;
        }

        openInCodexMenuItem.Header = T("Codex.EditInWindow");
        openInCodexMenuItem.IsEnabled = editable;
        floatMenuItem.Header = T("Memo.Float");
        floatMenuItem.IsEnabled = editable;
        pinMenuItem.IsEnabled = editable && !legacy;
        deleteMenuItem.Header = deleteButton.Content;
        deleteMenuItem.IsEnabled = currentId != null;

        MemoSource? source = editable && book != null && currentId is { } srcId
            ? MemoModel.Find(book, srcId)?.Source
            : null;
        if (source != null)
        {
            string entryTitle = book?.Entries.FirstOrDefault(e => e.Id == source.EntryId)?.Title ?? source.EntryTitle;
            sourceLabel.Text = "📍 " + T("Memo.SourceBadge", entryTitle);
            sourceLabel.ToolTip = source.Excerpt;
            jumpSourceButton.Content = T("Memo.JumpSource");
            jumpSourceButton.ToolTip = T("Memo.JumpSourceTip");
            AutomationProperties.SetName(jumpSourceButton, T("Memo.JumpSource"));
            sourceBar.Visibility = Visibility.Visible;
        }
        else
        {
            sourceBar.Visibility = Visibility.Collapsed;
        }
    }

    private void JumpToSelectedSource()
    {
        if (book == null || showDeleted || currentId is not { } id) return;
        MemoSource? source = MemoModel.Find(book, id)?.Source;
        if (source == null) return;
        if (!FlushNow() && dirty) return;
        JumpToSourceRequested?.Invoke(id, source);
    }

    private void PickEditorColor(string? colorKey)
    {
        if (book == null || currentId is not { } id || showDeleted || colorKey == null) return;
        if (!FlushNow() && dirty) return;
        if (!MemoModel.SetColor(book, id, colorKey)) return;

        ApplyEditorPaperTheme(colorKey);
        RefreshList(keepSelection: true);
        RequestSave();
        MemoChanged?.Invoke(id);
    }

    private void CreateMemo()
    {
        if (book == null)
        {
            return;
        }

        if (!FlushNow() && dirty) return;
        showDeleted = false;
        search.Text = string.Empty;
        string? initialColor = colorFilter != null && MemoColors.IsValid(colorFilter) ? colorFilter : null;
        Memo memo = MemoModel.New(book, string.Empty, string.Empty, initialColor);
        currentId = memo.Id;
        editingId = memo.Id;
        dirty = false;
        ApplyHeader();
        RefreshList(keepSelection: true);
        LoadEditor();
        titleBox.Focus();
        RequestSave();
    }

    private void TogglePin()
    {
        if (book == null || currentId is not { } id)
        {
            return;
        }

        if (!MemoModel.TogglePin(book, id)) return;
        RefreshList(keepSelection: true);
        UpdateActions();
        RequestSave();
        MemoChanged?.Invoke(id);
    }

    private void OpenCodex(Guid? focusId)
    {
        if (book == null) return;
        if (!FlushNow() && dirty) return;
        OpenCodexRequested?.Invoke(focusId);
    }

    private void OpenSelectedTile()
    {
        if (book == null || showDeleted || currentId is not { } id) return;
        if (!FlushNow() && dirty) return;
        OpenTileRequested?.Invoke(id);
    }

    private void CopyCurrent()
    {
        if (currentId == null) return;
        string text = !string.IsNullOrEmpty(bodyBox.Text) ? bodyBox.Text : titleBox.Text;
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            Clipboard.SetText(text);
            status.Foreground = MemoTheme.MutedBrush;
            status.Text = T("Memo.Copied");
        }
        catch (ExternalException)
        {
            // Clipboard may be locked by another desktop process; keep editing intact.
        }
    }

    private void ToggleDeleted()
    {
        // Commit and save the open draft before the editor switches to the read-only trash view.
        // The old code flipped the view first, so the write-back was skipped and the newest text
        // was replaced by the previously saved copy.
        if (!FlushNow() && dirty) return;
        showDeleted = !showDeleted;
        currentId = null;
        editingId = null;
        ApplyHeader();
        RefreshList(keepSelection: false);
        EmptyState(list.Items.Count == 0);
        if (list.Items.Count == 0)
        {
            emptyText.Text = T(showDeleted ? "Memo.DeletedEmpty" : "Memo.Empty");
        }

        UpdateActions();
    }

    private void DeleteCurrent()
    {
        if (book == null || currentId is not { } id)
        {
            return;
        }

        if (showDeleted)
        {
            MemoModel.Restore(book, id);
            currentId = null;
            editingId = null;
            RefreshList(keepSelection: false);
            RequestSave();
            MemoChanged?.Invoke(id);
            return;
        }

        // Deletion keeps the memo and its text: store the latest editor content in the model first.
        if (!FlushNow() && dirty) return;
        string title = MemoModel.FindLegacy(book, id)?.Title ?? MemoModel.Find(book, id)?.Title ?? string.Empty;
        if (title.Length == 0)
        {
            title = T("Memo.Untitled");
        }

        var mapRefs = MapRules.FindMemoReferences(book, id);
        string message = mapRefs.Count > 0
            ? T("Codex.DeleteMapRefConfirm", title, string.Join("、", mapRefs.Select(r => r.LocationPath)))
            : T("Memo.DeleteConfirm", title);
        bool confirmed = ConfirmHook?.Invoke(message) ?? MessageBox.Show(Window.GetWindow(this)!, message,
            T("Memo.DeleteConfirmTitle"), MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
        if (!confirmed)
        {
            return;
        }

        MemoModel.Remove(book, id);
        currentId = null;
        editingId = null;
        RefreshList(keepSelection: false);
        RequestSave();
        MemoChanged?.Invoke(id);
    }

    private void RequestSave()
    {
        string? error = SaveRequested?.Invoke();
        if (error == null)
        {
            status.Foreground = MemoTheme.MutedBrush;
            status.Text = T("Memo.Saved", DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture));
            retryButton.Visibility = Visibility.Collapsed;
            return;
        }

        status.Foreground = MemoTheme.DangerBrush;
        status.Text = T("Memo.SaveFailed", error);
        retryButton.Visibility = Visibility.Visible;
        retryButton.Content = T("Memo.Retry");
        dirty = true;
    }

    private void OnEditorChanged()
    {
        UpdateEditorHints();
        if (loading || book == null || editingId == null || showDeleted)
        {
            return;
        }

        // Write through on every keystroke: the model always holds the newest draft, so view
        // switches, deletions and book changes cannot revert it to an older copy.
        CommitEditor();
        retryButton.Visibility = Visibility.Collapsed;
        debounce.Stop();
        debounce.Start();
    }

    /// <summary>Copies the editor into the memo it belongs to, regardless of the visible view.</summary>
    private bool CommitEditor()
    {
        if (book == null || editingId is not { } id || loading || showDeleted)
        {
            return false;
        }

        string title = titleBox.Text;
        string text = bodyBox.Text;
        MemoRow? row = MemoModel.List(book, string.Empty, deletedToo: true).FirstOrDefault(candidate => candidate.Id == id);
        if (row == null)
        {
            return false;
        }

        if (text == row.Text && string.Equals(row.Title, title, StringComparison.Ordinal))
        {
            return false;
        }

        MemoModel.SetText(book, id, title, text);
        lastSavedText = text;
        dirty = true;
        return true;
    }

    private void UpdateSearchChrome()
    {
        bool empty = string.IsNullOrEmpty(search.Text);
        searchHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        clearSearchButton.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateEditorHints()
    {
        MemoTheme.ApplyPlaceholder(titleBox, titleHint, T("Memo.TitleHint"));
        MemoTheme.ApplyPlaceholder(bodyBox, bodyHint, T("Memo.BodyHint"));
    }

    private void OnLanguageChanged() => ApplyLanguage();

    public void ApplyLanguage()
    {
        heading.Text = T("Memo.Tab");
        newButton.Content = T("Memo.New");
        AutomationProperties.SetName(newButton, T("Memo.New"));
        expandCodexButton.Content = "⤢ " + T("Codex.ExpandShort");
        expandCodexButton.ToolTip = T("Codex.ExpandTip");
        AutomationProperties.SetName(expandCodexButton, T("Codex.Expand"));
        quickButton.ToolTip = T("Memo.QuickShortcutTip");
        AutomationProperties.SetName(quickButton, T("Memo.QuickShortcutTip"));
        AutomationProperties.SetName(search, T("Memo.SearchAutomation"));
        search.ToolTip = T("Memo.SearchHint");
        searchHint.Text = T("Memo.SearchHint");
        AutomationProperties.SetName(list, T("Memo.Tab"));
        AutomationProperties.SetName(editorSplitter, T("Memo.SplitterAutomation"));
        ApplyHeader();
        titleBox.ToolTip = T("Memo.TitleHint");
        bodyBox.ToolTip = T("Memo.BodyHint");
        AutomationProperties.SetName(titleBox, T("Memo.TitleHint"));
        AutomationProperties.SetName(bodyBox, T("Memo.BodyHint"));
        UpdateEditorHints();
        UpdateSearchChrome();
        MemoTheme.RefreshSwatchTooltips(filterSwatches);
        MemoTheme.RefreshSwatchTooltips(editorSwatches);
        if (string.IsNullOrEmpty(status.Text) || currentId == null)
        {
            status.Text = T("Memo.SelectAny");
        }

        if (currentId == null)
        {
            emptyText.Text = T("Memo.Empty");
        }

        emptyAction.Content = T("Memo.EmptyAction");
        RefreshList(keepSelection: true);
    }

    private void ApplyHeader()
    {
        deletedButton.Content = showDeleted ? T("Memo.Tab") : T("Memo.DeletedTitle");
        AutomationProperties.SetName(deletedButton, showDeleted ? T("Memo.Tab") : T("Memo.DeletedTitle"));
        newButton.Visibility = showDeleted ? Visibility.Collapsed : Visibility.Visible;
        quickButton.Visibility = showDeleted ? Visibility.Collapsed : Visibility.Visible;
        filterRow.Visibility = showDeleted ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string T(string key, params object[] args) => Localization.T(key, args);

    private sealed class MemoItem
    {
        public MemoItem(Book book, MemoRow row, bool deleted)
        {
            Row = row;
            Id = row.Id;
            string title = row.Title.Length > 0 ? row.Title : T("Memo.Untitled");
            string prefix = deleted ? string.Empty : row.Pinned ? "★ " : string.Empty;
            string sourceMark = row.Source != null ? "📍 " : string.Empty;
            string structMark = row.Structure != null ? CodexRules.KindIcon(row.Structure.Kind) + " " : string.Empty;
            string folderBadge = string.Empty;
            if (!row.Legacy && row.FolderId is { } fid && CodexRules.FindFolder(book, fid) is { } folder)
            {
                folderBadge = "[" + CodexRules.DisplayName(folder) + "] ";
            }
            string badge = row.Legacy ? T("Memo.LegacyBadge") + " · " : string.Empty;
            Header = prefix + sourceMark + structMark + folderBadge + badge + title;
            string rawSnippet = row.Text.Length > 0
                ? row.Text.Replace('\r', ' ').Replace('\n', ' ')
                : row.Structure?.BuildSummary() ?? string.Empty;
            Snippet = rawSnippet.Length > 80 ? rawSnippet[..80] : rawSnippet;

            SnippetVisibility = Snippet.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            TimeBadge = row.UpdatedAt is { } updated
                ? updated.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.CurrentCulture)
                : string.Empty;

            MemoColorStyle style = MemoColors.Resolve(row.ColorKey);
            BackgroundBrush = MemoTheme.BrushFromHex(style.Background);
            BorderBrush = MemoTheme.BrushFromHex(style.Border);
            AccentBrush = MemoTheme.BrushFromHex(style.Accent);
        }

        public MemoRow Row { get; }
        public Guid Id { get; }
        public string Header { get; }
        public string Snippet { get; }
        public Visibility SnippetVisibility { get; }
        public string TimeBadge { get; }
        public Brush BackgroundBrush { get; }
        public Brush BorderBrush { get; }
        public Brush AccentBrush { get; }
    }
}

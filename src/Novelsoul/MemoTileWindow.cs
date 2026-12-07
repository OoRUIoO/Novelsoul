using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Novelsoul;

/// <summary>
/// Shared floral-notepaper visual helpers (paper palettes, swatch dots, placeholders) used by
/// <see cref="MemoPanel"/>, <see cref="MemoTileWindow"/>, and <see cref="QuickMemoDialog"/>.
/// </summary>
internal static class MemoTheme
{
    public static readonly Brush InkBrush = BrushFromHex("#20242B");
    public static readonly Brush MutedBrush = BrushFromHex("#58635A");
    public static readonly Brush DangerBrush = BrushFromHex("#9B2C2C");
    public static readonly Brush ActiveRingBrush = BrushFromHex("#315A42");
    public static readonly Brush SubtleBorderBrush = BrushFromHex("#D6DBD6");

    public static SolidColorBrush BrushFromHex(string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static void ApplyPlaceholder(TextBox box, TextBlock placeholder, string hint)
    {
        placeholder.Text = hint;
        placeholder.Visibility = string.IsNullOrEmpty(box.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    public static UIElement BuildSwatchStrip(
        IList<(string? Key, Border Ring, Ellipse Dot)> targetList,
        Action<string?> onPick,
        bool includeAllOption,
        double dotSize = 14)
    {
        targetList.Clear();
        var strip = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };

        if (includeAllOption)
        {
            Button allBtn = CreateDotButton(
                key: null,
                fillHex: "#FFFFFF",
                strokeHex: "#68727D",
                tooltip: Localization.T("Memo.Color.All"),
                dotSize: dotSize,
                isAllDot: true,
                targetList: targetList,
                onPick: onPick);
            strip.Children.Add(allBtn);
        }

        foreach (MemoColorStyle style in MemoColors.All)
        {
            Button btn = CreateDotButton(
                key: style.Key,
                fillHex: style.Background,
                strokeHex: style.Accent,
                tooltip: Localization.T(style.NameKey),
                dotSize: dotSize,
                isAllDot: false,
                targetList: targetList,
                onPick: onPick);
            strip.Children.Add(btn);
        }

        return strip;
    }

    private static Button CreateDotButton(
        string? key,
        string fillHex,
        string strokeHex,
        string tooltip,
        double dotSize,
        bool isAllDot,
        IList<(string? Key, Border Ring, Ellipse Dot)> targetList,
        Action<string?> onPick)
    {
        var ring = new Border
        {
            Width = dotSize + 6,
            Height = dotSize + 6,
            CornerRadius = new CornerRadius((dotSize + 6) / 2.0),
            BorderThickness = new Thickness(1.5),
            BorderBrush = Brushes.Transparent,
            Padding = new Thickness(1.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var dot = new Ellipse
        {
            Width = dotSize,
            Height = dotSize,
            Fill = BrushFromHex(fillHex),
            Stroke = BrushFromHex(strokeHex),
            StrokeThickness = isAllDot ? 1.5 : 1.2,
            StrokeDashArray = isAllDot ? new DoubleCollection { 2, 1.5 } : null
        };
        ring.Child = dot;

        var button = new Button
        {
            Content = ring,
            ToolTip = tooltip,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 3, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Tag = key
        };
        AutomationProperties.SetName(button, tooltip);
        button.Click += (_, _) => onPick(key);
        targetList.Add((key, ring, dot));
        return button;
    }

    public static void HighlightSwatch(
        IReadOnlyList<(string? Key, Border Ring, Ellipse Dot)> swatches,
        string? activeKey,
        bool matchDefaultAsNull = true)
    {
        string? normalizedActive = matchDefaultAsNull
            ? (MemoColors.Normalize(activeKey) ?? MemoColors.Default.Key)
            : activeKey?.Trim().ToLowerInvariant();

        foreach ((string? key, Border ring, _) in swatches)
        {
            bool selected = key == null
                ? normalizedActive == null
                : string.Equals(key, normalizedActive, StringComparison.OrdinalIgnoreCase);
            ring.BorderBrush = selected ? ActiveRingBrush : Brushes.Transparent;
        }
    }

    public static void RefreshSwatchTooltips(
        IReadOnlyList<(string? Key, Border Ring, Ellipse Dot)> swatches)
    {
        foreach ((string? key, Border ring, _) in swatches)
        {
            if (ring.Parent is Button button)
            {
                string label = key == null
                    ? Localization.T("Memo.Color.All")
                    : Localization.T(MemoColors.Resolve(key).NameKey);
                button.ToolTip = label;
                AutomationProperties.SetName(button, label);
            }
        }
    }
}

/// <summary>
/// Floral-notepaper floating sticky tile window ("磁贴模式"): shows one memo in a compact
/// paper-tinted window that stays beside the manuscript, auto-saves changes, and syncs with the
/// main window's <see cref="MemoPanel"/>.
/// </summary>
public sealed class MemoTileWindow : Window
{
    private const int DebounceMilliseconds = 700;

    private readonly Book book;
    private readonly Guid memoId;
    private readonly Border frame = new();
    private readonly Border headerBar = new();
    private readonly TextBlock bookBadge = new();
    private readonly Button topmostButton = new();
    private readonly Button closeButton = new();
    private readonly TextBox titleBox = new();
    private readonly TextBlock titleHint = new();
    private readonly TextBox bodyBox = new();
    private readonly TextBlock bodyHint = new();
    private readonly TextBlock statusText = new();
    private readonly Button jumpSourceButton = new();
    private readonly Button retryButton = new();
    private readonly List<(string? Key, Border Ring, Ellipse Dot)> swatches = new();
    private readonly UIElement swatchStrip;
    private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(DebounceMilliseconds) };

    private bool loading;
    private bool dirty;
    private bool forceClosed;

    public MemoTileWindow(Book book, Guid memoId)
    {
        this.book = book;
        this.memoId = memoId;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Width = 310;
        Height = 260;
        MinWidth = 230;
        MinHeight = 170;
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        Background = Brushes.Transparent;

        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 32,
            ResizeBorderThickness = new Thickness(5),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8)
        });

        frame.BorderThickness = new Thickness(1);
        frame.CornerRadius = new CornerRadius(8);
        Content = frame;

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        frame.Child = layout;

        headerBar.BorderThickness = new Thickness(0, 0, 0, 1);
        headerBar.Padding = new Thickness(10, 4, 8, 4);
        var headerDock = new DockPanel { LastChildFill = true };

        closeButton.Content = "×";
        closeButton.FontSize = 14;
        closeButton.FontWeight = FontWeights.SemiBold;
        closeButton.Width = 24;
        closeButton.Height = 22;
        closeButton.Padding = new Thickness(0);
        closeButton.Background = Brushes.Transparent;
        closeButton.BorderThickness = new Thickness(0);
        closeButton.Cursor = Cursors.Hand;
        closeButton.Click += (_, _) => Close();
        WindowChrome.SetIsHitTestVisibleInChrome(closeButton, true);
        DockPanel.SetDock(closeButton, Dock.Right);
        headerDock.Children.Add(closeButton);

        topmostButton.FontSize = 12;
        topmostButton.Width = 24;
        topmostButton.Height = 22;
        topmostButton.Padding = new Thickness(0);
        topmostButton.Margin = new Thickness(2, 0, 2, 0);
        topmostButton.Background = Brushes.Transparent;
        topmostButton.BorderThickness = new Thickness(0);
        topmostButton.Cursor = Cursors.Hand;
        topmostButton.Click += (_, _) => ToggleTopmost();
        WindowChrome.SetIsHitTestVisibleInChrome(topmostButton, true);
        DockPanel.SetDock(topmostButton, Dock.Right);
        headerDock.Children.Add(topmostButton);

        swatchStrip = MemoTheme.BuildSwatchStrip(swatches, PickColor, includeAllOption: false, dotSize: 11);
        if (swatchStrip is FrameworkElement stripElement)
        {
            stripElement.Margin = new Thickness(4, 0, 4, 0);
            stripElement.VerticalAlignment = VerticalAlignment.Center;
            WindowChrome.SetIsHitTestVisibleInChrome(stripElement, true);
            DockPanel.SetDock(stripElement, Dock.Right);
        }
        headerDock.Children.Add(swatchStrip);

        bookBadge.Text = book.Title;
        bookBadge.FontSize = 11;
        bookBadge.Foreground = MemoTheme.MutedBrush;
        bookBadge.VerticalAlignment = VerticalAlignment.Center;
        bookBadge.TextTrimming = TextTrimming.CharacterEllipsis;
        headerDock.Children.Add(bookBadge);

        headerBar.Child = headerDock;
        Grid.SetRow(headerBar, 0);
        layout.Children.Add(headerBar);

        var editorGrid = new Grid { Margin = new Thickness(12, 8, 12, 6) };
        editorGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        editorGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var titleHost = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        titleBox.FontSize = 14;
        titleBox.FontWeight = FontWeights.SemiBold;
        titleBox.Foreground = MemoTheme.InkBrush;
        titleBox.Background = Brushes.Transparent;
        titleBox.BorderThickness = new Thickness(0, 0, 0, 1);
        titleBox.Padding = new Thickness(2, 2, 2, 4);
        titleBox.TextChanged += (_, _) => OnEditorChanged();
        titleHint.FontSize = 14;
        titleHint.Foreground = MemoTheme.MutedBrush;
        titleHint.Opacity = 0.65;
        titleHint.IsHitTestVisible = false;
        titleHint.Margin = new Thickness(4, 2, 2, 4);
        titleHost.Children.Add(titleBox);
        titleHost.Children.Add(titleHint);
        Grid.SetRow(titleHost, 0);
        editorGrid.Children.Add(titleHost);

        var bodyHost = new Grid();
        bodyBox.FontSize = 13;
        bodyBox.Foreground = MemoTheme.InkBrush;
        bodyBox.Background = Brushes.Transparent;
        bodyBox.BorderThickness = new Thickness(0);
        bodyBox.Padding = new Thickness(2);
        bodyBox.AcceptsReturn = true;
        bodyBox.TextWrapping = TextWrapping.Wrap;
        bodyBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        bodyBox.TextChanged += (_, _) => OnEditorChanged();
        bodyHint.FontSize = 13;
        bodyHint.Foreground = MemoTheme.MutedBrush;
        bodyHint.Opacity = 0.65;
        bodyHint.IsHitTestVisible = false;
        bodyHint.Margin = new Thickness(4, 2, 2, 2);
        bodyHost.Children.Add(bodyBox);
        bodyHost.Children.Add(bodyHint);
        Grid.SetRow(bodyHost, 1);
        editorGrid.Children.Add(bodyHost);

        Grid.SetRow(editorGrid, 1);
        layout.Children.Add(editorGrid);

        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(12, 0, 12, 8) };
        retryButton.Padding = new Thickness(6, 1, 6, 1);
        retryButton.FontSize = 11;
        retryButton.Visibility = Visibility.Collapsed;
        retryButton.Click += (_, _) => FlushNow();
        DockPanel.SetDock(retryButton, Dock.Right);
        footer.Children.Add(retryButton);

        jumpSourceButton.Padding = new Thickness(6, 1, 6, 1);
        jumpSourceButton.Margin = new Thickness(6, 0, 0, 0);
        jumpSourceButton.FontSize = 11;
        jumpSourceButton.Cursor = Cursors.Hand;
        jumpSourceButton.Visibility = Visibility.Collapsed;
        jumpSourceButton.Click += (_, _) => JumpToSource();
        DockPanel.SetDock(jumpSourceButton, Dock.Right);
        footer.Children.Add(jumpSourceButton);

        statusText.FontSize = 11;
        statusText.Foreground = MemoTheme.MutedBrush;
        statusText.VerticalAlignment = VerticalAlignment.Center;
        statusText.TextTrimming = TextTrimming.CharacterEllipsis;
        footer.Children.Add(statusText);

        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);

        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            FlushNow();
        };

        Localization.Changed += OnLanguageChanged;
        Closing += OnClosing;
        Closed += (_, _) => Localization.Changed -= OnLanguageChanged;

        ApplyLanguage();
        LoadInitial();
    }

    public Guid BookId => book.Id;
    public Guid MemoId => memoId;
    public bool HasUnsavedChanges => dirty;
    public TextBox TileTitleBox => titleBox;
    public TextBox TileBodyBox => bodyBox;
    public TextBlock TileStatusText => statusText;
    public Button JumpSourceButton => jumpSourceButton;

    /// <summary>Host callback to persist the book; returns null on success or error message.</summary>
    public Func<string?>? SaveRequested { get; set; }

    /// <summary>Notifies the host after this tile saves text or updates colour.</summary>
    public Action<Guid>? MemoChanged { get; set; }

    /// <summary>Host callback to jump back to the source chapter for this memo.</summary>
    public Action<Guid, MemoSource>? JumpToSourceRequested { get; set; }

    public bool FlushNow()
    {
        debounce.Stop();
        if (forceClosed) return true;
        CommitEditor();
        if (!dirty) return true;

        statusText.Text = Localization.T("Memo.Saving");
        statusText.Foreground = MemoTheme.MutedBrush;
        retryButton.Visibility = Visibility.Collapsed;
        string? error = SaveRequested?.Invoke();
        if (error == null)
        {
            dirty = false;
            statusText.Text = Localization.T("Memo.Saved", DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture));
            MemoChanged?.Invoke(memoId);
            return true;
        }

        statusText.Text = Localization.T("Memo.SaveFailed", error);
        statusText.Foreground = MemoTheme.DangerBrush;
        retryButton.Visibility = Visibility.Visible;
        return false;
    }

    public void CloseWithoutFlush()
    {
        forceClosed = true;
        debounce.Stop();
        dirty = false;
        Close();
    }

    public void SyncFromBook()
    {
        if (forceClosed) return;
        if (MemoModel.Find(book, memoId)?.Deleted == true)
        {
            forceClosed = true;
            debounce.Stop();
            dirty = false;
            Close();
            return;
        }

        MemoRow? row = MemoModel.List(book, string.Empty, deletedToo: false)
            .FirstOrDefault(r => r.Id == memoId);
        if (row == null)
        {
            forceClosed = true;
            debounce.Stop();
            dirty = false;
            Close();
            return;
        }

        ApplyPaperStyle(row.ColorKey, row.Legacy);
        bookBadge.Text = book.Title;
        RefreshSourceButton(row.Source);

        if (dirty) return;
        loading = true;
        if (!string.Equals(titleBox.Text, row.Title, StringComparison.Ordinal)) titleBox.Text = row.Title;
        if (!string.Equals(bodyBox.Text, row.Text, StringComparison.Ordinal)) bodyBox.Text = row.Text;
        UpdatePlaceholders();
        UpdateWindowTitle(row.Title);
        loading = false;
    }

    private void LoadInitial()
    {
        MemoRow? row = MemoModel.List(book, string.Empty, deletedToo: true)
            .FirstOrDefault(r => r.Id == memoId);
        if (row == null) return;
        loading = true;
        titleBox.Text = row.Title;
        bodyBox.Text = row.Text;
        UpdatePlaceholders();
        UpdateWindowTitle(row.Title);
        ApplyPaperStyle(row.ColorKey, row.Legacy);
        RefreshSourceButton(row.Source);
        statusText.Text = row.UpdatedAt is { } updated
            ? Localization.T("Memo.Saved", updated.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture))
            : string.Empty;
        loading = false;
    }

    private void ApplyPaperStyle(string? colorKey, bool legacy)
    {
        MemoColorStyle style = MemoColors.Resolve(colorKey);
        frame.Background = MemoTheme.BrushFromHex(style.Background);
        frame.BorderBrush = MemoTheme.BrushFromHex(style.Border);
        headerBar.BorderBrush = MemoTheme.BrushFromHex(style.Border);
        titleBox.BorderBrush = MemoTheme.BrushFromHex(style.Border);
        swatchStrip.Visibility = legacy ? Visibility.Collapsed : Visibility.Visible;
        MemoTheme.HighlightSwatch(swatches, colorKey);
    }

    private void PickColor(string? key)
    {
        if (key == null) return;
        if (!MemoModel.SetColor(book, memoId, key)) return;
        ApplyPaperStyle(key, legacy: false);
        string? error = SaveRequested?.Invoke();
        if (error == null)
        {
            statusText.Foreground = MemoTheme.MutedBrush;
            statusText.Text = Localization.T("Memo.Saved", DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture));
            retryButton.Visibility = Visibility.Collapsed;
            MemoChanged?.Invoke(memoId);
        }
        else
        {
            dirty = true;
            statusText.Foreground = MemoTheme.DangerBrush;
            statusText.Text = Localization.T("Memo.SaveFailed", error);
            retryButton.Visibility = Visibility.Visible;
        }
    }

    private void ToggleTopmost()
    {
        Topmost = !Topmost;
        UpdateTopmostChrome();
    }

    private void UpdateTopmostChrome()
    {
        topmostButton.Content = Topmost ? "★" : "☆";
        topmostButton.Foreground = Topmost ? MemoTheme.ActiveRingBrush : MemoTheme.MutedBrush;
        string tip = Localization.T("Memo.TileTopmost");
        topmostButton.ToolTip = tip;
        AutomationProperties.SetName(topmostButton, tip);
    }

    private void OnEditorChanged()
    {
        UpdatePlaceholders();
        if (loading || forceClosed) return;
        CommitEditor();
        retryButton.Visibility = Visibility.Collapsed;
        debounce.Stop();
        debounce.Start();
    }

    private void CommitEditor()
    {
        MemoRow? row = MemoModel.List(book, string.Empty, deletedToo: true)
            .FirstOrDefault(r => r.Id == memoId);
        if (row == null) return;

        string nextTitle = titleBox.Text;
        string nextText = bodyBox.Text;
        if (string.Equals(row.Title, nextTitle, StringComparison.Ordinal) &&
            string.Equals(row.Text, nextText, StringComparison.Ordinal))
        {
            return;
        }

        MemoModel.SetText(book, memoId, nextTitle, nextText);
        UpdateWindowTitle(nextTitle);
        dirty = true;
    }

    private void UpdatePlaceholders()
    {
        MemoTheme.ApplyPlaceholder(titleBox, titleHint, Localization.T("Memo.TitleHint"));
        MemoTheme.ApplyPlaceholder(bodyBox, bodyHint, Localization.T("Memo.BodyHint"));
    }

    private void UpdateWindowTitle(string title)
    {
        string resolved = string.IsNullOrWhiteSpace(title) ? Localization.T("Memo.Untitled") : title.Trim();
        Title = resolved + " — " + Localization.T("Memo.Tab");
    }

    private void OnLanguageChanged() => ApplyLanguage();

    public void ApplyLanguage()
    {
        UpdatePlaceholders();
        UpdateTopmostChrome();
        MemoTheme.RefreshSwatchTooltips(swatches);
        string closeTip = Localization.T("Memo.TileClose");
        closeButton.ToolTip = closeTip;
        AutomationProperties.SetName(closeButton, closeTip);
        retryButton.Content = Localization.T("Memo.Retry");
        jumpSourceButton.Content = Localization.T("Memo.JumpSource");
        jumpSourceButton.ToolTip = Localization.T("Memo.JumpSourceTip");
        AutomationProperties.SetName(jumpSourceButton, Localization.T("Memo.JumpSource"));
        RefreshSourceButton(MemoModel.Find(book, memoId)?.Source);
        UpdateWindowTitle(titleBox.Text);
    }

    private void RefreshSourceButton(MemoSource? source)
    {
        if (source == null)
        {
            jumpSourceButton.Visibility = Visibility.Collapsed;
            return;
        }
        jumpSourceButton.Content = Localization.T("Memo.JumpSource");
        jumpSourceButton.ToolTip = Localization.T("Memo.JumpSourceTip");
        AutomationProperties.SetName(jumpSourceButton, Localization.T("Memo.JumpSource"));
        jumpSourceButton.Visibility = Visibility.Visible;
    }

    private void JumpToSource()
    {
        if (forceClosed) return;
        MemoSource? source = MemoModel.Find(book, memoId)?.Source;
        if (source == null) return;
        if (dirty && !FlushNow()) return;
        JumpToSourceRequested?.Invoke(memoId, source);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        debounce.Stop();
        if (!forceClosed && dirty) FlushNow();
        Localization.Changed -= OnLanguageChanged;
    }
}

/// <summary>
/// Quick floral-notepaper idea capture dialog opened by Ctrl+Shift+M or the quick button.
/// Focuses the note body right away and saves on Ctrl+Enter without markdown clutter.
/// </summary>
public sealed class QuickMemoDialog : Window
{
    private readonly Border frame = new();
    private readonly TextBox titleBox = new();
    private readonly TextBlock titleHint = new();
    private readonly TextBox bodyBox = new();
    private readonly TextBlock bodyHint = new();
    private readonly TextBlock errorText = new();
    private readonly Button saveButton = new();
    private readonly Button cancelButton = new();
    private readonly List<(string? Key, Border Ring, Ellipse Dot)> swatches = new();

    private string? selectedColorKey;

    public QuickMemoDialog(string? initialColorKey = null)
    {
        selectedColorKey = MemoColors.IsValid(initialColorKey) ? MemoColors.Normalize(initialColorKey) : null;

        Title = Localization.T("Memo.QuickTitle");
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        Background = Brushes.White;

        frame.Padding = new Thickness(18, 16, 18, 16);
        frame.BorderThickness = new Thickness(1);
        Content = frame;

        var stack = new StackPanel();
        frame.Child = stack;

        var header = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 10) };
        UIElement strip = MemoTheme.BuildSwatchStrip(swatches, SelectColor, includeAllOption: false, dotSize: 14);
        if (strip is FrameworkElement stripEl)
        {
            stripEl.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(stripEl, Dock.Right);
        }
        header.Children.Add(strip);
        header.Children.Add(new TextBlock
        {
            Text = Localization.T("Memo.QuickTitle"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = MemoTheme.InkBrush,
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(header);

        var titleHost = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        titleBox.FontSize = 13.5;
        titleBox.FontWeight = FontWeights.SemiBold;
        titleBox.Foreground = MemoTheme.InkBrush;
        titleBox.Background = Brushes.Transparent;
        titleBox.BorderThickness = new Thickness(0, 0, 0, 1);
        titleBox.Padding = new Thickness(4, 4, 4, 5);
        titleBox.TextChanged += (_, _) => MemoTheme.ApplyPlaceholder(titleBox, titleHint, Localization.T("Memo.TitleHint"));
        AutomationProperties.SetName(titleBox, Localization.T("Memo.TitleHint"));
        titleHint.FontSize = 13.5;
        titleHint.Foreground = MemoTheme.MutedBrush;
        titleHint.Opacity = 0.65;
        titleHint.IsHitTestVisible = false;
        titleHint.Margin = new Thickness(6, 4, 4, 5);
        titleHost.Children.Add(titleBox);
        titleHost.Children.Add(titleHint);
        stack.Children.Add(titleHost);

        var bodyHost = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        bodyBox.Height = 140;
        bodyBox.FontSize = 13;
        bodyBox.Foreground = MemoTheme.InkBrush;
        bodyBox.Background = Brushes.Transparent;
        bodyBox.BorderThickness = new Thickness(1);
        bodyBox.Padding = new Thickness(6, 6, 6, 6);
        bodyBox.AcceptsReturn = true;
        bodyBox.TextWrapping = TextWrapping.Wrap;
        bodyBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        bodyBox.TextChanged += (_, _) =>
        {
            MemoTheme.ApplyPlaceholder(bodyBox, bodyHint, Localization.T("Memo.BodyHint"));
            errorText.Visibility = Visibility.Collapsed;
        };
        AutomationProperties.SetName(bodyBox, Localization.T("Memo.BodyHint"));
        bodyHint.FontSize = 13;
        bodyHint.Foreground = MemoTheme.MutedBrush;
        bodyHint.Opacity = 0.65;
        bodyHint.IsHitTestVisible = false;
        bodyHint.Margin = new Thickness(8, 7, 6, 6);
        bodyHost.Children.Add(bodyBox);
        bodyHost.Children.Add(bodyHint);
        stack.Children.Add(bodyHost);

        errorText.FontSize = 11.5;
        errorText.Foreground = MemoTheme.DangerBrush;
        errorText.Visibility = Visibility.Collapsed;
        errorText.Margin = new Thickness(0, 0, 0, 6);
        stack.Children.Add(errorText);

        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 2, 0, 0) };
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        saveButton.Content = Localization.T("Memo.QuickSave");
        saveButton.Padding = new Thickness(12, 5, 12, 5);
        saveButton.Margin = new Thickness(0, 0, 8, 0);
        saveButton.Background = MemoTheme.ActiveRingBrush;
        saveButton.Foreground = Brushes.White;
        saveButton.BorderThickness = new Thickness(0);
        saveButton.Cursor = Cursors.Hand;
        saveButton.Click += (_, _) => TryCommit();
        AutomationProperties.SetName(saveButton, Localization.T("Memo.QuickSave"));

        cancelButton.Content = Localization.T("Char.Cancel");
        cancelButton.Padding = new Thickness(10, 5, 10, 5);
        cancelButton.IsCancel = true;
        cancelButton.Cursor = Cursors.Hand;
        cancelButton.Click += (_, _) => Close();
        AutomationProperties.SetName(cancelButton, Localization.T("Char.Cancel"));

        actions.Children.Add(saveButton);
        actions.Children.Add(cancelButton);
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.Add(actions);

        footer.Children.Add(new TextBlock
        {
            Text = Localization.T("Memo.QuickHint"),
            FontSize = 11,
            Foreground = MemoTheme.MutedBrush,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        });
        stack.Children.Add(footer);

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            {
                TryCommit();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };

        Loaded += (_, _) => bodyBox.Focus();
        MemoTheme.ApplyPlaceholder(titleBox, titleHint, Localization.T("Memo.TitleHint"));
        MemoTheme.ApplyPlaceholder(bodyBox, bodyHint, Localization.T("Memo.BodyHint"));
        SelectColor(selectedColorKey);
    }

    public (string Title, string Text, string? ColorKey)? Result { get; private set; }
    public TextBox QuickTitleBox => titleBox;
    public TextBox QuickBodyBox => bodyBox;
    public Button SaveButton => saveButton;
    public Button CancelButton => cancelButton;
    public string? SelectedColorKey => selectedColorKey;

    public void SelectColor(string? colorKey)
    {
        selectedColorKey = MemoColors.IsValid(colorKey) ? MemoColors.Normalize(colorKey) : null;
        MemoColorStyle style = MemoColors.Resolve(selectedColorKey);
        frame.Background = MemoTheme.BrushFromHex(style.Background);
        frame.BorderBrush = MemoTheme.BrushFromHex(style.Border);
        titleBox.BorderBrush = MemoTheme.BrushFromHex(style.Border);
        bodyBox.BorderBrush = MemoTheme.BrushFromHex(style.Border);
        MemoTheme.HighlightSwatch(swatches, selectedColorKey);
    }

    private void TryCommit()
    {
        if (string.IsNullOrWhiteSpace(titleBox.Text) && string.IsNullOrWhiteSpace(bodyBox.Text))
        {
            errorText.Text = Localization.T("Memo.QuickEmptyError");
            errorText.Visibility = Visibility.Visible;
            bodyBox.Focus();
            return;
        }

        Result = (titleBox.Text.Trim(), bodyBox.Text, selectedColorKey);
        DialogResult = true;
    }
}

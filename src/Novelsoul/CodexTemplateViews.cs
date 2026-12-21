using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Novelsoul;

/// <summary>
/// Modal template library picker showing all 7 built-in codex structural templates.
/// Clicking "Copy template" returns the selected template entry without mutating the catalog.
/// </summary>
public sealed class CodexTemplatePickerDialog : Window
{
    public static Func<string?>? Override { get; set; }

    public CodexTemplateEntry? SelectedTemplate { get; private set; }

    public static CodexTemplateEntry? Ask(Window? owner)
    {
        if (Override is { } hook)
        {
            string? id = hook();
            return string.IsNullOrWhiteSpace(id) ? null : CodexTemplateCatalog.Find(id);
        }
        var dialog = new CodexTemplatePickerDialog();
        if (owner is { IsVisible: true }) dialog.Owner = owner;
        return dialog.ShowDialog() == true ? dialog.SelectedTemplate : null;
    }

    public CodexTemplatePickerDialog()
    {
        Title = Localization.T("Codex.Tpl.DialogTitle");
        Width = 680;
        Height = 490;
        MinWidth = 520;
        MinHeight = 380;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        Background = CharacterUi.Paper;

        var root = new Grid { Margin = new Thickness(18, 16, 18, 16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        header.Children.Add(new TextBlock
        {
            Text = Localization.T("Codex.Tpl.DialogTitle"),
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = CharacterUi.Ink
        });
        header.Children.Add(new TextBlock
        {
            Text = Localization.T("Codex.Tpl.DialogHint"),
            FontSize = 12,
            Foreground = CharacterUi.Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var cards = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (CodexTemplateEntry tpl in CodexTemplateCatalog.All)
        {
            MemoColorStyle style = MemoColors.Resolve(tpl.DefaultColorKey);
            var card = new Border
            {
                Width = 196,
                Margin = new Thickness(0, 0, 10, 10),
                Padding = new Thickness(12, 10, 12, 10),
                CornerRadius = new CornerRadius(8),
                Background = MemoTheme.BrushFromHex(style.Background),
                BorderBrush = MemoTheme.BrushFromHex(style.Border),
                BorderThickness = new Thickness(1)
            };
            var stack = new StackPanel();
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            titleRow.Children.Add(new TextBlock { Text = tpl.Icon, FontSize = 16, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            titleRow.Children.Add(new TextBlock
            {
                Text = Localization.T(tpl.NameKey),
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = CharacterUi.Ink,
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(titleRow);
            stack.Children.Add(new TextBlock
            {
                Text = Localization.T(tpl.DescriptionKey),
                FontSize = 11.5,
                Foreground = CharacterUi.Muted,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 36,
                Margin = new Thickness(0, 0, 0, 8)
            });
            CodexTemplateEntry captured = tpl;
            Button useBtn = CharacterUi.MakeButton(Localization.T("Codex.Tpl.Use"), () =>
            {
                SelectedTemplate = captured;
                DialogResult = true;
            }, CharacterUi.OutlineButtonStyle());
            useBtn.HorizontalAlignment = HorizontalAlignment.Right;
            useBtn.FontSize = 11.5;
            useBtn.Padding = new Thickness(10, 4, 10, 4);
            stack.Children.Add(useBtn);
            card.Child = stack;
            cards.Children.Add(card);
        }

        var scroll = new ScrollViewer
        {
            Content = cards,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        Button cancel = CharacterUi.MakeButton(Localization.T("Char.Cancel"), () => Close(), CharacterUi.OutlineButtonStyle());
        cancel.IsCancel = true;
        cancel.MinWidth = 84;
        footer.Children.Add(cancel);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = root;
    }
}

/// <summary>
/// Native WPF zoomable &amp; pannable tree canvas editor shared by MindMap (left-to-right),
/// OrgChart (top-to-bottom with role titles), and FamilyTree (top-to-bottom with relation labels
/// and optional book character links).
/// </summary>
public sealed class CodexTreeEditor : Grid
{
    private readonly Button addChildBtn;
    private readonly Button addSiblingBtn;
    private readonly Button collapseBtn;
    private readonly Button deleteBtn;
    private readonly Button zoomInBtn;
    private readonly Button zoomOutBtn;
    private readonly Button fitBtn;
    private readonly Border viewport;
    private readonly TreeCanvas canvas;
    private readonly TextBlock labelCaption = new() { FontSize = 11, Foreground = CharacterUi.Muted, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox labelBox = CharacterUi.Input("Label");
    private readonly TextBlock extraCaption = new() { FontSize = 11, Foreground = CharacterUi.Muted, Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox extraBox = CharacterUi.Input("Extra");
    private readonly TextBlock linkedCaption = new() { FontSize = 11, Foreground = CharacterUi.Muted, Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBox linkedCharBox = new() { MinWidth = 110, Height = 26, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button openLinkedCharBtn;
    private readonly TextBlock noteCaption = new() { FontSize = 11, Foreground = CharacterUi.Muted, Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox noteBox = CharacterUi.Input("Note");
    private readonly StackPanel extraGroup = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel linkedGroup = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    private Book? book;
    private CodexStructure? structure;
    private Guid? selectedNodeId;
    private bool loading;

    public CodexTreeEditor()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 140 });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        canvas = new TreeCanvas();
        canvas.NodeSelected += id => SelectNode(id);
        canvas.NodeDoubleClicked += id => { SelectNode(id); labelBox.Focus(); labelBox.SelectAll(); };

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        addChildBtn = MakeToolBtn("", () => AddChildNode());
        addSiblingBtn = MakeToolBtn("", () => AddSiblingNode());
        collapseBtn = MakeToolBtn("", ToggleCollapseSelected);
        deleteBtn = MakeToolBtn("", DeleteSelectedNode);
        deleteBtn.Foreground = CharacterUi.Danger;
        zoomInBtn = MakeToolBtn("+", () => canvas.ZoomBy(1.18));
        zoomOutBtn = MakeToolBtn("−", () => canvas.ZoomBy(1 / 1.18));
        fitBtn = MakeToolBtn("", () => canvas.Fit());
        foreach (Button btn in new[] { addChildBtn, addSiblingBtn, collapseBtn, deleteBtn, zoomInBtn, zoomOutBtn, fitBtn })
            toolbar.Children.Add(btn);
        SetRow(toolbar, 0);
        Children.Add(toolbar);

        viewport = new Border
        {
            Background = CharacterUi.NavWash,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            Child = canvas
        };
        SetRow(viewport, 1);
        Children.Add(viewport);

        var inspector = new Border
        {
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 6, 0, 0)
        };
        var inspectorWrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        labelBox.Width = 140;
        labelBox.TextChanged += (_, _) => OnInspectorChanged();
        extraBox.Width = 100;
        extraBox.TextChanged += (_, _) => OnInspectorChanged();
        noteBox.Width = 180;
        noteBox.TextChanged += (_, _) => OnInspectorChanged();

        var nameGroup = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2), VerticalAlignment = VerticalAlignment.Center };
        nameGroup.Children.Add(labelCaption);
        nameGroup.Children.Add(labelBox);
        inspectorWrap.Children.Add(nameGroup);

        extraGroup.Margin = new Thickness(0, 2, 0, 2);
        extraGroup.Children.Add(extraCaption);
        extraGroup.Children.Add(extraBox);
        inspectorWrap.Children.Add(extraGroup);

        openLinkedCharBtn = MakeToolBtn("↗", OpenLinkedCharacter);
        openLinkedCharBtn.Margin = new Thickness(4, 0, 0, 0);
        linkedCharBox.SelectionChanged += (_, _) => OnLinkedCharChanged();
        linkedGroup.Margin = new Thickness(0, 2, 0, 2);
        linkedGroup.Children.Add(linkedCaption);
        linkedGroup.Children.Add(linkedCharBox);
        linkedGroup.Children.Add(openLinkedCharBtn);
        inspectorWrap.Children.Add(linkedGroup);

        var noteGroup = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2), VerticalAlignment = VerticalAlignment.Center };
        noteGroup.Children.Add(noteCaption);
        noteGroup.Children.Add(noteBox);
        inspectorWrap.Children.Add(noteGroup);

        inspector.Child = inspectorWrap;
        SetRow(inspector, 2);
        Children.Add(inspector);

        ApplyLanguage();
    }

    public event Action? StructureChanged;
    public event Action<Guid>? OpenCharacterRequested;

    public Button AddChildButton => addChildBtn;
    public Button AddSiblingButton => addSiblingBtn;
    public Button ToggleCollapseButton => collapseBtn;
    public Button DeleteNodeButton => deleteBtn;
    public Button FitButton => fitBtn;
    public TextBox NodeLabelBox => labelBox;
    public TextBox NodeExtraBox => extraBox;
    public TextBox NodeNoteBox => noteBox;
    public Guid? SelectedNodeId => selectedNodeId;

    public void Bind(Book currentBook, CodexStructure target)
    {
        book = currentBook;
        structure = target;
        structure.Nodes ??= new List<CodexTreeNode>();
        if (structure.Nodes.Count == 0)
        {
            structure.Nodes.Add(new CodexTreeNode { Label = Localization.T("Codex.Tree.NewNode"), Order = 0 });
        }
        selectedNodeId = structure.Nodes.FirstOrDefault(n => n.ParentId == null)?.Id ?? structure.Nodes[0].Id;

        bool isOrg = structure.Kind == CodexTemplateKind.OrgChart;
        bool isFamily = structure.Kind == CodexTemplateKind.FamilyTree;
        extraGroup.Visibility = isOrg || isFamily ? Visibility.Visible : Visibility.Collapsed;
        linkedGroup.Visibility = isFamily ? Visibility.Visible : Visibility.Collapsed;
        ApplyLanguage();
        RefreshCharacterOptions();
        RebuildCanvas();
        LoadInspector();
        Dispatcher.BeginInvoke(new Action(() => canvas.Fit()), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public void ApplyLanguage()
    {
        addChildBtn.Content = Localization.T("Codex.Tree.AddChild");
        addSiblingBtn.Content = Localization.T("Codex.Tree.AddSibling");
        collapseBtn.Content = Localization.T("Codex.Tree.ToggleCollapse");
        deleteBtn.Content = Localization.T("Codex.Tree.DeleteNode");
        fitBtn.Content = Localization.T("Codex.Tree.Fit");
        labelCaption.Text = Localization.T("Codex.Tree.Label");
        extraCaption.Text = structure?.Kind == CodexTemplateKind.FamilyTree
            ? Localization.T("Codex.Tree.RelationLabel")
            : Localization.T("Codex.Tree.RoleTitle");
        linkedCaption.Text = Localization.T("Codex.Tree.LinkedChar");
        noteCaption.Text = Localization.T("Codex.Tree.Note");
        if (book != null && structure?.Kind == CodexTemplateKind.FamilyTree)
            RefreshCharacterOptions();
    }

    public CodexTreeNode? AddChildNode()
    {
        if (structure?.Nodes == null) return null;
        CodexTreeNode? parent = structure.Nodes.FirstOrDefault(n => n.Id == selectedNodeId)
            ?? structure.Nodes.FirstOrDefault(n => n.ParentId == null);
        if (parent == null) return null;
        parent.Collapsed = false;
        int nextOrder = structure.Nodes.Where(n => n.ParentId == parent.Id).Select(n => n.Order).DefaultIfEmpty(-1).Max() + 1;
        var created = new CodexTreeNode
        {
            ParentId = parent.Id,
            Label = Localization.T("Codex.Tree.NewNode"),
            Order = nextOrder
        };
        structure.Nodes.Add(created);
        selectedNodeId = created.Id;
        RebuildCanvas();
        LoadInspector();
        StructureChanged?.Invoke();
        return created;
    }

    public CodexTreeNode? AddSiblingNode()
    {
        if (structure?.Nodes == null) return null;
        CodexTreeNode? current = structure.Nodes.FirstOrDefault(n => n.Id == selectedNodeId);
        Guid? parentId = current?.ParentId;
        int nextOrder = structure.Nodes.Where(n => n.ParentId == parentId).Select(n => n.Order).DefaultIfEmpty(-1).Max() + 1;
        var created = new CodexTreeNode
        {
            ParentId = parentId,
            Label = Localization.T("Codex.Tree.NewNode"),
            Order = nextOrder
        };
        structure.Nodes.Add(created);
        selectedNodeId = created.Id;
        RebuildCanvas();
        LoadInspector();
        StructureChanged?.Invoke();
        return created;
    }

    private void ToggleCollapseSelected()
    {
        if (structure?.Nodes == null || selectedNodeId is not { } id) return;
        CodexTreeNode? node = structure.Nodes.FirstOrDefault(n => n.Id == id);
        if (node == null) return;
        node.Collapsed = !node.Collapsed;
        RebuildCanvas();
        StructureChanged?.Invoke();
    }

    private void DeleteSelectedNode()
    {
        if (structure?.Nodes == null || selectedNodeId is not { } id) return;
        CodexTreeNode? node = structure.Nodes.FirstOrDefault(n => n.Id == id);
        if (node == null) return;
        if (node.ParentId == null && structure.Nodes.Count(n => n.ParentId == null) <= 1) return;

        var removed = new HashSet<Guid> { id };
        bool added = true;
        while (added)
        {
            added = false;
            foreach (CodexTreeNode candidate in structure.Nodes)
            {
                if (candidate.ParentId is { } pid && removed.Contains(pid) && removed.Add(candidate.Id))
                    added = true;
            }
        }
        Guid? fallback = node.ParentId ?? structure.Nodes.FirstOrDefault(n => !removed.Contains(n.Id))?.Id;
        structure.Nodes.RemoveAll(n => removed.Contains(n.Id));
        selectedNodeId = fallback;
        RebuildCanvas();
        LoadInspector();
        StructureChanged?.Invoke();
    }

    private void SelectNode(Guid id)
    {
        selectedNodeId = id;
        canvas.SetSelected(id);
        LoadInspector();
    }

    private void RefreshCharacterOptions()
    {
        loading = true;
        try
        {
            linkedCharBox.Items.Clear();
            linkedCharBox.Items.Add(new ComboBoxItem { Content = Localization.T("Codex.Tree.LinkedNone"), Tag = null });
            if (book != null)
            {
                foreach (KbCard card in CharacterModel.Characters(book))
                    linkedCharBox.Items.Add(new ComboBoxItem { Content = card.Title, Tag = card.Id });
            }
            linkedCharBox.SelectedIndex = 0;
        }
        finally { loading = false; }
    }

    private void LoadInspector()
    {
        loading = true;
        try
        {
            CodexTreeNode? node = structure?.Nodes?.FirstOrDefault(n => n.Id == selectedNodeId);
            bool hasNode = node != null;
            labelBox.IsEnabled = hasNode;
            extraBox.IsEnabled = hasNode;
            noteBox.IsEnabled = hasNode;
            linkedCharBox.IsEnabled = hasNode;
            deleteBtn.IsEnabled = hasNode && (node!.ParentId != null || (structure?.Nodes?.Count(n => n.ParentId == null) ?? 0) > 1);
            collapseBtn.IsEnabled = hasNode && (structure?.Nodes?.Any(n => n.ParentId == node!.Id) ?? false);

            labelBox.Text = node?.Label ?? "";
            extraBox.Text = structure?.Kind == CodexTemplateKind.FamilyTree
                ? (node?.RelationLabel ?? "")
                : (node?.RoleTitle ?? "");
            noteBox.Text = node?.Note ?? "";

            if (structure?.Kind == CodexTemplateKind.FamilyTree)
            {
                Guid? linkedId = node?.LinkedCardId;
                ComboBoxItem? match = linkedCharBox.Items.OfType<ComboBoxItem>()
                    .FirstOrDefault(i => i.Tag is Guid gid && gid == linkedId);
                linkedCharBox.SelectedItem = match ?? linkedCharBox.Items.OfType<ComboBoxItem>().FirstOrDefault();
                openLinkedCharBtn.IsEnabled = linkedId != null && book?.Knowledge?.FindCard(linkedId.Value) != null;
            }
        }
        finally { loading = false; }
    }

    private void OnInspectorChanged()
    {
        if (loading || structure?.Nodes == null || selectedNodeId is not { } id) return;
        CodexTreeNode? node = structure.Nodes.FirstOrDefault(n => n.Id == id);
        if (node == null) return;
        node.Label = labelBox.Text;
        string trimmedExtra = extraBox.Text.Trim();
        if (structure.Kind == CodexTemplateKind.FamilyTree)
            node.RelationLabel = trimmedExtra.Length == 0 ? null : trimmedExtra;
        else if (structure.Kind == CodexTemplateKind.OrgChart)
            node.RoleTitle = trimmedExtra.Length == 0 ? null : trimmedExtra;
        string trimmedNote = noteBox.Text.Trim();
        node.Note = trimmedNote.Length == 0 ? null : trimmedNote;
        RebuildCanvas();
        StructureChanged?.Invoke();
    }

    private void OnLinkedCharChanged()
    {
        if (loading || structure?.Nodes == null || selectedNodeId is not { } id) return;
        CodexTreeNode? node = structure.Nodes.FirstOrDefault(n => n.Id == id);
        if (node == null) return;
        Guid? picked = (linkedCharBox.SelectedItem as ComboBoxItem)?.Tag as Guid?;
        node.LinkedCardId = picked;
        openLinkedCharBtn.IsEnabled = picked != null && book?.Knowledge?.FindCard(picked.Value) != null;
        RebuildCanvas();
        StructureChanged?.Invoke();
    }

    private void OpenLinkedCharacter()
    {
        if (structure?.Nodes == null || selectedNodeId is not { } id) return;
        CodexTreeNode? node = structure.Nodes.FirstOrDefault(n => n.Id == id);
        if (node?.LinkedCardId is { } cardId && book?.Knowledge?.FindCard(cardId) != null)
            OpenCharacterRequested?.Invoke(cardId);
    }

    private void RebuildCanvas()
    {
        if (structure == null) return;
        canvas.RenderTree(book, structure, selectedNodeId);
    }

    private static Button MakeToolBtn(string label, Action action)
    {
        Button btn = CharacterUi.MakeButton(label, action, CharacterUi.OutlineButtonStyle());
        btn.FontSize = 11.5;
        btn.Padding = new Thickness(7, 3, 7, 3);
        btn.Margin = new Thickness(0, 0, 5, 4);
        return btn;
    }

    private sealed class TreeCanvas : Canvas
    {
        private const double NodeW = 132;
        private const double NodeH = 46;
        private const double HGap = 56;
        private const double VGap = 22;

        private readonly Dictionary<Guid, Rect> nodeRects = new();
        private readonly List<(Guid Parent, Guid Child)> edges = new();
        private readonly Dictionary<Guid, Border> visuals = new();
        private CodexTemplateKind currentKind = CodexTemplateKind.MindMap;
        private Guid? selectedId;
        private double zoom = 1.0;
        private Vector pan = new(24, 24);
        private bool panning;
        private Point panStart;
        private Vector panOrigin;

        public event Action<Guid>? NodeSelected;
        public event Action<Guid>? NodeDoubleClicked;

        public TreeCanvas()
        {
            Background = Brushes.Transparent;
            Focusable = true;
            SnapsToDevicePixels = true;
        }

        public void RenderTree(Book? book, CodexStructure structure, Guid? selected)
        {
            currentKind = structure.Kind;
            selectedId = selected;
            Children.Clear();
            nodeRects.Clear();
            edges.Clear();
            visuals.Clear();

            List<CodexTreeNode> all = structure.Nodes ?? new List<CodexTreeNode>();
            if (all.Count == 0) { InvalidateVisual(); return; }

            var byParent = all.GroupBy(n => n.ParentId ?? Guid.Empty)
                .ToDictionary(g => g.Key, g => g.OrderBy(n => n.Order).ToList());
            List<CodexTreeNode> roots = byParent.TryGetValue(Guid.Empty, out var r) ? r : new List<CodexTreeNode> { all[0] };

            bool horizontal = currentKind == CodexTemplateKind.MindMap;
            var visited = new HashSet<Guid>();

            if (horizontal)
            {
                double nextY = 20;
                double LayoutHoriz(CodexTreeNode node, int depth)
                {
                    if (!visited.Add(node.Id)) return nextY;
                    double x = 20 + depth * (NodeW + HGap);
                    List<CodexTreeNode> kids = !node.Collapsed && byParent.TryGetValue(node.Id, out var c) ? c : new List<CodexTreeNode>();
                    double y;
                    if (kids.Count == 0)
                    {
                        y = nextY;
                        nextY += NodeH + VGap;
                    }
                    else
                    {
                        var ys = new List<double>();
                        foreach (CodexTreeNode kid in kids)
                        {
                            edges.Add((node.Id, kid.Id));
                            ys.Add(LayoutHoriz(kid, depth + 1));
                        }
                        y = (ys[0] + ys[^1]) / 2.0;
                    }
                    nodeRects[node.Id] = new Rect(x, y, NodeW, NodeH);
                    return y;
                }
                foreach (CodexTreeNode root in roots) LayoutHoriz(root, 0);
            }
            else
            {
                double nextX = 20;
                double LayoutVert(CodexTreeNode node, int depth)
                {
                    if (!visited.Add(node.Id)) return nextX;
                    double y = 20 + depth * (NodeH + 46);
                    List<CodexTreeNode> kids = !node.Collapsed && byParent.TryGetValue(node.Id, out var c) ? c : new List<CodexTreeNode>();
                    double x;
                    if (kids.Count == 0)
                    {
                        x = nextX;
                        nextX += NodeW + 24;
                    }
                    else
                    {
                        var xs = new List<double>();
                        foreach (CodexTreeNode kid in kids)
                        {
                            edges.Add((node.Id, kid.Id));
                            xs.Add(LayoutVert(kid, depth + 1));
                        }
                        x = (xs[0] + xs[^1]) / 2.0;
                    }
                    nodeRects[node.Id] = new Rect(x, y, NodeW, NodeH);
                    return x;
                }
                foreach (CodexTreeNode root in roots) LayoutVert(root, 0);
            }

            foreach (CodexTreeNode node in all)
            {
                if (!nodeRects.TryGetValue(node.Id, out Rect rect)) continue;
                bool hasChildren = byParent.TryGetValue(node.Id, out var kids) && kids.Count > 0;
                Border box = BuildNodeVisual(book, node, hasChildren);
                box.Width = rect.Width;
                box.Height = rect.Height;
                SetLeft(box, rect.X);
                SetTop(box, rect.Y);
                Children.Add(box);
                visuals[node.Id] = box;
            }

            ApplyTransform();
            InvalidateVisual();
        }

        public void SetSelected(Guid id)
        {
            selectedId = id;
            foreach ((Guid nid, Border box) in visuals)
            {
                box.BorderBrush = nid == selectedId ? CharacterUi.Accent : CharacterUi.Line;
                box.BorderThickness = new Thickness(nid == selectedId ? 2 : 1);
            }
        }

        public void ZoomBy(double factor)
        {
            zoom = Math.Clamp(zoom * factor, 0.35, 2.2);
            ApplyTransform();
        }

        public void Fit()
        {
            if (nodeRects.Count == 0) { zoom = 1; pan = new Vector(20, 20); ApplyTransform(); return; }
            double minX = nodeRects.Values.Min(r => r.Left);
            double minY = nodeRects.Values.Min(r => r.Top);
            double maxX = nodeRects.Values.Max(r => r.Right);
            double maxY = nodeRects.Values.Max(r => r.Bottom);
            FrameworkElement? parent = Parent as FrameworkElement;
            double vw = parent?.ActualWidth > 40 ? parent.ActualWidth : 520;
            double vh = parent?.ActualHeight > 40 ? parent.ActualHeight : 320;
            double sx = (vw - 48) / Math.Max(1, maxX - minX);
            double sy = (vh - 48) / Math.Max(1, maxY - minY);
            zoom = Math.Clamp(Math.Min(sx, sy), 0.45, 1.2);
            pan = new Vector(
                (vw - (maxX - minX) * zoom) / 2 - minX * zoom,
                (vh - (maxY - minY) * zoom) / 2 - minY * zoom);
            ApplyTransform();
        }

        private void ApplyTransform()
        {
            var group = new TransformGroup();
            group.Children.Add(new ScaleTransform(zoom, zoom));
            group.Children.Add(new TranslateTransform(pan.X, pan.Y));
            RenderTransform = group;
        }

        private Border BuildNodeVisual(Book? book, CodexTreeNode node, bool hasChildren)
        {
            bool isRoot = node.ParentId == null;
            bool isSelected = node.Id == selectedId;
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            string badge = currentKind == CodexTemplateKind.OrgChart ? (node.RoleTitle ?? "")
                : currentKind == CodexTemplateKind.FamilyTree ? (node.RelationLabel ?? "")
                : "";
            if (!string.IsNullOrWhiteSpace(badge))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = badge,
                    FontSize = 10,
                    Foreground = CharacterUi.AccentText,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            string title = string.IsNullOrWhiteSpace(node.Label) ? "…" : node.Label;
            if (hasChildren && node.Collapsed) title += " [+]";
            if (currentKind == CodexTemplateKind.FamilyTree && node.LinkedCardId is { } cid && book?.Knowledge?.FindCard(cid) != null)
                title = "👤 " + title;
            stack.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12,
                FontWeight = isRoot ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = CharacterUi.Ink,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var border = new Border
            {
                Background = isRoot ? CharacterUi.AccentSoft : CharacterUi.Paper,
                BorderBrush = isSelected ? CharacterUi.Accent : CharacterUi.Line,
                BorderThickness = new Thickness(isSelected ? 2 : 1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 4, 8, 4),
                Cursor = Cursors.Hand,
                ToolTip = string.IsNullOrWhiteSpace(node.Note) ? title : $"{title}\n{node.Note}",
                Child = stack
            };
            Guid captured = node.Id;
            border.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount >= 2) NodeDoubleClicked?.Invoke(captured);
                else NodeSelected?.Invoke(captured);
                e.Handled = true;
            };
            return border;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var pen = new Pen(MemoTheme.BrushFromHex("#9AA7A0"), 1.5);
            pen.Freeze();
            bool horizontal = currentKind == CodexTemplateKind.MindMap;
            foreach ((Guid pid, Guid cid) in edges)
            {
                if (!nodeRects.TryGetValue(pid, out Rect p) || !nodeRects.TryGetValue(cid, out Rect c)) continue;
                var geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    if (horizontal)
                    {
                        Point start = new(p.Right, p.Top + p.Height / 2);
                        Point end = new(c.Left, c.Top + c.Height / 2);
                        double midX = (start.X + end.X) / 2;
                        ctx.BeginFigure(start, false, false);
                        ctx.BezierTo(new Point(midX, start.Y), new Point(midX, end.Y), end, true, false);
                    }
                    else
                    {
                        Point start = new(p.Left + p.Width / 2, p.Bottom);
                        Point end = new(c.Left + c.Width / 2, c.Top);
                        double midY = (start.Y + end.Y) / 2;
                        ctx.BeginFigure(start, false, false);
                        ctx.LineTo(new Point(start.X, midY), true, false);
                        ctx.LineTo(new Point(end.X, midY), true, false);
                        ctx.LineTo(end, true, false);
                    }
                }
                geo.Freeze();
                dc.DrawGeometry(null, pen, geo);
            }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            ZoomBy(e.Delta > 0 ? 1.12 : 1 / 1.12);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (e.Handled) return;
            panning = true;
            panStart = e.GetPosition(Parent as IInputElement ?? this);
            panOrigin = pan;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!panning || e.LeftButton != MouseButtonState.Pressed) return;
            Point now = e.GetPosition(Parent as IInputElement ?? this);
            pan = panOrigin + (now - panStart);
            ApplyTransform();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!panning) return;
            panning = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            e.Handled = true;
        }
    }
}

/// <summary>
/// Native WPF free-form node-and-edge canvas editor for <see cref="CodexTemplateKind.RelationDiagram"/>.
/// Supports dragging nodes, creating directed edges with category colours, zooming/panning, and editing.
/// </summary>
public sealed class CodexDiagramEditor : Grid
{
    private readonly Button addNodeBtn;
    private readonly Button addEdgeBtn;
    private readonly Button deleteBtn;
    private readonly Button autoLayoutBtn;
    private readonly Button fitBtn;
    private readonly DiagramCanvas canvas;
    private readonly StackPanel nodeInspector = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel edgeInspector = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly TextBlock nodeNameCaption = new() { FontSize = 11, Foreground = CharacterUi.Muted, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox nodeLabelBox = CharacterUi.Input("NodeName");
    private readonly TextBlock groupCaption = new() { FontSize = 11, Foreground = CharacterUi.Muted, Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox nodeGroupBox = CharacterUi.Input("Group");
    private readonly TextBlock nodeNoteCaption = new() { FontSize = 11, Foreground = CharacterUi.Muted, Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox nodeNoteBox = CharacterUi.Input("NodeNote");

    private readonly ComboBox edgeFromBox = new() { Width = 110, Height = 26, FontSize = 12, Margin = new Thickness(0, 0, 4, 0) };
    private readonly ComboBox edgeToBox = new() { Width = 110, Height = 26, FontSize = 12, Margin = new Thickness(4, 0, 4, 0) };
    private readonly TextBox edgeLabelBox = CharacterUi.Input("EdgeLabel");
    private readonly ComboBox edgeCategoryBox = new() { Width = 96, Height = 26, FontSize = 12, Margin = new Thickness(4, 0, 4, 0) };

    private CodexStructure? structure;
    private Guid? selectedNodeId;
    private Guid? selectedEdgeId;
    private bool loading;

    public CodexDiagramEditor()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 140 });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        canvas = new DiagramCanvas();
        canvas.NodeSelected += id => { selectedNodeId = id; selectedEdgeId = null; LoadInspector(); canvas.SetSelection(id, null); };
        canvas.EdgeSelected += id => { selectedEdgeId = id; selectedNodeId = null; LoadInspector(); canvas.SetSelection(null, id); };
        canvas.NodeMoved += (id, pt) =>
        {
            CodexDiagramNode? node = structure?.DiagramNodes?.FirstOrDefault(n => n.Id == id);
            if (node == null) return;
            node.X = Math.Round(pt.X, 1);
            node.Y = Math.Round(pt.Y, 1);
            StructureChanged?.Invoke();
        };

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        addNodeBtn = MakeBtn("", () => AddNode());
        addEdgeBtn = MakeBtn("", () => AddEdgeFromSelected());
        deleteBtn = MakeBtn("", DeleteSelected);
        deleteBtn.Foreground = CharacterUi.Danger;
        autoLayoutBtn = MakeBtn("", AutoLayout);
        fitBtn = MakeBtn("", () => canvas.Fit());
        foreach (Button btn in new[] { addNodeBtn, addEdgeBtn, deleteBtn, autoLayoutBtn, fitBtn })
            toolbar.Children.Add(btn);
        SetRow(toolbar, 0);
        Children.Add(toolbar);

        var viewport = new Border
        {
            Background = CharacterUi.NavWash,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            Child = canvas
        };
        SetRow(viewport, 1);
        Children.Add(viewport);

        var inspectorFrame = new Border
        {
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 6, 0, 0)
        };
        var inspectorStack = new StackPanel();

        nodeLabelBox.Width = 120;
        nodeLabelBox.TextChanged += (_, _) => OnNodeEdited();
        nodeGroupBox.Width = 96;
        nodeGroupBox.TextChanged += (_, _) => OnNodeEdited();
        nodeNoteBox.Width = 160;
        nodeNoteBox.TextChanged += (_, _) => OnNodeEdited();
        nodeInspector.Children.Add(nodeNameCaption);
        nodeInspector.Children.Add(nodeLabelBox);
        nodeInspector.Children.Add(groupCaption);
        nodeInspector.Children.Add(nodeGroupBox);
        nodeInspector.Children.Add(nodeNoteCaption);
        nodeInspector.Children.Add(nodeNoteBox);

        edgeLabelBox.Width = 110;
        edgeLabelBox.TextChanged += (_, _) => OnEdgeEdited();
        edgeFromBox.SelectionChanged += (_, _) => OnEdgeEdited();
        edgeToBox.SelectionChanged += (_, _) => OnEdgeEdited();
        edgeCategoryBox.SelectionChanged += (_, _) => OnEdgeEdited();
        edgeInspector.Children.Add(edgeFromBox);
        edgeInspector.Children.Add(new TextBlock { Text = "→", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 2, 0) });
        edgeInspector.Children.Add(edgeToBox);
        edgeInspector.Children.Add(edgeLabelBox);
        edgeInspector.Children.Add(edgeCategoryBox);

        inspectorStack.Children.Add(nodeInspector);
        inspectorStack.Children.Add(edgeInspector);
        inspectorFrame.Child = inspectorStack;
        SetRow(inspectorFrame, 2);
        Children.Add(inspectorFrame);

        ApplyLanguage();
    }

    public event Action? StructureChanged;

    public Button AddNodeButton => addNodeBtn;
    public Button AddEdgeButton => addEdgeBtn;
    public Button DeleteItemButton => deleteBtn;
    public Button AutoLayoutButton => autoLayoutBtn;
    public Button FitButton => fitBtn;
    public TextBox NodeLabelBox => nodeLabelBox;
    public TextBox NodeGroupBox => nodeGroupBox;
    public TextBox EdgeLabelBox => edgeLabelBox;

    public void Bind(CodexStructure target)
    {
        structure = target;
        structure.DiagramNodes ??= new List<CodexDiagramNode>();
        structure.DiagramEdges ??= new List<CodexDiagramEdge>();
        selectedNodeId = structure.DiagramNodes.FirstOrDefault()?.Id;
        selectedEdgeId = null;
        ApplyLanguage();
        Rebuild();
        Dispatcher.BeginInvoke(new Action(() => canvas.Fit()), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public void ApplyLanguage()
    {
        addNodeBtn.Content = Localization.T("Codex.Diagram.AddNode");
        addEdgeBtn.Content = Localization.T("Codex.Diagram.AddEdge");
        deleteBtn.Content = Localization.T("Codex.Diagram.Delete");
        autoLayoutBtn.Content = Localization.T("Codex.Diagram.AutoLayout");
        fitBtn.Content = Localization.T("Codex.Tree.Fit");
        nodeNameCaption.Text = Localization.T("Codex.Diagram.NodeName");
        groupCaption.Text = Localization.T("Codex.Diagram.Group");
        nodeNoteCaption.Text = Localization.T("Codex.Tree.Note");
        PopulateCategories();
    }

    public CodexDiagramNode AddNode(string? label = null)
    {
        structure!.DiagramNodes ??= new List<CodexDiagramNode>();
        int count = structure.DiagramNodes.Count;
        var created = new CodexDiagramNode
        {
            Label = string.IsNullOrWhiteSpace(label) ? Localization.T("Codex.Diagram.NewNode") + " " + (count + 1) : label.Trim(),
            X = 80 + (count % 4) * 165,
            Y = 70 + (count / 4) * 110
        };
        structure.DiagramNodes.Add(created);
        selectedNodeId = created.Id;
        selectedEdgeId = null;
        Rebuild();
        StructureChanged?.Invoke();
        return created;
    }

    public CodexDiagramEdge? AddEdgeFromSelected(Guid? sourceId = null, Guid? targetId = null, string? label = null, RelationCategory category = RelationCategory.Neutral)
    {
        if (structure?.DiagramNodes is not { Count: >= 2 } nodes) return null;
        structure.DiagramEdges ??= new List<CodexDiagramEdge>();
        Guid src = sourceId ?? selectedNodeId ?? nodes[0].Id;
        Guid dst = targetId ?? nodes.FirstOrDefault(n => n.Id != src)?.Id ?? nodes[0].Id;
        var created = new CodexDiagramEdge
        {
            SourceId = src,
            TargetId = dst,
            Label = string.IsNullOrWhiteSpace(label) ? Localization.T("Codex.Diagram.DefaultEdge") : label.Trim(),
            Category = category
        };
        structure.DiagramEdges.Add(created);
        selectedEdgeId = created.Id;
        selectedNodeId = null;
        Rebuild();
        StructureChanged?.Invoke();
        return created;
    }

    private void DeleteSelected()
    {
        if (structure == null) return;
        if (selectedEdgeId is { } eid)
        {
            structure.DiagramEdges?.RemoveAll(e => e.Id == eid);
            selectedEdgeId = null;
            selectedNodeId = structure.DiagramNodes?.FirstOrDefault()?.Id;
            Rebuild();
            StructureChanged?.Invoke();
            return;
        }
        if (selectedNodeId is { } nid)
        {
            structure.DiagramNodes?.RemoveAll(n => n.Id == nid);
            structure.DiagramEdges?.RemoveAll(e => e.SourceId == nid || e.TargetId == nid);
            selectedNodeId = structure.DiagramNodes?.FirstOrDefault()?.Id;
            Rebuild();
            StructureChanged?.Invoke();
        }
    }

    private void AutoLayout()
    {
        if (structure?.DiagramNodes is not { Count: > 0 } nodes) return;
        double radius = Math.Max(130, nodes.Count * 28);
        double cx = radius + 80;
        double cy = radius + 60;
        for (int i = 0; i < nodes.Count; i++)
        {
            double angle = 2 * Math.PI * i / nodes.Count - Math.PI / 2;
            nodes[i].X = Math.Round(cx + radius * Math.Cos(angle), 1);
            nodes[i].Y = Math.Round(cy + radius * Math.Sin(angle), 1);
        }
        Rebuild();
        canvas.Fit();
        StructureChanged?.Invoke();
    }

    private void Rebuild()
    {
        if (structure == null) return;
        canvas.RenderDiagram(structure, selectedNodeId, selectedEdgeId);
        LoadInspector();
    }

    private void PopulateCategories()
    {
        loading = true;
        try
        {
            object? prev = (edgeCategoryBox.SelectedItem as ComboBoxItem)?.Tag;
            edgeCategoryBox.Items.Clear();
            foreach (RelationCategory cat in Enum.GetValues<RelationCategory>())
            {
                edgeCategoryBox.Items.Add(new ComboBoxItem
                {
                    Content = CharacterModel.CategoryLabel(cat),
                    Tag = cat
                });
            }
            edgeCategoryBox.SelectedItem = edgeCategoryBox.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => Equals(i.Tag, prev)) ?? edgeCategoryBox.Items[0];
        }
        finally { loading = false; }
    }

    private void LoadInspector()
    {
        loading = true;
        try
        {
            addEdgeBtn.IsEnabled = (structure?.DiagramNodes?.Count ?? 0) >= 2;
            deleteBtn.IsEnabled = selectedNodeId != null || selectedEdgeId != null;

            if (selectedEdgeId is { } eid && structure?.DiagramEdges?.FirstOrDefault(e => e.Id == eid) is { } edge)
            {
                nodeInspector.Visibility = Visibility.Collapsed;
                edgeInspector.Visibility = Visibility.Visible;
                edgeFromBox.Items.Clear();
                edgeToBox.Items.Clear();
                foreach (CodexDiagramNode n in structure.DiagramNodes ?? new List<CodexDiagramNode>())
                {
                    edgeFromBox.Items.Add(new ComboBoxItem { Content = n.Label, Tag = n.Id });
                    edgeToBox.Items.Add(new ComboBoxItem { Content = n.Label, Tag = n.Id });
                }
                edgeFromBox.SelectedItem = edgeFromBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is Guid g && g == edge.SourceId);
                edgeToBox.SelectedItem = edgeToBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is Guid g && g == edge.TargetId);
                edgeLabelBox.Text = edge.Label;
                edgeCategoryBox.SelectedItem = edgeCategoryBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is RelationCategory c && c == edge.Category);
            }
            else
            {
                edgeInspector.Visibility = Visibility.Collapsed;
                nodeInspector.Visibility = Visibility.Visible;
                CodexDiagramNode? node = structure?.DiagramNodes?.FirstOrDefault(n => n.Id == selectedNodeId);
                bool has = node != null;
                nodeLabelBox.IsEnabled = nodeGroupBox.IsEnabled = nodeNoteBox.IsEnabled = has;
                nodeLabelBox.Text = node?.Label ?? "";
                nodeGroupBox.Text = node?.Group ?? "";
                nodeNoteBox.Text = node?.Note ?? "";
            }
        }
        finally { loading = false; }
    }

    private void OnNodeEdited()
    {
        if (loading || selectedNodeId is not { } nid) return;
        CodexDiagramNode? node = structure?.DiagramNodes?.FirstOrDefault(n => n.Id == nid);
        if (node == null) return;
        node.Label = nodeLabelBox.Text;
        string grp = nodeGroupBox.Text.Trim();
        node.Group = grp.Length == 0 ? null : grp;
        string note = nodeNoteBox.Text.Trim();
        node.Note = note.Length == 0 ? null : note;
        canvas.RenderDiagram(structure!, selectedNodeId, selectedEdgeId);
        StructureChanged?.Invoke();
    }

    private void OnEdgeEdited()
    {
        if (loading || selectedEdgeId is not { } eid) return;
        CodexDiagramEdge? edge = structure?.DiagramEdges?.FirstOrDefault(e => e.Id == eid);
        if (edge == null) return;
        if ((edgeFromBox.SelectedItem as ComboBoxItem)?.Tag is Guid src) edge.SourceId = src;
        if ((edgeToBox.SelectedItem as ComboBoxItem)?.Tag is Guid dst) edge.TargetId = dst;
        edge.Label = edgeLabelBox.Text;
        if ((edgeCategoryBox.SelectedItem as ComboBoxItem)?.Tag is RelationCategory cat) edge.Category = cat;
        canvas.RenderDiagram(structure!, selectedNodeId, selectedEdgeId);
        StructureChanged?.Invoke();
    }

    private static Button MakeBtn(string label, Action action)
    {
        Button btn = CharacterUi.MakeButton(label, action, CharacterUi.OutlineButtonStyle());
        btn.FontSize = 11.5;
        btn.Padding = new Thickness(7, 3, 7, 3);
        btn.Margin = new Thickness(0, 0, 5, 4);
        return btn;
    }

    private sealed class DiagramCanvas : Canvas
    {
        private const double NodeW = 128;
        private const double NodeH = 44;

        private readonly Dictionary<Guid, Point> positions = new();
        private readonly Dictionary<Guid, Border> nodeVisuals = new();
        private List<CodexDiagramEdge> edges = new();
        private Guid? selectedNodeId;
        private Guid? selectedEdgeId;
        private double zoom = 1.0;
        private Vector pan = new(20, 20);
        private Guid? draggingNode;
        private Point dragStart;
        private Point dragOrigin;
        private bool panning;
        private Point panStart;
        private Vector panOrigin;

        public event Action<Guid>? NodeSelected;
        public event Action<Guid>? EdgeSelected;
        public event Action<Guid, Point>? NodeMoved;

        public DiagramCanvas()
        {
            Background = Brushes.Transparent;
            Focusable = true;
            SnapsToDevicePixels = true;
        }

        public void RenderDiagram(CodexStructure structure, Guid? selNode, Guid? selEdge)
        {
            selectedNodeId = selNode;
            selectedEdgeId = selEdge;
            Children.Clear();
            positions.Clear();
            nodeVisuals.Clear();
            edges = structure.DiagramEdges?.ToList() ?? new List<CodexDiagramEdge>();

            foreach (CodexDiagramNode node in structure.DiagramNodes ?? new List<CodexDiagramNode>())
            {
                positions[node.Id] = new Point(node.X, node.Y);
                (byte R, byte G, byte B) rgb = CharacterModel.FactionRgb(node.Group);
                var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                if (!string.IsNullOrWhiteSpace(node.Group))
                {
                    stack.Children.Add(new TextBlock
                    {
                        Text = node.Group,
                        FontSize = 9.5,
                        Foreground = CharacterUi.FromRgb(rgb),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }
                stack.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(node.Label) ? "…" : node.Label,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = CharacterUi.Ink,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                bool sel = node.Id == selectedNodeId;
                var border = new Border
                {
                    Width = NodeW,
                    Height = NodeH,
                    Background = CharacterUi.Paper,
                    BorderBrush = sel ? CharacterUi.Accent : CharacterUi.FromRgb(rgb),
                    BorderThickness = new Thickness(sel ? 2.2 : 1.2),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(8, 3, 8, 3),
                    Cursor = Cursors.Hand,
                    ToolTip = string.IsNullOrWhiteSpace(node.Note) ? node.Label : $"{node.Label}\n{node.Note}",
                    Child = stack
                };
                SetLeft(border, node.X);
                SetTop(border, node.Y);
                Guid captured = node.Id;
                border.MouseLeftButtonDown += (_, e) =>
                {
                    draggingNode = captured;
                    dragStart = e.GetPosition(Parent as IInputElement ?? this);
                    dragOrigin = positions[captured];
                    border.CaptureMouse();
                    NodeSelected?.Invoke(captured);
                    e.Handled = true;
                };
                border.MouseMove += (_, e) =>
                {
                    if (draggingNode != captured || e.LeftButton != MouseButtonState.Pressed) return;
                    Point now = e.GetPosition(Parent as IInputElement ?? this);
                    Vector d = now - dragStart;
                    Point moved = new(dragOrigin.X + d.X / zoom, dragOrigin.Y + d.Y / zoom);
                    positions[captured] = moved;
                    SetLeft(border, moved.X);
                    SetTop(border, moved.Y);
                    InvalidateVisual();
                    NodeMoved?.Invoke(captured, moved);
                    e.Handled = true;
                };
                border.MouseLeftButtonUp += (_, e) =>
                {
                    if (draggingNode != captured) return;
                    draggingNode = null;
                    if (border.IsMouseCaptured) border.ReleaseMouseCapture();
                    e.Handled = true;
                };
                Children.Add(border);
                nodeVisuals[node.Id] = border;
            }

            ApplyTransform();
            InvalidateVisual();
        }

        public void SetSelection(Guid? nodeId, Guid? edgeId)
        {
            selectedNodeId = nodeId;
            selectedEdgeId = edgeId;
            foreach ((Guid nid, Border box) in nodeVisuals)
                box.BorderThickness = new Thickness(nid == selectedNodeId ? 2.2 : 1.2);
            InvalidateVisual();
        }

        public void Fit()
        {
            if (positions.Count == 0) { zoom = 1; pan = new Vector(20, 20); ApplyTransform(); return; }
            double minX = positions.Values.Min(p => p.X);
            double minY = positions.Values.Min(p => p.Y);
            double maxX = positions.Values.Max(p => p.X) + NodeW;
            double maxY = positions.Values.Max(p => p.Y) + NodeH;
            FrameworkElement? parent = Parent as FrameworkElement;
            double vw = parent?.ActualWidth > 40 ? parent.ActualWidth : 520;
            double vh = parent?.ActualHeight > 40 ? parent.ActualHeight : 320;
            double sx = (vw - 56) / Math.Max(1, maxX - minX);
            double sy = (vh - 56) / Math.Max(1, maxY - minY);
            zoom = Math.Clamp(Math.Min(sx, sy), 0.45, 1.2);
            pan = new Vector(
                (vw - (maxX - minX) * zoom) / 2 - minX * zoom,
                (vh - (maxY - minY) * zoom) / 2 - minY * zoom);
            ApplyTransform();
        }

        private void ApplyTransform()
        {
            var group = new TransformGroup();
            group.Children.Add(new ScaleTransform(zoom, zoom));
            group.Children.Add(new TranslateTransform(pan.X, pan.Y));
            RenderTransform = group;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            foreach (CodexDiagramEdge edge in edges)
            {
                if (!positions.TryGetValue(edge.SourceId, out Point sp) || !positions.TryGetValue(edge.TargetId, out Point tp)) continue;
                Point c1 = new(sp.X + NodeW / 2, sp.Y + NodeH / 2);
                Point c2 = new(tp.X + NodeW / 2, tp.Y + NodeH / 2);
                Vector dir = c2 - c1;
                if (dir.Length < 1) dir = new Vector(1, 0);
                dir.Normalize();
                Point start = c1 + dir * 24;
                Point end = c2 - dir * 28;
                (byte R, byte G, byte B) rgb = CharacterModel.CategoryRgb(edge.Category);
                bool sel = edge.Id == selectedEdgeId;
                var brush = new SolidColorBrush(Color.FromRgb(rgb.R, rgb.G, rgb.B));
                brush.Freeze();
                var pen = new Pen(brush, sel ? 2.8 : 1.7);
                pen.Freeze();
                dc.DrawLine(pen, start, end);

                Vector normal = new(-dir.Y, dir.X);
                Point arrowBase = end - dir * 9;
                var arrow = new StreamGeometry();
                using (StreamGeometryContext ctx = arrow.Open())
                {
                    ctx.BeginFigure(end, true, true);
                    ctx.LineTo(arrowBase + normal * 4.5, true, false);
                    ctx.LineTo(arrowBase - normal * 4.5, true, false);
                }
                arrow.Freeze();
                dc.DrawGeometry(brush, null, arrow);

                if (!string.IsNullOrWhiteSpace(edge.Label))
                {
                    Point mid = new((start.X + end.X) / 2, (start.Y + end.Y) / 2);
                    var ft = new FormattedText(edge.Label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                        new Typeface("Microsoft YaHei UI"), 10.5, brush, dpi);
                    var pill = new Rect(mid.X - ft.Width / 2 - 4, mid.Y - ft.Height / 2 - 1, ft.Width + 8, ft.Height + 2);
                    dc.DrawRoundedRectangle(CharacterUi.Paper, sel ? pen : null, pill, 3, 3);
                    dc.DrawText(ft, new Point(mid.X - ft.Width / 2, mid.Y - ft.Height / 2));
                }
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (e.Handled || draggingNode != null) return;
            Point pt = e.GetPosition(this);
            foreach (CodexDiagramEdge edge in edges)
            {
                if (!positions.TryGetValue(edge.SourceId, out Point sp) || !positions.TryGetValue(edge.TargetId, out Point tp)) continue;
                Point c1 = new(sp.X + NodeW / 2, sp.Y + NodeH / 2);
                Point c2 = new(tp.X + NodeW / 2, tp.Y + NodeH / 2);
                if (DistanceToSegment(pt, c1, c2) <= 10)
                {
                    EdgeSelected?.Invoke(edge.Id);
                    e.Handled = true;
                    return;
                }
            }
            panning = true;
            panStart = e.GetPosition(Parent as IInputElement ?? this);
            panOrigin = pan;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!panning || e.LeftButton != MouseButtonState.Pressed) return;
            Point now = e.GetPosition(Parent as IInputElement ?? this);
            pan = panOrigin + (now - panStart);
            ApplyTransform();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!panning) return;
            panning = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            e.Handled = true;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.12 : 1 / 1.12), 0.35, 2.2);
            ApplyTransform();
            e.Handled = true;
        }

        private static double DistanceToSegment(Point p, Point a, Point b)
        {
            Vector ab = b - a;
            double len2 = ab.LengthSquared;
            if (len2 < 0.001) return (p - a).Length;
            double t = Math.Clamp(((p - a) * ab) / len2, 0, 1);
            return (p - (a + ab * t)).Length;
        }
    }
}

/// <summary>Native WPF ordered timeline editor supporting vertical and horizontal tracks.</summary>
public sealed class CodexTimelineEditor : Grid
{
    private readonly Button addEventBtn;
    private readonly Button moveUpBtn;
    private readonly Button moveDownBtn;
    private readonly Button deleteEventBtn;
    private readonly Button orientBtn;
    private readonly ScrollViewer scroll;
    private readonly StackPanel track = new();

    private CodexStructure? structure;
    private Guid? selectedEventId;
    private bool horizontal;

    public CodexTimelineEditor()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 140 });

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        addEventBtn = MakeBtn("", () => AddEvent());
        moveUpBtn = MakeBtn("", () => MoveSelected(-1));
        moveDownBtn = MakeBtn("", () => MoveSelected(1));
        deleteEventBtn = MakeBtn("", DeleteSelected);
        deleteEventBtn.Foreground = CharacterUi.Danger;
        orientBtn = MakeBtn("", ToggleOrientation);
        foreach (Button btn in new[] { addEventBtn, moveUpBtn, moveDownBtn, deleteEventBtn, orientBtn })
            toolbar.Children.Add(btn);
        SetRow(toolbar, 0);
        Children.Add(toolbar);

        scroll = new ScrollViewer
        {
            Content = track,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        SetRow(scroll, 1);
        Children.Add(scroll);

        ApplyLanguage();
    }

    public event Action? StructureChanged;

    public Button AddEventButton => addEventBtn;
    public Button MoveUpButton => moveUpBtn;
    public Button MoveDownButton => moveDownBtn;
    public Button DeleteEventButton => deleteEventBtn;
    public Button ToggleOrientationButton => orientBtn;

    public void Bind(CodexStructure target)
    {
        structure = target;
        structure.Events ??= new List<CodexTimelineEvent>();
        NormalizeOrder();
        selectedEventId = structure.Events.FirstOrDefault()?.Id;
        ApplyLanguage();
        Rebuild();
    }

    public void ApplyLanguage()
    {
        addEventBtn.Content = Localization.T("Codex.Timeline.AddEvent");
        moveUpBtn.Content = Localization.T("Codex.Timeline.MoveUp");
        moveDownBtn.Content = Localization.T("Codex.Timeline.MoveDown");
        deleteEventBtn.Content = Localization.T("Codex.Timeline.Delete");
        orientBtn.Content = Localization.T(horizontal ? "Codex.Timeline.Vertical" : "Codex.Timeline.Horizontal");
    }

    public CodexTimelineEvent AddEvent(string? timeLabel = null, string? title = null, string? description = null)
    {
        structure!.Events ??= new List<CodexTimelineEvent>();
        int nextOrder = structure.Events.Count;
        var ev = new CodexTimelineEvent
        {
            TimeLabel = timeLabel ?? Localization.T("Codex.Timeline.TimeHint"),
            Title = title ?? Localization.T("Codex.Timeline.TitleHint"),
            Description = description,
            Order = nextOrder
        };
        structure.Events.Add(ev);
        selectedEventId = ev.Id;
        Rebuild();
        StructureChanged?.Invoke();
        return ev;
    }

    private void MoveSelected(int direction)
    {
        if (structure?.Events == null || selectedEventId is not { } id) return;
        NormalizeOrder();
        int idx = structure.Events.FindIndex(e => e.Id == id);
        int swap = idx + direction;
        if (idx < 0 || swap < 0 || swap >= structure.Events.Count) return;
        (structure.Events[idx], structure.Events[swap]) = (structure.Events[swap], structure.Events[idx]);
        NormalizeOrder();
        Rebuild();
        StructureChanged?.Invoke();
    }

    private void DeleteSelected()
    {
        if (structure?.Events == null || selectedEventId is not { } id) return;
        structure.Events.RemoveAll(e => e.Id == id);
        NormalizeOrder();
        selectedEventId = structure.Events.FirstOrDefault()?.Id;
        Rebuild();
        StructureChanged?.Invoke();
    }

    private void ToggleOrientation()
    {
        horizontal = !horizontal;
        ApplyLanguage();
        Rebuild();
    }

    private void NormalizeOrder()
    {
        if (structure?.Events == null) return;
        structure.Events.Sort((a, b) => a.Order.CompareTo(b.Order));
        for (int i = 0; i < structure.Events.Count; i++) structure.Events[i].Order = i;
    }

    private void Rebuild()
    {
        track.Children.Clear();
        track.Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical;
        if (structure?.Events == null) return;

        for (int i = 0; i < structure.Events.Count; i++)
        {
            CodexTimelineEvent ev = structure.Events[i];
            bool selected = ev.Id == selectedEventId;
            var card = new Border
            {
                Background = selected ? CharacterUi.AccentSoft : CharacterUi.Paper,
                BorderBrush = selected ? CharacterUi.Accent : CharacterUi.Line,
                BorderThickness = new Thickness(selected ? 1.8 : 1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = horizontal ? new Thickness(0, 4, 10, 4) : new Thickness(0, 0, 4, 8),
                Width = horizontal ? 230 : double.NaN
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var dot = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Background = CharacterUi.Accent,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 6, 0, 0)
            };
            Grid.SetColumn(dot, 0);
            grid.Children.Add(dot);

            var fields = new StackPanel();
            var timeBox = CharacterUi.Input(Localization.T("Codex.Timeline.TimeHint"));
            timeBox.Text = ev.TimeLabel;
            timeBox.FontSize = 11.5;
            timeBox.FontWeight = FontWeights.SemiBold;
            timeBox.Foreground = CharacterUi.AccentText;
            timeBox.Margin = new Thickness(0, 0, 0, 4);
            var titleBox = CharacterUi.Input(Localization.T("Codex.Timeline.TitleHint"));
            titleBox.Text = ev.Title;
            titleBox.FontSize = 13;
            titleBox.FontWeight = FontWeights.SemiBold;
            titleBox.Margin = new Thickness(0, 0, 0, 4);
            var descBox = CharacterUi.Input(Localization.T("Codex.Timeline.DescHint"), multiline: true);
            descBox.Text = ev.Description ?? "";
            descBox.FontSize = 12;
            descBox.MinHeight = 40;

            CodexTimelineEvent captured = ev;
            void SelectThis()
            {
                if (selectedEventId != captured.Id)
                {
                    selectedEventId = captured.Id;
                    UpdateToolbarState();
                }
            }
            timeBox.GotFocus += (_, _) => SelectThis();
            titleBox.GotFocus += (_, _) => SelectThis();
            descBox.GotFocus += (_, _) => SelectThis();
            card.MouseLeftButtonDown += (_, _) => { selectedEventId = captured.Id; Rebuild(); };

            timeBox.TextChanged += (_, _) => { captured.TimeLabel = timeBox.Text; StructureChanged?.Invoke(); };
            titleBox.TextChanged += (_, _) => { captured.Title = titleBox.Text; StructureChanged?.Invoke(); };
            descBox.TextChanged += (_, _) =>
            {
                string t = descBox.Text;
                captured.Description = string.IsNullOrWhiteSpace(t) ? null : t;
                StructureChanged?.Invoke();
            };

            fields.Children.Add(timeBox);
            fields.Children.Add(titleBox);
            fields.Children.Add(descBox);
            Grid.SetColumn(fields, 1);
            grid.Children.Add(fields);
            card.Child = grid;
            track.Children.Add(card);
        }
        UpdateToolbarState();
    }

    private void UpdateToolbarState()
    {
        int count = structure?.Events?.Count ?? 0;
        int idx = selectedEventId is { } id ? structure?.Events?.FindIndex(e => e.Id == id) ?? -1 : -1;
        moveUpBtn.IsEnabled = idx > 0;
        moveDownBtn.IsEnabled = idx >= 0 && idx < count - 1;
        deleteEventBtn.IsEnabled = idx >= 0;
    }

    private static Button MakeBtn(string label, Action action)
    {
        Button btn = CharacterUi.MakeButton(label, action, CharacterUi.OutlineButtonStyle());
        btn.FontSize = 11.5;
        btn.Padding = new Thickness(7, 3, 7, 3);
        btn.Margin = new Thickness(0, 0, 5, 4);
        return btn;
    }
}

/// <summary>Native WPF editable grid editor for <see cref="CodexTemplateKind.StatTable"/>.</summary>
public sealed class CodexStatTableEditor : Grid
{
    private readonly Button addRowBtn;
    private readonly Button addColBtn;
    private readonly Button delRowBtn;
    private readonly Button delColBtn;
    private readonly Button copyTextBtn;
    private readonly Button exportTxtBtn;
    private readonly Button exportCsvBtn;
    private readonly Grid tableGrid = new();

    private CodexStructure? structure;
    private int selectedRow = -1;

    public CodexStatTableEditor()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 140 });

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        addRowBtn = MakeBtn("", AddRow);
        addColBtn = MakeBtn("", () => AddColumn());
        delRowBtn = MakeBtn("", DeleteSelectedRow);
        delRowBtn.Foreground = CharacterUi.Danger;
        delColBtn = MakeBtn("", DeleteLastColumn);
        delColBtn.Foreground = CharacterUi.Danger;
        copyTextBtn = MakeBtn("", CopyTableText);
        exportTxtBtn = MakeBtn("", ExportTableTxt);
        exportCsvBtn = MakeBtn("", ExportTableCsv);
        foreach (Button btn in new[] { addRowBtn, addColBtn, delRowBtn, delColBtn, copyTextBtn, exportTxtBtn, exportCsvBtn })
            toolbar.Children.Add(btn);
        SetRow(toolbar, 0);
        Children.Add(toolbar);

        var scroll = new ScrollViewer
        {
            Content = tableGrid,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        SetRow(scroll, 1);
        Children.Add(scroll);

        ApplyLanguage();
    }

    public event Action? StructureChanged;

    public Func<string?>? TitleProvider { get; set; }
    public Action<string>? StatusFeedback { get; set; }

    public Button AddRowButton => addRowBtn;
    public Button AddColumnButton => addColBtn;
    public Button DeleteRowButton => delRowBtn;
    public Button DeleteColumnButton => delColBtn;
    public Button CopyTableButton => copyTextBtn;
    public Button ExportTxtButton => exportTxtBtn;
    public Button ExportCsvButton => exportCsvBtn;

    public void Bind(CodexStructure target)
    {
        structure = target;
        structure.Columns ??= new List<string> { "等级", "说明" };
        if (structure.Columns.Count == 0) structure.Columns.Add("列 1");
        structure.Rows ??= new List<List<string>>();
        selectedRow = structure.Rows.Count > 0 ? 0 : -1;
        ApplyLanguage();
        Rebuild();
    }

    public void ApplyLanguage()
    {
        addRowBtn.Content = Localization.T("Codex.Table.AddRow");
        addColBtn.Content = Localization.T("Codex.Table.AddCol");
        delRowBtn.Content = Localization.T("Codex.Table.DelRow");
        delColBtn.Content = Localization.T("Codex.Table.DelCol");
        copyTextBtn.Content = Localization.T("Codex.Table.CopyText");
        exportTxtBtn.Content = Localization.T("Codex.Table.ExportTxt");
        exportCsvBtn.Content = Localization.T("Codex.Table.ExportCsv");
    }

    public void AddRow()
    {
        if (structure?.Columns == null) return;
        structure.Rows ??= new List<List<string>>();
        var row = Enumerable.Repeat(string.Empty, structure.Columns.Count).ToList();
        structure.Rows.Add(row);
        selectedRow = structure.Rows.Count - 1;
        Rebuild();
        StructureChanged?.Invoke();
    }

    public void AddColumn(string? header = null)
    {
        if (structure == null) return;
        structure.Columns ??= new List<string>();
        structure.Rows ??= new List<List<string>>();
        string name = string.IsNullOrWhiteSpace(header)
            ? Localization.T("Codex.Table.NewCol") + " " + (structure.Columns.Count + 1)
            : header.Trim();
        structure.Columns.Add(name);
        foreach (List<string> row in structure.Rows) row.Add(string.Empty);
        Rebuild();
        StructureChanged?.Invoke();
    }

    public void DeleteSelectedRow()
    {
        if (structure?.Rows == null || structure.Rows.Count == 0) return;
        int idx = selectedRow >= 0 && selectedRow < structure.Rows.Count ? selectedRow : structure.Rows.Count - 1;
        structure.Rows.RemoveAt(idx);
        selectedRow = Math.Min(idx, structure.Rows.Count - 1);
        Rebuild();
        StructureChanged?.Invoke();
    }

    public void DeleteLastColumn()
    {
        if (structure?.Columns is not { Count: > 1 } cols) return;
        int last = cols.Count - 1;
        cols.RemoveAt(last);
        if (structure.Rows != null)
        {
            foreach (List<string> row in structure.Rows)
            {
                if (row.Count > last) row.RemoveAt(last);
            }
        }
        Rebuild();
        StructureChanged?.Invoke();
    }

    private void Rebuild()
    {
        tableGrid.Children.Clear();
        tableGrid.RowDefinitions.Clear();
        tableGrid.ColumnDefinitions.Clear();
        if (structure?.Columns == null || structure.Rows == null) return;

        int colCount = structure.Columns.Count;
        tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        for (int c = 0; c < colCount; c++)
            tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(148), MinWidth = 96 });

        tableGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var corner = new Border
        {
            Background = CharacterUi.Wash,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = "#", FontSize = 11, Foreground = CharacterUi.Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        Grid.SetRow(corner, 0);
        Grid.SetColumn(corner, 0);
        tableGrid.Children.Add(corner);

        for (int c = 0; c < colCount; c++)
        {
            int colIdx = c;
            var headerBox = new TextBox
            {
                Text = structure.Columns[colIdx],
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Background = CharacterUi.AccentSoft,
                Foreground = CharacterUi.AccentText,
                BorderBrush = CharacterUi.Line,
                BorderThickness = new Thickness(0, 1, 1, 1),
                Padding = new Thickness(6, 5, 6, 5)
            };
            headerBox.TextChanged += (_, _) =>
            {
                structure.Columns[colIdx] = headerBox.Text;
                StructureChanged?.Invoke();
            };
            Grid.SetRow(headerBox, 0);
            Grid.SetColumn(headerBox, colIdx + 1);
            tableGrid.Children.Add(headerBox);
        }

        for (int r = 0; r < structure.Rows.Count; r++)
        {
            int rowIdx = r;
            List<string> row = structure.Rows[rowIdx];
            while (row.Count < colCount) row.Add(string.Empty);
            tableGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var idxBorder = new Border
            {
                Background = rowIdx == selectedRow ? CharacterUi.AccentSoft : CharacterUi.NavWash,
                BorderBrush = CharacterUi.Line,
                BorderThickness = new Thickness(1, 0, 1, 1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = (rowIdx + 1).ToString(CultureInfo.InvariantCulture),
                    FontSize = 11,
                    Foreground = CharacterUi.Muted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            idxBorder.MouseLeftButtonDown += (_, _) => { selectedRow = rowIdx; Rebuild(); };
            Grid.SetRow(idxBorder, rowIdx + 1);
            Grid.SetColumn(idxBorder, 0);
            tableGrid.Children.Add(idxBorder);

            for (int c = 0; c < colCount; c++)
            {
                int colIdx = c;
                var cell = new TextBox
                {
                    Text = row[colIdx],
                    FontSize = 12.5,
                    Background = CharacterUi.Paper,
                    Foreground = CharacterUi.Ink,
                    BorderBrush = CharacterUi.Line,
                    BorderThickness = new Thickness(0, 0, 1, 1),
                    Padding = new Thickness(6, 4, 6, 4),
                    TextWrapping = TextWrapping.Wrap
                };
                cell.GotFocus += (_, _) => { selectedRow = rowIdx; UpdateButtons(); };
                cell.TextChanged += (_, _) =>
                {
                    row[colIdx] = cell.Text;
                    StructureChanged?.Invoke();
                };
                Grid.SetRow(cell, rowIdx + 1);
                Grid.SetColumn(cell, colIdx + 1);
                tableGrid.Children.Add(cell);
            }
        }
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        delRowBtn.IsEnabled = (structure?.Rows?.Count ?? 0) > 0;
        delColBtn.IsEnabled = (structure?.Columns?.Count ?? 0) > 1;
        bool hasContent = structure != null && ((structure.Rows?.Count ?? 0) > 0 || (structure.Columns?.Count ?? 0) > 0);
        copyTextBtn.IsEnabled = hasContent;
        exportTxtBtn.IsEnabled = hasContent;
        exportCsvBtn.IsEnabled = hasContent;
    }

    private void CopyTableText()
    {
        string text = CodexExport.FormatTableAsPlainText(TitleProvider?.Invoke(), structure);
        if (string.IsNullOrWhiteSpace(text))
        {
            StatusFeedback?.Invoke(Localization.T("Codex.Export.Empty"));
            return;
        }
        try { Clipboard.SetText(text); } catch { }
        StatusFeedback?.Invoke(Localization.T("Codex.Export.Copied"));
    }

    private void ExportTableTxt()
    {
        string text = CodexExport.FormatTableAsPlainText(TitleProvider?.Invoke(), structure);
        if (string.IsNullOrWhiteSpace(text))
        {
            StatusFeedback?.Invoke(Localization.T("Codex.Export.Empty"));
            return;
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Text (*.txt)|*.txt",
            DefaultExt = ".txt",
            FileName = CodexExport.SanitizeFileName(TitleProvider?.Invoke(), "table") + ".txt"
        };
        if (dlg.ShowDialog() != true) return;
        CodexExport.WriteUtf8BomFile(dlg.FileName, text);
        StatusFeedback?.Invoke(Localization.T("Codex.Export.Saved", Path.GetFileName(dlg.FileName)));
    }

    private void ExportTableCsv()
    {
        string csv = CodexExport.FormatTableAsCsv(structure);
        if (string.IsNullOrWhiteSpace(csv))
        {
            StatusFeedback?.Invoke(Localization.T("Codex.Export.Empty"));
            return;
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            DefaultExt = ".csv",
            FileName = CodexExport.SanitizeFileName(TitleProvider?.Invoke(), "table") + ".csv"
        };
        if (dlg.ShowDialog() != true) return;
        CodexExport.WriteUtf8BomFile(dlg.FileName, csv);
        StatusFeedback?.Invoke(Localization.T("Codex.Export.Saved", Path.GetFileName(dlg.FileName)));
    }

    private static Button MakeBtn(string label, Action action)
    {
        Button btn = CharacterUi.MakeButton(label, action, CharacterUi.OutlineButtonStyle());
        btn.FontSize = 11.5;
        btn.Padding = new Thickness(7, 3, 7, 3);
        btn.Margin = new Thickness(0, 0, 5, 4);
        return btn;
    }
}

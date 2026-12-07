using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

internal static partial class Program
{
    private sealed record GraphFixture(
        Book Book, Guid RoleType, Guid PlaceType, Guid ItemType,
        Guid Lingxue, Guid Lingyue, Guid Acheng, Guid DupRole, Guid Harbour, Guid Lamp,
        KbField Sister, KbField Bond, KbField Alias, KbField OldName, KbField Origin,
        KbField Keeper, KbField Same, KbField Owner);

    private static GraphFixture BuildGraphBook()
    {
        var role = new KbType { Name = "角色", Description = "本书登场的人物。" };
        var place = new KbType { Name = "地点", Description = "故事发生的地方。" };
        var item = new KbType { Name = "器物", Description = "可以拿在手里的东西。" };

        var sister = RefField(role.Id, "姐姐", false);
        var bond = RefField(role.Id, "同伴", true);
        var alias = RefField(role.Id, "别名", true);
        var oldName = RefField(role.Id, "旧名", false);
        var origin = RefField(place.Id, "故乡", false);
        role.Fields.AddRange(new[] { sister, bond, alias, oldName, origin });

        var keeper = RefField(role.Id, "守夜人", true);
        var same = RefField(place.Id, "同类", true);
        place.Fields.AddRange(new[] { keeper, same });

        var owner = RefField(role.Id, "主人", false);
        item.Fields.Add(owner);

        var lingxue = new KbCard
        {
            TypeId = role.Id,
            Title = "凌雪",
            Notes = "雾港城里的年轻抄写员，习惯在灯塔下整理旧信。她记得每一个人的笔迹。"
        };
        var lingyue = new KbCard { TypeId = role.Id, Title = "凌月", Notes = "凌雪的姐姐，三年前离开雾港。" };
        var acheng = new KbCard { TypeId = role.Id, Title = "阿澄", Notes = "灯塔守夜人。" };
        var dupRole = new KbCard { TypeId = role.Id, Title = "雾港", Notes = "一个以城名为绰号的老船工。" };
        var harbour = new KbCard { TypeId = place.Id, Title = "雾港", Notes = "常年被雾包住的海港。" };
        var lamp = new KbCard { TypeId = item.Id, Title = "旧灯", Notes = "灯塔里换了三次灯芯的铜灯。" };

        lingxue.Values.AddRange(new[]
        {
            RefValue(sister, lingyue.Id),
            RefValue(bond, lingyue.Id, acheng.Id),
            RefValue(alias, lingyue.Id),
            RefValue(oldName, lingxue.Id),
            RefValue(origin, harbour.Id)
        });
        lingyue.Values.Add(RefValue(bond, lingxue.Id));
        harbour.Values.AddRange(new[]
        {
            RefValue(keeper, acheng.Id, lingxue.Id),
            RefValue(same, harbour.Id)
        });
        lamp.Values.Add(RefValue(owner, lingyue.Id));

        var kb = new KnowledgeBase();
        kb.Types.AddRange(new[] { role, place, item });
        kb.Cards.AddRange(new[] { lingxue, lingyue, acheng, dupRole, harbour, lamp });
        var book = new Book { Title = "关系图测试·雾港", Knowledge = kb };
        return new GraphFixture(book, role.Id, place.Id, item.Id,
            lingxue.Id, lingyue.Id, acheng.Id, dupRole.Id, harbour.Id, lamp.Id,
            sister, bond, alias, oldName, origin, keeper, same, owner);
    }

    private static KbField RefField(Guid target, string name, bool multiple) => new()
    {
        Name = name,
        Kind = KbFieldKind.Reference,
        TargetTypeId = target,
        Multiple = multiple
    };

    private static KbValue RefValue(KbField field, params Guid[] targets) => new()
    {
        FieldId = field.Id,
        References = targets.ToList()
    };

    private static void RunGraphChecks(string root)
    {
        L.Set("zh-CN");
        string directory = Path.Combine(root, "graph-data");
        var store = new BookStore(directory);
        var fixture = BuildGraphBook();
        store.Save(fixture.Book);
        var emptyBook = new Book { Title = "空白关系书" };
        store.Save(emptyBook);

        var window = OpenWindow(store);
        KnowledgeBaseWindow? kb = null;
        try
        {
            SelectBook(window, fixture.Book.Id);
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "knowledgeButton"));
            Settle(window);
            kb = KnowledgeWindow(window) ?? throw new InvalidOperationException("knowledge window did not open");
            kb.Width = 1180;
            kb.Height = 760;
            AllowDiscard(kb);
            Settle(kb);
            var draft = KbDraft(kb);
            Check(draft.Cards.Count == 6 && draft.Cards.Any(card => card.Title == "雾港" && card.TypeId == fixture.RoleType),
                "graph fixture: six cards including two 雾港 with different ids");

            // ---- entry through the top-bar switch ----
            var switcher = KbField<Border>(kb, "viewSwitch");
            Check(switcher.Visibility == Visibility.Visible && KbField<Button>(kb, "viewGraphButton") != null,
                "graph: 资料/关系图 switch sits in the library top bar");
            RaiseClick(KbField<Button>(kb, "viewGraphButton"));
            Settle(kb);

            var graph = KbField<RelationGraph?>(kb, "graph");
            var surface = KbField<GraphSurface?>(kb, "graphSurface");
            var content = KbField<Grid>(kb, "contentHost");
            var container = KbField<Grid>(kb, "graphCanvasContainer");
            Check(KbField<bool>(kb, "graphMode") && graph != null && surface != null,
                "graph: top-bar switch renders the relation view");
            Check(graph!.Nodes.Count == draft.Cards.Count,
                "graph: every card is a node, including cards without references (" + graph.Nodes.Count + "/" + draft.Cards.Count + ")");
            Check(graph.Nodes.Count(node => node.Title == "雾港") == 2,
                "graph: duplicate titles stay two distinct nodes");
            Check(graph.Nodes.Select(node => node.CardId).Distinct().Count() == graph.Nodes.Count,
                "graph: node identity is the card id");

            // ---- raw reference values vs projected edges ----
            int rawEdges = 0;
            foreach (var card in draft.Cards)
                foreach (var value in card.Values)
                    if (draft.FindField(value.FieldId)?.Kind == KbFieldKind.Reference)
                        rawEdges += value.References?.Count ?? 0;
            Check(graph.Edges.Count == rawEdges,
                "graph: edges equal raw reference values (" + graph.Edges.Count + "/" + rawEdges + ")");
            Check(graph.Edges.Where(edge => edge.SourceId == fixture.Lingxue && edge.TargetId == fixture.Lingyue).Count() == 3,
                "graph: same pair keeps three edges from three different fields");
            Check(graph.Between(fixture.Lingxue, fixture.Lingyue).Count(edge => edge.SourceId == fixture.Lingxue) == 3 &&
                graph.Between(fixture.Lingxue, fixture.Lingyue).Count == 4,
                "graph: Between reports all three field relations plus the real reverse edge");
            Check(graph.OutgoingOf(fixture.Lingyue).Any(edge => edge.TargetId == fixture.Lingxue && edge.FieldName == "同伴"),
                "graph: the reverse direction is a real A<-B reference, not a synthetic edge");
            Check(graph.Edges.Count(edge => edge.IsSelfLoop) == 2,
                "graph: self references become loops (旧名 and 同类)");
            Check(graph.Missing.Count == 0, "graph: valid data has no missing references");
            Check(graph.Nodes.Count(node => node.Outgoing + node.Incoming == 0) == 1,
                "graph: the card no one references and that references nothing is still visible");
            var bondEdge = graph.OutgoingOf(fixture.Lingxue)
                .First(edge => edge.FieldId == fixture.Bond.Id && edge.TargetId == fixture.Lingyue);
            var aliasEdge = graph.OutgoingOf(fixture.Lingxue)
                .First(edge => edge.FieldId == fixture.Alias.Id && edge.TargetId == fixture.Lingyue);
            Check(surface!.OffsetFor(bondEdge.Key) != surface.OffsetFor(aliasEdge.Key),
                "graph: parallel edges between the same pair are offset apart");

            // ---- viewport, zoom and fit ----
            Point layoutPosition = surface.PositionOf(fixture.Lingxue);
            var nodeButton = surface.NodeButton(fixture.Lingxue)!;
            surface.SetViewport(0.8, new Vector(0, 0));
            Settle(kb);
            Point basePoint = nodeButton.TranslatePoint(new Point(0, 0), container);
            surface.SetViewport(0.8, new Vector(40, 30));
            Settle(kb);
            Point placed = nodeButton.TranslatePoint(new Point(0, 0), container);
            Check(Math.Abs(placed.X - basePoint.X - 40) <= 0.5 && Math.Abs(placed.Y - basePoint.Y - 30) <= 0.5 &&
                Math.Abs(basePoint.X - surface.PositionOf(fixture.Lingxue).X * 0.8) <= 2.0,
                "graph: one viewport transform maps model positions to screen (" + placed + " vs base " + basePoint + ")");
            Check(surface.PositionOf(fixture.Lingxue) == layoutPosition,
                "graph: pan/zoom never rewrites stored node positions");

            for (int i = 0; i < 12; i++) surface.ZoomAt(2.0, new Point(container.ActualWidth / 2, container.ActualHeight / 2));
            Check(Math.Abs(surface.Zoom - 2.0) < 0.001, "graph: zoom stops at 200% (" + surface.Zoom + ")");
            for (int i = 0; i < 20; i++) surface.ZoomAt(0.1, new Point(container.ActualWidth / 2, container.ActualHeight / 2));
            Check(Math.Abs(surface.Zoom - 0.25) < 0.001, "graph: wheel zoom stops at 25% (" + surface.Zoom + ")");
            surface.Fit();
            Settle(kb);
            Check(surface.VisibleNodes.All(id => Inside(surface.NodeButton(id)!, container)),
                "graph: fit shows every currently visible node");
            Check(surface.Zoom <= 1.0 && surface.Zoom >= 0.05,
                "graph: fit keeps a usable scale (" + surface.Zoom.ToString("0.00") + ")");

            // ---- search ----
            var search = KbField<TextBox>(kb, "graphSearch")!;
            search.Text = "凌";
            Settle(kb);
            var countText = KbField<TextBlock>(kb, "graphCountText")!;
            Check(countText.Text.Contains("2") && graph.Nodes.Count == 6,
                "graph: search narrows the view without removing data (" + countText.Text + ")");
            search.Clear();
            Settle(kb);

            // ---- type filter ----
            var typeBox = KbField<ComboBox>(kb, "graphTypeBox")!;
            typeBox.SelectedIndex = 3; // 器物
            Settle(kb);
            Check(surface.VisibleNodes.Count == 1 && surface.VisibleEdges.Count == 0,
                "graph: type filter hides nodes and every edge with a hidden endpoint");
            Check(surface.VisibleEdges.All(edge => surface.VisibleNodes.Contains(edge.SourceId) && surface.VisibleNodes.Contains(edge.TargetId)),
                "graph: no edge is drawn with a hidden endpoint");
            typeBox.SelectedIndex = 2; // 地点
            Settle(kb);
            Check(surface.VisibleNodes.Count == 1 && surface.VisibleEdges.Count == 1 && surface.VisibleEdges[0].IsSelfLoop,
                "graph: place filter keeps the place self loop");
            typeBox.SelectedIndex = 0;
            Settle(kb);
            Check(surface.VisibleNodes.Count == 6, "graph: clearing the type filter returns all nodes");

            // ---- local (direct) mode ----
            KbSelectGraphNode(kb, (Guid?)fixture.Lingxue, false);
            RaiseClick(KbField<Button>(kb, "graphScopeDirectButton")!);
            Settle(kb);
            Check(surface.VisibleNodes.Count == 4 && surface.VisibleEdges.Count == 8,
                "graph: local mode keeps the centre and all direct neighbours (" + surface.VisibleNodes.Count + " nodes, " + surface.VisibleEdges.Count + " edges)");
            Check(surface.VisibleEdges.All(edge => edge.SourceId == fixture.Lingxue || edge.TargetId == fixture.Lingxue),
                "graph: local mode draws the centre's direct relations");
            Check(KbField<TextBlock>(kb, "graphCenterText")!.Text.Contains("凌雪"),
                "graph: local mode shows the centre card");
            typeBox.SelectedIndex = 3; // 器物 - hides the centre
            Settle(kb);
            Check(surface.VisibleNodes.Count == 0 && KbField<TextBlock>(kb, "graphWarningText")!.Visibility == Visibility.Visible,
                "graph: a filter that hides the centre asks to clear the filter");
            var overlay = KbField<Grid>(kb, "graphOverlayHost")!;
            var clear = Descendants<Button>(overlay).FirstOrDefault();
            Check(clear != null, "graph: the empty state offers a way back to a visible graph");
            if (clear != null) RaiseClick(clear);
            Settle(kb);
            Check(surface.VisibleNodes.Count == 4, "graph: clearing filters restores the local view");
            RaiseClick(KbField<Button>(kb, "graphScopeAllButton")!);
            Settle(kb);
            Check(surface.VisibleNodes.Count == 6, "graph: switching back to all relations restores every node");

            // ---- keyboard and equivalent node list ----
            KbSelectGraphNode(kb, (Guid?)fixture.Lingxue, false);
            Point before = surface.PositionOf(fixture.Lingxue);
            PressKey(surface, Key.Right);
            Settle(kb);
            Check(Math.Abs(surface.PositionOf(fixture.Lingxue).X - before.X - 14) < 0.01,
                "graph: arrow keys move the selected node by 14 units");
            Point pinned = surface.PositionOf(fixture.Lingxue);
            var relayout = Descendants<Button>(kb).First(button => (button.Content as string) == L.T("K.GraphRelayout"));
            RaiseClick(relayout);
            Wait(400);
            Settle(kb);
            Check(surface.PositionOf(fixture.Lingxue) == pinned,
                "graph: a hand-positioned node keeps its place across re-layout");
            surface = KbField<GraphSurface?>(kb, "graphSurface")!;
            KbSelectGraphNode(kb, (Guid?)fixture.Lingxue, false);
            Settle(kb);
            var moved = draft.Cards.Take(20).Select(card => card.Id).ToList();
            var links = draft.Cards
                .SelectMany(card => card.Values.SelectMany(value =>
                    value.References?.Select(target => (Source: card.Id, Target: target)) ?? []))
                .Where(link => moved.Contains(link.Source) && moved.Contains(link.Target)).ToList();
            var starts = moved.Select((id, index) => (id, point: new Point(100 + index % 5 * 90, 100 + index / 5 * 80)))
                .ToDictionary(item => item.id, item => item.point);
            var first = ForceLayout.Compute(moved, links, starts, new HashSet<Guid>(), CancellationToken.None, 40, 400);
            var second = ForceLayout.Compute(moved, links, starts, new HashSet<Guid>(), CancellationToken.None, 40, 400);
            Check(moved.All(id => first[id] == second[id]), "graph: the force layout is deterministic for the same snapshot");
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            var stopwatch = Stopwatch.StartNew();
            var cancelledResult = ForceLayout.Compute(moved, links, starts, new HashSet<Guid>(), cancel.Token, 260, 400);
            stopwatch.Stop();
            Check(stopwatch.ElapsedMilliseconds < 500 && cancelledResult.Count == moved.Count,
                "graph: an outdated background layout stops immediately when cancelled (" + stopwatch.ElapsedMilliseconds + " ms)");
            var pinA = Guid.NewGuid();
            var pinB = Guid.NewGuid();
            var farStarts = new Dictionary<Guid, Point> { [pinA] = new(2000, 2000), [pinB] = new(2176, 2000) };
            var farLinks = new List<(Guid Source, Guid Target)> { (pinA, pinB) };
            var farResult = ForceLayout.Compute(new[] { pinA, pinB }, farLinks, farStarts,
                new HashSet<Guid> { pinA }, CancellationToken.None, 260, 900);
            double farDistance = (farResult[pinB] - farResult[pinA]).Length;
            Check(farResult[pinA] == new Point(2000, 2000) && farResult[pinB].X > 1000 &&
                farDistance is > 120 and < 240,
                "graph: a far-from-origin pinned node keeps its exact scene coordinates and its neighbour stays nearby (" +
                farDistance.ToString("0.0") + ")");
            var pinC = Guid.NewGuid();
            var multiStarts = new Dictionary<Guid, Point>
            {
                [pinA] = new(3000, 3100), [pinB] = new(-1200, -900), [pinC] = new(0, 0)
            };
            var multiResult = ForceLayout.Compute(new[] { pinA, pinB, pinC },
                new List<(Guid, Guid)> { (pinA, pinC), (pinB, pinC) }, multiStarts,
                new HashSet<Guid> { pinA, pinB }, CancellationToken.None, 260, 900);
            Check(multiResult[pinA] == new Point(3000, 3100) && multiResult[pinB] == new Point(-1200, -900) &&
                multiResult[pinC] != new Point(40, 40),
                "graph: multiple pinned nodes keep one scene coordinate system");
            var negativeStarts = new Dictionary<Guid, Point>
            {
                [pinA] = new(-800, -600), [pinB] = new(-624, -600)
            };
            var negativeResult = ForceLayout.Compute(new[] { pinA, pinB },
                new List<(Guid, Guid)> { (pinA, pinB) }, negativeStarts,
                new HashSet<Guid>(), CancellationToken.None, 260, 900);
            double negativeDistance = (negativeResult[pinB] - negativeResult[pinA]).Length;
            Check(negativeResult.Values.All(point => point.X >= 40 && point.Y >= 40) &&
                negativeDistance is > 120 and < 240,
                "graph: unpinned negative coordinates normalise together without changing the layout distance");
            surface.Focus();
            Pump();
            PressKey(kb, Key.Escape);
            Settle(kb);
            Check(surface.SelectedNode == null && KbField<bool>(kb, "graphMode"),
                "graph: Escape clears the selection first");
            PressKey(kb, Key.Escape);
            Settle(kb);
            Check(!KbField<bool>(kb, "graphMode"), "graph: Escape again returns to the card view");
            RaiseClick(KbField<Button>(kb, "viewGraphButton")!);
            Settle(kb);
            surface = KbField<GraphSurface?>(kb, "graphSurface")!;
            KbSelectGraphNode(kb, (Guid?)fixture.Lingxue, false);
            Settle(kb);
            var node = surface.NodeButton(fixture.Lingxue)!;
            Check(node.FocusVisualStyle != null && AutomationProperties.GetName(node).Contains("角色") &&
                AutomationProperties.GetName(node).Contains("凌雪"),
                "graph: node is a focusable control whose automation name contains type and name");
            Check(KbField<Button>(kb, "graphOpenButton")!.IsEnabled, "graph: open button enables with a selection");
            KbSelectGraphNode(kb, null, false);
            Settle(kb);
            Check(!KbField<Button>(kb, "graphOpenButton")!.IsEnabled, "graph: open button disables with no selection");
            KbSelectGraphNode(kb, (Guid?)fixture.Lingxue, false);
            Settle(kb);
            var circle = surface.NodeButton(fixture.Lingxue)!;
            Check(Math.Abs(circle.ActualWidth - 34) < 1 && Math.Abs(circle.ActualHeight - 34) < 1 &&
                circle.Content == null,
                "graph: a node is a fixed-size circle with no text inside (" + circle.ActualWidth + "x" + circle.ActualHeight + ")");
            var external = Descendants<TextBlock>(content).FirstOrDefault(text => text.Text.StartsWith("凌雪"));
            Check(external != null && !external.IsHitTestVisible &&
                Canvas.GetTop(external) >= Canvas.GetTop(circle) + circle.ActualHeight,
                "graph: the name is an external label below the circle");
            Check(surface.NodeButton(fixture.Lamp)!.Opacity < 0.6 && surface.NodeButton(fixture.Lingyue)!.Opacity > 0.9,
                "graph: selecting a node highlights neighbours and dims everyone else");
            KbSelectGraphNode(kb, null, false);
            Settle(kb);
            Check(surface.NodeButton(fixture.Lamp)!.Opacity > 0.9,
                "graph: neighbour highlighting clears when the selection is cleared");

            var list = KbField<ListBox>(kb, "graphNodeList")!;
            Check(list.Items.Count == 6, "graph: the keyboard list mirrors every visible node");
            var items = list.Items.OfType<ListBoxItem>().ToList();
            Check(items.All(item => AutomationProperties.GetName(item).Contains("·")),
                "graph: node list items announce type and name");
            var lingyueItem = items.Single(item => (Guid)item.Tag! == fixture.Lingyue);
            list.SelectedItem = lingyueItem;
            Settle(kb);
            Check((Guid?)KbField<object>(kb, "graphSelected") == fixture.Lingyue,
                "graph: choosing a list row selects the node on the canvas");
            PressKey(list, Key.Enter);
            Settle(kb);
            Check(!KbField<bool>(kb, "graphMode") && KbField<KbCard?>(kb, "selectedCard")?.Id == fixture.Lingyue,
                "graph: Enter in the node list opens the Wiki reading page");

            // ---- draft protection ----
            SelectKbCard(kb, "凌雪");
            KbField<TextBox>(kb, "cardTitle")!.Text = "凌雪·草稿";
            KbField<TextBox>(kb, "cardNotes")!.Text = "草稿里的新说明";
            Settle(kb);
            Check(KbField<bool>(kb, "changed"), "graph: editing a card marks the draft unsaved");
            RaiseClick(KbField<Button>(kb, "viewGraphButton")!);
            Settle(kb);
            surface = KbField<GraphSurface?>(kb, "graphSurface")!;
            Check(KbField<bool>(kb, "graphMode") && KbDraft(kb).FindCard(fixture.Lingxue)!.Title == "凌雪·草稿",
                "graph: entering the graph keeps the in-edit draft");
            Check(fixture.Book.Knowledge!.FindCard(fixture.Lingxue)!.Title == "凌雪",
                "graph: the graph never replaces the draft with the saved book");
            Check(Descendants<TextBlock>(content).Any(text => text.Text.Contains("凌雪·草稿")),
                "graph: renamed draft card shows its new title on the canvas");
            Check(Descendants<TextBlock>(content).Any(text => text.Text == L.T("K.GraphDraft")),
                "graph: unsaved draft indicator stays visible in the graph");
            var draftNode = surface.NodeButton(fixture.Lingxue)!;
            draftNode.Focus();
            Pump();
            PressKey(draftNode, Key.Enter);
            Settle(kb);
            Check(!KbField<bool>(kb, "graphMode") && KbField<KbCard?>(kb, "selectedCard")?.Id == fixture.Lingxue &&
                Descendants<TextBlock>(content).Any(text => text.Text.Contains("草稿里的新说明")),
                "graph: Enter on a node opens the reading page with the draft intact");
            KbInvoke(kb, "GoBack");
            Settle(kb);
            Check(KbField<KbCard?>(kb, "selectedCard")?.Id == fixture.Lingyue,
                "graph: opening a card records normal library history");
            KbInvoke(kb, "GoForward");
            Settle(kb);
            Check(KbField<KbCard?>(kb, "selectedCard")?.Id == fixture.Lingxue &&
                KbDraft(kb).FindCard(fixture.Lingxue)!.Notes == "草稿里的新说明",
                "graph: returning to the card keeps the draft");

            // ---- missing reference ----
            var lampCard = KbDraft(kb).FindCard(fixture.Lamp)!;
            var ownerValue = lampCard.Values.Single(value => value.FieldId == fixture.Owner.Id);
            var intactReferences = ownerValue.References!;
            var brokenTarget = Guid.NewGuid();
            ownerValue.References = new List<Guid> { brokenTarget };
            KbInvoke(kb, "ShowGraph", false);
            Settle(kb);
            graph = KbField<RelationGraph?>(kb, "graph")!;
            surface = KbField<GraphSurface?>(kb, "graphSurface")!;
            Check(graph.Missing.Count == 1 && graph.Edges.Count == 10 &&
                graph.Missing[0].TargetId == brokenTarget && graph.Missing[0].SourceId == fixture.Lamp,
                "graph: a missing target is reported, not turned into a fake node or edge (" +
                graph.Missing.Count + "/" + graph.Edges.Count + ")");
            Check(graph.Nodes.All(node => node.CardId != brokenTarget),
                "graph: missing target ids never become nodes");
            KbSelectGraphNode(kb, (Guid?)fixture.Lamp, false);
            Settle(kb);
            var details = KbField<StackPanel>(kb, "graphDetails")!;
            Check(Descendants<TextBlock>(details).Any(text => text.Text == L.T("K.GraphMissingSection")),
                "graph: the node details explain the missing target");
            string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(store.PathFor(fixture.Book))));
            RaiseClick(KbField<Button>(kb, "saveButton"));
            Settle(kb);
            Check(File.ReadAllBytes(store.PathFor(fixture.Book)).Length > 0 &&
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(store.PathFor(fixture.Book)))) == hash,
                "graph: a missing reference still blocks save and leaves the file byte-identical");
            Check(KbField<bool>(kb, "changed") && KbField<bool>(kb, "graphMode"),
                "graph: failed save keeps the draft and the graph");
            ownerValue.References = intactReferences;
            KbInvoke(kb, "ShowGraph", false);
            Settle(kb);
            Check(KbField<RelationGraph?>(kb, "graph")!.Missing.Count == 0 &&
                KbField<RelationGraph?>(kb, "graph")!.Edges.Count == 11,
                "graph: removing the broken value clears the warning");

            // ---- language switch keeps graph state ----
            KbSelectGraphNode(kb, (Guid?)fixture.Lingxue, false);
            RaiseClick(KbField<Button>(kb, "graphScopeDirectButton")!);
            Settle(kb);
            surface = KbField<GraphSurface?>(kb, "graphSurface")!;
            double zoom = surface.Zoom;
            L.Set("ja-JP");
            Settle(kb);
            surface = KbField<GraphSurface?>(kb, "graphSurface")!;
            Check(KbField<bool>(kb, "graphMode") && (Guid?)KbField<object>(kb, "graphSelected") == fixture.Lingxue,
                "graph: switching language keeps graph mode and the selected card");
            Check(Math.Abs(surface.Zoom - zoom) < 0.001,
                "graph: switching language keeps the viewport (" + zoom.ToString("0.000") + " -> " + surface.Zoom.ToString("0.000") + ")");
            Check(KbField<TextBlock>(kb, "graphCenterText")!.Text.Contains("凌雪"),
                "graph: author card names stay untranslated");
            L.Set("zh-CN");
            Settle(kb);

            // ---- no guid leaks ----
            var guidPattern = new Regex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-", RegexOptions.Compiled);
            Check(!Descendants<TextBlock>(content).Any(text => guidPattern.IsMatch(text.Text)),
                "graph: no raw GUIDs are shown");

            kb.Close();
            Pump();
            kb = null;

            // ---- empty book and no cross-book leakage ----
            SelectBook(window, emptyBook.Id);
            RaiseClick(Field<Button>(window, "knowledgeButton"));
            Settle(window);
            var emptyKb = KnowledgeWindow(window) ?? throw new InvalidOperationException("empty knowledge window did not open");
            emptyKb.Width = 1180;
            emptyKb.Height = 760;
            AllowDiscard(emptyKb);
            Settle(emptyKb);
            RaiseClick(KbField<Button>(emptyKb, "viewGraphButton"));
            Settle(emptyKb);
            var emptyGraph = KbField<RelationGraph?>(emptyKb, "graph")!;
            var emptyContent = KbField<Grid>(emptyKb, "contentHost");
            Check(emptyGraph.Nodes.Count == 0 && Descendants<TextBlock>(emptyContent).Any(text => text.Text == L.T("K.GraphEmpty")),
                "graph: a book without cards shows a clear empty state");
            emptyKb.Close();
            Pump();
        }
        finally
        {
            if (kb != null && kb.IsVisible) kb.Close();
            window.Close();
            Pump();
        }
    }

    private static void RunGraphScaleChecks(string root)
    {
        L.Set("zh-CN");
        string directory = Path.Combine(root, "graph-scale");
        var store = new BookStore(directory);
        var role = new KbType { Name = "角色" };
        var next = RefField(role.Id, "关联", true);
        role.Fields.Add(next);
        var kb = new KnowledgeBase();
        kb.Types.Add(role);
        var cards = new List<KbCard>();
        for (int i = 0; i < 500; i++)
        {
            var card = new KbCard { TypeId = role.Id, Title = "资料" + i.ToString("000"), Notes = "批量测试资料。" };
            cards.Add(card);
            kb.Cards.Add(card);
        }
        for (int i = 0; i < cards.Count; i++)
            cards[i].Values.Add(RefValue(next, cards[(i + 1) % 500].Id, cards[(i + 7) % 500].Id));
        var book = new Book { Title = "关系图规模测试", Knowledge = kb };
        store.Save(book);

        var window = OpenWindow(store);
        KnowledgeBaseWindow? kbWindow = null;
        try
        {
            SelectBook(window, book.Id);
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "knowledgeButton"));
            Settle(window);
            kbWindow = KnowledgeWindow(window) ?? throw new InvalidOperationException("knowledge window did not open");
            kbWindow.Width = 1280;
            kbWindow.Height = 800;
            AllowDiscard(kbWindow);
            Settle(kbWindow);

            var stopwatch = Stopwatch.StartNew();
            RaiseClick(KbField<Button>(kbWindow, "viewGraphButton"));
            Settle(kbWindow);
            long first = stopwatch.ElapsedMilliseconds;
            var graph = KbField<RelationGraph?>(kbWindow, "graph")!;
            var surface = KbField<GraphSurface?>(kbWindow, "graphSurface")!;
            var container = KbField<Grid>(kbWindow, "graphCanvasContainer")!;
            Check(graph.Nodes.Count == 500 && graph.Edges.Count == 1000,
                "graph scale: 500 cards and 1000 references project completely");
            Check(surface.VisibleNodes.Count == 500, "graph scale: no silent truncation of nodes");
            Check(surface.VisibleNodes.All(id => ScaledInside(surface, id, container)),
                "graph scale: fit shows all 500 nodes at " + surface.Zoom.ToString("0.000"));

            stopwatch.Restart();
            KbField<TextBox>(kbWindow, "graphSearch")!.Text = "资料4";
            Settle(kbWindow);
            long filter = stopwatch.ElapsedMilliseconds;
            KbField<TextBox>(kbWindow, "graphSearch")!.Clear();
            Settle(kbWindow);

            stopwatch.Restart();
            KbInvoke(kbWindow, "RelayoutGraph");
            Settle(kbWindow);
            long relayout = stopwatch.ElapsedMilliseconds;
            Console.WriteLine("graph scale: first display " + first + " ms, filter " + filter + " ms, re-layout " + relayout + " ms (500 nodes / 1000 edges, 1280x800)");
            Check(first < 15000 && filter < 5000 && relayout < 15000,
                "graph scale: first display/filter/re-layout finish without hanging");

            kbWindow.Close();
            Pump();
            kbWindow = null;
        }
        finally
        {
            if (kbWindow != null && kbWindow.IsVisible) kbWindow.Close();
            window.Close();
            Pump();
        }
    }

    private static bool ScaledInside(GraphSurface surface, Guid id, FrameworkElement container)
    {
        FrameworkElement node = surface.NodeButton(id)!;
        Point topLeft = node.TranslatePoint(new Point(0, 0), container);
        Point bottomRight = node.TranslatePoint(new Point(node.ActualWidth, node.ActualHeight), container);
        const double tolerance = 1.5;
        return topLeft.X >= -tolerance && topLeft.Y >= -tolerance &&
            bottomRight.X <= container.ActualWidth + tolerance &&
            bottomRight.Y <= container.ActualHeight + tolerance;
    }

    private static object? KbInvoke(KnowledgeBaseWindow window, string method, params object[] arguments)
    {
        var info = typeof(KnowledgeBaseWindow)
            .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(candidate => candidate.Name == method && candidate.GetParameters().Length == arguments.Length);
        return info.Invoke(window, arguments);
    }

    private static void AllowDiscard(KnowledgeBaseWindow window) =>
        typeof(KnowledgeBaseWindow)
            .GetProperty("ConfirmDiscard", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(window, new Func<bool>(() => true));

    private static void KbSelectGraphNode(KnowledgeBaseWindow window, Guid? id, bool center) =>
        typeof(KnowledgeBaseWindow)
            .GetMethod("SelectGraphNode", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(window, new object?[] { id, center });
}




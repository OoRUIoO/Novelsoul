using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Phase 4 (DSH-Task-16) WPF window checks: character faction &amp; tags editing, right-rail
/// multi-field search &amp; quick filters, minimum window layout, graph faction colouring,
/// multi-criteria filtering, direct graph add/edit/delete relation with rollback, persistent
/// layout &amp; pin survival across restart &amp; WriterWindow exit, high-DPI PNG export, and
/// 3-language live switching.
/// </summary>
internal static partial class Program
{
    private static void RunTask16WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task16 character & graph polish");

        string caseRoot = Path.Combine(root, "task16-win");
        var store = new BookStore(Path.Combine(caseRoot, "Books"));

        var bookA = new Book
        {
            Title = "图谱打磨·甲书",
            Entries =
            {
                new Entry { Kind = "章节", Title = "第一章", Text = "潮汐会与黑帆帮在雾港对峙。" }
            }
        };
        KbCard lin = CharacterModel.Create(bookA, "林岚");
        KbCard shen = CharacterModel.Create(bookA, "沈砚");
        KbCard lu = CharacterModel.Create(bookA, "陆冥");
        KbCard extra = CharacterModel.Create(bookA, "阿澄");
        CharacterModel.SetFaction(shen, "潮汐会");
        CharacterModel.SetTagsFromText(shen, "守夜人, 剑修");
        CharacterModel.SetFaction(lu, "黑帆帮");
        CharacterModel.SetTagsFromText(lu, "反派");
        store.Save(bookA);

        var bookB = new Book
        {
            Title = "图谱打磨·乙书",
            Entries = { new Entry { Kind = "章节", Title = "乙书序", Text = "北方学派正文。" } }
        };
        KbCard bChar = CharacterModel.Create(bookB, "白泽");
        CharacterModel.SetFaction(bChar, "北方学派");
        CharacterModel.SetTagsFromText(bChar, "学者");
        store.Save(bookB);

        // ------------------------------------------------ 1. CharacterWindow faction, tags & rich relation
        var charWin = new CharacterWindow(bookA, lin.Id)
        {
            SaveRequested = () => SaveOrError(store, bookA),
            WorkspaceStatePath = store.WorkspaceStatePath
        };
        try
        {
            charWin.Show();
            Settle(charWin);
            charWin.BeginEdit();
            charWin.FactionBox.Text = "潮汐会";
            charWin.TagsBox.Text = "主角, 剑修";
            KbField? aliasField = CharacterModel.RoleField(bookA.EnsureKnowledge(), lin, RoleFields.Alias);
            KbField? summaryField = CharacterModel.RoleField(bookA.Knowledge, lin, RoleFields.Summary);
            if (aliasField != null)
            {
                var roleBoxes = Field<Dictionary<string, TextBox>>(charWin, "roleBoxes");
                roleBoxes[RoleFields.Alias].Text = "风灯客";
                roleBoxes[RoleFields.Summary].Text = "雾港新任掌灯者";
            }

            RelationDialog.RichOverride = _ => new RelationEditInput(
                lin.Id, shen.Id, "师兄", RelationCategory.Friendly, RelationStrength.Deep, "同门相依多年");
            InvokePrivate(charWin, "AddRelation");
            RelationDialog.RichOverride = null;

            Check(charWin.FlushNow(), "CharacterWindow saves faction, tags, and rich relation metadata");
        }
        finally
        {
            RelationDialog.RichOverride = null;
            CloseWithoutPrompt(charWin);
        }

        Book reloadedA = ReadBack(store, bookA.Id)!;
        KbCard reloadedLin = reloadedA.Knowledge!.FindCard(lin.Id)!;
        Check(CharacterModel.GetFaction(reloadedLin) == "潮汐会" &&
              CharacterModel.GetTags(reloadedLin).SequenceEqual(new[] { "主角", "剑修" }) &&
              CharacterModel.Outgoing(reloadedA, reloadedLin).Single().Category == RelationCategory.Friendly &&
              CharacterModel.Outgoing(reloadedA, reloadedLin).Single().Strength == RelationStrength.Deep &&
              CharacterModel.Outgoing(reloadedA, reloadedLin).Single().Note == "同门相依多年",
            "CharacterWindow faction, tags, and relation category/strength/note survive disk round trip");

        // ------------------------------------------------ 2. CharacterPanel search, filter bar, min size & isolation
        var writerWin = OpenWindow(store);
        try
        {
            SelectBook(writerWin, bookA.Id);
            SetTools(writerWin, true);
            RaiseClick(Field<Button>(writerWin, "characterTab"));
            Settle(writerWin);

            var panel = Field<CharacterPanel>(writerWin, "characterHost");
            Check(panel.CharacterList.Items.Count == 4, "CharacterPanel lists all 4 characters of book A");
            Check(panel.CharacterList.ContextMenu is { Items.Count: 2 },
                "CharacterPanel keeps its 2-item context menu contract");

            panel.CharacterSearch.Text = "风灯客";
            Settle(writerWin);
            Check(panel.CharacterList.Items.Count == 1 &&
                  ((KbCard)((ListBoxItem)panel.CharacterList.Items[0]!).Tag).Id == lin.Id,
                "CharacterPanel search matches alias");

            panel.CharacterSearch.Text = "雾港新任";
            Settle(writerWin);
            Check(panel.CharacterList.Items.Count == 1 &&
                  ((KbCard)((ListBoxItem)panel.CharacterList.Items[0]!).Tag).Id == lin.Id,
                "CharacterPanel search matches summary");

            panel.CharacterSearch.Text = "黑帆帮";
            Settle(writerWin);
            Check(panel.CharacterList.Items.Count == 1 &&
                  ((KbCard)((ListBoxItem)panel.CharacterList.Items[0]!).Tag).Id == lu.Id,
                "CharacterPanel search matches faction");

            panel.CharacterSearch.Text = "守夜人";
            Settle(writerWin);
            Check(panel.CharacterList.Items.Count == 1 &&
                  ((KbCard)((ListBoxItem)panel.CharacterList.Items[0]!).Tag).Id == shen.Id,
                "CharacterPanel search matches tags");

            panel.CharacterSearch.Text = "";
            Settle(writerWin);
            var factionItem = panel.FactionFilterBox.Items.OfType<ComboBoxItem>()
                .First(item => Equals(item.Tag as string, "潮汐会"));
            panel.FactionFilterBox.SelectedItem = factionItem;
            Settle(writerWin);
            Check(panel.CharacterList.Items.Count == 2,
                "CharacterPanel faction filter narrows list to 2 characters of 潮汐会");

            var tagItem = panel.TagFilterBox.Items.OfType<ComboBoxItem>()
                .First(item => Equals(item.Tag as string, "主角"));
            panel.TagFilterBox.SelectedItem = tagItem;
            Settle(writerWin);
            Check(panel.CharacterList.Items.Count == 1 &&
                  ((KbCard)((ListBoxItem)panel.CharacterList.Items[0]!).Tag).Id == lin.Id,
                "CharacterPanel combines faction and tag filters");

            panel.ClearFilters();
            Settle(writerWin);
            Check(panel.CharacterList.Items.Count == 4, "ClearFilters restores all characters");

            // Minimum size hit-test with filter bar visible
            writerWin.Width = 760;
            writerWin.Height = 520;
            panel.CharacterList.SelectedIndex = 0;
            Settle(writerWin);
            Point delCenter = panel.DeleteButton.TranslatePoint(
                new Point(panel.DeleteButton.ActualWidth / 2, panel.DeleteButton.ActualHeight / 2), writerWin);
            var hit = writerWin.InputHitTest(delCenter) as DependencyObject;
            Check(panel.DeleteButton.IsVisible && panel.DeleteButton.IsEnabled && hit != null &&
                  (hit == panel.DeleteButton || panel.DeleteButton.IsAncestorOf(hit)) &&
                  panel.CharacterList.ActualHeight >= 40,
                "at 760x520 with faction/tag filter bar visible, DeleteButton stays hit-testable and list height >= 40");

            writerWin.Width = 1150;
            writerWin.Height = 760;
            Settle(writerWin);

            // Switching book resets filters and shows only book B's factions/tags
            panel.FactionFilterBox.SelectedItem = factionItem;
            Settle(writerWin);
            SelectBook(writerWin, bookB.Id);
            Settle(writerWin);
            Check(panel.CharacterList.Items.Count == 1 &&
                  panel.SelectedFactionFilter == null &&
                  panel.FactionFilterBox.Items.OfType<ComboBoxItem>().All(i => !Equals(i.Tag as string, "潮汐会")),
                "switching to book B clears filters and isolates book A factions/tags");

            SelectBook(writerWin, bookA.Id);
            Settle(writerWin);
        }
        finally
        {
            writerWin.Close();
            Pump();
        }

        // ------------------------------------------------ 3. CharacterGraphWindow interactions, filters, persistence & PNG export
        Book graphBook = ReadBack(store, bookA.Id)!;
        byte[] beforeGraphSessionBytes = File.ReadAllBytes(store.PathFor(graphBook));
        CharacterGraphWindow.ClearMemoryCacheForTests();

        var graphWin = new CharacterGraphWindow(graphBook, lin.Id, store.WorkspaceStatePath)
        {
            SaveRequested = () => SaveOrError(store, graphBook)
        };
        try
        {
            graphWin.Show();
            Settle(graphWin);

            // Wait briefly for initial layout to finish
            for (int i = 0; i < 40 && graphWin.LayoutRuns == 0; i++) { Wait(20); Settle(graphWin); }

            // Faction node coloring check
            Button? linBtn = graphWin.Surface.NodeButton(lin.Id);
            Button? luBtn = graphWin.Surface.NodeButton(lu.Id);
            Button? extraBtn = graphWin.Surface.NodeButton(extra.Id);
            Color linColor = ((SolidColorBrush)linBtn!.Background).Color;
            Color luColor = ((SolidColorBrush)luBtn!.Background).Color;
            Color extraColor = ((SolidColorBrush)extraBtn!.Background).Color;
            Check(linColor != luColor && linColor != extraColor,
                "nodes are coloured distinctly by faction (and unassigned uses neutral tone)");

            // Add relation directly inside CharacterGraphWindow
            RelationDialog.RichOverride = _ => new RelationEditInput(
                shen.Id, lu.Id, "宿敌", RelationCategory.Hostile, RelationStrength.Deep, "海上伏击旧怨");
            RaiseClick(graphWin.AddRelationButton);
            RelationDialog.RichOverride = null;
            Settle(graphWin);
            Check(graphWin.Surface.VisibleEdges.Count == 2 &&
                  ReadBack(store, graphBook.Id)!.Knowledge!.FindCard(shen.Id) is { } savedShen &&
                  CharacterModel.Outgoing(ReadBack(store, graphBook.Id)!, savedShen).Any(r => r.Name == "宿敌" && r.Category == RelationCategory.Hostile),
                "adding a relation directly inside CharacterGraphWindow persists to disk immediately");

            // Click/select edge & edit in place
            GraphEdge hostileEdge = graphWin.Surface.VisibleEdges.Single(e => e.Category == RelationCategory.Hostile);
            InvokePrivate(graphWin, "OnEdgeSelected", hostileEdge.Key);
            graphWin.Surface.SetSelection(null, hostileEdge.Key);
            Settle(graphWin);
            RelationDialog.RichOverride = _ => new RelationEditInput(
                shen.Id, lu.Id, "宿敌", RelationCategory.Faction, RelationStrength.Light, "转为暗中情报往来");
            InvokePrivate(graphWin, "EditRelationFromGraph", hostileEdge.Key);
            RelationDialog.RichOverride = null;
            Settle(graphWin);
            Check(graphWin.Surface.VisibleEdges.Any(e => e.Category == RelationCategory.Faction && e.Strength == RelationStrength.Light),
                "editing an edge directly in CharacterGraphWindow updates its category, strength and note");

            // Multi-criteria filtering in graph toolbar
            var factionFilter = graphWin.FactionFilterBox.Items.OfType<ComboBoxItem>()
                .First(i => Equals(i.Tag as string, "潮汐会"));
            graphWin.FactionFilterBox.SelectedItem = factionFilter;
            Settle(graphWin);
            Check(graphWin.Surface.VisibleNodes.Count == 2,
                "graph faction filter shows only 潮汐会 nodes");

            graphWin.ClearFilters();
            Settle(graphWin);
            var catFilter = graphWin.CategoryFilterBox.Items.OfType<ComboBoxItem>()
                .First(i => i.Tag is RelationCategory c && c == RelationCategory.Friendly);
            graphWin.CategoryFilterBox.SelectedItem = catFilter;
            Settle(graphWin);
            Check(graphWin.Surface.VisibleEdges.Count == 1 && graphWin.Surface.VisibleNodes.Count == 2,
                "graph relation category filter narrows visible edges and connected nodes");

            // Filter empty state + clear button recovery
            var badCombo = graphWin.TagFilterBox.Items.OfType<ComboBoxItem>()
                .First(i => Equals(i.Tag as string, "反派"));
            graphWin.TagFilterBox.SelectedItem = badCombo;
            Settle(graphWin);
            Check(graphWin.Surface.VisibleNodes.Count == 0 &&
                  Field<Border>(graphWin, "filterEmptyOverlay").Visibility == Visibility.Visible &&
                  !graphWin.ExportPngButton.IsEnabled,
                "conflicting filters show empty overlay and disable PNG export");
            graphWin.ClearFilters();
            Settle(graphWin);
            Check(graphWin.Surface.VisibleNodes.Count == 4 && graphWin.ExportPngButton.IsEnabled,
                "ClearFilters restores full graph and PNG export");

            // Export PNG (full & filtered)
            string fullPng = Path.Combine(caseRoot, "exports", "full-graph.png");
            graphWin.ChooseExportPath = _ => fullPng;
            RaiseClick(graphWin.ExportPngButton);
            Settle(graphWin);
            int pxW = 0, pxH = 0;
            bool validPng = File.Exists(fullPng) && IsValidNonEmptyPng(fullPng, out pxW, out pxH);
            Check(validPng && pxW >= 640 && pxH >= 300,
                $"Export PNG produces a crisp high-resolution PNG ({pxW}x{pxH})");

            // Delete relation cancellation & lock rollback, then real delete
            GraphEdge editedEdge = graphWin.Surface.VisibleEdges.Single(e => e.Category == RelationCategory.Faction);
            graphWin.ConfirmDelete = _ => false;
            InvokePrivate(graphWin, "DeleteRelationFromGraph", editedEdge.Key);
            Settle(graphWin);
            Check(graphWin.Surface.VisibleEdges.Count == 2, "cancelling relation deletion in graph keeps the edge");

            graphWin.ConfirmDelete = _ => true;
            using (var locked = new FileStream(store.PathFor(graphBook), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                InvokePrivate(graphWin, "DeleteRelationFromGraph", editedEdge.Key);
                Settle(graphWin);
                Check(graphWin.Surface.VisibleEdges.Count == 2,
                    "failed graph relation deletion rolls back the in-memory knowledge base");
            }
            InvokePrivate(graphWin, "DeleteRelationFromGraph", editedEdge.Key);
            Settle(graphWin);
            Check(graphWin.Surface.VisibleEdges.Count == 1 &&
                  ReadBack(store, graphBook.Id)!.Knowledge!.FindCard(shen.Id)!.Values.All(v => (v.References?.Count ?? 0) == 0),
                "confirmed relation deletion inside graph persists to disk");

            // Three-language live switch on CharacterGraphWindow
            L.ClearMissingKeys();
            L.Set("ja-JP");
            Settle(graphWin);
            Check(Equals(graphWin.AddRelationButton.Content, L.T("G.AddRelation")) &&
                  Equals(graphWin.ExportPngButton.Content, L.T("G.ExportPng")),
                "CharacterGraphWindow switches button labels to Japanese");
            L.Set("en-US");
            Settle(graphWin);
            Check(Equals(graphWin.AddRelationButton.Content, L.T("G.AddRelation")) &&
                  Equals(graphWin.ExportPngButton.Content, L.T("G.ExportPng")),
                "CharacterGraphWindow switches button labels to English");
            L.Set("zh-CN");
            Settle(graphWin);
            Check(L.MissingKeys.Count == 0, "Task 16 three-language switches leave zero missing keys");
        }
        finally
        {
            RelationDialog.RichOverride = null;
            graphWin.Close();
            Pump();
        }

        // ------------------------------------------------ 4. Layout drag/pin persistence across cold restart without touching book JSON
        Book readOnlyGraphBook = ReadBack(store, bookA.Id)!;
        byte[] bookBytesBeforeDrag = File.ReadAllBytes(store.PathFor(readOnlyGraphBook));
        CharacterGraphWindow.ClearMemoryCacheForTests();

        var dragWin = new CharacterGraphWindow(readOnlyGraphBook, null, store.WorkspaceStatePath);
        Point movedTarget = new(812, 345);
        try
        {
            dragWin.Show();
            Settle(dragWin);
            dragWin.Surface.MoveNode(lin.Id, movedTarget);
            InvokePrivate(dragWin, "OnNodeMoved", lin.Id, movedTarget);
            dragWin.Surface.SetViewport(1.25, new Vector(42, -18));
            InvokePrivate(dragWin, "OnViewChanged");
            Settle(dragWin);
        }
        finally
        {
            dragWin.Close();
            Pump();
        }

        Check(File.ReadAllBytes(store.PathFor(readOnlyGraphBook)).SequenceEqual(bookBytesBeforeDrag),
            "dragging/pinning/closing graph without editing relations never modifies book JSON bytes");

        // Clear static memory cache to simulate full app restart, and also open+close WriterWindow
        // to prove WriterWindow shutdown does not clobber persisted graph layout!
        CharacterGraphWindow.ClearMemoryCacheForTests();
        var hostWin = OpenWindow(store);
        try
        {
            SelectBook(hostWin, readOnlyGraphBook.Id);
            Settle(hostWin);
        }
        finally
        {
            hostWin.Close();
            Pump();
        }

        var restartedGraph = new CharacterGraphWindow(readOnlyGraphBook, null, store.WorkspaceStatePath);
        try
        {
            restartedGraph.Show();
            Settle(restartedGraph);
            Point restoredPos = restartedGraph.Surface.PositionOf(lin.Id);
            var pinnedSet = Field<HashSet<Guid>>(restartedGraph, "pinned");
            Check(Math.Abs(restoredPos.X - movedTarget.X) < 0.5 &&
                  Math.Abs(restoredPos.Y - movedTarget.Y) < 0.5 &&
                  pinnedSet.Contains(lin.Id) &&
                  Math.Abs(restartedGraph.Surface.Zoom - 1.25) < 0.02,
                $"restarted CharacterGraphWindow restores pinned node position ({restoredPos.X:F0},{restoredPos.Y:F0}) and zoom ({restartedGraph.Surface.Zoom:F2}) even after WriterWindow restart");
        }
        finally
        {
            restartedGraph.Close();
            Pump();
        }

        _ = beforeGraphSessionBytes;
    }

    private static bool IsValidNonEmptyPng(string path, out int width, out int height)
    {
        width = 0;
        height = 0;
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length < 24 ||
            bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47)
            return false;

        using var stream = File.OpenRead(path);
        var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapFrame frame = decoder.Frames[0];
        width = frame.PixelWidth;
        height = frame.PixelHeight;
        int stride = width * 4;
        byte[] pixels = new byte[height * stride];
        frame.CopyPixels(pixels, stride, 0);
        uint first = BitConverter.ToUInt32(pixels, 0);
        for (int i = 4; i + 3 < pixels.Length; i += 64)
        {
            if (BitConverter.ToUInt32(pixels, i) != first) return true;
        }
        return false;
    }
}

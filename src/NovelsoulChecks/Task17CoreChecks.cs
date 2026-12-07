using System.Text.Json;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Phase 5 (DSH-Task-17) core checks: default codex folders &amp; system protection, nested folder
/// CRUD &amp; cycle prevention, zero-loss legacy memo routing &amp; JSON null-omission, 7-kind template
/// deep copy &amp; round-trip persistence, search matching, and strict per-book isolation.
/// </summary>
public static class Task17CoreChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string folder = Path.Combine(root, "task17");
        Directory.CreateDirectory(folder);
        var store = new BookStore(Path.Combine(folder, "Books"));

        // ------------------------------------------------ 1. Legacy memo zero-loss & JSON null omission
        var legacyBook = new Book { Title = "设定集甲书·旧便签" };
        Memo oldIdea = MemoModel.New(legacyBook, "旧灵感", "无文件夹与结构字段的传统便签", "sakura");
        store.Save(legacyBook);

        string rawJson = File.ReadAllText(store.PathFor(legacyBook));
        using (var doc = JsonDocument.Parse(rawJson))
        {
            check(!doc.RootElement.TryGetProperty("CodexFolders", out _),
                "plain book without folder edits omits CodexFolders in JSON");
            var rawMemo = doc.RootElement.GetProperty("Memos").EnumerateArray().Single();
            check(!rawMemo.TryGetProperty("FolderId", out _) &&
                  !rawMemo.TryGetProperty("Structure", out _),
                "plain memo omits FolderId and Structure in JSON");
        }

        // ------------------------------------------------ 2. Default folders, protection & nested CRUD
        List<CodexFolder> folders = CodexRules.EnsureDefaultFolders(legacyBook);
        CodexFolder? charsFolder = CodexRules.FindSystemFolder(folders, CodexRules.CharactersKey);
        CodexFolder? ideasFolder = CodexRules.FindSystemFolder(folders, CodexRules.IdeasKey);
        CodexFolder? factionsFolder = CodexRules.FindSystemFolder(folders, CodexRules.FactionsKey);
        check(folders.Count == 5 && charsFolder != null && ideasFolder != null && factionsFolder != null,
            "EnsureDefaultFolders creates the 5 default codex folders");

        MemoRow oldRow = MemoModel.List(legacyBook, "").Single(r => r.Id == oldIdea.Id);
        check(CodexRules.MemoBelongsToFolder(folders, oldRow, ideasFolder!),
            "legacy memo with FolderId == null automatically belongs to Ideas folder");

        check(!CodexRules.DeleteFolder(legacyBook, charsFolder!.Id) &&
              !CodexRules.DeleteFolder(legacyBook, ideasFolder!.Id) &&
              CodexRules.CreateFolder(legacyBook, "非法角色子夹", charsFolder.Id) == null &&
              !CodexRules.MoveMemoToFolder(legacyBook, oldIdea.Id, charsFolder.Id),
            "protected system folders cannot be deleted and Characters folder rejects memo placement");

        CodexFolder? sect = CodexRules.CreateFolder(legacyBook, "青云宗", factionsFolder!.Id);
        CodexFolder? innerPeak = CodexRules.CreateFolder(legacyBook, "内门七峰", sect!.Id);
        Memo sectNote = MemoModel.New(legacyBook, "宗门戒律", "不得私斗");
        Memo peakNote = MemoModel.New(legacyBook, "主峰剑阵", "七星归元");
        check(CodexRules.MoveMemoToFolder(legacyBook, sectNote.Id, sect.Id) &&
              CodexRules.MoveMemoToFolder(legacyBook, peakNote.Id, innerPeak!.Id) &&
              sectNote.FolderId == sect.Id && peakNote.FolderId == innerPeak.Id,
            "nested subfolders can be created and memos moved into them");

        check(CodexRules.RenameFolder(legacyBook, innerPeak!.Id, "内门九峰") &&
              CodexRules.FindFolder(legacyBook, innerPeak.Id)?.Name == "内门九峰",
            "custom subfolder can be renamed");

        // Cycle prevention in MoveFolder
        check(!CodexRules.MoveFolder(legacyBook, sect.Id, sect.Id) &&
              !CodexRules.MoveFolder(legacyBook, sect.Id, innerPeak.Id),
            "MoveFolder rejects self-loops and descendant cycles");

        // Deleting parent custom folder safely migrates all descendant memos back to Ideas (FolderId == null)
        check(CodexRules.DeleteFolder(legacyBook, sect.Id) &&
              CodexRules.FindFolder(legacyBook, sect.Id) == null &&
              CodexRules.FindFolder(legacyBook, innerPeak.Id) == null &&
              sectNote.FolderId == null && peakNote.FolderId == null,
            "deleting a custom folder removes its subtree and migrates all memos safely to Ideas");

        // ------------------------------------------------ 3. StructuralProblem cycle & bad-data checks
        var selfLoopBook = new Book { Title = "自环测试" };
        var loopFolder = new CodexFolder { Name = "自环夹" };
        loopFolder.ParentId = loopFolder.Id;
        selfLoopBook.CodexFolders = new List<CodexFolder> { loopFolder };
        check(CodexRules.StructuralProblem(selfLoopBook) != null,
            "CodexRules.StructuralProblem rejects self-loop folder");

        var twoHopBook = new Book { Title = "双跳环测试" };
        var fa = new CodexFolder { Name = "甲夹" };
        var fb = new CodexFolder { Name = "乙夹", ParentId = fa.Id };
        fa.ParentId = fb.Id;
        twoHopBook.CodexFolders = new List<CodexFolder> { fa, fb };
        check(CodexRules.StructuralProblem(twoHopBook) != null,
            "CodexRules.StructuralProblem rejects A->B->A folder cycle");

        var treeCycleBook = new Book { Title = "树环测试" };
        var tn1 = new CodexTreeNode { Label = "一" };
        var tn2 = new CodexTreeNode { Label = "二", ParentId = tn1.Id };
        tn1.ParentId = tn2.Id;
        treeCycleBook.EnsureMemos().Add(new Memo
        {
            Title = "坏导图",
            Structure = new CodexStructure { Kind = CodexTemplateKind.MindMap, Nodes = new() { tn1, tn2 } }
        });
        check(CodexRules.StructuralProblem(treeCycleBook) != null,
            "CodexRules.StructuralProblem rejects cyclic tree nodes");

        // ------------------------------------------------ 4. All 7 structural templates deep copy, edit & round-trip
        check(CodexTemplateCatalog.All.Count == 7,
            "CodexTemplateCatalog provides all 7 structural templates");

        var tplBook = new Book { Title = "模板全集书" };
        CodexRules.EnsureDefaultFolders(tplBook);
        CodexFolder worldFolder = CodexRules.FindSystemFolder(tplBook.CodexFolders, CodexRules.WorldKey)!;

        Memo mText = CodexTemplateCatalog.Instantiate("text", tplBook, worldFolder.Id, "世界法则");
        Memo mMind1 = CodexTemplateCatalog.Instantiate("mindmap", tplBook, worldFolder.Id, "主线导图一");
        Memo mMind2 = CodexTemplateCatalog.Instantiate("mindmap", tplBook, worldFolder.Id, "主线导图二");
        Memo mOrg = CodexTemplateCatalog.Instantiate("orgchart", tplBook, worldFolder.Id, "宗门架构");
        Memo mFamily = CodexTemplateCatalog.Instantiate("familytree", tplBook, worldFolder.Id, "沈氏族谱");
        Memo mDiagram = CodexTemplateCatalog.Instantiate("relation", tplBook, worldFolder.Id, "势力博弈");
        Memo mTimeline = CodexTemplateCatalog.Instantiate("timeline", tplBook, worldFolder.Id, "编年史");
        Memo mTable = CodexTemplateCatalog.Instantiate("stattable", tplBook, worldFolder.Id, "境界等级表");

        // Deep copy isolation check
        var ids1 = mMind1.Structure!.Nodes!.Select(n => n.Id).ToHashSet();
        var ids2 = mMind2.Structure!.Nodes!.Select(n => n.Id).ToHashSet();
        check(mText.Structure == null && ids1.Count > 0 && !ids1.Overlaps(ids2),
            "instantiating the same template twice produces independent deep-copied Guids");

        // Mutate each structure
        mMind1.Structure.Nodes!.Add(new CodexTreeNode { ParentId = mMind1.Structure.Nodes[0].Id, Label = "隐藏伏笔分支", Note = "终局回收" });
        mOrg.Structure!.Nodes!.Add(new CodexTreeNode { ParentId = mOrg.Structure.Nodes[0].Id, Label = "暗影卫", RoleTitle = "统领" });
        KbCard linkedHero = CharacterModel.Create(tplBook, "沈砚");
        mFamily.Structure!.Nodes![0].LinkedCardId = linkedHero.Id;
        var extraNode = new CodexDiagramNode { Label = "北方学派", Group = "中立", X = 510, Y = 260 };
        mDiagram.Structure!.DiagramNodes!.Add(extraNode);
        mDiagram.Structure.DiagramEdges!.Add(new CodexDiagramEdge
        {
            SourceId = extraNode.Id,
            TargetId = mDiagram.Structure.DiagramNodes[0].Id,
            Label = "秘密援助",
            Category = RelationCategory.Friendly
        });
        mTimeline.Structure!.Events!.Add(new CodexTimelineEvent { TimeLabel = "终章", Title = "潮汐平息", Description = "海雾散尽", Order = 3 });
        mTable.Structure!.Columns!.Add("代表功法");
        foreach (List<string> row in mTable.Structure.Rows!) row.Add("青冥剑诀");
        mTable.Structure.Rows.Add(new List<string> { "四阶 · 归真", "剑意通神", "千年", "渡劫", "太虚剑经" });

        store.Save(tplBook);
        Book reloadedTpl = store.Load(new List<string>()).Single(b => b.Id == tplBook.Id);

        check(MemoModel.Find(reloadedTpl, mMind1.Id)?.Structure?.Nodes?.Any(n => n.Label == "隐藏伏笔分支") == true &&
              MemoModel.Find(reloadedTpl, mOrg.Id)?.Structure?.Nodes?.Any(n => n.RoleTitle == "统领") == true &&
              MemoModel.Find(reloadedTpl, mFamily.Id)?.Structure?.Nodes?[0].LinkedCardId == linkedHero.Id &&
              MemoModel.Find(reloadedTpl, mDiagram.Id)?.Structure?.DiagramEdges?.Any(e => e.Label == "秘密援助") == true &&
              MemoModel.Find(reloadedTpl, mTimeline.Id)?.Structure?.Events?.Any(ev => ev.Title == "潮汐平息") == true &&
              MemoModel.Find(reloadedTpl, mTable.Id)?.Structure?.Rows?.Any(r => r.Contains("太虚剑经")) == true,
            "all 7 structural templates persist and reload with 100% fidelity after edits");

        // Search inside structure text
        check(MemoModel.List(reloadedTpl, "隐藏伏笔分支").Any(r => r.Id == mMind1.Id) &&
              MemoModel.List(reloadedTpl, "太虚剑经").Any(r => r.Id == mTable.Id) &&
              MemoModel.List(reloadedTpl, "秘密援助").Any(r => r.Id == mDiagram.Id),
            "MemoModel.List search matches text inside structured template nodes, edges, and table cells");

        // ------------------------------------------------ 5. Per-book isolation
        var bookB = new Book { Title = "设定集乙书" };
        CodexRules.EnsureDefaultFolders(bookB);
        CodexFolder bCustom = CodexRules.CreateFolder(bookB, "乙书专属夹")!;
        Memo bMind = CodexTemplateCatalog.Instantiate("mindmap", bookB, bCustom.Id, "乙书独立导图");
        store.Save(bookB);

        List<Book> both = store.Load(new List<string>());
        Book checkA = both.Single(b => b.Id == tplBook.Id);
        Book checkB = both.Single(b => b.Id == bookB.Id);
        check(checkA.CodexFolders!.All(f => f.Name != "乙书专属夹") &&
              MemoModel.Active(checkA).All(m => m.Id != bMind.Id) &&
              checkB.CodexFolders!.Any(f => f.Name == "乙书专属夹") &&
              MemoModel.Active(checkB).Single().Id == bMind.Id,
            "codex folders, entries, and templates stay strictly isolated between books");
    }
}

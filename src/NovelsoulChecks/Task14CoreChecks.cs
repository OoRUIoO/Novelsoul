using System.Text.Json;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Phase 2 (DSH-Task-14) core checks: floral-notepaper colour palettes, null-omission for default
/// paper colour, colour filtering + text search, legacy setting immunity, structural validation
/// against invalid colours, and strict per-book isolation.
/// </summary>
public static class Task14CoreChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string folder = Path.Combine(root, "task14");
        Directory.CreateDirectory(folder);
        var store = new BookStore(Path.Combine(folder, "Books"));

        // ------------------------------------------------ 1. Palette & normalization
        check(MemoColors.All.Count == 6 && MemoColors.Default.Key == "paper",
            "MemoColors provides six soft stationery paper palettes starting with paper");
        check(MemoColors.Normalize(null) == null &&
              MemoColors.Normalize("") == null &&
              MemoColors.Normalize("paper") == null &&
              MemoColors.Normalize(" SAKURA ") == "sakura",
            "MemoColors normalizes blank/paper to null and trims/lowercases valid colour keys");
        check(MemoColors.IsValid(null) && MemoColors.IsValid("sakura") && !MemoColors.IsValid("neon-green"),
            "MemoColors validates known colour keys and rejects unknown keys");

        // ------------------------------------------------ 2. Default paper omits ColorKey in JSON
        var bookA = new Book { Title = "花笺甲书" };
        Memo plainMemo = MemoModel.New(bookA, "素笺灵感", "默认素笺不写多余字段");
        Memo sakuraMemo = MemoModel.New(bookA, "樱粉灵感", "角色相遇场景", "sakura");
        Memo sageMemo = MemoModel.New(bookA, "青竹灵感", "林间伏笔", "sage");
        bookA.Entries.Add(new Entry { Kind = "设定·地点", Title = "旧港口", Text = "旧设定的港湾" });
        store.Save(bookA);

        string jsonA = File.ReadAllText(store.PathFor(bookA));
        using (var doc = JsonDocument.Parse(jsonA))
        {
            var memosArray = doc.RootElement.GetProperty("Memos").EnumerateArray().ToList();
            var rawPlain = memosArray.Single(e => e.GetProperty("Id").GetGuid() == plainMemo.Id);
            var rawSakura = memosArray.Single(e => e.GetProperty("Id").GetGuid() == sakuraMemo.Id);
            check(!rawPlain.TryGetProperty("ColorKey", out _) &&
                  rawSakura.GetProperty("ColorKey").GetString() == "sakura",
                "default paper omits ColorKey from JSON while custom paper persists ColorKey");
        }

        var reloadedA = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
        check(MemoModel.Find(reloadedA, plainMemo.Id)?.ColorKey == null &&
              MemoModel.Find(reloadedA, sakuraMemo.Id)?.ColorKey == "sakura" &&
              MemoModel.Find(reloadedA, sageMemo.Id)?.ColorKey == "sage",
            "memo paper colours survive save and reload");

        // ------------------------------------------------ 3. SetColor & legacy immunity
        Guid legacyId = reloadedA.Entries.Single(e => e.Kind == "设定·地点").Id;
        check(!MemoModel.SetColor(reloadedA, legacyId, "mist") &&
              !MemoModel.SetColor(reloadedA, sakuraMemo.Id, "invalid-colour"),
            "SetColor rejects legacy entries and invalid colour keys");
        check(MemoModel.SetColor(reloadedA, plainMemo.Id, "apricot") &&
              MemoModel.Find(reloadedA, plainMemo.Id)?.ColorKey == "apricot",
            "SetColor updates an active memo's colour");
        check(MemoModel.SetColor(reloadedA, plainMemo.Id, "paper") &&
              MemoModel.Find(reloadedA, plainMemo.Id)?.ColorKey == null,
            "setting paper colour resets ColorKey back to null");

        // ------------------------------------------------ 4. Colour + query filtering
        var allRows = MemoModel.List(reloadedA, "");
        var sakuraRows = MemoModel.List(reloadedA, "", colorFilter: "sakura");
        var paperRows = MemoModel.List(reloadedA, "", colorFilter: "paper");
        var combinedRows = MemoModel.List(reloadedA, "林间", colorFilter: "sage");
        check(allRows.Count == 4 &&
              sakuraRows.Count == 1 && sakuraRows[0].Id == sakuraMemo.Id &&
              paperRows.Count == 2 && paperRows.Any(r => r.Id == plainMemo.Id) && paperRows.Any(r => r.Id == legacyId) &&
              combinedRows.Count == 1 && combinedRows[0].Id == sageMemo.Id,
            "MemoModel.List combines colour filter and keyword query accurately");

        // ------------------------------------------------ 5. Structural validation & book isolation
        var corruptBook = new Book { Title = "坏色卡测试" };
        corruptBook.EnsureMemos().Add(new Memo { Title = "异常色", Text = "内容", ColorKey = "unknown-palette" });
        check(MemoModel.StructuralProblem(corruptBook) != null,
            "MemoModel.StructuralProblem rejects invalid ColorKey values");

        var bookB = new Book { Title = "花笺乙书" };
        Memo bMemo = MemoModel.New(bookB, "乙书灵感", "独立故事线", "mist");
        store.Save(bookB);

        var loadedList = store.Load(new List<string>());
        var checkA = loadedList.Single(b => b.Id == bookA.Id);
        var checkB = loadedList.Single(b => b.Id == bookB.Id);
        check(MemoModel.Active(checkA).All(m => m.Id != bMemo.Id) &&
              MemoModel.Active(checkB).Single().ColorKey == "mist",
            "memos and paper colours stay strictly isolated between books");
    }
}

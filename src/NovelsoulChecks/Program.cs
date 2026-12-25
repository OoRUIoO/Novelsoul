using Novelsoul;
using System.Text.Json;
using System.Text.Json.Nodes;

if (args.Length >= 2 && string.Equals(args[0], "--seed-shelf", StringComparison.OrdinalIgnoreCase))
{
    bool overwrite = args.Any(a => string.Equals(a, "--overwrite", StringComparison.OrdinalIgnoreCase));
    var seedStore = new BookStore(args[1]);
    int added = BuiltInShowcaseBooks.SeedShelf(seedStore, overwriteExisting: overwrite);
    Console.WriteLine($"Seeded {added} showcase book(s) into {seedStore.Root}");
    return;
}

var root = Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"));
var store = new BookStore(root);
void Check(bool ok, string name) { if (!ok) throw new Exception("FAIL: " + name); Console.WriteLine("PASS: " + name); }
var a = new Book { Title = "甲书", Entries = new() { new Entry { Kind = "设定·角色", Title = "主角", Text = "甲书独有设定\n第二行" } } };
var b = new Book { Title = "乙书", Entries = new() { new Entry { Text = "乙书章节" } } };
store.Save(a); store.Save(b);
var errors = new List<string>(); var read = store.Load(errors);
Check(errors.Count == 0 && read.Count == 2, "load two independent books");
var preferencesPath = Path.Combine(root, "settings.json");
File.WriteAllText(preferencesPath, "{\"language\":\"ja-JP\"}");
errors.Clear(); read = store.Load(errors);
Check(errors.Count == 0 && read.Count == 2 && File.ReadAllText(preferencesPath) == "{\"language\":\"ja-JP\"}",
    "preferences beside books are ignored without modifying preferences or manuscripts");
Check(read.Single(x => x.Id == a.Id).Entries[0].Text == "甲书独有设定\n第二行", "Chinese and newline round trip");
a.Title = "甲书改名"; a.Entries[0].Text = "新正文"; store.Save(a);
Check(File.Exists(store.PathFor(a) + ".bak"), "last successful save backup exists");
var backup = JsonSerializer.Deserialize<Book>(File.ReadAllText(store.PathFor(a) + ".bak"))!;
Check(backup.Entries[0].Text == "甲书独有设定\n第二行", "backup holds previous content");
read = store.Load(errors);
Check(read.Single(x => x.Id == b.Id).Entries[0].Text == "乙书章节", "saving A does not modify B");
Check(read.Single(x => x.Id == a.Id).Title == "甲书改名", "rename retains stable identity");
using (var locked = new FileStream(store.PathFor(a), FileMode.Open, FileAccess.Read, FileShare.None))
{
    a.Entries[0].Text = "未保存的内容";
    bool failed = false; try { store.Save(a); } catch (IOException) { failed = true; }
    Check(failed && a.Entries[0].Text == "未保存的内容", "failed save keeps in-memory text");
}
Check(store.Load(errors).Single(x => x.Id == a.Id).Entries[0].Text == "新正文", "failed save preserves last disk content");
File.WriteAllText(Path.Combine(root, Guid.NewGuid().ToString("N") + ".json"), "broken data");
errors.Clear(); read = store.Load(errors);
Check(errors.Count == 1 && read.Count == 2, "corrupt file reported without losing healthy books");
var importPath = Path.Combine(root, "第二章.txt");
var chapterBody = "风从城门外吹来。\r\n他点亮火把。";
File.WriteAllText(importPath, chapterBody, new System.Text.UTF8Encoding(true));
var imported = ManuscriptText.ReadChapter(importPath);
Check(imported.Title == "第二章" && imported.Text == chapterBody && imported.Kind == "章节",
    "UTF-8 BOM import preserves chapter title and multiline text");
var badPath = Path.Combine(root, "invalid.txt");
File.WriteAllBytes(badPath, new byte[] { 0xC3, 0x28 });
bool rejected = false;
try { ManuscriptText.ReadChapter(badPath); }
catch (System.Text.DecoderFallbackException) { rejected = true; }
Check(rejected, "malformed UTF-8 is rejected");

var first = new Entry { Title = "第一章", Text = "起点" };
var setting = new Entry { Kind = "设定·角色", Title = "游侠", Text = "HIDDEN SETTING" };
var manuscript = new Book { Title = "导入测试", Entries = new() { first, setting, imported } };
store.Save(manuscript);
var reloaded = new BookStore(root).Load(new()).Single(book => book.Id == manuscript.Id);
Check(reloaded.Entries.Select(entry => entry.Id).SequenceEqual(new[] { first.Id, setting.Id, imported.Id }),
    "imported chapter survives reload without replacing existing entries");
Check(reloaded.Entries.Where(entry => ManuscriptText.Matches(entry, "hidden")).Single().Id == setting.Id &&
    reloaded.Entries.Where(entry => ManuscriptText.Matches(entry, "第二章")).Single().Id == imported.Id,
    "search finds body and title in the selected book's entries");
var exportPath = Path.Combine(root, "整本.txt");
ManuscriptText.WriteExport(exportPath, ManuscriptText.FormatBook(reloaded.Entries));
var newline = Environment.NewLine;
Check(File.ReadAllText(exportPath) == $"第一章{newline}起点{newline}{newline}第二章{newline}{chapterBody}",
    "whole book export preserves order and Chinese text and excludes settings");

var externalFolder = Path.Combine(Path.GetDirectoryName(root)!, "backup-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(externalFolder);
var bookBackup = Path.Combine(externalFolder, "小说.novelsoul.json");
store.ExportBackup(reloaded, bookBackup);
var restoredBook = BookStore.ReadBackup(bookBackup);
Check(restoredBook.Id == manuscript.Id && restoredBook.Entries[1].Id == setting.Id &&
    restoredBook.Entries[2].Text == chapterBody, "single-book backup retains IDs, settings, and Chinese text");

var oldBackupBytes = File.ReadAllBytes(bookBackup);
try { store.ExportBackup(b, bookBackup); throw new Exception("Unexpected overwrite"); }
catch (IOException) { }
Check(File.ReadAllBytes(bookBackup).SequenceEqual(oldBackupBytes), "backup export cannot overwrite an existing file");

var earlier = reloaded.AdjacentChapter(reloaded.Entries[2], -1);
Check(earlier?.Id == first.Id, "chapter movement skips settings");
reloaded.SwapChapters(reloaded.Entries[2], earlier!);
store.Save(reloaded);
var reordered = store.Load(new()).Single(book => book.Id == manuscript.Id);
Check(reordered.Entries.Select(entry => entry.Id).SequenceEqual(new[] { imported.Id, setting.Id, first.Id }) &&
    ManuscriptText.FormatBook(reordered.Entries).StartsWith("第二章" + newline, StringComparison.Ordinal),
    "chapter move persists after reload and determines whole-book export order");

string snapshot = store.RestoreBackup(restoredBook, replaceExisting: true)!;
Check(store.Load(new()).Single(book => book.Id == manuscript.Id).Entries[0].Id == first.Id &&
    BookStore.ReadBackup(snapshot).Entries[0].Id == imported.Id &&
    store.Load(new()).Single(book => book.Id == b.Id).Entries[0].Text == "乙书章节",
    "restore replaces only matching book and retains a separate pre-restore snapshot");
try { store.RestoreBackup(restoredBook, replaceExisting: false); throw new Exception("Unexpected overwrite"); }
catch (IOException) { }
Check(store.Load(new()).Single(book => book.Id == manuscript.Id).Entries[0].Id == first.Id,
    "restore as new refuses to overwrite an existing book");
var otherStore = new BookStore(Path.Combine(externalFolder, "EmptyBooks"));
otherStore.RestoreBackup(restoredBook, replaceExisting: false);
Check(otherStore.Load(new()).Single().Id == restoredBook.Id, "restore imports a missing book with its original ID");

var invalid = new Book { Title = "无效", Entries = new() { first, first } };
var invalidPath = Path.Combine(externalFolder, "invalid.json");
File.WriteAllText(invalidPath, JsonSerializer.Serialize(invalid));
bool invalidRejected = false;
try { BookStore.ReadBackup(invalidPath); }
catch (InvalidDataException) { invalidRejected = true; }
Check(invalidRejected, "backup with duplicate entry IDs is rejected");
File.WriteAllText(invalidPath, """{"Title":"没有编号"}""");
invalidRejected = false;
try { BookStore.ReadBackup(invalidPath); }
catch (JsonException) { invalidRejected = true; }
Check(invalidRejected, "backup missing required fields is rejected");
invalid.SchemaVersion = 7; // 1..6 are read: 6 adds memos and explicit character markers (day16).
            // 1 is the sixth-generation layout; 2 adds knowledge, 3 the map, 4 terrain, 5 template records.
invalid.Entries = new() { first };
File.WriteAllText(invalidPath, JsonSerializer.Serialize(invalid));
invalidRejected = false;
try { BookStore.ReadBackup(invalidPath); }
catch (InvalidDataException) { invalidRejected = true; }
Check(invalidRejected, "unsupported backup schema is rejected");

// ===== Knowledge base: model, storage, upgrade, backup, and failure paths =====
var kbRoot = Path.Combine(AppContext.BaseDirectory, "test-data", "kb-" + Guid.NewGuid().ToString("N"));
var kbStore = new BookStore(kbRoot);
var chapterEntry = new Entry { Kind = "章节", Title = "第一章 山门", Text = "原文不可改" };
var legacyEntry = new Entry { Kind = "设定·角色", Title = "旧设定", Text = "旧设定的原文" };
var kbBook = new Book { Title = "玄幻测试", Entries = new() { chapterEntry, legacyEntry } };
kbStore.Save(kbBook);
string versionOneJson = File.ReadAllText(kbStore.PathFor(kbBook));
using (var versionOneDoc = JsonDocument.Parse(versionOneJson))
{
    var rootElement = versionOneDoc.RootElement;
    Check(rootElement.GetProperty("SchemaVersion").GetInt32() == 1 &&
        (!rootElement.TryGetProperty("Knowledge", out var knowledge) || knowledge.ValueKind == JsonValueKind.Null),
        "book without knowledge saves as version 1 with no knowledge payload");
}
Check(kbStore.LastUpgradeBackup == null, "ordinary version 1 save creates no upgrade snapshot");

var roleType = new KbType { Name = "角色", Description = "出场人物" };
var levelField = new KbField
{
    Name = "魂力等级", Kind = KbFieldKind.Number, Required = true,
    Unit = "级", Min = 0, Max = 99, Decimals = 1
};
var soulReference = new KbField { Name = "武魂", Kind = KbFieldKind.Reference, Required = true };
var roleNote = new KbField { Name = "备注", Kind = KbFieldKind.Multiline };
roleType.Fields.AddRange(new[] { levelField, soulReference, roleNote });

var soulType = new KbType { Name = "武魂" };
var effectReference = new KbField { Name = "附带效果", Kind = KbFieldKind.Reference, Multiple = true };
var soulDescription = new KbField { Name = "外观", Kind = KbFieldKind.SingleLine };
soulType.Fields.AddRange(new[] { effectReference, soulDescription });

var effectType = new KbType { Name = "效果" };
var effectDescription = new KbField { Name = "说明", Kind = KbFieldKind.Multiline };
effectType.Fields.Add(effectDescription);

soulReference.TargetTypeId = soulType.Id;
effectReference.TargetTypeId = effectType.Id;

var effectA = new KbCard { TypeId = effectType.Id, Title = "爆裂", Notes = "火属性范围伤害" };
var effectB = new KbCard { TypeId = effectType.Id, Title = "灼烧", Notes = "持续伤害" };
var soulA = new KbCard
{
    TypeId = soulType.Id, Title = "赤炎", Notes = "主角武魂",
    Values = { new KbValue { FieldId = effectDescription.Id, Text = "释放时带出火星" },
        new KbValue { FieldId = effectReference.Id, References = new() { effectA.Id, effectB.Id } } }
};
var soulB = new KbCard
{
    TypeId = soulType.Id, Title = "玄冰", Notes = "配角武魂",
    Values = { new KbValue { FieldId = effectReference.Id, References = new() { effectB.Id } } }
};
var roleA = new KbCard
{
    TypeId = roleType.Id, Title = "林尘", Notes = "主角",
    Values =
    {
        new KbValue { FieldId = levelField.Id, Text = "9.5", Number = 9.5m },
        new KbValue { FieldId = soulReference.Id, References = new() { soulA.Id } },
        new KbValue { FieldId = roleNote.Id, Text = "第一卷登场" }
    },
    Sources =
    {
        new KbSource { EntryId = chapterEntry.Id, Kind = chapterEntry.Kind, Title = chapterEntry.Title, Text = chapterEntry.Text },
        new KbSource { EntryId = legacyEntry.Id, Kind = legacyEntry.Kind, Title = legacyEntry.Title, Text = legacyEntry.Text }
    }
};
var roleB = new KbCard
{
    TypeId = roleType.Id, Title = "苏晚", Notes = "同门",
    Values =
    {
        new KbValue { FieldId = levelField.Id, Text = "3", Number = 3m },
        new KbValue { FieldId = soulReference.Id, References = new() { soulA.Id } }
    }
};
var kb = new KnowledgeBase();
kb.Types.AddRange(new[] { roleType, soulType, effectType });
kb.Cards.AddRange(new[] { effectA, effectB, soulA, soulB, roleA, roleB });
Check(KnowledgeRules.Validate(kb).All(issue => issue.Level != KbIssueLevel.Error),
    "sample 玄幻 knowledge base passes validation");

kbBook.Knowledge = kb;
bool blockedUpgrade = false;
using (var lockedLegacy = new FileStream(kbStore.PathFor(kbBook), FileMode.Open, FileAccess.Read, FileShare.None))
{
    try { kbStore.Save(kbBook); } catch (IOException) { blockedUpgrade = true; }
}
Check(blockedUpgrade && kbBook.SchemaVersion == 1 && ReferenceEquals(kbBook.Knowledge, kb) &&
    File.ReadAllText(kbStore.PathFor(kbBook)) == versionOneJson &&
    !Directory.EnumerateFiles(kbRoot, "*.before-kb-v1-*.bak").Any(),
    "failed upgrade keeps the original file and in-memory version before retry");
kbStore.Save(kbBook);
Check(kbBook.SchemaVersion == 2, "first knowledge save writes explicit version 2");
string upgradeSnapshot = kbStore.LastUpgradeBackup!;
Check(File.Exists(upgradeSnapshot) && File.ReadAllText(upgradeSnapshot) == versionOneJson,
    "first knowledge save keeps a byte-identical pre-upgrade version 1 copy");

var loadedKbBook = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
var loadedKb = loadedKbBook.Knowledge!;
Check(loadedKb.Types.Count == 3 && loadedKb.Cards.Count == 6 &&
    loadedKb.FindType(roleType.Id)?.Name == "角色" && loadedKb.FindType(soulType.Id) is not null,
    "knowledge types, fields, and cards round trip with stable IDs");
var loadedLevel = loadedKb.FindType(roleType.Id)!.Fields.Single(field => field.Id == levelField.Id);
Check(loadedLevel.Kind == KbFieldKind.Number && loadedLevel.Unit == "级" &&
    loadedLevel.Min == 0m && loadedLevel.Max == 99m && loadedLevel.Decimals == 1,
    "number metadata unit/min/max/decimals round trips");
var loadedRoleA = loadedKb.FindCard(roleA.Id)!;
Check(loadedRoleA.Values.Single(value => value.FieldId == levelField.Id).Number == 9.5m &&
    loadedRoleA.Values.Single(value => value.FieldId == soulReference.Id).References!.Single() == soulA.Id,
    "decimal 魂力 and single 武魂 reference round trip");
var loadedSoulA = loadedKb.FindCard(soulA.Id)!;
Check(loadedSoulA.Values.Single(value => value.FieldId == effectReference.Id).References!
    .SequenceEqual(new[] { effectA.Id, effectB.Id }), "multi-valued effect references round trip in order");
Check(loadedRoleA.Sources.Count == 2 && loadedRoleA.Sources[0].EntryId == chapterEntry.Id &&
    loadedRoleA.Sources[0].Text == "原文不可改" && loadedRoleA.Sources[1].EntryId == legacyEntry.Id,
    "card source snapshots preserve chapter and legacy-setting provenance");
Check(loadedKbBook.Entries.Single(entry => entry.Id == chapterEntry.Id).Text == "原文不可改",
    "linking a source never changes the original chapter text");

loadedKb.FindType(roleType.Id)!.Name = "修士";
loadedKb.FindType(roleType.Id)!.Fields.Single(field => field.Id == levelField.Id).Name = "灵力";
kbStore.Save(loadedKbBook);
var renamed = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id).Knowledge!;
Check(renamed.FindType(roleType.Id)!.Name == "修士" &&
    renamed.FindCard(roleA.Id)!.TypeId == roleType.Id &&
    renamed.FindCard(roleA.Id)!.Values.Single(value => value.FieldId == levelField.Id).Number == 9.5m,
    "renaming a type and field keeps card IDs and values valid");

string diskBeforeFailure = File.ReadAllText(kbStore.PathFor(kbBook));
var failing = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
var failingRole = failing.Knowledge!.FindCard(roleA.Id)!;
var failingLevel = failingRole.Values.Single(value => value.FieldId == levelField.Id);
failingLevel.Number = 120m; failingLevel.Text = "120";
string failureMessage = "";
try { kbStore.Save(failing); }
catch (InvalidDataException ex) { failureMessage = ex.Message; }
Check(failureMessage.Contains("超出上限") && failingLevel.Number == 120m &&
    File.ReadAllText(kbStore.PathFor(kbBook)) == diskBeforeFailure,
    "out-of-range number is reported; failed save keeps edits and the old file");

failing = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
failingRole = failing.Knowledge!.FindCard(roleA.Id)!;
failingRole.Values.RemoveAll(value => value.FieldId == soulReference.Id);
failureMessage = "";
try { kbStore.Save(failing); }
catch (InvalidDataException ex) { failureMessage = ex.Message; }
Check(failureMessage.Contains("缺少必填字段") && File.ReadAllText(kbStore.PathFor(kbBook)) == diskBeforeFailure,
    "missing required reference is reported without rewriting the file");

failing = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
failingRole = failing.Knowledge!.FindCard(roleA.Id)!;
failingRole.Values.Single(value => value.FieldId == soulReference.Id).References = new() { effectA.Id };
failureMessage = "";
try { kbStore.Save(failing); }
catch (InvalidDataException ex) { failureMessage = ex.Message; }
Check(failureMessage.Contains("只能引用「武魂」"),
    "wrong-type reference is rejected with the expected target type");

failing = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
failingRole = failing.Knowledge!.FindCard(roleA.Id)!;
failingRole.Values.Single(value => value.FieldId == soulReference.Id).References = new() { Guid.NewGuid() };
failureMessage = "";
try { kbStore.Save(failing); }
catch (InvalidDataException ex) { failureMessage = ex.Message; }
Check(failureMessage.Contains("不在本书或已删除"), "cross-book or missing reference is rejected");

failing = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
failingLevel = failing.Knowledge!.FindCard(roleA.Id)!.Values.Single(value => value.FieldId == levelField.Id);
failingLevel.Number = 9.55m; failingLevel.Text = "9.55";
failureMessage = "";
try { kbStore.Save(failing); }
catch (InvalidDataException ex) { failureMessage = ex.Message; }
Check(failureMessage.Contains("最多允许 1 位小数"), "decimal limit is validated");

failing = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
failingLevel = failing.Knowledge!.FindCard(roleA.Id)!.Values.Single(value => value.FieldId == levelField.Id);
failingLevel.Number = null; failingLevel.Text = "九点五";
failureMessage = "";
try { kbStore.Save(failing); }
catch (InvalidDataException ex) { failureMessage = ex.Message; }
Check(failureMessage.Contains("不是有效数字"), "invalid numeric text is rejected but retained in the value");

failing = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
failing.Knowledge!.Types[1].Name = failing.Knowledge.Types[0].Name;
failureMessage = "";
try { kbStore.Save(failing); }
catch (InvalidDataException ex) { failureMessage = ex.Message; }
Check(failureMessage.Contains("重复"), "duplicate type names are rejected with a readable message");

var lockedBook = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
var lockedRoleB = lockedBook.Knowledge!.FindCard(roleB.Id)!;
lockedRoleB.Title = "锁定时改名";
using (var lockedFile = new FileStream(kbStore.PathFor(lockedBook), FileMode.Open, FileAccess.Read, FileShare.None))
{
    bool lockedFailure = false;
    try { kbStore.Save(lockedBook); } catch (IOException) { lockedFailure = true; }
    Check(lockedFailure && lockedRoleB.Title == "锁定时改名",
        "failed knowledge save keeps the edited card in memory");
}
Check(new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id)
    .Knowledge!.FindCard(roleB.Id)!.Title == "苏晚",
    "failed knowledge save leaves the old card title on disk");

var sourceBook = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
sourceBook.Entries.Single(entry => entry.Id == chapterEntry.Id).Text = "作者后来改过的正文";
kbStore.Save(sourceBook);
var sourcedAgain = new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id);
Check(sourcedAgain.Entries.Single(entry => entry.Id == chapterEntry.Id).Text == "作者后来改过的正文" &&
    sourcedAgain.Knowledge!.FindCard(roleA.Id)!.Sources[0].Text == "原文不可改",
    "source provenance stays an immutable snapshot after the chapter is edited");

var kbBackupFolder = Path.Combine(Path.GetDirectoryName(kbRoot)!, "kb-backup-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(kbBackupFolder);
var kbBackupPath = Path.Combine(kbBackupFolder, "玄幻备份.novelsoul.json");
kbStore.ExportBackup(sourcedAgain, kbBackupPath);
var kbBackup = BookStore.ReadBackup(kbBackupPath);
Check(kbBackup.SchemaVersion == 2 && kbBackup.Knowledge!.Types.Count == 3 &&
    kbBackup.Knowledge.FindCard(roleA.Id)!.Sources.Count == 2,
    "single-book backup includes knowledge, values, relations, and provenance");
string restoreSnapshot = kbStore.RestoreBackup(kbBackup, replaceExisting: true)!;
Check(BookStore.ReadBackup(restoreSnapshot).Knowledge!.Cards.Count == 6 &&
    new BookStore(kbRoot).Load(new()).Single(book => book.Id == kbBook.Id)
        .Knowledge!.FindCard(roleA.Id)!.Values.Single(value => value.FieldId == levelField.Id).Number == 9.5m,
    "restore brings back knowledge and keeps a pre-restore snapshot");

var otherBook = new Book { Title = "悬疑测试", Entries = new() { new Entry { Title = "案件一", Text = "雨夜" } } };
kbStore.Save(otherBook);
var bothBooks = new BookStore(kbRoot).Load(new());
Check(bothBooks.Single(book => book.Id == otherBook.Id).Knowledge == null &&
    bothBooks.Single(book => book.Id == kbBook.Id).Knowledge!.Cards.Count == 6,
    "two books keep independent knowledge bases");

var clueType = new KbType { Name = "线索" };
var clueDetail = new KbField { Name = "详情", Kind = KbFieldKind.Multiline };
var clueName = new KbField { Name = "名称", Kind = KbFieldKind.SingleLine, Required = true };
clueType.Fields.AddRange(new[] { clueName, clueDetail });

var caseType = new KbType { Name = "案件" };
var caseSummary = new KbField { Name = "摘要", Kind = KbFieldKind.Multiline };
var caseClosed = new KbField { Name = "已结案", Kind = KbFieldKind.Boolean };
var caseStatus = new KbField { Name = "状态", Kind = KbFieldKind.Choice, Required = true };
caseStatus.Options.AddRange(new[]
{
    new KbOption { Label = "未解" }, new KbOption { Label = "侦破" }, new KbOption { Label = "搁置" }
});
var caseClues = new KbField { Name = "相关线索", Kind = KbFieldKind.Reference, Multiple = true };
caseClues.TargetTypeId = clueType.Id;
caseType.Fields.AddRange(new[] { caseSummary, caseClosed, caseStatus, caseClues });

var clueOne = new KbCard
{
    TypeId = clueType.Id, Title = "碎玻璃",
    Values = { new KbValue { FieldId = clueName.Id, Text = "碎玻璃" },
        new KbValue { FieldId = clueDetail.Id, Text = "窗台上有碎玻璃" } }
};
var clueTwo = new KbCard
{
    TypeId = clueType.Id, Title = "湿脚印",
    Values = { new KbValue { FieldId = clueName.Id, Text = "湿脚印" } }
};
var caseOne = new KbCard
{
    TypeId = caseType.Id, Title = "雨夜案",
    Values =
    {
        new KbValue { FieldId = caseSummary.Id, Text = "第一行\n第二行" },
        new KbValue { FieldId = caseClosed.Id, Flag = true },
        new KbValue { FieldId = caseStatus.Id, OptionId = caseStatus.Options[1].Id },
        new KbValue { FieldId = caseClues.Id, References = new() { clueOne.Id, clueTwo.Id } }
    }
};
var mysteryKb = new KnowledgeBase();
mysteryKb.Types.AddRange(new[] { clueType, caseType });
mysteryKb.Cards.AddRange(new[] { clueOne, clueTwo, caseOne });
otherBook.Knowledge = mysteryKb;
kbStore.Save(otherBook);
var mystery = new BookStore(kbRoot).Load(new()).Single(book => book.Id == otherBook.Id).Knowledge!;
var loadedCase = mystery.FindCard(caseOne.Id)!;
Check(loadedCase.Values.Single(value => value.FieldId == caseSummary.Id).Text == "第一行\n第二行" &&
    loadedCase.Values.Single(value => value.FieldId == caseClosed.Id).Flag == true &&
    loadedCase.Values.Single(value => value.FieldId == caseClues.Id).References!
        .SequenceEqual(new[] { clueOne.Id, clueTwo.Id }),
    "multiline, boolean, and multi-reference card values round trip");
var loadedStatus = mystery.FindType(caseType.Id)!.Fields.Single(field => field.Id == caseStatus.Id);
Check(loadedCase.Values.Single(value => value.FieldId == caseStatus.Id).OptionId == caseStatus.Options[1].Id &&
    loadedStatus.Options[1].Label == "侦破", "dropdown option values round trip by stable option ID");

var mysteryBook = new BookStore(kbRoot).Load(new()).Single(book => book.Id == otherBook.Id);
var mysteryStatus = mysteryBook.Knowledge!.FindType(caseType.Id)!.Fields.Single(field => field.Id == caseStatus.Id);
mysteryStatus.Options[1].Label = "已侦破";
kbStore.Save(mysteryBook);
var renamedOption = new BookStore(kbRoot).Load(new()).Single(book => book.Id == otherBook.Id).Knowledge!;
var renamedStatus = renamedOption.FindType(caseType.Id)!.Fields.Single(field => field.Id == caseStatus.Id);
Check(renamedStatus.Options[1].Label == "已侦破" &&
    renamedOption.FindCard(caseOne.Id)!.Values.Single(value => value.FieldId == caseStatus.Id)
        .OptionId == caseStatus.Options[1].Id,
    "renaming a dropdown option shows the new label and keeps the stored option ID");
Check(KnowledgeRules.OptionDeleteBlock(renamedOption, renamedStatus, renamedStatus.Options[1]) is not null,
    "deleting a used dropdown option is blocked");

var legacyRoot = Path.Combine(AppContext.BaseDirectory, "test-data", "legacy-" + Guid.NewGuid().ToString("N"));
var legacyStore = new BookStore(legacyRoot);
var legacyBook = new Book { Title = "旧书", Entries = new() { new Entry { Title = "旧章", Text = "旧正文" } } };
legacyStore.Save(legacyBook);
byte[] legacyBytes = File.ReadAllBytes(legacyStore.PathFor(legacyBook));
var legacyErrors = new List<string>();
var legacyLoaded = new BookStore(legacyRoot).Load(legacyErrors);
Check(legacyErrors.Count == 0 && legacyLoaded.Single().Knowledge == null &&
    File.ReadAllBytes(legacyStore.PathFor(legacyBook)).SequenceEqual(legacyBytes),
    "version 1 book opens without rewrite and without an unnecessary upgrade");

string versionTwoJson = File.ReadAllText(kbStore.PathFor(kbBook));
var sixthGen = JsonSerializer.Deserialize<SixthGenBook>(versionTwoJson)!;
Check(sixthGen.SchemaVersion != 1 && versionTwoJson.Contains("\"Knowledge\""),
    "sixth-generation reader rejects version 2 while the knowledge payload remains in the file");

// ===== Map: upgrade, stable identity, validation, links, backup, and failure paths =====
var mapRoot = Path.Combine(AppContext.BaseDirectory, "test-data", "map-" + Guid.NewGuid().ToString("N"));
var mapStore = new BookStore(mapRoot);
var placeType = new KbType { Name = "地点" };
var portCard = new KbCard { TypeId = placeType.Id, Title = "雾港" };
var mapBook = new Book { Title = "灰潮纪行", Entries = new() { new Entry { Title = "第一章 潮声", Text = "原创测试正文" } } };
var mapInitial = new Book { Id = mapBook.Id, Title = mapBook.Title, Entries = mapBook.Entries };
mapStore.Save(mapInitial);
Check(mapInitial.SchemaVersion == 1 && mapInitial.Map == null,
    "the map test book starts as a plain version 1 file");
mapBook.Knowledge = new KnowledgeBase();
mapBook.Knowledge.Types.Add(placeType);
mapBook.Knowledge.Cards.Add(portCard);
var map = mapBook.EnsureMap();
var port = new MapMarker
{
    Name = "雾港", Kind = MapMarkerKind.Port, X = 0.32, Y = 0.58,
    Notes = "潮声整夜不歇。", CardId = portCard.Id
};
map.Markers.Add(port);
mapStore.Save(mapBook);
string? mapSnapshot = mapStore.LastUpgradeBackup;
Check(mapBook.SchemaVersion == 3 && mapBook.Map == map &&
    mapSnapshot != null && File.Exists(mapSnapshot) &&
    Path.GetFileName(mapSnapshot).Contains(".before-map-v1-"),
    "first non-empty map upgrades a version 1 book to 3 with an upgrade snapshot");
using (var mapDoc = JsonDocument.Parse(File.ReadAllText(mapSnapshot!)))
    Check(mapDoc.RootElement.GetProperty("SchemaVersion").GetInt32() == 1 &&
        (!mapDoc.RootElement.TryGetProperty("Map", out var snapshotMap) ||
         snapshotMap.ValueKind == JsonValueKind.Null),
        "map upgrade snapshot preserves the pre-map version 1 file");
var loadedMap = new BookStore(mapRoot).Load(new()).Single();
var loadedPort = loadedMap.Map!.FindMarker(port.Id)!;
Check(loadedMap.Map.Id == map.Id && loadedPort.Name == "雾港" && loadedPort.Kind == MapMarkerKind.Port &&
    loadedPort.X == 0.32 && loadedPort.Y == 0.58 && loadedPort.Notes == "潮声整夜不歇。" &&
    loadedPort.CardId == portCard.Id,
    "map ID, marker ID, coordinates, notes, and card link round trip");

port.Name = "雾港北码头";
portCard.Title = "雾港码头";
port.X = 0.4; port.Y = 0.6;
mapStore.Save(mapBook);
var renamedMap = new BookStore(mapRoot).Load(new()).Single();
Check(mapStore.LastUpgradeBackup == null && renamedMap.SchemaVersion == 3 &&
    renamedMap.Map!.Id == map.Id && renamedMap.Map.FindMarker(port.Id)!.Name == "雾港北码头" &&
    renamedMap.Map.FindMarker(port.Id)!.CardId == portCard.Id &&
    renamedMap.Knowledge!.FindCard(portCard.Id)!.Title == "雾港码头",
    "renaming a marker or its card keeps map, marker, and card IDs and adds no second upgrade");

var emptyRoot = Path.Combine(AppContext.BaseDirectory, "test-data", "map-empty-" + Guid.NewGuid().ToString("N"));
var emptyStore = new BookStore(emptyRoot);
var emptyBook = new Book { Title = "空地图", Entries = new() { new Entry { Title = "章", Text = "文" } } };
emptyBook.EnsureMap();
emptyStore.Save(emptyBook);
using (var emptyDoc = JsonDocument.Parse(File.ReadAllText(emptyStore.PathFor(emptyBook))))
    Check(emptyBook.SchemaVersion == 1 && emptyBook.Map == null &&
        (!emptyDoc.RootElement.TryGetProperty("Map", out var emptyMap) ||
         emptyMap.ValueKind == JsonValueKind.Null),
        "an empty first map neither bumps the version nor writes a map payload");

var v2Root = Path.Combine(AppContext.BaseDirectory, "test-data", "map-v2-" + Guid.NewGuid().ToString("N"));
var v2Store = new BookStore(v2Root);
var v2Type = new KbType { Name = "地点" };
var v2Card = new KbCard { TypeId = v2Type.Id, Title = "旧港" };
var v2Book = new Book { Title = "旧版第二册", Entries = new() { new Entry { Title = "章", Text = "文" } } };
v2Book.Knowledge = new KnowledgeBase();
v2Book.Knowledge.Types.Add(v2Type);
v2Book.Knowledge.Cards.Add(v2Card);
v2Store.Save(v2Book);
Check(v2Book.SchemaVersion == 2, "knowledge-only save remains version 2");
byte[] v2Bytes = File.ReadAllBytes(v2Store.PathFor(v2Book));
var v2Errors = new List<string>();
var openedV2 = new BookStore(v2Root).Load(v2Errors).Single();
Check(v2Errors.Count == 0 && openedV2.Map == null &&
    File.ReadAllBytes(v2Store.PathFor(v2Book)).SequenceEqual(v2Bytes),
    "opening a version 2 book does not rewrite it or invent a map");
openedV2.EnsureMap().Markers.Add(new MapMarker { Name = "旧港", Kind = MapMarkerKind.Port, X = .2, Y = .3, CardId = v2Card.Id });
v2Store.Save(openedV2);
Check(openedV2.SchemaVersion == 3 && v2Store.LastUpgradeBackup is { } v2Snapshot &&
    Path.GetFileName(v2Snapshot).Contains(".before-map-v2-"),
    "a version 2 book upgrades to 3 when its first non-empty map is saved");

var invalidMap = new NovelMap();
var badMarker = new MapMarker { Name = "坏点", X = double.NaN, Y = .5 };
invalidMap.Markers.Add(badMarker);
Check(MapRules.StructuralProblem(invalidMap)?.Contains("有限数字") == true,
    "non-finite marker coordinates are rejected with a readable problem");
badMarker.X = 1.2;
Check(MapRules.StructuralProblem(invalidMap)?.Contains("0 到 1") == true,
    "out-of-range marker coordinates are rejected");
badMarker.X = .5;
invalidMap.Markers.Add(badMarker.Clone());
Check(MapRules.StructuralProblem(invalidMap)?.Contains("编号重复") == true,
    "duplicate marker IDs are rejected");
invalidMap.Markers.RemoveAt(1);
badMarker.Kind = MapMarkerKind.Custom;
Check(MapRules.StructuralProblem(invalidMap)?.Contains("自定义图标") == true,
    "a custom marker without an icon name is rejected");

Guid originalCardId = port.CardId!.Value;
port.CardId = Guid.NewGuid();
bool danglingRejected = false;
try { mapStore.Save(mapBook); }
catch (InvalidDataException ex) { danglingRejected = ex.Message.Contains("地图数据无效") && ex.Message.Contains("资料卡已不存在"); }
Check(danglingRejected && mapBook.SchemaVersion == 3 && mapBook.Map == map &&
    new BookStore(mapRoot).Load(new()).Single().Map!.FindMarker(port.Id)!.CardId == originalCardId,
    "a map link outside the book is refused and the previous disk file stays intact");
port.CardId = originalCardId;

port.Y = 1.01;
bool rangeRejected = false;
try { mapStore.Save(mapBook); } catch (InvalidDataException) { rangeRejected = true; }
Check(rangeRejected && port.Y == 1.01, "saving an out-of-range marker fails and keeps the edit in memory");
port.Y = 0.6;

Check(MapRules.CardDeleteBlock(mapBook, portCard)?.Contains("仍被地图标记") == true,
    "deleting a card linked from the map is blocked with a readable message");
port.CardId = null;
mapStore.Save(mapBook);
Check(MapRules.CardDeleteBlock(mapBook, portCard) == null,
    "unlinking the marker allows the card to be deleted");
port.CardId = portCard.Id;
mapStore.Save(mapBook);

string mapExport = Path.Combine(AppContext.BaseDirectory, "test-data", "map-backup-" + Guid.NewGuid().ToString("N") + ".json");
mapStore.ExportBackup(mapBook, mapExport);
var exportedMap = BookStore.ReadBackup(mapExport);
Check(exportedMap.Map!.FindMarker(port.Id)!.CardId == portCard.Id,
    "single-book export includes the map and its card link");
var mapRestoreRoot = Path.Combine(AppContext.BaseDirectory, "test-data", "map-restore-" + Guid.NewGuid().ToString("N"));
var mapRestoreStore = new BookStore(mapRestoreRoot);
mapRestoreStore.RestoreBackup(exportedMap, replaceExisting: false);
var restoredMap = new BookStore(mapRestoreRoot).Load(new()).Single();
Check(restoredMap.Map!.Id == map.Id && restoredMap.Map.FindMarker(port.Id)!.X == .4 &&
    restoredMap.Map.FindMarker(port.Id)!.CardId == portCard.Id,
    "restoring a single-book backup restores the whole map");

using (var lockedMap = new FileStream(mapStore.PathFor(mapBook), FileMode.Open, FileAccess.Read, FileShare.None))
{
    port.X = .9;
    bool mapSaveFailed = false;
    try { mapStore.Save(mapBook); } catch (IOException) { mapSaveFailed = true; }
    Check(mapSaveFailed && mapBook.Map!.FindMarker(port.Id)!.X == .9,
        "a failed map save keeps the edited marker in memory");
}
Check(new BookStore(mapRoot).Load(new()).Single().Map!.FindMarker(port.Id)!.X == .4,
    "a failed map save preserves the last disk copy");

// ===== Terrain: presets, validation, history, interpolation, v4 upgrades, and backups =====
TerrainLayer FreshTerrain() => TerrainPresets.Create();

// Pre-day16 files have the same definitions but no tile asset keys.
TerrainLayer LegacyTerrain()
{
    TerrainLayer layer = TerrainPresets.Create();
    foreach (TerrainDefinition definition in layer.Definitions) definition.AssetKey = null;
    return layer;
}

var preset = FreshTerrain();
Check(preset.Width == TerrainLayer.DefaultSize && preset.Height == TerrainLayer.DefaultSize &&
    preset.Cells.Length == TerrainLayer.DefaultSize * TerrainLayer.DefaultSize &&
    preset.Definitions.Count == 6 && preset.Definitions.All(d => TerrainColors.IsValid(d.Color)) &&
    preset.Definitions.All(d => !string.IsNullOrWhiteSpace(d.Name)) && preset.IsEmpty,
    "terrain presets start as an empty square layer with six named, valid colours");

var terrainOnlyMap = new NovelMap { Terrain = FreshTerrain() };
Guid landId = terrainOnlyMap.Terrain!.Definitions[0].Id;
Check(terrainOnlyMap.IsEmpty, "a map with only terrain definitions is still empty");
terrainOnlyMap.Terrain.Cells[terrainOnlyMap.Terrain.Index(3, 4)] = landId;
Check(!terrainOnlyMap.IsEmpty, "a painted terrain cell makes a markerless map non-empty");
var terrainMapClone = terrainOnlyMap.Clone();
Check(terrainMapClone.Terrain!.CellAt(3, 4) == landId &&
    !ReferenceEquals(terrainMapClone.Terrain, terrainOnlyMap.Terrain),
    "cloning a map deep-copies its terrain cells");
terrainMapClone.Terrain.Cells[0] = landId;
Check(terrainOnlyMap.Terrain.CellAt(0, 0) == null, "editing a map clone does not touch the original terrain");

var badWidth = FreshTerrain(); badWidth.Width = 8;
var badHeight = FreshTerrain(); badHeight.Height = 600;
var badCellCount = FreshTerrain(); badCellCount.Cells = new Guid?[10];
var duplicateTerrainId = FreshTerrain();
duplicateTerrainId.Definitions[1].Id = duplicateTerrainId.Definitions[0].Id;
var emptyTerrainName = FreshTerrain(); emptyTerrainName.Definitions[0].Name = "  ";
var duplicateTerrainName = FreshTerrain();
duplicateTerrainName.Definitions[1].Name = duplicateTerrainName.Definitions[0].Name;
var badTerrainColor = FreshTerrain(); badTerrainColor.Definitions[0].Color = "red";
var unknownTerrainCell = FreshTerrain(); unknownTerrainCell.Cells[0] = Guid.NewGuid();
Check(TerrainRules.Problem(null) == null, "a missing terrain layer has no structural problem");
Check(TerrainRules.Problem(badWidth) != null && TerrainRules.Problem(badHeight) != null &&
    TerrainRules.Problem(badCellCount) != null && TerrainRules.Problem(duplicateTerrainId) != null &&
    TerrainRules.Problem(emptyTerrainName) != null && TerrainRules.Problem(duplicateTerrainName) != null &&
    TerrainRules.Problem(badTerrainColor) != null && TerrainRules.Problem(unknownTerrainCell) != null,
    "invalid terrain width, height, cell count, IDs, names, colours, and references are rejected");
var validLargeTerrain = new TerrainLayer
{
    Width = 256, Height = 256, Cells = new Guid?[65536], Definitions = { new TerrainDefinition { Name = "极地", Color = "#E7E3CF" } }
};
Check(TerrainRules.Problem(validLargeTerrain) == null,
    "a 256 by 256 layer and its 65536 cells pass validation");

var strokeLayer = FreshTerrain();
Guid brushId = strokeLayer.Definitions[0].Id;
var terrainHistory = new TerrainHistory();
var strokeBuilder = terrainHistory.Begin(strokeLayer);
strokeBuilder.Set(0, brushId);
strokeBuilder.Set(1, brushId);
strokeBuilder.Set(0, brushId);
Check(strokeBuilder.ChangedCells == 2, "crossing one cell twice keeps a single pre-stroke value");
Check(terrainHistory.Commit(strokeBuilder) && terrainHistory.CanUndo && terrainHistory.UndoCount == 1,
    "a changed stroke is committed once");
terrainHistory.Undo(strokeLayer);
Check(strokeLayer.Cells[0] == null && strokeLayer.Cells[1] == null, "undo restores every changed cell");
terrainHistory.Redo(strokeLayer);
Check(strokeLayer.Cells[0] == brushId && strokeLayer.Cells[1] == brushId, "redo reapplies the stroke");
var noOpStroke = terrainHistory.Begin(strokeLayer);
noOpStroke.Set(0, brushId);
Check(!terrainHistory.Commit(noOpStroke) && terrainHistory.UndoCount == 1,
    "a stroke that changes nothing is neither history nor dirty");
terrainHistory.Undo(strokeLayer);
var redoClearingStroke = terrainHistory.Begin(strokeLayer);
redoClearingStroke.Set(2, brushId);
terrainHistory.Commit(redoClearingStroke);
Check(!terrainHistory.CanRedo, "a new terrain edit clears the redo stack");
terrainHistory.Clear();
for (int i = 0; i < TerrainHistory.Capacity + 5; i++)
{
    var bounded = terrainHistory.Begin(strokeLayer);
    bounded.Set(200 + i, brushId);
    terrainHistory.Commit(bounded);
}
Check(terrainHistory.UndoCount == TerrainHistory.Capacity, "terrain history keeps at most 100 steps");

var forgetHistory = new TerrainHistory();
var forgetLayer = FreshTerrain();
var forgetBuilder = forgetHistory.Begin(forgetLayer);
forgetBuilder.Set(0, forgetLayer.Definitions[0].Id);
forgetHistory.Commit(forgetBuilder);
forgetHistory.Forget(forgetLayer.Definitions[0].Id);
Check(!forgetHistory.CanUndo && !forgetHistory.CanRedo,
    "deleting a terrain definition forgets strokes that would resurrect it");

var paintLayer = FreshTerrain();
Check(TerrainPainter.Line(paintLayer, 0, 0, 3, 0).Count() == 4,
    "line interpolation includes both ends");
Check(TerrainPainter.Brush(paintLayer, 0, 0, 5).Count() == 9,
    "a size 5 brush is clipped at the layer edge");
Check(TerrainPainter.Stroke(paintLayer, 0, 0, 10, 0, 1).Distinct().Count() == 11,
    "a fast drag interpolates all cells between its endpoints");
var fillLayer = FreshTerrain();
Guid waterId = fillLayer.Definitions[1].Id;
fillLayer.Cells[0] = waterId; fillLayer.Cells[1] = waterId;
Check(TerrainPainter.Region(fillLayer, 0, 0).Count() == 2,
    "fill is four-connected and stops at a different terrain type");
Check(TerrainPainter.Region(fillLayer, 5, 5).Count() ==
    TerrainLayer.DefaultSize * TerrainLayer.DefaultSize - 2,
    "empty cells are a fillable region");

(Book Book, BookStore Store) TerrainUpgradeCase(int fromVersion, bool legacyFields)
{
    string caseRoot = Path.Combine(AppContext.BaseDirectory, "test-data",
        "terrain-upgrade-v" + fromVersion + "-" + Guid.NewGuid().ToString("N"));
    var caseStore = new BookStore(caseRoot);
    var caseBook = new Book { Title = "地形升级" + fromVersion, Entries = new() { new Entry { Title = "章", Text = "文" } } };
    if (fromVersion >= 2)
    {
        var type = new KbType { Name = "地点" };
        caseBook.Knowledge = new KnowledgeBase();
        caseBook.Knowledge.Types.Add(type);
        caseBook.Knowledge.Cards.Add(new KbCard { TypeId = type.Id, Title = "旧港" });
    }
    if (fromVersion >= 3)
        caseBook.EnsureMap().Markers.Add(new MapMarker { Name = "旧港", Kind = MapMarkerKind.Port, X = .2, Y = .3 });
    caseStore.Save(caseBook);
    Check(caseBook.SchemaVersion == fromVersion && caseStore.LastUpgradeBackup == null,
        "terrain upgrade fixture starts as the expected version " + fromVersion);
    byte[] before = File.ReadAllBytes(caseStore.PathFor(caseBook));
    var created = FreshTerrain();
    if (legacyFields)
    {
        // A file written by an older build has no tile asset keys. Nothing in it needs a newer
        // reader, so it still upgrades to 4 and keeps the historical snapshot prefix.
        foreach (TerrainDefinition definition in created.Definitions) definition.AssetKey = null;
    }
    created.Cells[created.Index(2, 2)] = created.Definitions[1].Id;
    caseBook.EnsureMap().Terrain = created;
    caseStore.Save(caseBook);
    int expectedVersion = legacyFields ? 4 : 6;
    string expectedPrefix = legacyFields ? ".before-terrain-v" + fromVersion + "-" : ".before-day16-v" + fromVersion + "-";
    Check(caseBook.SchemaVersion == expectedVersion && caseStore.LastUpgradeBackup is { } snapshot &&
        Path.GetFileName(snapshot).Contains(expectedPrefix) &&
        File.ReadAllBytes(snapshot).SequenceEqual(before),
        "version " + fromVersion + (legacyFields ? " upgrades straight to 4" : " upgrades to 6") +
        " and keeps an exact pre-terrain copy");
    var reopened = new BookStore(caseRoot).Load(new()).Single();
    Check(reopened.SchemaVersion == expectedVersion && reopened.Map?.Terrain?.CellAt(2, 2) == created.Definitions[1].Id,
        "the upgraded file reloads its terrain cells");
    return (caseBook, caseStore);
}

_ = TerrainUpgradeCase(1, true);
_ = TerrainUpgradeCase(2, true);
var versionFourCase = TerrainUpgradeCase(3, true);
_ = TerrainUpgradeCase(3, false);
var erasedBook = versionFourCase.Book;
var erasedLayer = erasedBook.Map!.Terrain!;
for (int i = 0; i < erasedLayer.Cells.Length; i++) erasedLayer.Cells[i] = null;
erasedBook.Map.Markers.Clear();
versionFourCase.Store.Save(erasedBook);
Check(erasedBook.SchemaVersion == 4 && erasedBook.Map?.Terrain != null && versionFourCase.Store.LastUpgradeBackup == null,
    "erasing every terrain cell and marker keeps a version 4 payload without another upgrade");
var erasedReload = new BookStore(Path.GetDirectoryName(versionFourCase.Store.PathFor(erasedBook))!).Load(new()).Single();
Check(erasedReload.SchemaVersion == 4 && erasedReload.Map?.Terrain != null && erasedReload.Map.IsEmpty,
    "an erased version 4 map keeps its terrain payload on disk");

var terrainOnlyRoot = Path.Combine(AppContext.BaseDirectory, "test-data", "terrain-only-" + Guid.NewGuid().ToString("N"));
var terrainOnlyStore = new BookStore(terrainOnlyRoot);
var markerlessBook = new Book { Title = "无标记地形", Entries = new() { new Entry { Title = "章", Text = "文" } } };
var markerlessLayer = FreshTerrain();
markerlessLayer.Cells[markerlessLayer.Index(8, 9)] = markerlessLayer.Definitions[3].Id;
markerlessBook.EnsureMap().Terrain = markerlessLayer;
terrainOnlyStore.Save(markerlessBook);
var markerlessReload = new BookStore(terrainOnlyRoot).Load(new()).Single();
Check(markerlessReload.SchemaVersion == 6 && markerlessReload.Map!.Markers.Count == 0 &&
    !markerlessReload.Map.IsEmpty && markerlessReload.Map.Terrain!.CellAt(8, 9) == markerlessLayer.Definitions[3].Id,
    "a tile map with no markers saves as version 6 because its tiles carry asset keys");

var invalidTerrainBook = new Book { Title = "坏地形", Entries = new() { new Entry { Title = "章", Text = "文" } } };
var invalidTerrainRoot = Path.Combine(AppContext.BaseDirectory, "test-data", "terrain-invalid-" + Guid.NewGuid().ToString("N"));
var invalidTerrainStore = new BookStore(invalidTerrainRoot);
invalidTerrainBook.EnsureMap().Terrain = FreshTerrain();
invalidTerrainStore.Save(invalidTerrainBook);
byte[] invalidTerrainBytes = File.ReadAllBytes(invalidTerrainStore.PathFor(invalidTerrainBook));
invalidTerrainBook.Map!.Terrain!.Cells[0] = Guid.NewGuid();
bool unknownCellRejected = false;
try { invalidTerrainStore.Save(invalidTerrainBook); }
catch (InvalidDataException) { unknownCellRejected = true; }
Check(unknownCellRejected && invalidTerrainBook.SchemaVersion == 6 &&
    File.ReadAllBytes(invalidTerrainStore.PathFor(invalidTerrainBook)).SequenceEqual(invalidTerrainBytes),
    "an unknown terrain reference is refused and leaves the disk file untouched");
invalidTerrainBook.Map.Terrain.Cells[0] = null;

string terrainExport = Path.Combine(AppContext.BaseDirectory, "test-data", "terrain-backup-" + Guid.NewGuid().ToString("N") + ".json");
terrainOnlyStore.ExportBackup(markerlessBook, terrainExport);
var terrainBackup = BookStore.ReadBackup(terrainExport);
Check(terrainBackup.SchemaVersion == 6 && terrainBackup.Map?.Terrain?.CellAt(8, 9) == markerlessLayer.Definitions[3].Id,
    "single-book export includes terrain cells and definitions");
var terrainRestoreRoot = Path.Combine(AppContext.BaseDirectory, "test-data", "terrain-restore-" + Guid.NewGuid().ToString("N"));
var terrainRestoreStore = new BookStore(terrainRestoreRoot);
terrainRestoreStore.RestoreBackup(terrainBackup, replaceExisting: false);
var terrainRestored = new BookStore(terrainRestoreRoot).Load(new()).Single();
Check(terrainRestored.SchemaVersion == 6 && terrainRestored.Map?.Terrain?.CellAt(8, 9) == markerlessLayer.Definitions[3].Id &&
    terrainRestored.Map.Terrain.Definitions.Count == 6,
    "restoring a single-book backup restores terrain and its definitions");

string originalTerrainName = markerlessLayer.Definitions[0].Name;
Novelsoul.Localization.Set("ja-JP");
Check(markerlessLayer.Definitions[0].Name == originalTerrainName,
    "terrain definition names are author data and do not change with the interface language");
Novelsoul.Localization.Set("zh-CN");

using (var terrainLock = new FileStream(terrainOnlyStore.PathFor(markerlessBook), FileMode.Open, FileAccess.Read, FileShare.None))
{
    markerlessLayer.Cells[markerlessLayer.Index(8, 9)] = markerlessLayer.Definitions[4].Id;
    bool terrainSaveFailed = false;
    try { terrainOnlyStore.Save(markerlessBook); } catch (IOException) { terrainSaveFailed = true; }
    Check(terrainSaveFailed && markerlessLayer.CellAt(8, 9) == markerlessLayer.Definitions[4].Id,
        "a failed terrain save keeps the edit in memory");
}
Check(new BookStore(terrainOnlyRoot).Load(new()).Single().Map!.Terrain!.CellAt(8, 9) == markerlessLayer.Definitions[3].Id,
    "a failed terrain save preserves the last disk copy");

// --- A. delete a book into the local trash, then restore it ---
// A blocked trash location must not prevent normal startup, reading or saving.
// A regular file gives a deterministic failure without changing Windows ACLs.
var blockedCase = Path.Combine(root, "blocked-trash-case");
Directory.CreateDirectory(blockedCase);
var blockedTrash = Path.Combine(blockedCase, "Trash");
File.WriteAllText(blockedTrash, "keep this file");
var blockedStore = new BookStore(Path.Combine(blockedCase, "Books"), blockedTrash);
var blockedBook = new Book { Title = "回收站不可用", Entries = new() { new Entry { Text = "原文保留" } } };
blockedStore.Save(blockedBook);
Check(blockedStore.Load(new()).Single().Entries.Single().Text == "原文保留",
    "unavailable trash does not prevent constructing the store, saving or loading books");
var blockedBytes = File.ReadAllBytes(blockedStore.PathFor(blockedBook));
bool blockedDeleteFailed = false;
try { blockedStore.Delete(blockedBook); }
catch (IOException) { blockedDeleteFailed = true; }
catch (UnauthorizedAccessException) { blockedDeleteFailed = true; }
Check(blockedDeleteFailed && File.ReadAllBytes(blockedStore.PathFor(blockedBook)).SequenceEqual(blockedBytes)
    && File.ReadAllText(blockedTrash) == "keep this file",
    "unavailable trash rejects deletion and preserves original book bytes and obstructing file");

var deleteRoot = Path.Combine(AppContext.BaseDirectory, "test-data", "delete-" + Guid.NewGuid().ToString("N"));
var deleteTrash = Path.Combine(Path.GetDirectoryName(deleteRoot)!, "trash-" + Guid.NewGuid().ToString("N"));
var deleteStore = new BookStore(deleteRoot, deleteTrash);
Check(!Directory.Exists(deleteTrash) && deleteStore.ListTrash().Count == 0 && !Directory.Exists(deleteTrash),
    "startup and reading an unused trash do not create the trash directory");
Check(Path.GetFullPath(deleteStore.TrashRoot) == Path.GetFullPath(deleteTrash) &&
    !Path.GetFullPath(deleteStore.TrashRoot).StartsWith(Path.GetFullPath(deleteRoot) + Path.DirectorySeparatorChar),
    "trash lives beside the books folder, outside the shelf");
var deletable = new Book
{
    Title = "待删除",
    Entries = new()
    {
        new Entry { Title = "第一章", Text = "正文一" },
        new Entry { Title = "第二章", Text = "正文二" },
        new Entry { Kind = "设定·角色", Title = "主角", Text = "完整设定" }
    }
};
deleteStore.Save(deletable);
deleteStore.Save(deletable);
string deletedBookPath = deleteStore.PathFor(deletable);
byte[] deletedBytes = File.ReadAllBytes(deletedBookPath);
byte[] deletedBackupBytes = File.ReadAllBytes(deletedBookPath + ".bak");
string deletePreferences = Path.Combine(deleteRoot, "settings.json");
File.WriteAllText(deletePreferences, "{\"language\":\"ja-JP\"}");
deleteStore.Load(new());
var trashItem = deleteStore.Delete(deletable);
Check(!File.Exists(deletedBookPath) && deleteStore.Load(new()).Count == 0,
    "deleting a book moves its file off the shelf instead of hiding it in the list");
Check(trashItem.BookId == deletable.Id && trashItem.Title == "待删除" && trashItem.ChapterCount == 2 &&
    trashItem.Size == deletedBytes.Length && File.Exists(trashItem.BookPath) &&
    trashItem.BookPath.StartsWith(Path.GetFullPath(deleteTrash) + Path.DirectorySeparatorChar) &&
    File.ReadAllBytes(trashItem.BookPath).SequenceEqual(deletedBytes),
    "trash keeps the exact book file plus its title and chapter count");
Check(File.Exists(deletedBookPath + ".bak") && File.ReadAllBytes(deletedBookPath + ".bak").SequenceEqual(deletedBackupBytes) &&
    File.ReadAllText(deletePreferences) == "{\"language\":\"ja-JP\"}",
    "deleting a book keeps its original backup and does not touch settings.json");
var trashList = deleteStore.ListTrash();
Check(trashList.Count == 1 && trashList[0].BookId == deletable.Id &&
    Math.Abs((DateTimeOffset.Now - trashList[0].DeletedAt).TotalMinutes) < 5,
    "the trash lists the deleted version with a real deletion time");
var reopenedTrash = new BookStore(deleteRoot, deleteTrash).ListTrash();
Check(reopenedTrash.Count == 1 && reopenedTrash[0].Title == "待删除" &&
    reopenedTrash[0].ChapterCount == 2,
    "a freshly constructed store still lists the trashed book, so restore survives a restart");

// Restoring must refuse to overwrite a book that is back on the shelf under the same ID.
File.Copy(trashItem.BookPath, deletedBookPath);
byte[] shelfCopy = File.ReadAllBytes(deletedBookPath);
bool overwriteBlocked = false;
try { deleteStore.RestoreTrash(trashItem); }
catch (IOException error) { overwriteBlocked = error.Message.Contains("未覆盖"); }
Check(overwriteBlocked && File.ReadAllBytes(deletedBookPath).SequenceEqual(shelfCopy) &&
    deleteStore.ListTrash().Count == 1,
    "restore refuses to overwrite an existing book and keeps the trash copy");
File.Delete(deletedBookPath);
var restoredDeleted = deleteStore.RestoreTrash(trashItem);
Check(restoredDeleted.Id == deletable.Id && File.Exists(deletedBookPath) &&
    File.ReadAllBytes(deletedBookPath).SequenceEqual(deletedBytes) && deleteStore.ListTrash().Count == 0,
    "restore moves the same file back and empties that trash slot");
var restoredFromTrash = new BookStore(deleteRoot).Load(new()).Single();
Check(restoredFromTrash.Title == "待删除" && restoredFromTrash.Entries.Count == 3 &&
    restoredFromTrash.Entries[2].Text == "完整设定",
    "the restored book keeps chapters and settings");
var missingGhost = new Book { Title = "幽灵" };
bool missingReported = false;
try { deleteStore.Delete(missingGhost); }
catch (FileNotFoundException) { missingReported = true; }
Check(missingReported, "deleting a book whose file already vanished reports instead of pretending success");

var lockedDeleteBook = new Book { Title = "锁定书", Entries = new() { new Entry { Title = "章", Text = "文" } } };
deleteStore.Save(lockedDeleteBook);
bool lockedFailed = false;
using (var lockedDelete = new FileStream(deleteStore.PathFor(lockedDeleteBook), FileMode.Open, FileAccess.Read, FileShare.None))
{
    try { deleteStore.Delete(lockedDeleteBook); }
    catch (IOException) { lockedFailed = true; }
    Check(lockedFailed && File.Exists(deleteStore.PathFor(lockedDeleteBook)) && deleteStore.ListTrash().Count == 0,
        "a locked book cannot be moved to the trash and leaves no trash entry behind");
}
Check(new BookStore(deleteRoot).Load(new()).Any(book => book.Id == lockedDeleteBook.Id),
    "the locked book is still on the shelf once the file lock is released");

// --- Optional starting templates -------------------------------------------------------------
var templateRoot = Path.Combine(root, "templates");
var templateStore = new BookStore(templateRoot);
Check(NovelTemplates.All.Count == 4 && NovelTemplates.All.Select(template => template.Id).Distinct().Count() == 4,
    "four distinct starting templates are available");
foreach (NovelTemplate template in NovelTemplates.All)
{
    Check(!string.IsNullOrWhiteSpace(template.DisplayName) && template.DisplayName != template.NameKey &&
        !string.IsNullOrWhiteSpace(template.Description) && template.Description != template.DescriptionKey,
        $"template {template.Id} is fully translated");
    Check(template.Version >= 1 && template.Types.Count > 0 &&
        template.Types.All(type => !string.IsNullOrWhiteSpace(type.Name) &&
            type.Fields.Count > 0 && type.Fields.All(field => !string.IsNullOrWhiteSpace(field.Name))),
        $"template {template.Id} declares named types and fields");
    foreach (TemplateFieldSpec field in template.Types.SelectMany(type => type.Fields))
    {
        if (field.Kind == KbFieldKind.Reference)
            Check(field.TargetType != null &&
                template.Types.Any(type => string.Equals(type.Name.Trim(), field.TargetType.Trim(), StringComparison.OrdinalIgnoreCase)),
                $"template {template.Id} reference {field.Name} points at a template type");
        if (field.Kind == KbFieldKind.Choice)
            Check(field.Options.Count > 0 && field.Options.All(option => !string.IsNullOrWhiteSpace(option)),
                $"template {template.Id} choice {field.Name} has options");
    }
}

NovelTemplate wangyou = NovelTemplates.Find("wangyou")!;
var templateKb = new KnowledgeBase();
var wangyouPlan = TemplateInstaller.Apply(templateKb, wangyou);
Check(wangyouPlan.HasChanges && templateKb.Types.Count == 7 && templateKb.Cards.Count == 0,
    "applying the online-game template creates only type skeletons");
var templateTypeIds = templateKb.Types.Select(type => type.Id).ToList();
var templateFieldIds = templateKb.Types.SelectMany(type => type.Fields).Select(field => field.Id).ToList();
Check(templateTypeIds.All(id => id != Guid.Empty) && templateTypeIds.Distinct().Count() == templateTypeIds.Count &&
    templateFieldIds.All(id => id != Guid.Empty) && templateFieldIds.Distinct().Count() == templateFieldIds.Count,
    "template types and fields receive unique non-empty GUIDs");
Check(templateKb.Types.SelectMany(type => type.Fields).Where(field => field.Kind == KbFieldKind.Reference)
        .All(field => field.TargetTypeId is { } target && templateKb.FindType(target) != null),
    "template reference fields resolve to the new type IDs");
Check(templateKb.Types.SelectMany(type => type.Fields).Where(field => field.Kind == KbFieldKind.Choice)
        .All(field => field.Options.Count > 0 && field.Options.All(option => option.Id != Guid.Empty &&
            !string.IsNullOrWhiteSpace(option.Label))),
    "template choices receive stable option IDs");
Check(KnowledgeRules.StructuralProblem(templateKb) == null &&
    KnowledgeRules.Validate(templateKb).All(issue => issue.Level != KbIssueLevel.Error),
    "a freshly applied template is structurally valid and has no validation errors");
Check(templateKb.AppliedTemplates.Count == 1 && templateKb.AppliedTemplates[0].TemplateId == "wangyou" &&
    templateKb.AppliedTemplates[0].Version == wangyou.Version, "applying a template records its ID and version");
var repeatedPlan = TemplateInstaller.Apply(templateKb, wangyou);
Check(!repeatedPlan.HasChanges && templateKb.Types.Count == 7 &&
    templateKb.Types.SelectMany(type => type.Fields).Count() == templateFieldIds.Count &&
    templateKb.AppliedTemplates.Count == 1, "applying the same template twice adds nothing and keeps one record");

var preservedKb = new KnowledgeBase();
var customType = new KbType { Name = "角色", Description = "作者自己的角色类型" };
var customLevel = new KbField { Name = "等级", Kind = KbFieldKind.SingleLine, Description = "作者自定义的等级说明" };
customType.Fields.Add(customLevel);
preservedKb.Types.Add(customType);
var mergePlan = TemplateInstaller.Plan(preservedKb, wangyou);
TemplatePlanItem roleItem = mergePlan.Items.Single(item => item.Target == customType);
Check(!roleItem.IsNewType && !roleItem.Fields.Any(field => field.Name == "等级") &&
    roleItem.Fields.Any(field => field.Name == "职业"), "an existing type only receives missing fields");
TemplateInstaller.Apply(preservedKb, wangyou);
Check(preservedKb.Types.Count == 7 && preservedKb.Types.Contains(customType) &&
    customType.Fields.Contains(customLevel) && customLevel.Description == "作者自定义的等级说明",
    "a same-named existing type and field are preserved and never overwritten");

var independentKb = new KnowledgeBase();
TemplateInstaller.Apply(independentKb, wangyou);
Check(templateTypeIds.Intersect(independentKb.Types.Select(type => type.Id)).Count() == 0 &&
    templateFieldIds.Intersect(independentKb.Types.SelectMany(type => type.Fields).Select(field => field.Id)).Count() == 0,
    "the same template in another book generates independent IDs");

var templateBook = new Book { Title = "模板持久化", Knowledge = new KnowledgeBase() };
TemplateInstaller.Apply(templateBook.Knowledge, wangyou);
templateStore.Save(templateBook);
Book reloadedTemplateBook = templateStore.Load(new()).Single(book => book.Id == templateBook.Id);
Check(reloadedTemplateBook.SchemaVersion == 5 && reloadedTemplateBook.Knowledge!.Types.Count == 7 &&
    reloadedTemplateBook.Knowledge.AppliedTemplates.Count == 1 &&
    reloadedTemplateBook.Knowledge.AppliedTemplates[0].TemplateId == "wangyou" &&
    KnowledgeRules.StructuralProblem(reloadedTemplateBook.Knowledge) == null,
    "template types and the applied-template record survive save and reload");
TemplateInstaller.Apply(reloadedTemplateBook.Knowledge!, wangyou);
Check(reloadedTemplateBook.Knowledge!.Types.Count == 7 &&
    reloadedTemplateBook.Knowledge.Types.SelectMany(type => type.Fields).Count() == templateFieldIds.Count,
    "reapplying after reload still cannot duplicate types or fields");

// The applied record, not current names, decides whether a template may run again. Renaming or
// deleting generated content must never make the installer recreate it.
var gatedKb = new KnowledgeBase();
TemplateInstaller.Apply(gatedKb, wangyou);
KbType gatedRole = gatedKb.Types.Single(type => type.Name == "角色");
gatedRole.Name = "冒险者";
KbField gatedLevel = gatedRole.Fields.Single(field => field.Name == "等级");
gatedLevel.Name = "魂力等级";
TemplatePlan gatedPlan = TemplateInstaller.Plan(gatedKb, wangyou);
Check(gatedPlan.AlreadyApplied && !gatedPlan.HasChanges && gatedKb.Types.Count == 7 &&
    gatedKb.Types.All(type => type.Name != "角色") &&
    gatedKb.Types.SelectMany(type => type.Fields).All(field => field.Name != "等级"),
    "reapplying after renaming a type or field does not restore the old names");
gatedRole.Fields.Remove(gatedLevel);
TemplateInstaller.Apply(gatedKb, wangyou);
Check(!TemplateInstaller.Plan(gatedKb, wangyou).HasChanges && gatedKb.Types.Count == 7 &&
    gatedRole.Fields.All(field => field.Name != "等级"),
    "reapplying after deleting a generated field does not recreate it");
var gatedBook = new Book { Title = "模板改名持久化", Knowledge = gatedKb };
templateStore.Save(gatedBook);
Book gatedReloaded = templateStore.Load(new()).Single(book => book.Id == gatedBook.Id);
KbType reloadedRole = gatedReloaded.Knowledge!.Types.Single(type => type.Name == "冒险者");
reloadedRole.Name = "再次改名";
Check(!TemplateInstaller.Plan(gatedReloaded.Knowledge, wangyou).HasChanges &&
    gatedReloaded.Knowledge.Types.Count == 7,
    "the applied record survives save and reload and still blocks duplication");

// Template records are a version-5 payload. Existing v2/v3/v4 books that receive their first
// template must move to v5 and keep the exact original bytes as an upgrade snapshot.
for (int startVersion = 2; startVersion <= 4; startVersion++)
{
    var versioned = new Book
    {
        Title = "版本升级" + startVersion,
        Entries = new() { new Entry { Kind = "章节", Title = "第一章", Text = "正文" } },
        Knowledge = new KnowledgeBase()
    };
    versioned.Knowledge.Types.Add(new KbType { Name = "人物" });
    versioned.Knowledge.Cards.Add(new KbCard { TypeId = versioned.Knowledge.Types[0].Id, Title = "甲" });
    templateStore.Save(versioned);
    if (startVersion >= 3)
    {
        versioned.Map = new NovelMap
        {
            Markers = new() { new MapMarker { Name = "港口", Kind = MapMarkerKind.Port, X = 0.4, Y = 0.5 } }
        };
        templateStore.Save(versioned);
    }
    if (startVersion >= 4)
    {
        versioned.Map!.Terrain = LegacyTerrain();
        templateStore.Save(versioned);
    }
    Check(versioned.SchemaVersion == startVersion, $"a fixture book starts at schema v{startVersion}");
    byte[] originalBytes = File.ReadAllBytes(templateStore.PathFor(versioned));
    TemplateInstaller.Apply(versioned.Knowledge!, wangyou);
    templateStore.Save(versioned);
    string? templateSnapshot = templateStore.LastUpgradeBackup;
    Check(versioned.SchemaVersion == 5 && templateSnapshot != null &&
        Path.GetFileName(templateSnapshot).Contains(".before-template-v" + startVersion + "-", StringComparison.Ordinal) &&
        File.ReadAllBytes(templateSnapshot).SequenceEqual(originalBytes),
        $"the first template install upgrades v{startVersion} to v5 and snapshots the original bytes");
    Book upgraded = BookStore.ReadBackup(templateStore.PathFor(versioned));
    Check(upgraded.SchemaVersion == 5 && upgraded.Knowledge!.AppliedTemplates.Count == 1,
        $"the v5 file keeps the applied-template record after reload");
}

var noTemplateBook = new Book
{
    Title = "无模板旧书",
    Entries = new() { new Entry { Kind = "章节", Title = "第一章", Text = "正文" } },
    Knowledge = new KnowledgeBase()
};
noTemplateBook.Knowledge.Types.Add(new KbType { Name = "人物" });
noTemplateBook.Knowledge.Cards.Add(new KbCard { TypeId = noTemplateBook.Knowledge.Types[0].Id, Title = "甲" });
templateStore.Save(noTemplateBook);
if (noTemplateBook.SchemaVersion == 2)
{
    noTemplateBook.Map = new NovelMap { Markers = new() { new MapMarker { Name = "村", X = 0.2, Y = 0.2 } } };
    templateStore.Save(noTemplateBook);
}
noTemplateBook.Map!.Terrain = TerrainPresets.Create();
templateStore.Save(noTemplateBook);
string? tileSnapshot = templateStore.LastUpgradeBackup;
byte[] tileBefore = tileSnapshot == null ? Array.Empty<byte>() : File.ReadAllBytes(tileSnapshot);
templateStore.Save(noTemplateBook);
Check(noTemplateBook.SchemaVersion == 6 && tileSnapshot != null &&
    Path.GetFileName(tileSnapshot).Contains(".before-day16-v") && tileBefore.Length > 0 &&
    templateStore.LastUpgradeBackup == null &&
    File.ReadAllText(templateStore.PathFor(noTemplateBook)).Contains("\"SchemaVersion\": 6", StringComparison.Ordinal),
    "adding tile-map asset keys moves a template-free book to version 6 exactly once");

var failedUpgrade = new Book
{
    Title = "升级失败",
    Entries = new() { new Entry { Kind = "章节", Title = "第一章", Text = "正文" } },
    Knowledge = new KnowledgeBase()
};
failedUpgrade.Knowledge.Types.Add(new KbType { Name = "人物" });
failedUpgrade.Knowledge.Cards.Add(new KbCard { TypeId = failedUpgrade.Knowledge.Types[0].Id, Title = "甲" });
templateStore.Save(failedUpgrade);
Check(failedUpgrade.SchemaVersion == 2, "the failed-upgrade fixture starts at v2");
byte[] failedOriginal = File.ReadAllBytes(templateStore.PathFor(failedUpgrade));
TemplateInstaller.Apply(failedUpgrade.Knowledge!, wangyou);
bool upgradeFailed = false;
using (var upgradeLock = new FileStream(templateStore.PathFor(failedUpgrade), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
{
    try { templateStore.Save(failedUpgrade); }
    catch (IOException) { upgradeFailed = true; }
}
Check(upgradeFailed && failedUpgrade.SchemaVersion == 2 &&
    failedUpgrade.Knowledge!.AppliedTemplates.Count == 1 &&
    File.ReadAllBytes(templateStore.PathFor(failedUpgrade)).SequenceEqual(failedOriginal),
    "a failed template upgrade leaves the old file and version intact and keeps the applied draft");

var emptiedTemplateBook = new Book { Title = "删除模板类型", Knowledge = new KnowledgeBase() };
TemplateInstaller.Apply(emptiedTemplateBook.Knowledge, wangyou);
emptiedTemplateBook.Knowledge.Types.Clear();
templateStore.Save(emptiedTemplateBook);
Book emptiedReloaded = BookStore.ReadBackup(templateStore.PathFor(emptiedTemplateBook));
Check(emptiedReloaded.SchemaVersion == 5 && emptiedReloaded.Knowledge!.Types.Count == 0 &&
    emptiedReloaded.Knowledge.AppliedTemplates.Count == 1,
    "deleting every generated type keeps the record and the v5 protection");

var oldRecordPath = Path.Combine(templateRoot, "old-record.json");
var oldRecordBook = new Book
{
    SchemaVersion = 4, Title = "旧版本带模板记录",
    Entries = new() { new Entry { Kind = "章节", Title = "第一章", Text = "正文" } },
    Knowledge = new KnowledgeBase()
};
oldRecordBook.Knowledge.AppliedTemplates.Add(new KbTemplateUse { TemplateId = "wangyou", Version = 1 });
File.WriteAllText(oldRecordPath, JsonSerializer.Serialize(oldRecordBook));
// day16 0-1: a day15 build could legally write a template record before the file was re-saved,
// so the record is read and kept instead of blocking the book. The next real save upgrades and
// snapshots the original bytes.
Book oldRecordLoaded = BookStore.ReadBackup(oldRecordPath);
Check(oldRecordLoaded.SchemaVersion == 4 &&
    oldRecordLoaded.Knowledge!.AppliedTemplates.Count == 1 &&
    oldRecordLoaded.Knowledge.AppliedTemplates[0].TemplateId == "wangyou",
    "a pre-v5 file claiming a template record loads with the record intact (day16 0-1)");
Check(File.ReadAllText(oldRecordPath).Contains("\"AppliedTemplates\"", StringComparison.Ordinal),
    "reading a pre-v5 template record does not rewrite the file (day16 0-1)");

var legacyNode = JsonNode.Parse(JsonSerializer.Serialize(templateKb))!.AsObject();
legacyNode.Remove("AppliedTemplates");
KnowledgeBase legacyKb = legacyNode.Deserialize<KnowledgeBase>()!;
Check(legacyKb.AppliedTemplates != null && legacyKb.AppliedTemplates.Count == 0 &&
    KnowledgeRules.StructuralProblem(legacyKb) == null,
    "a knowledge base written before templates load with an empty applied-template list");

var duplicateUseKb = new KnowledgeBase();
duplicateUseKb.AppliedTemplates.Add(new KbTemplateUse { TemplateId = "wangyou", Version = 1 });
duplicateUseKb.AppliedTemplates.Add(new KbTemplateUse { TemplateId = "wangyou", Version = 1 });
Check(KnowledgeRules.StructuralProblem(duplicateUseKb) != null,
    "duplicate applied-template records are rejected structurally");
duplicateUseKb.AppliedTemplates.Clear();
duplicateUseKb.AppliedTemplates.Add(new KbTemplateUse { TemplateId = "wangyou", Version = 0 });
Check(KnowledgeRules.StructuralProblem(duplicateUseKb) != null,
    "an applied-template record with an invalid version is rejected structurally");

var assetIds = MapAssets.All.Select(asset => asset.Id).ToList();
Check(MapAssets.All.Count == 9 && assetIds.Distinct(StringComparer.Ordinal).Count() == 9,
    "the first pixel asset batch has nine uniquely identified assets");
Check(MapAssets.All.Count(asset => !asset.IsTerrain) == 5 &&
    MapAssets.All.Count(asset => asset.IsTerrain) == 4,
    "the batch contains five place pictures and four water stamps");
Check(MapAssets.Find("village")?.MarkerKind == MapMarkerKind.Village &&
    MapAssets.Find("harbor")?.MarkerKind == MapMarkerKind.Port &&
    MapAssets.ForMarker(MapMarkerKind.Cave) == null &&
    MapAssets.ForMarker(MapMarkerKind.Custom) == null,
    "place assets map to the existing marker kinds and cave/custom keep their vector fallback");

bool masksValid = true;
foreach (var stamp in MapAssets.All.Where(asset => asset.IsTerrain))
{
    if (stamp.Mask is not { } mask || mask.Count == 0) { masksValid = false; continue; }
    int width = mask[0].Length;
    if (mask.Any(row => row.Length != width || row.Any(ch => ch is not ('#' or '.')))) masksValid = false;
    if (stamp.Pixels.Count == 0) masksValid = false;
    int marked = mask.Sum(row => row.Count(ch => ch == '#'));
    var cells = MapAssets.Footprint(stamp, 20, 20, 0).ToList();
    if (cells.Count != marked || cells.Any(cell => cell.Column is < 0 or >= 40 || cell.Row is < 0 or >= 40))
        masksValid = false;
    var rotated = MapAssets.Footprint(stamp, 20, 20, 1).ToList();
    if (rotated.Count != marked) masksValid = false;
    if (width != mask.Count && rotated.SequenceEqual(cells)) masksValid = false;
}
Check(masksValid, "terrain stamp masks are rectangular, centred, and rotate to a valid footprint");

var rectangle = new[,] { { true, false, true }, { false, true, false } };
var turned = MapAssets.Rotate(rectangle, 1);
Check(turned.GetLength(0) == 3 && turned.GetLength(1) == 2 &&
    turned[0, 1] && turned[1, 0] && turned[2, 1],
    "rotating a stamp mask clockwise by ninety degrees keeps every marked cell");
var back = MapAssets.Rotate(MapAssets.Rotate(MapAssets.Rotate(turned, 1), 1), 1);
Check(back.GetLength(0) == 2 && back.GetLength(1) == 3 && back[0, 0] && back[0, 2] && back[1, 1],
    "four quarter turns return a stamp mask to its original shape");

Novelsoul.Localization.Set("ja-JP");
bool translated = MapAssets.All.All(asset => !string.IsNullOrWhiteSpace(asset.DisplayName));
Novelsoul.Localization.Set("en-US");
translated &= MapAssets.All.All(asset => !string.IsNullOrWhiteSpace(asset.DisplayName));
Novelsoul.Localization.Set("zh-CN");
Check(translated && MapAssets.Find("river-fork")!.DisplayName == "分叉河道",
    "every pixel asset has a non-empty three-language name");

NovelsoulChecks.Day16CoreChecks.Run(store, root, Check);
NovelsoulChecks.Task13CoreChecks.Run(root, Check);
NovelsoulChecks.Task14CoreChecks.Run(root, Check);
NovelsoulChecks.Task15CoreChecks.Run(root, Check);
NovelsoulChecks.Task16CoreChecks.Run(root, Check);
NovelsoulChecks.Task17CoreChecks.Run(root, Check);
NovelsoulChecks.Task18CoreChecks.Run(root, Check);
NovelsoulChecks.Task19CoreChecks.Run(root, Check);
NovelsoulChecks.Task20CoreChecks.Run(root, Check);
NovelsoulChecks.Task20_5CoreChecks.Run(root, Check);
NovelsoulChecks.Task21CoreChecks.Run(root, Check);
NovelsoulChecks.Task22CoreChecks.Run(root, Check);
NovelsoulChecks.Task22_5CoreChecks.Run(root, Check);
NovelsoulChecks.Task23CoreChecks.Run(root, Check);
NovelsoulChecks.Task24CoreChecks.Run(root, Check);
NovelsoulChecks.Task25CoreChecks.Run(root, Check);
NovelsoulChecks.Task26CoreChecks.Run(Check);
NovelsoulChecks.Task27CoreChecks.Run(Check);

Console.WriteLine("Checks complete. Test data retained at: " + root);

public sealed class SixthGenBook
{
    public int SchemaVersion { get; set; }
}

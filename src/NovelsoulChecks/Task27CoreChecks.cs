using System.Text.RegularExpressions;
using Novelsoul;

namespace NovelsoulChecks;

internal static class Task27CoreChecks
{
    public static void Run(Action<bool, string> check)
    {
        RunBackwardCompatAndCrudChecks(check);
        RunMapLocationAndGraphEvolutionChecks(check);
        RunAiDraftParserChecks(check);
        RunLocalizationChecks(check);
    }

    private static void RunBackwardCompatAndCrudChecks(Action<bool, string> check)
    {
        string dir = Path.Combine(Path.GetTempPath(), "novelsoul-t27-core-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new BookStore(dir);
            var legacy = new Book
            {
                Title = "旧书兼容",
                Entries = [new Entry { Kind = "章节", Title = "第一章", Text = "正文不变。" }]
            };
            store.Save(legacy);
            string legacyJson = File.ReadAllText(store.PathFor(legacy));
            check(!legacyJson.Contains("\"Timeline\"") && legacy.SchemaVersion == 1,
                "Task27: Legacy book omits Timeline payload and keeps SchemaVersion unchanged");

            var ch1 = new Entry { Kind = "章节", Title = "第一章", Text = "正文A" };
            var ch2 = new Entry { Kind = "章节", Title = "第二章", Text = "正文B" };
            var book = new Book { Title = "时间轴测试书", Entries = [ch1, ch2] };

            var ev1 = TimelineEvolutionModel.AddEvent(book, new TimelineEvent
            {
                Era = "建安十三年", DateLabel = "春", Title = "长坂坡", ChapterId = ch1.Id
            });
            var ev2 = TimelineEvolutionModel.AddEvent(book, new TimelineEvent
            {
                Era = "建安十三年", DateLabel = "冬", Title = "赤壁之战", ChapterId = ch2.Id
            });

            check(TimelineEvolutionModel.MoveEvent(book, ev2.Id, -1) &&
                  TimelineEvolutionModel.GetOrderedEvents(book)[0].Id == ev2.Id,
                "Task27: MoveEvent reorders timeline events deterministically");
            TimelineEvolutionModel.MoveEvent(book, ev2.Id, 1);

            check(TimelineEvolutionModel.QueryEvents(book, era: "建安十三年", query: "赤壁").Single().Id == ev2.Id,
                "Task27: QueryEvents filters by era and keyword");

            store.Save(book);
            var loaded = store.Load(new()).Single(b => b.Id == book.Id);
            check(loaded.Timeline != null && loaded.Timeline.Events.Count == 2 &&
                  loaded.Timeline.Events[0].Title == "长坂坡",
                "Task27: Book.Timeline round-trips cleanly through BookStore");

            TimelineEvolutionModel.RemoveEvent(loaded, ev1.Id);
            check(loaded.Timeline!.Events.Count == 1 && loaded.Timeline.Events[0].Order == 1,
                "Task27: RemoveEvent deletes event and normalizes remaining Order values");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    private static void RunMapLocationAndGraphEvolutionChecks(Action<bool, string> check)
    {
        var book = BuiltInShowcaseBooks.Create(ShowcaseEdition.Chinese);
        List<MapLocationRef> locations = TimelineEvolutionModel.EnumerateMapLocations(book);
        check(locations.Any(l => l.Depth == 1) && locations.Any(l => l.Depth == 2) && locations.Any(l => l.Depth == 3),
            "Task27: EnumerateMapLocations covers depth 1, 2, and 3 map markers");

        var chars = CharacterModel.Characters(book);
        KbCard hero = chars[0];
        KbCard ally = chars[1];
        string origFaction = CharacterModel.GetFaction(hero);

        var ch1 = book.Entries.First(e => e.Kind == "章节");
        var ev1 = TimelineEvolutionModel.AddEvent(book, new TimelineEvent
        {
            Era = "测试纪年", DateLabel = "元年", Title = "初盟", ChapterId = ch1.Id,
            MapId = locations[0].MapId, MarkerId = locations[0].MarkerId,
            CharacterIds = [hero.Id, ally.Id]
        });
        var ev2 = TimelineEvolutionModel.AddEvent(book, new TimelineEvent
        {
            Era = "测试纪年", DateLabel = "三年", Title = "决裂", ChapterId = ch1.Id,
            CharacterIds = [hero.Id, ally.Id]
        });

        check(TimelineEvolutionModel.GetEventsForMarker(book, locations[0].MapId, locations[0].MarkerId).Single().Id == ev1.Id,
            "Task27: GetEventsForMarker resolves linked timeline events");

        TimelineEvolutionModel.AddCharacterChange(book, new CharacterStateChange
        {
            CharacterId = hero.Id, TimelineEventId = ev2.Id,
            StageLabel = "自立", FactionOverride = "新势力", StatusSummary = "另立山头", IsDeceased = true
        });
        TimelineEvolutionModel.AddRelationChange(book, new RelationStageChange
        {
            SourceCharacterId = hero.Id, TargetCharacterId = ally.Id,
            TimelineEventId = ev1.Id, Label = "结盟", Category = RelationCategory.Friendly, Strength = RelationStrength.Deep
        });
        TimelineEvolutionModel.AddRelationChange(book, new RelationStageChange
        {
            SourceCharacterId = hero.Id, TargetCharacterId = ally.Id,
            TimelineEventId = ev2.Id, Label = "反目", Category = RelationCategory.Hostile, Ended = true
        });

        EvolvedGraphSnapshot snap1 = TimelineEvolutionModel.BuildGraphAtStep(book, 0);
        check(snap1.Graph.ById[hero.Id].Faction == origFaction &&
              snap1.Graph.Edges.Any(e => e.SourceId == hero.Id && e.TargetId == ally.Id && e.FieldName == "结盟"),
            "Task27: BuildGraphAtStep(0) applies event-1 alliance without event-2 changes");

        EvolvedGraphSnapshot snap2 = TimelineEvolutionModel.BuildGraphAtStep(book, 1);
        check(snap2.Graph.ById[hero.Id].Faction == "新势力" &&
              snap2.Graph.ById[hero.Id].Title.Contains("(†)") &&
              !snap2.Graph.Edges.Any(e => e.SourceId == hero.Id && e.TargetId == ally.Id),
            "Task27: BuildGraphAtStep(1) applies faction override, deceased mark, and ended relation");

        check(CharacterModel.GetFaction(hero) == origFaction,
            "Task27: BuildGraphAtStep never mutates raw book.Knowledge cards");
    }

    private static void RunAiDraftParserChecks(Action<bool, string> check)
    {
        string raw = "<think>analyze chapter</think>\n```json\n{\"events\":[{\"era\":\"建安\",\"dateLabel\":\"秋\",\"title\":\"官渡\",\"summary\":\"决战\"}]}\n```";
        var drafts = TimelineEvolutionModel.ParseAiTimelineDrafts(raw, Guid.NewGuid());
        check(drafts.Count == 1 && drafts[0].Era == "建安" && drafts[0].Title == "官渡",
            "Task27: ParseAiTimelineDrafts strips think/fence blocks and parses events");

        var bad = TimelineEvolutionModel.ParseAiTimelineDrafts("{not valid json");
        check(bad.Count == 0, "Task27: ParseAiTimelineDrafts returns empty list for malformed JSON");
    }

    private static void RunLocalizationChecks(Action<bool, string> check)
    {
        var placeholderRx = new Regex(@"\{\d+\}");
        var t27Keys = Strings.All.Where(e =>
            e.Key.StartsWith("Tl.", StringComparison.Ordinal) ||
            e.Key.StartsWith("Evo.", StringComparison.Ordinal) ||
            e.Key.StartsWith("G.Timeline", StringComparison.Ordinal) ||
            e.Key.StartsWith("M.OpenTimeline", StringComparison.Ordinal) ||
            e.Key == "W.ReturnToTimeline").ToList();

        bool allOk = t27Keys.Count >= 45;
        foreach (var entry in t27Keys)
        {
            if (string.IsNullOrWhiteSpace(entry.Zh) || string.IsNullOrWhiteSpace(entry.Ja) || string.IsNullOrWhiteSpace(entry.En))
            {
                allOk = false;
                break;
            }
            var zhP = placeholderRx.Matches(entry.Zh).Select(m => m.Value).Distinct().OrderBy(x => x).ToList();
            var jaP = placeholderRx.Matches(entry.Ja).Select(m => m.Value).Distinct().OrderBy(x => x).ToList();
            var enP = placeholderRx.Matches(entry.En).Select(m => m.Value).Distinct().OrderBy(x => x).ToList();
            if (!zhP.SequenceEqual(jaP) || !zhP.SequenceEqual(enP))
            {
                allOk = false;
                break;
            }
        }
        check(allOk, $"Task27: All {t27Keys.Count} Task27 strings are non-empty with matching placeholders across ZH/JA/EN");
    }
}

using System.IO;
using System.Windows;
using System.Windows.Controls;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

internal static partial class Program
{
    private static void RunTask27WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task-27 window checks (global timeline, 3-way jump, graph evolution slider)");
        string dir = Path.Combine(root, "task27-win");
        Directory.CreateDirectory(dir);
        var store = new BookStore(dir);

        var book = BuiltInShowcaseBooks.Create(ShowcaseEdition.Chinese);
        var ch1 = book.Entries.First(e => e.Kind == "章节");
        string originalProse = ch1.Text;
        var chars = CharacterModel.Characters(book);
        KbCard hero = chars[0];
        KbCard ally = chars[1];
        var subLoc = TimelineEvolutionModel.EnumerateMapLocations(book).First(l => l.Depth >= 2);

        var ev1 = TimelineEvolutionModel.AddEvent(book, new TimelineEvent
        {
            Era = "建安十三年", DateLabel = "秋", Title = "同盟议事", ChapterId = ch1.Id,
            MapId = subLoc.MapId, MarkerId = subLoc.MarkerId, CharacterIds = [hero.Id, ally.Id]
        });
        var ev2 = TimelineEvolutionModel.AddEvent(book, new TimelineEvent
        {
            Era = "建安十三年", DateLabel = "冬", Title = "阵营变故", ChapterId = ch1.Id,
            CharacterIds = [hero.Id, ally.Id]
        });
        TimelineEvolutionModel.AddCharacterChange(book, new CharacterStateChange
        {
            CharacterId = hero.Id, TimelineEventId = ev2.Id,
            StageLabel = "独立", FactionOverride = "演化新势力", StatusSummary = "临时变更"
        });
        TimelineEvolutionModel.AddRelationChange(book, new RelationStageChange
        {
            SourceCharacterId = hero.Id, TargetCharacterId = ally.Id,
            TimelineEventId = ev1.Id, Label = "临时结盟", Category = RelationCategory.Friendly
        });
        store.Save(book);

        var win = new WriterWindow(store);
        try
        {
            win.Show();
            Settle(win);

            // 1. Open TimelineWindow and verify persistence & prose untouched
            var tlWin = win.OpenTimelineWindow();
            Check(tlWin != null && tlWin.EventsList.Items.Count == 2,
                "Task27: TimelineWindow opens and lists both events");

            tlWin!.TitleBox.Text = "同盟议事·已校";
            tlWin.SaveCurrentEventEdits();
            Settle(win);
            Book reloaded = store.Load(new()).Single(b => b.Id == book.Id);
            Check(reloaded.Timeline!.Events[0].Title == "同盟议事·已校" &&
                  reloaded.Entries.First(e => e.Kind == "章节").Text == originalProse,
                "Task27: Saving timeline event persists without mutating chapter prose");

            // 2. Three-way jump: Timeline -> Chapter -> Return to Timeline
            var jumpBtn = Descendants<Button>(tlWin).FirstOrDefault(b => b.Content?.ToString() == L.T("Tl.JumpToChapter"));
            Check(jumpBtn != null && jumpBtn.IsEnabled, "Task27: Timeline Jump to Chapter button is enabled");
            RaiseClick(jumpBtn!);
            Settle(win);
            var returnBtn = Field<Button>(win, "returnToSourceButton");
            Check(returnBtn.IsVisible && returnBtn.Content?.ToString() == L.T("W.ReturnToTimeline"),
                "Task27: Jumping from timeline shows Return to Timeline button in WriterWindow");
            RaiseClick(returnBtn);
            Settle(win);
            Check(win.ActiveTimelineWindow != null, "Task27: Return to Timeline reactivates TimelineWindow");

            // 3. Three-way jump: Timeline -> 3-level Map Marker
            win.OpenMapAtMarker(subLoc.MapId, subLoc.MarkerId);
            Settle(win);
            var activeMapEditor = Field<MapEditorWindow?>(win, "mapEditor");
            Check(activeMapEditor != null && activeMapEditor.SelectedMarker?.Id == subLoc.MarkerId,
                "Task27: Opening map from timeline drills down and focuses target marker");
            activeMapEditor?.Close();
            Pump();

            // 4. CharacterGraphWindow timeline replay slider
            var graphWin = win.OpenCharacterGraphAtEvent(ev1.Id);
            Check(graphWin != null && graphWin.TimelineModeCheck.IsChecked == true,
                "Task27: CharacterGraphWindow opens in timeline replay mode");
            Check(graphWin!.CurrentGraph.Edges.Any(e => e.SourceId == hero.Id && e.TargetId == ally.Id && e.FieldName == "临时结盟"),
                "Task27: Graph replay at event 1 reflects alliance evolution");

            graphWin.TimelineSlider.Value = 1;
            Settle(graphWin);
            Check(graphWin.CurrentGraph.ById[hero.Id].Faction == "演化新势力",
                "Task27: Sliding to event 2 updates character faction in real time");

            graphWin.TimelineModeCheck.IsChecked = false;
            Settle(graphWin);
            Check(graphWin.CurrentGraph.ById[hero.Id].Faction == CharacterModel.GetFaction(hero),
                "Task27: Disabling timeline replay restores raw character faction");
            graphWin.Close();
            Pump();

            // 5. Three-language switching & zero missing keys
            bool langOk = true;
            var missing = new List<string>();
            foreach (string lang in new[] { "zh-CN", "ja-JP", "en-US" })
            {
                L.Set(lang);
                tlWin.ApplyLanguage();
                if (L.MissingKeys.Count > 0)
                {
                    langOk = false;
                    missing.AddRange(L.MissingKeys.Select(k => $"{lang}:{k}"));
                }
            }
            L.Set("zh-CN");
            tlWin.ApplyLanguage();
            Check(langOk, $"Task27: TimelineWindow switches across ZH/JA/EN with zero missing keys ({string.Join(",", missing)})");
            tlWin.Close();
            Pump();

            // 6. Minimum 760x520 layout check
            win.Width = 760;
            win.Height = 520;
            Settle(win);
            var tlBtn = Field<Button>(win, "timelineButton");
            var editor = Field<TextBox>(win, "editor");
            Check(tlBtn.IsVisible && editor.ActualWidth > 180,
                "Task27: Timeline toolbar button and editor stay usable at 760x520");
        }
        finally
        {
            win.Close();
            Pump();
        }
    }
}

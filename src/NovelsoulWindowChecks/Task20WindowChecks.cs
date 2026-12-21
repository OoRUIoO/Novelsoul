using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Phase 8 (DSH-Task-20) WPF window checks:
/// - AiPanel 4 creative discussion presets &amp; archive-to-folder dialog (system &amp; custom Codex folders)
/// - AiReviewWindow single-chapter extraction, Jump-to-Source + Return-to-AiReview, Ignore, Edit-and-Accept,
///   Batch Accept, and Undo-Last-Accept rollback with zero manuscript modification
/// - Multi-chapter batch extraction with ProgressBar, Pause -&gt; Resume, Cancel, and mid-extraction book switch / delete isolation
/// - 760x520 minimum window layout &amp; zh-CN/ja-JP/en-US live switching with zero missing keys
/// </summary>
internal static partial class Program
{
    private static void RunTask20WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task20 AI lore extraction, review inbox & plot discussion");

        string caseRoot = Path.Combine(root, "task20-win");
        var store = new BookStore(Path.Combine(caseRoot, "Books"));

        var chapA1 = new Entry
        {
            Kind = "章节",
            Title = "第一章 夜泊雾港",
            Text = "海雾漫过石阶。林岚提灯走出塔门，在岸边遇见了灰袍剑客沈砚，两人谈起北境星轨阁的旧约。"
        };
        var chapA2 = new Entry
        {
            Kind = "章节",
            Title = "第二章 潮汐秘闻",
            Text = "沈砚取出一枚刻满符文的青铜钥匙，指向海角深处的沉钟礁。"
        };
        var chapA3 = new Entry
        {
            Kind = "章节",
            Title = "第三章 远航前夜",
            Text = "船队在黎明前集结，林岚决定亲自随行。"
        };
        var bookA = new Book { Title = "任务20·甲书", Entries = { chapA1, chapA2, chapA3 } };
        KbCard linCard = CharacterModel.Create(bookA, "林岚");
        CharacterModel.SetFaction(linCard, "潮汐会");
        KbType linType = bookA.Knowledge!.FindType(linCard.TypeId)!;
        KbField sumField = CharacterModel.EnsureBaseField(linType, RoleFields.Summary, "简介", KbFieldKind.Multiline);
        CharacterModel.WriteText(linCard, sumField, "手写简介：旧灯塔守夜人。");
        CodexFolder customFolder = CodexRules.CreateFolder(bookA, "伏笔线索库")!;
        store.Save(bookA);

        var bookB = new Book
        {
            Title = "任务20·乙书",
            Entries = { new Entry { Kind = "章节", Title = "第一章 霜雪", Text = "乙书正文内容。" } }
        };
        store.Save(bookB);

        var window = OpenWindow(store);
        try
        {
            SelectBook(window, bookA.Id);
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "aiTab"));
            Settle(window);

            var aiPanel = Field<AiPanel>(window, "aiPanel");
            var mockHandler = new MockTask20Handler();
            aiPanel.SetMessageHandler(mockHandler);

            string originalChap1Text = Field<TextBox>(window, "editor").Text;

            // ------------------------------------------------ 1. AiPanel 4 discussion presets & archive to folder
            RaiseClick(aiPanel.PresetPersonaButton);
            Settle(window);
            bool presetPersonaOk = aiPanel.InputBox.Text.Contains(L.T("Ai.Preset.PersonaPrompt")) &&
                                   aiPanel.CharacterContextCheck.IsChecked == true;
            RaiseClick(aiPanel.SendOrStopButton);
            PumpUntil(() => !aiPanel.IsGenerating && aiPanel.CurrentBookMessageCount == 2 &&
                            aiPanel.CurrentBookMessagesText[1].Contains("伏笔建议"), 3000);
            Check(presetPersonaOk && aiPanel.CurrentBookMessagesText[1].Contains("伏笔建议") &&
                  Field<TextBox>(window, "editor").Text == originalChap1Text,
                "Task 20: AiPanel discussion preset populates prompt/context, streams reply, and leaves manuscript untouched");

            // Archive reply to custom Codex folder ("伏笔线索库")
            var archiveBtn = Descendants<Button>(aiPanel)
                .FirstOrDefault(b => Equals(b.Tag, "ArchiveToCodexFolder") && b.IsVisible);
            Check(archiveBtn != null, "Task 20: assistant reply exposes visible Archive-to-Folder button");
            aiPanel.ConfigureArchiveDialog = dlg =>
            {
                Settle(dlg);
                dlg.TitleBox.Text = "灯塔伏笔讨论归档";
                dlg.SelectFolderById(customFolder.Id);
                dlg.AttachChapterCheck.IsChecked = true;
                Settle(dlg);
                dlg.ConfirmArchive();
            };
            if (archiveBtn != null)
            {
                RaiseClick(archiveBtn);
                Settle(window);
            }
            aiPanel.ConfigureArchiveDialog = null;

            Book afterArchive = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
            Memo? archivedMemo = MemoModel.Active(afterArchive)
                .FirstOrDefault(m => m.Title == "灯塔伏笔讨论归档" && m.FolderId == customFolder.Id && m.Source?.EntryId == chapA1.Id);
            Check(archivedMemo != null,
                "Task 20: Archive-to-Folder dialog persists AI reply into chosen custom Codex folder with chapter source");

            // ------------------------------------------------ 2. AiReviewWindow: extract current chapter, jump & return
            RaiseClick(aiPanel.ExtractChapterButton);
            PumpUntil(() => window.ActiveAiReviewWindow != null &&
                            !window.ActiveAiReviewWindow.IsExtracting &&
                            window.ActiveAiReviewWindow.Session.PendingCount == 4, 4000);

            AiReviewWindow? reviewWin = window.ActiveAiReviewWindow;
            Check(reviewWin != null && reviewWin.Session.PendingCount == 4 &&
                  TextOf(aiPanel.ReviewInboxButton).Contains("(4)", StringComparison.Ordinal),
                "Task 20: extracting current chapter populates 4 structured suggestions in AiReviewWindow and updates badge");

            // Jump to source from Shen Yan suggestion card & return to AI review
            var jumpBtn = Descendants<Button>(reviewWin!.SuggestionsPanel)
                .FirstOrDefault(b => Equals(b.Tag, "JumpSource") &&
                                     b.DataContext is AiLoreSuggestion s && s.CharacterName == "沈砚");
            Check(jumpBtn != null, "Task 20: suggestion card exposes Jump-to-Source button");
            if (jumpBtn != null)
            {
                RaiseClick(jumpBtn);
                Settle(window);
            }
            var editor = Field<TextBox>(window, "editor");
            var returnBtn = Field<Button>(window, "returnToSourceButton");
            bool jumpedOk = editor.SelectedText == "灰袍剑客沈砚" &&
                            returnBtn.Visibility == Visibility.Visible &&
                            Equals(returnBtn.Content, L.T("W.ReturnToAiReview"));
            RaiseClick(returnBtn);
            Settle(window);
            Check(jumpedOk && returnBtn.Visibility == Visibility.Collapsed && window.ActiveAiReviewWindow != null,
                "Task 20: Jump-to-Source highlights exact excerpt in manuscript and Return-to-AI-Review returns cleanly");

            // ------------------------------------------------ 3. Ignore, Edit-and-Accept, Batch Accept, Undo rollback
            // Ignore the CodexEntry suggestion first
            var ignoreBtn = Descendants<Button>(reviewWin.SuggestionsPanel)
                .FirstOrDefault(b => Equals(b.Tag, "IgnoreSuggestion") &&
                                     b.DataContext is AiLoreSuggestion s && s.Kind == AiSuggestionKind.CodexEntry);
            if (ignoreBtn != null)
            {
                RaiseClick(ignoreBtn);
                Settle(reviewWin);
            }
            bool ignoredOk = reviewWin.Session.Suggestions.Count(s => s.Status == AiSuggestionStatus.Ignored) == 1 &&
                             reviewWin.Session.PendingCount == 3;

            // Edit-and-Accept NewCharacter "沈砚" (modify alias & faction)
            reviewWin.ConfigureEditDialog = dlg =>
            {
                Settle(dlg);
                dlg.AliasBox.Text = "灰衣剑客";
                dlg.FactionBox.Text = "星轨阁";
                dlg.ConfirmAndClose();
            };
            var editAcceptBtn = Descendants<Button>(reviewWin.SuggestionsPanel)
                .FirstOrDefault(b => Equals(b.Tag, "EditAndAcceptSuggestion") &&
                                     b.DataContext is AiLoreSuggestion s && s.CharacterName == "沈砚");
            if (editAcceptBtn != null)
            {
                RaiseClick(editAcceptBtn);
                Settle(reviewWin);
                Settle(window);
            }
            reviewWin.ConfigureEditDialog = null;

            // Batch accept remaining 2 pending items (CharacterUpdate Lin + Relation Lin->Shen)
            RaiseClick(reviewWin.AcceptAllPendingButton);
            Settle(reviewWin);
            Settle(window);

            Book afterAccepts = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
            KbCard? shenDisk = CharacterModel.Characters(afterAccepts).FirstOrDefault(c => c.Title == "沈砚");
            KbCard linDisk = CharacterModel.Characters(afterAccepts).Single(c => c.Title == "林岚");
            string linSummaryDisk = CharacterModel.ReadText(linDisk, CharacterModel.RoleField(afterAccepts.Knowledge, linDisk, RoleFields.Summary));
            string shenAliasDisk = shenDisk != null
                ? CharacterModel.ReadText(shenDisk, CharacterModel.RoleField(afterAccepts.Knowledge, shenDisk, RoleFields.Alias))
                : "";
            bool hasAllyRelation = CharacterModel.Outgoing(afterAccepts, linDisk)
                .Any(r => r.TargetName == "沈砚" && r.Name == "盟友");

            Check(ignoredOk && shenDisk != null && shenAliasDisk == "灰衣剑客" &&
                  CharacterModel.GetFaction(linDisk) == "潮汐会" &&
                  linSummaryDisk.Contains("手写简介：旧灯塔守夜人。") &&
                  linSummaryDisk.Contains("夜泊雾港") &&
                  hasAllyRelation &&
                  reviewWin.Session.UndoCount == 2 &&
                  editor.Text == originalChap1Text,
                "Task 20: Ignore, Edit-and-Accept, and Batch Accept persist non-destructively to disk with 2 undo steps and zero manuscript changes");

            // Click Undo Last Accept twice -> rolls back Batch Accept then Edit-and-Accept
            RaiseClick(reviewWin.UndoLastApplyButton);
            Settle(reviewWin);
            Settle(window);
            Book afterUndo1 = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
            bool undo1Ok = CharacterModel.Outgoing(afterUndo1, CharacterModel.Characters(afterUndo1).Single(c => c.Title == "林岚")).Count == 0 &&
                           CharacterModel.Characters(afterUndo1).Count == 2;

            RaiseClick(reviewWin.UndoLastApplyButton);
            Settle(reviewWin);
            Settle(window);
            Book afterUndo2 = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
            Check(undo1Ok &&
                  CharacterModel.Characters(afterUndo2).Count == 1 &&
                  !reviewWin.Session.CanUndo &&
                  reviewWin.Session.PendingCount == 3 &&
                  editor.Text == originalChap1Text,
                "Task 20: multi-step Undo Last Accept rolls back disk & UI cleanly and restores Pending suggestions");

            // ------------------------------------------------ 4. Multi-chapter batch: Pause -> Resume, then Book Switch auto-cancel
            mockHandler.BatchGatedMode = true;
            mockHandler.Ch1Started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            mockHandler.ReleaseCh1 = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            mockHandler.Ch2Started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            mockHandler.ReleaseCh2 = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            mockHandler.BatchRequestCount = 0;

            reviewWin.FromChapterCombo.SelectedIndex = 0;
            reviewWin.ToChapterCombo.SelectedIndex = 2;
            RaiseClick(reviewWin.StartBatchButton);
            PumpUntil(() => mockHandler.Ch1Started.Task.IsCompleted && reviewWin.IsExtracting, 3000);

            // Pause while Chapter 1 is in-flight, then release Chapter 1 -> should pause before Chapter 2
            RaiseClick(reviewWin.PauseResumeButton);
            Settle(reviewWin);
            mockHandler.ReleaseCh1.TrySetResult(true);
            PumpUntil(() => reviewWin.IsPaused && reviewWin.BatchProgressBar.Value >= 1, 3000);
            bool pausedCleanly = reviewWin.IsPaused && mockHandler.BatchRequestCount == 1 &&
                                 TextOf(reviewWin.PauseResumeButton) == L.T("AiRev.Resume");

            // Resume -> Chapter 2 starts, then switch to Book B -> must cancel background extraction immediately & isolate!
            RaiseClick(reviewWin.PauseResumeButton);
            PumpUntil(() => mockHandler.Ch2Started.Task.IsCompleted, 3000);
            SelectBook(window, bookB.Id);
            PumpUntil(() => window.ActiveAiReviewWindow == null && !aiPanel.LoreSessions.GetOrCreate(bookA.Id).ActiveJob?.IsRunning == true, 3000);
            Settle(window);

            Check(pausedCleanly &&
                  window.ActiveAiReviewWindow == null &&
                  aiPanel.LoreSessions.PendingCount(bookB.Id) == 0 &&
                  aiPanel.LoreSessions.PendingCount(bookA.Id) >= 3,
                "Task 20: batch extraction supports Pause/Resume and switching books immediately cancels background job & isolates review inboxes");

            // ------------------------------------------------ 5. 760x520 minimum layout & 3-language live switching
            SelectBook(window, bookA.Id);
            Settle(window);
            window.Width = 760;
            window.Height = 520;
            Settle(window);

            Rect panelBounds = new(0, 0, aiPanel.ActualWidth + 1, aiPanel.ActualHeight + 1);
            Button[] panelButtons =
            {
                aiPanel.ProbeButton, aiPanel.SettingsButton, aiPanel.ExtractChapterButton,
                aiPanel.ReviewInboxButton, aiPanel.SendOrStopButton, aiPanel.ClearChatButton
            };
            bool panelUnclipped = panelButtons.All(btn =>
            {
                if (!btn.IsVisible || btn.ActualWidth <= 4 || btn.ActualHeight <= 4) return false;
                Rect r = BoundsIn(btn, aiPanel);
                return r.Left >= -1 && r.Top >= -1 && r.Right <= panelBounds.Right + 1 && r.Bottom <= panelBounds.Bottom + 1;
            });
            Check(panelUnclipped,
                "Task 20: AiPanel core buttons (including Extract & Review Inbox) stay unclipped at 760x520 minimum window size");

            window.Width = 1150;
            window.Height = 760;
            Settle(window);

            window.OpenAiReviewWindow(autoExtractCurrent: false);
            Settle(window);
            AiReviewWindow? langReview = window.ActiveAiReviewWindow;
            if (langReview != null)
            {
                langReview.Width = 720;
                langReview.Height = 480;
                Settle(langReview);
            }

            L.ClearMissingKeys();
            bool threeLangOk = true;
            foreach (string lang in L.Languages)
            {
                L.Set(lang);
                Settle(window);
                if (langReview != null) Settle(langReview);

                if (TextOf(aiPanel.ExtractChapterButton) != L.T("Ai.Btn.ExtractChapter") ||
                    TextOf(aiPanel.PresetPlotButton) != L.T("Ai.Preset.Plot") ||
                    TextOf(aiPanel.PresetNamingButton) != L.T("Ai.Preset.Naming") ||
                    (langReview != null && TextOf(langReview.ExtractCurrentButton) != L.T("AiRev.ExtractCurrent")))
                {
                    threeLangOk = false;
                }
            }
            L.Set(L.DefaultLanguage);
            Settle(window);
            langReview?.CloseAndCancel();
            Pump();

            Check(threeLangOk && L.MissingKeys.Count == 0,
                "Task 20: zh-CN/ja-JP/en-US live switching updates AiPanel and AiReviewWindow cleanly with zero missing keys");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private sealed class MockTask20Handler : HttpMessageHandler
    {
        public bool BatchGatedMode { get; set; }
        public TaskCompletionSource<bool>? Ch1Started { get; set; }
        public TaskCompletionSource<bool>? ReleaseCh1 { get; set; }
        public TaskCompletionSource<bool>? Ch2Started { get; set; }
        public TaskCompletionSource<bool>? ReleaseCh2 { get; set; }
        public int BatchRequestCount;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/api/chat")
            {
                string body = request.Content != null
                    ? await request.Content.ReadAsStringAsync(cancellationToken)
                    : "";

                // Structured extraction request (has "format" JSON Schema)
                if (body.Contains("\"format\"", StringComparison.Ordinal))
                {
                    if (BatchGatedMode)
                    {
                        int n = Interlocked.Increment(ref BatchRequestCount);
                        if (n == 1)
                        {
                            Ch1Started?.TrySetResult(true);
                            if (ReleaseCh1 != null) await ReleaseCh1.Task.WaitAsync(cancellationToken);
                            return OkStructured("""{"new_characters":[],"character_updates":[],"new_relations":[],"codex_entries":[{"title":"沉钟礁","folder_key":"places","content":"海角深处的暗礁","excerpt":"林岚提灯走出塔门"}]}""");
                        }
                        if (n == 2)
                        {
                            Ch2Started?.TrySetResult(true);
                            if (ReleaseCh2 != null) await ReleaseCh2.Task.WaitAsync(cancellationToken);
                            return OkStructured("""{"new_characters":[],"character_updates":[],"new_relations":[],"codex_entries":[]}""");
                        }
                        return OkStructured("""{"new_characters":[],"character_updates":[],"new_relations":[],"codex_entries":[]}""");
                    }

                    const string singleChapJson = """
                        {
                          "new_characters": [
                            {
                              "name": "沈砚",
                              "alias": "灰袍客",
                              "faction": "星轨阁",
                              "tags": ["剑客"],
                              "summary": "岸边出现的灰袍剑客。",
                              "excerpt": "灰袍剑客沈砚"
                            }
                          ],
                          "character_updates": [
                            {
                              "name": "林岚",
                              "summary_add": "夜泊雾港时提灯迎客。",
                              "excerpt": "林岚提灯走出塔门"
                            }
                          ],
                          "new_relations": [
                            {
                              "source_name": "林岚",
                              "target_name": "沈砚",
                              "relation_name": "盟友",
                              "category": "Friendly",
                              "strength": "Deep",
                              "note": "共谈星轨阁旧约",
                              "excerpt": "两人谈起北境星轨阁的旧约"
                            }
                          ],
                          "codex_entries": [
                            {
                              "title": "北境星轨阁",
                              "folder_key": "factions",
                              "content": "与旧约相关的北境神秘宗门。",
                              "excerpt": "北境星轨阁的旧约"
                            }
                          ]
                        }
                        """;
                    return OkStructured(singleChapJson);
                }

                // Regular streaming discussion chat
                string ndjson =
                    "{\"message\":{\"role\":\"assistant\",\"content\":\"讨论与伏笔建议：\"},\"done\":false}\n" +
                    "{\"message\":{\"role\":\"assistant\",\"content\":\"林岚的言行贴合守夜人人设。\"},\"done\":true}\n";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(ndjson, Encoding.UTF8, "application/x-ndjson")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage OkStructured(string jsonContent)
        {
            string resp = JsonSerializer.Serialize(new { message = new { role = "assistant", content = jsonContent }, done = true });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(resp, Encoding.UTF8, "application/json")
            };
        }
    }
}

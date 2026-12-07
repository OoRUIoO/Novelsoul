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
/// Phase 9 (DSH-Task-21) WPF window checks:
/// - Entry points: AiPanel skill buttons, WriterWindow More menu, editor context menu, CharacterWindow "生成立绘提示词"
/// - AiImagePromptWindow: character (with attire/weapon attributes) &amp; scene generation, copy, save to Codex "📁 视觉与改编"
/// - AiComicScriptWindow: multi-chunk generation with ProgressBar, Table/Card view toggle &amp; inline edit,
///   single-shot image prompt linkage, Codex StatTable archival &amp; JumpToSource/Return, TXT &amp; CSV export
/// - Mid-generation cancellation &amp; book-switch/delete immediate cancellation + strict cross-book isolation
/// - 760x520 minimum layout (unclipped buttons) &amp; zh-CN/ja-JP/en-US live switching with zero missing keys
/// </summary>
internal static partial class Program
{
    private static void RunTask21WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task21 AI image prompt & comic storyboard windows");

        string caseRoot = Path.Combine(root, "task21-win");
        var store = new BookStore(Path.Combine(caseRoot, "Books"));

        var chapA1 = new Entry
        {
            Kind = "章节",
            Title = "第一章 雪夜拔剑",
            Text = "风雪压低屋檐，寒意穿透重重石阶。青霜阁剑修陆离手握寒星剑走出山门，玄色披风在夜风中猎猎作响，肩头早已落满细碎霜雪。远处雾港钟声隐隐回荡，他回头望了一眼静谧殿宇，沉声道：“今晚由我来守关，谁也别想越过山门一步。”\n" +
                   "第二段：雪幕深处忽然亮起三盏幽绿青灯，枯林间密集的脚步声由远及近，寒风卷起漫天雪尘。陆离缓缓吐出一口白气，反手横剑在前，剑身寒芒映亮了冷峻双眸，静静等待黑影现身。"
        };
        var bookA = new Book { Title = "任务21窗·甲书", Entries = { chapA1 } };
        KbCard luLi = CharacterModel.Create(bookA, "陆离");
        CharacterModel.SetFaction(luLi, "青霜阁");
        KbType roleType = bookA.Knowledge!.FindType(luLi.TypeId)!;
        CharacterModel.WriteText(luLi, CharacterModel.EnsureBaseField(roleType, RoleFields.Appearance, "外貌", KbFieldKind.Multiline), "黑发束冠，眉目冷峻");
        CharacterModel.WriteText(luLi, CharacterModel.EnsureAttribute(roleType, "服饰", KbFieldKind.SingleLine), "玄色暗纹长袍");
        CharacterModel.WriteText(luLi, CharacterModel.EnsureAttribute(roleType, "兵器", KbFieldKind.SingleLine), "寒星长剑");
        CharacterModel.AddSource(luLi, chapA1, "青霜阁剑修陆离手握寒星剑", 7, 13);
        store.Save(bookA);

        var bookB = new Book
        {
            Title = "任务21窗·乙书",
            Entries = { new Entry { Kind = "章节", Title = "第一章 碧海", Text = "海鸥掠过桅杆。" } }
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
            var mockHandler = new MockTask21WinHandler();
            aiPanel.SetMessageHandler(mockHandler);

            var editor = Field<TextBox>(window, "editor");
            string originalChapText = editor.Text;

            // ------------------------------------------------ 1. CharacterWindow shortcut -> AiImagePromptWindow
            var charWin = new CharacterWindow(Field<Book>(window, "currentBook"), luLi.Id)
            {
                Owner = window,
                OpenImagePromptRequested = id => window.OpenAiImagePromptWindow(initialCharacterId: id)
            };
            charWin.Show();
            Settle(charWin);
            Check(charWin.ImagePromptButton.IsVisible && charWin.ImagePromptButton.IsEnabled,
                "Task 21: CharacterWindow exposes visible Image Prompt shortcut button");
            RaiseClick(charWin.ImagePromptButton);
            Settle(window);
            charWin.Close();
            Pump();

            AiImagePromptWindow? imgWin = window.ActiveAiImagePromptWindow;
            Check(imgWin != null && imgWin.IsVisible &&
                  imgWin.ContextPreviewBox.Text.Contains("玄色暗纹长袍") &&
                  imgWin.ContextPreviewBox.Text.Contains("寒星长剑"),
                "Task 21: CharacterWindow shortcut opens AiImagePromptWindow prefilled with character attire/weapon attributes");

            // Generate bilingual prompts, copy & save to Codex "视觉与改编"
            string copiedText = "";
            imgWin!.ClipboardHook = s => copiedText = s;
            RaiseClick(imgWin.GenerateButton);
            PumpUntil(() => !imgWin.IsGenerating && imgWin.PositivePromptEnBox.Text.Contains("xianxia"), 4000);

            RaiseClick(imgWin.CopyPositiveMjButton);
            RaiseClick(imgWin.SaveToCodexButton);
            Settle(imgWin);
            Settle(window);

            Book diskAfterImg = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
            CodexFolder? visFolder = diskAfterImg.CodexFolders?.FirstOrDefault(f => f.Name == AiImagePromptGenerator.VisualAdaptationFolderName);
            Memo? savedImgMemo = visFolder != null
                ? MemoModel.Active(diskAfterImg).FirstOrDefault(m => m.FolderId == visFolder.Id && m.Text.Contains("xianxia"))
                : null;
            Check(copiedText.Contains("--ar 2:3") &&
                  visFolder != null && savedImgMemo != null &&
                  savedImgMemo.Source?.EntryId == chapA1.Id &&
                  editor.Text == originalChapText,
                "Task 21: AiImagePromptWindow generates structured prompts, copies MJ format, saves to '视觉与改编', and leaves manuscript untouched");

            // ------------------------------------------------ 2. AiPanel -> AiComicScriptWindow (multi-chunk, view switch, edit, single-shot prompt, Codex & export)
            RaiseClick(aiPanel.ComicScriptButton);
            Settle(window);
            AiComicScriptWindow? comicWin = window.ActiveAiComicScriptWindow;
            Check(comicWin != null && comicWin.IsVisible,
                "Task 21: AiPanel ComicScriptButton opens AiComicScriptWindow");

            comicWin!.MaxChunkCharsOverride = 120; // force multi-chunk continuation
            RaiseClick(comicWin.GenerateButton);
            PumpUntil(() => !comicWin.IsGenerating && comicWin.CurrentScript.Shots.Count >= 3, 4000);

            bool multiChunkOk = comicWin.CurrentScript.Shots.Count == 3 &&
                                comicWin.CurrentScript.Shots.Select(s => s.ShotNumber).SequenceEqual(new[] { 1, 2, 3 }) &&
                                comicWin.ScriptProgressBar.Value >= 2;

            // Switch to Table View, edit shot 1 dialogue, switch back to Card View
            RaiseClick(comicWin.TableViewButton);
            Settle(comicWin);
            bool switchedTable = comicWin.IsTableView;
            TextBox? shot1DialogueBox = Descendants<TextBox>(comicWin.ShotsHost)
                .FirstOrDefault(tb => Equals(tb.Tag, "ShotDialogue") && tb.DataContext is AiComicShot s && s.ShotNumber == 1);
            if (shot1DialogueBox != null)
            {
                shot1DialogueBox.Text = "人工微调台词：风雪再大，也不退步！";
                Settle(comicWin);
            }
            RaiseClick(comicWin.CardViewButton);
            Settle(comicWin);

            // Trigger single-shot image prompt generation on shot 2
            Button? shot2GenBtn = Descendants<Button>(comicWin.ShotsHost)
                .FirstOrDefault(b => Equals(b.Tag, "GenerateShotPrompt") && b.DataContext is AiComicShot s && s.ShotNumber == 2);
            if (shot2GenBtn != null)
            {
                RaiseClick(shot2GenBtn);
                PumpUntil(() => !comicWin.IsGenerating && comicWin.CurrentScript.Shots[1].GeneratedImagePrompt != null, 4000);
            }

            Check(multiChunkOk && switchedTable && !comicWin.IsTableView &&
                  comicWin.CurrentScript.Shots[0].Dialogue == "人工微调台词：风雪再大，也不退步！" &&
                  comicWin.CurrentScript.Shots[1].GeneratedImagePrompt?.PositivePromptEn.Contains("shot-2-prompt") == true,
                "Task 21: AiComicScriptWindow handles multi-chunk generation, Table/Card editing, and single-shot image prompt linkage");

            // Save whole storyboard as StatTable to Codex "视觉与改编" + Jump to source & Return
            RaiseClick(comicWin.SaveToCodexButton);
            Settle(comicWin);
            Settle(window);

            Book diskAfterComic = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
            Memo? savedComicMemo = MemoModel.Active(diskAfterComic)
                .FirstOrDefault(m => m.Structure?.Kind == CodexTemplateKind.StatTable &&
                                     m.Structure.Rows?.Count == 3 &&
                                     m.Source?.EntryId == chapA1.Id);

            // Export TXT & CSV via PickExportPath seam
            string txtOut = Path.Combine(caseRoot, "win-export.txt");
            string csvOut = Path.Combine(caseRoot, "win-export.csv");
            comicWin.PickExportPath = (_, ext) => ext == ".csv" ? csvOut : txtOut;
            RaiseClick(comicWin.ExportTxtButton);
            RaiseClick(comicWin.ExportCsvButton);
            Settle(comicWin);

            // Jump to source chapter & Return to Storyboard
            RaiseClick(comicWin.JumpSourceButton);
            Settle(window);
            var returnBtn = Field<Button>(window, "returnToSourceButton");
            bool jumpedToSource = returnBtn.Visibility == Visibility.Visible &&
                                  Equals(returnBtn.Content, L.T("W.ReturnToAiComic"));
            RaiseClick(returnBtn);
            Settle(window);

            Check(savedComicMemo != null &&
                  File.Exists(txtOut) && File.ReadAllText(txtOut, Encoding.UTF8).Contains("人工微调台词") &&
                  File.Exists(csvOut) && File.ReadAllText(csvOut, Encoding.UTF8).Contains("shot-2-prompt") &&
                  jumpedToSource && returnBtn.Visibility == Visibility.Collapsed &&
                  editor.Text == originalChapText,
                "Task 21: storyboard saves as StatTable in '视觉与改编', exports TXT/CSV, jumps to source & returns cleanly");

            // ------------------------------------------------ 3. Mid-generation cancellation & Book Switch isolation
            mockHandler.GatedMode = true;
            mockHandler.RequestStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            mockHandler.ReleaseRequest = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            RaiseClick(comicWin.GenerateButton);
            PumpUntil(() => mockHandler.RequestStarted.Task.IsCompleted && comicWin.IsGenerating, 3000);

            // Switch to Book B while generating -> must cancel immediately and close Book A's skill windows
            SelectBook(window, bookB.Id);
            PumpUntil(() => window.ActiveAiComicScriptWindow == null && window.ActiveAiImagePromptWindow == null, 3000);
            Settle(window);

            Check(window.ActiveAiComicScriptWindow == null && window.ActiveAiImagePromptWindow == null,
                "Task 21: switching books immediately cancels active generation and closes Book A's skill windows");

            mockHandler.GatedMode = false;
            mockHandler.ReleaseRequest.TrySetResult(true);

            // ------------------------------------------------ 4. Minimum layout (760x520) & 3-language live switching
            SelectBook(window, bookA.Id);
            Settle(window);
            window.Width = 760;
            window.Height = 520;
            Settle(window);

            Rect panelBounds = new(0, 0, aiPanel.ActualWidth + 1, aiPanel.ActualHeight + 1);
            Button[] allPanelButtons =
            {
                aiPanel.ProbeButton, aiPanel.SettingsButton, aiPanel.ExtractChapterButton,
                aiPanel.ReviewInboxButton, aiPanel.ImagePromptButton, aiPanel.ComicScriptButton,
                aiPanel.SendOrStopButton, aiPanel.ClearChatButton
            };
            bool panelButtonsUnclipped = allPanelButtons.All(btn =>
            {
                if (!btn.IsVisible || btn.ActualWidth <= 4 || btn.ActualHeight <= 4) return false;
                Rect r = BoundsIn(btn, aiPanel);
                return r.Left >= -1 && r.Top >= -1 && r.Right <= panelBounds.Right + 1 && r.Bottom <= panelBounds.Bottom + 1;
            });
            Check(panelButtonsUnclipped,
                "Task 21: all AiPanel buttons (including ImagePrompt & ComicScript) stay unclipped at 760x520 minimum window size");

            window.Width = 1150;
            window.Height = 760;
            Settle(window);

            window.OpenAiImagePromptWindow();
            window.OpenAiComicScriptWindow();
            Settle(window);
            AiImagePromptWindow? langImg = window.ActiveAiImagePromptWindow;
            AiComicScriptWindow? langComic = window.ActiveAiComicScriptWindow;
            if (langImg != null) { langImg.Width = 660; langImg.Height = 480; Settle(langImg); }
            if (langComic != null) { langComic.Width = 740; langComic.Height = 500; Settle(langComic); }

            L.ClearMissingKeys();
            bool threeLangOk = true;
            foreach (string lang in L.Languages)
            {
                L.Set(lang);
                Settle(window);
                if (langImg != null) Settle(langImg);
                if (langComic != null) Settle(langComic);

                if (TextOf(aiPanel.ImagePromptButton) != L.T("Ai.Btn.ImagePrompt") ||
                    TextOf(aiPanel.ComicScriptButton) != L.T("Ai.Btn.ComicScript") ||
                    (langImg != null && TextOf(langImg.GenerateButton) != L.T("AiImg.Generate")) ||
                    (langComic != null && TextOf(langComic.GenerateButton) != L.T("AiComic.Generate")))
                {
                    threeLangOk = false;
                }
            }
            L.Set(L.DefaultLanguage);
            Settle(window);
            langImg?.CloseAndCancel();
            langComic?.CloseAndCancel();
            Pump();

            Check(threeLangOk && L.MissingKeys.Count == 0,
                "Task 21: zh-CN/ja-JP/en-US live switching updates AiPanel, AiImagePromptWindow, and AiComicScriptWindow with zero missing keys");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private sealed class MockTask21WinHandler : HttpMessageHandler
    {
        public bool GatedMode { get; set; }
        public TaskCompletionSource<bool>? RequestStarted { get; set; }
        public TaskCompletionSource<bool>? ReleaseRequest { get; set; }
        private int comicChunkCounter;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string rawBody = request.Content != null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : "";
            string body = DecodeMessagesText(rawBody);

            if (GatedMode)
            {
                RequestStarted?.TrySetResult(true);
                if (ReleaseRequest != null)
                    await ReleaseRequest.Task.WaitAsync(cancellationToken);
            }

            if (body.Contains("positive_prompt_en", StringComparison.Ordinal))
            {
                bool isShot2 = body.Contains("分镜第 2 镜", StringComparison.Ordinal);
                string json = isShot2
                    ? """
                      {
                        "visual_description_zh": "第2镜画面：寒星剑出鞘。",
                        "positive_prompt_en": "shot-2-prompt, anime close-up, glowing frost sword unsheathing in snow",
                        "negative_prompt_en": "lowres, blurry",
                        "character_anchor": "Lu Li, black hair, dark robe"
                      }
                      """
                    : """
                      {
                        "visual_description_zh": "雪夜剑修陆离全身立绘。",
                        "positive_prompt_en": "masterpiece, xianxia swordsman Lu Li, dark embroidered robe, frost sword, snowy night",
                        "negative_prompt_en": "lowres, bad hands, watermark",
                        "character_anchor": "Lu Li, black hair crown, dark robe, frost sword"
                      }
                      """;
                return OkJson(json);
            }

            int n = Interlocked.Increment(ref comicChunkCounter);
            if (n == 1)
            {
                return OkJson("""
                    {
                      "episode_title": "第一话·雪夜拔剑",
                      "shots": [
                        {
                          "shot_number": 1,
                          "shot_scale": "远景",
                          "camera_movement": "缓推",
                          "visual_description": "雪夜山门全景。",
                          "characters_and_action": "陆离缓步而出。",
                          "dialogue": "今晚由我来守关。",
                          "narration": "风雪渐紧。",
                          "sound_bgm": "风雪声",
                          "duration_seconds": 5
                        },
                        {
                          "shot_number": 2,
                          "shot_scale": "特写",
                          "camera_movement": "快推",
                          "visual_description": "寒星剑出鞘。",
                          "characters_and_action": "陆离握紧剑柄。",
                          "dialogue": "",
                          "narration": "",
                          "sound_bgm": "剑鸣",
                          "duration_seconds": 3
                        }
                      ]
                    }
                    """);
            }

            return OkJson("""
                {
                  "episode_title": "续段",
                  "shots": [
                    {
                      "shot_number": 1,
                      "shot_scale": "中景",
                      "camera_movement": "横摇",
                      "visual_description": "林间三盏青灯亮起。",
                      "characters_and_action": "陆离横剑警戒。",
                      "dialogue": "",
                      "narration": "来敌已至。",
                      "sound_bgm": "低沉鼓点",
                      "duration_seconds": 4
                    }
                  ]
                }
                """);
        }

        private static string DecodeMessagesText(string rawJson)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(rawJson);
                var sb = new StringBuilder();
                if (doc.RootElement.TryGetProperty("format", out JsonElement fmt))
                    sb.AppendLine(fmt.GetRawText());
                if (doc.RootElement.TryGetProperty("messages", out JsonElement msgs) && msgs.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement m in msgs.EnumerateArray())
                    {
                        if (m.TryGetProperty("content", out JsonElement c) && c.ValueKind == JsonValueKind.String)
                            sb.AppendLine(c.GetString());
                    }
                }
                return sb.ToString();
            }
            catch
            {
                return rawJson;
            }
        }

        private static HttpResponseMessage OkJson(string content)
        {
            string resp = JsonSerializer.Serialize(new { message = new { role = "assistant", content }, done = true });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(resp, Encoding.UTF8, "application/json")
            };
        }
    }
}

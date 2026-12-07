using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Phase 7 (DSH-Task-19) WPF window checks:
/// - TxtImportDialog: GBK/UTF-8 multi-chapter preview, live encoding switch, import as new book &amp; append to current book
/// - AiPanel (Mock HttpMessageHandler): probe online status, incremental streaming, mid-stream Stop button,
///   disconnect error &amp; retryable input, book-switch auto-cancel &amp; A/B session isolation, Save-to-Codex persistence
/// - AiSettingsDialog: 3-tier preset &amp; model persistence across reload
/// - Minimum window 760x520 AiPanel non-clipping layout &amp; zh-CN/ja-JP/en-US live switching with zero missing keys
/// </summary>
internal static partial class Program
{
    private static void RunTask19WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task19 local AI infrastructure & TXT smart import");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        string caseRoot = Path.Combine(root, "task19-win");
        var store = new BookStore(Path.Combine(caseRoot, "Books"));

        var bookA = new Book
        {
            Title = "任务19·甲书",
            Entries = { new Entry { Kind = "章节", Title = "第一章 初晴", Text = "甲书原始正文，AI 绝不可修改。" } }
        };
        var charA = CharacterModel.Create(bookA, "林岚");
        CharacterModel.SetFaction(charA, "潮汐会");
        MemoModel.New(bookA, "甲书既有设定", "旧灯塔位于海角尽头。");
        store.Save(bookA);

        var bookB = new Book
        {
            Title = "任务19·乙书",
            Entries = { new Entry { Kind = "章节", Title = "第一章 霜降", Text = "乙书正文。" } }
        };
        store.Save(bookB);

        // Prepare GBK multi-chapter TXT sample with stray null byte for TxtImportDialog checks
        string txtDir = Path.Combine(caseRoot, "txt");
        Directory.CreateDirectory(txtDir);
        string gbkPath = Path.Combine(txtDir, "江湖夜雨.txt");
        string gbkContent =
            "卷一 卷土重来 第1章 人生无常\r\n细雨打湿青石板，少年独行。\r\n\r\n" +
            "卷一 卷土重来 第2章 来龙去脉\r\n茶馆里传出旧闻。";
        byte[] gbkRaw = Encoding.GetEncoding("GB18030").GetBytes(gbkContent);
        // Inject 1 stray null byte inside GBK stream
        byte[] gbkWithNull = gbkRaw.Take(10).Append((byte)0).Concat(gbkRaw.Skip(10)).ToArray();
        File.WriteAllBytes(gbkPath, gbkWithNull);

        string appendUtf8Path = Path.Combine(txtDir, "续章包.txt");
        File.WriteAllText(appendUtf8Path,
            "第三章 新风\r\n风起云涌。\r\n\r\n第四章 远帆\r\n船队出港。",
            new UTF8Encoding(true));

        var window = OpenWindow(store);
        try
        {
            SelectBook(window, bookA.Id);
            SetTools(window, true);
            Settle(window);

            // ------------------------------------------------ 1. TxtImportDialog: preview, encoding switch, import new & append
            bool dialogCheckedEncoding = false;
            window.PickSmartImportFile = () => gbkPath;
            window.ConfigureSmartImportDialog = dlg =>
            {
                Settle(dlg);
                bool autoOk = dlg.CurrentPreview.DetectedEncoding == "GB18030" &&
                              dlg.CurrentPreview.CleanedNullCount == 1 &&
                              dlg.ChapterList.Items.Count == 2 &&
                              dlg.PreviewBodyBox.Text.Contains("细雨打湿青石板");
                // Switch encoding manually to UTF-8 (shows replacement warning), then switch back to GB18030
                dlg.SelectEncoding(TxtEncodingOption.Utf8);
                Settle(dlg);
                bool utf8Warn = dlg.CurrentPreview.HasReplacementChars;
                dlg.SelectEncoding(TxtEncodingOption.Gb18030);
                Settle(dlg);
                bool backOk = !dlg.CurrentPreview.HasReplacementChars && dlg.ChapterList.Items.Count == 2;
                dialogCheckedEncoding = autoOk && utf8Warn && backOk;
                dlg.ConfirmImport();
            };
            Invoke(window, "ImportSmartTxt");
            Settle(window);

            var importedNew = store.Load(new List<string>()).FirstOrDefault(b => b.Title == "江湖夜雨");
            Check(dialogCheckedEncoding && importedNew != null && importedNew.Entries.Count == 2 &&
                  importedNew.Entries[0].Title == "卷一 卷土重来 第1章 人生无常",
                "Task 19: TxtImportDialog previews GBK sample, live-switches encoding, and imports as a persisted new novel");

            // Append chapters to bookA
            SelectBook(window, bookA.Id);
            Settle(window);
            window.PickSmartImportFile = () => appendUtf8Path;
            window.ConfigureSmartImportDialog = dlg =>
            {
                Settle(dlg);
                dlg.AppendBookRadio.IsChecked = true;
                Settle(dlg);
                dlg.ConfirmImport();
            };
            Invoke(window, "ImportSmartTxt");
            Settle(window);
            window.PickSmartImportFile = null;
            window.ConfigureSmartImportDialog = null;

            var reloadedBookA = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
            Check(reloadedBookA.Entries.Count == 3 &&
                  reloadedBookA.Entries[1].Title == "第三章 新风" &&
                  reloadedBookA.Entries[2].Title == "第四章 远帆",
                "Task 19: TxtImportDialog appends multi-chapter UTF-8 TXT to current book and persists to disk");

            // ------------------------------------------------ 2. AiPanel: probe, streaming, Save-to-Codex, manuscript untouched
            RaiseClick(Field<Button>(window, "aiTab"));
            Settle(window);
            var aiPanel = Field<AiPanel>(window, "aiPanel");
            var mockHandler = new MockAiWindowHandler();
            aiPanel.SetMessageHandler(mockHandler);

            // Probe online
            RaiseClick(aiPanel.ProbeButton);
            PumpUntil(() => aiPanel.IsConnected && aiPanel.ProbeButton.IsEnabled, 3000);
            Check(aiPanel.IsConnected && aiPanel.StatusText.Text.Contains("qwen3:8b", StringComparison.Ordinal),
                "Task 19: AiPanel probe updates status bar to connected with tier and model");

            // Normal streaming reply
            string manuscriptBeforeAi = Field<TextBox>(window, "editor").Text;
            aiPanel.InputBox.Text = "帮我分析一下林岚的动机";
            RaiseClick(aiPanel.SendOrStopButton);
            PumpUntil(() => !aiPanel.IsGenerating && aiPanel.CurrentBookMessageCount == 2 &&
                            aiPanel.CurrentBookMessagesText[1].Contains("潮汐线索"), 3000);
            Check(aiPanel.CurrentBookMessageCount == 2 &&
                  aiPanel.CurrentBookMessagesText[1] == "分析建议：林岚守护灯塔是为了查明潮汐线索。",
                "Task 19: AiPanel streams incremental Ollama reply into current book session");
            Check(Field<TextBox>(window, "editor").Text == manuscriptBeforeAi,
                "Task 19: AI conversation never modifies the manuscript editor");

            // Click "Save to Codex" button on the assistant reply
            var saveToCodexBtn = Descendants<Button>(aiPanel)
                .FirstOrDefault(b => Equals(b.Tag, "SaveToCodex") && b.IsVisible);
            Check(saveToCodexBtn != null, "Task 19: assistant reply card exposes a visible Save-to-Codex button");
            if (saveToCodexBtn != null)
            {
                RaiseClick(saveToCodexBtn);
                Settle(window);
            }
            var afterCodexSave = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
            Memo? savedAiMemo = MemoModel.Active(afterCodexSave)
                .FirstOrDefault(m => m.Text.Contains("潮汐线索") && m.FolderId == null);
            Check(savedAiMemo != null,
                "Task 19: clicking Save to Codex persists the AI reply into current book Ideas folder on disk");

            // ------------------------------------------------ 3. Mid-stream Stop button
            mockHandler.EnableGatedStream = true;
            mockHandler.GateTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            aiPanel.InputBox.Text = "写一段剧情大纲讨论";
            RaiseClick(aiPanel.SendOrStopButton);
            PumpUntil(() => aiPanel.IsGenerating &&
                            aiPanel.CurrentBookMessagesText.LastOrDefault()?.Contains("第一段灵感") == true, 3000);
            bool sawStopLabel = TextOf(aiPanel.SendOrStopButton) == L.T("Ai.Btn.Stop");
            RaiseClick(aiPanel.SendOrStopButton); // Click Stop mid-stream
            PumpUntil(() => !aiPanel.IsGenerating, 3000);
            string stoppedReply = aiPanel.CurrentBookMessagesText.LastOrDefault() ?? "";
            Check(sawStopLabel &&
                  stoppedReply.Contains("第一段灵感") &&
                  !stoppedReply.Contains("绝不应出现") &&
                  stoppedReply.Contains(L.T("Ai.StoppedSuffix").Trim()),
                "Task 19: clicking Stop mid-stream immediately cancels generation and keeps partial text with stopped suffix");

            // ------------------------------------------------ 4. Mid-stream book switch auto-cancels & isolates sessions
            mockHandler.GateTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            aiPanel.InputBox.Text = "甲书专属讨论";
            RaiseClick(aiPanel.SendOrStopButton);
            PumpUntil(() => aiPanel.IsGenerating &&
                            aiPanel.CurrentBookMessagesText.LastOrDefault()?.Contains("第一段灵感") == true, 3000);

            SelectBook(window, bookB.Id);
            PumpUntil(() => !aiPanel.IsGenerating, 3000);
            Settle(window);
            Check(aiPanel.CurrentBook?.Id == bookB.Id && aiPanel.CurrentBookMessageCount == 0,
                "Task 19: switching books cancels active generation immediately and opens an empty isolated session for Book B");

            // Disconnect error leaves input retryable
            mockHandler.EnableGatedStream = false;
            mockHandler.SimulateDisconnect = true;
            aiPanel.InputBox.Text = "乙书离线重试测试";
            RaiseClick(aiPanel.SendOrStopButton);
            PumpUntil(() => !aiPanel.IsGenerating && aiPanel.FeedbackText.Visibility == Visibility.Visible, 3000);
            bool disconnectHandled = !aiPanel.IsConnected && aiPanel.InputBox.IsEnabled &&
                                     !string.IsNullOrWhiteSpace(aiPanel.FeedbackText.Text);
            mockHandler.SimulateDisconnect = false;
            aiPanel.InputBox.Text = "乙书重连成功";
            RaiseClick(aiPanel.SendOrStopButton);
            PumpUntil(() => !aiPanel.IsGenerating && aiPanel.CurrentBookMessageCount >= 4 &&
                            aiPanel.CurrentBookMessagesText.Last().Contains("潮汐线索"), 3000);
            Check(disconnectHandled && aiPanel.IsConnected,
                "Task 19: disconnected Ollama shows clear error while keeping input enabled for immediate retry");

            // Switch back to Book A: Book A messages intact, zero Book B leakage
            SelectBook(window, bookA.Id);
            Settle(window);
            Check(aiPanel.CurrentBookMessagesText.Any(m => m.Contains("甲书专属讨论")) &&
                  aiPanel.CurrentBookMessagesText.All(m => !m.Contains("乙书重连成功")),
                "Task 19: Book A and Book B AI sessions stay strictly isolated across book switches");

            // ------------------------------------------------ 5. AiSettingsDialog tier & model persistence
            aiPanel.ConfigureSettingsDialog = dlg =>
            {
                dlg.HardwareDetectorOverride = () => AiHardwareDetector.BuildReport("RTX 4080", 16384, 32768);
                dlg.RunHardwareDetection(applyRecommendation: true);
                Settle(dlg);
                dlg.ModelCombo.Text = "qwen3:14b";
                dlg.SaveAndClose();
            };
            RaiseClick(aiPanel.SettingsButton);
            aiPanel.ConfigureSettingsDialog = null;
            Settle(window);
            var persistedAi = AiSettingsStore.Load(store.AiSettingsPath);
            Check(persistedAi.Tier == AiHardwareTier.Enhanced &&
                  persistedAi.Model == "qwen3:14b" &&
                  aiPanel.CurrentSettings.Tier == AiHardwareTier.Enhanced,
                "Task 19: AiSettingsDialog persists tier preset and model selection across reload");

            // ------------------------------------------------ 6. Minimum 760x520 layout & 3-language zero missing keys
            window.Width = 760;
            window.Height = 520;
            Settle(window);
            Rect panelBounds = new(0, 0, aiPanel.ActualWidth + 1, aiPanel.ActualHeight + 1);
            Button[] coreButtons = { aiPanel.ProbeButton, aiPanel.SettingsButton, aiPanel.SendOrStopButton, aiPanel.ClearChatButton };
            bool allButtonsUnclipped = coreButtons.All(btn =>
            {
                if (!btn.IsVisible || btn.ActualWidth <= 4 || btn.ActualHeight <= 4) return false;
                Rect r = BoundsIn(btn, aiPanel);
                return r.Left >= -1 && r.Top >= -1 && r.Right <= panelBounds.Right + 1 && r.Bottom <= panelBounds.Bottom + 1;
            });
            Check(allButtonsUnclipped,
                "Task 19: all core AiPanel action buttons stay visible without clipping at 760x520 minimum window size");

            window.Width = 1150;
            window.Height = 760;
            Settle(window);

            L.ClearMissingKeys();
            bool threeLangOk = true;
            foreach (string lang in L.Languages)
            {
                L.Set(lang);
                Settle(window);
                if (TextOf(aiPanel.ProbeButton) != L.T("Ai.Btn.Probe") ||
                    TextOf(aiPanel.SettingsButton) != L.T("Ai.Btn.Settings") ||
                    TextOf(aiPanel.SendOrStopButton) != L.T("Ai.Btn.Send"))
                {
                    threeLangOk = false;
                }
            }
            L.Set(L.DefaultLanguage);
            Settle(window);
            Check(threeLangOk && L.MissingKeys.Count == 0,
                "Task 19: zh-CN/ja-JP/en-US live switching updates AiPanel cleanly with zero missing keys");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void PumpUntil(Func<bool> predicate, int timeoutMs)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!predicate() && sw.ElapsedMilliseconds < timeoutMs)
        {
            Pump();
            Thread.Sleep(15);
        }
        Pump();
    }

    private sealed class MockAiWindowHandler : HttpMessageHandler
    {
        public bool SimulateDisconnect { get; set; }
        public bool EnableGatedStream { get; set; }
        public TaskCompletionSource? GateTcs { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (SimulateDisconnect)
                throw new HttpRequestException("Connection refused", new SocketException((int)SocketError.ConnectionRefused));

            if (request.RequestUri!.AbsolutePath == "/api/tags")
            {
                const string tags = """{"models":[{"name":"qwen3:8b"},{"name":"qwen3:14b"}]}""";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(tags, Encoding.UTF8, "application/json")
                });
            }

            if (request.RequestUri!.AbsolutePath == "/api/chat")
            {
                if (EnableGatedStream && GateTcs != null)
                {
                    var stream = new GatedNdjsonStream(GateTcs);
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StreamContent(stream)
                    });
                }

                string ndjson =
                    "{\"message\":{\"role\":\"assistant\",\"content\":\"分析建议：林岚守护灯塔是为了\"},\"done\":false}\n" +
                    "{\"message\":{\"role\":\"assistant\",\"content\":\"查明潮汐线索。\"},\"done\":true}\n";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(ndjson, Encoding.UTF8, "application/x-ndjson")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private sealed class GatedNdjsonStream(TaskCompletionSource gate) : Stream
    {
        private readonly byte[] firstChunk = Encoding.UTF8.GetBytes("{\"message\":{\"role\":\"assistant\",\"content\":\"第一段灵感\"},\"done\":false}\n");
        private readonly byte[] secondChunk = Encoding.UTF8.GetBytes("{\"message\":{\"role\":\"assistant\",\"content\":\"绝不应出现\"},\"done\":true}\n");
        private int stage;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => 0;
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (stage == 0)
            {
                stage = 1;
                firstChunk.CopyTo(buffer);
                return firstChunk.Length;
            }
            if (stage == 1)
            {
                await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                stage = 2;
                secondChunk.CopyTo(buffer);
                return secondChunk.Length;
            }
            return 0;
        }
    }
}

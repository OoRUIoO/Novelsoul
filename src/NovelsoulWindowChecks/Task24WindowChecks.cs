using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

internal static partial class Program
{
    private sealed class Task24FakeCliRunner : IAiCliRunner
    {
        public Task<AiCliProbeResult> ProbeAsync(string executable, CancellationToken ct = default) =>
            Task.FromResult(new AiCliProbeResult(true, executable, "codex-cli 0.99.0-mock", ""));

        public Task<AiCliRunResult> RunAsync(AiCliInvocation invocation, Action<string>? onStdoutLine, CancellationToken ct = default)
        {
            const string line = "{\"type\":\"agent_message\",\"text\":\"来自模拟 Codex CLI 的回复。\"}";
            onStdoutLine?.Invoke(line);
            return Task.FromResult(new AiCliRunResult(true, 0, line, "", false, ""));
        }
    }

    private sealed class Task24StubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string url = request.RequestUri?.ToString() ?? "";
            if (url.EndsWith("/models", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"data\":[{\"id\":\"deepseek-chat\"}]}", Encoding.UTF8, "application/json")
                });
            }
            const string sse = "data: {\"choices\":[{\"delta\":{\"content\":\"模拟 DeepSeek 流式回复\"}}]}\n\ndata: [DONE]\n";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sse, Encoding.UTF8, "text/event-stream")
            });
        }
    }

    private static void RunTask24WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task-24 window checks (multi-provider AI profiles & CLI)");
        string dir = Path.Combine(root, "task24-win");
        Directory.CreateDirectory(dir);
        string settingsPath = Path.Combine(dir, "ai-settings.json");

        // 1. AiSettingsDialog: add DeepSeek API (DPAPI key) + Codex CLI, save & verify no plaintext key on disk
        using var testClient = new OllamaClient(new Task24StubHandler(), disposeHandler: true, new Task24FakeCliRunner());
        var initial = new AiSettings();
        AiSettingsRules.Normalize(initial);

        var dlg = new AiSettingsDialog(initial, testClient, settingsPath)
        {
            ConfirmCloudPrivacyOverride = _ => true
        };
        dlg.AddProfileOfKind(AiProviderKind.DeepSeek, "我的 DeepSeek");
        dlg.ApplyLanguage();
        string preferEnvText = (dlg.PreferEnvCheck.Content as System.Windows.Controls.TextBlock)?.Text
            ?? dlg.PreferEnvCheck.Content?.ToString() ?? "";
        Check(dlg.AddProfileMenu.Items.Count == Enum.GetValues<AiProviderKind>().Length &&
              preferEnvText.Contains("DEEPSEEK_API_KEY", StringComparison.Ordinal) &&
              !dlg.Title.Contains("Ollama", StringComparison.Ordinal),
            "Task24: AddProfileMenu lists all 6 providers, preserves underscore in DEEPSEEK_API_KEY, and updates dialog title");
        dlg.ApiKeyBox.Password = "sk-deepseek-plain-secret-999";
        AiProbeResult dsProbe = dlg.TestConnectionAsync().GetAwaiter().GetResult();
        Check(dsProbe.IsOnline && dsProbe.Models.Contains("deepseek-chat"),
            "Task24: AiSettingsDialog probes DeepSeek OpenAI-compatible endpoint cleanly");

        dlg.AddProfileOfKind(AiProviderKind.CodexCli, "本机 Codex");
        AiProbeResult cliProbe = dlg.TestConnectionAsync().GetAwaiter().GetResult();
        Check(cliProbe.IsOnline && cliProbe.Models.Contains("codex-cli 0.99.0-mock"),
            "Task24: AiSettingsDialog probes local Codex CLI version cleanly");

        bool saved = dlg.SaveAndClose();
        Check(saved && File.Exists(settingsPath), "Task24: AiSettingsDialog saves multi-profile ai-settings.json");

        string diskJson = File.ReadAllText(settingsPath);
        Check(!diskJson.Contains("sk-deepseek-plain-secret-999", StringComparison.Ordinal) &&
              diskJson.Contains("dpapi:", StringComparison.Ordinal) &&
              dlg.ResultSettings.Profiles is { Count: 3 },
              "Task24: ai-settings.json stores DPAPI ciphertext only and keeps 3 profiles");

        // 2. AiPanel quick profile switch & mocked Codex CLI chat stream
        var panel = new AiPanel
        {
            ConfirmCloudPrivacyOverride = _ => true
        };
        panel.ConfigureSettingsPath(settingsPath);
        panel.ConfigureTestClient(new Task24StubHandler(), disposeHandler: true, new Task24FakeCliRunner());
        var book = new Book
        {
            Title = "多模型测试书",
            Entries = [new Entry { Kind = "章节", Title = "第一章", Text = "雪夜孤城。" }]
        };
        panel.SetBook(book);
        panel.InputBox.Text = "点评本章氛围";
        panel.SendCurrentInputAsync().GetAwaiter().GetResult();
        Check(panel.CurrentBookMessagesText.Any(t => t.Contains("模拟 Codex CLI", StringComparison.Ordinal)) &&
              book.Entries[0].Text == "雪夜孤城。",
              "Task24: AiPanel chats via Codex CLI profile without altering manuscript");

        // Switch profile via quick ComboBox to DeepSeek
        AiProfile dsProfile = panel.CurrentSettings.Profiles!.First(p => p.Provider == AiProviderKind.DeepSeek);
        panel.ProfileCombo.SelectedItem = dsProfile;
        Check(!panel.StatusText.Text.Contains("Ollama", StringComparison.Ordinal) &&
              panel.StatusText.Text.Contains(dsProfile.Name, StringComparison.Ordinal) &&
              !panel.SafetyNoticeText.Text.Contains("Ollama", StringComparison.Ordinal),
            "Task24: AiPanel status and safety notice reflect active DeepSeek profile without Ollama residue");
        panel.InputBox.Text = "再来一句";
        panel.SendCurrentInputAsync().GetAwaiter().GetResult();
        Check(panel.CurrentSettings.ActiveProfileId == dsProfile.Id &&
              panel.CurrentBookMessagesText.Any(t => t.Contains("模拟 DeepSeek", StringComparison.Ordinal)),
              "Task24: AiPanel quick profile switch routes next prompt to DeepSeek SSE stream");

        // 3. 3-language live switching with zero missing keys
        bool langOk = true;
        foreach (string lang in new[] { "zh-CN", "ja-JP", "en-US" })
        {
            L.Set(lang);
            panel.ApplyLanguage();
            if (L.MissingKeys.Count > 0) langOk = false;
        }
        L.Set("zh-CN");
        panel.ApplyLanguage();
        Check(langOk, "Task24: AiPanel switches 3 languages with zero missing keys");
    }
}

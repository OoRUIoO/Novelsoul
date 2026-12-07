namespace Novelsoul;

/// <summary>Phase 7 (DSH-Task-19) interface strings: TXT smart import &amp; local Ollama AI infrastructure.</summary>
internal static partial class Strings
{
    private static IEnumerable<Entry> Task19Entries()
    {
        // ---- TXT smart import menu & dialog
        yield return E("W.ImportSmartTxt", "智能导入整本 TXT…", "TXT 一括スマート読込…", "Smart import whole TXT…");
        yield return E("Txt.DialogTitle", "TXT 智能导入预览", "TXT スマート読込プレビュー", "Smart TXT import preview");
        yield return E("Txt.BookTitleLabel", "小说书名", "小説タイトル", "Novel title");
        yield return E("Txt.EncodingLabel", "文本编码", "文字コード", "Encoding");
        yield return E("Txt.Enc.Auto", "自动探测", "自動判定", "Auto detect");
        yield return E("Txt.Enc.Utf8", "UTF-8", "UTF-8", "UTF-8");
        yield return E("Txt.Enc.Gb18030", "GB18030 (GBK)", "GB18030 (GBK)", "GB18030 (GBK)");
        yield return E("Txt.Enc.Utf16", "UTF-16", "UTF-16", "UTF-16");
        yield return E("Txt.Enc.ShiftJis", "Shift-JIS", "Shift-JIS", "Shift-JIS");
        yield return E("Txt.Summary", "编码：{0} · 共 {1} 章 · 约 {2} 字", "文字コード：{0} · 全 {1} 章 · 約 {2} 文字", "Encoding: {0} · {1} chapter(s) · ~{2} chars");
        yield return E("Txt.CleanedNulls", "已自动清理 {0} 个异常空字符（不影响正文阅读）", "異常な NULL 文字を {0} 件自動除去しました（本文は保持）", "Automatically cleaned {0} stray null character(s)");
        yield return E("Txt.ReplacementWarning", "当前编码下存在无法识别的字符（），建议切换其他编码重试。", "現在の文字コードでは判読できない文字（）があります。別の文字コードをお試しください。", "Unrecognized characters () appeared with this encoding. Try another encoding.");
        yield return E("Txt.ChapterListHeader", "章节切分预览", "章分割プレビュー", "Chapter split preview");
        yield return E("Txt.ChapterRow", "{0}. {1}（{2} 字）", "{0}. {1}（{2} 文字）", "{0}. {1} ({2} chars)");
        yield return E("Txt.PreviewHeader", "章节正文预览（只读）", "本文プレビュー（閲覧のみ）", "Chapter preview (read-only)");
        yield return E("Txt.ModeNewBook", "新建为一本新小说", "新しい小説として作成", "Create as a new novel");
        yield return E("Txt.ModeAppend", "追加章节到当前小说末尾", "現在の小説の末尾に章を追加", "Append chapters to current novel");
        yield return E("Txt.ModeAppendNamed", "追加章节到《{0}》末尾", "『{0}』の末尾に章を追加", "Append chapters to \"{0}\"");
        yield return E("Txt.ConfirmImport", "确认导入", "読み込みを実行", "Import");
        yield return E("Txt.BinaryRejected", "该文件似乎是二进制文件（非纯文本），已拒绝导入。", "バイナリファイル（非テキスト）と判定されたため読み込みを中止しました。", "This file appears to be binary rather than plain text and was rejected.");
        yield return E("Txt.ImportNewDone", "已智能导入新小说《{0}》（共 {1} 章）。", "新しい小説『{0}』（全 {1} 章）を読み込みました。", "Imported new novel \"{0}\" ({1} chapter(s)).");
        yield return E("Txt.ImportAppendDone", "已向《{0}》追加 {1} 个章节。", "『{0}』に {1} 章を追加しました。", "Appended {1} chapter(s) to \"{0}\".");
        yield return E("Txt.ImportSaveFailed", "保存导入的小说失败：{0}", "読み込んだ小説の保存に失敗しました：{0}", "Failed to save imported novel: {0}");
        yield return E("Txt.ImportReadFailed", "无法读取或解析该 TXT 文件：{0}", "TXT ファイルを読み込めませんでした：{0}", "Could not read or parse the TXT file: {0}");
        yield return E("Txt.BookTitleRequired", "请填写小说书名。", "小説タイトルを入力してください。", "Please enter a novel title.");

        // ---- Local AI Panel
        yield return E("Ai.StatusDisconnected", "未连接本地 Ollama", "ローカル Ollama 未接続", "Local Ollama not connected");
        yield return E("Ai.StatusChecking", "正在检测本地 Ollama…", "ローカル Ollama を確認中…", "Checking local Ollama…");
        yield return E("Ai.StatusConnected", "已连接 · {0} · {1}", "接続済み · {0} · {1}", "Connected · {0} · {1}");
        yield return E("Ai.StatusError", "未连接：{0}", "未接続：{0}", "Disconnected: {0}");
        yield return E("Ai.SafetyNotice", "仅与本机 Ollama 通信，严禁修改正文", "ローカル Ollama のみと通信・本文は自動変更しません", "Local Ollama only; never edits manuscript");
        yield return E("Ai.Btn.Probe", "检测连接", "接続確認", "Check");
        yield return E("Ai.Btn.Settings", "AI 设置", "AI 設定", "AI Settings");
        yield return E("Ai.Btn.Send", "发送", "送信", "Send");
        yield return E("Ai.Btn.Stop", "停止", "停止", "Stop");
        yield return E("Ai.Btn.Clear", "清空对话", "履歴クリア", "Clear");
        yield return E("Ai.Btn.SaveToCodex", "存入设定集", "設定集へ保存", "Save to Codex");
        yield return E("Ai.Btn.Copy", "复制", "コピー", "Copy");
        yield return E("Ai.Ctx.Chapter", "当前章节", "現在の章", "Current chapter");
        yield return E("Ai.Ctx.Characters", "本书角色", "登場人物", "Characters");
        yield return E("Ai.Ctx.Codex", "设定集", "設定集", "Codex");
        yield return E("Ai.InputHint", "输入问题与本地 AI 讨论当前作品（Ctrl+Enter 发送）", "現在の作品について質問（Ctrl+Enter で送信）", "Ask local AI about this novel (Ctrl+Enter to send)");
        yield return E("Ai.EmptyGuide", "未安装或未启动 Ollama 时，写作、设定集与地图照常可用。启动本机 Ollama 后点击「检测连接」即可开始按书讨论。", "Ollama 未起動でも執筆・設定集・地図はそのまま使えます。起動後に「接続確認」を押して開始してください。", "Writing, Codex, and Maps work normally without Ollama. Start local Ollama and click Check to begin.");
        yield return E("Ai.EmptyNoBook", "请先在左侧选择或新建一本小说，再开启本书的独立 AI 会话。", "左側で小説を選択または作成すると、この作品専用の AI 会話を始められます。", "Select or create a novel on the left to start its isolated AI session.");
        yield return E("Ai.Role.User", "我", "自分", "You");
        yield return E("Ai.Role.Assistant", "书魂 AI", "書魂 AI", "Novelsoul AI");
        yield return E("Ai.StoppedSuffix", "\n（已停止）", "\n（停止しました）", "\n(Stopped)");
        yield return E("Ai.SavedToCodex", "已存入本书设定集「灵感随记」", "設定集「ひらめきメモ」に保存しました", "Saved to Codex \"Ideas\"");
        yield return E("Ai.SaveToCodexFailed", "存入设定集失败：{0}", "設定集への保存に失敗しました：{0}", "Failed to save to Codex: {0}");
        yield return E("Ai.Copied", "已复制 AI 回复", "AI の回答をコピーしました", "Copied AI reply");
        yield return E("Ai.Generating", "正在生成回复…", "回答を生成中…", "Generating reply…");

        // ---- Hardware Tiers & AI Settings Dialog
        yield return E("Ai.Tier.Light", "轻量版", "軽量版", "Light");
        yield return E("Ai.Tier.Standard", "标准版", "標準版", "Standard");
        yield return E("Ai.Tier.Enhanced", "增强版", "拡張版", "Enhanced");
        yield return E("Ai.Tier.LightDesc", "轻量版（CPU / 显存 < 6GB）· 推荐 qwen3:4b（备选 qwen3:1.7b），上下文预算 4096", "軽量版（CPU / VRAM 6GB 未満）· 推奨 qwen3:4b（予備 qwen3:1.7b）・上限 4096", "Light (CPU / VRAM < 6GB) · Recommended qwen3:4b (fallback qwen3:1.7b), budget 4096");
        yield return E("Ai.Tier.StandardDesc", "标准版（显存 6~12GB）· 推荐 qwen3:8b，上下文预算 8192", "標準版（VRAM 6〜12GB）· 推奨 qwen3:8b・上限 8192", "Standard (VRAM 6–12GB) · Recommended qwen3:8b, budget 8192");
        yield return E("Ai.Tier.EnhancedDesc", "增强版（显存 >= 12GB）· 推荐 qwen3:14b，上下文预算 16384", "拡張版（VRAM 12GB 以上）· 推奨 qwen3:14b・上限 16384", "Enhanced (VRAM >= 12GB) · Recommended qwen3:14b, budget 16384");
        yield return E("Ai.Hw.WithGpu", "检测到显卡：{0}（约 {1} GB 显存），系统内存约 {2} GB → 推荐「{3}」", "GPU 検出：{0}（VRAM 約 {1} GB）、メモリ約 {2} GB → 推奨「{3}」", "Detected GPU: {0} (~{1} GB VRAM), RAM ~{2} GB → Recommended: {3}");
        yield return E("Ai.Hw.NoGpu", "未检测到 NVIDIA 独立显卡，系统内存约 {0} GB → 推荐「{1}」", "NVIDIA GPU 未検出、メモリ約 {0} GB → 推奨「{1}」", "No NVIDIA GPU detected, RAM ~{0} GB → Recommended: {1}");
        yield return E("Ai.Cfg.Title", "本地 AI 设置（Ollama）", "ローカル AI 設定（Ollama）", "Local AI Settings (Ollama)");
        yield return E("Ai.Cfg.HardwareSection", "硬件档位与自动推荐", "ハードウェア構成と推奨プリセット", "Hardware Tier & Recommendation");
        yield return E("Ai.Cfg.Redetect", "重新检测硬件", "ハードウェアを再検出", "Re-detect hardware");
        yield return E("Ai.Cfg.EndpointLabel", "Ollama 服务地址", "Ollama 接続先 URL", "Ollama endpoint");
        yield return E("Ai.Cfg.AllowLan", "允许连接局域网内的 Ollama 地址（仍拒绝公网地址）", "LAN 内の Ollama アドレスを許可（外部公開アドレスは拒否）", "Allow private LAN Ollama addresses (public hosts remain blocked)");
        yield return E("Ai.Cfg.TestConn", "测试连接并刷新模型", "接続テストとモデル取得", "Test & refresh models");
        yield return E("Ai.Cfg.ModelLabel", "使用模型（可下拉选择或手动输入）", "使用モデル（選択または直接入力）", "Model (choose or enter custom tag)");
        yield return E("Ai.Cfg.PullHintLabel", "如本机尚未下载模型，请在终端执行：", "未取得の場合はターミナルで次を実行：", "If the model is not installed locally, run:");
        yield return E("Ai.Cfg.CopyCmd", "复制命令", "コマンドをコピー", "Copy command");
        yield return E("Ai.Cfg.TemperatureLabel", "创造性温度（Temperature）", "Temperature（生成の多様性）", "Temperature");
        yield return E("Ai.Cfg.Save", "保存设置", "設定を保存", "Save settings");
        yield return E("Ai.Cfg.ProbeOk", "连接成功，已发现 {0} 个本地模型。", "接続成功。ローカルモデルを {0} 件検出しました。", "Connected. Found {0} local model(s).");
        yield return E("Ai.Cfg.ProbeOkEmpty", "已连接 Ollama，但本机尚未拉取任何模型。请先运行下方 ollama pull 命令。", "Ollama に接続しましたがモデルがありません。下の ollama pull を実行してください。", "Connected to Ollama, but no models are installed yet. Run the ollama pull command below.");
        yield return E("Ai.Cfg.ModelRequired", "请填写或选择一个模型名称。", "モデル名を入力または選択してください。", "Please select or enter a model name.");
        yield return E("Ai.Cfg.SaveFailed", "保存 AI 设置失败：{0}", "AI 設定の保存に失敗しました：{0}", "Failed to save AI settings: {0}");

        // ---- Ollama Client Error Messages
        yield return E("Ai.Err.InvalidScheme", "仅支持 http 或 https 协议的本地 Ollama 地址。", "http または https プロトコルのみ使用できます。", "Only http and https protocols are allowed.");
        yield return E("Ai.Err.InvalidUrl", "Ollama 服务地址格式无效，请检查（例如 http://127.0.0.1:11434）。", "Ollama の URL 形式が無効です（例：http://127.0.0.1:11434）。", "Invalid Ollama endpoint URL (e.g. http://127.0.0.1:11434).");
        yield return E("Ai.Err.LanNotAllowed", "检测到局域网地址。如需连接局域网 Ollama，请先在 AI 设置中勾选「允许连接局域网地址」。", "LAN アドレスが指定されました。AI 設定で LAN 接続の許可を有効にしてください。", "Private LAN address detected. Enable \"Allow private LAN\" in AI Settings first.");
        yield return E("Ai.Err.PublicBlocked", "为保护作品隐私，书魂本地 AI 禁止连接公网地址，请使用本机 127.0.0.1 或局域网 Ollama。", "作品保護のため、外部公開アドレスへの接続は禁止されています。127.0.0.1 または LAN 内の Ollama を使用してください。", "Public internet endpoints are blocked to protect your manuscript. Use localhost or a private LAN Ollama.");
        yield return E("Ai.Err.ConnectionRefused", "无法连接到本地 Ollama。请确认已安装并启动 Ollama（默认端口 11434）。", "ローカル Ollama に接続できません。Ollama が起動しているか確認してください（既定ポート 11434）。", "Cannot reach local Ollama. Make sure Ollama is installed and running (default port 11434).");
        yield return E("Ai.Err.Timeout", "请求本地 Ollama 超时，模型可能仍在加载或负载较高，请稍后重试。", "ローカル Ollama への接続がタイムアウトしました。モデルの読み込み完了後に再試行してください。", "Request to local Ollama timed out. The model may still be loading; please try again.");
        yield return E("Ai.Err.ModelNotFound", "本机未找到模型「{0}」。请在终端运行：ollama pull {0}", "モデル「{0}」が見つかりません。ターミナルで次を実行してください：ollama pull {0}", "Model \"{0}\" is not installed locally. Run: ollama pull {0}");
        yield return E("Ai.Err.HttpError", "Ollama 服务返回异常（HTTP {0}）：{1}", "Ollama サービスがエラーを返しました（HTTP {0}）：{1}", "Ollama returned an error (HTTP {0}): {1}");
        yield return E("Ai.Err.InvalidResponse", "无法解析 Ollama 返回的数据：{0}", "Ollama の応答を解析できませんでした：{0}", "Could not parse Ollama response: {0}");
    }
}

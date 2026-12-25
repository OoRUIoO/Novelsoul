namespace Novelsoul;

internal static partial class Strings
{
    private static IEnumerable<Entry> Task24Entries() =>
    [
        E("Ai.Prov.Ollama", "Ollama（本地）", "Ollama（ローカル）", "Ollama (Local)"),
        E("Ai.Prov.OpenAiCompatible", "OpenAI / Codex API", "OpenAI / Codex API", "OpenAI / Codex API"),
        E("Ai.Prov.DeepSeek", "DeepSeek API", "DeepSeek API", "DeepSeek API"),
        E("Ai.Prov.GeminiApi", "Google Gemini API", "Google Gemini API", "Google Gemini API"),
        E("Ai.Prov.CodexCli", "Codex CLI（本机）", "Codex CLI（ローカル）", "Codex CLI (Local)"),
        E("Ai.Prov.GeminiCli", "Gemini CLI（本机）", "Gemini CLI（ローカル）", "Gemini CLI (Local)"),

        E("Ai.Profile.Label", "AI 预设：", "AI プロファイル：", "AI Profile:"),
        E("Ai.Profile.Heading", "AI 配置预设", "AI プロファイル管理", "AI Profiles"),
        E("Ai.Profile.Add", "新增预设", "新規追加", "New"),
        E("Ai.Profile.Duplicate", "复制", "複製", "Duplicate"),
        E("Ai.Profile.Delete", "删除", "削除", "Delete"),
        E("Ai.Profile.DeleteLast", "至少需要保留一个 AI 预设。", "少なくとも 1 つのプロファイルを残してください。", "Keep at least one AI profile."),
        E("Ai.Profile.Name", "预设名称", "プロファイル名", "Profile Name"),
        E("Ai.Profile.Provider", "提供方", "プロバイダ", "Provider"),
        E("Ai.Profile.ContextBudget", "上下文预算（字符）", "コンテキスト予算（文字数）", "Context Budget (chars)"),
        E("Ai.Profile.ApiKey", "API Key（DPAPI 本机加密保存，绝不写入书稿）", "API Key（DPAPI でローカル暗号化保存・原稿に非保存）", "API Key (DPAPI encrypted locally, never saved in books)"),
        E("Ai.Profile.ApiKeySaved", "已保存本机加密密钥（{0}）。留空保存将保留原密钥。", "暗号化キー保存済み（{0}）。空欄のまま保存すると保持されます。", "Encrypted key saved ({0}). Leave blank to keep existing key."),
        E("Ai.Profile.ApiKeyEmpty", "尚未保存本地密钥；也可通过环境变量提供。", "ローカルキー未保存。環境変数でも指定できます。", "No local key saved; you can also provide an environment variable."),
        E("Ai.Profile.ClearKey", "清除已存密钥", "保存キーを削除", "Clear Key"),
        E("Ai.Profile.PreferEnv", "优先使用环境变量：{0}", "環境変数を優先：{0}", "Prefer environment variable: {0}"),
        E("Ai.Profile.EnvVarName", "自定义环境变量名（留空用默认）", "環境変数名（空欄はデフォルト）", "Env variable name (blank for default)"),
        E("Ai.Profile.CliPath", "CLI 可执行文件路径（留空自动从 PATH 探测）", "CLI 実行ファイルパス（空欄で PATH から自動検出）", "CLI executable path (blank to auto-detect from PATH)"),
        E("Ai.Profile.CliBrowse", "浏览…", "参照…", "Browse…"),
        E("Ai.Profile.CliProbe", "探测本机 CLI", "CLI を検出", "Detect CLI"),
        E("Ai.Profile.CliNotice", "本机 CLI 将在隔离的空临时目录中以只读模式运行，长文本通过 stdin 传递；取消或切书时会立即终止子进程。请确保已在终端完成对应 CLI 登录。", "ローカル CLI は隔離された空の一時フォルダで読み取り専用実行され、長文は stdin 経由で送信されます。キャンセル・切替時は即座に終了します。", "Local CLI runs in an isolated empty temp folder in read-only mode with prompts sent over stdin. Canceling or switching books stops the process immediately."),
        E("Ai.Profile.CloudNotice", "提示：启用云端 API 后，当前书勾选的上下文将被发送至所选服务商。API Key 仅通过 Windows DPAPI 加密存于本机，绝不会写入小说文件或导出备份。AI 仍严禁直接修改正文。", "注意：クラウド API を有効にすると、選択したコンテキストが送信されます。API Key は Windows DPAPI でローカルに暗号化保存され、作品ファイルには書き込まれません。", "Notice: Using a cloud API sends selected context from the active book to that provider. API keys are encrypted locally via Windows DPAPI and never stored in books."),
        E("Ai.Profile.PrivacyTitle", "启用云端 / CLI AI 隐私确认", "クラウド / CLI AI のプライバシー確認", "Cloud / CLI AI Privacy Confirmation"),
        E("Ai.Profile.PrivacyPrompt", "你正在切换到「{0}」（{1}）。\n\n使用该预设时，你主动勾选的当前书上下文或技能输入将交给对应服务/CLI 处理。书魂不会将 API Key 写入书籍文件，AI 也绝不会直接修改正文。\n\n是否确认启用？", "「{0}」（{1}）に切り替えます。\n\nこのプロファイルでは選択したコンテキストが対象サービス／CLI に送信されます。API Key は作品ファイルに保存されず、AI が本文を直接編集することもありません。\n\n続行しますか？", "Switching to \"{0}\" ({1}).\n\nSelected context from the active book will be sent to that service or CLI. API keys are never stored in book files, and AI never edits your manuscript directly.\n\nContinue?"),
        E("Ai.Profile.SwitchActive", "已切换至 AI 预设：{0}", "AI プロファイルを切替：{0}", "Switched AI profile: {0}"),
        E("Ai.Profile.NewCopySuffix", "（副本）", "（コピー）", " (Copy)"),
        E("Ai.Profile.ModelHintOptional", "模型名（留空使用 CLI 默认模型）", "モデル名（空欄で CLI デフォルト）", "Model (blank for CLI default)"),
        E("Ai.Profile.ProbeCliOk", "已检测到 CLI：{0}", "CLI を検出しました：{0}", "CLI detected: {0}"),

        E("Ai.Err.HttpsRequired", "公网 API 端点必须使用 HTTPS，以保护 API Key 安全。", "公開 API エンドポイントは API Key 保護のため HTTPS が必須です。", "Public API endpoints must use HTTPS to protect your API key."),
        E("Ai.Err.Unauthorized", "鉴权失败（401/403）：请检查 API Key 是否有效或环境变量是否正确。", "認証エラー（401/403）：API Key または環境変数を確認してください。", "Authentication failed (401/403): please check your API key or environment variable."),
        E("Ai.Err.RateLimited", "请求过于频繁或额度已满（429）：请稍后重试或切换其他预设。", "レート制限または上限超過（429）：しばらく待ってから再試行してください。", "Rate limited or quota exceeded (429): please retry later or switch profile."),
        E("Ai.Err.CliNotFound", "未在本机找到 CLI「{0}」。请先安装并在终端完成登录，或手动指定可执行文件路径。", "CLI「{0}」が見つかりません。インストールしてログインするか、実行パスを指定してください。", "CLI \"{0}\" was not found. Install and sign in first, or specify its executable path."),
        E("Ai.Err.CliFailed", "CLI 执行失败（退出码 {0}）：{1}", "CLI 実行エラー（終了コード {0}）：{1}", "CLI exited with code {0}: {1}"),
        E("Ai.Err.ApiKeyMissing", "尚未配置 API Key。请在 AI 设置中填写密钥，或配置环境变量 {0}。", "API Key が未設定です。AI 設定で入力するか環境変数 {0} を設定してください。", "API key is missing. Enter it in AI Settings or set environment variable {0}."),

        E("Ai.Cfg.TitleMulti", "AI 设置", "AI 設定", "AI Settings"),
        E("Ai.Profile.EndpointLabel", "API 服务地址（Base URL）", "API エンドポイント（Base URL）", "API Base URL"),
        E("Ai.Profile.AllowLanHttp", "允许连接局域网内的 HTTP 地址（公网仍强制 HTTPS）", "LAN 内の HTTP アドレスを許可（公開 URL は HTTPS 必須）", "Allow private LAN HTTP endpoints (public URLs still require HTTPS)"),
        E("Ai.StatusDisconnectedProvider", "未连接 {0}", "{0} 未接続", "{0} not connected"),
        E("Ai.SafetyNoticeCloud", "当前使用云端 API（{0}），严禁修改正文", "クラウド API（{0}）使用中・本文の直接編集は禁止", "Using cloud API ({0}) — never edits manuscript directly"),
        E("Ai.SafetyNoticeCli", "当前使用本机 CLI（{0} · 只读），严禁修改正文", "ローカル CLI（{0}・読み取り専用）使用中・本文編集禁止", "Using local CLI ({0}, read-only) — never edits manuscript directly"),
        E("Ai.EmptyGuideRemote", "当前预设：{0}。配置好 API Key 或环境变量后点击「检测连接」即可开始按书讨论；不使用 AI 时写作、设定集与地图照常可用。", "現在のプロファイル：{0}。API Key または環境変数を設定して「接続確認」を押すと議論を開始できます。AI 未使用時も執筆・設定集・地図はそのまま使えます。", "Active profile: {0}. Configure your API key or environment variable and click \"Check\" to start; writing, Codex, and maps work without AI."),
        E("Ai.EmptyGuideCli", "当前预设：{0}。确认本机已安装并登录对应 CLI 后点击「检测连接」即可开始按书讨论；不使用 AI 时写作、设定集与地图照常可用。", "現在のプロファイル：{0}。ローカル CLI をインストール・ログイン後に「接続確認」を押すと議論を開始できます。AI 未使用時も執筆・設定集・地図はそのまま使えます。", "Active profile: {0}. Make sure the CLI is installed and signed in locally, then click \"Check\" to start; writing, Codex, and maps work without AI.")
    ];
}

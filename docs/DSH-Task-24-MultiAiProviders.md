# 书魂 · DSH 任务 24（第十二阶段）：多 AI 接口开放与统一调度层（API + 本机 CLI）

> 阶段定位：`docs/ROADMAP-v3.md` 第十二阶段任务单。在完全保留本地 Ollama 零回归的基础上，新增统一 `IAiChatClient` 调度层，同时支持 **API Key 协议**与**本机 CLI 通道**，让现有 6 大 AI 技能（资料提取、生图提示词、漫剧分镜、地图规划、问书 RAG、一致性检查）与剧情讨论面板无感复用。

---

## 1. 参考项目与协议/许可核对（依据 `AGENTS.md`）

| 参考项目 / 协议 | 许可证 | 采用范围（零第三方代码 / 零 NuGet 引入） | 书魂差异适配 |
|---|---|---|---|
| [ollama/ollama](https://github.com/ollama/ollama) | MIT | 保留现有 `/api/tags`、`/api/chat`、`/api/embed` 协议与三档硬件预设 | 行为与离线体验 100% 零回归 |
| [openai/codex](https://github.com/openai/codex) | Apache-2.0 | **仅对齐 CLI 非交互调用协议**：`codex exec --json` / `-o` 事件流，长上下文经 `stdin` 传入 | 启动时固定空临时工作目录并强制 `--sandbox read-only` 禁止写盘；解析 JSONL `agent_message` / `turn.completed` / `error` |
| [google-gemini/gemini-cli](https://github.com/google-gemini/gemini-cli) | Apache-2.0 | **仅对齐 Headless 非交互协议**：`gemini -p` + `--output-format stream-json` / `json`，支持管道 `stdin` | 隔离空临时工作目录、禁用自动编辑文件；解析 JSON / `stream-json` 与退出码（`0`/`1`/`42`） |
| DeepSeek API（OpenAI 兼容规范） | 商业 API 文档 | `https://api.deepseek.com/chat/completions`、Bearer 鉴权、SSE 流式、`response_format: {"type":"json_object"}` | 按官方文档要求，使用 `json_object` 时自动确保 Prompt 显式包含 `"json"` 字样 |
| Google Gemini REST API | 商业 API 文档 | `generativelanguage.googleapis.com/v1beta`、`:streamGenerateContent?alt=sse`、`generationConfig.responseMimeType = "application/json"` | API Key 统一放入 `x-goog-api-key` 请求头，绝不拼接进 URL 查询参数，避免日志泄露 |

---

## 2. 统一架构设计（零 NuGet 依赖，纯逻辑与 UI 分离）

### 2.1 提供方枚举与多配置预设（`AiSettings.cs`）
- 新增 `AiProviderKind` 枚举：
  - `Ollama`（本地默认）
  - `OpenAiCompatible`（OpenAI / Codex 模型、LM Studio、llama.cpp server、vLLM 及兼容中转站）
  - `DeepSeek`（默认端点 `https://api.deepseek.com`，模型预设 `deepseek-chat` / `deepseek-reasoner`）
  - `GeminiApi`（默认端点 `https://generativelanguage.googleapis.com/v1beta`）
  - `CodexCli`（调用本机已登录的 `codex` CLI）
  - `GeminiCli`（调用本机已登录的 `gemini` CLI）
- 新增 `AiProfile` 模型（ID、名称、提供方、端点、模型名、Embedding 模型、上下文预算字符数、温度、自定义 CLI 路径、附加参数开关、是否优先读环境变量、DPAPI 加密后的 Key 密文）。
- `AiSettings` 升级至 Schema `Version = 2`：
  - **向后兼容迁移**：读取旧版 `Version = 1` 的 `ai-settings.json` 时，自动将其迁移为一条默认 `Ollama` Profile（保留原有 `Endpoint`、`Tier`、`Model`、`EmbeddingModel`、`Temperature`、`AllowLanEndpoint` 与上下文勾选项）。
  - **云端隐私确认标记**：`CloudPrivacyAccepted`（首次切换到非回环云端 API 或 CLI 时弹窗一次性确认）。

### 2.2 密钥安全存储（`SecretProtector.cs`）
- **零 NuGet 依赖**：通过 Win32 P/Invoke 调用 `crypt32.dll` 的 `CryptProtectData` / `CryptUnprotectData`（`CRYPTPROTECT_UI_FORBIDDEN = 0x1`，当前 Windows 用户作用域），加密后以 Base64 存于 `ai-settings.json`。
- **环境变量回退与优先**：支持读取 `OPENAI_API_KEY`、`DEEPSEEK_API_KEY`、`GEMINI_API_KEY`；便携模式下 U 盘跨机时提示 DPAPI 绑定当前系统账户，并建议搭配环境变量使用。
- **严禁泄密**：API Key **绝不**写入任何书籍 `.json`、导出文件、备份包或错误提示文本。

### 2.3 统一客户端抽象与四类适配器
- 抽象 `IAiChatClient`（覆盖：连接/版本探测、流式对话 `StreamChatAsync`、结构化 JSON 生成 `GenerateStructuredAsync`、校验失败重试 `GenerateStructuredWithRetryAsync`、可选向量嵌入 `TryEmbedAsync`）。
- 适配器实现：
  1. **`OllamaAiClient`**：复用现有 `OllamaClient`，保留全部 NDJSON 流式、JSON Schema、Embedding 与错误分类逻辑。
  2. **`OpenAiCompatibleClient`**：
     - 统一处理 `OpenAiCompatible` 与 `DeepSeek`；
     - `Authorization: Bearer <key>`，解析 `text/event-stream`（`data: {...}` / `[DONE]`）流式输出；
     - 结构化输出优先尝试 `json_schema`，服务端返回不支持时自动平滑降级为 `json_object`（并确保 Prompt 含 `"json"` 关键字）；
     - 可读错误分类：401（Key 无效）、429（配额/限流）、404（模型或端点错误）、超时与取消。
  3. **`GeminiApiClient`**：
     - 使用 `x-goog-api-key` 请求头鉴权（URL 中绝不出现 Key）；
     - 支持 `:streamGenerateContent?alt=sse` 流式输出；
     - 结构化输出设置 `generationConfig.responseMimeType = "application/json"`（并兼容 `responseSchema`）；
     - 可选调用 `:batchEmbedContents`；未配置或失败时自动降级。
  4. **`CliAiClient`（`CodexCli` / `GeminiCli`）**：
     - 自动探测 `PATH` 中的 `codex` / `gemini`（亦支持手动指定可执行文件路径），提供版本探测；
     - **长文本走 `stdin` 管道**：规避 Windows 命令行 8,191 字符上限；
     - **只读沙箱隔离**：为每次调用创建独立的空临时目录作为 `WorkingDirectory`，`CodexCli` 显式附带 `--sandbox read-only`，`GeminiCli` 使用非交互 `--output-format stream-json` / `json` 禁止自动改写工作区文件；调用结束清理临时目录；
     - **取消与进程清理**：取消或切书/删书时立即 `Kill(entireProcessTree: true)`，不留僵尸子进程。

### 2.4 全技能复用与安全边界
- 将 `AiLoreExtractor`、`AiImagePromptGenerator`、`AiComicScriptGenerator`、`AiMapPlanner`、`AiAskBookService`、`AiConsistencyChecker` 与 `AiPanel` 统一改为经由 `IAiChatClient` 调用（按当前选中 `AiProfile` 创建客户端）。
- **上下文预算**：本地 `Ollama` 继续沿用三档硬件预设（4K / 8K / 16K）；云端 API / CLI Profile 允许自定义更大预算（默认 `32,000` 字符，上限 `120,000` 字符）。
- **问书 RAG 优雅降级**：当当前 Profile 不支持 Embedding 或调用失败时，自动无缝回退至本地 BM25 词法检索（零报错）。
- **单书隔离与绝不改正文**：所有适配器均不持有写入 `Book.Entries` 的能力；切书/删书立即取消运行中的 HTTP 请求或 CLI 子进程。

---

## 3. UI 交互改动

1. **`AiSettingsDialog` 升级为多配置预设（Profiles）管理**：
   - 左侧/顶部预设列表：新增、复制、删除、设为默认；
   - 提供方选择：`Ollama（本地）` / `OpenAI / Codex API` / `DeepSeek API` / `Google Gemini API` / `OpenAI 兼容端点` / `Codex CLI（本机）` / `Gemini CLI（本机）`；
   - 一键填充常用端点与模型模板；
   - API Key 密码框掩码输入 + 「优先使用环境变量」勾选；
   - CLI 路径浏览与「探测本机 CLI」按钮；
   - 上下文预算与温度配置、「测试连接」即时反馈。
2. **右栏 `AiPanel` 快捷切换**：
   - 顶部增加「当前 AI 预设」下拉框，作者写作时可随时在本地 Ollama、DeepSeek、Gemini、OpenAI/Codex 或本机 CLI 之间一键切换（首次切至云端/CLI 弹出一次性隐私确认）。
3. **三语本地化**：新增 `Strings.Task24.cs`（简中 / 日语 / 英语，零缺失键、占位符一致）。

---

## 4. 验收测试清单（离线可测，零外网与零真实 Key 依赖）

- **`Task24CoreChecks`（`NovelsoulChecks`）**：
  1. `AiSettings` v1 → v2 自动无损迁移，保留原有 Ollama 全部字段；
  2. `SecretProtector` DPAPI 加密/解密往返、空值/损坏密文容错，确认书籍 JSON 绝不含 Key 字段；
  3. `OpenAiCompatibleClient`（OpenAI / DeepSeek）SSE 流式解析、401/429/404 错误分类、`json_schema` → `json_object` 降级与 `GenerateStructuredWithRetryAsync` 重试闭环；
  4. `GeminiApiClient` 验证 `x-goog-api-key` 请求头鉴权（URL 不含 Key）、SSE 流式、JSON 输出与取消；
  5. `CliAiClient`（注入假进程跑器）验证 `CodexCli` / `GeminiCli` JSONL 解析、`stdin` 长文本传输、空临时目录隔离、取消立即终止进程树与未安装 CLI 可读提示；
  6. 6 大技能切换不同 Profile 保持单书隔离且 `Book.Entries` 零变化；不支持 Embedding 时问书 RAG 自动降级 BM25；
  7. 3 个 `.csproj` 零 `<PackageReference>` 硬断言与三语词条完整性校验。
- **`Task24WindowChecks`（`NovelsoulWindowChecks`）**：
  1. `AiSettingsDialog` 新增/复制/切换/删除多类型 Profile（含 API 与 CLI）、隐私确认弹窗与测试连接状态反馈；
  2. `AiPanel` 顶部预设下拉切换、切书/删书立即取消请求；
  3. 简中 / 日语 / 英语实时切换无 `MissingKeys`。

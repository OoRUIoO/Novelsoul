# 书魂 · DSH 任务 19（第七阶段）：本地 AI 基础设施（Ollama 三档预设）+ TXT 智能导入

## 1. 开发背景与参考来源（依据 `AGENTS.md`）

- **参考项目与许可核对**：
  1. **[Ollama](https://github.com/ollama/ollama)**（MIT 许可）及 [OpenAI 兼容接口说明](https://github.com/ollama/ollama/blob/main/docs/api/openai-compatibility.mdx)
     - 采用原生 HTTP API：`/api/tags`（探测服务在线状态与已安装模型列表）、`/api/chat`（支持 NDJSON 流式分片返回、`format` JSON Schema 结构化输出约束、系统提示词与多轮消息）或 `/v1/chat/completions`（SSE 流式）。
  2. **推荐开源模型：Qwen3 系列**（`qwen3:1.7b`、`qwen3:4b`、`qwen3:8b`、`qwen3:14b`，**Apache-2.0 许可**）
     - 书魂本体**不内置任何模型权重**，由用户通过本机 Ollama 自行下载运行；未来免费公开发布无模型再分发许可风险。
- **工程与依赖约束**：
  - 维持**零第三方 NuGet 依赖**，完全基于 .NET 10 原生 `System.Net.Http.HttpClient`、`System.Text.Json` 与内置 `System.Text.CodePagesEncodingProvider.Instance` 实现；
  - **AI 权限红线**：本阶段及后续所有 AI 功能均**严禁直接修改正文**；未安装或未启动 Ollama 时主软件所有写作/设定/地图功能照常可用，仅在 AI 面板给出清晰友好的连接状态与安装指引。

---

## 2. 模块 A：TXT 智能导入（不依赖 AI，立即可用）

### 2.1 兼容性要求
- **保留既有 `ManuscriptText.ReadChapter` 签名与严格 UTF-8 行为不变**，确保既有 `NovelsoulChecks` 中测试“损坏 UTF-8 被拒绝”和“含空字符被拒绝”的用例 100% 通过。

### 2.2 纯逻辑核心（`src\Novelsoul\TxtBookImporter.cs`，加入 `NovelsoulChecks.csproj`）
1. **多编码自动探测与手动覆盖**：
   - 在程序初始化与导入器静态构造中注册 `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)`；
   - 自动探测优先级：`UTF-8 BOM` → `UTF-16 LE/BE BOM` → 严格无替换 `UTF-8` → `GB18030`（覆盖 GBK/GB2312）→ `Shift-JIS`；
   - 支持用户手动指定编码重新解码预览（编码下拉：`自动探测 / UTF-8 / GB18030 (GBK) / UTF-16 / Shift-JIS`）。
2. **真实网文 TXT 脏字符容错与二进制文件拦截**：
   - 扫描文件头部与整体空字节比例：若判定为真正的二进制文件（例如含 PNG/ZIP/PDF/PE 魔数，或不可打印控制字节占比过高），明确拒绝并提示可读错误；
   - 若仅夹杂零星 `\0` 空字节（例如真实网文 50 章试读样本 TXT 在约 400KB UTF-8 文本中夹杂 8 个 `\0`），自动剥离空字节并记录 `CleanedNullCount`，在预览提示栏告知作者“已自动清理 N 个异常空字符”。
3. **多格式网文章节智能切分**：
   - 识别常见中文/日文/英文小说章节标题行（行长受限如 `<= 80` 字，避免把正文长句误判为章名）：
     - `第[零一二三四五六七八九十百千万两0-9]+[章回节话幕集]`（可带前导卷名，如 `第一卷 ... 第1章 ...`）
     - `卷[零一二三四五六七八九十百千万0-9]+\s+.*?第[零一二三四五六七八九十百千万0-9]+[章回节]`（完整覆盖 `卷一 卷土重来 第1章 人生无常` 等常见网文格式）
     - 独立特殊章：`序章`、`楔子`、`引子`、`尾声`、`番外`、`后记`、`プロローグ`、`エピローグ`、`Prologue`、`Epilogue`
     - 英文/日文：`Chapter [0-9IVXLCDM]+`、`第[0-9]+話`
   - 首个章节标题之前的非空前导文字（如有），自动保留为「序章 / 引言」章节，**绝不丢字**；
   - 若全文未匹配到任何章节标题，自动作为单章（以文件名作为章名）预览导入。

### 2.3 导入预览弹窗（`TxtImportDialog.cs`）与主窗入口
- 在主窗口菜单（如「更多」或「导入」菜单）新增 **「智能导入整本 TXT…」**（保留原有「导入单章 TXT」）；
- `TxtImportDialog` 展示：
  - 编码选择下拉框（切换即实时重新切分预览）+ 识别状态提示（编码名、总章数、总字数、已清理空字符提示）；
  - 书名输入框（默认文件名去掉 `.txt`）；
  - 左侧章节列表（序号 + 标题 + 字数），右侧选中章节的正文只读预览；
  - 导入模式单选：**「新建为一本新小说」**（默认）或 **「追加章节到当前小说末尾」**（无当前书时自动禁用）；
  - 确认导入后通过 `BookStore.Save` 原子落盘，切到新书/新导入章节并刷新书架与目录。

---

## 3. 模块 B：本地 AI 基础设施与三档硬件预设

### 3.1 硬件档位与配置模型（`AiSettings.cs`，纯 C# 无 WPF，加入 `NovelsoulChecks.csproj`）
1. **三档硬件预设（`AiHardwareTier`）**：
   - `Light`（轻量版 · 核显 / 显存 `< 6GB`）：推荐模型 `qwen3:4b`（备选 `qwen3:1.7b`），上下文预算 `4096` 字符/token，单次附带上下文更精简；
   - `Standard`（标准版 · 显存 `6GB ~ 12GB`，如 RTX 4060 Laptop 8GB）：推荐模型 `qwen3:8b`，上下文预算 `8192`；
   - `Enhanced`（增强版 · 显存 `>= 12GB`）：推荐模型 `qwen3:14b`，上下文预算 `16384`。
2. **自动硬件检测（`AiHardwareDetector`）**：
   - 静默探测本机显卡显存（优先轻量调用 `nvidia-smi --query-gpu=name,memory.total --format=csv,noheader,nounits`，超时 `<= 1500ms`，无 N 卡或受限时静默降级不抛异常）与系统可用内存，给出推荐档位与简短说明；
   - 绝不阻塞软件启动，仅在首次打开 AI 设置或用户点击「重新检测硬件」时执行。
3. **配置持久化（不污染书籍 `.json`）**：
   - 在书架同级的 `WorkspaceState`（`workspace-state.json`）或独立 `ai-settings.json` 中保存：`Endpoint`（默认 `http://127.0.0.1:11434`）、`Tier`、`Model`、`Temperature`（默认 `0.7`）、`AllowLanEndpoint`（默认 `false`）；
   - 地址安全校验：默认仅允许 `localhost` / `127.0.0.1` / `[::1]`，若用户输入局域网地址需显式勾选允许，拒绝非 `http`/`https` 协议。

### 3.2 Ollama 客户端（`OllamaClient.cs`，纯 C# 无 WPF，加入 `NovelsoulChecks.csproj`）
- 构造支持注入 `HttpMessageHandler`（生产用默认 `HttpClient`，自动化测试注入本地内存 Mock Handler，**无需联网和本机 Ollama 即可 100% 测通全流程**）；
- 核心方法：
  1. `ProbeAsync(string endpoint, CancellationToken ct)`：调用 `GET /api/tags`，返回在线状态、已安装模型名列表与友好错误分类（`ConnectionRefused` / `Timeout` / `HttpError` / `InvalidEndpoint`）；
  2. `StreamChatAsync(AiChatRequest request, Action<string> onDelta, CancellationToken ct)`：调用 `POST /api/chat`（`stream: true`，可选 `format` JSON Schema 对象，传入 `options.num_ctx` 与 `options.temperature`），逐行解析 NDJSON 分片并通过 `onDelta` 回调；支持任意时刻 `ct.Cancel()` 立即中断流式读取并向上抛 `OperationCanceledException`；
  3. `GenerateStructuredAsync(AiChatRequest request, string jsonSchema, CancellationToken ct)`：封装 `format` JSON Schema 结构化输出（为第八至第十阶段角色提取、生图提示词、漫剧脚本和地图规划提供统一底层接口！）。
- 错误处理：针对连接被拒（未启动 Ollama）、模型未拉取（404，提示运行 `ollama pull <model>`）、超时、取消等情况返回清晰的三语错误提示，绝不崩溃或弹窗死循环。

### 3.3 按书上下文构建器（`AiContextBuilder.cs`，纯 C#，加入 `NovelsoulChecks.csproj`）
- 严格**按当前 `Book` 实例**构建提示词上下文，绝不访问其他书籍：
  - 可选附带：① 当前选中章节标题与正文片段（按档位预算截取）；② 本书角色卡概览（姓名、阵营、简介、关键关系）；③ 本书设定集概览（置顶及最近设定条目）；
  - 系统提示词明确约束：你是《书魂》本地小说创作助手，仅基于作者当前作品的资料进行讨论和资料建议，**不直接改写或覆盖作者正文**。

### 3.4 右栏 `AiPanel.cs` 升级与 `AiSettingsDialog.cs`
- **顶部状态与操作条**：
  - 连接状态点 + 当前档位与模型标签（未连接时显示“未连接本地 Ollama”，已连接显示模型名）；
  - 「检测连接」按钮 + 「AI 设置」按钮（打开 `AiSettingsDialog`：展示硬件检测结果、三档一键切换、本地地址设置、已安装模型下拉选择/自定义模型名、拉取命令提示如 `ollama pull qwen3:8b`）。
- **上下文勾选栏**：
  - 3 个轻巧复选框：「当前章节」「本书角色」「设定集」（默认可仅勾选当前章节，按需开启）；并保留清晰安全提示“仅与本机 Ollama 通信，不会修改正文”。
- **按书隔离的流式对话区**：
  - 每本书维护独立内存对话记录；切换小说或删书时**立即取消正在进行的流式请求**并切换到新书会话，绝不跨书串消息；
  - 每条 AI 回复底部提供 **「存入设定集」** 快捷按钮（一键将本次回复存入当前书「📁 灵感随记」文件夹并自动保存，失败提示不丢内容）和「复制」按钮。
- **底部输入与控制区**：
  - 保留 `public TextBox InputBox => input;` 公开属性；
  - 「发送」按钮（流式生成期间切换为醒目的「停止」按钮，点击立即取消生成并在半截回复末尾标注“（已停止）”）与「清空对话」按钮。
- **既有测试演进说明**：
  - 原 `Day16WindowChecks.cs` 第 104-112 行针对 Day16 旧版“AI 死占位符（无按钮、禁用输入框）”编写了三条断言。本阶段 `AiPanel` 正式升级为可用的本地 AI 面板后，需同步将该处断言更新为验证新版 `AiPanel` 的可见核心控件、未连接友好状态提示与不阻塞写作台。

---

## 4. 验收标准（`Task19CoreChecks` 与 `Task19WindowChecks`）

1. **核心逻辑检查（`Task19CoreChecks.cs`）**：
   - **TXT 智能导入**：UTF-8 BOM / 严格 UTF-8 / UTF-16 / GB18030(GBK) / Shift-JIS 全部正确解码；自动剥离零星 `\0` 并汇报清理数；真正二进制文件被拒绝；带卷前缀（如 `卷一 卷土重来 第1章 人生无常`）、普通 `第X章`、`序章`/`番外`、英文 `Chapter 1`、前导文字与无章节头全文均切分准确且不丢字；
   - **三档硬件预设与地址校验**：`Light` / `Standard` / `Enhanced` 推荐模型与上下文预算映射准确；非法协议与未授权公网地址被拒绝；
   - **Ollama 客户端（Mock HttpMessageHandler）**：`/api/tags` 在线探测与模型列表解析；`/api/chat` 多分片流式回调拼接正确；`format` JSON Schema 结构化输出正确传递并解析；中途 `CancellationToken` 取消立即终止且不报错崩溃；连接拒绝、404 模型未安装与超时均返回可读错误类型；
   - **按书上下文隔离**：`AiContextBuilder` 对书 A 构建的上下文绝不包含书 B 的任何章节、角色或设定，并严格遵守档位字符预算上限。
2. **窗口自动化检查（`Task19WindowChecks.cs`）**：
   - `TxtImportDialog` 加载真实多章 GBK/UTF-8 样本预览、切换编码重解析、「导入为新小说」与「追加到当前小说」均正确持久化；
   - `AiPanel`（注入 Mock Handler）：在线检测更新状态条、流式回复实时增量显示、生成中点「停止」立即中断并保留已输出内容、断连时显示清晰错误提示且输入框可继续重试；
   - 切换小说时自动取消上一本书正在进行的流式生成并切换独立会话，A 书消息绝不出现在 B 书；
   - 点击 AI 回复上的「存入设定集」成功写入当前书「📁 灵感随记」并落盘；
   - `AiSettingsDialog` 切换三档预设与模型后持久化并在重启配置重读后生效；
   - 最小窗口（`760×520`）下 `AiPanel` 各操作按钮无裁切；简中/日/英三语切换无缺失键。
3. **回归与发布**：
   - 既有 `NovelsoulChecks`（394 项）与 `NovelsoulWindowChecks`（355 项，含演进更新后的 `Day16WindowChecks` 第 104-112 行）全部保持 0 FAIL 干净通过；
   - 更新 `NEXT_SESSION_HANDOFF.md` 并发布至 `App\`，确认 `icacls` 权限干净。

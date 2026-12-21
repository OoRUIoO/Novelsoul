# 书魂 · DSH 任务 22.5（第 10.5 阶段）：AI Skill 标准化接入与小模型稳定性增强

> 阶段定位：位于 `DSH-Task-22`（第十阶段）之后、`DSH-Task-23`（第十一阶段）之前，为 Task 23 训练数据导出统一系统提示词与结构化输出规范。

---

## 1. 开发背景与参考来源（依据 `AGENTS.md`）

- **参考项目、许可核对与差异适配**：
  1. **[567-labs/instructor](https://github.com/567-labs/instructor)**（MIT 许可，**仅借鉴设计思路，零代码与零 NuGet 引入**）
     - **借鉴设计**：结构化输出校验失败时，将精确的 Schema / 业务规则报错与重试提示（`Validator Retry Hints`）回喂模型，形成“生成 → 校验 → 纠正重试”的闭环。
     - **书魂差异适配**：在 `OllamaClient` 纯 C# 原生实现 `GenerateStructuredWithRetryAsync`（严格限制重试上限 `maxRetries <= 2` 防死循环，支持 `CancellationToken` 即时取消），并由 5 个结构化生成模块提供轻量业务规则校验器。
  2. **[SillyTavern](https://github.com/SillyTavern/SillyTavern)**（AGPLv3 许可，**仅借鉴 World Info 触发与上下文预算设计思路，零代码引入**）
     - **借鉴设计**：按正文/提问关键词与别名动态激活相关角色与设定集条目，结合“置顶条目优先”策略，在有限上下文窗口内最大化有效信息密度。
     - **书魂差异适配**：在 `AiContextBuilder` 与 `AiConsistencyChecker` 中基于单书内存模型实现关键词/别名触发、置顶优先排序与 `Light` / `Standard` / `Enhanced` 三档字符预算严格截断。
  3. **[getzep/graphiti](https://github.com/getzep/graphiti)**（Apache-2.0 许可，**仅借鉴时序事实作用域思路，零代码引入**）
     - **借鉴设计**：为知识基线中的实体与事实标注时间/章节作用域，减少后续剧情演化对早期章节的误判。
     - **书魂差异适配**：在 `AiConsistencyChecker.BuildFactBaseline` 中为已关联章节出处的角色与设定条目附带首次出现/出处章节序号（如 `（首次出场：第10章）` / `（出处：第8章）`），并在请求中注入当前待检章节序号。
  4. **[Ollama](https://github.com/ollama/ollama)**（MIT 许可）
     - **借鉴设计**：沿用 `/api/chat` 的 `format` JSON Schema 强约束与 NDJSON 实时流式输出。
     - **书魂差异适配**：延续零第三方 NuGet 依赖与离线 `HttpMessageHandler` 可测架构。

- **工程与权限红线**：
  - 维持 **零第三方 NuGet 依赖**（纯 .NET 10 + WPF 原生实现）；
  - **严禁直接修改、替换或覆盖作者章节正文（`Book.Entries`）**；
  - **不做 Markdown 语法渲染污染**：纯文本卡片与问答回答保持干净纯文本；
  - **严格按书隔离**：所有提示词组装、RAG 检索、一致性基线与重试均绑定单一 `Book.Id`；
  - **旧书 JSON 零破坏**：不升级 `Book.SchemaVersion`。

---

## 2. 6 份标准化 `SKILL.md` 及 4 处评审修订点

将原 `chatgpt-skill/` 下的 6 份文件收编至标准目录 `Skills/<skill-id>/SKILL.md`，并在 `build-and-publish.cmd` 发布时自动同步复制到 `App\Skills\`：

1. `Skills/comic-storyboard/SKILL.md`（`comic-storyboard`）：将正文汉字数值统一改为阿拉伯数字（`9 项`、`每镜加 1`、`1 个动作重点`、`2~10 秒`、`2 键`、`9 键`）。
2. `Skills/image-prompt/SKILL.md`（`image-prompt`）：放宽英文校验规则，禁止中文与乱码/控制字符，但允许英文生图词中合理的连字符 `-` 与数字（如 `full-body`、`cel-shaded`、`2D`、`16-bit`），同步更新 `Quality Checklist` 正则表达式。
3. `Skills/lore-extract/SKILL.md`（`lore-extract`）：汉字数值改为阿拉伯数字（`4 个数组`、`10~40 字`、`4 数组`），并在 `## System Prompt` 中补一行极简 JSON 骨架以兼容不支持 `format` Schema 强约束的外部 AI。
4. `Skills/consistency-check/SKILL.md`（`consistency-check`）：统一数值表述（`7 个非空字符串`、`7 键齐全`），保留严格时间线与引文规则。
5. `Skills/map-planner/SKILL.md`（`map-planner`）：将正文汉字数值统一改为阿拉伯数字（`6 键`、`4 个数组`、`0.08~0.92`、`3~8 个区域`、`半径 0.10~0.30`、`2~5 个`、`至少 2 点`、`不小于 0.10`）。
6. `Skills/ask-book-rag/SKILL.md`（`ask-book-rag`）：保持实时逐字流式输出体验，不因按句校验阻塞显示，改为流式结束后由宿主核验 `[1]..[K]` 引用编号范围。

---

## 3. 零依赖 `AiSkillRegistry` 混合加载机制与安全边界

- **混合加载**：采用「C# 内置默认兜底 + 本地 `Skills/<skill-id>/SKILL.md` 可选覆写」机制；使用零第三方依赖的极简 `key: value` Frontmatter 与 `## Section` 解析器（解析 `id`、`name`、`version`、`recommended_temperature`、`target_tiers`、`## System Prompt`、`## Validator Retry Hints`）。
- **静默回退**：外部文件缺失、为空、格式损坏或 `id` 不匹配时，自动静默回退至 C# 内置默认定义，绝不抛异常崩溃。
- **代码层安全边界锁死**：
  - 外部 `SKILL.md` 仅允许覆写系统提示词正文（长度上限 `8000` 字）、重试提示词（长度上限 `1500` 字）、名称/版本/目标档位与推荐温度（强制钳位在 `[0.0, 0.6]`）；
  - 绝不允许外部文件覆写 JSON Schema、文件写权限、审阅箱/撤销栈流程或跨书隔离约束（如 `## JSON Schema` / `## Permissions` 等未授权节会被忽略）。

---

## 4. 小模型稳定性增强与 6 大 AI 模块接入

1. **校验失败自动纠正重试闭环（`OllamaClient.GenerateStructuredWithRetryAsync`）**：
   - `AiComicScriptGenerator`：校验 `shots` 非空、9 字段完整、镜号在分段内连续递增、`duration_seconds` 在 `[2, 10]`。
   - `AiImagePromptGenerator`：校验 4 字段完整，且 `positive_prompt_en` / `negative_prompt_en` / `character_anchor` 不含中文、全角杂字符或乱码，允许 `-` 与数字。
   - `AiLoreExtractor`：校验 4 个数组存在且每条非空 `excerpt` 必须在当前章节原文中逐字匹配定位。
   - `AiConsistencyChecker`：校验 `issues` 结构完整、枚举合法，且 `chapter_quote` 必须在当前章节原文中逐字匹配定位。
   - `AiMapPlanner`：校验 6 个根键、坐标在 `[0.06, 0.94]`、地形/骨架/标记枚举合法，且多个标记不发生严重空间堆叠（最小间距校验）。
   - `BookRagIndex`（`AiAskBookService`）+ `AiAskBookWindow`：保持 `StreamChatAsync` 实时流式输出，结束后调用 `VerifyCitations` 核验 `[1]..[K]` 编号范围并在界面状态栏提示越界编号。
2. **上下文预算与时序基线增强**：
   - `AiContextBuilder`：结合当前章节正文与用户当前提问提取关键词/别名触发角色与设定集排序，置顶设定优先保留，严守三档字符预算。
   - `AiConsistencyChecker.BuildFactBaseline`：修复别名匹配，为已关联章节出处的角色与设定集补充首次出现/出处章节序号，按置顶与正文关键词优先排序。

---

## 5. 验收测试清单

- `NovelsoulChecks`（`Task22_5CoreChecks`）：
  1. 6 份磁盘 `Skills/<id>/SKILL.md` 完整加载与 4 处评审修订核验；
  2. `AiSkillRegistry` 正常覆写、缺失/损坏/空文件/`id` 不匹配静默回退、温度钳位与越权节忽略；
  3. 5 大结构化模块在 Mock 下触发“校验失败 → 报错回喂纠正重试 → 二次通过”、重试上限防死循环与 `CancellationToken` 即时取消；
  4. `ask-book-rag` 实时流式回调不阻塞 + 结束后 `[1]..[K]` 引用范围核验；
  5. `AiContextBuilder` 关键词/别名触发与置顶优先预算截断、`AiConsistencyChecker.BuildFactBaseline` 章节时序标注；
- `NovelsoulChecks` 与 `NovelsoulWindowChecks` 全量 0 FAIL；
- `build-and-publish.cmd` 成功构建并确认 `App\Skills\` 已同步打包 6 份 `SKILL.md`；
- 更新 `NEXT_SESSION_HANDOFF.md` 记录新基线。

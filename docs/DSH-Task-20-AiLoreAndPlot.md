# 书魂 · DSH 任务 20（第八阶段）：AI 资料助手与剧情讨论

## 1. 开发背景与参考来源（依据 `AGENTS.md`）

- **参考项目、许可核对与差异适配**：
  1. **[Ollama](https://github.com/ollama/ollama)**（MIT 许可）及 [OpenAI 兼容接口说明](https://github.com/ollama/ollama/blob/main/docs/api/openai-compatibility.mdx)
     - **借鉴设计**：沿用第七阶段落地的 `OllamaClient` 原生 `/api/chat` 接口，利用 `format` JSON Schema 约束输出合法结构化 JSON；资料提取采用低温度（`<= 0.25`）提升确定性，支持流式取消（`CancellationToken`）与清晰错误分类；推荐 Qwen3 三档开源模型（`qwen3:1.7b` / `qwen3:4b` / `qwen3:8b` / `qwen3:14b`，Apache-2.0 许可，软件本体不内置任何权重）。
     - **书魂差异适配**：针对轻量模型偶发在 JSON 前后附加 `<think>...</think>` 思考标签或 Markdown ```` ```json ```` 代码围栏、枚举大小写/中文别名漂移、长章超出轻量档 `4096` 上下文窗口等问题，在 `OllamaClient` 与 `AiLoreExtractor` 中增加安全解包、长章按自然段自动分片、畸形/半截响应容错降级（不崩溃、不阻断批量任务其他章节）。
  2. **[novelWriter](https://github.com/saga-soft/novelWriter)**（GPLv3 许可，**仅参考工作流与数据结构，零代码引入**）
     - **借鉴设计**：参考其条目到章节的交叉引用溯源（Provenance）、非破坏性大纲/资料审阅工作流，以及从条目跳到章节正文并快速返回资料卡/审阅界面的双向导航体验。
     - **书魂差异适配**：所有提取建议严格挂载书魂原生的 `KbSource` / `MemoSource`（含 `EntryId`、`EntryTitle`、`Excerpt`、`StartOffset`、`Length`），并严格复用 `Book.Knowledge` 与 `Book.Memos` / `Book.CodexFolders` 单源存储，不新增或升级 `Book.SchemaVersion`（保持 v1~v6 向后兼容），未确认的 AI 建议仅存于按书隔离的内存审阅箱中，绝不污染书籍 `.json`。
- **工程与权限红线**：
  - 维持**零第三方 NuGet 依赖**（纯 .NET 10 + WPF 原生实现）；
  - **绝不直接修改、替换或覆盖作者章节正文（`Book.Entries`）**；
  - **绝不静默覆盖作者手写资料**：一切资料写入走「结构化提取 → 待确认建议卡审阅 → 作者逐条/编辑后/批量采纳 → 写入当前书（支持撤销本次采纳回滚）」流程；
  - **严格按书隔离**：所有对话会话、提取后台任务、待确认建议箱与撤销栈均按 `Book.Id` 独立维护；切书、删书或关闭窗口时立即取消正在运行或暂停中的后台任务。

---

## 2. 模块 A：章节角色与设定结构化提取 + 审阅箱

### 2.1 JSON Schema 输出结构（`AiLoreExtractor.ExtractionJsonSchema`）
调用 `OllamaClient.GenerateStructuredAsync` 时传入固定 JSON Schema，约束模型输出以下四个顶层数组（字段扁平简洁，兼容轻量档 `qwen3:1.7b` / `4b`）：

```json
{
  "type": "object",
  "properties": {
    "new_characters": {
      "type": "array",
      "items": {
        "type": "object",
        "properties": {
          "name": { "type": "string" },
          "alias": { "type": "string" },
          "faction": { "type": "string" },
          "tags": { "type": "array", "items": { "type": "string" } },
          "summary": { "type": "string" },
          "appearance": { "type": "string" },
          "personality": { "type": "string" },
          "history": { "type": "string" },
          "excerpt": { "type": "string" }
        },
        "required": ["name", "summary", "excerpt"]
      }
    },
    "character_updates": {
      "type": "array",
      "items": {
        "type": "object",
        "properties": {
          "name": { "type": "string" },
          "alias": { "type": "string" },
          "faction": { "type": "string" },
          "tags": { "type": "array", "items": { "type": "string" } },
          "summary_add": { "type": "string" },
          "appearance_add": { "type": "string" },
          "personality_add": { "type": "string" },
          "history_add": { "type": "string" },
          "excerpt": { "type": "string" }
        },
        "required": ["name", "excerpt"]
      }
    },
    "new_relations": {
      "type": "array",
      "items": {
        "type": "object",
        "properties": {
          "source_name": { "type": "string" },
          "target_name": { "type": "string" },
          "relation_name": { "type": "string" },
          "category": { "type": "string", "enum": ["Neutral", "Friendly", "Faction", "Hostile"] },
          "strength": { "type": "string", "enum": ["Light", "Medium", "Deep"] },
          "note": { "type": "string" },
          "excerpt": { "type": "string" }
        },
        "required": ["source_name", "target_name", "relation_name", "category", "strength", "excerpt"]
      }
    },
    "codex_entries": {
      "type": "array",
      "items": {
        "type": "object",
        "properties": {
          "title": { "type": "string" },
          "folder_key": { "type": "string", "enum": ["factions", "world", "places", "ideas"] },
          "content": { "type": "string" },
          "excerpt": { "type": "string" }
        },
        "required": ["title", "folder_key", "content", "excerpt"]
      }
    }
  },
  "required": ["new_characters", "character_updates", "new_relations", "codex_entries"]
}
```

### 2.2 解析容错、长章分片与批量梳理控制器
1. **畸形/半截响应容错**：
   - 自动剥离 `<think>...</think>` 及 ```` ```json ... ``` ```` 代码块；
   - 大小写不敏感 + 中文别名归一化（如 `友好`/`敌对`/`阵营`/`中立`，`浅`/`中`/`深`，`势力宗门`/`世界设定`/`地理`/`灵感随记`）；
   - 遇到半截/非法 JSON 时绝不抛出未处理异常，返回明确警告；批量梳理时跳过该章并继续梳理剩余章节，不丢失已完成章节的建议。
2. **智能重分类与出处定位**：
   - 对照当前书已有角色（按 `Title` 或 `Alias` 匹配）：若模型将已有角色误放入 `new_characters`，自动重分类为 `CharacterUpdate`；若将不存在角色放入 `character_updates`，自动转为 `NewCharacter`；
   - 每条建议自动调用 `ManuscriptText.LocateExcerpt` 计算在原文中的 `StartOffset` / `Length` 并保存 `ChapterId`、`ChapterTitle`、`Excerpt`（空摘录以章节首段摘要兜底），确保每条建议均可一键跳回原文。
3. **长章分片与章节范围批量梳理**：
   - 依据硬件档位（`Light` ~2200 字 / `Standard` ~5000 字 / `Enhanced` ~11000 字）对超长章节按自然段切分顺序提取并跨片去重；
   - 批量梳理支持按起止章节范围逐章小步调用，提供实时进度条、`Pause()`（暂停后阻断下一章请求）、`Resume()`（继续）、`Cancel()`（立即中断网络并保留已完成章节建议）。

### 2.3 冲突合并规则与「撤销本次采纳」回滚保护
1. **新角色（`NewCharacter`）**：
   - 若采纳时书中已出现同名角色（例如作者刚手写创建或同批次前序卡已创建），自动降级走 `CharacterUpdate` 增量合并，绝不重复建卡或覆盖手写内容；
   - 否则通过 `CharacterModel.EnsureRoleType` 与 `CharacterModel.Create` 建卡，写入基础字段、`Faction`、`Tags`，并通过 `CharacterModel.AddSource` 挂载章节 `KbSource`。
2. **已有角色增量补充（`CharacterUpdate`）**：
   - `Faction`：仅当原角色阵营为空时写入；若已有不同手写阵营，保留原阵营不动，将建议阵营追加到 `经历备注`；
   - `Alias`：非空且不含新别名时以 `、` 追加；
   - `Tags`：与原标签取并集去重，绝不删除原标签；
   - `Summary` / `Appearance` / `Personality` / `History`：原字段为空直接写入；已包含相同片段则幂等跳过；原字段非空时换行追加 `\n【{章节名}补充】{内容}`，100% 保留作者手写文本；
   - 挂载章节 `KbSource`。
3. **人物关系（`NewRelation`）**：
   - 查找或自动补建缺失端点角色卡（附章节 `KbSource`），保证引用完整性；
   - 正常新增调用 `CharacterModel.AddRelation` 写入分类、强度、备注；
   - 重复关系绝不覆盖作者已有非空备注与分类/强度，仅在原备注为空且建议备注非空时补充备注；
   - 遇到旧版同名非引用字段或单值限制冲突时，自动使用 `"{关系名}（关系）"` 多值引用字段写入，保护旧结构。
4. **设定集条目（`CodexEntry`）**：
   - 路由到对应设定集文件夹：`factions` → 「📁 势力宗门」、`world` → 「📁 世界设定」、`places` → 「📁 地理」、`ideas` → 「📁 灵感随记」（`FolderId = null`），或作者在「编辑后采纳」中指定的任意自定义文件夹；
   - 挂载 `MemoSource` 支持跳回原文；
   - 同文件夹下若已存在同名设定卡，绝不覆盖原卡片正文，独立新建 `"{标题}（{章节名}）"` 条目（内容完全一致时幂等跳过）。
5. **原子落盘与多步「撤销本次采纳」回滚保护**：
   - 每次单条采纳、编辑后采纳或批量采纳前，深拷贝 `Book.Knowledge`、`Book.Memos`、`Book.CodexFolders` 与本次受影响建议状态生成 `AiApplyUndoRecord`；
   - 落盘失败时立即恢复内存快照，建议维持 `Pending`；
   - 点击「撤销本次采纳」时弹出栈顶记录，仅恢复 `Knowledge`、`Memos`、`CodexFolders`（并安全清理可能产生的地图悬空引用），将建议恢复为 `Pending` 并原子落盘；**全过程绝不触碰 `Book.Entries`，作者在采纳后新写的章节正文 100% 保留**。

### 2.4 审阅箱窗口（`AiReviewWindow`）与入口
- **入口**：右栏 `AiPanel` 顶部新增「提取本章」与「审阅箱（待办计数）」按钮；主窗「更多」菜单新增「AI 章节资料提取与审阅…」。
- **功能**：支持提取当前章节、章节范围批量梳理（含进度条、暂停/继续/取消）、按类型/状态筛选、跳回原文（主窗显示「返回审阅箱」）、逐条「采纳 / 编辑后采纳（`AiSuggestionEditDialog`）/ 忽略」、批量采纳与「撤销本次采纳」。

---

## 3. 模块 B：增强剧情讨论体验（`AiPanel`）

1. **四大创作讨论快捷预设**：
   - **剧情推演**（`PlotForecast`）：结合当前章节与人物处境推演 2~3 种后续冲突与走向（仅作讨论建议，不代写正文）；
   - **人设言行核对**（`CharacterCheck`）：自动勾选当前章节 + 本书角色，对照既有设定核对人物台词、动机与行为是否贴合人设；
   - **伏笔构思**（`Foreshadowing`）：自动勾选当前章节 + 设定集，结合世界观构思可埋设伏笔与回收时机；
   - **起名助手**（`NamingHelper`）：自动勾选本书角色 + 设定集，贴合作品气质与既有命名风格生成备选名称与寓意。
2. **选定回复按文件夹归档至设定集**：
   - 保留既有「存入设定集」（`Tag = "SaveToCodex"`）一键存入「📁 灵感随记」行为，确保第七阶段回归测试 100% 兼容；
   - 每条 AI 回复操作栏新增「归档至文件夹…」（`Tag = "ArchiveToCodexFolder"`），弹出 `AiArchiveDialog` 支持编辑标题、裁剪/微调正文、在树形文件夹下拉中选择任意可接收便签的设定集文件夹（系统文件夹或自定义文件夹），并可选附带当前章节作为 `MemoSource`。

---

## 4. 验收标准（`Task20CoreChecks` 与 `Task20WindowChecks`）

1. **核心逻辑检查（`Task20CoreChecks.cs`）**：
   - `ExtractionJsonSchema` 结构合法性校验；
   - Mock `HttpMessageHandler` 单章结构化提取：完整解析 4 类建议、计算原文 `StartOffset`/`Length`、处理 `<think>`/` ```json ` 包裹与中英文枚举归一化；
   - 畸形/半截响应容错不崩溃，批量模式下正常章节结果完整保留；
   - 长章在 `Light` 档位下自动分片提取与跨片去重合并；
   - 批量范围梳理的进度汇报、暂停（阻断下一章）→ 继续、以及中途取消（保留已提取项）；
   - 冲突合并（已有角色不覆盖手写阵营/简介/标签、同名设定集不覆盖手写便签）与多步「撤销本次采纳」回滚（含落盘失败回滚与正文零改动断言）；
   - 跨书隔离与四大讨论预设提示词构建。
2. **窗口自动化检查（`Task20WindowChecks.cs`）**：
   - `AiPanel` 四大快捷预设点击填充与流式回复（正文零改动）；
   - `AiPanel`「归档至文件夹…」写入「📁 世界设定」及自定义文件夹持久化；
   - `AiReviewWindow` 单章提取、跳回原文与「返回审阅箱」联动、忽略/编辑后采纳/批量采纳与「撤销本次采纳」磁盘及面板同步回滚；
   - `AiReviewWindow` 多章批量梳理（进度条、暂停/继续、取消），以及提取进行中切书/删书立即取消后台任务并隔离甲乙两书审阅箱；
   - `760×520` 最小窗口下 `AiPanel` 与最小尺寸下 `AiReviewWindow` 按钮无裁切，简中/日/英三语切换零缺失键。
3. **回归与发布**：
   - 原有 `NovelsoulChecks`（418 项）+ `NovelsoulWindowChecks`（369 项）与新增 Task 20 测试全部 0 FAIL 通过；
   - 更新 `NEXT_SESSION_HANDOFF.md` 并安全发布最新版至 `App\`（先检测进程占用）。

# 书魂 · DSH 任务 21（第九阶段）：AI 创作技能——角色/场景生图提示词 + AI 漫剧分镜脚本

## 1. 开发背景与参考来源（依据 `AGENTS.md`）

- **参考项目、许可核对与差异适配**：
  1. **[Ollama](https://github.com/ollama/ollama)**（MIT 许可）及 [OpenAI 兼容接口说明](https://github.com/ollama/ollama/blob/main/docs/api/openai-compatibility.mdx)
     - **借鉴设计**：沿用第七/八阶段落地的 `OllamaClient` 原生 `/api/chat` 接口，通过 `format` 传入 JSON Schema 实现语法约束结构化输出；生成阶段采用低至中等温度（`<= 0.45`）兼顾画面表现力与 JSON 结构稳定性；支持 `CancellationToken` 即时中断与清晰错误分类；推荐 Qwen3 三档开源模型（`qwen3:1.7b` / `qwen3:4b` / `qwen3:8b` / `qwen3:14b`，Apache-2.0 许可，软件本体不内置任何权重）。
     - **书魂差异适配**：复用 `AiLoreExtractor.UnwrapJsonText` 自动剥离轻量模型偶发的 `<think>...</think>` 思考段与 ```` ```json ```` 围栏；超长章节在 `Light`（4096）/ `Standard`（8192）/ `Enhanced`（16384）档位下按自然段自动分段生成并连续衔接镜号，畸形或半截 JSON 响应容错降级而不崩溃。
  2. **[novelWriter](https://github.com/saga-soft/novelWriter)**（GPLv3 许可，**仅参考工作流与数据结构，零代码引入**）
     - **借鉴设计**：参考其条目到章节的交叉引用溯源（Provenance）与非破坏性衍生资料归档工作流，支持从设定条目一键跳回原文并原路返回。
     - **书魂差异适配**：生图提示词与分镜脚本归档至设定集时严格复用 `MemoSource`（`EntryId`、`EntryTitle`、`Excerpt`、`StartOffset`、`Length`）与单源 `Book.Memos` / `Book.CodexFolders`，不升级 `Book.SchemaVersion`（保持 v1~v6 完全向后兼容）；所有生成窗口与后台任务严格按 `Book.Id` 隔离。
  3. **[ComfyUI](https://github.com/comfyanonymous/ComfyUI)** / **[stable-diffusion-webui](https://github.com/AUTOMATIC1111/stable-diffusion-webui)** / `comfyui-storyboard-suite`（GPLv3 许可，**仅参考提示词规范与分镜表格工作流，零代码引入**）
     - **借鉴设计**：正向提示词（Positive Prompt）与反向提示词（Negative Prompt）分离、英文 Tag 与自然语言混合描述规范、Midjourney `--ar` 构图比例参数、角色视觉一致性锚点词（Character Anchor），以及分镜表格逐镜联动生图提示词的工作流。
     - **书魂差异适配**：在零第三方 NuGet 依赖的纯 .NET 10 + WPF 环境下，直接读取当前书的角色档案（外貌/服饰/兵器扩展属性/性格/阵营）、三级地图地点与设定集地理卡片生成提示词，并提供原生表格/卡片双视图分镜编辑与 UTF-8 BOM CSV/TXT 导出，方便对接任意外部生图与漫剧制作工具。
- **工程与权限红线**：
  - 维持 **零第三方 NuGet 依赖**（纯 .NET 10 + WPF 原生实现）；
  - **严禁直接修改、替换或覆盖作者章节正文（`Book.Entries`）**；
  - **不做 Markdown 语法渲染**：存入设定集的纯文本卡片使用清晰中文方括号分节（如 `【中文画面描述】`、`【英文正向提示词 Positive Prompt】`）；
  - **不改动 5 个默认系统文件夹**：设定集「📁 视觉与改编」作为按需创建的顶层自定义文件夹（`Name = "视觉与改编"`，`SystemKey = null`，`ParentId = null`），未执行归档时不改动旧书文件；
  - **严格按书隔离**：所有输入上下文、编辑窗口、`CancellationTokenSource` 均绑定单一 `Book`，切书、删书或关窗时立即取消后台生成任务。

---

## 2. 技能一：角色与场景「生图提示词生成器」（`AiImagePromptGenerator` + `AiImagePromptWindow`）

### 2.1 输入上下文选取（严格单书隔离与档位预算）
1. **角色（`AiImageSubjectKind.Character`）**：
   - 从当前书 `CharacterModel.Characters(book)` 中任选角色，自动汇总：姓名（`Title`）、别名（`RoleFields.Alias`）、阵营（`Faction`）、标签（`Tags`）、外貌（`RoleFields.Appearance`）、性格气质（`RoleFields.Personality`）、简介（`RoleFields.Summary`）、卡片备注（`Notes`），以及全部自定义扩展属性（`CharacterModel.Attributes`，如服饰、兵器、坐骑、境界等）。
2. **地图地点（`AiImageSubjectKind.MapPlace`）**：
   - 遍历当前书一级地图及二/三级 `SubMaps` 的全部 `MapMarker`，附带面包屑层级路径（如 `汉末十三州 › 荆襄九郡：赤壁`）、图标类型、地点备注，以及该标记关联的同书设定卡（`MemoId`）或知识库卡片（`CardId`）描述。
3. **设定集地理卡片（`AiImageSubjectKind.CodexPlace`）**：
   - 收集当前书设定集「📁 地理」（`CodexRules.PlacesKey`）及其子文件夹下的所有未删除设定条目（含结构摘要），兼容旧版 `设定·地点` 与非角色地点卡片。
4. **当前选中正文场景片段（`AiImageSubjectKind.SceneExcerpt`）**：
   - 读取写作编辑器当前选中片段（或当前章场景摘录，支持在弹窗内局部微调而不触碰章节正文），自动扫描片段中出场的当前书角色并附带其外貌锚点，同时保留精确的源章节偏移量与长度。
5. **可选补充细节（`CustomDetailNote`）**：允许作者追加临时姿态、光线、天气或构图要求。

### 2.2 内置画风预设与构图/比例选项
- **6 款画风预设（`AiArtStylePreset`）**：
  - `ClassicalChinese`（国风古典）
  - `InkXianxia`（水墨仙侠）
  - `Anime2D`（日系二次元）
  - `FantasyImpasto`（奇幻厚涂）
  - `CinematicRealistic`（电影写实）
  - `PixelRpg`（像素 RPG）
- **6 款构图/比例选项（`AiCompositionPreset`）**：
  - `FullBodyPortrait`（立绘全身，`2:3`）
  - `HalfBodyPortrait`（半身肖像，`3:4`）
  - `CloseUpHeadshot`（特写头像，`1:1`）
  - `ActionDynamic`（动态战斗构图，`16:9`）
  - `WideEstablishingScene`（场景远景，`16:9`）
  - `VerticalComicFrame`（竖屏漫剧分镜，`9:16`）

### 2.3 JSON Schema 输出格式（`AiImagePromptGenerator.ImagePromptJsonSchema`）
```json
{
  "type": "object",
  "properties": {
    "visual_description_zh": { "type": "string" },
    "positive_prompt_en": { "type": "string" },
    "negative_prompt_en": { "type": "string" },
    "character_anchor": { "type": "string" }
  },
  "required": [
    "visual_description_zh",
    "positive_prompt_en",
    "negative_prompt_en",
    "character_anchor"
  ]
}
```
- `visual_description_zh`：中文画面视觉描述（主体、服饰道具、光线氛围与构图）；
- `positive_prompt_en`：英文正向提示词（适配 Stable Diffusion / ComfyUI / Midjourney 常用 Tag 与自然语言混合规范，界面支持一键复制或附带 `--ar` 比例参数）；
- `negative_prompt_en`：英文反向提示词（若模型返回为空则自动补全通用质量过滤反向词）；
- `character_anchor`：角色一致性锚点特征词（便于多图/多镜保持发色、瞳色、服饰、兵器一致）。

### 2.4 复制与设定集归档（「📁 视觉与改编」）
- 支持一键复制英文正向提示词、英文反向提示词、中文画面描述或完整提示词包（容错剪贴板占用）。
- 支持一键存入当前书设定集的 **「📁 视觉与改编」** 文件夹（`Name = "视觉与改编"`，若不存在则自动创建该自定义顶层文件夹；已存在则直接复用，绝不重复创建）；卡片正文以无 Markdown 纯文本清晰分节，保留关联角色/地点信息，并在来源包含章节时挂载 `MemoSource` 支持跳回原文；磁盘写入失败时原子回滚 `Memos` 与 `CodexFolders`。

---

## 3. 技能二：章节/选段「AI 漫剧分镜脚本生成器」（`AiComicScriptGenerator` + `AiComicScriptWindow`）

### 3.1 输入源、档位分段与角色锚点注入
1. **输入源**：支持选择「当前/指定章节」或「正文选中片段」（记录 `EntryId`、`EntryTitle`、`Excerpt`、`StartOffset`、`Length`）。
2. **硬件档位自动分段与镜号续接**：
   - `Light`：每段上限 `1200` 字；
   - `Standard`：每段上限 `2800` 字；
   - `Enhanced`：每段上限 `6000` 字。
   - 按自然段与句末标点安全切分，逐段调用 `OllamaClient.GenerateStructuredAsync`；第 `k > 1` 段提示词注入上一段末镜摘要与续接镜号，并在合并后统一顺序重排连续镜号（`1, 2, ..., N`）；实时汇报 `AiComicGenerationProgress`（进度条与状态文字），支持随时取消。
3. **自动注入出场角色外貌特征锚点**：
   - 扫描待改编文本中出现的当前书角色（匹配姓名或别名），提取外貌、服饰/兵器扩展属性与阵营气质，注入 `【出场角色外貌一致性锚点】` 供模型全篇保持角色视觉统一。

### 3.2 JSON Schema 输出格式（`AiComicScriptGenerator.ComicScriptJsonSchema`）
```json
{
  "type": "object",
  "properties": {
    "episode_title": { "type": "string" },
    "shots": {
      "type": "array",
      "items": {
        "type": "object",
        "properties": {
          "shot_number": { "type": "integer" },
          "shot_scale": { "type": "string" },
          "camera_movement": { "type": "string" },
          "visual_description": { "type": "string" },
          "characters_and_action": { "type": "string" },
          "dialogue": { "type": "string" },
          "narration": { "type": "string" },
          "sound_bgm": { "type": "string" },
          "duration_seconds": { "type": "number" }
        },
        "required": [
          "shot_number",
          "shot_scale",
          "camera_movement",
          "visual_description",
          "characters_and_action",
          "dialogue",
          "narration",
          "sound_bgm",
          "duration_seconds"
        ]
      }
    }
  },
  "required": ["shots"]
}
```
- 景别支持中/日/英别名归一化（`特写` / `近景` / `中景` / `全景` / `远景`，保留合理自定义景别），建议时长自动钳制在 `1..120` 秒（缺省为 `4` 秒）。

### 3.3 分镜工作台交互、单镜联动生图、设定集归档与导出
- **表格 / 卡片双视图人工微调**：支持在表格视图与卡片视图间无缝切换，直接编辑每镜全部 9 个字段，并支持新增分镜、上移/下移排序与删除分镜。
- **单镜一键生图提示词**：每镜均提供「单镜生图提示词」按钮，结合该镜景别自动推导构图（如特写→特写头像、中景→半身肖像、远景→场景远景）并注入本镜出场角色锚点，生成后直接在单镜下方展示可编辑的中英文提示词，支持复制或单镜存入「📁 视觉与改编」。
- **整份分镜脚本存入「📁 视觉与改编」**：
  - 支持选择 **结构化分镜表（`CodexTemplateKind.StatTable`，10 列：镜号/景别/运镜与转场/画面视觉描述/出场角色与动作表情/台词/旁白与独白/音效与 BGM/时长(秒)/英文生图提示词）** 或 **清晰排版文字卡（`CodexTemplateKind.Text`）**；
  - 保留源章节 `MemoSource` 支持从设定集跳回原文，同时分镜工作台内置「跳回源章节」按钮（主窗显示「返回分镜工作台」）。
- **外部工具导出**：支持一键导出纯文本（`.txt`，UTF-8）与标准表格（`.csv`，UTF-8 with BOM + RFC 4180 转义，可直接用 Excel 或外部漫剧制作工具打开）。

---

## 4. 入口整合与按书隔离

- **右栏 `AiPanel`**：顶部操作栏新增「生图提示词」与「漫剧分镜」按钮（紧凑排版，确保 `760×520` 最小窗口下所有按钮零裁切）。
- **角色详情窗 `CharacterWindow`**：头部工具栏新增「生成立绘提示词」快捷入口（若处于编辑态先安全落盘，随后打开 `AiImagePromptWindow` 并自动预选该角色）。
- **主窗 `WriterWindow`**：
  - 「更多」菜单新增「AI 生图提示词生成器…」与「AI 漫剧分镜脚本工作台…」；
  - 正文右键菜单新增「选中场景生成生图提示词…」与「选中片段改编漫剧分镜…」；
  - 切书（`SelectBook`）、删书（`DeleteCurrentBook`）、清空书选（`ClearBookSelection`）及关闭主窗（`Closing`）时立即取消后台生成并关闭旧书技能窗口。

---

## 5. 验收标准（`Task21CoreChecks` 与 `Task21WindowChecks`）

1. **核心逻辑测试（`Task21CoreChecks.cs`）**：
   - 两个 JSON Schema 合法性验证；
   - 角色（含服饰/兵器自定义扩展属性）、三级地图地点、设定集地理卡片、正文场景片段 4 类生图提示词上下文构建与 Mock `HttpMessageHandler` 解析（含 `<think>` / ```` ```json ```` 剥离与畸形 JSON 容错）；
   - 6 类画风预设、6 类构图比例（含 `--ar` 格式化）与完整提示词包格式化；
   - 存入设定集「视觉与改编」自定义文件夹（自动创建、幂等复用、保留 `MemoSource`、落盘失败回滚、正文零改动）；
   - 漫剧分镜脚本：角色外貌锚点自动识别注入、9 字段解析与景别归一化、`Light` 档位长文分段续接（镜号连续不重置与进度汇报）、单镜一键生成生图提示词；
   - 整份分镜存入「视觉与改编」（`StatTable` 结构化表格往返持久化 + `FormattedText` 排版文字卡）、导出 `.txt` 与 UTF-8 BOM RFC 4180 `.csv`；
   - 中途 `CancellationToken` 取消与跨书严格隔离验证。
2. **窗口自动化测试（`Task21WindowChecks.cs`）**：
   - `AiPanel`、主窗菜单、右键菜单及 `CharacterWindow`「生成立绘提示词」全入口打通；
   - `AiImagePromptWindow` 生成、编辑、复制、一键存入「📁 视觉与改编」（`CodexWindow` 可见且正文零改动）；
   - `AiComicScriptWindow` 分段生成与进度条、表格/卡片视图切换与人工微调、单镜生图联动、`StatTable` 归档与跳回原文/返回分镜工作台、导出 `.txt`/`.csv`；
   - 生成中点击取消、切书/删书即时取消后台任务并隔离甲乙两书；
   - `760×520` 主窗与最小尺寸新窗口核心按钮无裁切，简中/日/英三语切换 `MissingKeys.Count == 0`。
3. **回归与发布**：
   - 原有 `NovelsoulChecks`（439 项）+ `NovelsoulWindowChecks`（399 项）与新增 Task 21 测试全部 0 FAIL 通过；
   - 更新 `NEXT_SESSION_HANDOFF.md` 与 `书魂项目概要_AI导读.txt`，确认无进程占用后发布至 `App\`。

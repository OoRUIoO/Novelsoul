# 书魂（Novelsoul）新对话快速交接指南

截至时间：2026-12-15  
面向读者：下一位接手的 Agent（开新任务栏后只需读本文件 + 对应任务单即可立即开工）

---

## 1. 当前工作区目录（唯一活跃路径）

- **唯一活跃源码目录**：`src\`
  - 主程序：`src\Novelsoul\Novelsoul.csproj`（.NET 10 + WPF，零第三方 NuGet 依赖）
  - 核心单元测试：`src\NovelsoulChecks\NovelsoulChecks.csproj`
  - WPF 窗口自动化测试：`src\NovelsoulWindowChecks\NovelsoulWindowChecks.csproj`
- **唯一运行产物目录**：`App\Novelsoul.exe`
- **用户快捷启动入口**：
  - `启动书魂.lnk` / `Start-Novelsoul-Recovery.cmd` → `App\Novelsoul.exe --data "<仓库根目录>\Novelsoul-Workspace\Books"`
  - 直接双击 `App\Novelsoul.exe` → 使用默认书架 `%LOCALAPPDATA%\Novelsoul\Books`
- **一键编译发布脚本**：`build-and-publish.cmd`
- **历史版本归档**：`_历史版本存档\`（所有旧 `day*`、`task-01..12`、旧压缩包均已移入此处，**不要再去改里面的东西**）
- **开发参考规范**：`AGENTS.md`
- **中长期总路线图（第五至第十一阶段 · v2.0 已收官）**：`docs\ROADMAP-v2.md`
- **v3.0 总路线图（第十二至第十五阶段 · 规划完成）**：`docs\ROADMAP-v3.md`
- **第十二阶段（已完成 · v3.0）**：`docs\DSH-Task-24-MultiAiProviders.md`
- **第十三阶段（已完成 · v3.0 卷 → 章与章纲节拍板）**：`docs\DSH-Task-25-VolumeAndOutline.md`
- **第十四阶段（已完成 · v3.0 查找替换、快照与码字统计）**：`docs\DSH-Task-26-FindSnapshotStats.md`
- **第十五阶段（已完成 · v3.0 收官 · 全局时间轴与角色演化）**：`docs\DSH-Task-27-TimelineAndEvolution.md`
- **当前状态**：v2.0（第 1~11 阶段）与 v3.0（第 12~15 阶段）已全部完成并收官。

### 重要环境避坑提示
1. **为什么之前迁移到 `src\`**：原 `dsh-work\task-12` 目录树带有 `Mandatory Label\Low Mandatory Level` 和 `DENY` ACL，导致里面的 `.exe` 写任何目录都报 `Access is denied`。新建目录 `src\` 和 `App\` 已彻底摆脱该问题，以后**绝对不要把构建产物放回 `_历史版本存档` 或旧目录**。
2. **在终端工具沙箱内运行 `dotnet` 命令**：沙箱无法读取用户 `C:\Users\...\AppData\Roaming\NuGet\NuGet.Config`，必须设置以下环境变量（`src\.buildhome\appdata\NuGet\NuGet.Config` 已配好空源）：
   ```powershell
   $bh = Join-Path (Get-Location) "src\.buildhome"
   $env:DOTNET_CLI_HOME = $bh
   $env:APPDATA = "$bh\appdata"
   $env:LOCALAPPDATA = "$bh\localappdata"
   $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
   $env:DOTNET_NOLOGO = "1"
   ```
   三个工程无第三方 NuGet 依赖，设置后可直接离线 `dotnet build` / `dotnet publish`。

---

## 2. 开发路线与当前进度

1. **第一阶段（已完成 ✅）：直觉化像素地图制作器 + 可分享自定义模板**
   - 任务单：`docs\DSH-Task-13-PixelMap.md`
2. **第二阶段（已完成 ✅）：纯灵感导向的花笺风格 Memo（无 Markdown）**
   - 任务单：`docs\DSH-Task-14-FloralMemo.md`
3. **第三阶段（已完成 ✅）：写作工作台联动与状态记忆**
   - 任务单：`docs\DSH-Task-15-WorkspaceLinkAndState.md`
4. **第四阶段（已完成 ✅）：角色与关系图打磨**
   - 任务单：`docs\DSH-Task-16-CharacterAndGraph.md`
5. **第五阶段（已完成 ✅）：设定集（原便签升级）与结构模板库**
   - 任务单：`docs\DSH-Task-17-CodexAndTemplates.md`
   - 核心成果：右栏「便签」更名为「设定集」，新增独立可展开大页面 `CodexWindow`（多层文件夹树 + 卡片网格/列表 + 详情展开）、角色单源同步投影至「📁 人物」、旧便签零损归入「📁 灵感随记」并保留花笺风格/置顶/贴片/来源跳转/回收站、内置 7 类可按需复制的原生 WPF 结构模板库（文字卡/思维导图/关系图/组织架构/时间线/等级属性表/家族族谱）。
6. **第六阶段（已完成 ✅）：三级地图与大地图优化**
   - 任务单：`docs\DSH-Task-18-MultiLevelMap.md`
   - 核心成果：实现最多三级地图（世界 → 地区 → 城市/宗门/秘境/遗迹细节图），支持右键/双击/属性栏下钻新建（空白或套用模板库）、画布下钻角标、顶部面包屑导航与分层级独立撤销栈、3 级禁钻、删除带子图标记级联清理无孤儿；新增地区/宗门/秘境/遗迹 4 类原创 16×16 地点图标与三语名称；尺寸上限升至 `512×512`（262,144 格）并加入向后兼容的 RLE 紧凑存储（`PackedCells`）与 `MapSurface` 32×32 分块渲染缓存/视口裁剪；打通地图标记与第五阶段「设定集（`CodexWindow`）」双向跳转（保留旧 `CardId` 兼容）。
7. **第七阶段（已完成 ✅）：AI 基础设施（Ollama 三档预设）+ TXT 智能导入**
   - 任务单：`docs\DSH-Task-19-AiInfraAndTxtImport.md`
   - 核心成果：
     - **TXT 智能导入**：新增 `TxtBookImporter` 与 `TxtImportDialog`（保留旧 `ManuscriptText.ReadChapter` 行为不变），支持 `UTF-8 (BOM)` / `UTF-16 LE & BE` / 严格 `UTF-8` / `GB18030(GBK)` / `Shift-JIS` 自动探测与手动切换、零星 `\0` 空字符自动清理提示与二进制文件拦截、多格式网文章节切分预览（含 `卷一 卷土重来 第1章` 等卷前缀、特殊章、英文/日文章、前导引言不丢字），支持「新建为一本新小说」与「追加章节到当前小说末尾」；
     - **本地 Ollama 基础设施**：零第三方 NuGet 依赖实现 `AiSettings` / `AiHardwareDetector`（`nvidia-smi` ≤1.2s 探测 + 内存回退，三档硬件预设 `Light`/`Standard`/`Enhanced`）/ `OllamaClient`（`/api/tags` 探测、`/api/chat` NDJSON 流式输出与 JSON Schema 结构化输出底座、即时取消、可读错误分类、可注入 `HttpMessageHandler` 离线可测）/ `AiContextBuilder`（严格按单书隔离与档位字符预算约束）；
     - **右栏 `AiPanel` 与 `AiSettingsDialog`**：按书隔离会话、按书勾选上下文（当前章节/本书角色/设定集）、生成中可随时「停止」、AI 回复一键「存入设定集（📁 灵感随记）」且严禁修改正文、切换/删书自动取消生成；同步更新 `Day16WindowChecks.cs` 旧占位符断言。
8. **第八阶段（已完成 ✅）：AI 资料助手与剧情讨论**
   - 任务单：`docs\DSH-Task-20-AiLoreAndPlot.md`
   - 核心成果：
     - **结构化章节资料提取与审阅箱（`AiLoreExtractor` + `AiReviewWindow`）**：基于 `OllamaClient` JSON Schema 约束提取新角色、已有角色增量补充、新人物关系（分类/强度/备注）与新设定集条目（推荐文件夹路由），兼容轻量模型 `<think>`/代码块围栏剥离、畸形/半截 JSON 容错、长章按档位自动分片，以及章节范围批量梳理（含进度条、暂停/继续/取消）；
     - **非破坏性合并与多步回滚保护**：所有建议自动附带章节来源（`KbSource` / `MemoSource`，支持「跳回原文」与主窗「返回审阅箱」），支持逐条「采纳 / 编辑后采纳（`AiSuggestionEditDialog`）/ 忽略」、批量采纳与「撤销本次采纳」多步回滚；绝不静默覆盖作者手写阵营/简介/标签/便签，绝不修改章节正文（`Book.Entries`）；
     - **增强剧情讨论体验（`AiPanel`）**：新增 4 个小说创作讨论快捷预设（剧情推演、人设核对、伏笔构思、起名助手）与「归档至文件夹…」（`AiArchiveDialog`，支持归档至系统/自定义设定集文件夹并可选附带章节出处），严格按书隔离并在切书/删书时自动取消后台任务。
9. **第 8.5 阶段（已完成 ✅）：三国演义中、日双语全功能旗舰示范书**
   - 任务单：`docs\DSH-Task-20.5-ThreeKingdomsShowcase.md`
   - 核心成果：
     - **纯逻辑双语构建器（`BuiltInShowcaseBooks.cs`，零 WPF 依赖）**：内置独立固定 ID 的中文版《三国演义 · 群雄逐鹿》（明清公有领域罗贯中原著章回白话）与日文版『三国志演義 · 群雄割拠』（基于公有领域中文原著全新编译现代日语，100% 零版权隐患）；
     - **全模块饱满示范**：每书含 9 回充实经典名场面章回、22 位四大阵营核心人物及 36 条覆盖全部 4 类态度/3 档强度的有向关系（全部挂载精确 `KbSource` 原文出处）、3 层嵌套设定集文件夹与全部 7 类 `CodexTemplateKind` 结构模板（文字卡六色花笺、思维导图《隆中对》、蜀魏核心班底组织架构、江东孙氏族谱含 `LinkedCardId`、州牧地缘博弈图、184—208 大事时间线、官职神兵坐骑属性表），以及全铺绘三级像素地图（64×64 汉末十三州 → 48×48 荆襄九郡 → 32×32 赤壁水陆连环大营）与设定集双向跳转；
     - **便捷入口与工作区预置**：主窗「更多」菜单新增「导入内置示范书（三国演义 中/日版）」三语子菜单（防重复覆盖用户修改并自动定位，删后可随时重导）；`build-and-publish.cmd` 与 `NovelsoulChecks.exe --seed-shelf` 已将两本示范书非破坏性预置入 `Novelsoul-Workspace\Books`。
10. **第九阶段（已完成 ✅）：AI 创作技能（生图提示词 + AI 漫剧分镜脚本）**
    - 任务单：`docs\DSH-Task-21-AiVisualAndComicScript.md`
    - 核心成果：
      - **角色与场景生图提示词生成器（`AiImagePromptGenerator` + `AiImagePromptWindow`）**：支持从当前书选取任一角色（自动汇总姓名/别名/外貌/服饰与兵器扩展属性/性格/阵营）、三级地图地点标记（含面包屑层级与关联设定）、设定集地理卡片或当前选中正文场景片段（自动附带片段出场角色锚点），内置 6 款画风预设（国风古典/水墨仙侠/日系二次元/奇幻厚涂/电影写实/像素 RPG）与 6 款构图/比例预设（`2:3`/`3:4`/`1:1`/`16:9`/`9:16`），通过 Ollama JSON Schema 输出中文画面描述 + 英文正向提示词（适配 SD/ComfyUI/Midjourney `--ar`）+ 英文反向提示词 + 角色一致性锚点词；支持一键复制或一键存入当前书设定集按需创建的「📁 视觉与改编」自定义文件夹（保留角色/章节出处，失败原子回滚）；
      - **AI 漫剧分镜脚本工作台（`AiComicScriptGenerator` + `AiComicScriptWindow`）**：支持「当前/指定章节」与「正文选中片段」，超长文本按 `Light`/`Standard`/`Enhanced` 硬件档位自动分段生成并连续衔接镜号（实时进度条 + 随时取消），自动注入出场角色外貌锚点；通过 JSON Schema 输出 9 大分镜字段（镜号/景别/运镜与转场/画面视觉描述/角色与动作表情/台词/旁白与独白/音效与 BGM/建议时长），支持卡片/表格双视图人工微调、单镜一键生成生图提示词、整份脚本以 `CodexTemplateKind.StatTable` 结构化表格或排版文字卡存入「📁 视觉与改编」（保留 `MemoSource` 跳回原文与返回分镜工作台），并支持导出 `.txt` 与 UTF-8 BOM RFC-4180 `.csv`；
      - **入口整合与按书隔离**：右栏 `AiPanel` 新增「生图提示词」与「漫剧分镜」按钮、角色详情窗 `CharacterWindow` 新增「生成立绘提示词」快捷入口、主窗「更多」菜单与正文右键菜单新增对应入口；切书、删书与关窗立即取消后台生成并严格隔离，绝不修改章节正文。
11. **第十阶段（已完成 ✅）：AI 地图规划 + 问书（RAG）+ 一致性检查 & 3 项 UI 修复**
    - 任务单：`docs\DSH-Task-22-AiMapRagConsistency.md`
    - 核心成果：
      - **AI 地图规划与程序化地形生成器（`AiMapPlanner` + `ProceduralMapGenerator` + `AiMapPlanWindow`）**：基于 `OllamaClient` JSON Schema 生成空间规划（地形骨架风格/区域/河流/道路/地点标记），程序化生成合法 `NovelMap`（8 类像素地形、多八度噪声高度图、非港口标记陆地吸附、同书设定集 `MemoId` 自动关联），支持无损重随地形（Seed）与通过 `MapEditorWindow` 撤销栈应用或作为子地图下钻；
      - **本地「问书（RAG）」带原文出处（`BookRagIndex` + `AiAskBookWindow`）**：仅索引当前单书章节（精确 `StartOffset`/`Length`）、角色、设定集与三级地图标记；结合中文 Bigram BM25 词法检索与可选 Ollama `/api/embed` 向量检索（RRF 融合，向量按书缓存于 `RagCache\{bookId:N}.json`，嵌入不可用时自动平滑降级 BM25）；流式回答并支持点击证据卡一键跳转原文/角色/设定集/地图；
      - **全书/章节设定一致性检查（`AiConsistencyChecker` + `AiConsistencyWindow`）**：按硬件档位分段对照出场角色、关系与设定集排查矛盾，支持单章/范围/全书、暂停/继续/取消、严重度与类别筛选、原句偏移精准跳回、导出 `.txt` 与存入设定集，绝不修改正文；
      - **3 项 UI Bug 修复**：① `WriterWindow.ShowEntry` 切换未读新章时将编辑器滚动条与光标重置回顶部（保留已读章位置恢复且不干扰跳回原文高亮）；② `MemoPanel` 列表与编辑区之间新增水平 `GridSplitter` 支持自由拖拽调节大小；③ `CharacterGraphWindow` 与 `GraphSurface` 修复 `StretchToViewport` + 外层宿主统一裁切及标签边界自适应，解决关系图超出画板与裁切错位。
12. **第 10.5 阶段（已完成 ✅）：AI Skill 标准化接入与小模型稳定性增强**
    - 任务单：`docs\DSH-Task-22.5-AiSkillsAndStability.md`
    - 核心成果：
      - **6 份标准化 `SKILL.md` 与打包同步**：将 `comic-storyboard`、`image-prompt`、`lore-extract`、`consistency-check`、`map-planner`、`ask-book-rag` 收编至 `Skills\<skill-id>\SKILL.md` 并在 `build-and-publish.cmd` 中自动同步至 `App\Skills\`；落实英文生图词允许 `-` 与数字、阿拉伯数字统一、极简 JSON 骨架与问书非阻塞流式 + 结束后 `[1]..[K]` 引用核验；
      - **零依赖混合加载器（`AiSkillRegistry`）**：采用「C# 内置默认兜底 + 本地 `Skills\<id>\SKILL.md` 可选覆写」机制，缺失/空文件/损坏/跨 ID 自动静默回退；代码层锁死安全边界（温度钳位 `[0.0, 0.6]`、越权节忽略、JSON Schema 与审阅箱/单书隔离不可覆写）；
      - **小模型稳定性底座增强**：`OllamaClient.GenerateStructuredWithRetryAsync` 实现“校验失败 → 回喂精确报错与 `Validator Retry Hints` 纠正重试（上限可控 + 即时取消）”闭环，全面接入 6 大 AI 模块；强化 `AiContextBuilder` 关键词/别名触发与置顶预算截断，以及 `AiConsistencyChecker.BuildFactBaseline` 章节时序基线。
13. **第十一阶段（已完成 ✅ · v2.0 全部十一阶段收官）**：单书训练数据导出 / 自定义模型支持 + 免费公开发布前全量体检
    - 任务单：`docs\DSH-Task-23-DatasetExportAndReleaseAudit.md`
    - 核心成果：
      - **单书微调数据集导出器（`AiDatasetExporter.cs`，零 WPF 依赖）**：对齐 `LLaMA-Factory` 与 `Unsloth` 标准格式，支持导出 ShareGPT JSONL 与 Alpaca JSONL；系统提示词统一复用 `AiSkillRegistry`（`ask-book-rag`、`lore-extract`、`comic-storyboard`、`image-prompt`）；支持 5 类数据源开关（角色档案/人物关系/设定集条目/已归档漫剧分镜与生图提示词/章节-资料溯源），严格单书隔离、自动排除回收站/空条目、去除 Markdown 装饰符、绝不修改正文与原书 JSON、0 样本禁止写出空文件；支持生成规范 Ollama `Modelfile` 模板与 `ollama create <自定义名> -f Modelfile` 命令。
      - **导出预览与自定义模型引导 UI（`AiDatasetExportWindow.cs`）**：接入主窗口「更多」菜单与 `AiSettingsDialog`；提供格式单选、5 类数据源勾选、实时计数与前 5 条样本预览、`Modelfile` 模板生成、4 步离线微调指引、空书保护以及切书/删书/关窗自动清理。
      - **免费公开发布前全量体检**：核查 3 个 `.csproj` 零第三方 NuGet 依赖、MIT 许可、系统字体、原创像素资产、公有领域示范书、无大模型权重；新增 `BookStore.TryCheckWritable` 启动只读目录友好提示；收口 `build-and-publish.cmd`、`pack-portable.cmd`、`.github/workflows/release.yml`、`docs\PORTABLE-QUICKSTART.txt` 及中/英/日三语 `README`。

14. **第十二阶段（已完成 ✅ · v3.0）**：多 AI 接口开放与统一调度层（API + 本机 CLI）
    - 任务单：`docs\DSH-Task-24-MultiAiProviders.md`
    - 核心成果：
      - **零依赖密钥保护（`SecretProtector.cs`）**：直接 P/Invoke Win32 `crypt32.dll` DPAPI 加密本机 API Key，绝不写入书籍 `.json`；支持环境变量优先与回退（`OPENAI_API_KEY` / `DEEPSEEK_API_KEY` / `GEMINI_API_KEY`）。
      - **多提供方预设（`AiSettings.cs` v2 向后兼容 v1）**：支持 `Ollama`、`OpenAiCompatible`（OpenAI/Codex/LM Studio/vLLM）、`DeepSeek`、`GeminiApi`、`CodexCli`、`GeminiCli`；旧 v1 `ai-settings.json` 自动无损迁移为默认 Ollama Profile。
      - **统一适配器与路由（`AiProviders.cs` + `OllamaClient.cs`）**：OpenAI/DeepSeek SSE 流式与 `json_schema`→`json_object` 降级、Gemini `x-goog-api-key` 请求头鉴权（Key 不入 URL）、Codex CLI / Gemini CLI 隔离空临时目录 + `stdin` 传长文本 + 只读沙箱 + 取消立即终止进程树；全部 6 大 AI 技能与 `AiPanel` 无感复用并支持自定义大上下文预算；问书 RAG 在无 Embedding/CLI 预设下自动降级 BM25。
      - **UI 与三语（`AiSettingsDialog.cs` + `AiPanel.cs` + `Strings.Task24.cs`）**：新增多预设管理（点击「新增预设」弹出菜单指定全部 6 类提供方）、动态表单与标题/文案切换（非 Ollama 预设不再残留「本地 Ollama」提示）、修复环境变量下划线显示、CLI 探测、一次性云端/CLI 隐私确认，以及右栏顶部快捷切换预设下拉框。
15. **第十三阶段（已完成 ✅ · v3.0）**：长篇结构升级（卷 → 章两级目录与章纲节拍板）
    - 任务单：`docs\DSH-Task-25-VolumeAndOutline.md`
    - 核心成果：
      - **向后兼容数据模型（`Storage.cs` + `VolumeOutlineModel.cs`）**：新增可选字段 `Book.Volumes`、`Entry.VolumeId`、`Entry.Synopsis`、`Entry.Beats`（全部 `WhenWritingNull`，旧书零破坏）；实现分卷增/改/删（删卷保留章节归入未分卷）/上下移、章节归卷与跨卷拖拽重排、卷与全书非空白字数统计、节拍卡 CRUD。
      - **写作工作台 UI（`WriterWindow.cs` + `ChapterOutlinePanel.cs`）**：左栏新增「+ 卷」按钮、全书总字数显示与可折叠分组（`Expander` 记忆 + 右键菜单）；正文区新增「章纲」开关与 `GridSplitter` 分屏章纲/剧情节拍板（编辑梗概与节拍绝不修改 `Entry.Text`）；`AiContextBuilder` 在有章纲时自动附带「【本章章纲】」供讨论参考。
      - **TXT 分卷导入导出（`TxtBookImporter.cs` + `ManuscriptText.cs`）**：自动识别独立卷标题行与卷前缀建卷归卷；导出全书 TXT 保留 `=== 卷名 ===` 结构，无卷书保持原样。
16. **第十四阶段（已完成 ✅ · v3.0）**：沉浸写作增强（查找替换、快照与码字统计）
    - 任务单：`docs\DSH-Task-26-FindSnapshotStats.md`
    - 核心成果：
      - **当前章/全书查找与替换（`FindReplaceModel.cs` + `FindReplaceWindow.cs`）**：仅搜索/替换 `Kind == "章节"` 章节（绝不误改旧设定），支持区分大小写、正则表达式（`500ms` 超时防 ReDoS + 零宽跳过 + 捕获组预览）、单处替换与全书替换确认、单书校验 `UndoReplace` 撤销恢复；接入 `Ctrl+F`/`Ctrl+H`、工具栏与「更多」菜单。
      - **书架外章节历史快照与左右 Diff（`ChapterSnapshotStore.cs` + `ChapterSnapshotWindow.cs`）**：独立存于 `Snapshots\<bookId>\<entryId>\`（不污染 `Books` 目录与书籍 `.json`），支持自动去重与按章上限裁剪（保留全部手动快照）、损坏容错、`Save()` 后 ≥5 分钟自动快照、恢复前自动创建保护快照、以及 LCS 行级左右并排对比与“仅显示差异”。
      - **本地码字统计与专注计时（`WritingStatsModel.cs` + `WritingStatsWindow.cs`）**：统计数据独立存于 `writing-stats.json`（`BookStore.Load` 自动跳过），支持正向增量（删除不倒扣、切换/替换/回退重置基线防误计）、按书分账与目标进度条、连续码字天数、近 14 天柱状图、15/25/45/60 分钟专注计时器，以及主窗底栏实时进度与专注胶囊。
17. **第十五阶段（已完成 ✅ · v3.0 全部十五阶段收官）**：世界观深度联动（全局时间轴与角色演化）
    - 任务单：`docs\DSH-Task-27-TimelineAndEvolution.md`
    - 核心成果：
      - **向后兼容模型与纯逻辑引擎（`Storage.cs` + `TimelineEvolutionModel.cs` + `RelationGraph.cs`）**：`Book.Timeline` 可选扩展（`WhenWritingNull`，不改 `SchemaVersion`）；实现事件/角色状态演化/关系阶段演化 CRUD、排序与多条件筛选、1/2/3 级地图标记枚举、只读关系图进度投影（`RelationGraph.CreateCustom`，绝不改写 `book.Knowledge` 原始数据）及可选 AI 草案 JSON 容错解析。
      - **全局时间轴与三向闭环跳转（`TimelineWindow.cs` + `MapEditorWindow.cs` + `WriterWindow.cs`）**：支持纪年/角色/关键词筛选、事件详情与演化双 Tab 编辑，打通 **时间轴 ↔ 三级地图（自动下钻聚焦标记）↔ 原文（含「返回时间轴」按钮）** 三向闭环跳转。
      - **关系图剧情进度滑块（`CharacterGraphWindow.cs`）**：有时间轴数据时自动显示「剧情进度演进栏」（默认关闭以保持旧行为兼容），开启后拖动滑块或点击「关系图进度回放」实时演化角色阵营、阶段状态标签、退场标记与关系边（新增/覆写/断绝）；顺手补齐历史遗留缺失词条键 `K.GraphScope`。

*(完整规划与硬件三档规格详见 `docs\ROADMAP-v2.md` 与 `docs\ROADMAP-v3.md`)*

---

## 3. 当前基线状态

- 截至交接时，在 `src\` 下全量运行通过：
  - `NovelsoulChecks.exe`：**567 PASS，0 FAIL**（退出码 0，含新增 Task 27 核心校验 13 项）
  - `NovelsoulWindowChecks.exe`：**471 PASS，0 FAIL**（退出码 0，含新增 Task 27 窗口校验 12 项，无 CLR 断言）
  - v2.0 全部十一阶段与 v3.0 全部四阶段（`DSH-Task-24` ~ `DSH-Task-27`）已完成并通过验收，最新产物已发布至 `App\Novelsoul.exe`。

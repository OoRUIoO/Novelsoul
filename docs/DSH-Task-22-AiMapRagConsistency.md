# 书魂 · DSH 任务 22（第十阶段）：AI 地图规划 + 问书（RAG）+ 一致性检查

## 1. 开发背景与参考来源（依据 `AGENTS.md`）

- **参考项目、许可核对与差异适配**：
  1. **[Ollama](https://github.com/ollama/ollama)**（MIT 许可）及 [Embedding API（`/api/embed`）](https://github.com/ollama/ollama/blob/main/docs/api.md) / [Chat API（`/api/chat`）](https://github.com/ollama/ollama/blob/main/docs/api/openai-compatibility.mdx)
     - **借鉴设计**：沿用第七至九阶段落地的 `OllamaClient` 原生接口，新增 `POST /api/embed` 批量向量嵌入接口（支持 `model`、`input` 数组与 `truncate`）；结构化规划与一致性检查继续采用 `/api/chat` + `format` JSON Schema 约束与低温度（`<= 0.35`）；「问书」采用 `/api/chat` NDJSON 流式输出并支持即时 `CancellationToken` 取消。
     - **书魂差异适配**：延续零第三方 NuGet 依赖与离线 `HttpMessageHandler` 可测设计；当用户未安装嵌入模型（默认推荐 `nomic-embed-text`）或 `/api/embed` 不可用时，问书检索自动平滑降级为纯本地中文 Bigram + BM25 词法检索，确保零模型配置下也能精准查书。
  2. **[Tiled](https://github.com/mapeditor/tiled)**（GPLv2/BSD 许可，**仅参考图层与对象数据模型，零代码引入**）与 **[Azgaar's Fantasy Map Generator](https://github.com/Azgaar/Fantasy-Map-Generator)**（MIT 许可，**仅参考高度图、群系、水系、道路与聚落程序化生成思路，零代码引入**）
     - **借鉴设计**：将 AI 的空间意图（地形骨架风格、区域群系、河流、道路与地点标记）与确定性程序化地形生成器解耦，由 AI 负责高层语义规划、程序化引擎负责生成合法网格与像素图元，并支持无损切换随机种子（Seed）重随地形而不重复请求大模型。
     - **书魂差异适配**：严格映射到 `NovelMap` / `TerrainLayer`（32×32 ~ 512×512，支持 `TerrainPacking` RLE 压缩）与 `TileSet` 原生 8 类 `AssetKey`（`grass`/`water`/`sand`/`mud-road`/`rock`/`forest`/`building`/`snow`）及 11 类 `MapMarkerKind`，并自动按名称关联当前书设定集 `MemoId`；所有应用动作走 `MapEditorWindow` 撤销栈或子地图下钻，绝不绕过草稿与原子保存。
  3. **[novelWriter](https://github.com/saga-soft/novelWriter)**（GPLv3 许可，**仅参考交叉引用与溯源工作流，零代码引入**）
     - **借鉴设计**：问答证据与一致性矛盾报告均附带精确原文位置与设定引用，支持一键跳回章节正文并高亮选中原句，或打开对应角色卡/设定集/地图。
     - **书魂差异适配**：复用 `Book.Entries` / `Book.Knowledge` / `Book.Memos` / `Book.Map` 单源数据，不升级 `Book.SchemaVersion`（兼容 v1~v6 旧书）；向量缓存独立存放于书架同级 `RagCache\{bookId:N}.json`，绝不污染小说文件。
- **工程与权限红线**：
  - 维持 **零第三方 NuGet 依赖**（纯 .NET 10 + WPF 原生实现）；
  - **严禁直接修改、替换或覆盖作者章节正文（`Book.Entries`）**；
  - **不做 Markdown 语法渲染**：归档至设定集的报告与问答卡片使用无 Markdown 纯文本中文分节；
  - **严格按书隔离**：索引切块、向量缓存、问答会话、一致性检查与后台任务均绑定单一 `Book.Id`，切书/删书/关窗立即取消。

---

## 2. 模块一：AI 地图规划 + 程序化地形生成器（`AiMapPlanner` + `ProceduralMapGenerator` + `AiMapPlanWindow`）

1. **输入与上下文**：
   - 作者输入地图主题/地理需求，或一键从当前书设定集「📁 地理」、非角色地点卡及当前章节摘录汇总地理上下文（按 `Light`/`Standard`/`Enhanced` 档位严格控制字符预算）。
   - 支持选择地形骨架风格（`continent` 大陆 / `archipelago` 群岛 / `valley` 山谷 / `coastline` 海岸 / `inland_basin` 内陆盆地 / `city_district` 城郭街区）、画布尺寸（32 / 48 / 64 / 96）及随机种子。
2. **结构化规划 Schema（`AiMapPlanner.PlanJsonSchema`）**：
   - 输出 `world_style`、`seed`、`regions`（区域名称、地形键 `grass/water/sand/mud-road/rock/forest/building/snow`、归一化中心 `(x, y)` 与半径）、`rivers`（起点/途经/终点序列）、`roads`（连接点序列）与 `markers`（地名、图标类型 `MapMarkerKind`、归一化 `(x, y)`、说明）。
   - 自动剥离 `<think>` 与代码围栏，坐标归一化钳位至 `[0.06, 0.94]`，畸形字段容错降级。
3. **程序化地形生成器（`ProceduralMapGenerator`）**：
   - 基于确定性哈希多八度值噪声生成高度图与群系基底，叠绘规划区域、平滑插值雕刻河流（`water`）与道路（`mud-road`），放置地点标记（非港口标记若落在水域则自动就近吸附至陆地格），并自动匹配当前书同名称设定集条目 `MemoId`。
   - 保证产出始终通过 `TerrainRules.Problem == null` 与 `MapRules.Problem == null`。
4. **预览与非破坏性应用（`AiMapPlanWindow`）**：
   - 左侧编辑提示词/风格/尺寸/种子与勾选微调地点标记；支持「仅重随地形」（不重新调用 AI）；右侧复用 `MapSurface` 实时预览；支持「应用到当前地图（可撤销）」或「作为子地图新建」。

---

## 3. 模块二：本地「问书（RAG）」带原文出处（`BookRagIndex` + `AiAskBookWindow`）

1. **单书统一索引切块（`BookRagChunker`）**：
   - 仅索引当前打开的单本 `Book`：章节正文（按自然段切分，约 360 字/块、60 字重叠，记录精确 `StartOffset` 与 `Length`）、角色档案、未删除设定集条目与三级地图标记（含面包屑）。
2. **本地词法 + 可选向量混合检索（`BookRagRetriever`）**：
   - **本地 BM25 词法引擎**：支持中文二元组（Bigram）与英文/数字分词，零模型依赖即可精准命中中文人名、地名与原文段落。
   - **Ollama 向量检索 + RRF 融合**：当启用向量且配置了嵌入模型（默认 `nomic-embed-text`）时，调用 `OllamaClient.EmbedAsync` 并按 `ContentHash` 增量缓存至 `RagCache\{bookId:N}.json`；采用 Reciprocal Rank Fusion（RRF）融合向量余弦相似度与 BM25 排序；嵌入失败时自动平滑降级为纯 BM25 并提示原因。
3. **流式带引用问答（`AiAskBookService` + `AiAskBookWindow`）**：
   - 按硬件档位选取 Top-K（`Light: 4` / `Standard: 6` / `Enhanced: 10`）证据片段拼装系统提示词，流式回答并列出可点击的 `[1]..[K]` 引用证据卡；点击证据卡可一键跳转章节原文并选中片段、打开角色卡、打开设定集或打开地图；支持一键存入设定集「📁 灵感随记」。

---

## 4. 模块三：全书/章节设定一致性检查（`AiConsistencyChecker` + `AiConsistencyWindow`）

1. **检查范围与分片策略**：
   - 支持「当前章节」「指定章节范围」或「全书章节」，长章按硬件档位自动分段（`Light: 1400` / `Standard: 3200` / `Enhanced: 6500` 字），实时汇报进度并支持暂停/继续/取消。
   - 每段自动提取出场角色（姓名/别名）、相关人物关系与相关设定集条目作为已知设定基线。
2. **结构化矛盾输出与原文定位**：
   - 通过 `ConsistencyJsonSchema` 与低温（`<= 0.25`）输出矛盾类别（`CharacterTrait` / `RelationConflict` / `Timeline` / `Geography` / `WorldRule` / `Other`）、严重程度（`High` / `Medium` / `Low`）、矛盾说明、原句摘录 `ChapterQuote`、冲突依据与修改建议。
   - 根据 `ChapterQuote` 在章内定位精确 `StartOffset` / `Length` 供一键跳回原文核对，绝不修改章节正文。
3. **审核、筛选与归档（`AiConsistencyWindow`）**：
   - 支持按严重程度与类别筛选、标记「已处理 / 忽略（误报）」、跳转原文、导出纯文本 `.txt` 报告以及归档至设定集。

---

## 5. 同步修复的 3 项 UI 问题

1. **切换未读新章节视角停留在底部**：在 `WriterWindow.ShowEntry` 切换至无已存 `EntryViewState` 的章节时，同步将 `editor.CaretIndex` 与内部 `ScrollViewer.VerticalOffset` 重置为 `0`（并在 `DispatcherPriority.Loaded` 兜底），同时保留已阅读章节的阅读位置恢复。
2. **右栏设定集/便签编辑区过大且不可调节**：在 `MemoPanel` 列表与编辑区之间新增水平 `GridSplitter`（调整行高比例与 `MinHeight`），支持上下自由拖拽调节列表与编辑区大小。
3. **角色关系图超出画板与裁切错位**：修正 `CharacterGraphWindow` 中 `GraphSurface` 的对齐、透明背景与 `ClipToBounds = false`（由外层 `surfaceHost` 统一裁切并承接滚轮/尺寸事件），优化 `GraphSurface.Viewport()` 优先读取宿主尺寸并在 `Fit()` 中计入标签高度与水平裕量，确保全图居中适配不超出画板。

---

## 6. 验收测试清单

- `NovelsoulChecks`（`Task22CoreChecks`）：验证 `OllamaClient.EmbedAsync`、规划 JSON 解析、程序化地形生成与 `TerrainRules` 合法性、标记吸附与设定集关联、中文 Bigram BM25 与 RRF 混合检索、跨书严格隔离、一致性问题解析与偏移定位、三语词条完整性。
- `NovelsoulWindowChecks`（`Task22WindowChecks`）：验证 3 项 UI Bug 回归（切章回顶、`MemoPanel` 分隔条拖拽、`CharacterGraphWindow` 节点与标签不超出画板）以及 `AiMapPlanWindow`、`AiAskBookWindow`、`AiConsistencyWindow` 的离线 Mock 完整交互与生命周期清理。

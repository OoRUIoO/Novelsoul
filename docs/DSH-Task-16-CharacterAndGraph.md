# 书魂 · DSH 任务 16：角色与关系图打磨

## 1. 开发背景与参考来源（依据 `AGENTS.md`）

- **参考项目**：[miroiu/nodify](https://github.com/miroiu/nodify)（MIT 许可，零外部第三方依赖的 WPF 节点编辑器，重点参考 `Examples/Nodify.StateMachine` 有向连线图交互与编辑器手势模型）
- **可借鉴的设计**：
  - **节点与连线的直接交互**：参考 `Nodify.StateMachine` 将有向连线作为一等交互对象的设计，支持直接点击连线查看属性、双击或按 `Enter` 编辑关系、按 `Delete` 删除关系，以及从节点上下文快速发起新建连线，避免每次改动关系都必须切回角色详情弹窗；
  - **画布导航与布局稳定**：借鉴平移/缩放视口交互、节点拖拽固定及键盘可达性（`Enter`/`Space`/`Delete`）。
- **许可与依赖核对**：
  - `miroiu/nodify` 采用 MIT 许可证、纯 WPF 实现且无第三方传递依赖；
  - 但书魂当前已基于原生 WPF `GraphSurface`、`ForceLayout` 与 `DrawingVisual` 构建了零 NuGet 依赖的离线构建链路，且 `KnowledgeBaseWindow` 与 `GraphChecks` 已直接绑定 `GraphSurface` API；因此本阶段**不引入外部 NuGet 包**，保持零依赖，沿用并增强原生 WPF `GraphSurface` 与 `CharacterGraphWindow`。
- **需要适配的差异与约束**：
  - **业务数据仍在书籍知识库内按书隔离**：角色阵营、标签、关系分类/强度/备注直接保存于每本书的 `KnowledgeBase`（`KbCard` / `KbValue`），采用可空/默认省略（`WhenWritingNull` / `WhenWritingDefault`）保证旧书兼容与零多余空字段；`RoleFields.Base` 维持既有 5 项结构不变，`SchemaVersion` 维持 `1..6`；
  - **图谱布局状态与书籍文件解耦**：手动拖拽坐标、Pin 固定状态及缩放/平移偏移保存于书架旁 `workspace-state.json` 的 `BookViewState.Graph` 中，重启软件后自动恢复，且仅浏览或拖拽关系图绝不改写书籍 `.json` 字节。

---

## 2. 功能设计

### 2.1 角色分类与快速筛选（`KnowledgeBase.cs`、`CharacterModel.cs`、`CharacterPanel.cs`、`CharacterWindow.cs`）
- **数据模型**：
  - `KbCard` 新增可选 `Faction`（`string?`，`WhenWritingNull`）与 `Tags`（`List<string>?`，`WhenWritingNull`）；
  - `KnowledgeRules.StructuralProblem` 校验非空标签项；`CharacterModel.Signature` 与 `MergeCard` 纳入阵营与标签；
  - `CharacterModel` 提供 `GetFaction`/`SetFaction`、`ParseTags`/`SetTags`/`SetTagsFromText`（支持中英文逗号、顿号、分号、换行分隔，自动去 `#` 与大小写去重保序）、`AllFactions`/`AllTags`、`MatchesFilter`（支持姓名、别名、简介、阵营、标签联合检索与阵营/标签筛选）以及跨进程确定性 `FactionRgb` 配色。
- **角色列表（`CharacterPanel`）**：
  - 搜索栏匹配姓名、别名、简介、阵营、标签；
  - 当本书存在阵营或标签时在搜索栏下方展示紧凑筛选条（阵营下拉含带色圆点与“无阵营”、标签下拉与一键清除），无阵营无标签时自动折叠零占位；
  - 列表项内展示阵营小色点/色标胶囊及紧凑标签胶囊，保持 `CharacterList.ContextMenu` 2 项契约及 `760×520` 最小窗口可用性；切换书籍时清空筛选状态。
- **角色详情窗（`CharacterWindow`）**：
  - 编辑与阅读态支持阵营（可输入新阵营或下拉复用本书已有阵营）与多标签（文本输入 + 已有标签芯片快速切换/追加）。

### 2.2 人物关系丰富化（`KnowledgeBase.cs`、`CharacterModel.cs`、`CharacterWindow.cs`、`RelationGraph.cs`）
- **关系元数据**：
  - 新增 `RelationCategory`（`Neutral` 中立其他、`Friendly` 亲密友好、`Faction` 组织从属、`Hostile` 敌对冲突）与 `RelationStrength`（`Light` 浅、`Medium` 中、`Deep` 深）；
  - `KbValue` 新增可选 `RelationMeta`（`Dictionary<Guid, KbRelationMeta>?`，`WhenWritingNull`），按目标 `Guid` 挂载于对应引用字段值上；默认值（中立 + 中 + 空备注）自动省略不写盘；
  - `CharacterModel` 的 `AddRelation`、`SetRelation`、`RemoveRelation`、`Outgoing`/`Incoming` 与 `Signature` 完整读写、迁移与清理 `RelationMeta`，修改同条边的元数据不会误判为重复关系；
  - `CharacterRelation` 与 `GraphEdge` 同步携带 `Category`、`Strength`、`Note`。
- **界面表现**：
  - `RelationDialog` 升级支持可选起始角色、目标角色、关系名称与常用芯片、关系分类态度配色选择、关系强度（浅/中/深）与关系备注；保留 `RelationDialog.Override` 既有测试兼容并新增 `RichOverride`；
  - `CharacterWindow` 关系区展示分类色点、强度标签与关系备注。

### 2.3 人物关系图交互与实用性打磨（`GraphSurface.cs`、`GraphPngExporter.cs`、`CharacterGraphWindow.cs`、`WriterWindow.cs`）
- **图内直接增删改**：
  - 工具栏新增「添加关系」按钮，节点右键菜单新增「添加关系…」，无需切回角色详情窗即可创建关系；
  - 点击连线可在右侧详情面板直接查看关系分类、强度与备注，并一键「修改关系」或「删除关系」（带确认与保存失败回滚）；支持双击连线或 `Enter` 编辑、`Delete` 删除。
- **阵营着色与多维筛选**：
  - 节点存在阵营时按阵营确定性着色，无阵营节点显示中性灰蓝（若全书均无阵营则沿用分类配色）；连线按态度分类着色，按强度绘制虚线/细实线/粗实线；
  - 工具栏提供阵营、标签、关系分类多维筛选与清空筛选、紧凑图例及筛选空态提示。
- **持久化布局与固定（Pin）**：
  - `WorkspaceState.cs` 在 `BookViewState` 中新增 `GraphViewState`（`Zoom`、`PanX`、`PanY`、`Nodes` 坐标与 `Pinned`）；
  - 拖动节点自动 Pin，右键或详情区支持固定/解除固定（节点右上角显示 Pin 标记）；缩放、平移、拖动与重新布局结果持久化到 `workspace-state.json`，重启后自动恢复（新增角色仅对未定位节点增量布局，不打乱已固定坐标）；
  - `WriterWindow` 关闭子窗口与退出主窗口时保留已保存的图谱布局状态，不覆写。
- **高清 PNG 导出**：
  - 新增 `GraphPngExporter`，基于 `DrawingVisual` + `RenderTargetBitmap` + `PngBitmapEncoder` 离屏高清渲染（支持按当前筛选结果导出可见节点与连线、阵营图例、关系分类与强度线条样式及标题），原子写入目标 PNG 文件。

---

## 3. 验收标准

1. **核心测试（`Task16CoreChecks`）**：
   - 角色阵营与标签的解析去重、空值省略、旧书兼容、`RoleFields.Base` 维持 5 项、`StructuralProblem` 校验、`Signature` 与 `MergeCard`、多字段搜索与双书隔离；
   - 关系分类/强度/备注的默认省略与完整持久化、`AddRelation`/`SetRelation`（原地改元数据、改目标迁移、冲突回滚）/`RemoveRelation` 清理、`RelationGraph` 投影；
   - `WorkspaceStateStore` 图谱布局读写、非有限值/损坏文件回退、不覆写其他工作台状态、不触碰书籍 `.json`；
   - 简中/日/英三语新增键无缺失且占位符一致。
2. **窗口自动化测试（`Task16WindowChecks`）**：
   - `CharacterWindow` 编辑并保存阵营、标签、关系分类/强度/备注；
   - `CharacterPanel` 多维搜索、阵营/标签快捷筛选、跨书隔离、列表右键菜单维持 2 项、`760×520` 最小尺寸按钮可命中；
   - `CharacterGraphWindow` 按阵营着色、多维筛选与清空、图内直接添加/点击编辑/删除关系（含取消确认与锁文件回滚）、手动拖拽与 Pin 在清除内存缓存后重启恢复布局与视口且不修改书文件、`WriterWindow` 退出不覆写图谱布局、一键导出高清 PNG 并校验像素与文件头、三语热切换零缺键。
3. **全量回归与发布**：
   - `NovelsoulChecks` 与 `NovelsoulWindowChecks` 全量 **0 FAIL** 干净通过；
   - 更新 `NEXT_SESSION_HANDOFF.md` 并发布最新程序到 `App\`。

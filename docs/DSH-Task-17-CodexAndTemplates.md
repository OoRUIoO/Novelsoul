# 书魂 · DSH 任务 17（第五阶段）：设定集（原便签升级）与结构模板库

## 1. 开发背景与参考来源（依据 `AGENTS.md`）

- **产品目标**：将原有的右栏「便签」升级为更美观、可展开大页面的**「设定集（Codex）」**，采用「文件夹 → 设定条目 → 展开详情」层级组织，并内置**结构模板库**（思维导图、关系图、组织架构、时间线、等级/属性表、家族族谱等），让作者可以按需从模板库复制一份到指定文件夹中填写。
- **参考项目与技术决策**：
  1. **[Achilng/floral-notepaper](https://github.com/Achilng/floral-notepaper)**（花笺）：延续第二阶段已经验证的柔和纸色卡片、随呼随记（`Ctrl+Shift+M`）与可置顶磁贴浮窗体验，不做 Markdown 渲染与 `.md` 导入导出。
  2. **[miroiu/nodify](https://github.com/miroiu/nodify)**（MIT 许可，WPF 节点编辑器）：借鉴其节点拖放、缩放平移与键盘操作理念。经第四阶段与本轮核对，为保持**零外部 NuGet 依赖**（离线秒编、公开发布零第三方包风险），不引入外部 `Nodify` NuGet 包，继续采用原生 WPF 轻量画布组件实现树形图（思维导图/组织架构/家族族谱）、复用现有 `GraphSurface` 能力实现设定关系图，并用原生 WPF 控件实现时间线与等级/属性表。

---

## 2. 已拍板的核心规则（严禁偏离）

1. **角色与设定集数据合并（单源真相）**：
   - 角色数据继续保存在 `Book.Knowledge`（`KbCard` + `IsCharacter`），**不复制第二份数据**；
   - 在设定集的 **「📁 人物」系统文件夹** 中直接投影并操作同一份角色卡（可浏览、筛选、新建、打开角色详情窗与人物关系图）；
   - 右栏现有的 `CharacterPanel` 保留为快捷视图，两边修改实时同步。
2. **旧便签零损自动迁移**：
   - 原有 `Book.Memos` 中的全部便签自动归入 **「📁 灵感随记」系统文件夹**；
   - 原有 `Id`、纸色（`ColorKey`）、置顶（`Pinned`）、来源章节跳转（`Source`）及已删除回收站恢复能力 100% 保留。
3. **默认文件夹与后续题材扩展**：
   - 首版提供精简通用的默认文件夹集合（新书或首次打开设定集时自动呈现）：
     - `📁 人物`（系统只读映射文件夹，直连 `Book.Knowledge` 角色卡）
     - `📁 势力宗门`
     - `📁 世界设定`
     - `📁 地理`
     - `📁 灵感随记`（系统默认灵感文件夹，承载所有 `FolderId == null` 的便签与 `Ctrl+Shift+M` 随手记）
   - 允许作者自由新建子文件夹（支持多层嵌套）、改名、调整顺序、移动设定条目归属、删除空/自定义文件夹（系统文件夹「人物」「灵感随记」受保护不可删除）；
   - 数据接口为未来“按题材预设不同默认文件夹”预留扩展钩子，本阶段不强弹题材选择框。
4. **结构模板库（按需复制使用）**：
   - 所有结构化模板集中在**模板库弹窗/面板**中，作者按需挑选并复制一份到当前文件夹填写，不影响模板库本身。

---

## 3. 数据模型与向后兼容设计（纯 C#，无 WPF 依赖）

> 注意：`NovelsoulChecks.csproj` 为纯 `net10.0` 控制台工程，所有模型与校验规则必须放在不引用 `System.Windows.*` 的文件中（如新增 `CodexModel.cs` 并加入 `NovelsoulChecks.csproj` 的 `<Compile Include>`）。

### 3.1 文件夹模型（`CodexFolder`）
- 在 `Book`（`Storage.cs`）新增可选字段：
  ```csharp
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public List<CodexFolder>? CodexFolders { get; set; }
  ```
- `CodexFolder` 字段：`Id` (`Guid`)、`ParentId` (`Guid?`，`null` 为顶层)、`Name` (`string`)、`Order` (`int`)、`SystemKey` (`string?`，可选系统标识，如 `"ideas"`/`"factions"`/`"world"`/`"places"`，方便多语言与保护逻辑；作者自建文件夹为 `null`)。
- 校验规则（`CodexRules.StructuralProblem`）：`Id` 非空且不重复、`Name` 非空、`ParentId` 若非空必须指向已有文件夹且**严禁成环**（包括自环与多跳环）。

### 3.2 便签/设定条目扩展（`MemoModel.cs`）
- 在 `Memo` 类新增两个可选字段（`WhenWritingNull`，保证未用新功能的旧书 JSON 零变化）：
  ```csharp
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public Guid? FolderId { get; set; }

  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public CodexStructure? Structure { get; set; }
  ```
- 当 `FolderId == null` 时，自动归属「灵感随记」文件夹；删除自定义文件夹时，可选择将其下条目移回「灵感随记」（软保护，绝不静默丢数据）。
- `SchemaVersion` 兼容：所有新字段均为可空可选扩展，保持 `SchemaVersion = 6`（与既有 v1~v6 测试完全兼容，且旧书只读打开绝不改写）。

### 3.3 统一结构化模板数据（`CodexStructure`）
用清晰、自包含的 JSON 数据表示 7 类模板（`CodexTemplateKind`）：
1. **`Text`（文字卡，默认）**：`Structure == null`，使用现有 `Title + Text + ColorKey + Source`。
2. **`MindMap`（思维导图）**：中心主题节点 + 树形子节点列表（`CodexTreeNode`：`Id`, `ParentId`, `Label`, `Note`, `Collapsed`, `ColorKey`）。
3. **`OrgChart`（组织架构）**：自上而下层级树（复用 `CodexTreeNode`，附加可选 `RoleTitle` 如“宗主/大长老”）。
4. **`FamilyTree`（家族族谱）**：代际树形结构（复用 `CodexTreeNode`，附加可选 `RelationLabel` 如“长子/义女”与可选 `LinkedCardId` 关联本书角色）。
5. **`RelationDiagram`（设定关系图）**：自由节点与有向连线（`CodexDiagramNode`：`Id`, `Label`, `Group`, `X`, `Y`, `Note`；`CodexDiagramEdge`：`Id`, `SourceId`, `TargetId`, `Label`, `Category`, `Note`），用于势力博弈、门派恩怨、世界法则关联。
6. **`Timeline`（时间线）**：有序事件节点列表（`CodexTimelineEvent`：`Id`, `Era`/`TimeLabel`, `Title`, `Description`, `Order`）。
7. **`StatTable`（等级/属性表）**：自定义表头列（`List<string> Columns`）与可增删行（`List<List<string>> Rows`），适合境界体系、功法品阶、装备表。

- 内置 `CodexTemplateCatalog`（至少提供以上 7 类开箱即用的起手示例模板，带三语名称与一句话用途说明，点击即深拷贝生成独立 `Guid` 的新条目，互不干扰）。

---

## 4. UI 与交互设计

### 4.1 右栏快捷入口（`MemoPanel.cs` 演进）
- 页签名称由「便签」更名为**「设定集」**（三语同步更新：`设定集` / `設定集` / `Codex`，注意核对已有测试中依赖 `Memo.Tab` 的断言，确保使用 `L.T("Memo.Tab")` 的地方同步且无硬编码冲突）。
- 顶部增加醒目的**「展开大页面」按钮（`ExpandCodexButton`）**，点击打开或激活独立可最大化的 `CodexWindow`。
- 继续完整保留现有所有公共属性/测试字段名（`MemoList`, `MemoTitleBox`, `MemoBodyBox`, `MemoStatus`, `deleteButton`, `deletedButton`, `pinButton`, `retryButton`, `FloatButton` 等），确保既有 306 项窗口测试零回归。
- 右栏列表卡片可显示小巧的结构图标徽标（如导图/时间线/表格图标）和所属文件夹标签；对结构化设定点击「在设定集中编辑」直接定位并展开到 `CodexWindow`。

### 4.2 独立展开大页面（`CodexWindow.cs`）
- 独立窗口（默认 `1180 × 760`，最小 `840 × 560`，支持最大化），可与写作主窗并排或切屏查看，切换小说或删书时自动刷盘关闭，绝不串书。
- **三栏布局**（支持折叠左侧文件夹树、支持详览全屏展开）：
  1. **左栏：文件夹树**
     - 展示「全部设定」「📁 人物（角色计数）」、多层自定义/默认文件夹树、「已删除」回收站；
     - 支持新建子文件夹、重命名、删除自定义文件夹（条目安全回迁至「灵感随记」）。
  2. **中栏：卡片网格 / 列表视图**
     - 顶部工具条：搜索框（匹配标题、正文及结构节点文本）、纸色筛选圆点、类型筛选（全部/文字/导图/图表/表格）、**「+ 新建文字」**、**「+ 从模板库新建」**；
     - 卡片展示柔和纸色、结构类型徽标、置顶星标、修改时间与摘要，支持右键移动文件夹/弹出贴片/置顶/删除。
  3. **右栏：详情与结构化编辑器**
     - 顶部工具栏：标题编辑、所属文件夹切换下拉、纸色圆点、置顶、弹出贴片、来源章节跳转（复用第三阶段跳回原文能力）、全屏展开详情切换、删除；
     - 根据 `CodexTemplateKind` 自动加载对应编辑器：
       - **文字卡**：清爽大尺寸花笺正文区；
       - **思维导图 / 组织架构 / 家族族谱**：原生 WPF 可缩放平移树形画布（支持增删子节点、同级节点、折叠展开、双击改名、备注编辑、适应视图）；
       - **设定关系图**：原生 WPF 节点连线画布（支持添加/拖动节点、节点间连线、设置关系分类颜色与备注、缩放适应视图）；
       - **时间线**：横向/纵向直观时间轴卡片，支持插入、上下/左右调序、编辑时间标记与事件说明；
       - **等级/属性表**：支持增删列、修改列名、增删行与单元格直接编辑；
       - **「📁 人物」文件夹选中角色**：展示角色摘要、阵营/标签、关联关系与来源，提供一键「打开角色详情窗」和「打开角色关系图」。
     - 所有编辑防抖自动保存（`700ms`）并支持失焦/切换/关闭前自动刷盘，保存失败保留草稿并提示错误与重试。

---

## 5. 验收标准（`Task17CoreChecks` 与 `Task17WindowChecks`）

1. **核心逻辑检查（`Task17CoreChecks.cs`）**：
   - 默认文件夹初始化与保护（系统文件夹不可删，删除自定义文件夹时其下条目回迁至「灵感随记」）；
   - 多层嵌套文件夹增删改与防环校验（自环、A→B→A 环被 `StructuralProblem` 拒绝）；
   - 旧便签（`FolderId == null`, `Structure == null`）零损归属「灵感随记」，且默认 JSON 不多写空字段；
   - 7 类模板从 `CodexTemplateCatalog` 深拷贝实例化、编辑（增删树节点/关系边/时间线事件/表格行列）后保存重读 100% 还原；
   - 两本书之间文件夹、设定条目与结构化数据严格隔离。
2. **窗口自动化检查（`Task17WindowChecks.cs`）**：
   - 右栏「展开设定集」打开 `CodexWindow`，重复点击激活已有窗口不重复开窗；
   - 在 `CodexWindow`「📁 人物」文件夹中看到与 `CharacterPanel` 完全一致的角色列表，新建或修改后两边实时同步；
   - 从模板库复制创建思维导图、关系图、时间线、等级表并修改内容，保存后重开窗口内容完整保留；
   - 新建嵌套子文件夹、将便签移入子文件夹、删除子文件夹后便签安全回迁至「灵感随记」；
   - 切换小说或关闭主窗口时，`CodexWindow` 自动刷盘并关闭，不串书不丢草稿；
   - 最小支持尺寸（`840 × 560`）下各栏与主要按钮无裁切；简中/日/英三语切换无缺失键。
3. **回归与发布**：
   - 既有 `NovelsoulChecks`（350 项）与 `NovelsoulWindowChecks`（306 项）全部保持 0 FAIL；
   - 发布至 `App\` 且 `icacls` 权限干净（无 `Low Mandatory Level`）。

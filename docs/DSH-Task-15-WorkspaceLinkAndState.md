# 书魂 · DSH 任务 15：写作工作台联动与状态记忆

## 1. 开发背景与参考来源（依据 `AGENTS.md`）

- **参考项目**：[saga-soft/novelWriter](https://github.com/saga-soft/novelWriter)（主仓 `vkbo/novelWriter`，纯文本小说写作与世界观交叉引用工具）
- **可借鉴的设计**：
  - 项目会话状态记忆（参考 `nwProject.nwx` 中的 `lastHandle`、`cursorPos` 以及面板布局恢复）：记录上次打开的文档、光标与滚动位置以及面板状态，重启后无缝回到写作现场；
  - 文档与设定条目之间的反向引用追踪（参考 `BackReferences` / `DocViewer` 的来源展示、跳转到原文及返回机制）：打通正文写作与设定/笔记之间的跳转闭环。
- **需要适配的差异与刻意取舍**：
  - **纯文本手稿零污染**：书魂不采用 `@char` / `@tag` 等行内注释语法，正文始终保持干净的纯文本；正文选中文本存为灵感便签或关联角色时，改为在 `MemoSource` 与 `KbSource` 中保存结构化来源信息（`EntryId`、章节标题/类型、原文摘录 `Excerpt`/`Text`、字符起止偏移 `StartOffset` & `Length`），既支持精确回跳与前文修改后的模糊重定位，又不改动手稿内容；
  - **工作台状态与书籍数据解耦**：写作工作台的打开书籍、各书章节滚动位置/光标位置、左栏折叠、右栏展开/宽度/页签和正文字号单独保存在书架旁的 `workspace-state.json` 中，不污染书籍 `.json` 文件，也不触发 `SchemaVersion` 升级（保持 `<= 6`）；
  - **跨书严格隔离**：来源跳转、双向返回按钮及章节视图记忆严格按 `Book.Id` 隔离，切书/删书立即清理临时返回栈与失效状态，防止跨书串数据或重写只读旧书。

---

## 2. 功能设计

### 2.1 工作台状态存储（`WorkspaceState.cs` & `Storage.cs`）
- 新增独立状态模型：
  - `EntryViewState`：`VerticalOffset`（垂直滚动偏移）、`CaretIndex`（光标位置）；
  - `BookViewState`：`LastEntryId`、`Entries`（`Dictionary<Guid, EntryViewState>`）；
  - `WorkspaceState`：`Version = 1`、`LastBookId`、`NavCollapsed`、`ToolsCollapsed = true`、`ToolWidth = 240`、`RightSection = "Memo"`、`FontSize = 18`、`Books`（`Dictionary<Guid, BookViewState>`）。
- `WorkspaceStateStore.Load(path)`：文件缺失、JSON 损坏或版本号不合法时静默回退默认状态；对 `ToolWidth` 钳位至 `[150, 520]`、`RightSection` 校验 `"Memo" | "Character" | "Ai"`、`FontSize` 校验 `{14,16,18,20,22,24,28,32}`、`VerticalOffset >= 0`、`CaretIndex >= 0`。
- `WorkspaceStateStore.Save(path, state)`：通过 `.tmp` + `File.Move(..., overwrite: true)` 原子写入，失败清理临时文件且不影响主程序关闭。
- `BookStore.WorkspaceStatePath`：若 `Root` 目录名为 `"Books"`，置于其上级目录 `workspace-state.json`；否则置于 `Root\workspace-state.json`；`BookStore.Load` 忽略 `workspace-state.json`。

### 2.2 正文定位与来源模型扩展（`ManuscriptText.cs`、`MemoModel.cs`、`KnowledgeBase.cs`、`CharacterModel.cs`）
- `ManuscriptText.LocateExcerpt(body, excerpt, startOffset, length)`：
  1. 若 `startOffset >= 0 && length > 0 && startOffset + length <= body.Length` 且（`excerpt` 为空或该区间文本与 `excerpt` 相等），直接命中精确区间；
  2. 否则在 `body` 中搜索 `excerpt`（必要时尝试 `Trim()`）的所有出现位置，若有多个匹配且提供 `startOffset` 则选距离最近的一处；
  3. 若仍未命中且 `startOffset >= 0`，钳位到 `[0, body.Length]` 返回；否则返回 `(0, 0)`。
- `MemoSource` 与 `Memo.Source`（`[JsonIgnore(Condition = WhenWritingNull)]`）：旧便签无 `Source` 时不写额外字段；`MemoModel.New`、`MemoModel.List`、`MemoModel.BuildDefaultTitle`、`MemoModel.MemosForEntry`、`MemoModel.StructuralProblem` 完整支持并校验 `Source`。
- `KbSource` 扩展可选 `StartOffset`、`Length`（`WhenWritingNull`），`KnowledgeRules.StructuralProblem` 校验非空来源 `EntryId` 与非负偏移/长度；`CharacterModel.Signature`、`CharacterModel.AddSource`（去重）、`CharacterModel.SourcesForEntry` 支撑多来源记录与并发签名一致。

### 2.3 正文选中联动、来源展示与双向跳转
- **主窗口正文操作条与右键菜单（`WriterWindow.cs`）**：
  - 在标题与正文间新增紧凑一行操作条：左侧「存为灵感便签」（`Ctrl+Alt+M`）与「关联到角色」（`Ctrl+Alt+C`），仅当正文有非空白选中文本时可用；右侧「← 返回便签 / ← 返回角色」仅在由来源跳回正文时显示，切书/删书自动清除。
  - 为正文编辑器提供完整右键菜单（剪切、复制、粘贴、全选、存为灵感便签、关联到角色）。
- **关联角色弹窗（`LinkCharacterDialog.cs`）**：
  - 展示来源章节与摘录预览；提供搜索筛选已有角色（若摘录包含某角色名自动预选），也支持切换为「新建角色并关联」输入新姓名（短摘录自动预填）；保存失败时回滚内存 `KnowledgeBase` 克隆。
- **四端来源跳回正文**：
  - **便签面板（`MemoPanel.cs`）**：编辑器底部显示来源章节标签与「跳转原文」按钮；列表卡片带轻量来源标识 `📍`；最小窗口 `760×520` 长文本下 `deleteButton` 与 `floatButton` 仍完整可命中；
  - **便签磁贴浮窗（`MemoTileWindow.cs`）**：带来源的便签底部显示「跳转原文」；
  - **角色面板（`CharacterPanel.cs`）**：底部按选中角色是否存在来源动态显示「跳转来源」（单来源直接跳转，多来源弹出菜单选择，**不修改角色列表右键菜单现有 2 项契约**）；
  - **角色详情窗（`CharacterWindow.cs`）**：新增「正文来源」区块展示摘录与来源章节，支持「跳转原文」（未保存编辑草稿时阻止误跳并提示保存）及编辑模式下移除来源。

### 2.4 状态记忆与恢复（`WriterWindow.cs`）
- 启动时加载 `workspace-state.json`，恢复正文字号、左栏折叠、右栏展开状态/用户宽度/当前页签；恢复上次打开的书（缺失则回退第一本）与各书最后编辑的章节（缺失则回退第一章）。
- 切换章节前捕获当前章节 `ScrollViewer.VerticalOffset` 与 `editor.CaretIndex`；打开章节时待布局就绪后精确恢复滚动位置与光标，恢复完成前屏蔽初始 0 偏移噪音以免覆写记忆。
- 布局与滚动变更 500ms 防抖保存至 `workspace-state.json`，退出时在书籍保存后最后同步一次；只读打开并退出从不改写书籍 `.json` 文件。

---

## 3. 验收标准

1. **核心数据与逻辑（`Task15CoreChecks`）**：`MemoSource` 省略/持久化/非法校验、`MemoModel.BuildDefaultTitle`、`KbSource` 偏移/去重/签名/校验、`ManuscriptText.LocateExcerpt` 精确匹配/前文修改重定位/多匹配就近/越界回退、`WorkspaceStateStore` 原子读写/钳位/损坏回退、`BookStore.Load` 忽略 `workspace-state.json`、双书隔离。
2. **WPF 窗口联动与重启恢复（`Task15WindowChecks`）**：
   - 正文选中存为灵感便签 -> 切章 -> 从便签面板与磁贴浮窗跳回高亮 -> 点击返回便签；前文修改后仍准确定位；`760×520` 带来源长便签按钮可命中；
   - 正文选中关联已有角色 & 新建角色 -> 切章 -> 从角色面板与角色详情窗跳回高亮 -> 点击返回角色；切书后返回按钮自动消失；
   - 重启 `WriterWindow` 自动恢复书、章、长文本 `VerticalOffset` 与 `CaretIndex`、右栏状态/宽度/页签、左栏折叠与字号；删书或损坏状态文件优雅回退；打开/退出不篡改书籍 `.json` 字节；
   - 简中/日/英三语切换零缺键，全部新文案键占位符一致。
3. **回归与发布**：`NovelsoulChecks` 与 `NovelsoulWindowChecks` 全量 0 FAIL，产物发布到 `App\`。

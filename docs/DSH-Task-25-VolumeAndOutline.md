# 书魂 · DSH 任务 25（第十三阶段）：长篇结构升级（卷 → 章两级目录与章纲节拍板）

> 阶段定位：`docs/ROADMAP-v3.md` 第十三阶段任务单。在 100% 保持旧书向后兼容和零第三方 NuGet 依赖的前提下，为写作工作台引入 **「卷 → 章」两级目录**、**跨卷拖拽排序**、**分卷字数统计** 与 **每章章纲 / 剧情节拍板（与正文分屏对照）**，并同步适配 TXT 导入/导出。

---

## 1. 参考项目与许可核对（依据 `AGENTS.md`）

| 参考项目 | 许可证 | 采用范围（零代码引入） | 书魂差异适配 |
|---|---|---|---|
| [saga-soft/novelWriter](https://github.com/saga-soft/novelWriter) | GPL-3.0 | **仅参考工作流与结构思路**：卷/章两级分组组织、每章附带 Synopsis 梗概与剧情要点对照写作 | 纯 C# / WPF 原生自研实现，所有字段可选扩展于单书 JSON，旧书零破坏、无 Markdown 依赖 |

---

## 2. 数据模型与向后兼容设计（`Storage.cs` + `VolumeOutlineModel.cs`）

全部新增字段均标记 `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]`，只读打开旧书绝不改写：
- `ChapterBeat`：`Id` (`Guid`)、`Title` (`string`)、`Summary` (`string`)、`Done` (`bool`)
- `BookVolume`：`Id` (`Guid`)、`Title` (`string`)、`Collapsed` (`bool`)
- `Entry` 可选扩展：`VolumeId` (`Guid?`)、`Synopsis` (`string?`)、`Beats` (`List<ChapterBeat>?`)
- `Book` 可选扩展：`Volumes` (`List<BookVolume>?`) + `EnsureVolumes()`

纯逻辑规则集中于 `src\Novelsoul\VolumeOutlineModel.cs`（零 WPF 依赖，加入 `NovelsoulChecks.csproj`）：
- 分卷 CRUD：`CreateVolume`、`RenameVolume`、`DeleteVolume`（删卷**绝不删章**，自动归入未分卷）、`MoveVolume`
- 章节归卷与重排：`AssignChapterToVolume`、`ReorderChapter`（支持跨卷/同卷拖拽重排，保留非章节旧设定相对位置）
- 字数统计：`GetVolumeStats`、`GetBookWordCount`（非空白字符口径）
- 节拍卡 CRUD：`AddBeat`、`RemoveBeat`、`MoveBeat`、`ToggleBeatDone`、`HasOutlineContent`

---

## 3. TXT 导入与导出适配分卷

- `TxtBookImporter.cs`：`TxtChapterDraft` 新增可选 `VolumeTitle` 参数；新增 `StandaloneVolumeRx` 识别独立卷标题行及从卷前缀提取卷名；无卷标题的普通 TXT 绝不创建 `book.Volumes`。
- `ManuscriptText.cs`：新增 `FormatBook(Book book)` 重载（原 `FormatBook(IEnumerable<Entry>)` 保留不动）；有分卷时在卷首章前输出 `=== 卷名 ===`。

---

## 4. UI 交互升级

- **左栏卷 → 章两级目录（`WriterWindow.cs`）**：
  - 增加「+ 卷」按钮与全书总字数统计；
  - 有分卷时使用 `ListCollectionView` + `GroupStyle`（`Expander` 折叠记忆、卷名+章数+字数、右键菜单管理分卷）；无分卷时保持平铺兼容；
  - 章节右键「移至分卷…」与鼠标拖拽跨卷/同卷排序。
- **章纲 / 剧情节拍板分屏（`ChapterOutlinePanel.cs`）**：
  - 工具栏增加「章纲」开关按钮，展开后与正文 `GridSplitter` 分屏对照；
  - 本章梗概防抖保存 + 剧情节拍列表（勾选/标题/要点/上下移/删除/新增），绝不修改 `Entry.Text`。
- **AI 上下文参考（`AiContextBuilder.cs`）**：若当前章节含 `Synopsis`，在章节上下文中附带「【本章章纲】」摘要供讨论参考。
- **三语本地化**：`Strings.Task25.cs`（简中 / 日语 / 英语）。

---

## 5. 验收测试清单

- **`Task25CoreChecks`**：分卷 CRUD（删卷保章）、上下移、归卷、跨卷重排、字数统计、章纲与节拍往返持久化、旧书零破坏、TXT 分卷导入与导出。
- **`Task25WindowChecks`**：`WriterWindow` 新建/重命名/删除分卷与章节归卷、展开「章纲」分屏编辑梗概与节拍（确认正文零修改）、三语切换零缺失键与 `760×520` 布局检查。

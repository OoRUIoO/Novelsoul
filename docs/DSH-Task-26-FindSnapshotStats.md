# 书魂 · DSH 任务 26（第十四阶段）：沉浸写作增强（查找替换、快照与码字统计）

> 阶段定位：`docs/ROADMAP-v3.md` 第十四阶段任务单。在 100% 保持旧书向后兼容和零第三方 NuGet 依赖的前提下，为写作工作台引入 **当前章/全书查找替换（可预览与撤销）**、**书架外独立目录的章节历史快照与左右 Diff 一键回退**、以及 **本地每日码字统计、字数目标进度条与专注计时**。

---

## 1. 参考项目与许可核对（依据 `AGENTS.md`）

| 参考项目 | 许可证 | 采用范围（零代码引入） | 书魂差异适配 |
|---|---|---|---|
| [saga-soft/novelWriter](https://github.com/saga-soft/novelWriter) | GPL-3.0 | **仅参考工作流与结构思路**：章节级查找替换、独立保存与统计视角 | 纯 C# / WPF 原生自研实现，零第三方依赖；快照与统计均独立存于书架目录之外，绝不修改 `Book.SchemaVersion` 或污染书籍 `.json` |
| 行级 Diff 算法 | — | 经典 LCS / 前后缀裁剪 + 窗口回退纯 C# 自研 | 合并相邻删增为 `Modified` 行，提供左右并排对照与“仅显示差异”筛选 |

---

## 2. 数据隔离与存储布局设计（`Storage.cs`）

- **`BookStore.SnapshotsRoot`**：`<parent>\Snapshots`（与 `TrashRoot`、`MapTemplateRoot` 同级，延迟创建，绝不在 `Books` 书架目录内）。
  - 单章快照路径：`<SnapshotsRoot>\<bookId:N>\<entryId:N>\<yyyyMMdd-HHmmss-fff>-<guid:N>.json`
- **`BookStore.WritingStatsPath`**：`isBooksFolder ? <parent>\writing-stats.json : <Root>\writing-stats.json`（与 `WorkspaceStatePath`、`AiSettingsPath` 同规则，原子写入）。
- **`BookStore.Load` 防误读**：在跳过列表中加入 `writing-stats.json`，确保非 `Books` 目录结构下不会被误判为损坏书籍。
- **向后兼容**：不增加任何 `Book`/`Entry` 持久化字段，不改动 `Book.SchemaVersion`。

---

## 3. 核心模块设计（零 WPF 依赖）

1. **`FindReplaceModel.cs`**：
   - `FindReplaceOptions`、`FindMatch`、`ReplacePreviewItem`、`ReplaceUndoBatch` 与 `FindReplaceEngine`。
   - 仅搜索 `Kind == "章节"` 的条目，绝不误改旧设定；支持区分大小写、正则表达式（`RegexOptions.Multiline`，超时 `500ms` 防 ReDoS，语法错返回可读错误）、零宽匹配跳过防死循环。
   - 支持预览替换（只读）、单处替换（偏移与文本防漂移校验，正则支持 `$1` 捕获组）、全部替换（先备份原文生成 `ReplaceUndoBatch`）、单书校验 `UndoReplace`。
2. **`ChapterSnapshotStore.cs`**：
   - `ChapterSnapshot` 与 `ChapterSnapshotStore`：原子写入、自动快照内容去重、自动快照按章上限裁剪（默认 30 条，绝不删除手动快照）、损坏 JSON 静默跳过、路径越界检查。
   - `RestoreSnapshot` 在回退前自动为当前章节内容创建一条保护快照（`isAuto: true`），再恢复目标快照正文（可选恢复标题）。
   - `LineDiffEngine.Compare`：统一换行符、剥离公共前后缀、核心区域 `≤ 1500×1500` 走精确 LCS，超长回退窗口匹配防 OOM；输出 `DiffRow` 列表与 `DiffSummary`（新增/删除/修改/未变行数与字数差）。
3. **`WritingStatsModel.cs`**：
   - `DailyWritingRecord`、`WritingStatsData`、`WritingStatsSummary` 与 `WritingStatsStore`：原子读写、`Normalize` 钳位、正向增量累加与删除不倒扣、按书分账、连续码字天数统计、近 N 天补零序列。
   - `FocusTimerMode`、`FocusTimerStatus` 与 `FocusTimerState`：支持倒计时/正计时启动、暂停、继续、完成、重置、本次专注已码字数与 `mm:ss` 格式化。
4. **`Strings.Task26.cs`**：简中 / 日语 / 英语三语完整词条。

---

## 4. WPF 界面与主窗集成

- **`FindReplaceWindow.cs`**：非模态查找与替换窗，支持范围切换、预览列表双击跳转并高亮、上一个/下一个、替换当前、全部替换（多章替换确认）、撤销上次替换。
- **`ChapterSnapshotWindow.cs`**：非模态章节快照窗，支持备注与手动创建快照、快照列表与删除、左右并排 Diff（支持“仅显示差异”）、一键恢复快照正文。
- **`WritingStatsWindow.cs`**：非模态码字统计与专注计时窗，展示今日进度、连续天数、本书目标进度条、目标配置、15/25/45/60 分钟专注预设与计时控制、近 14 天码字柱状图。
- **`WriterWindow.cs` 集成**：
  - 「更多」菜单新增：查找与替换（`Ctrl+F`）、章节历史快照（`Ctrl+Shift+S`）、码字统计与专注。
  - 工具栏新增紧凑「查找」与「快照」按钮；章节右键菜单新增「历史快照…」。
  - `PreviewKeyDown` 新增：`Ctrl+F`（带入选中文本聚焦查找）、`Ctrl+H`（聚焦替换）、`Ctrl+Shift+S`（打开当前章快照）。
  - 底栏状态栏新增紧凑「今日 X/Y 字」进度胶囊与专注计时胶囊（点击打开 `WritingStatsWindow`）。
  - 仅在 `Changed()` 中统计 `Kind == "章节"` 的手动增量；切换章节、查找替换、撤销替换、快照回退均重置 `lastTrackedChapterWords` 基线，防止误计。
  - 自动快照：`Save()` 成功后距该章上次自动快照 ≥ 5 分钟时安全写入一条去重自动快照。
  - 切书/删书/关窗时关闭 `findReplaceWindow`、`snapshotWindow`，切书刷新 `writingStatsWindow`、关窗关闭并落盘统计与停止计时器。

---

## 5. 验收测试清单

- **`Task26CoreChecks`**：查找替换（当前章/全书/大小写/正则/非法正则/零宽安全/单处/全书跳过旧设定/撤销/跨书拒绝）、章节快照与 Diff（书架外存储/自动去重与裁剪保手动/损坏容错/回退前保护快照/LCS 行级 Diff）、码字统计与专注计时（原子往返/`BookStore.Load` 跳过/不倒扣/按书分账/连续天数/近 N 天/计时状态机）、三语占位符一致性。
- **`Task26WindowChecks`**：`WriterWindow` 查找替换预览/全书替换/撤销同步编辑器、快照创建/Diff/一键回退与自动保护快照且书架目录零快照文件、编辑触发底栏增量更新/修改目标/专注计时器启动暂停、三语热切换零缺失键与 `760×520` 最小窗口布局检查。

## 6. 验收结果

- 编译：`Novelsoul`、`NovelsoulChecks`、`NovelsoulWindowChecks` Release 构建均为 **0 警告、0 错误**。
- `NovelsoulChecks.exe`：**554 PASS，0 FAIL**（退出码 0，含新增 Task 26 核心校验 28 项）。
- `NovelsoulWindowChecks.exe`：**461 PASS，0 FAIL**（退出码 0，含新增 Task 26 窗口校验 14 项）。

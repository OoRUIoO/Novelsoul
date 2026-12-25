# 书魂 · DSH 任务 27（第十五阶段）：世界观深度联动（全局时间轴与角色演化）

> 阶段定位：`docs/ROADMAP-v3.md` 第十五阶段（v3.0 收官阶段）任务单。在 100% 保持旧书向后兼容和零第三方 NuGet 依赖的前提下，实现 **全书级可交互剧情时间轴**、**角色状态与人物关系按剧情进度演化（关系图进度滑块回放）**，以及 **时间轴 ↔ 三级地图 ↔ 原文** 三向闭环跳转。

---

## 1. 参考项目与许可核对（依据 `AGENTS.md`）

| 参考项目 | 许可证 | 采用范围（零代码引入） | 书魂差异适配 |
|---|---|---|---|
| [saga-soft/novelWriter](https://github.com/saga-soft/novelWriter) | GPL-3.0 | 仅参考章/卷与时间线交叉引用的工作流 | 纯 C# / WPF 自研实现，`Book.Timeline` 可选扩展、零 Schema 破坏 |
| [mapeditor/tiled](https://github.com/mapeditor/tiled) | BSD-2 / GPL | 仅参考对象 ID 关联思想 | 通过 `MapId` + `MarkerId` 稳定连接三级像素地图任意层级的地点标记 |
| [miroiu/nodify](https://github.com/miroiu/nodify) | MIT | 仅参考状态投影交互 | 复用书魂既有 `RelationGraph` + `GraphSurface` 实时投影进度快照，零新增依赖 |

---

## 2. 数据模型与向后兼容设计（`Storage.cs` + `TimelineEvolutionModel.cs`）

`Book.Timeline` 标记 `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]`，不改动 `Book.SchemaVersion`，旧书只读零改写：
- `TimelineEvent`：`Id`、`Order`、`Era`、`DateLabel`、`Title`、`Summary`、`VolumeId`、`ChapterId`、`ChapterExcerpt`、`MapId`、`MarkerId`、`CharacterIds`、`ColorKey`
- `CharacterStateChange`：`Id`、`CharacterId`、`TimelineEventId`、`ChapterId`、`VolumeId`、`StageLabel`、`FactionOverride`、`StatusSummary`、`IsDeceased`
- `RelationStageChange`：`Id`、`SourceCharacterId`、`TargetCharacterId`、`TimelineEventId`、`ChapterId`、`VolumeId`、`Label`、`Category`、`Strength`、`Note`、`Ended`
- `WorldTimeline`：`Events`、`CharacterEvolutions`、`RelationEvolutions`

纯逻辑服务 `TimelineEvolutionModel`（零 WPF 依赖，接入 `NovelsoulChecks.csproj`）：
- 事件 CRUD、排序、多条件筛选（纪年/角色/地点/关键词）、按标记反查、按章节反查；
- 演化 CRUD（角色状态变化、关系阶段变化/断绝）；
- `EnumerateMapLocations` 遍历 1/2/3 级所有地图标记并生成层级路径；
- `BuildProgressSteps` 与 `BuildGraphAtStep` 生成只读演化关系图快照（通过 `RelationGraph.CreateCustom`），绝不修改 `book.Knowledge` 原始数据；
- `ParseAiTimelineDrafts` 兼容剥离 `<think>` 与代码围栏，解析可选 AI 草案。

---

## 3. UI 与三向闭环联动

- **`TimelineWindow.cs`**：非模态全局时间轴工作台（纪年/角色/关键词筛选、时间轴排序列表、Tab 1「事件详情与跳转」、Tab 2「角色与关系演化」）。
- **`CharacterGraphWindow.cs`**：新增紧凑「剧情进度演进栏」（有时间轴/演化记录时自动显示，默认关闭预览模式以保持旧行为兼容），支持进度滑块/前后步进实时演化节点阵营、阶段状态标签、退场标记与关系边（新增/覆写/断绝）。
- **`MapEditorWindow.cs`**：新增可选回调 `openTimelineForMarker`，属性栏显示「关联时间轴」按钮与事件数，点击跳转打开时间轴并按该标记筛选。
- **`WriterWindow.cs`**：工具栏与「更多」菜单新增「时间轴」入口；`JumpReturnKind` 新增 `Timeline`，实现 **时间轴 ↔ 三级地图 ↔ 原文** 三向跳转；切书/删书/关窗安全清理。

---

## 4. 验收测试清单

- **`Task27CoreChecks`**：旧书零改写往返、事件/演化 CRUD 与排序筛选、三级地图标记枚举、关系图进度投影（阵营/状态/退场/新增关系/覆写/断绝且不改原始 `Knowledge`）、AI JSON 容错解析、三语占位符一致性。
- **`Task27WindowChecks`**：创建事件与演化并持久化（正文零修改）、时间轴 ↔ 原文 ↔ 三级地图三向跳转、`CharacterGraphWindow` 进度滑块实时演化与退出恢复、三语热切换零缺失键与 `760×520` 最小布局。

## 5. 验收结果

- 编译：`Novelsoul`、`NovelsoulChecks`、`NovelsoulWindowChecks` Release 构建均为 **0 警告、0 错误**。
- `NovelsoulChecks.exe`：**567 PASS，0 FAIL**（退出码 0，含新增 Task 27 核心校验 13 项）。
- `NovelsoulWindowChecks.exe`：**471 PASS，0 FAIL**（退出码 0，含新增 Task 27 窗口校验 12 项；顺手修复历史遗留缺失键 `K.GraphScope`；本次无头会话跳过 2 项系统剪贴板访问检查）。

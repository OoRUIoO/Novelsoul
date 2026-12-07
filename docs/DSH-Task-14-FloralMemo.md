# 书魂 · DSH 任务 14：花笺风格纯灵感 Memo（纸色卡片、快捷灵感窗、磁贴浮窗）

## 1. 开发背景与参考来源（依据 `AGENTS.md`）

- **参考项目**：[Achilng/floral-notepaper](https://github.com/Achilng/floral-notepaper)（花笺，基于 Tauri 2 + React 的轻量桌面便签工具）
- **可借鉴的设计**：
  - 轻量化卡片列表与柔和纸笺底色，减少厚重表单感；
  - 随呼随记的快捷灵感窗（Quick Note），写作中途不离开主窗口即可记下瞬间灵感；
  - 独立磁贴浮窗（Pin/Tile Mode），可将关键细纲或伏笔卡片弹出并置顶贴在屏幕旁对照写作。
- **需要适配的差异与刻意取舍**：
  - **不做 Markdown 功能**：用户明确定位 Memo 仅用于存储小说灵感，因此**不加入 Markdown 语法编辑、预览分栏及 `.md` 文件导入导出**；
  - **技术栈与存储隔离**：完全使用原生 C# / .NET 10 / WPF 实现（零第三方 NuGet 依赖），所有便签继续按书存储在 `Book.Memos` 中，并保持与旧版 `SchemaVersion = 6` 及旧文字设定的双向兼容；
  - 切换小说或关闭主窗口前自动刷盘并关闭对应贴片浮窗，杜绝跨书串数据或草稿丢失。

---

## 2. 功能设计

### 2.1 数据模型（`MemoModel.cs`）
- 新增 `MemoColorStyle` 与 `MemoColors`（6 款花笺纸色）：
  - `paper`（素笺，默认，序列化时 `ColorKey` 保持 `null`）：`#FFFDF8` / `#E5E2D8` / `#98A99A`
  - `sakura`（樱粉）：`#FDF2F4` / `#ECCFD6` / `#D98C9B`
  - `apricot`（杏黄）：`#FEF9E7` / `#EEDFA8` / `#D6A942`
  - `sage`（青竹）：`#EFF7F1` / `#C8DFCE` / `#6E9F7C`
  - `mist`（雾蓝）：`#EEF5FB` / `#C6DCEF` / `#6798C7`
  - `lavender`（丁香）：`#F5F1FA` / `#D9CDE8` / `#967BC2`
- `Memo` 新增 `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ColorKey { get; set; }`；
- `MemoModel` 新增 `SetColor`、`New(..., colorKey)`、`List(..., colorFilter)`，并在 `StructuralProblem` 中校验 `ColorKey` 合法性。

### 2.2 独立浮窗与快捷捕获（`MemoTileWindow.cs`）
- **`MemoTileWindow`（花笺磁贴模式）**：无系统厚边框（`WindowChrome` + `WindowStyle.None`，不使用 `AllowsTransparency`），默认 `Topmost = true`，显示书名小标签、6 色纸色切换圆点、置顶开关、关闭按钮、标题与自适应正文框，`700ms` 防抖自动保存并实时通知主面板同步。
- **`QuickMemoDialog`（随呼随记灵感窗）**：由 `Ctrl+Shift+M` 或右栏快捷按钮呼出，带 6 色切换、标题与默认聚焦的多行正文框，`Ctrl+Enter` 保存并还焦点于正文编辑器，`Esc` 关闭；空白输入不创建空便签。

### 2.3 右栏花笺面板与主窗口联动（`MemoPanel.cs`、`WriterWindow.cs`）
- 顶部显示便签数量角标、新建、快捷灵感入口、已删除切换；
- 搜索栏下方提供紧凑的一行纸色筛选圆点条（回收站模式下自动折叠）；
- 卡片化便签列表：圆角纸色卡片 + 左侧 3px 色条 + 置顶星标 + 时间戳 + 最多两行摘要；双击卡片直接弹出独立贴片；右键菜单提供「弹出贴片 / 置顶 / 删除或恢复」；
- 底部编辑器随选中便签纸色实时变色，长文本只在正文框内滚动，最小窗口（`760×520`）下按钮始终可见可点；
- 主窗口在切书、删书和退出时自动刷盘并关闭打开的磁贴浮窗。

---

## 3. 验收标准

1. **存储与兼容（`Task14CoreChecks`）**：默认素笺不写多余 `ColorKey`；6 色纸色保存重读一致；非法 `ColorKey` 被拒绝；旧文字设定 `SetColor` 返回 `false`；颜色筛选与搜索组合准确；双书严格隔离。
2. **界面与生命周期（`Task14WindowChecks`）**：右栏换色即时更新列表和文件；纸色筛选正常；最小窗口（`760×520`）长文本时 `deleteButton` 与 `floatButton` 均可命中；贴片浮窗重复打开只激活、编辑双向同步、主窗删便签自动关贴片、切书自动刷盘关旧贴片；快捷灵感窗创建成功且拦截空白提交；简中/日/英三语完整无缺键。
3. **回归与发布**：现有 `NovelsoulChecks` 与 `NovelsoulWindowChecks` 全量 0 FAIL，产物发布到 `App\` 且权限正常。

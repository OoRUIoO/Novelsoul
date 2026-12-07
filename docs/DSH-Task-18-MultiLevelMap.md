# 书魂 · DSH 任务 18（第六阶段）：三级地图与大地图优化

## 1. 开发背景与参考来源（依据 `AGENTS.md`）

- **参考项目**：[Tiled](https://github.com/mapeditor/tiled)（多地图 World 组织、地形层与对象层分离、分块渲染与大地图视口裁剪理念）。
- **需要适配的差异**：
  - 书魂的地图按书完整保存于 `Book.Map` 中（跨书严格隔离，支持整书备份/恢复与回收站），不拆成外部散落文件；
  - 严格限定**最多三级地图结构**：
    - **一级（Depth = 1）**：世界 / 大陆图（兼容所有既有单层地图，旧地图自动视为一级）；
    - **二级（Depth = 2）**：地区图（例如“北境”“东海群岛”，由一级地图上的地点标记下钻进入）；
    - **三级（Depth = 3）**：城市 / 宗门 / 秘境 / 遗迹细节图（由二级地图上的地点标记下钻进入；**三级地图不再允许继续下钻**）；
  - 与第五阶段刚完成的**「设定集（Codex）」**双向打通：地图标记除继续兼容旧 `CardId` 外，可直接关联设定集条目 `MemoId`，支持从地图跳转设定集、也支持从设定集反向定位到对应层级的地图标记。

---

## 2. 数据模型与校验设计（纯 C#，无 WPF 依赖）

> 注意：`MapModel.cs` 与 `TerrainModel.cs` 均被纯 `net10.0` 的 `NovelsoulChecks.csproj` 直接编译，**严禁引入 `System.Windows.*` 类型**。

### 2.1 三级地图模型（`MapModel.cs`）
1. **扩展 `MapMarkerKind`**（追加在枚举末尾，不改变既有枚举项）：
   - 新增：`Region`（地区）、`Sect`（宗门）、`SecretRealm`（秘境）、`Ruins`（遗迹）；
   - 在 `MapIcons`、`TileSet` / `MapAssets` 与三语字符串表 `Strings.Map.cs` 中补齐原创 16×16 像素图标和简中/日/英名称。
2. **扩展 `MapMarker`**（新增可选字段，未设置时不写入 JSON，保持旧书字节级兼容）：
   ```csharp
   /// <summary>Optional child sub-map ID. Only depth-1 and depth-2 markers may own a child map.</summary>
   [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
   public Guid? ChildMapId { get; set; }

   /// <summary>Optional same-book codex entry (Memo) ID linked to this place.</summary>
   [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
   public Guid? MemoId { get; set; }
   ```
   - 同步更新 `MapMarker.Clone()` 复制 `ChildMapId` 与 `MemoId`。
3. **新增 `SubMapEntry` 并扩展 `NovelMap`**：
   ```csharp
   public sealed class SubMapEntry
   {
       [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
       [JsonRequired] public Guid ParentMapId { get; set; }
       [JsonRequired] public Guid ParentMarkerId { get; set; }
       [JsonRequired] public string Name { get; set; } = "";
       [JsonRequired] public int Depth { get; set; } = 2; // 仅允许 2 或 3
       [JsonRequired] public NovelMap Map { get; set; } = new();
       public SubMapEntry Clone() => ...;
   }
   ```
   - 在根 `NovelMap` 中新增：
     ```csharp
     [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
     public List<SubMapEntry>? SubMaps { get; set; }
     ```
   - 子地图内部的 `SubMapEntry.Map.SubMaps` 始终为 `null`（所有子地图扁平挂载在根 `Book.Map.SubMaps` 下，通过 `ParentMapId` / `ParentMarkerId` 建立父子关系，查找、克隆、防环校验和级联清理都非常清晰）。
   - 提供纯逻辑辅助方法（如 `FindSubMap(Guid id)`、`FindChildOf(Guid parentMapId, Guid markerId)`、`GetBreadcrumbPath(Guid mapId)`、`RemoveSubTree(Guid subMapId)`——删除二级子地图或其父标记时，自动级联清理其下的所有三级子地图！）。
4. **严格结构与引用校验（`MapRules`）**：
   - `Depth` 仅允许 `2` 或 `3`；`Depth == 3` 的子地图内任何标记**严禁携带 `ChildMapId`**；
   - `SubMaps` 内 `Id` 不得为空或重复；每个 `SubMapEntry` 的 `(ParentMapId, ParentMarkerId)` 必须能找到对应的父图和父标记，且该父标记的 `ChildMapId == entry.Id`；禁止形成父子环或孤儿项；
   - `ValidationProblem(Book)` 递归校验根地图及所有子地图上的 `CardId`（必须存在于 `Book.Knowledge`）与 `MemoId`（必须存在于 `Book.Memos` 且未永久删除；软删除时需提示或允许解绑）；
   - 同步更新 `CardDeleteBlock`（递归检查所有层级地图），并补充设定集删除时的地图引用提示/清理策略（不留下悬空 `MemoId`）。

---

## 3. 大地图支持与性能优化（`TerrainModel.cs`、`MapSurface.cs`）

1. **尺寸上限提升**：
   - 将 `TerrainLayer.MaxSize` 从 `256` 提升至 **`512`**，`TerrainLayer.MaxCells` 从 `65536` 提升至 **`262144`**（注意同步核对既有 `Task13CoreChecks` 中测试超限宽度的用例，如原本用 `width = 300` 测试超限，需相应调整为 `width = 600` 或按 `TerrainLayer.MaxSize + 1` 动态断言！）；
   - 在地图尺寸调整弹窗中增加预设尺寸选项：`32×32`、`64×64`、`128×128`、`256×256`、`512×512`。
2. **向后兼容的紧凑存储（防止 512×512 JSON 体积膨胀）**：
   - 旧地图继续支持直接反序列化 `Cells` (`Guid?[]`)；
   - 对于大尺寸地形（或统一通过可选字段 `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PackedCells` 采用「调色板索引 + 行程编码 RLE」序列化，加载时自动还原到内存 `Cells` 数组），使 `512×512` 地图 JSON 体积控制在几十 KB 级别，保存和加载均保持毫秒级；同时确保既有依赖 `Cells` 的旧版本兼容测试与单书备份/恢复 100% 通过。
3. **分块渲染缓存（`MapSurface.cs`）**：
   - 将画布地形按固定分块（如 `32 × 32` 格为一个 Chunk）缓存为离屏位图，绘制时仅重绘被笔刷/填充/矩形修改的脏分块（含 Auto-Tile 边界邻居 1 格），并在渲染阶段仅绘制当前视口可见分块；
   - 性能验收目标：`512×512` 地图单次填充、撤销与视口渲染保持流畅有界（例如在自动化性能检查中验证合理耗时上限）。

---

## 4. 三级下钻交互与设定集双向联动（`MapEditorWindow.cs`、`WriterWindow.cs`、`CodexWindow.cs`）

1. **标记下钻入口**：
   - 在一级和二级地图上，右键点击地点标记弹出上下文菜单：
     - **「进入详细地图」**（双击标记亦可触发）：若该标记尚未挂载子地图，弹出轻量创建对话框（选择尺寸 + 空白起手 / 从第一阶段模板库套用）；若已有子地图则直接切换画布进入该子地图；
     - **「移除子地图」**（仅已有子地图时启用）：二次确认后移除该子地图及其下级（若为二级且含三级子图，明确告知包含多少张下级地图）；
     - **「打开关联设定」**（关联了 `MemoId` 或 `CardId` 时启用）；
     - **「删除标记」**（若标记挂有子地图，确认弹窗中明确提示会一并移除对应子地图）。
   - 在三级地图上，「进入详细地图」自动隐藏或禁用并提示已达最深层级（第 3 级）。
   - 画布渲染增强：带有子地图的标记右上角绘制清晰的小角标（如分层/放大镜微图标），让作者一眼辨认哪些地区或城市可以点进去。
2. **顶部面包屑导航**：
   - 地图编辑器顶部新增面包屑导航栏，例如：`世界 › 北境 › 青云宗`；
   - 点击任意祖先层级立即切回对应地图；各层级编辑共享整书草稿，支持独立撤销/重做栈（切换层级不丢失未保存改动），点击「保存」一次原子落盘整棵三级地图树；导出 PNG 导出当前正在查看的层级地图。
   - 侧边栏地图预览（`WriterWindow` 右下角）默认展示一级世界图，标记角标同步可见。
3. **与设定集（`CodexWindow`）双向联动**：
   - 地图标记属性栏新增**「关联设定集条目」**选择器（可选本书任一活跃设定条目 `MemoId`，并保留原有「关联资料/角色卡」`CardId` 兼容），点击「打开设定」直接打开 `CodexWindow` 并定位选中该条目；
   - 在 `CodexWindow` 详情栏顶部，若当前设定条目被某个地图标记关联，显示反向跳转按钮（如「🗺 地图位置：北境 › 青云宗」），点击直接打开 `MapEditorWindow` 并切到对应层级、选中并居中该标记！

---

## 5. 验收标准（`Task18CoreChecks` 与 `Task18WindowChecks`）

1. **核心逻辑检查（`Task18CoreChecks.cs`）**：
   - 三级层级建立（1 级世界 → 2 级地区 → 3 级宗门/秘境）保存重读 100% 还原；
   - 尝试给 3 级地图标记挂子地图（超 3 级）、制造父子环、孤儿 `SubMapEntry`、悬空 `ChildMapId` 或跨书 `MemoId` 均被 `MapRules` 拒绝；
   - 删除带三级子图的二级标记时，级联清理所有下级子地图且无孤儿残留；
   - `512 × 512` 地图保存与重读完整无损，序列化体积显著紧凑（远小于裸 GUID 数组），旧单层地图零改动兼容；
   - 4 个新增地点图标（地区/宗门/秘境/遗迹）具备有效 16×16 像素资源与完整三语名称；
   - 双书之间所有层级子地图与设定集关联严格隔离。
2. **窗口自动化检查（`Task18WindowChecks.cs`）**：
   - 一级标记右键/下钻创建二级地区图（测试空白新建与模板库套用两种路径），再从二级标记下钻创建三级宗门图，验证顶部面包屑显示 `世界 › 地区 › 宗门` 且点击面包屑能逐级返回；
   - 三级地图下确认下钻入口禁用/不可继续创建第 4 级；
   - 地图标记关联设定集条目后一键跳到 `CodexWindow` 并定位该条目；从 `CodexWindow` 点反向链接一键打开 `MapEditorWindow` 并定位到对应二级/三级子地图与目标标记；
   - `512 × 512` 大地图在 `MapSurface` 分块渲染、绘制、撤销、缩放与导出 PNG 均在有界时间内完成；
   - 最小支持尺寸（`760 × 520`）下新增面包屑与按钮无裁切；简中/日/英三语切换无缺失键。
3. **回归与发布**：
   - 既有 `NovelsoulChecks`（367 项）与 `NovelsoulWindowChecks`（327 项）保持 0 FAIL（如 `Task13CoreChecks` 有硬编码 `width = 300` 超限断言，按新上限 `512` 同步更新为 `width = 600`）；
   - 更新 `NEXT_SESSION_HANDOFF.md` 并发布至 `App\`，确认 `icacls` 权限干净。

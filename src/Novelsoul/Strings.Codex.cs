namespace Novelsoul;

/// <summary>Phase 5 (DSH Task 17) interface strings for Codex window, folders, and structural templates.</summary>
internal static partial class Strings
{
    private static IEnumerable<Entry> CodexEntries()
    {
        yield return E("Codex.WindowTitle", "{0} — 设定集", "{0} — 設定集", "{0} — Codex");
        yield return E("Codex.ExpandShort", "展开", "開く", "Expand");
        yield return E("Codex.Expand", "展开设定集", "設定集を拡大表示", "Open Codex");
        yield return E("Codex.ExpandTip", "在独立大页面中按文件夹和结构模板管理本书设定集", "独立した大画面でフォルダーや構造テンプレート別に設定集を管理します", "Open the full Codex window with folders and structural templates");
        yield return E("Codex.OpenWindowMenu", "打开设定集", "設定集を開く", "Open Codex");
        yield return E("Codex.EditInWindow", "在设定集中编辑", "設定集で編集", "Edit in Codex");

        yield return E("Codex.Folder.All", "全部设定", "すべての設定", "All entries");
        yield return E("Codex.Folder.Characters", "人物", "人物", "Characters");
        yield return E("Codex.Folder.Factions", "势力宗门", "勢力・組織", "Factions");
        yield return E("Codex.Folder.World", "世界设定", "世界設定", "Worldbuilding");
        yield return E("Codex.Folder.Places", "地理", "地理", "Places");
        yield return E("Codex.Folder.Ideas", "灵感随记", "ひらめきメモ", "Quick Ideas");
        yield return E("Codex.Folder.Trash", "已删除", "ゴミ箱", "Deleted");

        yield return E("Codex.Folder.New", "+ 文件夹", "+ フォルダー", "+ Folder");
        yield return E("Codex.Folder.NewSub", "+ 子文件夹", "+ サブ", "+ Subfolder");
        yield return E("Codex.Folder.Rename", "改名", "名前変更", "Rename");
        yield return E("Codex.Folder.Delete", "删除", "削除", "Delete");
        yield return E("Codex.Folder.MoveUp", "上移", "上へ", "Move up");
        yield return E("Codex.Folder.MoveDown", "下移", "下へ", "Move down");
        yield return E("Codex.Folder.NewTitle", "新建文件夹", "フォルダーを作成", "New folder");
        yield return E("Codex.Folder.NewSubTitle", "新建子文件夹", "サブフォルダーを作成", "New subfolder");
        yield return E("Codex.Folder.RenameTitle", "重命名文件夹", "フォルダー名を変更", "Rename folder");
        yield return E("Codex.Folder.NameLabel", "文件夹名称", "フォルダー名", "Folder name");
        yield return E("Codex.Folder.NameRequired", "请填写文件夹名称", "フォルダー名を入力してください", "Enter a folder name");
        yield return E("Codex.Folder.DeleteConfirm", "删除文件夹「{0}」及其子文件夹？其中的设定条目会安全移回「灵感随记」，不会丢失。", "フォルダー「{0}」と配下のサブフォルダーを削除しますか？中の設定項目は「ひらめきメモ」へ安全に移動されます。", "Delete folder \"{0}\" and its subfolders? All entries inside will be safely moved back to Quick Ideas.");
        yield return E("Codex.Folder.Protected", "系统文件夹受保护，不能删除。", "システムフォルダーは保護されているため削除できません。", "System folders are protected and cannot be deleted.");
        yield return E("Codex.Folder.MoveTo", "移动到文件夹", "フォルダーへ移動", "Move to folder");
        yield return E("Codex.Folder.BelongsTo", "文件夹：", "フォルダー：", "Folder:");

        yield return E("Codex.ToggleTree", "折叠/展开目录", "フォルダー欄を切替", "Toggle folders");
        yield return E("Codex.FullDetail", "全屏详情", "詳細を最大化", "Focus detail");
        yield return E("Codex.ExitFullDetail", "退出全屏", "通常表示へ戻す", "Exit focus");
        yield return E("Codex.ViewGrid", "网格", "グリッド", "Grid");
        yield return E("Codex.ViewList", "列表", "リスト", "List");
        yield return E("Codex.SearchHint", "搜索标题、正文或结构节点…", "見出し・本文・構造ノードを検索…", "Search title, text, or structure…");
        yield return E("Codex.FilterAllKinds", "全部类型", "すべての種類", "All kinds");
        yield return E("Codex.NewText", "+ 新建文字", "+ テキスト", "+ Text");
        yield return E("Codex.NewFromTemplate", "+ 从模板库新建", "+ テンプレートから作成", "+ From template");
        yield return E("Codex.Empty", "当前文件夹还没有设定条目。可新建文字或从模板库复制一份。", "このフォルダーには設定項目がありません。テキスト作成かテンプレート複製を始めましょう。", "No entries in this folder yet. Create a text note or copy one from the template library.");
        yield return E("Codex.SelectPrompt", "选择左侧设定条目查看或编辑", "左の設定項目を選んで表示・編集", "Select a codex entry to read or edit");
        yield return E("Codex.CountEntries", "{0} 项设定 · {1} 位角色", "設定 {0} 件・人物 {1} 人", "{0} entries · {1} characters");

        yield return E("Codex.Tpl.DialogTitle", "结构模板库", "構造テンプレート集", "Template Library");
        yield return E("Codex.Tpl.DialogHint", "按需挑选一个模板，复制一份到当前文件夹填写，不影响模板库本身。", "必要なテンプレートを選び、現在のフォルダーへ複製して記入できます。", "Pick a template to copy into the current folder. Templates themselves stay untouched.");
        yield return E("Codex.Tpl.Use", "复制使用", "複製して作成", "Copy template");

        yield return E("Codex.Tpl.Text.Name", "文字卡", "テキストカード", "Text Note");
        yield return E("Codex.Tpl.Text.Desc", "柔和花笺纸色的纯文本设定与灵感记录。", "紙色の優しいプレーンテキスト設定・着想カード。", "Soft stationery card for plain-text notes and ideas.");
        yield return E("Codex.Tpl.MindMap.Name", "思维导图", "マインドマップ", "Mind Map");
        yield return E("Codex.Tpl.MindMap.Desc", "从中心主题向外发散枝干，梳理剧情、法则与灵感。", "中心テーマから枝を広げ、筋書きや世界法則を整理します。", "Branch outward from a central topic for plots and rules.");
        yield return E("Codex.Tpl.RelationDiagram.Name", "关系图", "関係図", "Relation Diagram");
        yield return E("Codex.Tpl.RelationDiagram.Desc", "自由拖放节点与有向连线，勾勒势力博弈或门派恩怨。", "ノードと矢印を自由に配置し、勢力の対立や因縁を描きます。", "Free-form nodes and directed links for factions and rivalries.");
        yield return E("Codex.Tpl.OrgChart.Name", "组织架构", "組織図", "Org Chart");
        yield return E("Codex.Tpl.OrgChart.Desc", "自上而下的层级树与职务头衔，适合宗门、朝堂与公会。", "役職付きの上下階層ツリー。宗門・朝廷・ギルドに最適。", "Top-down hierarchy with role titles for sects, courts, and guilds.");
        yield return E("Codex.Tpl.Timeline.Name", "时间线", "年表・タイムライン", "Timeline");
        yield return E("Codex.Tpl.Timeline.Desc", "按纪元与顺序排列关键事件，清晰追踪历史与剧情节点。", "時代・順序ごとに出来事を並べ、歴史や展開を追跡します。", "Ordered historical milestones and plot events.");
        yield return E("Codex.Tpl.StatTable.Name", "等级/属性表", "等級・属性表", "Level / Stat Table");
        yield return E("Codex.Tpl.StatTable.Desc", "自定义列头与行列数据，适合修炼境界、功法品阶与装备表。", "列見出しと行を自由に編集。境界・技・装備の一覧表に。", "Customizable columns and rows for realms, skills, or gear.");
        yield return E("Codex.Tpl.FamilyTree.Name", "家族族谱", "家系図", "Family Tree");
        yield return E("Codex.Tpl.FamilyTree.Desc", "记录代际传承与辈分称谓，并可关联本书已有角色卡。", "世代・続柄を記録し、作品の人物カードとも紐付けできます。", "Generational lineage with relation labels and character links.");

        yield return E("Codex.Summary.Nodes", "{0} 个节点 · {1}", "{0} ノード・{1}", "{0} nodes · {1}");
        yield return E("Codex.Summary.Diagram", "{0} 个节点 · {1} 条连线", "{0} ノード・{1} リンク", "{0} nodes · {1} links");
        yield return E("Codex.Summary.Timeline", "{0} 个事件 · {1}", "{0} 件・{1}", "{0} events · {1}");
        yield return E("Codex.Summary.Table", "{0} 行 × {1} 列", "{0} 行 × {1} 列", "{0} rows × {1} cols");

        yield return E("Codex.Tree.AddChild", "+ 子节点", "+ 子ノード", "+ Child");
        yield return E("Codex.Tree.AddSibling", "+ 同级节点", "+ 同階層", "+ Sibling");
        yield return E("Codex.Tree.ToggleCollapse", "折叠/展开", "開閉", "Fold/Unfold");
        yield return E("Codex.Tree.DeleteNode", "删除节点", "ノード削除", "Delete node");
        yield return E("Codex.Tree.Fit", "适应视图", "全体表示", "Fit view");
        yield return E("Codex.Tree.Label", "节点名称", "ノード名", "Label");
        yield return E("Codex.Tree.RoleTitle", "职务头衔", "役職", "Role title");
        yield return E("Codex.Tree.RelationLabel", "辈分/关系", "続柄・関係", "Relation");
        yield return E("Codex.Tree.LinkedChar", "关联角色", "紐付け人物", "Linked character");
        yield return E("Codex.Tree.LinkedNone", "（未关联角色）", "（未紐付け）", "(None)");
        yield return E("Codex.Tree.Note", "备注", "メモ", "Note");
        yield return E("Codex.Tree.NewNode", "新节点", "新しいノード", "New node");

        yield return E("Codex.Diagram.AddNode", "+ 添加节点", "+ ノード追加", "+ Add node");
        yield return E("Codex.Diagram.AddEdge", "+ 添加连线", "+ 接続を追加", "+ Add link");
        yield return E("Codex.Diagram.Delete", "删除选中", "選択を削除", "Delete selected");
        yield return E("Codex.Diagram.AutoLayout", "自动排布", "自動整列", "Auto layout");
        yield return E("Codex.Diagram.NodeName", "节点名", "ノード名", "Node");
        yield return E("Codex.Diagram.Group", "分组", "グループ", "Group");
        yield return E("Codex.Diagram.EdgeFrom", "起点", "起点", "From");
        yield return E("Codex.Diagram.EdgeTo", "终点", "終点", "To");
        yield return E("Codex.Diagram.EdgeLabel", "关系名", "関係名", "Label");
        yield return E("Codex.Diagram.NewNode", "新势力", "新しいノード", "New node");
        yield return E("Codex.Diagram.DefaultEdge", "关联", "関連", "Link");

        yield return E("Codex.Timeline.AddEvent", "+ 新增事件", "+ 出来事を追加", "+ Add event");
        yield return E("Codex.Timeline.MoveUp", "上移", "上へ", "Move up");
        yield return E("Codex.Timeline.MoveDown", "下移", "下へ", "Move down");
        yield return E("Codex.Timeline.Delete", "删除事件", "削除", "Delete");
        yield return E("Codex.Timeline.Horizontal", "横向轴", "横表示", "Horizontal");
        yield return E("Codex.Timeline.Vertical", "纵向轴", "縦表示", "Vertical");
        yield return E("Codex.Timeline.TimeHint", "时间/纪元", "時期・年号", "Era / Time");
        yield return E("Codex.Timeline.TitleHint", "事件标题", "出来事のタイトル", "Event title");
        yield return E("Codex.Timeline.DescHint", "事件说明", "詳細メモ", "Description");

        yield return E("Codex.Table.AddRow", "+ 添加行", "+ 行を追加", "+ Add row");
        yield return E("Codex.Table.AddCol", "+ 添加列", "+ 列を追加", "+ Add column");
        yield return E("Codex.Table.DelRow", "删除行", "行を削除", "Delete row");
        yield return E("Codex.Table.DelCol", "删除列", "列を削除", "Delete column");
        yield return E("Codex.Table.NewCol", "新列", "新しい列", "Column");
        yield return E("Codex.Table.CopyText", "复制表格文本", "表をコピー", "Copy table");
        yield return E("Codex.Table.ExportTxt", "导出 TXT…", "TXT出力…", "Export TXT…");
        yield return E("Codex.Table.ExportCsv", "导出 CSV…", "CSV出力…", "Export CSV…");

        yield return E("Codex.Action.CopyText", "复制纯文本", "テキストコピー", "Copy text");
        yield return E("Codex.Action.ExportTxt", "导出 TXT…", "TXT出力…", "Export TXT…");
        yield return E("Codex.Export.Copied", "已复制纯文本到剪贴板。", "テキストをクリップボードにコピーしました。", "Plain text copied to clipboard.");
        yield return E("Codex.Export.Saved", "已导出：{0}", "出力完了：{0}", "Exported: {0}");
        yield return E("Codex.Export.Empty", "当前条目暂无可导出内容。", "出力できる内容がありません。", "Nothing to export for this entry.");

        yield return E("Codex.Char.OpenDetail", "打开角色详情窗", "人物詳細を開く", "Open character window");
        yield return E("Codex.Char.OpenGraph", "打开角色关系图", "人物関係図を開く", "Open character graph");
        yield return E("Codex.Char.SaveQuick", "保存修改", "変更を保存", "Save edits");
        yield return E("Codex.Char.SyncHint", "与右栏「角色」共用同一份数据，任一侧修改实时同步。", "右欄「登場人物」と同一データを共有し、双方向で即時同期します。", "Shares the exact same data with the Characters rail; edits sync live.");
        yield return E("Codex.NotesSupplement", "补充说明", "補足メモ", "Additional notes");
        yield return E("Codex.JumpToMap", "🗺 地图位置：{0}", "🗺 地図位置：{0}", "🗺 Map: {0}");
        yield return E("Codex.DeleteMapRefConfirm", "确定将「{0}」移入回收站？它仍被地图标记「{1}」关联（可在地图中解绑，永久删除时将自动清除关联）。",
            "「{0}」をゴミ箱へ移動しますか？地図マーカー「{1}」から関連付けられています（地図で解除でき、完全削除時は自動解除されます）。",
            "Move “{0}” to trash? It is linked by map marker(s) “{1}” (you can unlink in the map; purging removes the link automatically).");
    }
}

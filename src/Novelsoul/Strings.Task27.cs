namespace Novelsoul;

internal static partial class Strings
{
    private static IEnumerable<Entry> Task27Entries() =>
    [
        // Main window & return button
        E("Tl.Menu", "全局时间轴与角色演化", "全体タイムラインとキャラ変遷", "Timeline & Character Evolution"),
        E("Tl.ToolbarButton", "时间轴", "年表", "Timeline"),
        E("Tl.WindowTitle", "全局时间轴与角色演化", "全体タイムラインとキャラ変遷", "Timeline & Character Evolution"),
        E("W.ReturnToTimeline", "返回时间轴", "タイムラインへ戻る", "Back to Timeline"),

        // Timeline toolbar & filters
        E("Tl.FilterEraAll", "全部纪年", "すべての年号", "All Eras"),
        E("Tl.FilterCharAll", "全部角色", "すべての人物", "All Characters"),
        E("Tl.SearchPlaceholder", "筛选事件标题/摘要/时间点…", "イベント名・要約で絞り込み…", "Filter title / summary / date…"),
        E("Tl.ClearFilter", "清除筛选", "絞り込み解除", "Clear"),
        E("Tl.NewEvent", "+ 新建事件", "+ 新規イベント", "+ New Event"),
        E("Tl.DefaultEventTitle", "新事件 {0}", "新規イベント {0}", "Event {0}"),
        E("Tl.MoveUp", "上移", "上へ", "Up"),
        E("Tl.MoveDown", "下移", "下へ", "Down"),
        E("Tl.DeleteEvent", "删除", "削除", "Delete"),
        E("Tl.ReplayInGraph", "关系图进度回放", "相関図で推移を見る", "Replay in Graph"),
        E("Tl.EmptyHint", "暂无时间轴事件。点击“+ 新建事件”开始梳理全书剧情脉络。", "イベントはまだありません。「+ 新規イベント」から追加できます。", "No timeline events yet. Click + New Event to map your story."),
        E("Tl.MarkerFilterActive", "当前按地图地点筛选中（{0}）", "地図の地点で絞り込み中（{0}）", "Filtered by map marker ({0})"),

        // Tabs & Detail fields
        E("Tl.TabDetail", "事件详情与跳转", "イベント詳細と移動", "Details & Links"),
        E("Tl.TabEvolution", "角色与关系演化", "人物・関係の変遷", "Evolution"),
        E("Tl.EraLabel", "纪年/时代", "年号・時代", "Era"),
        E("Tl.DateLabel", "时间点", "時期・日付", "Date / Time"),
        E("Tl.TitleLabel", "事件标题", "イベント名", "Title"),
        E("Tl.SummaryLabel", "事件摘要", "あらすじ・要点", "Summary"),
        E("Tl.ChapterLabel", "关联章节", "関連する章", "Linked Chapter"),
        E("Tl.ExcerptLabel", "原文定位片段（可选）", "本文ジャンプ用抜粋（任意）", "Excerpt (optional)"),
        E("Tl.LocationLabel", "关联三级地图地点", "関連する地図地点", "Linked Map Location"),
        E("Tl.NoneOption", "（不关联）", "（未設定）", "(None)"),
        E("Tl.CharactersLabel", "参与角色", "参加人物", "Characters"),
        E("Tl.SaveEvent", "保存事件", "イベントを保存", "Save Event"),
        E("Tl.JumpToChapter", "跳回原文", "本文へ移動", "Jump to Chapter"),
        E("Tl.JumpToMap", "定位三级地图", "地図で位置を開く", "Open on Map"),
        E("Tl.Saved", "时间轴已保存。", "タイムラインを保存しました。", "Timeline saved."),
        E("Tl.NoSelection", "请在左侧选择或新建一个事件。", "左からイベントを選択するか新規作成してください。", "Select or create an event on the left."),
        E("Tl.EventRowMeta", "{0} · {1} 项演化", "{0} · 変遷 {1} 件", "{0} · {1} change(s)"),

        // Evolution tab
        E("Evo.CharacterHeading", "角色状态演化（当前事件生效）", "人物状態の変遷（このイベント時点）", "Character State Changes"),
        E("Evo.RelationHeading", "人物关系演化（当前事件生效）", "人物関係の変遷（このイベント時点）", "Relation Stage Changes"),
        E("Evo.CharStagePlaceholder", "阶段标签（如：拜相/重伤/黑化）", "段階名（例：即位・負傷）", "Stage label"),
        E("Evo.CharFactionPlaceholder", "新阵营（留空保持原阵营）", "新所属（空欄で維持）", "New faction (optional)"),
        E("Evo.CharSummaryPlaceholder", "状态变化说明", "状態変化の説明", "Status summary"),
        E("Evo.Deceased", "已退场/阵亡", "退場・死亡", "Deceased / exited"),
        E("Evo.AddCharChange", "添加状态变化", "状態変化を追加", "Add State"),
        E("Evo.RelLabelPlaceholder", "新关系称谓（如：决裂/结盟）", "新しい関係名（例：同盟・決裂）", "Relation label"),
        E("Evo.RelNotePlaceholder", "变更备注（可选）", "補足メモ（任意）", "Note (optional)"),
        E("Evo.RelEnded", "关系断绝/解除", "関係解消・断絶", "Relation ended"),
        E("Evo.AddRelChange", "添加关系变化", "関係変化を追加", "Add Relation"),
        E("Evo.DeleteItem", "移除", "削除", "Remove"),
        E("Evo.NeedCharacter", "请先在角色库创建角色。", "先に人物カードを作成してください。", "Create characters first."),
        E("Evo.CharRowFormat", "{0} · [{1}]{2} {3}", "{0} · [{1}]{2} {3}", "{0} · [{1}]{2} {3}"),
        E("Evo.RelRowFormat", "{0} → {1}：{2}{3}", "{0} → {1}：{2}{3}", "{0} → {1}: {2}{3}"),
        E("Evo.EndedTag", "（已解除）", "（解除）", " (Ended)"),
        E("Evo.DeceasedTag", " (†)", " (†)", " (†)"),

        // CharacterGraphWindow timeline replay bar
        E("G.TimelineMode", "按剧情进度预览", "物語の進行で表示", "Timeline replay"),
        E("G.TimelinePrev", "‹", "‹", "‹"),
        E("G.TimelineNext", "›", "›", "›"),
        E("G.TimelineStepEmpty", "暂无进度节点", "進行ノードなし", "No steps"),
        E("G.TimelineChanges", "生效状态 {0} · 关系变更 {1}", "状態 {0} · 関係変更 {1}", "States {0} · Relations {1}"),
        E("G.TimelineStateCard", "当前阶段：{0}\n{1}", "現在の段階：{0}\n{1}", "Stage: {0}\n{1}"),
        E("K.GraphScope", "关系图范围", "相関図の範囲", "Graph Scope"),

        // MapEditorWindow link button
        E("M.OpenTimeline", "关联时间轴", "関連タイムライン", "Timeline"),
        E("M.OpenTimelineCount", "关联时间轴 ({0})", "関連タイムライン ({0})", "Timeline ({0})"),
        E("M.OpenTimelineTip", "打开全局时间轴并筛选与该地点关联的事件", "この地点に関連するイベントをタイムラインで表示", "Open timeline filtered to this location")
    ];
}

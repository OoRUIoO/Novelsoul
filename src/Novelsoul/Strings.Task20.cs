namespace Novelsoul;

/// <summary>Phase 8 (DSH-Task-20) interface strings: AI lore extraction, review inbox, plot presets &amp; folder archiving.</summary>
internal static partial class Strings
{
    private static IEnumerable<Entry> Task20Entries()
    {
        // ---- Main window menu & return button
        yield return E("W.AiReviewMenu", "AI 章节资料提取与审阅…", "AI 章資料抽出とレビュー…", "AI chapter lore extract & review…");
        yield return E("W.ReturnToAiReview", "返回审阅箱", "レビュー箱に戻る", "Return to AI review");

        // ---- AiPanel new header actions, presets & folder archiving
        yield return E("Ai.Btn.ExtractChapter", "提取本章", "本章を抽出", "Extract chapter");
        yield return E("Ai.Btn.ReviewInbox", "审阅箱", "レビュー箱", "Review inbox");
        yield return E("Ai.Btn.ReviewInboxCount", "审阅箱 ({0})", "レビュー箱 ({0})", "Review ({0})");
        yield return E("Ai.Btn.ArchiveToFolder", "归档至文件夹…", "フォルダ指定保存…", "Archive to folder…");

        yield return E("Ai.Preset.Plot", "剧情推演", "展開予測", "Plot forecast");
        yield return E("Ai.Preset.Persona", "人设核对", "人物整合性", "Persona check");
        yield return E("Ai.Preset.Foreshadow", "伏笔构思", "伏線案", "Foreshadowing");
        yield return E("Ai.Preset.Naming", "起名助手", "ネーミング", "Naming helper");

        yield return E("Ai.Preset.PlotPrompt",
            "【剧情推演】基于当前章节与人物处境，请推演接下来 2~3 种合理的剧情走向、冲突升级点与潜在风险（仅供讨论参考，不要代写正文）：",
            "【展開予測】現在の章と人物の状況をもとに、今後の自然な展開案を 2〜3 通りと対立の深まり・注意点を挙げてください（議論用・本文代筆は不要）：",
            "[Plot Forecast] Based on the current chapter and character situations, outline 2–3 plausible next plot directions, conflict escalations, and risks (discussion only, do not rewrite the manuscript):");
        yield return E("Ai.Preset.PersonaPrompt",
            "【人设言行核对】对照本书已有角色设定（性格、阵营、经历与关系），请核对当前章节中人物的台词、动机与行为是否贴合人设，指出潜在 OOC 或可强化细节：",
            "【人物整合性】既存のキャラクター設定（性格・陣営・経歴・関係）と照合し、現在の章の台詞・動機・行動に違和感（OOC）や強化できる点がないか確認してください：",
            "[Persona Check] Compare the dialogue, motives, and actions in the current chapter against this novel's character cards (personality, faction, history, relations) and flag any potential OOC issues or details to strengthen:");
        yield return E("Ai.Preset.ForeshadowPrompt",
            "【伏笔构思】结合当前章节与本书设定集，请构思 3 个可自然埋入的细节伏笔、线索呼应方式及后续回收时机：",
            "【伏線案】現在の章と設定集を踏まえ、自然に仕込める伏線案・手がかりの繋ぎ方・回収タイミングを 3 つ提案してください：",
            "[Foreshadowing] Using the current chapter and this novel's Codex, suggest 3 subtle foreshadowing hooks, clue connections, and payoff timings:");
        yield return E("Ai.Preset.NamingPrompt",
            "【起名助手】请贴合本书题材、世界观与已有命名风格，提供 6 个备选名称（人名/地名/势力/器物）并附简短寓意说明。本次命名需求：",
            "【ネーミング】本作のジャンル・世界観・既存ネーミングに合わせて、候補名を 6 つと短い由来を提案してください。今回の対象：",
            "[Naming Helper] Matching this novel's genre, worldbuilding, and existing naming style, suggest 6 candidate names with brief meanings. Target to name:");

        // ---- Archive to Codex folder dialog
        yield return E("Ai.Archive.Title", "归档 AI 回复至设定集", "AI 回答を設定集へフォルダ保存", "Archive AI Reply to Codex");
        yield return E("Ai.Archive.EntryTitle", "设定集条目标题", "設定集タイトル", "Codex entry title");
        yield return E("Ai.Archive.FolderLabel", "目标设定集文件夹", "保存先フォルダ", "Target Codex folder");
        yield return E("Ai.Archive.ContentLabel", "归档内容（可裁剪或微调）", "保存内容（編集可）", "Content to archive (editable)");
        yield return E("Ai.Archive.AttachChapter", "附带当前章节作为出处（支持跳回原文）", "現在の章を出典として紐付ける（本文へジャンプ可）", "Attach current chapter as source (jump back to manuscript)");
        yield return E("Ai.Archive.Confirm", "确认归档", "アーカイブ保存", "Archive");
        yield return E("Ai.Archive.SavedToFolder", "已归档至设定集「{0}」", "設定集「{0}」に保存しました", "Archived to Codex \"{0}\"");
        yield return E("Ai.Archive.TitleRequired", "请填写设定集条目标题。", "設定集タイトルを入力してください。", "Please enter a Codex entry title.");
        yield return E("Ai.Archive.ContentRequired", "归档内容不能为空。", "保存内容は空にできません。", "Archived content cannot be empty.");

        // ---- Lore extraction & Review inbox window
        yield return E("AiRev.Title", "AI 资料提取与审阅箱 · {0}", "AI 資料抽出・レビュー箱 · {0}", "AI Lore Extract & Review · {0}");
        yield return E("AiRev.ExtractCurrent", "提取当前章节", "現在の章を抽出", "Extract current chapter");
        yield return E("AiRev.FromChapter", "起始章", "開始章", "From");
        yield return E("AiRev.ToChapter", "结束章", "終了章", "To");
        yield return E("AiRev.StartBatch", "批量梳理", "範囲一括抽出", "Batch extract");
        yield return E("AiRev.Pause", "暂停", "一時停止", "Pause");
        yield return E("AiRev.Resume", "继续", "再開", "Resume");
        yield return E("AiRev.Cancel", "取消", "キャンセル", "Cancel");

        yield return E("AiRev.FilterKindLabel", "类型", "種別", "Kind");
        yield return E("AiRev.FilterStatusLabel", "状态", "状態", "Status");
        yield return E("AiRev.Filter.All", "全部", "すべて", "All");
        yield return E("AiRev.Kind.NewCharacter", "新角色", "新規キャラ", "New character");
        yield return E("AiRev.Kind.CharacterUpdate", "角色补充", "キャラ追記", "Character update");
        yield return E("AiRev.Kind.NewRelation", "人物关系", "人物関係", "Relation");
        yield return E("AiRev.Kind.CodexEntry", "设定集条目", "設定集項目", "Codex entry");

        yield return E("AiRev.Status.Pending", "待确认", "確認待ち", "Pending");
        yield return E("AiRev.Status.Applied", "已采纳", "採用済み", "Applied");
        yield return E("AiRev.Status.Ignored", "已忽略", "無視済み", "Ignored");

        yield return E("AiRev.SelectAll", "全选待确认", "確認待ちを全選択", "Select all pending");
        yield return E("AiRev.AcceptSelected", "批量采纳所选", "選択項目を一括採用", "Accept selected");
        yield return E("AiRev.AcceptAll", "全部采纳", "すべて採用", "Accept all");
        yield return E("AiRev.UndoLast", "撤销本次采纳", "直前の採用を取り消す", "Undo last accept");
        yield return E("AiRev.UndoLastCount", "撤销本次采纳 ({0})", "直前の採用を取り消す ({0})", "Undo accept ({0})");
        yield return E("AiRev.ClearResolved", "清理已处理", "処理済みを整理", "Clear resolved");

        yield return E("AiRev.Card.Accept", "采纳", "採用", "Accept");
        yield return E("AiRev.Card.EditAccept", "编辑后采纳", "編集して採用", "Edit & accept");
        yield return E("AiRev.Card.Ignore", "忽略", "無視", "Ignore");
        yield return E("AiRev.Card.JumpSource", "跳回原文", "原文へジャンプ", "Jump to source");
        yield return E("AiRev.Card.IncrementalHint", "增量追加至已有角色，不覆盖手写资料", "既存キャラへ追記（手書き内容は上書きしません）", "Appends incrementally; never overwrites handwritten notes");
        yield return E("AiRev.Card.SourceFormat", "出处：《{0}》「{1}」", "出典：『{0}』「{1}」", "Source: \"{0}\" — \"{1}\"");
        yield return E("AiRev.Card.TargetFolder", "推荐文件夹：{0}", "推奨フォルダ：{0}", "Recommended folder: {0}");

        yield return E("AiRev.EmptyNoSuggestions", "尚无待确认建议。点击上方「提取当前章节」或选择章节范围开始「批量梳理」。所有建议均需作者确认后才会写入本书，且绝不修改正文。", "確認待ちの提案はありません。「現在の章を抽出」または「範囲一括抽出」で開始してください。確認後にのみ反映され、本文は一切変更されません。", "No suggestions yet. Click \"Extract current chapter\" or select a chapter range for \"Batch extract\". Nothing is written until you confirm, and your manuscript is never modified.");
        yield return E("AiRev.EmptyFiltered", "当前筛选条件下没有匹配的建议卡片。", "現在のフィルターに一致する提案はありません。", "No suggestion cards match the current filter.");
        yield return E("AiRev.NoChapters", "当前小说还没有章节，无法提取资料。", "現在の小説に章がないため抽出できません。", "This novel has no chapters to extract from.");
        yield return E("AiRev.NoCurrentChapter", "请先在主窗口选择一个章节，或使用右侧范围批量梳理。", "メイン画面で章を選択するか、範囲一括抽出をご利用ください。", "Select a chapter in the main window first, or use range batch extraction.");

        yield return E("AiRev.Prog.Idle", "就绪 · 待确认 {0} 条（不自动修改正文与资料）", "待機中 · 確認待ち {0} 件（本文・資料は自動変更しません）", "Ready · {0} pending (never edits manuscript or lore automatically)");
        yield return E("AiRev.Prog.Running", "正在梳理 {0}/{1}：《{2}》（已生成 {3} 条建议）", "抽出中 {0}/{1}：『{2}』（{3} 件生成）", "Extracting {0}/{1}: \"{2}\" ({3} suggestion(s))");
        yield return E("AiRev.Prog.Paused", "已暂停 {0}/{1}（已保留 {2} 条建议，点击「继续」恢复）", "一時停止中 {0}/{1}（{2} 件保持・再開で続行）", "Paused {0}/{1} ({2} suggestion(s) kept; click Resume to continue)");
        yield return E("AiRev.Prog.Done", "梳理完成：共处理 {0} 章，新增 {1} 条建议。", "抽出完了：{0} 章を処理し、{1} 件の提案を作成しました。", "Done: processed {0} chapter(s), added {1} suggestion(s).");
        yield return E("AiRev.Prog.DoneWithWarn", "梳理完成：共处理 {0} 章，新增 {1} 条建议（{2} 章解析异常已跳过）。", "抽出完了：{0} 章処理・{1} 件追加（{2} 章の解析エラーをスキップ）。", "Done: processed {0} chapter(s), added {1} suggestion(s) ({2} chapter(s) had parse warnings).");
        yield return E("AiRev.Prog.Canceled", "已取消提取（已保留已完成章节产出的 {0} 条建议）。", "抽出をキャンセルしました（完了分の {0} 件は保持されています）。", "Extraction canceled ({0} suggestion(s) from completed chapters kept).");
        yield return E("AiRev.Prog.Failed", "提取中断：{0}", "抽出エラー：{0}", "Extraction stopped: {0}");

        yield return E("AiRev.Parse.InvalidJson", "模型返回的结构化 JSON 不完整或格式无效，已安全跳过。", "モデルが返した JSON が不完全または不正なため安全にスキップしました。", "Model returned malformed or truncated JSON and was safely skipped.");
        yield return E("AiRev.Apply.Done", "已采纳 {0} 条建议并写入当前书（支持「撤销本次采纳」回滚）。", "{0} 件の提案を現在の小説へ反映しました（「直前の採用を取り消す」で復元可）。", "Applied {0} suggestion(s) to the current novel (undoable).");
        yield return E("AiRev.Apply.NoneSelected", "请先勾选至少一条待确认建议。", "確認待ちの提案を 1 件以上選択してください。", "Select at least one pending suggestion first.");
        yield return E("AiRev.Apply.SaveFailed", "采纳保存失败，已回滚本次修改：{0}", "反映の保存に失敗したため変更を戻しました：{0}", "Failed to save applied suggestions; rolled back: {0}");
        yield return E("AiRev.Undo.Done", "已撤销最近一次采纳（恢复 {0} 条建议为待确认，章节正文未受影响）。", "直前の採用を取り消しました（{0} 件を確認待ちへ戻し、本文は未変更）。", "Undid last accept ({0} suggestion(s) restored to pending; manuscript untouched).");
        yield return E("AiRev.Undo.Failed", "撤销采纳失败：{0}", "採用の取り消しに失敗しました：{0}", "Failed to undo last accept: {0}");
        yield return E("AiRev.Undo.Empty", "当前没有可撤销的采纳记录。", "取り消せる採用履歴はありません。", "Nothing to undo.");

        // ---- Edit-and-Accept dialog
        yield return E("AiEdit.Title", "编辑后采纳建议", "提案を編集して採用", "Edit & Accept Suggestion");
        yield return E("AiEdit.Name", "角色姓名", "キャラクター名", "Character name");
        yield return E("AiEdit.Alias", "别名", "別名", "Alias");
        yield return E("AiEdit.Faction", "阵营", "陣営", "Faction");
        yield return E("AiEdit.Tags", "标签（逗号或顿号分隔）", "タグ（カンマ区切り）", "Tags (comma-separated)");
        yield return E("AiEdit.Summary", "简介 / 简介补充", "概要 / 概要追記", "Summary / addition");
        yield return E("AiEdit.Appearance", "外貌 / 外貌补充", "外見 / 外見追記", "Appearance / addition");
        yield return E("AiEdit.Personality", "性格 / 性格补充", "性格 / 性格追記", "Personality / addition");
        yield return E("AiEdit.History", "经历备注 / 经历补充", "経歴メモ / 経歴追記", "History / addition");
        yield return E("AiEdit.SourceChar", "源角色", "起点キャラ", "Source character");
        yield return E("AiEdit.TargetChar", "目标角色", "対象キャラ", "Target character");
        yield return E("AiEdit.RelationName", "关系名称", "関係名", "Relation name");
        yield return E("AiEdit.RelationCat", "关系分类", "関係分類", "Category");
        yield return E("AiEdit.RelationStr", "关系强度", "関係の強さ", "Strength");
        yield return E("AiEdit.RelationNote", "关系备注", "関係メモ", "Relation note");
        yield return E("AiEdit.CodexTitle", "设定集标题", "設定集タイトル", "Codex title");
        yield return E("AiEdit.CodexFolder", "目标设定集文件夹", "保存先フォルダ", "Target folder");
        yield return E("AiEdit.CodexContent", "设定集内容", "設定内容", "Codex content");
        yield return E("AiEdit.Excerpt", "原文出处摘录", "出典抜粋", "Source excerpt");
        yield return E("AiEdit.Confirm", "确认并采纳", "確定して採用", "Save & accept");
        yield return E("AiEdit.RequiredField", "请填写必填名称或标题。", "必須の名称またはタイトルを入力してください。", "Please fill in the required name or title.");
    }
}

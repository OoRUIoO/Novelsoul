namespace Novelsoul;

internal static partial class Strings
{
    private static IEnumerable<Entry> Task25Entries() =>
    [
        E("Vol.NewButton", "+ 卷", "+ 巻", "+ Vol"),
        E("Vol.NewAutomation", "新建分卷", "新規巻を作成", "Create Volume"),
        E("Vol.DefaultTitle", "第{0}卷", "第{0}巻", "Volume {0}"),
        E("Vol.Ungrouped", "未分卷", "未分類", "Ungrouped"),
        E("Vol.PromptTitle", "分卷名称", "巻のタイトル", "Volume Title"),
        E("Vol.Rename", "重命名分卷", "巻の名前を変更", "Rename Volume"),
        E("Vol.Delete", "删除分卷（保留章节）", "巻を削除（章は保持）", "Delete Volume (Keep Chapters)"),
        E("Vol.DeleteConfirm", "确定删除分卷「{0}」吗？\n\n该卷下的章节不会被删除，将移至「未分卷」。", "巻「{0}」を削除しますか？\n\n配下の章は削除されず「未分類」へ移動します。", "Delete volume \"{0}\"?\n\nIts chapters will not be deleted and will move to Ungrouped."),
        E("Vol.MoveUp", "上移分卷", "巻を上へ移動", "Move Volume Up"),
        E("Vol.MoveDown", "下移分卷", "巻を下へ移動", "Move Volume Down"),
        E("Vol.AddChapterHere", "在此卷新建章节", "この巻に新規章を作成", "New Chapter in Volume"),
        E("Vol.MoveChapterTo", "移至分卷…", "巻へ移動…", "Move to Volume…"),
        E("Vol.StatsFormat", "{0} 章 · {1} 字", "{0} 章・{1} 文字", "{0} ch · {1} chars"),
        E("Vol.BookTotalWords", "全书 {0} 字", "全編 {0} 文字", "Total {0} chars"),

        E("Outline.Toggle", "章纲", "章プロット", "Outline"),
        E("Outline.Heading", "章纲与剧情节拍", "章プロット・ビート", "Chapter Outline & Beats"),
        E("Outline.Close", "收起", "閉じる", "Close"),
        E("Outline.NoChapter", "请选择一个章节以编辑章纲与节拍卡。", "章を選択してプロット・ビートを編集してください。", "Select a chapter to edit its outline and beat cards."),
        E("Outline.SynopsisLabel", "本章梗概（与正文分屏对照，不会改动正文）", "本章のあらすじ（本文と並列表示・本文は変更しません）", "Chapter Synopsis (side-by-side reference, never edits prose)"),
        E("Outline.BeatsLabel", "剧情节拍卡", "プロットビート", "Plot Beats"),
        E("Outline.DefaultBeatTitle", "节拍 {0}", "ビート {0}", "Beat {0}"),
        E("Outline.BeatTitlePlaceholder", "新节拍标题（例如：夜探书房）", "新しいビート名", "New beat title"),
        E("Outline.BeatSummaryPlaceholder", "关键冲突/转折/伏笔（可选）", "要点・伏線（任意）", "Key conflict / twist / hint (optional)"),
        E("Outline.AddBeat", "添加节拍", "追加", "Add Beat"),
        E("Outline.Done", "完成", "完了", "Done"),
        E("Outline.Up", "上移", "上へ", "Up"),
        E("Outline.Down", "下移", "下へ", "Down"),
        E("Outline.Delete", "删除", "削除", "Delete"),
        E("Outline.EmptyBeats", "暂无剧情节拍，在下方添加要点以便对照写作。", "ビートはまだありません。下から追加できます。", "No plot beats yet. Add one below to write alongside."),
        E("Outline.Saved", "章纲已保存", "プロット保存済み", "Outline saved")
    ];
}

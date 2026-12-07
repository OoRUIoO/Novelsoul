namespace Novelsoul;

/// <summary>Phase 8.5 (DSH-Task-20.5) interface strings: built-in Three Kingdoms ZH/JA showcase import.</summary>
internal static partial class Strings
{
    private static IEnumerable<Entry> Task20_5Entries()
    {
        yield return E("W.ShowcaseMenu",
            "导入内置示范书（三国演义 中/日版）",
            "内蔵サンプル小説を導入（三国志演義 中/日版）",
            "Import built-in showcase (Three Kingdoms ZH/JA)");
        yield return E("W.ShowcaseImportBoth",
            "同时导入中、日双语示范书",
            "中・日両版をまとめて導入",
            "Import both Chinese & Japanese editions");
        yield return E("W.ShowcaseImportZh",
            "导入中文版《三国演义 · 群雄逐鹿》",
            "中国語版『三国演义 · 群雄逐鹿』を導入",
            "Import Chinese edition (Three Kingdoms)");
        yield return E("W.ShowcaseImportJa",
            "导入日文版『三国志演義 · 群雄割拠』",
            "日本語版『三国志演義 · 群雄割拠』を導入",
            "Import Japanese edition (Sangokushi Engi)");
        yield return E("W.ShowcaseCaption",
            "内置示范书",
            "内蔵サンプル小説",
            "Built-in Showcase");
        yield return E("W.ShowcaseImported",
            "已导入示范书：《{0}》",
            "サンプル小説『{0}』を導入しました",
            "Imported showcase novel: \"{0}\"");
        yield return E("W.ShowcaseImportedBoth",
            "已导入 {0} 本内置示范书（已在书架的书籍保持不变）。",
            "内蔵サンプル小説を {0} 冊導入しました（既存の書籍はそのまま保持）。",
            "Imported {0} built-in showcase novel(s) (existing books kept untouched).");
        yield return E("W.ShowcaseExistsLocated",
            "书架中已有《{0}》，已为你直接定位（未覆盖你的修改）。",
            "本棚に『{0}』が既に存在するため、上書きせず選択しました。",
            "\"{0}\" is already on the shelf; selected without overwriting your edits.");
        yield return E("W.ShowcaseBothExist",
            "中、日两本示范书均已在书架中，已定位至《{0}》（未覆盖现有内容）。",
            "中・日両版のサンプル小説は既に本棚にあります。『{0}』を選択しました（上書きなし）。",
            "Both showcase editions are already on the shelf; selected \"{0}\" without overwriting.");
        yield return E("W.ShowcaseImportFailed",
            "导入内置示范书失败：{0}",
            "サンプル小説の導入に失敗しました：{0}",
            "Failed to import built-in showcase: {0}");
    }
}

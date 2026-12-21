using System.IO;
using System.Windows;
using System.Windows.Controls;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

internal static partial class Program
{
    private static void RunTask23WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task-23 window checks");

        string wndRoot = Path.Combine(root, "task23-window");
        var store = new BookStore(wndRoot);

        var ch = new Entry
        {
            Kind = MemoModel.ChapterKind,
            Title = "第一章 雪夜",
            Text = "林清霜在古刹屋檐下避雪，手中握着半块玉佩。"
        };
        var bookA = new Book
        {
            Title = "雪夜玉佩",
            Entries = new() { ch }
        };
        KbType roleType = CharacterModel.EnsureRoleType(bookA);
        KbField summaryField = CharacterModel.EnsureBaseField(roleType, RoleFields.Summary, "简介", KbFieldKind.Multiline);
        bookA.EnsureKnowledge().Cards.Add(new KbCard
        {
            TypeId = roleType.Id,
            Title = "林清霜",
            Faction = "玄霜阁",
            Sources = new() { new KbSource { EntryId = ch.Id, Kind = ch.Kind, Title = ch.Title, Text = "林清霜在古刹屋檐下避雪" } },
            Values = new() { new KbValue { FieldId = summaryField.Id, Text = "玄霜阁弟子。" } }
        });
        MemoModel.New(bookA, "玄霜玉佩", "共有两半，合璧可启密室。");
        Memo tableMemo = MemoModel.New(bookA, "第一章·漫剧分镜", "分镜概览");
        tableMemo.Structure = new CodexStructure
        {
            Kind = CodexTemplateKind.StatTable,
            Columns = new() { "镜号", "景别", "画面描述" },
            Rows = new() { new() { "1", "特写", "雪夜古刹屋檐下的半块玉佩。" } }
        };

        var emptyBook = new Book
        {
            Title = "空白测试书",
            Entries = new() { new Entry { Kind = MemoModel.ChapterKind, Title = "序", Text = "只有正文，无设定。" } }
        };

        store.Save(bookA);
        store.Save(emptyBook);

        var wnd = new WriterWindow(store) { Width = 1100, Height = 720, ShowInTaskbar = false };
        wnd.Show();
        Settle(wnd);

        try
        {
            SelectBook(wnd, bookA.Id);
            Settle(wnd);

            // 1. Open via WriterWindow menu command
            wnd.OpenAiDatasetExportWindow();
            Settle(wnd);
            AiDatasetExportWindow? expWin = wnd.ActiveAiDatasetExportWindow;
            Check(expWin != null && expWin.IsVisible && expWin.BookId == bookA.Id,
                "Task23: OpenAiDatasetExportWindow opens non-modal window bound to active book");

            if (expWin != null)
            {
                // 2. Verify initial ShareGPT preview and counts
                Check(expWin.ExportButton.IsEnabled && expWin.PreviewBox.Text.Contains("\"conversations\""),
                    "Task23: ShareGPT format selected by default with live preview");

                // 3. Switch to Alpaca and toggle category checkboxes
                expWin.AlpacaRadio.IsChecked = true;
                Settle(wnd);
                Check(expWin.PreviewBox.Text.Contains("\"instruction\""),
                    "Task23: switching to Alpaca updates preview live");

                expWin.CharactersCheck.IsChecked = false;
                expWin.RelationsCheck.IsChecked = false;
                expWin.CodexCheck.IsChecked = false;
                expWin.VisualCheck.IsChecked = false;
                expWin.ProvenanceCheck.IsChecked = false;
                Settle(wnd);
                Check(!expWin.ExportButton.IsEnabled && expWin.NoSamplesWarningText.Visibility == Visibility.Visible,
                    "Task23: unchecking all categories disables Export button and shows warning");

                expWin.CharactersCheck.IsChecked = true;
                expWin.CodexCheck.IsChecked = true;
                Settle(wnd);

                // 4. Export JSONL + Modelfile to isolated directory
                string exportFile = Path.Combine(wndRoot, "out", "snow-alpaca.jsonl");
                bool exported = expWin.ExportToPath(exportFile, out string? err);
                string mfFile = Path.Combine(wndRoot, "out", "Modelfile");
                Check(exported && err == null && File.Exists(exportFile) && File.Exists(mfFile),
                    "Task23: ExportToPath writes both JSONL and Modelfile cleanly");

                // 5. Three-language switching check
                L.ClearMissingKeys();
                L.Set("ja-JP");
                Settle(wnd);
                string jaTitle = expWin.Title;
                L.Set("en-US");
                Settle(wnd);
                string enTitle = expWin.Title;
                L.Set("zh-CN");
                Settle(wnd);
                Check(jaTitle != enTitle && L.MissingKeys.Count == 0,
                    "Task23: AiDatasetExportWindow switches 3 languages with zero missing keys");
            }

            // 6. Switching to empty book closes old window; opening on empty book disables Export
            SelectBook(wnd, emptyBook.Id);
            Settle(wnd);
            Check(wnd.ActiveAiDatasetExportWindow == null,
                "Task23: switching book closes active AiDatasetExportWindow");

            wnd.OpenAiDatasetExportWindow();
            Settle(wnd);
            AiDatasetExportWindow? emptyWin = wnd.ActiveAiDatasetExportWindow;
            Check(emptyWin != null && !emptyWin.ExportButton.IsEnabled &&
                  emptyWin.NoSamplesWarningText.Visibility == Visibility.Visible,
                "Task23: empty book opens with Export disabled and friendly warning");

            // 7. AiSettingsDialog entry button check
            var aiSettings = new AiSettings();
            bool callbackTriggered = false;
            var settingsDlg = new AiSettingsDialog(aiSettings, new OllamaClient(), Path.Combine(wndRoot, "ai.json"),
                openDatasetExport: () => callbackTriggered = true);
            Check(settingsDlg.ExportDatasetButton.Visibility == Visibility.Visible,
                "Task23: AiSettingsDialog shows ExportDatasetButton when callback is provided");
            settingsDlg.ExportDatasetButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(callbackTriggered, "Task23: clicking AiSettingsDialog ExportDatasetButton invokes dataset export callback");
            settingsDlg.Close();

            // 8. CodexWindow & CodexStatTableEditor copy/export buttons check
            SelectBook(wnd, bookA.Id);
            Settle(wnd);

            wnd.OpenCodexWindow(tableMemo.Id);
            Settle(wnd);
            CodexWindow? codexWin = wnd.ActiveCodexWindow;
            Check(codexWin != null && codexWin.IsVisible, "CodexWindow opens for storyboard table memo");
            if (codexWin != null)
            {
                Check(codexWin.CopyTextButton.Visibility == Visibility.Visible &&
                      codexWin.ExportTxtButton.Visibility == Visibility.Visible &&
                      codexWin.StatTableEditor.Visibility == Visibility.Visible &&
                      codexWin.StatTableEditor.CopyTableButton.IsEnabled &&
                      codexWin.StatTableEditor.ExportTxtButton.IsEnabled &&
                      codexWin.StatTableEditor.ExportCsvButton.IsEnabled,
                    "CodexWindow & StatTableEditor expose copy/export buttons for storyboard tables");

                codexWin.CopyTextButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(wnd);
                Check(!string.IsNullOrWhiteSpace(codexWin.StatusText.Text),
                    "CodexWindow: CopyTextButton triggers status feedback without throwing");
                codexWin.Close();
                Pump();
            }
        }
        finally
        {
            wnd.Close();
            Pump();
        }
    }
}

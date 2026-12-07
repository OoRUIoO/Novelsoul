using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Novelsoul;

namespace NovelsoulWindowChecks;

internal static partial class Program
{
    private static void RunUserDeleteAndExitChecks()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "test-data", "user-delete-" + Guid.NewGuid().ToString("N"));
        var store = new BookStore(root);
        store.CheckWritable();
        Check(!Directory.EnumerateFileSystemEntries(root).Any(), "trial shelf supports create, update and readback and stays empty");
        var trialWindow = OpenWindow(store);
        SetPrivateField(trialWindow, "ask", (Func<string,string,string?>)((_, _) => "试用第一本书"));
        try
        {
            InvokePrivate(trialWindow, "NewBook");
            var created = store.Load(new List<string>()).Single();
            Check(created.Title == "试用第一本书", "first book created through the empty writer window reopens from disk");
            trialWindow.Close();
            store.Delete(created);
        }
        finally { if (trialWindow.IsVisible) trialWindow.Close(); }
        var legacy = new Entry { Kind = "设定·地点", Title = "旧港口", Text = "旧便签正文" };
        var book = new Book { Title = "删除与退出回归", Entries = { new Entry { Title = "第一章", Text = "正文" }, legacy } };
        var card = CharacterModel.Create(book, "测试人物");
        store.Save(book);
        var sourceRoot = Path.Combine(root, "original");
        var original = new BookStore(Path.Combine(sourceRoot, "Books"));
        original.Save(book);
        var portableRoot = Path.Combine(root, "portable");
        var portable = new BookStore(App.PreparePortableShelf(sourceRoot, portableRoot));
        var copy = BookStore.ReadBackup(portable.PathFor(book));
        copy.Title = "Portable edit";
        portable.Save(copy);
        App.PreparePortableShelf(sourceRoot, portableRoot);
        Check(BookStore.ReadBackup(portable.PathFor(book)).Title == copy.Title &&
            BookStore.ReadBackup(original.PathFor(book)).Title == book.Title,
            "portable launcher copies the shelf once and keeps edits across launches");
        var window = OpenWindow(store);
        SetPrivateField(window, "notice", (Action<string,string>)((message, caption) => { lastNotice = message; lastNoticeCaption = caption; }));
        try
        {
            var panel = Field<MemoPanel>(window, "memoPanel");
            var live = panel.CurrentBook!;
            SetTools(window, true);
            window.Width = 760;
            window.Height = 520;
            RaiseClick(Field<Button>(window, "characterTab"));
            var rail = Field<CharacterPanel>(window, "characterHost");
            rail.CharacterList.SelectedIndex = 0;
            Settle(window);
            var buttonPoint = rail.DeleteButton.TranslatePoint(new Point(rail.DeleteButton.ActualWidth / 2,
                rail.DeleteButton.ActualHeight / 2), window);
            var hit = window.InputHitTest(buttonPoint) as DependencyObject;
            Check(rail.DeleteButton.IsVisible && rail.DeleteButton.IsEnabled && hit != null &&
                (hit == rail.DeleteButton || rail.DeleteButton.IsAncestorOf(hit)),
                "the delete-role button is visible and hit-testable at the minimum window size");
            Check(rail.CharacterList.ActualHeight >= 40, "the minimum window still shows selectable character rows above deletion");
            Check(rail.CharacterList.ContextMenu is { Items.Count: 2 },
                "the character list exposes view and delete actions in its context menu");
            RaiseClick(Field<Button>(window, "memoTab"));
            SelectMemo(panel, legacy.Id);
            panel.MemoBodyBox.Text = string.Join("\n", Enumerable.Range(1, 25).Select(i => "长便签第" + i + "行内容"));
            Settle(window);
            var memoDelete = Field<Button>(panel, "deleteButton");
            var memoDeletePoint = memoDelete.TranslatePoint(new Point(memoDelete.ActualWidth / 2,
                memoDelete.ActualHeight / 2), window);
            var memoHit = window.InputHitTest(memoDeletePoint) as DependencyObject;
            Check(memoDelete.IsVisible && memoDelete.IsEnabled && memoHit != null &&
                (memoHit == memoDelete || memoDelete.IsAncestorOf(memoHit)),
                "the memo delete button stays visible and hit-testable with long text at the minimum window size");
            Check(panel.MemoList.ContextMenu is { Items.Count: >= 1 },
                "the memo list exposes delete/restore in its context menu");
            panel.MemoBodyBox.Text = "旧便签正文";
            panel.FlushNow();
            InvokePrivate(window, "ExpandNavigation");
            Check(Field<bool>(window, "toolsCollapsed") && !Field<bool>(window, "navCollapsed"),
                "narrow-window navigation remains reachable by folding the tools");
            window.Width = 1150;
            window.Height = 760;
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "memoTab"));
            SelectMemo(panel, legacy.Id);
            panel.MemoBodyBox.Text = "删除前最后输入";
            panel.ConfirmHook = _ => true;
            RaiseClick(Field<Button>(panel, "deleteButton"));
            Check(MemoModel.List(live, "").Count == 0 && panel.MemoList.Items.Count == 0 && panel.MemoBodyBox.Text == "",
                "deleting the last legacy memo clears its editor and active list");
            Check(live.Entries.Single(e => e.Id == legacy.Id).Text == "删除前最后输入" &&
                  MemoModel.ListDeleted(BookStore.ReadBackup(store.PathFor(live)), "").Single().Id == legacy.Id,
                "legacy memo deletion persists without losing its original ID, kind or newest text");
            var active = MemoModel.New(live, "仍在使用", "活动便签");
            store.Save(live);
            RaiseClick(Field<Button>(panel, "deletedButton"));
            Check(panel.MemoList.Items.Count == 1 && MemoModel.ListDeleted(live, "").All(row => row.Id != active.Id),
                "deleted view excludes active memos and nondeleted legacy entries");
            SelectMemo(panel, legacy.Id);
            RaiseClick(Field<Button>(panel, "deleteButton"));
            Check(panel.MemoList.Items.Count == 0 && panel.MemoBodyBox.Text == "" &&
                  MemoModel.List(BookStore.ReadBackup(store.PathFor(live)), "").Count(row => row.Id == legacy.Id) == 1,
                "restoring a legacy memo empties trash without creating a duplicate");
            RaiseClick(Field<Button>(panel, "deletedButton"));

            // Exercise the actual host modal callback and its finally block, not just a standalone
            // character window. Make disk unwritable after opening to catch unnecessary saves.
            FileStream? locked = null;
            try
            {
                Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                {
                    var form = Application.Current.Windows.OfType<CharacterWindow>().Single();
                    form.BeginEdit();
                    Check(!form.HasUnsavedChanges, "entering character edit without typing stays clean");
                    locked = new FileStream(store.PathFor(live), FileMode.Open, FileAccess.Read, FileShare.None);
                    form.Close();
                }));
                InvokePrivate(window, "OpenCharacterEditor", card.Id);
                Check(!(bool)SetPrivateFieldGet(window, "dirty")! && (bool)InvokePrivate(window, "Save")!,
                    "closing an unchanged character modal does not dirty or resave a locked book");
                bool closed = false;
                window.Closed += (_, _) => closed = true;
                lastNotice = null;
                window.Close();
                Check(closed && lastNotice == null, "main window exits after unchanged character edit even when storage is locked");
            }
            finally { locked?.Dispose(); }

            var formForDelete = new CharacterWindow(live, card.Id) { ConfirmDelete = _ => true, SaveRequested = () => SaveOrError(store, live) };
            try
            {
                using (var blocked = new FileStream(store.PathFor(live), FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    RaiseClick(Field<Button>(formForDelete, "deleteButton"));
                    Check(live.Knowledge!.FindCard(card.Id) != null && Field<TextBlock>(formForDelete, "statusText").Text.Length > 0,
                        "failed character deletion retains the character and reports its storage error");
                }
                RaiseClick(Field<Button>(formForDelete, "deleteButton"));
                Check(BookStore.ReadBackup(store.PathFor(live)).Knowledge!.FindCard(card.Id) == null,
                    "retrying character deletion after unlocking persists the removal");
            }
            finally { CloseWithoutPrompt(formForDelete); }
        }
        finally { window.Close(); }

        // A real failed save still blocks closing and identifies the actual error and destination.
        var failedWindow = OpenWindow(store);
        failedWindow.ChooseRecoveryFolder = message => { lastNotice = message; return null; };
        SetPrivateField(failedWindow, "notice", (Action<string,string>)((message, _) => lastNotice = message));
        try
        {
            var live = Field<MemoPanel>(failedWindow, "memoPanel").CurrentBook!;
            Field<TextBox>(failedWindow, "editor").Text = "必须保留的未保存正文";
            using (var blocked = new FileStream(store.PathFor(live), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                lastNotice = null;
                var notes = Field<MemoPanel>(failedWindow, "memoPanel");
                SelectMemo(notes, legacy.Id);
                notes.MemoBodyBox.Text = "未保存便签";
                InvokePrivate(failedWindow, "OpenMapEditor");
                var map = Application.Current.Windows.OfType<MapEditorWindow>().Single(w => w.Owner == failedWindow);
                Check(map.IsVisible && notes.HasUnsavedChanges, "map opens while a memo save is blocked");
                map.Close();
                failedWindow.Close();
                Check(failedWindow.IsVisible && Field<TextBox>(failedWindow, "editor").Text == "必须保留的未保存正文" &&
                      lastNotice?.Contains(store.Root) == true,
                    "real failed saves keep the window and manuscript, with the storage destination in the error");
                failedWindow.ChooseRecoveryFolder = _ => root;
                failedWindow.Close();
                string file = Directory.GetFiles(root, live.Id.ToString("N") + ".json", SearchOption.AllDirectories)
                    .Single(path => path.Contains("Novelsoul-Recovery-"));
                var recovered = BookStore.ReadBackup(file);
                Check(!failedWindow.IsVisible && recovered.Entries.Any(e => e.Text == "必须保留的未保存正文") &&
                    recovered.Entries.Single(e => e.Id == legacy.Id).Text == "未保存便签",
                    "exit recovers both drafts and closes while the original is locked");
            }
        }
        finally { failedWindow.Close(); }

        var panelBook = new Book { Title = "列表删除角色" };
        var a = CharacterModel.Create(panelBook, "同名人物");
        var b = CharacterModel.Create(panelBook, "同名人物");
        store.Save(panelBook);
        var characters = new CharacterPanel { SaveRequested = () => SaveOrError(store, panelBook) };
        characters.SetBook(panelBook);
        int opens = 0;
        characters.OpenCharacter = _ => opens++;
        Check(!characters.DeleteButton.IsEnabled, "role list deletion is disabled without selection");
        characters.CharacterList.SelectedIndex = 0;
        Check(characters.DeleteButton.IsEnabled && opens == 0, "selecting a role exposes deletion without opening a modal");
        RaiseClick(characters.OpenButton);
        Check(opens == 1, "the explicit role view action opens the selected character");
        characters.ConfirmHook = _ => false;
        RaiseClick(characters.DeleteButton);
        Check(panelBook.Knowledge!.Cards.Count == 2, "cancelling list deletion keeps both same-named characters");
        characters.ConfirmHook = _ => true;
        using (var blocked = new FileStream(store.PathFor(panelBook), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            RaiseClick(characters.DeleteButton);
            Check(panelBook.Knowledge!.Cards.Count == 2 && characters.DeleteButton.IsEnabled,
                "failed list deletion rolls back and remains retryable");
        }
        RaiseClick(characters.DeleteButton);
        Check(BookStore.ReadBackup(store.PathFor(panelBook)).Knowledge!.Cards.Count == 1 && characters.CharacterList.Items.Count == 1,
            "list deletion removes only the selected ID and persists immediately");
        var kept = panelBook.Knowledge!.Cards.Single();
        var referrer = CharacterModel.Create(panelBook, "引用者");
        CharacterModel.AddRelation(panelBook.Knowledge, referrer, kept, "友人");
        store.Save(panelBook);
        characters.ReloadFromBook();
        characters.Select(kept.Id);
        RaiseClick(characters.DeleteButton);
        Check(panelBook.Knowledge.FindCard(kept.Id) != null && panelBook.Knowledge.Cards.Count == 2,
            "list deletion explains and preserves a role referenced by another role");
        characters.SetBook(null);
        Check(!characters.DeleteButton.IsEnabled && !characters.OpenButton.IsEnabled,
            "clearing the book disables both character actions");

        // End-to-end: edit and save a character, close the modal, then exit the main window.
        var editShelf = new BookStore(Path.Combine(root, "char-save-exit"));
        var editBook = new Book { Title = "角色保存后退出", Entries = { new Entry { Title = "第一章", Text = "初始正文" } } };
        var editCard = CharacterModel.Create(editBook, "原始人物");
        editShelf.Save(editBook);
        var editWindow = OpenWindow(editShelf);
        string? editNotice = null;
        SetPrivateField(editWindow, "notice", (Action<string, string>)((message, _) => editNotice = message));
        try
        {
            Field<TextBox>(editWindow, "editor").Text = "保存角色后仍应保留的正文";
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                var form = Application.Current.Windows.OfType<CharacterWindow>().Single();
                form.BeginEdit();
                form.NameBox.Text = "已改名人物";
                form.SummaryBox.Text = "已更新简介";
                RaiseClick(Field<Button>(form, "saveButton"));
                form.Close();
            }));
            InvokePrivate(editWindow, "OpenCharacterEditor", editCard.Id);
            editWindow.Close();
            var reopened = BookStore.ReadBackup(editShelf.PathFor(editBook));
            var reopenedCard = reopened.Knowledge!.FindCard(editCard.Id)!;
            var summaryField = CharacterModel.RoleField(reopened.Knowledge, reopenedCard, RoleFields.Summary);
            Check(!editWindow.IsVisible && editNotice == null &&
                  reopened.Entries[0].Text == "保存角色后仍应保留的正文" &&
                  reopenedCard.Title == "已改名人物" &&
                  CharacterModel.ReadText(reopenedCard, summaryField) == "已更新简介",
                "editing and saving a character persists both character and manuscript across main window exit");
        }
        finally { if (editWindow.IsVisible) editWindow.Close(); }

        // Storage resilience: read-only .bak does not block saving, and failed saves leave no .tmp files.
        string bakPath = editShelf.PathFor(editBook) + ".bak";
        editBook.Title = "只读备份测试";
        editShelf.Save(editBook);
        File.SetAttributes(bakPath, File.GetAttributes(bakPath) | FileAttributes.ReadOnly);
        try
        {
            editBook.Entries[0].Text = "覆盖只读备份成功";
            editShelf.Save(editBook);
            Check(BookStore.ReadBackup(editShelf.PathFor(editBook)).Entries[0].Text == "覆盖只读备份成功",
                "saving succeeds even when the existing .bak file was marked read-only");
        }
        finally
        {
            if (File.Exists(bakPath)) File.SetAttributes(bakPath, File.GetAttributes(bakPath) & ~FileAttributes.ReadOnly);
        }
        bool threw = false;
        using (var lockedFile = new FileStream(editShelf.PathFor(editBook), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { editShelf.Save(editBook); }
            catch (IOException) { threw = true; }
        }
        Check(threw && Directory.GetFiles(editShelf.Root, "*.tmp").Length == 0,
            "a failed save cleans up its temporary file without leaving orphaned .tmp artifacts");
    }
}

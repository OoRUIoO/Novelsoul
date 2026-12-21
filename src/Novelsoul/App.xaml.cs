using System.Threading;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using static Novelsoul.Localization;

namespace Novelsoul;
public partial class App : Application
{
    private Mutex? gate;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        EnsureLoaded();
        gate = new Mutex(true, "Local\\Novelsoul.Writer.v1", out bool first);
        if (!first) { MessageBox.Show(T("App.AlreadyRunning"), T("W.Brand")); Shutdown(); return; }
        try
        {
            // --data <folder> keeps a package run away from the real shelf; anything else uses the default location.
            string? root = null;
            for (int index = 0; index + 1 < e.Args.Length; index++)
            {
                if (string.Equals(e.Args[index], "--data", StringComparison.OrdinalIgnoreCase)) root = e.Args[index + 1];
                if (string.Equals(e.Args[index], "--portable-shelf", StringComparison.OrdinalIgnoreCase))
                    root = PreparePortableShelf(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Novelsoul"), e.Args[index + 1]);
                if (string.Equals(e.Args[index], "--trial-shelf", StringComparison.OrdinalIgnoreCase))
                {
                    root = SelectTrialShelf(e.Args[index + 1]);
                    if (root == null) { Shutdown(); return; }
                }
            }
            if (root is null)
            {
                string exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
                if (File.Exists(Path.Combine(exeDir, "portable.mode")))
                {
                    string portableBooks = Path.Combine(exeDir, "Books");
                    try
                    {
                        Directory.CreateDirectory(portableBooks);
                        new BookStore(portableBooks).CheckWritable();
                        root = portableBooks;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Unzipped into a write-protected folder: fall back safely to %LOCALAPPDATA%\Novelsoul\Books.
                    }
                }
            }
            var store = root is null ? new BookStore() : new BookStore(root);
            if (!store.TryCheckWritable(out string? writeErr))
            {
                MessageBox.Show(T("App.ShelfNotWritable", store.Root, writeErr ?? ""), T("W.Brand"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                Shutdown();
                return;
            }
            MainWindow = new WriterWindow(store);
            MainWindow.Show();
        }
        catch (Exception ex) { MessageBox.Show(T("App.StartupFailed", ex.Message), T("W.Brand")); Shutdown(); }
    }
    private static string? SelectTrialShelf(string defaultRoot)
    {
        const string key = @"HKEY_CURRENT_USER\Software\Novelsoul";
        string root = Registry.GetValue(key, "TrialShelf", null) as string ?? defaultRoot;
        bool selected = false;
        while (true)
        {
            try
            {
                new BookStore(root).CheckWritable();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (MessageBox.Show(T("W.ChooseTrialShelf", root, ex.Message), T("W.Brand"),
                        MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return null;
                var picker = new OpenFolderDialog { Title = T("W.TrialFolder") };
                if (picker.ShowDialog() != true) return null;
                root = Path.Combine(picker.FolderName, "Novelsoul-Trial", "Books");
                selected = true;
                continue;
            }
            if (selected) Registry.SetValue(key, "TrialShelf", root);
            return root;
        }
    }
    internal static string PreparePortableShelf(string source, string destination)
    {
        string books = Path.Combine(destination, "Books");
        if (Directory.Exists(books)) return books;
        string staging = destination + ".initializing-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(Path.Combine(staging, "Books"));
        foreach (string name in new[] { "Books", "Trash" })
        {
            string from = Path.Combine(source, name);
            if (!Directory.Exists(from)) continue;
            foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                string target = Path.Combine(staging, name, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
                File.SetAttributes(target, File.GetAttributes(target) & ~FileAttributes.ReadOnly);
            }
        }
        Directory.Move(staging, destination);
        return books;
    }
    protected override void OnExit(ExitEventArgs e) { gate?.Dispose(); base.OnExit(e); }
}

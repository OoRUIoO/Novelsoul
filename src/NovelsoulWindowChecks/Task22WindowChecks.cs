using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Novelsoul;

namespace NovelsoulWindowChecks;

internal static partial class Program
{
    private sealed class Task22MockHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(handler(request));
        }
    }

    private static void RunTask22WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task-22 window checks");

        // 1. Bug fix regression: switching to an unread chapter resets scroll & caret to top
        string bug1Root = Path.Combine(root, "task22-scroll-bug");
        var bug1Store = new BookStore(bug1Root);
        string longText1 = string.Join("\n", Enumerable.Range(1, 120).Select(i => $"第一章第{i}行正文内容，测试滚动条重置。"));
        string longText2 = string.Join("\n", Enumerable.Range(1, 120).Select(i => $"第二章第{i}行正文内容，应该从头开始阅读。"));
        var scrollBook = new Book
        {
            Title = "切章滚动测试",
            Entries =
            {
                new Entry { Kind = "章节", Title = "第一章", Text = longText1 },
                new Entry { Kind = "章节", Title = "第二章", Text = longText2 }
            }
        };
        bug1Store.Save(scrollBook);

        var wnd = new WriterWindow(bug1Store) { Width = 1100, Height = 700, ShowInTaskbar = false };
        wnd.Show();
        Pump();
        try
        {
            var shelf = Field<ListBox>(wnd, "shelf");
            shelf.SelectedItem = scrollBook;
            Pump();

            var chapters = Field<ListBox>(wnd, "chapters");
            chapters.SelectedIndex = 0;
            Pump();

            var editor = Field<TextBox>(wnd, "editor");
            var viewer = FindVisualDescendant<ScrollViewer>(editor);
            Check(viewer != null, "Task22-Bug1: editor ScrollViewer exists");
            if (viewer != null)
            {
                editor.CaretIndex = editor.Text.Length;
                viewer.ScrollToVerticalOffset(Math.Max(100, viewer.ScrollableHeight));
                Pump();
                double ch1Scrolled = viewer.VerticalOffset;
                Check(ch1Scrolled > 20, "Task22-Bug1: chapter 1 scrolled near bottom");

                chapters.SelectedIndex = 1;
                Pump();
                Pump();
                Check(viewer.VerticalOffset == 0 && editor.CaretIndex == 0,
                    "Task22-Bug1: switching to unread chapter 2 resets scroll and caret to top");

                chapters.SelectedIndex = 0;
                Pump();
                Pump();
                Check(viewer.VerticalOffset > 20,
                    "Task22-Bug1: switching back to chapter 1 still restores saved scroll position");
            }

            // 2. Bug fix regression: MemoPanel has horizontal GridSplitter for resizing list & editor
            var memoPanel = Field<MemoPanel>(wnd, "memoPanel");
            var splitter = FindVisualDescendant<GridSplitter>(memoPanel);
            Check(splitter != null && splitter.ResizeDirection == GridResizeDirection.Rows && memoPanel.RowDefinitions.Count >= 5,
                "Task22-Bug2: MemoPanel includes horizontal GridSplitter between list and editor");
        }
        finally
        {
            wnd.Close();
            Pump();
        }

        // 3. Bug fix regression: CharacterGraphWindow Fit keeps nodes inside surfaceHost without clipping
        Book showcase = BuiltInShowcaseBooks.CreateChinese();
        var graphWin = new CharacterGraphWindow(showcase, null) { Width = 1020, Height = 680, ShowInTaskbar = false };
        graphWin.Show();
        Pump();
        Pump();
        try
        {
            GraphSurface surface = graphWin.Surface;
            var host = surface.Parent as FrameworkElement;
            surface.Fit();
            Pump();
            Check(!surface.ClipToBounds && host != null && host.ClipToBounds,
                "Task22-Bug3: GraphSurface lets surfaceHost clip cleanly without local bounds clipping");
            if (host != null && host.ActualWidth > 100 && host.ActualHeight > 100)
            {
                bool allInView = true;
                foreach (Guid id in surface.VisibleNodes)
                {
                    Rect r = surface.NodeRect(id);
                    Point tl = surface.RenderTransform.Transform(r.TopLeft);
                    Point br = surface.RenderTransform.Transform(r.BottomRight);
                    if (tl.X < -2 || tl.Y < -2 || br.X > host.ActualWidth + 2 || br.Y > host.ActualHeight + 2)
                    {
                        allInView = false;
                        break;
                    }
                }
                Check(allInView, "Task22-Bug3: all 22 Three Kingdoms nodes fit inside CharacterGraphWindow host viewport");
            }
        }
        finally
        {
            graphWin.Close();
            Pump();
        }

        // 4. AiMapPlanWindow offline mock
        string mapPlanPayload = JsonSerializer.Serialize(new
        {
            message = new
            {
                content = """
                    {
                      "world_style": "continent",
                      "summary": "测试大陆",
                      "regions": [{"name":"草原","terrain":"grass","x":0.5,"y":0.5,"radius":0.25}],
                      "rivers": [{"name":"清河","points":[{"x":0.2,"y":0.2},{"x":0.8,"y":0.8}]}],
                      "roads": [],
                      "markers": [{"name":"王城","kind":"City","x":0.5,"y":0.5,"notes":"都城"}]
                    }
                    """
            },
            done = true
        });
        using var mapClient = new OllamaClient(new Task22MockHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(mapPlanPayload, Encoding.UTF8, "application/json")
            }));
        NovelMap? appliedMap = null;
        var mapWin = new AiMapPlanWindow(showcase, mapClient, () => new AiSettings())
        {
            ApplyRequested = (m, _) => { appliedMap = m; return true; }
        };
        mapWin.Show();
        mapWin.PromptBox.Text = "东方大陆王城";
        bool mapOk = mapWin.GeneratePlanAsync().GetAwaiter().GetResult();
        Pump();
        mapWin.RerollTerrain();
        Pump();
        bool applyOk = mapWin.ConfirmApply();
        Pump();
        Check(mapOk && applyOk && appliedMap != null && TerrainRules.Problem(appliedMap.Terrain) == null,
            "Task22: AiMapPlanWindow generates, rerolls, and applies valid procedural NovelMap");

        // 5. AiAskBookWindow offline mock
        string streamNdjson =
            "{\"message\":{\"content\":\"诸葛亮隐居在\"},\"done\":false}\n" +
            "{\"message\":{\"content\":\"隆中卧龙岗 [1]。\"},\"done\":true}\n";
        using var ragClient = new OllamaClient(new Task22MockHandler(req =>
        {
            if (req.RequestUri?.AbsolutePath == "/api/embed")
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(streamNdjson, Encoding.UTF8, "application/x-ndjson")
            };
        }));
        RagHit? jumpedHit = null;
        var askWin = new AiAskBookWindow(showcase, ragClient, () => new AiSettings { EmbeddingModel = "" })
        {
            JumpToSourceRequested = h => jumpedHit = h
        };
        askWin.Show();
        AiAskBookResult? askRes = askWin.AskQuestionAsync("诸葛亮隐居在哪里？").GetAwaiter().GetResult();
        Pump();
        Check(askRes != null && askRes.Success && askWin.CurrentHits.Count > 0,
            "Task22: AiAskBookWindow streams answer and populates source citations");
        if (askWin.CurrentHits.Count > 0)
        {
            askWin.JumpToSourceRequested?.Invoke(askWin.CurrentHits[0]);
            Check(jumpedHit != null, "Task22: AiAskBookWindow source citation triggers jump callback");
        }
        askWin.CloseAndCancel();
        Pump();

        // 6. AiConsistencyWindow offline mock
        string consPayload = JsonSerializer.Serialize(new
        {
            message = new
            {
                content = """
                    {
                      "issues": [
                        {
                          "category": "timeline",
                          "severity": "medium",
                          "title": "时间线疑点",
                          "explanation": "测试矛盾说明",
                          "chapter_quote": "玄德",
                          "conflicting_fact": "年表设定",
                          "suggestion": "核对年份"
                        }
                      ]
                    }
                    """
            },
            done = true
        });
        using var consClient = new OllamaClient(new Task22MockHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(consPayload, Encoding.UTF8, "application/json")
            }));
        Entry firstCh = showcase.Entries.First(e => e.Kind == "章节");
        string originalChapterText = firstCh.Text;
        var consWin = new AiConsistencyWindow(showcase, firstCh, consClient, () => new AiSettings());
        consWin.Show();
        AiConsistencyCheckResult? consRes = consWin.StartCheckAsync().GetAwaiter().GetResult();
        Pump();
        Check(consRes != null && consRes.Success && consWin.Issues.Count == 1 && firstCh.Text == originalChapterText,
            "Task22: AiConsistencyWindow checks chapter without modifying manuscript text");
        consWin.CloseAndCancel();
        Pump();
    }

    private static T? FindVisualDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            T? nested = FindVisualDescendant<T>(child);
            if (nested != null) return nested;
        }
        return null;
    }
}

using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ClearDesk.Desktop;

internal static class ResultLinksProbe
{
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>(); Window? window = null; ResultLinkBrowser? browser = null;
        var server = new TcpListener(IPAddress.Loopback, 0); using var lifetime = new CancellationTokenSource();
        void Check(bool value, string label) { if (!value) throw new InvalidOperationException(label); checks.Add(label); }
        async Task Wait(Func<bool> ready)
        { for (var n = 0; n < 300 && !ready(); n++) await Task.Delay(50); Check(ready(), "browser phase reached"); }
        void Capture(FrameworkElement element, string name)
        {
            element.UpdateLayout(); var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
        }
        try
        {
            var file = Path.Combine(output, "文件 (final).txt"); File.WriteAllText(file, "result fixture");
            var text = $"文件已生成：[打开报告](<{file}>)。\n来源：[示例网页](https://example.com/a_(b))。\nhttps://example.com/help。\n`{file}`\n普通文字可选择和复制。";
            var parts = ResultLinks.Read(text);
            Check(parts.Count(p => p.Link is not null) == 4, "markdown, spaced local path, balanced URL and inline path recognized");
            Check(parts.Single(p => p.Text == "打开报告").Link!.Address == file, "label preserves full local destination");
            Check(parts.Single(p => p.Text == "示例网页").Link!.Address.EndsWith("a_(b)"), "balanced parentheses retained");
            Check(ResultLinks.Read("(https://example.com/test). ").First(p => p.Link is not null).Link!.Address == "https://example.com/test", "bare URL trims sentence punctuation and unmatched closing parenthesis");
            foreach (var unsafeAddress in new[] { "javascript:alert(1)", "data:text/html,bad", "shell:AppsFolder", "file://server/share/file.txt", "https://user:secret@example.com/", "ms-settings:privacy", "relative/file.txt" })
                Check(ResultLink.Parse(unsafeAddress) is null, "reject unsafe or ambiguous target: " + unsafeAddress.Split(':')[0]);
            Check(ResultLink.Parse(new Uri(file).AbsoluteUri)?.Address == file, "file URI round-trips Unicode and spaces");
            Check(ResultLinks.Read("```\nhttps://example.com/\n``` ").All(p => p.Link is null), "code blocks stay inert");
            Check(ResultLinks.Read("[bad](javascript:alert(1))").All(p => p.Link is null), "unsafe Markdown stays plain text");
            var view = new ResultMessageView { Text = text, FontSize = 14, Foreground = Brushes.White, Margin = new(20) };
            window = new Window { Width = 680, Height = 380, Background = new SolidColorBrush(Color.FromRgb(29, 32, 38)), Content = view, Title = "Aurora · 结果链接验收" };
            window.Show(); await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var links = ((Paragraph)view.Document.Blocks.FirstBlock).Inlines.OfType<Hyperlink>().ToArray();
            Check(links.Length == 4 && view.IsReadOnly && view.IsDocumentEnabled, "rendered readonly selectable text contains actionable hyperlinks");
            view.SelectAll(); Check(view.Selection.Text.Contains("打开报告") && !view.Selection.Text.Contains("]("), "copy text uses readable link labels");
            Check(ApplicationCommands.Copy.CanExecute(null, view) && !ApplicationCommands.Paste.CanExecute(null, view), "copy available while paste is disabled");
            string? action = null; ResultLink? target = null;
            view.InvokeLink = (link, verb) => { target = link; action = verb; return Task.CompletedTask; };
            links[0].RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));
            Check(action == "open" && target?.Address == file, "actual hyperlink click dispatches exact file");
            var webMenu = links[1].ContextMenu!;
            var items = webMenu.Items.OfType<MenuItem>().ToArray();
            Check(items.Select(i => i.Header?.ToString()).SequenceEqual(new[] { "在以下位置打开", "新标签页", "新窗口", "默认浏览器", "复制链接", "链接另存为…" }), "web context menu matches requested actions and grouping");
            foreach (var pair in new[] { (1, "tab"), (2, "window"), (3, "external"), (4, "copy"), (5, "save") })
            {
                items[pair.Item1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(action == pair.Item2 && target?.Address == "https://example.com/a_(b)", "context action dispatches " + pair.Item2);
            }
            var localItems = links[0].ContextMenu!.Items.OfType<MenuItem>().ToArray();
            Check(localItems.Select(i => i.Header?.ToString()).SequenceEqual(new[] { "打开", "打开所在文件夹", "复制链接", "链接另存为…" }), "local file offers open, location, copy and save");
            view.Selection.Select(view.Document.ContentStart, view.Document.ContentStart);
            Capture(window, "reply-links");
            webMenu.PlacementTarget = view; webMenu.IsOpen = true;
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (VisualTreeHelper.GetChildrenCount(webMenu) > 0 && VisualTreeHelper.GetChild(webMenu, 0) is FrameworkElement menuVisual) Capture(menuVisual, "link-menu");
            webMenu.IsOpen = false;
            var clipboard = Clipboard.GetDataObject(); view.InvokeLink = null;
            try { await view.DispatchAsync(ResultLink.Parse(file)!, "copy"); Check(Clipboard.GetText() == new Uri(file).AbsoluteUri, "real copy-link places usable file URI on clipboard"); }
            finally { if (clipboard is null) Clipboard.Clear(); else Clipboard.SetDataObject(clipboard, true); }
            server.Start(); var url = "http://127.0.0.1:" + ((IPEndPoint)server.LocalEndpoint).Port + "/";
            var serving = ServeAsync(server, lifetime.Token);
            var saved = Path.Combine(output, "saved.txt");
            await ResultMessageView.SaveToAsync(ResultLink.Parse(file)!, saved, default);
            Check(File.ReadAllText(saved) == "result fixture", "save-as copies actual local file bytes");
            await ResultMessageView.SaveToAsync(ResultLink.Parse(url)!, saved, default);
            Check(File.ReadAllText(saved).Contains("Result link fixture"), "save-as downloads actual HTTP response");
            var preserved = File.ReadAllBytes(saved);
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                try { await ResultMessageView.SaveToAsync(ResultLink.Parse(file)!, saved, cancelled.Token); throw new InvalidOperationException("expected cancellation"); }
                catch (OperationCanceledException) { }
            }
            Check(File.ReadAllBytes(saved).SequenceEqual(preserved) && !Directory.EnumerateFiles(output, "*.partial").Any(), "cancelled save preserves destination and removes partial download");
            try { await ResultMessageView.SaveToAsync(ResultLink.Parse(url + "missing")!, saved, default); throw new InvalidOperationException("expected HTTP failure"); }
            catch (System.Net.Http.HttpRequestException) { }
            Check(File.ReadAllBytes(saved).SequenceEqual(preserved) && !Directory.EnumerateFiles(output, "*.partial").Any(), "failed HTTP save preserves destination and cleans temporary data");
            browser = new(Path.Combine(output, "browser-profile")); browser.Show();
            await browser.AddTabAsync(url); await Wait(() => browser.Views[0].CoreWebView2.DocumentTitle == "Aurora result fixture");
            Check(!browser.Views[0].CoreWebView2.Settings.AreHostObjectsAllowed && !browser.Views[0].CoreWebView2.Settings.IsWebMessageEnabled && !browser.Views[0].CoreWebView2.Settings.IsPasswordAutosaveEnabled, "browser has no host bridge or password autosave");
            await browser.AddTabAsync(url + "second"); await Wait(() => browser.Views[1].CoreWebView2.DocumentTitle == "Aurora result fixture");
            Check(browser.TabCount == 2, "new tab retains first page");
            await ResultLinkBrowser.OpenAsync(url + "third", false); Check(browser.TabCount == 3, "new-tab action reuses current browser window");
            var before = Application.Current.Windows.OfType<ResultLinkBrowser>().Count();
            await ResultLinkBrowser.OpenAsync(url + "window", true);
            Check(Application.Current.Windows.OfType<ResultLinkBrowser>().Count() == before + 1, "new-window action creates distinct window");
            Check(await browser.Views[0].ExecuteScriptAsync("document.body.textContent") == "\"Result link fixture\"", "real WebView page content loaded");
            var navigationBlocked = false; var core = browser.Views[0].CoreWebView2;
            core.NavigationStarting += (_, args) => { if (args.Uri.StartsWith("file:")) navigationBlocked = args.Cancel; };
            core.Navigate(new Uri(file).AbsoluteUri); await Wait(() => navigationBlocked);
            Check(navigationBlocked, "browser blocks web-to-local file navigation");
            browser.Close(); Check(browser.IsClosed && browser.TabCount == 0, "window close releases all tabs"); browser = null;
            var closing = new ResultLinkBrowser(Path.Combine(output, "browser-profile")); closing.Show();
            var opening = closing.AddTabAsync(url); closing.Close(); await opening;
            Check(closing.IsClosed && closing.TabCount == 0, "closing during initialization cannot revive browser tabs");
            window.Close(); window = null;
            foreach (var other in Application.Current.Windows.OfType<ResultLinkBrowser>().ToArray()) other.Close();
            foreach (var mode in new[] { AgentVariant.Light, AgentVariant.Pro })
            {
                var data = Path.Combine(output, mode.ToString());
                var history = new ChatHistoryStore(data); history.Save([new("Aurora", text)]);
                var variants = new AgentVariantPreferences(data); variants.Select(mode);
                var screen = new ClearDesk.Core.ScreenArea(0, 0, 1200, 800);
                using var host = new WidgetHost(new TestMusicViewSource(), new DesktopLayer());
                var controller = new ClearDesk.Core.DesktopController(new(1, 0, []), screen, new StateStore(data, screen), host, new NoExternal());
                var main = new MainWindow(controller, host, new InputProbe.Planner(), screen, "", variants, history); window = main;
                main.Show(); main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(400);
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
                var body = Descendants(main.HistoryItems).OfType<ResultMessageView>().Single();
                Check(body.Text == text && ((Paragraph)body.Document.Blocks.FirstBlock).Inlines.OfType<Hyperlink>().Count() == 4, mode + " persisted chat rehydrates with actionable links");
                Check(history.Load().Single().Text == text, mode + " rendering preserves original transcript");
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(main.CapturePanel()));
                using (var stream = File.Create(Path.Combine(output, "chat-" + mode + ".png"))) encoder.Save(stream);
                main.Close(); window = null;
            }
            lifetime.Cancel(); server.Stop(); await serving;
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(checks));
            Application.Current.Shutdown(0);
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString());
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(checks));
            window?.Close(); browser?.Close(); lifetime.Cancel(); server.Stop(); Application.Current.Shutdown(1);
        }
    }

    private static async Task ServeAsync(TcpListener server, CancellationToken cancellation)
    {
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                using var client = await server.AcceptTcpClientAsync(cancellation);
                await using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                var request = await reader.ReadLineAsync(cancellation);
                while (await reader.ReadLineAsync(cancellation) is { Length: > 0 }) { }
                const string html = "<!doctype html><title>Aurora result fixture</title><body>Result link fixture</body>";
                var status = request?.Contains("/missing") == true ? "404 Not Found" : "200 OK";
                var bytes = Encoding.UTF8.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + Encoding.UTF8.GetByteCount(html) + "\r\nConnection: close\r\n\r\n" + html);
                await stream.WriteAsync(bytes, cancellation);
            }
        }
        catch (Exception error) when (cancellation.IsCancellationRequested && error is OperationCanceledException or SocketException or ObjectDisposedException) { }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index); yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
    private sealed class NoExternal : ClearDesk.Core.IExternalActions
    {
        public Task<string> ExecuteAsync(ClearDesk.Core.DesktopAction action, ClearDesk.Core.DesktopState state, ClearDesk.Core.ScreenArea screen, CancellationToken cancellation)
            => throw new InvalidOperationException("No external actions in result-link probe.");
    }
}

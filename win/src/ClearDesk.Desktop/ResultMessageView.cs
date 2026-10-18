using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace ClearDesk.Desktop;

public sealed class ResultMessageView : RichTextBox
{
    private static readonly ResourceDictionary LinkResources = new() { Source = new Uri("/Aurora;component/ResultLinkStyles.xaml", UriKind.Relative) };
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(ResultMessageView),
        new PropertyMetadata("", (owner, _) => ((ResultMessageView)owner).RenderText()));
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    internal Func<ResultLink, string, Task>? InvokeLink { get; set; }

    public ResultMessageView()
    {
        IsReadOnly = true; IsDocumentEnabled = true; IsUndoEnabled = false;
        BorderThickness = new(0); Background = Brushes.Transparent; Padding = new(0);
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled; HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        ContextMenu = new() { Style = (Style)LinkResources["ResultLinkMenu"] };
        ContextMenu.Items.Add(new MenuItem { Header = "复制", Command = ApplicationCommands.Copy, CommandTarget = this });
        ContextMenu.Items.Add(new MenuItem { Header = "全选", Command = ApplicationCommands.SelectAll, CommandTarget = this });
    }

    private void RenderText()
    {
        var paragraph = new Paragraph { Margin = new(0), LineHeight = 21 };
        foreach (var part in ResultLinks.Read(Text))
        {
            if (part.Link is not { } target) { paragraph.Inlines.Add(new Run(part.Text)); continue; }
            var link = new Hyperlink(new Run(part.Text)) { Foreground = new SolidColorBrush(Color.FromRgb(121, 181, 244)),
                ToolTip = target.Address, Cursor = Cursors.Hand, Focusable = true };
            link.Click += async (_, args) => { args.Handled = true; await DispatchAsync(target, "open"); };
            link.ContextMenu = CreateLinkMenu(target);
            paragraph.Inlines.Add(link);
        }
        Document = new FlowDocument(paragraph) { PagePadding = new(0) };
    }

    internal ContextMenu CreateLinkMenu(ResultLink link)
    {
        var menu = new ContextMenu { Style = (Style)LinkResources["ResultLinkMenu"] };
        void Add(string title, string action)
        {
            var item = new MenuItem { Header = title };
            item.Icon = new System.Windows.Shapes.Path { Data = (Geometry)LinkResources[action], Stroke = Brushes.White,
                StrokeThickness = 1.5, Stretch = Stretch.Uniform, Width = 19, Height = 19 };
            item.Click += async (_, args) => { args.Handled = true; await DispatchAsync(link, action); };
            menu.Items.Add(item);
        }
        if (link.IsFile) { Add("打开", "open"); Add("打开所在文件夹", "folder"); }
        else
        {
            menu.Items.Add(new MenuItem { Header = "在以下位置打开", IsEnabled = false });
            Add("新标签页", "tab"); Add("新窗口", "window"); Add("默认浏览器", "external");
        }
        menu.Items.Add(new Separator());
        Add("复制链接", "copy"); Add("链接另存为…", "save");
        if (link.IsFile && Directory.Exists(link.Address)) ((MenuItem)menu.Items[^1]).IsEnabled = false;
        return menu;
    }

    internal async Task DispatchAsync(ResultLink link, string action)
    {
        var owner = Window.GetWindow(this);
        try
        {
            if (InvokeLink is { } invoke) { await invoke(link, action); return; }
            switch (action)
            {
                case "copy": Clipboard.SetText(link.IsFile ? new Uri(link.Address).AbsoluteUri : link.Address); break;
                case "save": await SaveAsync(link, Window.GetWindow(this)); break;
                case "folder":
                    RequireFile(link);
                    var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
                    start.ArgumentList.Add("/select,"); start.ArgumentList.Add(link.Address);
                    using (Process.Start(start)) { } break;
                case "external": OpenExternal(link); break;
                default:
                    if (link.IsFile) { RequireFile(link); OpenExternal(link); }
                    else await ResultLinkBrowser.OpenAsync(link.Address, action == "window");
                    break;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.ComponentModel.Win32Exception or HttpRequestException or OperationCanceledException or ArgumentException or
            Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException)
        {
            if (owner is { IsVisible: false }) return;
            MessageBox.Show("链接操作未完成：" + error.Message, "Aurora", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private static void RequireFile(ResultLink link)
    { if (!File.Exists(link.Address) && !Directory.Exists(link.Address)) throw new FileNotFoundException("文件不存在或已移动。", link.Address); }
    private static void OpenExternal(ResultLink link)
    { using var process = Process.Start(new ProcessStartInfo(link.Address) { UseShellExecute = true }); }

    private static async Task SaveAsync(ResultLink link, Window? owner)
    {
        if (link.IsFile) RequireFile(link);
        var filename = Path.GetFileName(link.IsFile ? link.Address : new Uri(link.Address).LocalPath);
        var dialog = new SaveFileDialog { FileName = string.IsNullOrWhiteSpace(filename) ? "download" : filename, Title = "链接另存为", OverwritePrompt = true };
        if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) != true) return;
        if (link.IsFile && string.Equals(Path.GetFullPath(dialog.FileName), link.Address, StringComparison.OrdinalIgnoreCase)) return;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        void Closed(object? sender, EventArgs args) => cancellation.Cancel();
        if (owner is not null) owner.Closed += Closed;
        try { await SaveToAsync(link, dialog.FileName, cancellation.Token); }
        finally { if (owner is not null) owner.Closed -= Closed; }
    }

    internal static async Task SaveToAsync(ResultLink link, string path, CancellationToken cancellation, bool overwrite = true)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            await using (var destination = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                if (link.IsFile)
                { await using var source = File.OpenRead(link.Address); await source.CopyToAsync(destination, cancellation); }
                else
                {
                    using var client = new HttpClient(new SocketsHttpHandler { UseCookies = false });
                    using var response = await client.GetAsync(link.Address, HttpCompletionOption.ResponseHeadersRead, cancellation);
                    response.EnsureSuccessStatusCode();
                    await response.Content.CopyToAsync(destination, cancellation);
                }
            }
            cancellation.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Aurora.Recovery;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal static class RecoveryProbe
{
    internal static async Task RunAsync(string root)
    {
        Directory.CreateDirectory(root); RecoveryWindow? window = null; var checks = new List<string>();
        void Check(bool valid, string label) { if (!valid) throw new InvalidOperationException(label); checks.Add(label); }
        try
        {
            var files = Path.Combine(root,"files"); Directory.CreateDirectory(files); var target = Path.Combine(files,"fixture.txt"); File.WriteAllText(target,"原始文件");
            var authCount = 0; var reloaded = false;
            using var journal = new RecoveryJournal(Path.Combine(root,"recovery"),new WindowsRecoveryCodec(),async (password,cancellation) =>
            { authCount++; await Task.Delay(10,cancellation); if (password != "FixturePassword!234") throw new UnauthorizedAccessException("密码不正确。"); });
            journal.FileChange(target,"验收文件",Encoding.UTF8.GetBytes("修改后"),()=>File.WriteAllText(target,"修改后"));
            var preferencePath = Path.Combine(files,"probe-preference.txt"); File.WriteAllText(preferencePath,"before"); journal.FileChange(preferencePath,"验收偏好",Encoding.UTF8.GetBytes("after"),()=>File.WriteAllText(preferencePath,"after"));
            var icons = new Icons(); var iconAdapter = new RecoveryIcons(()=>icons); journal.Register("icons",iconAdapter);
            var before = iconAdapter.Read("icons:desktop"); var iconRecord = journal.Begin("icons:desktop","图标排列及可见性");
            icons.Position([new("fixture-a",new(160,80)),new("fixture-b",new(240,80))]); icons.SetVisible(false); journal.Complete(iconRecord);
            journal.RecordIrreversible("终端操作：无法可靠撤回已发起的外部操作");
            var encrypted = File.ReadAllBytes(Path.Combine(root,"recovery","journal.bin"));
            Check(!Encoding.UTF8.GetString(encrypted).Contains("原始文件"),"real CurrentUser DPAPI hides snapshots");
            var codec = new WindowsRecoveryCodec(); Check(codec.Unprotect(codec.Protect([1,2,3])).SequenceEqual(new byte[]{1,2,3}),"real DPAPI authenticated round trip");
            var bad = codec.Protect([1,2,3]);bad[^1]^=1;
            try { codec.Unprotect(bad); Check(false,"tamper rejection"); } catch(InvalidDataException) { Check(true,"DPAPI rejects tampered payload"); }
            window = new RecoveryWindow(journal,"fixture_user",()=>reloaded=true) { Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual,ShowInTaskbar=false };
            window.Show(); await Application.Current.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.Render);
            Capture(window,Path.Combine(root,"recovery-password.png"));
            var passwordBox=(PasswordBox)window.FindName("Password");var button=(Button)window.FindName("Restore");var allButton=(Button)window.FindName("RestoreAll");var status=(TextBlock)window.FindName("StatusText");
            Check(!button.IsEnabled && allButton.IsEnabled && passwordBox.IsEnabled,"no default selection; selected replay disabled while restore-all is available");
            var selections=Checkboxes(window).ToArray();
            Check(selections.Length==4 && selections.Count(box=>box.IsEnabled)==3,"actual checklist contains file, mode, icons and disabled irreversible action");
            var fileBox=selections.Single(box=>box.DataContext is RecoverySelection choice && choice.Target==RecoveryJournal.FileTarget(target));
            fileBox.IsChecked=true;
            Check(button.IsEnabled && ((TextBlock)window.FindName("SelectionText")).Text=="已选 1 项","checkbox interaction updates selected scope and action state");
            Capture(window,Path.Combine(root,"recovery-selection.png"));
            var modeBox=selections.Single(box=>box.DataContext is RecoverySelection choice && choice.Target==RecoveryJournal.FileTarget(Path.Combine(files,"agent-variant.txt")));
            modeBox.IsChecked=true;
            Check(((TextBlock)window.FindName("SelectionText")).Text=="已选 2 项","multiple checkboxes compose selected scope");
            Capture(window,Path.Combine(root,"recovery-multiple.png"));modeBox.IsChecked=false;
            window.Width=520;window.Height=450;window.UpdateLayout();
            var actionOrigin=button.TranslatePoint(new Point(),window);
            Check(actionOrigin.X>=0 && actionOrigin.Y>=0 && actionOrigin.X+button.ActualWidth<=window.ActualWidth && actionOrigin.Y+button.ActualHeight<=window.ActualHeight,"minimum window size keeps actions visible with scrollable target list");
            Capture(window,Path.Combine(root,"recovery-minimum.png"));window.Width=620;window.Height=640;window.UpdateLayout();
            passwordBox.Password="WrongFixture!234";button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitAsync(()=>button.IsEnabled); Check(passwordBox.Password.Length==0 && File.ReadAllText(target)=="修改后" && status.Text.Contains("验证未通过"),"failed password clears input, preserves file and permits retry");
            Capture(window,Path.Combine(root,"recovery-failure.png"));
            passwordBox.Password="FixturePassword!234";button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitAsync(()=>status.Text.StartsWith("已恢复",StringComparison.Ordinal));
            Check(File.ReadAllText(target)=="原始文件" && !before!.SequenceEqual(iconAdapter.Read("icons:desktop")!),"UI-triggered selected replay restores file and leaves unselected icons unchanged");
            Check(File.ReadAllText(preferencePath)=="after" && journal.Summary.Recoverable==2,"unselected preference and durable pending records survive selected replay");
            Check(passwordBox.Password.Length==0 && authCount==2 && !button.IsEnabled && !allButton.IsEnabled,"every restore rechecks password and disables both replay actions after results");
            var results=(ListBox)window.FindName("Results");Check(results.Items.Count==1,"opaque operation is listed in actual result control");
            Capture(window,Path.Combine(root,"recovery-results.png"));window.Close();window=null;Check(reloaded,"closing restored window requests reload");
            window = new RecoveryWindow(journal,"fixture_user",()=>{}) { Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual,ShowInTaskbar=false };
            window.Show(); window.UpdateLayout();
            passwordBox=(PasswordBox)window.FindName("Password");allButton=(Button)window.FindName("RestoreAll");status=(TextBlock)window.FindName("StatusText");
            passwordBox.Password="FixturePassword!234";allButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitAsync(()=>status.Text.StartsWith("已恢复",StringComparison.Ordinal));
            Check(before!.SequenceEqual(iconAdapter.Read("icons:desktop")!) && File.ReadAllText(preferencePath)=="before" && authCount==3,"restore-all button reauthenticates and replays every remaining recoverable target");
            Capture(window,Path.Combine(root,"recovery-all-results.png"));window.Close();window=null;
            window = new RecoveryWindow(journal,"fixture_user",()=>{}) { Width=520,Height=450,Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual,ShowInTaskbar=false };
            window.Show();window.UpdateLayout();
            Check(!((Button)window.FindName("Restore")).IsEnabled && !((Button)window.FindName("RestoreAll")).IsEnabled && ((TextBlock)window.FindName("StatusText")).Text=="暂无可恢复项","irreversible-only journal disables both actions with explicit empty state");
            Capture(window,Path.Combine(root,"recovery-unrecoverable.png"));window.Close();window=null;
            using(var empty=new RecoveryJournal(Path.Combine(root,"empty-journal"),codec,(_,_)=>Task.CompletedTask))
            {
                window=new RecoveryWindow(empty,"fixture_user",()=>{}) { Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual,ShowInTaskbar=false };
                window.Show();window.UpdateLayout();
                Check(((ListBox)window.FindName("Choices")).Items.Count==0 && !((PasswordBox)window.FindName("Password")).IsEnabled,"empty journal renders without a password-enabled recovery action");
                Capture(window,Path.Combine(root,"recovery-empty.png"));window.Close();window=null;
            }
            var deniedTarget=Path.Combine(files,"no-account.txt");journal.FileChange(deniedTarget,"no account",Encoding.UTF8.GetBytes("pending"),()=>File.WriteAllText(deniedTarget,"pending"));
            window=new RecoveryWindow(journal,null,()=>{}) { Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual,ShowInTaskbar=false };
            window.Show();window.UpdateLayout();
            Check(!((Button)window.FindName("RestoreAll")).IsEnabled && !((PasswordBox)window.FindName("Password")).IsEnabled && ((TextBlock)window.FindName("AccountText")).Text.Contains("先登录"),"signed-out window cannot invoke either recovery action");
            Capture(window,Path.Combine(root,"recovery-signed-out.png"));window.Close();window=null;
            using(var slow=new RecoveryJournal(Path.Combine(root,"cancel-journal"),codec,async (_,token)=>await Task.Delay(5000,token)))
            {
                var cancelledTarget=Path.Combine(files,"cancel.txt");File.WriteAllText(cancelledTarget,"before");
                slow.FileChange(cancelledTarget,"cancel fixture",Encoding.UTF8.GetBytes("after"),()=>File.WriteAllText(cancelledTarget,"after"));
                var closedReload=false;
                window=new RecoveryWindow(slow,"fixture_user",()=>closedReload=true) { Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual,ShowInTaskbar=false };
                window.Show();window.UpdateLayout();
                var closingWindow=window;passwordBox=(PasswordBox)window.FindName("Password");passwordBox.Password="FixturePassword!234";
                ((Button)window.FindName("RestoreAll")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!((ListBox)window.FindName("Choices")).IsEnabled && !((Button)window.FindName("RestoreAll")).IsEnabled,"running verification freezes selection and both actions");
                closingWindow.Close();await WaitAsync(()=>!closingWindow.IsVisible);
                Check(File.ReadAllText(cancelledTarget)=="after" && passwordBox.Password.Length==0 && closedReload,"close during authentication cancels without replay, clears password and completes reload lifecycle");
                window=null;
            }
            var groupRoot=Path.Combine(root,"group");Directory.CreateDirectory(groupRoot);
            var lookPath=Path.Combine(groupRoot,"look.json");var entriesPath=Path.Combine(groupRoot,"dock-entries.json");
            File.WriteAllText(lookPath,"look-old");File.WriteAllText(entriesPath,"entries-old");
            var group=new DesktopSettingsRecovery(groupRoot,journal);journal.Register("settings",group);
            group.Change(entriesPath,"entries",Encoding.UTF8.GetBytes("entries-new"),()=>File.WriteAllText(entriesPath,"entries-new"));
            group.Change(lookPath,"look",Encoding.UTF8.GetBytes("look-new"),()=>File.WriteAllText(lookPath,"look-new"));
            File.WriteAllText(lookPath,"look-external");var conflict=await journal.RestoreAllAsync("FixturePassword!234",default);
            Check(conflict.Remaining.Count(i=>i.Target==DesktopSettingsRecovery.Target)==2&&File.ReadAllText(entriesPath)=="entries-new", "coupled settings conflict retains dock identities referenced by unchanged look");
            File.WriteAllText(lookPath,"look-new");var retry=await journal.RestoreAllAsync("FixturePassword!234",default);
            Check(retry.Restored==2&&File.ReadAllText(lookPath)=="look-old"&&File.ReadAllText(entriesPath)=="entries-old","coupled desktop configuration restores in consistent reverse order after conflict resolves");
            group.Change(lookPath,"concurrent change",Encoding.UTF8.GetBytes("expected"),()=>{File.WriteAllText(lookPath,"expected");File.WriteAllText(entriesPath,"external-during-write");});
            await journal.RestoreAllAsync("FixturePassword!234",default);
            Check(File.ReadAllText(entriesPath)=="external-during-write"&&File.ReadAllText(lookPath)=="expected","known write intent never adopts an unrelated concurrent change into its replay state");
            var widgetRoot=Path.Combine(root,"widget-storage");Directory.CreateDirectory(widgetRoot);
            using(var widgetJournal=new RecoveryJournal(Path.Combine(root,"widget-journal"),codec,(_,_)=>Task.CompletedTask))
            {
                var widgetSettings=new DesktopSettingsRecovery(widgetRoot,widgetJournal);widgetJournal.Register("settings",widgetSettings);
                var widgetStore=new RecoveryStateStore(new StateStore(widgetRoot,new ScreenArea(0,0,1920,1080)),widgetRoot,widgetSettings);
                widgetStore.Save(new(1,1,[new("custom-test","custom",0,0,Document:new("验收组件","<p>验收</p>",240,180))]));
                var widgetReport=await widgetJournal.RestoreAllAsync("FixturePassword!234",default);
                Check(!File.Exists(Path.Combine(widgetRoot,"desktop.json"))&&widgetReport.Remaining.Any(item=>item.Label.Contains("localStorage")),"custom widget configuration restores while browser storage is explicitly listed as irreversible");
            }
            using var second = new RecoveryJournal(Path.Combine(root,"restart"),codec,(_,_)=>Task.CompletedTask);
            var wallpaper = new RecoveryWallpaper(new WindowsWallpaper(),second);second.Register("wallpaper",wallpaper);
            Check(wallpaper.Read("wallpaper:desktop") is {Length:>0},"real Windows wallpaper capture is readable; no live wallpaper mutation");
            File.WriteAllText(Path.Combine(root,"recovery-smoke.json"),JsonSerializer.Serialize(new {passed=true,count=checks.Count,checks,real_os_wallpaper_mutation=false,real_shell_icons_mutation=false},JsonData.Options));
        }
        catch(Exception error) { File.WriteAllText(Path.Combine(root,"recovery-error.txt"),error.ToString()); }
        finally { window?.Close(); Application.Current.Shutdown(); }
    }
    private static async Task WaitAsync(Func<bool> condition)
    { for(var i=0;i<100;i++){if(condition())return;await Task.Delay(20);}throw new TimeoutException("恢复窗口未完成预期状态。"); }
    private static IEnumerable<CheckBox> Checkboxes(DependencyObject root)
    {
        if(root is CheckBox checkbox) yield return checkbox;
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var child in Checkboxes(VisualTreeHelper.GetChild(root,i)))yield return child;
    }
    private static void Capture(Window window,string path)
    {
        window.UpdateLayout();var bitmap=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(window);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(path);encoder.Save(stream);
    }
    private sealed class Icons : IDesktopIconView
    {
        private IconPlacement[] _items=[new("fixture-a",new(20,20)),new("fixture-b",new(20,100))]; private uint _flags,_options=2;private bool _visible=true;
        public IconScene Read()=>new(_items.Select(p=>new DesktopIcon(p.Identity,p.Identity,p.Position)).ToArray(),new(0,0,1000,700),new(0,0,1000,700),new(0,0),new(80,80),96,_flags,_options);
        public void SetOptions(uint flags,uint options){_flags=flags;_options=options;}
        public void Position(IconPlacement[] items)=>_items=items.ToArray();
        public bool ReadVisible()=>_visible;
        public void SetVisible(bool visible)=>_visible=visible;
        public void Dispose(){}
    }
}

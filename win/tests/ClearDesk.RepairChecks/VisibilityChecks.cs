using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using ClearDesk.Core;
using ClearDesk.Desktop;

internal static class VisibilityChecks
{
    public static async Task RunAsync(string root, Func<string, Func<Task>, Task> check)
    {
        await check("Missing visibility intent is rejected before any external action", () =>
        {
            try { Actions.ValidateAndProject(DesktopState.Initial, new("", [new("set_icons_visible")]), new(0, 0, 1600, 1000)); }
            catch (ArgumentException) { return Task.CompletedTask; }
            throw new Exception("An unspecified boolean was accepted.");
        });
        await check("Hide/show are idempotent, preserve flags and do not write a layout backup", async () =>
        {
            var fixture = new Fixture(); var before = fixture.Flags;
            var data = Path.Combine(root, "visibility"); Directory.CreateDirectory(data);
            var backup = Path.Combine(data, "icon-layout-backup.json"); File.WriteAllText(backup, "existing layout backup");
            var service = new DesktopIconService(data, () => [], () => new View(fixture));
            await service.SetVisibleAsync(false, default);
            Require(!fixture.Visible && (fixture.Flags & ~0x1000u) == before, "Hide modified unrelated flags.");
            var writes = fixture.Writes;
            await service.SetVisibleAsync(false, default);
            Require(!fixture.Visible && writes == fixture.Writes, "Repeated hide toggled or wrote visibility.");
            Require(service.DescribeConfiguration().Contains("暂时无法读取"), "Invalid optional backup should remain tolerated.");
            await service.SetVisibleAsync(true, default);
            Require(fixture.Flags == before && File.ReadAllText(backup) == "existing layout backup" && fixture.Opened == fixture.Disposed, "Show changed backup/flags or leaked a view.");
        });
        await check("Unchanged actual visibility cannot report success", async () =>
        {
            var fixture = new Fixture { IgnoreWrite = true };
            var service = new DesktopIconService(Path.Combine(root, "ignored"), () => [], () => new View(fixture));
            try { await service.SetVisibleAsync(false, default); throw new Exception("Ignored native change reported success."); }
            catch (InvalidOperationException error) when (error.Message.Contains("实际可见性未达到")) { }
            Require(fixture.Visible && fixture.Opened == fixture.Disposed, "Failed visibility did not preserve/dispose its view.");
        });
        await check("Partial native failure restores the original visibility", async () =>
        {
            var fixture = new Fixture { FailAfterWrite = true }; var before = fixture.Flags;
            var service = new DesktopIconService(Path.Combine(root, "partial"), () => [], () => new View(fixture));
            try { await service.SetVisibleAsync(false, default); throw new Exception("Injected failure accepted."); } catch (IOException) { }
            Require(fixture.Flags == before && fixture.Opened == fixture.Disposed, "Partial write not restored/disposed.");
        });
        await check("Cancellation after the native write restores visibility", async () =>
        {
            using var cancellation = new CancellationTokenSource();
            var fixture = new Fixture { AfterWrite = cancellation.Cancel }; var before = fixture.Flags;
            var service = new DesktopIconService(Path.Combine(root, "cancel-write"), () => [], () => new View(fixture));
            try { await service.SetVisibleAsync(false, cancellation.Token); throw new Exception("Cancellation accepted."); } catch (OperationCanceledException) { }
            Require(fixture.Flags == before && fixture.Opened == fixture.Disposed, "Cancellation not restored/disposed.");
        });
        await check("Rollback failure is explicitly reported", async () =>
        {
            var fixture = new Fixture { FailAfterWrite = true, FailRestore = true };
            var service = new DesktopIconService(Path.Combine(root, "rollback"), () => [], () => new View(fixture));
            try { await service.SetVisibleAsync(false, default); throw new Exception("Injected failure accepted."); }
            catch (InvalidOperationException error) when (error.Message.Contains("原可见性也未能恢复")) { }
            Require(fixture.Opened == fixture.Disposed, "Rollback failure leaked a view.");
        });
        await check("Cancellation before execution never opens the Shell view", async () =>
        {
            var fixture = new Fixture(); using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            var service = new DesktopIconService(Path.Combine(root, "pre-cancel"), () => [], () => new View(fixture));
            try { await service.SetVisibleAsync(false, cancelled.Token); throw new Exception("Cancelled request accepted."); } catch (OperationCanceledException) { }
            Require(fixture.Opened == 0, "Cancelled request opened a native view.");
        });
        await check("Visibility external action never enters the component undo stack", async () =>
        {
            var external = new External();
            var controller = new DesktopController(DesktopState.Initial, new(0, 0, 1600, 1000), new Store(), new Host(), external);
            var result = await controller.ExecuteAsync(new("", [new("set_icons_visible", Enabled: false)]), 0);
            Require(result.Success && external.Calls == 1 && !controller.CanUndo && controller.Snapshot.Revision == 0, "External operation mutated the component state/undo stack.");
            try { await controller.ExecuteAsync(new("", [new("set_icons_visible", Enabled: false), new("set_icons_visible")]), 0); throw new Exception("Invalid plan accepted."); } catch (ArgumentException) { }
            Require(external.Calls == 1, "Invalid second action allowed a first side effect.");
        });
    }
    public static Task NativeAsync(string root) => Sta(async () =>
    {
        var service = new DesktopIconService(Path.Combine(root, "native-data"), () => []);
        var original = service.ReadScene();
        var visible = (original.FolderFlags & 0x1000) == 0;
        try
        {
            await service.SetVisibleAsync(true, default);
            var before = service.ReadScene();
            // The test must also work when the user starts with hidden icons.
            for (var attempt = 0; before.Icons.Length == 0 && attempt < 40; attempt++)
            { await Task.Delay(50); before = service.ReadScene(); }
            await service.SetVisibleAsync(false, default);
            var hidden = service.ReadScene();
            Require((hidden.FolderFlags & 0x1000) != 0 && (hidden.FolderFlags & ~0x1000u) == (before.FolderFlags & ~0x1000u), "Native hidden flag not applied or unrelated flags changed.");
            await service.SetVisibleAsync(false, default);
            await service.SetVisibleAsync(true, default);
            var shown = service.ReadScene();
            // Explorer repopulates the shown view asynchronously after applying
            // FWF_NOICONS; compare positions only once enumeration is ready.
            for (var attempt = 0; shown.Icons.Length != before.Icons.Length && attempt < 40; attempt++)
            { await Task.Delay(50); shown = service.ReadScene(); }
            File.WriteAllText(Path.Combine(root, "native-scenes.json"), JsonSerializer.Serialize(new { before, hidden, shown }, JsonData.Options));
            Require((shown.FolderFlags & 0x1000) == 0 && shown.Icons.OrderBy(icon => icon.Identity).SequenceEqual(before.Icons.OrderBy(icon => icon.Identity)), "Native show failed or changed positions/identities.");
            File.WriteAllText(Path.Combine(root, "native-visibility.json"), JsonSerializer.Serialize(new { passed = true, before_flags = before.FolderFlags, hidden_flags = hidden.FolderFlags, shown_flags = shown.FolderFlags, positions_preserved = true, idempotent_hide = true }, JsonData.Options));
        }
        finally { await service.SetVisibleAsync(visible, default); }
    });
    internal static Task Sta(Func<Task> action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.BeginInvoke(async () =>
            {
                try { await action(); completion.SetResult(); } catch (Exception error) { completion.SetException(error); }
                finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal); }
            });
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        return completion.Task;
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private sealed class Fixture
    {
        public uint Flags = 0x40200220; public bool Visible => (Flags & 0x1000) == 0;
        public int Opened, Disposed, Writes; public bool IgnoreWrite, FailAfterWrite, FailRestore; public Action? AfterWrite;
    }
    private sealed class View(Fixture fixture) : IDesktopIconView
    {
        private readonly int _opened = ++fixture.Opened;
        public bool ReadVisible() => fixture.Visible;
        public void SetVisible(bool visible)
        {
            fixture.Writes++;
            if (visible && fixture.FailRestore) throw new IOException("restore failed");
            if (!fixture.IgnoreWrite) fixture.Flags = visible ? fixture.Flags & ~0x1000u : fixture.Flags | 0x1000u;
            if (fixture.FailAfterWrite) { fixture.FailAfterWrite = false; throw new IOException("partial write failed"); }
            var callback = fixture.AfterWrite; fixture.AfterWrite = null; callback?.Invoke();
        }
        public IconScene Read() => new([], new(0, 0, 800, 600), new(0, 0, 800, 560), new(0, 0), new(80, 100), 96, fixture.Flags, 1);
        public void SetOptions(uint folderFlags, uint viewOptions) => throw new Exception("Visibility touched layout flags.");
        public void Position(IconPlacement[] placements) => throw new Exception("Visibility moved icons.");
        public void Dispose() => fixture.Disposed++;
    }
    private sealed class Store : IStateStore { public void Save(DesktopState state) => throw new Exception("Visibility wrote widget state."); }
    private sealed class Host : IWidgetHost { public void Apply(DesktopState state) { } }
    private sealed class External : IExternalActions
    {
        public int Calls;
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation) { Calls++; return Task.FromResult("verified hidden"); }
    }
}

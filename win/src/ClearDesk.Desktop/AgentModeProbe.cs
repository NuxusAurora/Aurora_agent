using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace ClearDesk.Desktop;

internal static class AgentModeProbe
{
    internal static async Task RunAsync(string output, MainWindow window, string dataRoot)
    {
        var checks = new List<string>(); var exit = 0;
        void Check(bool condition, string label) { if (!condition) throw new InvalidOperationException(label); checks.Add(label); }
        try
        {
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            window.SelectAgentVariant(AgentVariant.Light, false);
            window.Request.Text = "Light draft";
            window.ShowExternalError("Light history");
            window.SelectAgentVariant(AgentVariant.Pro, false);
            Check(window.Request.Text.Length == 0 && !window.ChatHistory.Any(message => message.Text == "Light history"), "Pro does not inherit Light draft or transcript");
            window.Request.Text = "Pro draft"; window.ShowExternalError("Pro history");
            window.SelectAgentVariant(AgentVariant.Light, false);
            Check(window.Request.Text == "Light draft" && window.ChatHistory.Any(message => message.Text == "Light history") && !window.ChatHistory.Any(message => message.Text == "Pro history"), "Light restores its own draft and transcript");
            window.SelectAgentVariant(AgentVariant.Pro, false);
            Check(window.Request.Text == "Pro draft" && window.ChatHistory.Any(message => message.Text == "Pro history") && !window.ChatHistory.Any(message => message.Text == "Light history"), "Pro restores its own draft and transcript");
            var old = new AgentVariantPreferences(dataRoot).Current;
            var lightRoot = AgentModePaths.DataRoot(dataRoot, AgentVariant.Light);
            File.WriteAllText(Path.Combine(lightRoot, "draft.json"), "corrupt");
            var backup = Path.Combine(lightRoot, "draft.json.bak"); if (File.Exists(backup)) File.WriteAllText(backup, "corrupt");
            window.SelectAgentVariant(AgentVariant.Light, false);
            Check(window.SelectedVariant == AgentVariant.Pro && new AgentVariantPreferences(dataRoot).Current == old && window.Request.Text == "Pro draft", "failed target storage preserves active mode and draft");
            Check(new ChatHistoryStore(AgentModePaths.DataRoot(dataRoot, AgentVariant.Pro)).Load().Any(message => message.Text == "Pro history"), "mode transcript is durable");
        }
        catch (Exception error) { exit = 1; checks.Add(error.ToString()); }
        finally
        {
            Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output, "mode-checks.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
            window.Close(); Application.Current.Shutdown(exit);
        }
    }
}

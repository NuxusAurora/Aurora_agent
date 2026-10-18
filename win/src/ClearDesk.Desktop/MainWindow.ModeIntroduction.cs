using System.IO;
using System.Windows;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private ModeIntroductionPreferences? _modeIntroduction;
    private ModeIntroductionWindow? _modeIntroductionWindow;

    internal void BindModeIntroduction(ModeIntroductionPreferences preferences)
    {
        _modeIntroduction = preferences;
        Closed += (_, _) => _modeIntroductionWindow?.Close();
        if (!preferences.WasPresented) ShowModeIntroduction();
    }

    private void ModeIntroduction_OnClick(object sender, RoutedEventArgs e) => ShowModeIntroduction();

    private bool ShowModeIntroduction()
    {
        if (_modeIntroductionWindow is not null) { _modeIntroductionWindow.Activate(); return false; }
        if (_messageClosed || !IsVisible) return false;
        CompleteStartupMotion(false);
        _modeIntroductionWindow = new ModeIntroductionWindow { Owner = this };
        _modeIntroductionWindow.ContentRendered += (_, _) =>
        {
            try { _modeIntroduction?.MarkPresented(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { ShowExternalError("无法保存模式说明状态，下次启动将再次显示。"); }
        };
        try { _modeIntroductionWindow.ShowDialog(); }
        finally { _modeIntroductionWindow = null; }
        return true;
    }
}

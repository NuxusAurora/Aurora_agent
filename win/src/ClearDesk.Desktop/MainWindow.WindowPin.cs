using System.IO;
using System.Windows;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private WindowPinPreferences? _windowPin;
    internal void BindWindowPin(WindowPinPreferences preferences)
    {
        _windowPin = preferences;
        Topmost = preferences.IsPinned;
        RefreshWindowPin();
    }
    private void RefreshWindowPin()
    {
        PinWindow.IsChecked = Topmost;
        PinWindow.Header = Topmost ? "✓ 窗口置顶" : "窗口置顶";
        if (_variantHandoff is not null) _variantHandoff.Topmost = Topmost;
    }
    private void PinWindow_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _windowPin?.Save(PinWindow.IsChecked);
            Topmost = PinWindow.IsChecked;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { ShowExternalError("无法保存窗口置顶设置：" + error.Message); }
        RefreshWindowPin();
    }
}

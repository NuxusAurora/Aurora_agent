using System.IO;
using System.Windows;
using System.Windows.Automation;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private AgentVariantPreferences _variants = new();
    private bool _variantInitialized;
    internal AgentVariant SelectedVariant => _variants.Current;
    private double MarkRestingInterval => SelectedVariant == AgentVariant.Pro ? 60 : 120;

    private void InitializeAgentVariant(AgentVariantPreferences? variants)
    {
        _variants = variants ?? new();
        _variantInitialized = true;
        RefreshAgentVariant();
    }

    private void Variant_OnChecked(object sender, RoutedEventArgs e)
    {
        if (!_variantInitialized) return;
        var target = sender == ProVariant ? AgentVariant.Pro : AgentVariant.Light;
        if (target == SelectedVariant) return;
        if (IsBusy) { RefreshAgentVariant(); return; }
        try
        {
            _variants.Select(target);
            StopMessageMotion();
            ResetMark();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { ShowExternalError("暂时无法保存模式选择，请稍后再试。"); }
        RefreshAgentVariant();
        QueueMessageRefresh();
    }

    private void RefreshAgentVariant()
    {
        LightVariant.IsChecked = SelectedVariant == AgentVariant.Light;
        ProVariant.IsChecked = SelectedVariant == AgentVariant.Pro;
        LightVariant.IsEnabled = ProVariant.IsEnabled = !IsBusy;
        var visibility = SelectedVariant == AgentVariant.Pro ? Visibility.Visible : Visibility.Collapsed;
        UpperRightRay.Visibility = BottomRay.Visibility = UpperLeftRay.Visibility = visibility;
        AutomationProperties.SetName(AgentMark, SelectedVariant == AgentVariant.Pro ? "Aurora-pro" : "Aurora-light");
    }
}

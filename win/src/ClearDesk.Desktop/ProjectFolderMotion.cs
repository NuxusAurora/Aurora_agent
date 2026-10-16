using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace ClearDesk.Desktop;

// View-local reveal; the Expander remains the only owner of expanded state.
internal sealed class ProjectFolderMotion
{
    private readonly Expander _folder;
    private Border? _surface;
    private int _generation;

    internal ProjectFolderMotion(Expander folder)
    {
        _folder = folder;
        folder.Loaded += (_, _) => Present(false);
        folder.Unloaded += (_, _) => Stop();
        folder.Expanded += (_, e) => { if (e.OriginalSource == folder) Present(folder.IsLoaded); };
        folder.Collapsed += (_, e) => { if (e.OriginalSource == folder) Present(folder.IsLoaded); };
    }

    internal void Stop()
    {
        ++_generation;
        if (_surface is null) return;
        _surface.BeginAnimation(FrameworkElement.HeightProperty, null);
        _surface.Height = double.NaN;
        _surface.Visibility = _folder.IsExpanded ? Visibility.Visible : Visibility.Collapsed;
        _surface.IsHitTestVisible = _folder.IsExpanded;
    }

    private void Present(bool animate)
    {
        _folder.ApplyTemplate();
        _surface = _folder.Template.FindName("Contents", _folder) as Border;
        if (_surface is null) return;
        var generation = ++_generation;
        var from = _surface.Visibility == Visibility.Visible
            ? (double.IsFinite(_surface.Height) ? _surface.Height : _surface.ActualHeight) : 0;
        _surface.BeginAnimation(FrameworkElement.HeightProperty, null);
        _surface.Height = double.NaN;
        _surface.Visibility = Visibility.Visible;
        _surface.IsHitTestVisible = _folder.IsExpanded;
        _surface.Child.Measure(new Size(Math.Max(1, _folder.ActualWidth), double.PositiveInfinity));
        var to = _folder.IsExpanded ? _surface.Child.DesiredSize.Height : 0;
        if (!animate || !SystemParameters.ClientAreaAnimation || Math.Abs(from - to) < .5)
        { Stop(); return; }
        var motion = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(200))
        { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
        motion.Completed += (_, _) => { if (generation == _generation) Stop(); };
        // WPF starts a new clock on the next timing tick. Keep the current
        // height as its base so reversal has no intervening Auto-sized frame.
        _surface.Height = from;
        _surface.BeginAnimation(FrameworkElement.HeightProperty, motion);
    }
}

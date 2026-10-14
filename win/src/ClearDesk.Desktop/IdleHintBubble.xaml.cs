using System.Windows;
using System.Windows.Controls;

namespace ClearDesk.Desktop;

public partial class IdleHintBubble : UserControl
{
    public IdleHintBubble() => InitializeComponent();
    internal event EventHandler? Dismissed;
    internal string Text { get => HintText.Text; set => HintText.Text = value; }
    private void Dismiss_OnClick(object sender, RoutedEventArgs e) => Dismissed?.Invoke(this, EventArgs.Empty);
}

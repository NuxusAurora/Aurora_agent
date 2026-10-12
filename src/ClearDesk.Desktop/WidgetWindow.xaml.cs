using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public partial class WidgetWindow : Window
{
    public Widget Model { get; private set; }
    public WidgetWindow(Widget model, MusicView music)
    {
        InitializeComponent(); Model = model; Update(model); UpdateMusic(music);
        if (model.Kind == "cat" && SystemParameters.ClientAreaAnimation)
        {
            var blink = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(6), RepeatBehavior = RepeatBehavior.Forever };
            blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0))));
            blink.KeyFrames.Add(new LinearDoubleKeyFrame(0.12, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(5.7))));
            blink.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(5.9))));
            LeftEye.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, blink);
            RightEye.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, blink);
        }
    }
    public void Update(Widget model)
    {
        Model = model;
        var (width, height) = Actions.Size(model); Width = width; Height = height;
        Left = model.X; Top = model.Y;
        Title = "清桌 · " + (model.Kind == "lyrics" ? "歌词 " : "小猫 ") + model.Id.Split('-')[1];
        Label.Text = (model.Kind == "lyrics" ? "歌词 " : "小猫 ") + model.Id.Split('-')[1];
        Line.FontSize = model.FontSize;
        var color = (SolidColorBrush)new BrushConverter().ConvertFromString(model.Color)!;
        Line.Foreground = color;
        LyricContent.Visibility = model.Kind == "lyrics" ? Visibility.Visible : Visibility.Collapsed;
        CatContent.Visibility = model.Kind == "cat" ? Visibility.Visible : Visibility.Collapsed;
        if (model.Kind == "cat")
        {
            Card.Background = new SolidColorBrush(Color.FromArgb(239, 248, 250, 251));
            LeftEye.Fill = color; RightEye.Fill = color;
        }
    }
    public void UpdateMusic(MusicView music)
    {
        Song.Text = music.Title + (string.IsNullOrWhiteSpace(music.Artist) ? "" : " · " + music.Artist);
        Line.Text = music.Line; MusicHint.Text = music.Hint;
    }
    public void Disconnect()
    {
        LeftEye.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        RightEye.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }
}

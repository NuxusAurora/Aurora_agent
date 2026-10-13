using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Globalization;
using System.IO;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public partial class WidgetWindow : Window
{
    public Widget Model { get; private set; }
    private readonly DispatcherTimer? _clock;
    private readonly CustomWidgetView? _custom;
    internal CustomWidgetView? Custom => _custom;
    internal bool ClockRunning => _clock?.IsEnabled == true;
    public WidgetWindow(Widget model, MusicView music, string? dataRoot = null)
    {
        InitializeComponent(); Model = model; Update(model); UpdateMusic(music);
        if (model.Kind == "custom")
        {
            _custom = new(model, dataRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClearDesk"));
            Content = _custom;
        }
        Closed += (_, _) => Disconnect();
        if (model.Kind == "clock")
        {
            _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clock.Tick += ClockTick; ClockTick(this, EventArgs.Empty); _clock.Start();
        }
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
        var name = model.Kind switch { "lyrics" => "歌词 ", "clock" => "时钟 ", "custom" => model.Document!.Title + " ", _ => "小猫 " };
        Title = "Aurora · " + name + model.Id.Split('-')[1];
        Label.Text = model.Kind == "clock" ? "今天" : name + model.Id.Split('-')[1];
        Line.FontSize = model.FontSize;
        var color = (SolidColorBrush)new BrushConverter().ConvertFromString(model.Color)!;
        Line.Foreground = color;
        ClockTime.FontSize = model.FontSize; ClockTime.Foreground = color;
        var dark = model.Appearance == "dark";
        Background = Card.Background = new SolidColorBrush(dark ? Color.FromRgb(37, 40, 45) : Color.FromRgb(248, 250, 251));
        Card.BorderBrush = new SolidColorBrush(dark ? Color.FromRgb(85, 91, 100) : Color.FromRgb(205, 213, 218));
        var secondary = new SolidColorBrush(dark ? Color.FromRgb(189, 198, 208) : Color.FromRgb(102, 114, 125));
        Label.Foreground = Song.Foreground = MusicHint.Foreground = ClockDate.Foreground = secondary;
        LyricContent.Visibility = model.Kind == "lyrics" ? Visibility.Visible : Visibility.Collapsed;
        CatContent.Visibility = model.Kind == "cat" ? Visibility.Visible : Visibility.Collapsed;
        ClockContent.Visibility = model.Kind == "clock" ? Visibility.Visible : Visibility.Collapsed;
        if (model.Kind == "cat")
        {
            LeftEye.Fill = color; RightEye.Fill = color;
        }
        _custom?.Update(model);
    }
    public void UpdateMusic(MusicView music)
    {
        Song.Text = music.Title + (string.IsNullOrWhiteSpace(music.Artist) ? "" : " · " + music.Artist);
        Line.Text = music.Line; MusicHint.Text = music.Hint;
    }
    public void Disconnect()
    {
        _custom?.Dispose();
        if (_clock is not null) { _clock.Stop(); _clock.Tick -= ClockTick; }
        LeftEye.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        RightEye.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }
    private void ClockTick(object? sender, EventArgs args)
    {
        var now = DateTime.Now;
        ClockTime.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
        ClockDate.Text = now.ToString("M月d日 dddd", CultureInfo.GetCultureInfo("zh-CN"));
    }
}

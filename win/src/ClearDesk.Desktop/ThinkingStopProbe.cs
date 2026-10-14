using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explicit isolated WPF probe only; holds a request at known phases before cancelling it.
internal static class ThinkingStopProbe
{
    internal static async Task RunAsync(string output, MainWindow main)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var results = new List<object>();
        var evidence = Path.Combine(output, "thinking-stop.json");
        foreach (var variant in new[] { AgentVariant.Light, AgentVariant.Pro })
        {
            main.SelectAgentVariant(variant, false);
            var interval = variant == AgentVariant.Light ? 120d : 60d;
            foreach (var phase in new[] { .05, .25, .49, .51, .95, 2.05 })
            {
                var previewFrame = 0;
                void Capture()
                {
                    if (phase != .25) return;
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(main.CapturePanel()));
                    using var stream = File.Create(Path.Combine(output, $"thinking-{variant}-{previewFrame++:D3}.png")); encoder.Save(stream);
                }
                var pending = main.RunRequestAsync("等待");
                await Task.Delay(260); // The production entry clock has joined its loop.
                var from = interval * phase;
                main.ThinkingRotation.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(from, from, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever });
                await Task.Delay(24);
                var frames = new List<object>();
                var previous = main.ThinkingRotation.Angle;
                Capture();
                var forward = true;
                var observed = Stopwatch.StartNew();
                await main.RunRequestAsync("取消");
                do
                {
                    await Task.Delay(12);
                    var angle = main.ThinkingRotation.Angle;
                    // Clearing an equivalent symmetric pose is visually continuous.
                    var step = main.ThinkingRotation.HasAnimatedProperties ? angle - previous
                        : ((angle - previous + interval / 2) % interval + interval) % interval - interval / 2;
                    forward &= step >= -.00001;
                    frames.Add(new { elapsed_ms = observed.Elapsed.TotalMilliseconds, angle, step, scale = main.CenterScale.ScaleX });
                    Capture();
                    previous = angle;
                } while (!pending.IsCompleted && observed.ElapsedMilliseconds < 2000);
                await pending;
                var clean = !main.IsBusy && !main.IsThinking && !main.ThinkingRotation.HasAnimatedProperties
                    && main.ThinkingRotation.Angle == 0 && main.CenterScale.ScaleX == 1 && !main.CenterScale.HasAnimatedProperties;
                results.Add(new { variant = variant.ToString(), from, interval, forward, clean, frames });
                File.WriteAllText(evidence, JsonSerializer.Serialize(new { passed = forward && clean, cases = results }, JsonData.Options));
                if (!forward || !clean)
                    throw new InvalidOperationException($"{variant} request stop reverses or leaves a clock at {from} degrees.");
            }
        }
        main.SelectAgentVariant(AgentVariant.Light, false);
    }
}

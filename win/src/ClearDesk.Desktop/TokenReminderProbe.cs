using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

internal static class TokenReminderProbe
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(NativePoint point);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    internal static async Task RunAsync(string output, MainWindow main)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>(); var angles = new List<double>();
        try
        {
            void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); checks.Add(name); }
            async Task SettleClick()
            {
                for (var attempt = 0; main.ThinkingRotation.HasAnimatedProperties && attempt < 100; attempt++) await Task.Delay(16);
            }
            async Task Render(string? name = null)
            {
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
                main.RepositionTokenReminder();
                if (name is null) return;
                var panel = main.CapturePanel();
                var bubble = main.TokenReminderBubble;
                bubble.UpdateLayout();
                var bitmap = new RenderTargetBitmap(360, (int)Math.Ceiling(bubble.ActualHeight + 16 + panel.Height), 96, 96, PixelFormats.Pbgra32);
                var drawing = new DrawingVisual();
                using (var d = drawing.RenderOpen())
                {
                    d.DrawRectangle(new SolidColorBrush(Color.FromRgb(58, 70, 83)), null, new Rect(0, 0, bitmap.Width, bitmap.Height));
                    if (main.TokenReminderPopup.IsOpen) d.DrawRectangle(new VisualBrush(bubble), null, new Rect(14, 0, bubble.ActualWidth, bubble.ActualHeight));
                    d.DrawImage(panel, new Rect(0, bubble.ActualHeight + 16, panel.Width, panel.Height));
                }
                bitmap.Render(drawing);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
            }
            var native = ShellDesktopIcons.Bounds(new WindowInteropHelper(main).Handle);
            var history = main.ChatHistory.ToArray();
            var quota = new TokenInfo(Guid.NewGuid().ToString("N"), "fixture", DateTimeOffset.UtcNow.AddDays(1), ["light", "pro"], 5000, 0, 0, false);
            TokenInfo? current = quota; var fail = false; var calls = 0;
            TaskCompletionSource<TokenInfo?>? pending = null;
            main.BindTokenReminder(_ => { calls++; return pending?.Task ?? (fail ? Task.FromException<TokenInfo?>(new InvalidOperationException("fixture offline")) : Task.FromResult<TokenInfo?>(current)); });
            await main.RefreshTokenReminderAsync(); await Task.Delay(80); await Render("low");
            Check(main.TokenReminderPopup.IsOpen && main.TokenReminderText.Text.Contains("5,000") && main.TokenReminderMenu.IsEnabled, "low settled balance opens compact dismissible popup");
            var popupHandle = ((HwndSource)PresentationSource.FromVisual(main.TokenReminderBubble)).Handle;
            var popupBounds = ShellDesktopIcons.Bounds(popupHandle)!.Value;
            Check((DesktopLayer.GetStyle(popupHandle, -20).ToInt64() & 8) == 0, "reminder popup does not become an always-on-top app overlay");
            var cover = new Window { Title = "Aurora reminder layer fixture", Left = popupBounds.X / VisualTreeHelper.GetDpi(main).DpiScaleX,
                Top = popupBounds.Y / VisualTreeHelper.GetDpi(main).DpiScaleY, Width = 300, Height = 150, ShowInTaskbar = false };
            try
            {
                cover.Show(); await Task.Delay(80);
                Check(WindowFromPoint(new NativePoint { X = popupBounds.X + 40, Y = popupBounds.Y + 20 }) != popupHandle,
                    "ordinary foreground window covers desktop reminder");
            }
            finally { cover.Close(); }
            Check(popupBounds.Y + popupBounds.Height <= main.ChatSurface.PointToScreen(new Point(0, 0)).Y && native == ShellDesktopIcons.Bounds(new WindowInteropHelper(main).Handle), "native popup sits above Aurora without resizing chat HWND");
            main.TokenReminderHide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            current = quota with { UsedTokens = 100 }; await main.RefreshTokenReminderAsync();
            Check(!main.TokenReminderPopup.IsOpen && main.TokenReminderMenu.IsEnabled, "dismissal survives subsequent lower balance poll");
            main.TokenReminderMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); await Task.Delay(40);
            Check(main.TokenReminderPopup.IsOpen, "context menu restores current reminder");
            current = quota with { ReservedTokens = 5000 }; await main.RefreshTokenReminderAsync();
            Check(main.TokenReminderText.Text.Contains("4,900"), "temporary full reservation does not replace settled balance with false zero");
            current = quota with { TokenLimit = 20000 }; await main.RefreshTokenReminderAsync();
            Check(!main.TokenReminderPopup.IsOpen && !main.TokenReminderMenu.IsEnabled, "recovered balance clears low episode");
            current = quota; await main.RefreshTokenReminderAsync();
            Check(main.TokenReminderPopup.IsOpen, "next low balance episode is shown after recovery");
            main.TokenReminderHide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            current = quota with { ReminderThreshold = 6000 }; await main.RefreshTokenReminderAsync();
            Check(main.TokenReminderPopup.IsOpen, "changed web threshold resets dismissal");
            current = quota with { ReminderThreshold = 0 }; await main.RefreshTokenReminderAsync();
            Check(!main.TokenReminderPopup.IsOpen, "zero reminder threshold disables popup");
            current = quota with { UsedTokens = 7000 }; await main.RefreshTokenReminderAsync(); await Render("exhausted");
            Check(main.TokenReminderPopup.IsOpen && main.TokenReminderTitle.Text.Contains("已用尽") && main.TokenReminderText.Text == "剩余 0 Token", "overdrawn actual usage displays zero and exhausted status");
            fail = true; await main.RefreshTokenReminderAsync();
            Check(!main.TokenReminderPopup.IsOpen && !main.TokenReminderMenu.IsEnabled, "network failure hides stale balance without a chat message");
            fail = false; current = quota; await main.RefreshTokenReminderAsync();
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var watch = Stopwatch.StartNew();
            do { await Task.Delay(12); angles.Add(main.ThinkingRotation.Angle); main.RepositionTokenReminder(); } while (main.ThinkingRotation.HasAnimatedProperties && watch.ElapsedMilliseconds < 2000);
            var clickDuration = watch.Elapsed.TotalMilliseconds;
            await Task.Delay(150); await Render("expanded");
            Check(main.HistoryExpanded && main.MessageMotionClean && main.ThinkingRotation.Angle == 0 &&
                (!SystemParameters.ClientAreaAnimation || angles.Min() < -300), "click to expand completes a full revolution and cleans the clock");
            popupHandle = ((HwndSource)PresentationSource.FromVisual(main.TokenReminderBubble)).Handle;
            popupBounds = ShellDesktopIcons.Bounds(popupHandle)!.Value;
            Check(popupBounds.Y + popupBounds.Height <= main.ChatSurface.PointToScreen(new Point(0, 0)).Y && native == ShellDesktopIcons.Bounds(new WindowInteropHelper(main).Handle), "popup follows expanded visible chat top with unchanged native allocation");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(70);
            var from = main.ThinkingRotation.Angle;
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!SystemParameters.ClientAreaAnimation || Math.Abs(main.ThinkingRotation.Angle - from) < 12, "rapid icon click retains current angle before full-turn transition");
            await SettleClick();
            Check(main.MessageMotionClean && main.ThinkingRotation.Angle == 0, "rapid reversal ends upright with no stale clock");
            main.ProVariant.IsChecked = true; await Task.Delay(850);
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await SettleClick();
            var proAngles = new List<double>();
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); watch.Restart();
            do { await Task.Delay(12); proAngles.Add(main.ThinkingRotation.Angle); } while (main.ThinkingRotation.HasAnimatedProperties && watch.ElapsedMilliseconds < 2000);
            var proClickDuration = watch.Elapsed.TotalMilliseconds;
            await Task.Delay(120);
            Check(main.SelectedVariant == AgentVariant.Pro && main.HistoryExpanded && main.MessageMotionClean &&
                (!SystemParameters.ClientAreaAnimation || proAngles.Min() < -300), "pro mark also expands with a complete revolution");
            pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var oldQuery = main.RefreshTokenReminderAsync(); var oldPending = pending; pending = null;
            current = quota with { Id = Guid.NewGuid().ToString("N"), ReminderThreshold = 0 }; main.ResetTokenReminder();
            oldPending.SetResult(quota); await oldQuery;
            Check(!main.TokenReminderPopup.IsOpen, "previous account query cannot replace a reset connection snapshot");
            current = quota; await main.RefreshTokenReminderAsync();
            main.Hide(); Check(!main.TokenReminderPopup.IsOpen, "hiding Aurora hides attached reminder");
            main.Show(); await Task.Delay(60); await main.RefreshTokenReminderAsync();
            Check(main.TokenReminderPopup.IsOpen && calls > 0, "show restores fresh reminder through injected reader");
            Check(main.ChatHistory.SequenceEqual(history), "reminder never enters chat history or planner context");
            pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var lateQuery = main.RefreshTokenReminderAsync();
            main.Close(); Check(main.TokenReminderClean, "close releases polling, callback, popup and subscriptions");
            pending.SetResult(quota); await lateQuery;
            Check(main.TokenReminderClean, "late query result cannot reopen popup after close");
            File.WriteAllText(Path.Combine(output, "reminder.json"), JsonSerializer.Serialize(new { checks = checks.Count, names = checks, angles, proAngles, click_duration_ms = clickDuration, pro_click_duration_ms = proClickDuration }, JsonData.Options));
            Application.Current.Shutdown();
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
}

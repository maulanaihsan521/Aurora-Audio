using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AuroraAudio.Core.Contracts;
using AuroraAudio.ViewModels;
using AuroraAudio.Views;

namespace AuroraAudio.App;

/// <summary>
/// Off-screen renderer used for UI verification against the reference design.
/// It renders the real ShellView bound to the real view models (live loopback engine,
/// real SQLite data) at the reference resolution of 1672x941 and saves PNGs.
/// </summary>
internal static class ScreenshotRunner
{
    public const double RefWidth = 1672;
    public const double RefHeight = 941;

    public static async Task<int> RunAsync(MainViewModel vm, string outDir, IReadOnlyList<string> pages,
        string theme, IUserDialogService dialogs, double width = RefWidth, double height = RefHeight)
    {
        Directory.CreateDirectory(outDir);
        bool dark = string.Equals(theme, "dark", StringComparison.OrdinalIgnoreCase);
        width = Math.Clamp(width, 820, 5000);
        height = Math.Clamp(height, 600, 3500);

        await vm.InitializeAsync().ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(vm.Session.InitializeError))
        {
            Console.Error.WriteLine($"[INIT-ERROR] {vm.Session.InitializeError}");
        }

        // Forced CLI theme wins over the saved setting (applied after InitializeAsync,
        // which otherwise re-applies app_settings.theme).
        vm.ThemeChangeRequested += (_, isDark) => ThemeManager.ApplyTheme(isDark);
        vm.ApplyTheme(dark);
        ThemeManager.ApplyTheme(dark);

        // Build the shell tree once; it has no Window host so no window is shown.
        var host = new Grid
        {
            Width = width,
            Height = height,
            DataContext = vm,
            UseLayoutRounding = true,
            SnapsToDevicePixels = true
        };
        host.SetResourceReference(Panel.BackgroundProperty, "AppFrameBrush");

        var shell = new ShellView
        {
            Width = width,
            Height = height,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        host.Children.Add(shell);

        // Give the loopback engine time to poll real metrics before the first capture.
        await PumpAsync(1100).ConfigureAwait(true);

        int index = 0;
        foreach (var page in pages)
        {
            vm.NavigateTo(page);
            // Equalizer is the initial page; force a refresh so live metrics are current.
            if (index == 0 && page == "equalizer") vm.Equalizer.RefreshFromSession();

            await PumpAsync(page switch
            {
                "equalizer" or "dashboard" => 750,
                "diagnostics" => 1300,
                "presets" or "devices" => 600,
                _ => 450
            }).ConfigureAwait(true);

            ApplyThemeRefresh(host, width, height);
            Render(host, Path.Combine(outDir, $"{page}-{theme}.png"), width, height);
            index++;
        }

        return 0;
    }

    private static async Task PumpAsync(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds)
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Task.Delay(40);
        await Dispatcher.Yield(DispatcherPriority.Render);
    }

    private static void ApplyThemeRefresh(FrameworkElement host, double width, double height)
    {
        host.Measure(new Size(width, height));
        host.Arrange(new Rect(0, 0, width, height));
        host.UpdateLayout();
        // Force one more layout pass so charts redraw with final sizes and theme resources.
        host.InvalidateVisual();
        host.UpdateLayout();
    }

    private static void Render(FrameworkElement host, string path, double width, double height)
    {
        int pixelWidth = (int)Math.Round(width);
        int pixelHeight = (int)Math.Round(height);
        var rtb = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(host);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }
}

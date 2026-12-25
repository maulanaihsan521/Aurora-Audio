using System.IO;
using System.Windows;
using System.Windows.Shell;
using System.Windows.Threading;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Infrastructure;
using AuroraAudio.Services;
using AuroraAudio.ViewModels;
using AuroraAudio.Views;

namespace AuroraAudio.App;

/// <summary>
/// Application entry point and composition root. Wires SQLite, native bridge services,
/// the audio session, view models and the optional CLI automation modes:
///   --minimized                     start minimized (used by the Run entry)
///   --page &lt;key&gt;                    open a specific page at startup
///   --screenshot &lt;dir&gt; [--pages a,b] [--theme light|dark]
///                                   render pages off-screen at the reference size (1672x941)
///   --db &lt;path&gt;                     use an explicit SQLite database file
/// </summary>
public partial class App : Application
{
    private static readonly string[] AllPages =
    {
        "dashboard", "equalizer", "parametric", "effects", "headphone",
        "devices", "presets", "diagnostics", "settings", "about"
    };

    private MainViewModel? _vm;
    private WpfUserDialogService? _dialogs;
    private bool _disposed;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Every view model captures SynchronizationContext.Current as its UI dispatcher.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

        var options = ParseArgs(e.Args);
        string? dbPath = options.GetValueOrDefault("db");
        string? screenshotDir = options.GetValueOrDefault("screenshot");
        string theme = (options.GetValueOrDefault("theme") ?? "light").ToLowerInvariant();
        bool screenshotMode = !string.IsNullOrWhiteSpace(screenshotDir);

        _dialogs = new WpfUserDialogService();

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                _vm?.Session.Log.Error("App", $"Unhandled UI exception: {args.Exception}");
                if (screenshotMode)
                {
                    Console.Error.WriteLine($"[UI-EXCEPTION] {args.Exception}");
                }
                else
                {
                    _dialogs?.Alert("Terjadi Kesalahan", args.Exception.Message);
                }
            }
            catch { /* never crash inside the handler */ }
            args.Handled = true;
        };

        try
        {
            var store = new SqlitePresetStore(dbPath);
            var log = new LogService(store);
            var engine = new AudioEngineService((level, message) => log.Write(level, "Engine", message));
            var devices = new DeviceService((level, message) => log.Write(level, "Devices", message));
            var apo = new ApoStatusService(devices, engine);
            var diagnostics = new DiagnosticService(engine, devices, store, apo, log);
            var session = new AudioSession(store, engine, devices, apo, log, diagnostics);
            var startup = new StartupRegistrationService();

            var vm = new MainViewModel(session, _dialogs, startup);
            _vm = vm;
            log.Info("App", $"Aurora Audio Professional {AppInfo.Version} dimulai ({(screenshotMode ? "mode screenshot" : "mode interaktif")}).");

            if (screenshotMode)
            {
                var pages = ParsePages(options.GetValueOrDefault("pages"));
                double shotWidth = ParseDimension(options.GetValueOrDefault("width"), ScreenshotRunner.RefWidth);
                double shotHeight = ParseDimension(options.GetValueOrDefault("height"), ScreenshotRunner.RefHeight);
                int code = await ScreenshotRunner.RunAsync(vm, screenshotDir!, pages, theme, _dialogs, shotWidth, shotHeight).ConfigureAwait(true);
                Shutdown(code);
                return;
            }

            var window = new MainWindow { DataContext = vm };
            MainWindow = window;
            bool startMinimized = options.ContainsKey("minimized");
            if (startMinimized) window.WindowState = WindowState.Minimized;
            window.Show();

            await vm.InitializeAsync().ConfigureAwait(true);

            string? initialPage = options.GetValueOrDefault("page");
            if (!string.IsNullOrWhiteSpace(initialPage)) vm.NavigateTo(initialPage.Trim().ToLowerInvariant());

            if (!string.IsNullOrWhiteSpace(vm.Session.InitializeError))
            {
                _dialogs.Alert("Inisialisasi Gagal", vm.Session.InitializeError);
            }
        }
        catch (Exception ex)
        {
            try
            {
                _vm?.Session.Log.Error("App", $"Startup gagal: {ex}");
                if (screenshotMode)
                {
                    Console.Error.WriteLine($"[STARTUP-EXCEPTION] {ex}");
                    Shutdown(1);
                }
                else
                {
                    _dialogs?.Alert("Aurora Audio Gagal Dimulai", ex.Message);
                }
            }
            catch { }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!_disposed)
        {
            _disposed = true;
            try { _vm?.Shutdown(); } catch { }
        }
        base.OnExit(e);
    }

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (!a.StartsWith("--", StringComparison.Ordinal)) continue;
            string key = a[2..];
            int eq = key.IndexOf('=');
            if (eq >= 0)
            {
                result[key[..eq]] = key[(eq + 1)..].Trim('"');
                continue;
            }
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                result[key] = args[++i].Trim('"');
            }
            else
            {
                result[key] = "true";
            }
        }
        return result;
    }

    private static double ParseDimension(string? value, double fallback)
        => double.TryParse(value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double d) && d > 0 ? d : fallback;

    private static IReadOnlyList<string> ParsePages(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Equals("all", StringComparison.OrdinalIgnoreCase))
            return AllPages;
        var requested = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.ToLowerInvariant())
            .Where(p => AllPages.Contains(p))
            .Distinct()
            .ToList();
        return requested.Count > 0 ? requested : AllPages;
    }
}

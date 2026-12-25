using System.Collections.ObjectModel;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly AudioSession _session;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private PageViewModelBase? _currentPage;
    private NavigationItem? _selectedNavigation;
    private bool _isDarkMode;
    private string _currentPageKey = "equalizer";
    private string _toastMessage = string.Empty;
    private bool _isToastVisible;
    private int _toastVersion;
    private int _statusQueued;
    private long _lastStatusTick;
    private bool _isInitialized;

    private static readonly Dictionary<string, (string Title, string Subtitle, IconKind Icon)> PageMeta = new()
    {
        ["dashboard"] = ("Dashboard", "Ringkasan monitor audio dan status sistem", IconKind.Home),
        ["equalizer"] = ("Equalizer", "Sesuaikan suara sesuai preferensi Anda", IconKind.Equalizer),
        ["parametric"] = ("Parametric EQ", "Kontrol presisi untuk setiap frekuensi", IconKind.Parametric),
        ["effects"] = ("Effects", "Warna suara, dinamika, dan ruang stereo", IconKind.Effects),
        ["headphone"] = ("Headphone", "Koreksi respons frekuensi headphone Anda", IconKind.Headphone),
        ["devices"] = ("Devices", "Perangkat audio yang terdeteksi di Windows", IconKind.Devices),
        ["presets"] = ("Presets", "Pilih, simpan, dan kelola preset suara", IconKind.Presets),
        ["diagnostics"] = ("Diagnostics", "Pemeriksaan kesehatan sistem secara nyata", IconKind.Diagnostics),
        ["settings"] = ("Settings", "Preferensi aplikasi dan mode audio", IconKind.Settings),
        ["about"] = ("About", "Tentang Aurora Audio Professional", IconKind.Info)
    };

    public MainViewModel(AudioSession session, IUserDialogService dialogs, StartupRegistrationService startup)
    {
        _session = session;

        Dashboard = new DashboardViewModel(session, NavigateTo);
        Equalizer = new EqualizerViewModel(session);
        Parametric = new ParametricViewModel(session);
        Effects = new EffectsViewModel(session);
        Headphone = new HeadphoneViewModel(session);
        Devices = new DevicesViewModel(session);
        Presets = new PresetsViewModel(session, dialogs);
        Diagnostics = new DiagnosticsViewModel(session, dialogs);
        Settings = new SettingsViewModel(session, dialogs, startup, ApplyTheme);
        About = new AboutViewModel(session);

        NavigateCommand = new RelayCommand(p => { if (p is string key) NavigateTo(key); });
        ToggleThemeCommand = new RelayCommand(() => IsDarkMode = !IsDarkMode);

        var keys = new[] { "dashboard", "equalizer", "parametric", "effects", "headphone", "devices", "presets", "diagnostics", "settings", "about" };
        foreach (var key in keys)
        {
            var meta = PageMeta[key];
            Navigation.Add(new NavigationItem { Key = key, Title = meta.Title, Icon = meta.Icon });
        }
        _selectedNavigation = Navigation.First(n => n.Key == "equalizer");
        _selectedNavigation.IsSelected = true;
        _currentPage = Equalizer;
        _currentPageKey = "equalizer";

        _session.Toast += (_, msg) => ShowToast(msg);
        _session.Engine.SnapshotUpdated += OnEngineSnapshot;
        _session.DevicesChanged += (_, _) => PostStatusUpdate(force: true);
        _session.ApoStatusChanged += (_, _) => PostStatusUpdate(force: true);
        _session.SettingsChanged += (_, _) => OnUi(() =>
        {
            var dark = string.Equals(_session.Settings.Theme, "dark", StringComparison.OrdinalIgnoreCase);
            if (dark != _isDarkMode)
            {
                _isDarkMode = dark;
                RaisePropertyChanged(nameof(IsDarkMode));
                ThemeChangeRequested?.Invoke(this, _isDarkMode);
            }
            UpdateStatusBar();
        });
        _session.StateChanged += (_, _) => PostStatusUpdate(force: false);

        UpdateStatusBar();
    }

    public ObservableCollection<NavigationItem> Navigation { get; } = new();
    public RelayCommand NavigateCommand { get; }
    public RelayCommand ToggleThemeCommand { get; }

    public DashboardViewModel Dashboard { get; }
    public EqualizerViewModel Equalizer { get; }
    public ParametricViewModel Parametric { get; }
    public EffectsViewModel Effects { get; }
    public HeadphoneViewModel Headphone { get; }
    public DevicesViewModel Devices { get; }
    public PresetsViewModel Presets { get; }
    public DiagnosticsViewModel Diagnostics { get; }
    public SettingsViewModel Settings { get; }
    public AboutViewModel About { get; }

    public AudioSession Session => _session;

    public event EventHandler<bool>? ThemeChangeRequested;

    public bool IsInitialized { get => _isInitialized; private set => SetProperty(ref _isInitialized, value); }
    public string CurrentPageKey => _currentPageKey;
    public string PageTitle => PageMeta[_currentPageKey].Title;
    public string PageSubtitle => PageMeta[_currentPageKey].Subtitle;
    public PageViewModelBase? CurrentPage { get => _currentPage; private set => SetProperty(ref _currentPage, value); }
    public NavigationItem? SelectedNavigation
    {
        get => _selectedNavigation;
        private set => SetProperty(ref _selectedNavigation, value);
    }

    public bool IsDarkMode
    {
        get => _isDarkMode;
        set
        {
            if (value == _isDarkMode) return;
            Settings.IsDarkMode = value;
        }
    }

    // ---------------- Status bar ----------------
    private string _outputDeviceName = "Belum tersedia.";
    private string _sampleRateText = "Belum tersedia.";
    private string _latencyText = "Belum tersedia.";
    private string _cpuText = "Belum tersedia.";
    private string _engineStateLabel = "Belum tersedia.";
    private bool _isEngineRunning;
    private bool _footerError;
    private string _footerTitle = "Monitor Siaga";
    private string _footerSubtitle = "Belum berjalan — tekan Mulai";
    private string _footerDetail = "APO system-wide: Not Available";

    public string OutputDeviceName { get => _outputDeviceName; private set => SetProperty(ref _outputDeviceName, value); }
    public string SampleRateText { get => _sampleRateText; private set => SetProperty(ref _sampleRateText, value); }
    public string LatencyText { get => _latencyText; private set => SetProperty(ref _latencyText, value); }
    public string CpuText { get => _cpuText; private set => SetProperty(ref _cpuText, value); }
    public string EngineStateLabel { get => _engineStateLabel; private set => SetProperty(ref _engineStateLabel, value); }
    public bool IsEngineRunning
    {
        get => _isEngineRunning;
        private set
        {
            if (SetProperty(ref _isEngineRunning, value)) RaisePropertyChanged(nameof(FooterRunning));
        }
    }

    public string ToastMessage { get => _toastMessage; private set => SetProperty(ref _toastMessage, value); }
    public bool IsToastVisible { get => _isToastVisible; private set => SetProperty(ref _isToastVisible, value); }

    // Sidebar footer card (honest loopback monitor state; never claims system-wide processing)
    public bool FooterRunning => IsEngineRunning;
    public bool FooterError { get => _footerError; private set => SetProperty(ref _footerError, value); }
    public string FooterTitle { get => _footerTitle; private set => SetProperty(ref _footerTitle, value); }
    public string FooterSubtitle { get => _footerSubtitle; private set => SetProperty(ref _footerSubtitle, value); }
    public string FooterDetail { get => _footerDetail; private set => SetProperty(ref _footerDetail, value); }

    public async Task InitializeAsync()
    {
        await _session.InitializeAsync().ConfigureAwait(true);
        OnUi(() =>
        {
            var dark = string.Equals(_session.Settings.Theme, "dark", StringComparison.OrdinalIgnoreCase);
            ApplyTheme(dark);
            foreach (var page in EnumeratePages()) page.RefreshFromSession();
            UpdateStatusBar();
            IsInitialized = true;
        });
    }

    private IEnumerable<PageViewModelBase> EnumeratePages()
    {
        yield return Dashboard;
        yield return Equalizer;
        yield return Parametric;
        yield return Effects;
        yield return Headphone;
        yield return Devices;
        yield return Presets;
        yield return Diagnostics;
        yield return Settings;
        yield return About;
    }

    public void NavigateTo(string key)
    {
        if (!PageMeta.ContainsKey(key) || key == _currentPageKey) return;
        if (_currentPageKey == "dashboard") Dashboard.IsActive = false;
        foreach (var item in Navigation) item.IsSelected = item.Key == key;
        SelectedNavigation = Navigation.First(n => n.Key == key);
        _currentPageKey = key;
        CurrentPage = key switch
        {
            "dashboard" => Dashboard,
            "equalizer" => Equalizer,
            "parametric" => Parametric,
            "effects" => Effects,
            "headphone" => Headphone,
            "devices" => Devices,
            "presets" => Presets,
            "diagnostics" => Diagnostics,
            "settings" => Settings,
            "about" => About,
            _ => Equalizer
        };
        if (key == "dashboard") Dashboard.IsActive = true;
        RaisePropertyChanged(nameof(CurrentPageKey));
        RaisePropertyChanged(nameof(PageTitle));
        RaisePropertyChanged(nameof(PageSubtitle));
        CurrentPage?.RefreshFromSession();
        _ = CurrentPage?.OnNavigatedToAsync();
    }

    public void ApplyTheme(bool dark)
    {
        if (_isDarkMode == dark)
        {
            ThemeChangeRequested?.Invoke(this, dark);
            return;
        }
        _isDarkMode = dark;
        RaisePropertyChanged(nameof(IsDarkMode));
        ThemeChangeRequested?.Invoke(this, dark);
    }

    private void OnEngineSnapshot(object? sender, EventArgs e) => PostStatusUpdate(force: false);

    private void PostStatusUpdate(bool force)
    {
        if (!force)
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            // Update status bar at most 5x per second unless forced.
            if ((now - _lastStatusTick) / (double)System.Diagnostics.Stopwatch.Frequency < 0.18) return;
            _lastStatusTick = now;
        }
        if (Interlocked.Exchange(ref _statusQueued, 1) == 1) return;
        OnUi(() =>
        {
            Interlocked.Exchange(ref _statusQueued, 0);
            // Dashboard refreshes itself through its own snapshot/session handlers;
            // do not duplicate its work from the global status-bar tick.
            UpdateStatusBar();
        });
    }

    private void UpdateStatusBar()
    {
        var s = _session.Engine.Snapshot;
        bool running = s.IsRunning;
        bool error = !running && s.LastError != 0;
        var defaultOutput = _session.Devices.Snapshot.DefaultOutput?.Name.Trim() ?? "Belum tersedia.";
        var sampleRate = running && s.SampleRate > 0 ? $"{s.SampleRate:N0} Hz" : "Belum tersedia.";

        OutputDeviceName = string.IsNullOrWhiteSpace(s.DeviceName) ? defaultOutput : s.DeviceName;
        SampleRateText = sampleRate;
        LatencyText = s.StreamLatencyAvailable ? $"{s.StreamLatencyMs:0.0} ms" : "Belum tersedia.";
        CpuText = running ? $"{s.CpuPercent:0.0}%" : "Belum tersedia.";
        EngineStateLabel = running ? "Monitor aktif" : (s.LastError != 0 ? "Error" : "Berhenti");
        IsEngineRunning = running;
        FooterError = error;
        FooterTitle = running ? "Monitor Loopback" : error ? "Monitor Error" : "Monitor Siaga";
        FooterSubtitle = running ? $"WASAPI aktif • {sampleRate}" : error ? "Gagal memulai — lihat Diagnostics" : "Belum berjalan — tekan Mulai";
        FooterDetail = $"APO system-wide: {_session.ApoStatus.StatusLabel}";
    }

    private void ShowToast(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        OnUi(() =>
        {
            int version = ++_toastVersion;
            ToastMessage = message;
            IsToastVisible = true;
            _ = Task.Delay(3400).ContinueWith(_ => OnUi(() =>
            {
                if (version == _toastVersion) IsToastVisible = false;
            }));
        });
    }

    private void OnUi(Action action)
    {
        if (_ui == null || SynchronizationContext.Current == _ui) action();
        else _ui.Post(_ => action(), null);
    }

    public void Shutdown() => _session.Dispose();
}

using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Core.Native;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class SettingsViewModel : PageViewModelBase
{
    private readonly AudioSession _session;
    private readonly IUserDialogService _dialogs;
    private readonly StartupRegistrationService _startup;
    private readonly Action<bool> _applyTheme;
    private bool _suppress;

    public SettingsViewModel(AudioSession session, IUserDialogService dialogs,
        StartupRegistrationService startup, Action<bool> applyTheme)
    {
        _session = session;
        _dialogs = dialogs;
        _startup = startup;
        _applyTheme = applyTheme;
        _session.SettingsChanged += (_, _) => OnUi(RefreshFromSession);
        _session.ApoStatusChanged += (_, _) => OnUi(RefreshSystemFacts);

        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);
        ResetSettingsCommand = new AsyncRelayCommand(ResetAsync);
        SelectUiFpsCommand = new RelayCommand(p =>
        {
            if (p is string s && int.TryParse(s, out int fps)) UiFps = fps;
        });
        RefreshFromSession();
    }

    public RelayCommand OpenDataFolderCommand { get; }
    public AsyncRelayCommand ResetSettingsCommand { get; }
    public RelayCommand SelectUiFpsCommand { get; }

    public IReadOnlyList<AudioModeOption> AudioModes => AudioModeCatalog.All;
    public IReadOnlyList<int> UiFpsOptions { get; } = new[] { 15, 30 };
    public string LanguageLabel => "Bahasa Indonesia";
    public string DataFolder => Path.GetDirectoryName(_session.Store.DatabasePath) ?? AppContext.BaseDirectory;
    public string DatabasePath => _session.Store.DatabasePath;
    public string ApoStatusLabel => _session.ApoStatus.StatusLabel;
    public string ApoDetail => _session.ApoStatus.Detail;

    public bool IsDarkMode
    {
        get => string.Equals(_session.Settings.Theme, "dark", StringComparison.OrdinalIgnoreCase);
        set
        {
            if (_suppress) return;
            if (value == IsDarkMode) return;
            _ = SetThemeAsync(value);
        }
    }

    private async Task SetThemeAsync(bool dark)
    {
        var theme = dark ? "dark" : "light";
        _applyTheme(dark);
        await _session.UpdateSettingsAsync(s => s.Theme = theme, applyAudio: false).ConfigureAwait(true);
        _session.Log.Info("Settings", $"Tema diubah ke {(dark ? "gelap" : "terang")}.");
        RaisePropertyChanged(nameof(IsDarkMode));
    }

    public AudioModeOption? SelectedAudioMode
    {
        get => AudioModeCatalog.All.FirstOrDefault(o =>
            string.Equals(o.Name, _session.Settings.AudioMode, StringComparison.OrdinalIgnoreCase)) ?? AudioModeCatalog.All[0];
        set
        {
            if (_suppress || value == null) return;
            if (string.Equals(value.Name, _session.Settings.AudioMode, StringComparison.OrdinalIgnoreCase)) return;
            _ = SetAudioModeAsync(value);
        }
    }

    private async Task SetAudioModeAsync(AudioModeOption option)
    {
        await _session.UpdateSettingsAsync(s =>
        {
            s.AudioMode = option.Name;
            s.FftSize = option.FftSize;
        }).ConfigureAwait(true);
        _session.Log.Info("Settings", $"Mode audio diubah ke '{option.Name}' (FFT {option.FftSize}).");
        _session.Notify($"Mode audio: {option.Name} (FFT {option.FftSize}).");
        RaisePropertyChanged(nameof(SelectedAudioMode));
        RaisePropertyChanged(nameof(FftSummary));
    }

    public int UiFps
    {
        get => _session.Settings.UiFps <= 15 ? 15 : 30;
        set
        {
            if (_suppress || value == UiFps) return;
            _ = SetUiFpsAsync(value);
        }
    }

    private async Task SetUiFpsAsync(int fps)
    {
        await _session.UpdateSettingsAsync(s => s.UiFps = fps <= 15 ? 15 : 30, applyAudio: false).ConfigureAwait(true);
        RaisePropertyChanged(nameof(UiFps));
    }

    public string FftSummary => $"FFT {_session.Settings.FftSize} titik untuk analyzer loopback. Mode: {_session.Settings.AudioMode}.";

    public bool StartWithWindows
    {
        get => _session.Settings.StartWithWindows && _startup.IsRegistered();
        set
        {
            if (_suppress) return;
            if (value == StartWithWindows) return;
            _ = SetStartWithWindowsAsync(value);
        }
    }

    private async Task SetStartWithWindowsAsync(bool enable)
    {
        var question = enable
            ? "Aktifkan 'Mulai otomatis saat Windows masuk'? Aplikasi akan menambahkan entri di HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run untuk pengguna ini."
            : "Nonaktifkan 'Mulai otomatis saat Windows masuk'? Entri Aurora Audio akan dihapus dari HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run.";
        if (!_dialogs.Confirm("Mulai Otomatis dengan Windows", question))
        {
            RaisePropertyChanged(nameof(StartWithWindows));
            return;
        }
        try
        {
            _startup.SetEnabled(enable);
            await _session.UpdateSettingsAsync(s => s.StartWithWindows = enable, applyAudio: false).ConfigureAwait(true);
            _session.Log.Info("Settings", $"Mulai dengan Windows {(enable ? "diaktifkan" : "dinonaktifkan")} (HKCU Run).");
            _session.Notify(enable ? "Aurora Audio akan mulai otomatis saat Windows masuk." : "Mulai otomatis dinonaktifkan.");
        }
        catch (Exception ex)
        {
            _dialogs.Alert("Gagal Mengubah Startup", ex.Message);
            _session.Log.Error("Settings", $"Gagal mengubah HKCU Run: {ex.Message}");
        }
        RaisePropertyChanged(nameof(StartWithWindows));
    }

    private void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            _dialogs.OpenFolder(DataFolder);
        }
        catch (Exception ex)
        {
            _dialogs.Alert("Folder Data", ex.Message);
        }
    }

    private async Task ResetAsync()
    {
        if (!_dialogs.Confirm("Atur Ulang Pengaturan",
                "Kembalikan tema, mode audio, dan FPS UI ke bawaan? Pengaturan mulai otomatis dengan Windows juga akan dinonaktifkan bila aktif."))
            return;
        try
        {
            if (_startup.IsRegistered())
            {
                _startup.SetEnabled(false);
                _session.Log.Info("Settings", "Entri startup HKCU Run dihapus melalui atur ulang pengaturan.");
            }
        }
        catch (Exception ex)
        {
            _session.Log.Warn("Settings", $"Gagal menghapus startup: {ex.Message}");
        }
        _applyTheme(false);
        await _session.UpdateSettingsAsync(s =>
        {
            s.Theme = "light";
            s.AudioMode = "Hi-Res Quality";
            s.FftSize = 4096;
            s.UiFps = 30;
            s.StartWithWindows = false;
            s.Language = "id";
        }).ConfigureAwait(true);
        RefreshFromSession();
        _session.Notify("Pengaturan dikembalikan ke bawaan.");
    }

    public override void RefreshFromSession()
    {
        _suppress = true;
        try
        {
            RaisePropertyChanged(nameof(IsDarkMode));
            RaisePropertyChanged(nameof(SelectedAudioMode));
            RaisePropertyChanged(nameof(UiFps));
            RaisePropertyChanged(nameof(StartWithWindows));
            RaisePropertyChanged(nameof(FftSummary));
            RaisePropertyChanged(nameof(LanguageLabel));
        }
        finally { _suppress = false; }
        RefreshSystemFacts();
    }

    private void RefreshSystemFacts()
    {
        RaisePropertyChanged(nameof(DataFolder));
        RaisePropertyChanged(nameof(DatabasePath));
        RaisePropertyChanged(nameof(ApoStatusLabel));
        RaisePropertyChanged(nameof(ApoDetail));
    }
}

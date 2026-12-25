using System.Collections.ObjectModel;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class DevicesViewModel : PageViewModelBase
{
    private readonly AudioSession _session;
    private string _filter = "all";
    private AudioDevice? _selectedDevice;

    public DevicesViewModel(AudioSession session)
    {
        _session = session;
        _session.DevicesChanged += (_, _) => OnUi(Reload);
        _session.ApoStatusChanged += (_, _) => OnUi(RefreshApo);
        _session.SettingsChanged += (_, _) => OnUi(RefreshApo);

        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        SetFilterCommand = new RelayCommand(p =>
        {
            _filter = p as string ?? "all";
            ApplyFilter();
        });
        Reload();
    }

    public AsyncRelayCommand RefreshCommand { get; }
    public RelayCommand SetFilterCommand { get; }

    public ObservableCollection<AudioDevice> FilteredDevices { get; } = new();
    public AudioDevice? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (!SetProperty(ref _selectedDevice, value)) return;
            RaiseDetails();
        }
    }

    public bool IsFilterAll => _filter == "all";
    public bool IsFilterOutput => _filter == "output";
    public bool IsFilterInput => _filter == "input";
    public string SummaryText
    {
        get
        {
            var snap = _session.Devices.Snapshot;
            int outCount = snap.Devices.Count(d => d.IsRender);
            int inCount = snap.Devices.Count(d => !d.IsRender);
            return $"{outCount} output • {inCount} input terdeteksi via Core Audio";
        }
    }
    public string DefaultOutputName => string.IsNullOrWhiteSpace(_session.Devices.Snapshot.DefaultOutput?.Name)
        ? "Belum tersedia." : _session.Devices.Snapshot.DefaultOutput!.Name.Trim();
    public string DefaultInputName => string.IsNullOrWhiteSpace(_session.Devices.Snapshot.DefaultInput?.Name)
        ? "Belum tersedia." : _session.Devices.Snapshot.DefaultInput!.Name.Trim();
    public string SnapshotError => _session.Devices.Snapshot.Error;

    public string SelectedName => Clean(SelectedDevice?.Name);
    public string SelectedFlow => SelectedDevice == null ? "Belum tersedia." : SelectedDevice.IsRender ? "Output (Render)" : "Input (Capture)";
    public string SelectedManufacturer => Clean(SelectedDevice?.Manufacturer);
    public string SelectedChannels => SelectedDevice == null || SelectedDevice.Channels <= 0 ? "Belum tersedia." : $"{SelectedDevice.Channels} channel";
    public string SelectedSampleRate => SelectedDevice == null || SelectedDevice.SampleRate <= 0 ? "Belum tersedia." : $"{SelectedDevice.SampleRate:N0} Hz";
    public string SelectedBitDepth => SelectedDevice == null || SelectedDevice.BitsPerSample <= 0 ? "Belum tersedia." : SelectedDevice.BitsLabel;
    public string SelectedState => SelectedDevice == null || string.IsNullOrWhiteSpace(SelectedDevice.StateName) ? "Belum tersedia." : SelectedDevice.StateName;
    public string SelectedFormFactor => SelectedDevice == null || string.IsNullOrWhiteSpace(SelectedDevice.FormFactorName) ? "Belum tersedia." : SelectedDevice.FormFactorName;
    public string SelectedDefaultRole
    {
        get
        {
            var d = SelectedDevice;
            if (d == null) return "Belum tersedia.";
            var roles = new List<string>();
            if (d.IsDefaultConsole) roles.Add("Default Console");
            if (d.IsDefaultMultimedia) roles.Add("Default Multimedia");
            if (d.IsDefaultCommunications) roles.Add("Default Communications");
            return roles.Count > 0 ? string.Join(", ", roles) : "Bukan default";
        }
    }
    public string SelectedMixFormat
    {
        get
        {
            var d = SelectedDevice;
            if (d == null || d.MixSampleRate <= 0) return "Belum tersedia.";
            return $"{d.MixSampleRate:N0} Hz • {d.MixChannels} ch • {d.MixBitsPerSample}-bit{(d.MixIsFloat ? " float" : " PCM")}";
        }
    }
    public string SelectedPeriods
    {
        get
        {
            var d = SelectedDevice;
            if (d == null || (d.DefaultPeriodMs <= 0 && d.MinPeriodMs <= 0)) return "Belum tersedia.";
            return $"Default {d.DefaultPeriodMs:0.00} ms • Minimum {d.MinPeriodMs:0.00} ms";
        }
    }
    public string SelectedDeviceDesc => Clean(SelectedDevice?.DeviceDesc);
    public string SelectedId => Clean(SelectedDevice?.Id);
    public string SelectedInterface => Clean(SelectedDevice?.InterfaceName);

    public string ApoStatusLabel => _session.ApoStatus.StatusLabel;
    public string ApoDetail => _session.ApoStatus.Detail;
    public bool ApoActive => _session.ApoStatus.Active;

    private static string Clean(string? s) => string.IsNullOrWhiteSpace(s) ? "Belum tersedia." : s.Trim();

    private async Task RefreshAsync()
    {
        await _session.Devices.RefreshAsync().ConfigureAwait(false);
        _session.RefreshApoStatus();
        _session.Log.Info("Devices", "Daftar endpoint audio diperbarui.");
        OnUi(Reload);
    }

    public override void RefreshFromSession()
    {
        Reload();
        RefreshApo();
    }

    private void Reload()
    {
        var snap = _session.Devices.Snapshot;
        string? prevId = SelectedDevice?.Id;
        ApplyFilter(prevId);
        RaisePropertyChanged(nameof(SummaryText));
        RaisePropertyChanged(nameof(DefaultOutputName));
        RaisePropertyChanged(nameof(DefaultInputName));
        RaisePropertyChanged(nameof(SnapshotError));
    }

    private void ApplyFilter(string? preferId = null)
    {
        var snap = _session.Devices.Snapshot;
        IEnumerable<AudioDevice> query = snap.Devices;
        if (_filter == "output") query = query.Where(d => d.IsRender);
        else if (_filter == "input") query = query.Where(d => !d.IsRender);

        // Active/default endpoints first, then outputs before inputs, alphabetical.
        var ordered = query
            .OrderByDescending(d => d.Active)
            .ThenByDescending(d => d.IsDefault)
            .ThenBy(d => d.IsRender ? 0 : 1)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        string? keepId = preferId ?? SelectedDevice?.Id;
        FilteredDevices.Clear();
        foreach (var d in ordered) FilteredDevices.Add(d);
        SelectedDevice = FilteredDevices.FirstOrDefault(d => d.Id == keepId)
                         ?? FilteredDevices.FirstOrDefault(d => d.IsDefault)
                         ?? FilteredDevices.FirstOrDefault();

        RaisePropertyChanged(nameof(IsFilterAll));
        RaisePropertyChanged(nameof(IsFilterOutput));
        RaisePropertyChanged(nameof(IsFilterInput));
        RaisePropertyChanged(nameof(SummaryText));
        RaiseDetails();
    }

    private void RefreshApo()
    {
        RaisePropertyChanged(nameof(ApoStatusLabel));
        RaisePropertyChanged(nameof(ApoDetail));
        RaisePropertyChanged(nameof(ApoActive));
    }

    private void RaiseDetails()
    {
        RaisePropertyChanged(nameof(SelectedName));
        RaisePropertyChanged(nameof(SelectedFlow));
        RaisePropertyChanged(nameof(SelectedManufacturer));
        RaisePropertyChanged(nameof(SelectedChannels));
        RaisePropertyChanged(nameof(SelectedSampleRate));
        RaisePropertyChanged(nameof(SelectedBitDepth));
        RaisePropertyChanged(nameof(SelectedState));
        RaisePropertyChanged(nameof(SelectedFormFactor));
        RaisePropertyChanged(nameof(SelectedDefaultRole));
        RaisePropertyChanged(nameof(SelectedMixFormat));
        RaisePropertyChanged(nameof(SelectedPeriods));
        RaisePropertyChanged(nameof(SelectedDeviceDesc));
        RaisePropertyChanged(nameof(SelectedId));
        RaisePropertyChanged(nameof(SelectedInterface));
    }
}

using System.Collections.ObjectModel;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class EqualizerViewModel : PageViewModelBase
{
    private readonly AudioSession _session;
    private bool _suppressPresetSelection;
    private bool _suppressRefresh;

    public EqualizerViewModel(AudioSession session)
    {
        _session = session;
        _session.StateChanged += (_, _) => { if (!_suppressRefresh) OnUi(RefreshFromSession); };
        _session.PresetStateChanged += (_, _) => OnUi(RefreshPresetState);
        _session.PresetsChanged += (_, _) => OnUi(RefreshPresetState);
        _session.SettingsChanged += (_, _) => OnUi(() => RaisePropertyChanged(nameof(SelectedAudioMode)));

        ResetCommand = new AsyncRelayCommand(() => _session.ResetWorkingAsync());
        SaveCommand = new AsyncRelayCommand(() => _session.SaveCurrentPresetAsync());
        SelectBandCountCommand = new RelayCommand(p =>
        {
            if (p is string s && int.TryParse(s, out int n)) SetBandCount(n);
        });
    }

    public AsyncRelayCommand ResetCommand { get; }
    public AsyncRelayCommand SaveCommand { get; }
    public RelayCommand SelectBandCountCommand { get; }

    public IReadOnlyList<Preset> Presets => _session.Presets;
    public IReadOnlyList<AudioModeOption> AudioModes => AudioModeCatalog.All;

    public int BandCount => _session.Working.GraphicBandCount;
    public bool IsBand10 => BandCount == 10;
    public bool IsBand15 => BandCount == 15;
    public bool IsBand31 => BandCount == 31;
    public double[] Frequencies => DspConstants.GetGraphicFrequencies(BandCount);
    public double[] GraphicGainsView
    {
        get
        {
            var arr = new double[BandCount];
            for (int i = 0; i < arr.Length; i++)
                arr[i] = i < _session.Working.GraphicGains.Length ? _session.Working.GraphicGains[i] : 0;
            return arr;
        }
    }
    public double[] Curve { get; private set; } = new double[220];
    public int SampleRate => _session.SampleRate;

    public double PreampDb
    {
        get => _session.Working.PreampDb;
        set
        {
            var v = Math.Clamp(Math.Round(value, 1), -12.0, 12.0);
            if (Math.Abs(v - _session.Working.PreampDb) < 0.0001) return;
            ApplyWorking(s => s.PreampDb = v);
        }
    }

    public string PreampLabel => FormatDb(PreampDb);

    public AudioModeOption? SelectedAudioMode
    {
        get => AudioModeCatalog.All.FirstOrDefault(o =>
            string.Equals(o.Name, _session.Settings.AudioMode, StringComparison.OrdinalIgnoreCase)) ?? AudioModeCatalog.All[0];
        set
        {
            if (value == null) return;
            if (string.Equals(value.Name, _session.Settings.AudioMode, StringComparison.OrdinalIgnoreCase)) return;
            _ = ApplyAudioModeAsync(value);
        }
    }

    private async Task ApplyAudioModeAsync(AudioModeOption option)
    {
        await _session.UpdateSettingsAsync(s =>
        {
            s.AudioMode = option.Name;
            s.FftSize = option.FftSize;
        });
        _session.Log.Info("Audio", $"Mode audio diubah ke '{option.Name}' (FFT {option.FftSize}).");
        _session.Notify($"Mode audio: {option.Name} (FFT {option.FftSize}).");
        RaisePropertyChanged(nameof(SelectedAudioMode));
        SampleRateChanged();
    }

    public string CurrentPresetId
    {
        get => _session.CurrentPreset?.Id ?? string.Empty;
        set
        {
            if (_suppressPresetSelection || string.IsNullOrEmpty(value)) return;
            if (_session.CurrentPreset?.Id == value) return;
            _ = SelectPresetAsync(value);
        }
    }

    private async Task SelectPresetAsync(string id)
    {
        _suppressPresetSelection = true;
        try
        {
            await _session.SelectPresetAsync(id);
        }
        finally
        {
            _suppressPresetSelection = false;
            RefreshPresetState();
            RefreshFromSession();
        }
    }

    public bool IsDirty => _session.IsDirty;
    public string SaveButtonText => _session.IsDirty ? "Simpan •" : "Simpan";

    // Quick effects toggles
    public bool BassBoostOn
    {
        get => _session.Working.BassBoostEnabled;
        set { if (value != _session.Working.BassBoostEnabled) ApplyWorking(s => s.BassBoostEnabled = value); }
    }

    public bool LoudnessOn
    {
        get => _session.Working.LoudnessEnabled;
        set { if (value != _session.Working.LoudnessEnabled) ApplyWorking(s => s.LoudnessEnabled = value); }
    }

    public bool SurroundOn
    {
        get => _session.Working.SurroundEnabled;
        set { if (value != _session.Working.SurroundEnabled) ApplyWorking(s => s.SurroundEnabled = value); }
    }

    public bool LimiterOn
    {
        get => _session.Working.LimiterEnabled;
        set { if (value != _session.Working.LimiterEnabled) ApplyWorking(s => s.LimiterEnabled = value); }
    }

    // Master "Quick Effects" switch: enables or disables all four fast effects together.
    public bool QuickEffectsOn
    {
        get => BassBoostOn || LoudnessOn || SurroundOn || LimiterOn;
        set
        {
            if (value == QuickEffectsOn) return;
            ApplyWorking(s =>
            {
                s.BassBoostEnabled = value;
                s.LoudnessEnabled = value;
                s.SurroundEnabled = value;
                s.LimiterEnabled = value;
            });
        }
    }

    public void SetBandGain(int index, double gain)
    {
        if (index < 0 || index >= BandCount) return;
        gain = Math.Clamp(Math.Round(gain * 10) / 10.0, DspConstants.MinGraphicGainDb, DspConstants.MaxGraphicGainDb);
        if (Math.Abs(_session.Working.GraphicGains[index] - gain) < 0.0001) return;
        ApplyWorking(s => s.GraphicGains[index] = gain);
    }

    public void ResetBand(int index)
    {
        if (index < 0 || index >= BandCount) return;
        if (Math.Abs(_session.Working.GraphicGains[index]) < 0.0001) return;
        ApplyWorking(s => s.GraphicGains[index] = 0.0);
    }

    public void SetBandCount(int count)
    {
        if (count is not (10 or 15 or 31)) return;
        if (_session.Working.GraphicBandCount == count) return;
        ApplyWorking(s => s.GraphicBandCount = count);
    }

    private void ApplyWorking(Action<DspState> mutation)
    {
        _suppressRefresh = true;
        try
        {
            _session.Mutate(mutation);
        }
        finally
        {
            _suppressRefresh = false;
        }
        RefreshFromSession();
        RefreshPresetState();
    }

    private void SampleRateChanged()
    {
        RefreshFromSession();
    }

    public override void RefreshFromSession()
    {
        Curve = DspResponse.ComputeGraphicCurve(_session.Working, _session.SampleRate, 220);
        RaisePropertyChanged(nameof(BandCount));
        RaisePropertyChanged(nameof(IsBand10));
        RaisePropertyChanged(nameof(IsBand15));
        RaisePropertyChanged(nameof(IsBand31));
        RaisePropertyChanged(nameof(Frequencies));
        RaisePropertyChanged(nameof(GraphicGainsView));
        RaisePropertyChanged(nameof(Curve));
        RaisePropertyChanged(nameof(SampleRate));
        RaisePropertyChanged(nameof(PreampDb));
        RaisePropertyChanged(nameof(PreampLabel));
        RaisePropertyChanged(nameof(SelectedAudioMode));
        RaisePropertyChanged(nameof(BassBoostOn));
        RaisePropertyChanged(nameof(LoudnessOn));
        RaisePropertyChanged(nameof(SurroundOn));
        RaisePropertyChanged(nameof(LimiterOn));
        RaisePropertyChanged(nameof(QuickEffectsOn));
        RaisePropertyChanged(nameof(SaveButtonText));
    }

    public void RefreshPresetState()
    {
        RaisePropertyChanged(nameof(Presets));
        RaisePropertyChanged(nameof(CurrentPresetId));
        RaisePropertyChanged(nameof(IsDirty));
        RaisePropertyChanged(nameof(SaveButtonText));
    }

    private static string FormatDb(double db)
    {
        if (Math.Abs(db) < 0.05) return "0 dB";
        return (db > 0 ? "+" : "") + db.ToString("0.#") + " dB";
    }
}

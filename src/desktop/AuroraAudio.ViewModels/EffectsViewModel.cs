using AuroraAudio.Core.Models;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class EffectsViewModel : PageViewModelBase
{
    private readonly AudioSession _session;
    private bool _suppressRefresh;

    public EffectsViewModel(AudioSession session)
    {
        _session = session;
        _session.StateChanged += (_, _) => { if (!_suppressRefresh) OnUi(RefreshFromSession); };
        ResetEffectsCommand = new RelayCommand(ResetEffects);
    }

    public RelayCommand ResetEffectsCommand { get; }

    private DspState S => _session.Working;

    private void Set(Action<DspState> mutation)
    {
        _suppressRefresh = true;
        try { _session.Mutate(mutation); }
        finally { _suppressRefresh = false; }
        RefreshFromSession();
    }

    public override void RefreshFromSession()
    {
        // Every public property is computed from the working state; notify all.
        foreach (var name in new[]
        {
            nameof(BassBoostEnabled), nameof(BassBoostIntensity), nameof(BassBoostFrequencyHz), nameof(BassBoostGainDb),
            nameof(TrebleEnabled), nameof(TrebleIntensity), nameof(TrebleFrequencyHz), nameof(TrebleGainDb),
            nameof(CompressorEnabled), nameof(CompThresholdDb), nameof(CompRatio), nameof(CompAttackMs), nameof(CompReleaseMs),
            nameof(CompMakeupDb), nameof(CompKneeDb),
            nameof(LimiterEnabled), nameof(LimiterThresholdDb), nameof(LimiterCeilingDb), nameof(LimiterReleaseMs),
            nameof(StereoEnabled), nameof(StereoWidth), nameof(StereoBalance), nameof(StereoMonoBass),
            nameof(CrossfeedEnabled), nameof(CrossfeedIntensity), nameof(CrossfeedCutoffHz),
            nameof(SurroundEnabled), nameof(SurroundIntensity),
            nameof(LoudnessEnabled), nameof(LoudnessTargetDb), nameof(LoudnessSmoothingMs),
            nameof(CompressorSummary), nameof(BassSummary), nameof(StereoSummary)
        })
        {
            RaisePropertyChanged(name);
        }
    }

    // ---------------- Bass boost (low shelf) ----------------
    public bool BassBoostEnabled
    {
        get => S.BassBoostEnabled;
        set { if (value != S.BassBoostEnabled) Set(s => s.BassBoostEnabled = value); }
    }
    public double BassBoostIntensity
    {
        get => S.BassBoostIntensity;
        set { value = Math.Clamp(value, 0, 100); if (Math.Abs(value - S.BassBoostIntensity) > 0.01) Set(s => s.BassBoostIntensity = value); }
    }
    public double BassBoostFrequencyHz
    {
        get => S.BassBoostFrequencyHz;
        set { value = Math.Clamp(value, 40, 250); if (Math.Abs(value - S.BassBoostFrequencyHz) > 0.01) Set(s => s.BassBoostFrequencyHz = value); }
    }
    public double BassBoostGainDb
    {
        get => S.BassBoostGainDb;
        set { value = Math.Clamp(value, 0, 12); if (Math.Abs(value - S.BassBoostGainDb) > 0.01) Set(s => s.BassBoostGainDb = value); }
    }
    public string BassSummary => BassBoostEnabled
        ? $"{S.BassBoostFrequencyHz:0} Hz low shelf, efektif {(S.BassBoostGainDb * S.BassBoostIntensity / 100.0):0.0} dB"
        : "Nonaktif";

    // ---------------- Treble (high shelf) ----------------
    public bool TrebleEnabled
    {
        get => S.TrebleEnabled;
        set { if (value != S.TrebleEnabled) Set(s => s.TrebleEnabled = value); }
    }
    public double TrebleIntensity
    {
        get => S.TrebleIntensity;
        set { value = Math.Clamp(value, 0, 100); if (Math.Abs(value - S.TrebleIntensity) > 0.01) Set(s => s.TrebleIntensity = value); }
    }
    public double TrebleFrequencyHz
    {
        get => S.TrebleFrequencyHz;
        set { value = Math.Clamp(value, 2000, 14000); if (Math.Abs(value - S.TrebleFrequencyHz) > 0.01) Set(s => s.TrebleFrequencyHz = value); }
    }
    public double TrebleGainDb
    {
        get => S.TrebleGainDb;
        set { value = Math.Clamp(value, 0, 12); if (Math.Abs(value - S.TrebleGainDb) > 0.01) Set(s => s.TrebleGainDb = value); }
    }

    // ---------------- Compressor ----------------
    public bool CompressorEnabled
    {
        get => S.CompressorEnabled;
        set { if (value != S.CompressorEnabled) Set(s => s.CompressorEnabled = value); }
    }
    public double CompThresholdDb
    {
        get => S.CompThresholdDb;
        set { value = Math.Clamp(value, -60, 0); if (Math.Abs(value - S.CompThresholdDb) > 0.01) Set(s => s.CompThresholdDb = value); }
    }
    public double CompRatio
    {
        get => S.CompRatio;
        set { value = Math.Clamp(value, 1, 20); if (Math.Abs(value - S.CompRatio) > 0.01) Set(s => s.CompRatio = value); }
    }
    public double CompAttackMs
    {
        get => S.CompAttackMs;
        set { value = Math.Clamp(value, 0.1, 200); if (Math.Abs(value - S.CompAttackMs) > 0.01) Set(s => s.CompAttackMs = value); }
    }
    public double CompReleaseMs
    {
        get => S.CompReleaseMs;
        set { value = Math.Clamp(value, 5, 2000); if (Math.Abs(value - S.CompReleaseMs) > 0.01) Set(s => s.CompReleaseMs = value); }
    }
    public double CompMakeupDb
    {
        get => S.CompMakeupDb;
        set { value = Math.Clamp(value, 0, 24); if (Math.Abs(value - S.CompMakeupDb) > 0.01) Set(s => s.CompMakeupDb = value); }
    }
    public double CompKneeDb
    {
        get => S.CompKneeDb;
        set { value = Math.Clamp(value, 0, 24); if (Math.Abs(value - S.CompKneeDb) > 0.01) Set(s => s.CompKneeDb = value); }
    }
    public string CompressorSummary => CompressorEnabled
        ? $"Threshold {S.CompThresholdDb:0.0} dBFS, rasio {S.CompRatio:0.0}:1, soft knee {S.CompKneeDb:0.0} dB"
        : "Nonaktif";

    // ---------------- Limiter ----------------
    public bool LimiterEnabled
    {
        get => S.LimiterEnabled;
        set { if (value != S.LimiterEnabled) Set(s => s.LimiterEnabled = value); }
    }
    public double LimiterThresholdDb
    {
        get => S.LimiterThresholdDb;
        set { value = Math.Clamp(value, -24, 0); if (Math.Abs(value - S.LimiterThresholdDb) > 0.01) Set(s => s.LimiterThresholdDb = value); }
    }
    public double LimiterCeilingDb
    {
        get => S.LimiterCeilingDb;
        set { value = Math.Clamp(value, -12, 0); if (Math.Abs(value - S.LimiterCeilingDb) > 0.01) Set(s => s.LimiterCeilingDb = value); }
    }
    public double LimiterReleaseMs
    {
        get => S.LimiterReleaseMs;
        set { value = Math.Clamp(value, 5, 1000); if (Math.Abs(value - S.LimiterReleaseMs) > 0.01) Set(s => s.LimiterReleaseMs = value); }
    }

    // ---------------- Stereo ----------------
    public bool StereoEnabled
    {
        get => S.StereoEnabled;
        set { if (value != S.StereoEnabled) Set(s => s.StereoEnabled = value); }
    }
    public double StereoWidth
    {
        get => S.StereoWidth;
        set { value = Math.Clamp(value, 0, 2); if (Math.Abs(value - S.StereoWidth) > 0.001) Set(s => s.StereoWidth = value); }
    }
    public double StereoBalance
    {
        get => S.StereoBalance;
        set { value = Math.Clamp(value, -1, 1); if (Math.Abs(value - S.StereoBalance) > 0.001) Set(s => s.StereoBalance = value); }
    }
    public bool StereoMonoBass
    {
        get => S.StereoMonoBass;
        set { if (value != S.StereoMonoBass) Set(s => s.StereoMonoBass = value); }
    }
    public string StereoSummary => StereoEnabled
        ? $"Width {S.StereoWidth * 100:0}% • Balance {(S.StereoBalance >= 0 ? "R" : "L")} {Math.Abs(S.StereoBalance) * 100:0}% • Mono bass {(S.StereoMonoBass ? "on" : "off")}"
        : "Nonaktif";

    // ---------------- Crossfeed (delay-based) ----------------
    public bool CrossfeedEnabled
    {
        get => S.CrossfeedEnabled;
        set { if (value != S.CrossfeedEnabled) Set(s => s.CrossfeedEnabled = value); }
    }
    public double CrossfeedIntensity
    {
        get => S.CrossfeedIntensity;
        set { value = Math.Clamp(value, 0, 100); if (Math.Abs(value - S.CrossfeedIntensity) > 0.01) Set(s => s.CrossfeedIntensity = value); }
    }
    public double CrossfeedCutoffHz
    {
        get => S.CrossfeedCutoffHz;
        set { value = Math.Clamp(value, 300, 2000); if (Math.Abs(value - S.CrossfeedCutoffHz) > 0.01) Set(s => s.CrossfeedCutoffHz = value); }
    }

    // ---------------- Surround (stereo M/S virtualizer) ----------------
    public bool SurroundEnabled
    {
        get => S.SurroundEnabled;
        set { if (value != S.SurroundEnabled) Set(s => s.SurroundEnabled = value); }
    }
    public double SurroundIntensity
    {
        get => S.SurroundIntensity;
        set { value = Math.Clamp(value, 0, 100); if (Math.Abs(value - S.SurroundIntensity) > 0.01) Set(s => s.SurroundIntensity = value); }
    }

    // ---------------- Loudness (RMS target, not LUFS) ----------------
    public bool LoudnessEnabled
    {
        get => S.LoudnessEnabled;
        set { if (value != S.LoudnessEnabled) Set(s => s.LoudnessEnabled = value); }
    }
    public double LoudnessTargetDb
    {
        get => S.LoudnessTargetDb;
        set { value = Math.Clamp(value, -30, -6); if (Math.Abs(value - S.LoudnessTargetDb) > 0.01) Set(s => s.LoudnessTargetDb = value); }
    }
    public double LoudnessSmoothingMs
    {
        get => S.LoudnessSmoothingMs;
        set { value = Math.Clamp(value, 50, 2000); if (Math.Abs(value - S.LoudnessSmoothingMs) > 0.01) Set(s => s.LoudnessSmoothingMs = value); }
    }

    private void ResetEffects()
    {
        Set(s =>
        {
            s.ResetAllEffects();
            s.HeadphoneEnabled = S.HeadphoneEnabled; // headphone correction lives on its own page and is intentionally preserved
        });
        _session.Notify("Semua efek dikembalikan ke nilai netral.");
    }
}

using AuroraAudio.Core.Native;

namespace AuroraAudio.Core.Models;

public sealed class FilterData
{
    public AuroraFilterType Type { get; set; } = AuroraFilterType.Peak;
    public bool Enabled { get; set; } = true;
    public double FrequencyHz { get; set; } = 1000.0;
    public double GainDb { get; set; }
    public double Q { get; set; } = 1.0;

    public FilterData Clone() => new()
    {
        Type = Type,
        Enabled = Enabled,
        FrequencyHz = FrequencyHz,
        GainDb = GainDb,
        Q = Q
    };

    public static string TypeDisplayName(AuroraFilterType type) => type switch
    {
        AuroraFilterType.Peak => "Peak",
        AuroraFilterType.LowShelf => "Low Shelf",
        AuroraFilterType.HighShelf => "High Shelf",
        AuroraFilterType.LowPass => "Low Pass",
        AuroraFilterType.HighPass => "High Pass",
        AuroraFilterType.Notch => "Notch",
        AuroraFilterType.BandPass => "Band Pass",
        _ => type.ToString()
    };
}

/// <summary>
/// Managed DSP snapshot. Field semantics mirror AuroraDspParams.
/// Loudness uses RMS dBFS (not LUFS); Surround is a stereo M/S virtualizer (not multichannel).
/// </summary>
public sealed class DspState
{
    public bool EqEnabled { get; set; } = true;
    public bool Bypass { get; set; }
    public double PreampDb { get; set; }
    public int GraphicBandCount { get; set; } = 10;
    public double[] GraphicGains { get; set; } = new double[DspConstants.MaxGraphicBands];

    public bool ParametricEnabled { get; set; } = true;
    public List<FilterData> ParametricFilters { get; set; } = new();

    public bool HeadphoneEnabled { get; set; }
    public double HeadphonePreampDb { get; set; }
    public List<FilterData> HeadphoneFilters { get; set; } = new();

    // Bass boost (low shelf)
    public bool BassBoostEnabled { get; set; }
    public double BassBoostIntensity { get; set; } = 60.0;
    public double BassBoostFrequencyHz { get; set; } = 100.0;
    public double BassBoostGainDb { get; set; } = 6.0;

    // Treble (high shelf)
    public bool TrebleEnabled { get; set; }
    public double TrebleIntensity { get; set; } = 50.0;
    public double TrebleFrequencyHz { get; set; } = 8000.0;
    public double TrebleGainDb { get; set; } = 4.0;

    // Compressor
    public bool CompressorEnabled { get; set; }
    public double CompThresholdDb { get; set; } = -18.0;
    public double CompRatio { get; set; } = 2.5;
    public double CompAttackMs { get; set; } = 15.0;
    public double CompReleaseMs { get; set; } = 150.0;
    public double CompMakeupDb { get; set; }
    public double CompKneeDb { get; set; } = 6.0;

    // Limiter
    public bool LimiterEnabled { get; set; }
    public double LimiterThresholdDb { get; set; } = -1.0;
    public double LimiterCeilingDb { get; set; } = -1.0;
    public double LimiterReleaseMs { get; set; } = 80.0;

    // Stereo width / balance / mono bass
    public bool StereoEnabled { get; set; }
    public double StereoWidth { get; set; } = 1.0;
    public double StereoBalance { get; set; }
    public bool StereoMonoBass { get; set; } = true;

    public bool CrossfeedEnabled { get; set; }
    public double CrossfeedIntensity { get; set; } = 30.0;
    public double CrossfeedCutoffHz { get; set; } = 700.0;

    public bool SurroundEnabled { get; set; }
    public double SurroundIntensity { get; set; } = 50.0;

    public bool LoudnessEnabled { get; set; }
    public double LoudnessTargetDb { get; set; } = -18.0;
    public double LoudnessSmoothingMs { get; set; } = 300.0;

    public static DspState CreateDefault() => new();

    public DspState Clone()
    {
        var copy = (DspState)MemberwiseClone();
        copy.GraphicGains = GraphicGains == null ? new double[DspConstants.MaxGraphicBands] : (double[])GraphicGains.Clone();
        copy.ParametricFilters = (ParametricFilters ?? new()).Select(f => f.Clone()).ToList();
        copy.HeadphoneFilters = (HeadphoneFilters ?? new()).Select(f => f.Clone()).ToList();
        return copy;
    }

    /// <summary>Copies every preset-controlled field but keeps headphone correction untouched.</summary>
    public void CopyPresetFieldsFrom(DspState other)
    {
        EqEnabled = other.EqEnabled;
        Bypass = other.Bypass;
        PreampDb = other.PreampDb;
        GraphicBandCount = other.GraphicBandCount;
        GraphicGains = new double[DspConstants.MaxGraphicBands];
        var sourceGains = other.GraphicGains ?? Array.Empty<double>();
        for (int i = 0; i < Math.Min(sourceGains.Length, GraphicGains.Length); i++)
            GraphicGains[i] = sourceGains[i];

        ParametricEnabled = other.ParametricEnabled;
        ParametricFilters = (other.ParametricFilters ?? new()).Where(f => f != null).Select(f => f.Clone()).ToList();

        BassBoostEnabled = other.BassBoostEnabled;
        BassBoostIntensity = other.BassBoostIntensity;
        BassBoostFrequencyHz = other.BassBoostFrequencyHz;
        BassBoostGainDb = other.BassBoostGainDb;

        TrebleEnabled = other.TrebleEnabled;
        TrebleIntensity = other.TrebleIntensity;
        TrebleFrequencyHz = other.TrebleFrequencyHz;
        TrebleGainDb = other.TrebleGainDb;

        CompressorEnabled = other.CompressorEnabled;
        CompThresholdDb = other.CompThresholdDb;
        CompRatio = other.CompRatio;
        CompAttackMs = other.CompAttackMs;
        CompReleaseMs = other.CompReleaseMs;
        CompMakeupDb = other.CompMakeupDb;
        CompKneeDb = other.CompKneeDb;

        LimiterEnabled = other.LimiterEnabled;
        LimiterThresholdDb = other.LimiterThresholdDb;
        LimiterCeilingDb = other.LimiterCeilingDb;
        LimiterReleaseMs = other.LimiterReleaseMs;

        StereoEnabled = other.StereoEnabled;
        StereoWidth = other.StereoWidth;
        StereoBalance = other.StereoBalance;
        StereoMonoBass = other.StereoMonoBass;

        CrossfeedEnabled = other.CrossfeedEnabled;
        CrossfeedIntensity = other.CrossfeedIntensity;
        CrossfeedCutoffHz = other.CrossfeedCutoffHz;

        SurroundEnabled = other.SurroundEnabled;
        SurroundIntensity = other.SurroundIntensity;

        LoudnessEnabled = other.LoudnessEnabled;
        LoudnessTargetDb = other.LoudnessTargetDb;
        LoudnessSmoothingMs = other.LoudnessSmoothingMs;
    }

    public void ResetGraphicEq()
    {
        PreampDb = 0;
        for (int i = 0; i < DspConstants.MaxGraphicBands; i++) GraphicGains[i] = 0;
    }

    public void ResetAllEffects()
    {
        var d = CreateDefault();
        BassBoostEnabled = d.BassBoostEnabled;
        BassBoostIntensity = d.BassBoostIntensity;
        BassBoostFrequencyHz = d.BassBoostFrequencyHz;
        BassBoostGainDb = d.BassBoostGainDb;
        TrebleEnabled = d.TrebleEnabled;
        TrebleIntensity = d.TrebleIntensity;
        TrebleFrequencyHz = d.TrebleFrequencyHz;
        TrebleGainDb = d.TrebleGainDb;
        CompressorEnabled = d.CompressorEnabled;
        CompThresholdDb = d.CompThresholdDb;
        CompRatio = d.CompRatio;
        CompAttackMs = d.CompAttackMs;
        CompReleaseMs = d.CompReleaseMs;
        CompMakeupDb = d.CompMakeupDb;
        CompKneeDb = d.CompKneeDb;
        LimiterEnabled = d.LimiterEnabled;
        LimiterThresholdDb = d.LimiterThresholdDb;
        LimiterCeilingDb = d.LimiterCeilingDb;
        LimiterReleaseMs = d.LimiterReleaseMs;
        StereoEnabled = d.StereoEnabled;
        StereoWidth = d.StereoWidth;
        StereoBalance = d.StereoBalance;
        StereoMonoBass = d.StereoMonoBass;
        CrossfeedEnabled = d.CrossfeedEnabled;
        CrossfeedIntensity = d.CrossfeedIntensity;
        CrossfeedCutoffHz = d.CrossfeedCutoffHz;
        SurroundEnabled = d.SurroundEnabled;
        SurroundIntensity = d.SurroundIntensity;
        LoudnessEnabled = d.LoudnessEnabled;
        LoudnessTargetDb = d.LoudnessTargetDb;
        LoudnessSmoothingMs = d.LoudnessSmoothingMs;
    }
}

public static class DspConstants
{
    public const int MaxGraphicBands = 31;
    public const int MaxFilters = 16;
    public const int AnalyzerBins = 64;
    public const double MinGraphicGainDb = -12.0;
    public const double MaxGraphicGainDb = 12.0;

    public static readonly double[] Graphic10 = { 32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };

    public static readonly double[] Graphic15 =
    {
        25, 40, 63, 100, 160, 250, 400, 630, 1000, 1600, 2500, 4000, 6300, 10000, 16000
    };

    public static readonly double[] Graphic31 =
    {
        20, 25, 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600,
        2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000, 20000
    };

    public static double[] GetGraphicFrequencies(int bandCount) => bandCount switch
    {
        15 => Graphic15,
        31 => Graphic31,
        _ => Graphic10
    };

    public static string FormatFrequency(double hz)
    {
        if (hz >= 1000.0)
        {
            var k = hz / 1000.0;
            return k.ToString(k >= 10 ? "0.##" : "0.##") + "kHz";
        }
        return hz.ToString("0.##") + "Hz";
    }

    public static readonly string[] FilterTypeNames =
    {
        "Peak", "Low Shelf", "High Shelf", "Low Pass", "High Pass", "Notch", "Band Pass"
    };
}

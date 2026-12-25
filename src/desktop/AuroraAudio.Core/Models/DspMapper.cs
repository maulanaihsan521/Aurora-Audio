using AuroraAudio.Core.Native;

namespace AuroraAudio.Core.Models;

/// <summary>Converts between the managed DspState and the blittable native ABI struct.</summary>
public static unsafe class DspMapper
{
    public static AuroraDspParams ToNative(DspState s)
    {
        var p = new AuroraDspParams
        {
            EqEnabled = s.EqEnabled ? 1 : 0,
            Bypass = s.Bypass ? 1 : 0,
            PreampDb = s.PreampDb,
            GraphicBandCount = s.GraphicBandCount is 15 or 31 ? s.GraphicBandCount : 10,
            ParametricEnabled = s.ParametricEnabled ? 1 : 0,
            ParametricCount = Math.Clamp(s.ParametricFilters.Count, 0, DspConstants.MaxFilters),
            HeadphoneEnabled = s.HeadphoneEnabled ? 1 : 0,
            HeadphonePreampDb = s.HeadphonePreampDb,
            HeadphoneCount = Math.Clamp(s.HeadphoneFilters.Count, 0, DspConstants.MaxFilters),
            BassBoostEnabled = s.BassBoostEnabled ? 1 : 0,
            BassBoostIntensity = s.BassBoostIntensity,
            BassBoostFrequencyHz = s.BassBoostFrequencyHz,
            BassBoostGainDb = s.BassBoostGainDb,
            TrebleEnabled = s.TrebleEnabled ? 1 : 0,
            TrebleIntensity = s.TrebleIntensity,
            TrebleFrequencyHz = s.TrebleFrequencyHz,
            TrebleGainDb = s.TrebleGainDb,
            CompressorEnabled = s.CompressorEnabled ? 1 : 0,
            CompThresholdDb = s.CompThresholdDb,
            CompRatio = s.CompRatio,
            CompAttackMs = s.CompAttackMs,
            CompReleaseMs = s.CompReleaseMs,
            CompMakeupDb = s.CompMakeupDb,
            CompKneeDb = s.CompKneeDb,
            LimiterEnabled = s.LimiterEnabled ? 1 : 0,
            LimiterThresholdDb = s.LimiterThresholdDb,
            LimiterCeilingDb = s.LimiterCeilingDb,
            LimiterReleaseMs = s.LimiterReleaseMs,
            StereoEnabled = s.StereoEnabled ? 1 : 0,
            StereoWidth = s.StereoWidth,
            StereoBalance = s.StereoBalance,
            StereoMonoBass = s.StereoMonoBass ? 1 : 0,
            CrossfeedEnabled = s.CrossfeedEnabled ? 1 : 0,
            CrossfeedIntensity = s.CrossfeedIntensity,
            CrossfeedCutoffHz = s.CrossfeedCutoffHz,
            SurroundEnabled = s.SurroundEnabled ? 1 : 0,
            SurroundIntensity = s.SurroundIntensity,
            LoudnessEnabled = s.LoudnessEnabled ? 1 : 0,
            LoudnessTargetDb = s.LoudnessTargetDb,
            LoudnessSmoothingMs = s.LoudnessSmoothingMs
        };

        for (int i = 0; i < DspConstants.MaxGraphicBands; i++)
        {
            p.GraphicGains[i] = i < s.GraphicGains.Length ? s.GraphicGains[i] : 0.0;
        }
        for (int i = 0; i < Math.Min(s.ParametricFilters.Count, DspConstants.MaxFilters); i++)
        {
            p.ParametricFilters[i] = ToNative(s.ParametricFilters[i]);
        }
        for (int i = 0; i < Math.Min(s.HeadphoneFilters.Count, DspConstants.MaxFilters); i++)
        {
            p.HeadphoneFilters[i] = ToNative(s.HeadphoneFilters[i]);
        }
        return p;
    }

    public static AuroraFilter ToNative(FilterData f) => new()
    {
        Type = (int)f.Type,
        Enabled = f.Enabled ? 1 : 0,
        FrequencyHz = f.FrequencyHz,
        GainDb = f.GainDb,
        Q = f.Q
    };

    public static FilterData FromNative(AuroraFilter f) => new()
    {
        Type = Enum.IsDefined(typeof(AuroraFilterType), f.Type) ? (AuroraFilterType)f.Type : AuroraFilterType.Peak,
        Enabled = f.Enabled != 0,
        FrequencyHz = f.FrequencyHz,
        GainDb = f.GainDb,
        Q = f.Q
    };
}

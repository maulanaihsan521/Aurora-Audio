using AuroraAudio.Core.Native;

namespace AuroraAudio.Core.Models;

/// <summary>Frequency response helpers backed by the native DSP coefficient model.</summary>
public static unsafe class DspResponse
{
    /// <summary>Log-spaced response curve from 20 Hz to 20 kHz.</summary>
    public static double[] ComputeCurve(DspState state, int sampleRate, int points = 160)
    {
        var result = new double[Math.Max(2, points)];
        var native = DspMapper.ToNative(state);
        for (int i = 0; i < result.Length; i++)
        {
            double t = (double)i / (result.Length - 1);
            double freq = 20.0 * Math.Pow(1000.0, t);
            double db = 0.0;
            try
            {
                NativeMethods.aurora_dsp_response_db(&native, sampleRate, freq, &db);
            }
            catch
            {
                db = 0.0;
            }
            result[i] = double.IsFinite(db) ? db : 0.0;
        }
        return result;
    }

    /// <summary>Curve using only the headphone correction section (for the Headphone page chart).</summary>
    public static double[] ComputeHeadphoneCurve(HeadphoneProfile profile, bool enabled, int sampleRate, int points = 160)
    {
        var temp = DspState.CreateDefault();
        HeadphoneProfiles.ApplyTo(temp, profile, enabled);
        return ComputeCurve(temp, sampleRate, points);
    }

    /// <summary>
    /// Curve using only the graphic equalizer section (no preamp, parametric, headphone or
    /// effects), so the plotted line passes through the draggable band handles.
    /// </summary>
    public static double[] ComputeGraphicCurve(DspState state, int sampleRate, int points = 220)
    {
        var temp = DspState.CreateDefault();
        temp.EqEnabled = state.EqEnabled;
        temp.Bypass = state.Bypass;
        temp.PreampDb = 0.0;
        temp.GraphicBandCount = state.GraphicBandCount;
        for (int i = 0; i < Math.Min(temp.GraphicGains.Length, state.GraphicGains.Length); i++)
            temp.GraphicGains[i] = state.GraphicGains[i];
        return ComputeCurve(temp, sampleRate, points);
    }

    /// <summary>Curve using only the parametric EQ section (for the Parametric EQ page chart).</summary>
    public static double[] ComputeParametricCurve(DspState state, int sampleRate, int points = 160)
    {
        var temp = DspState.CreateDefault();
        temp.ParametricEnabled = true;
        temp.ParametricFilters = state.ParametricFilters.Select(f => f.Clone()).ToList();
        return ComputeCurve(temp, sampleRate, points);
    }

    public static double FrequencyAt(int index, int points) =>
        20.0 * Math.Pow(1000.0, (double)index / Math.Max(1, points - 1));

    public static string[] DefaultFrequencyLabels() => new[] { "20Hz", "50Hz", "100Hz", "200Hz", "500Hz", "1kHz", "2kHz", "5kHz", "10kHz", "20kHz" };
}

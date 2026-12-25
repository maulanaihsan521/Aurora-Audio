using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AuroraAudio.Core.Native;

public enum AuroraFilterType
{
    Peak = 0,
    LowShelf = 1,
    HighShelf = 2,
    LowPass = 3,
    HighPass = 4,
    Notch = 5,
    BandPass = 6
}

[StructLayout(LayoutKind.Sequential)]
public struct AuroraFilter
{
    public int Type;
    public int Enabled;
    public double FrequencyHz;
    public double GainDb;
    public double Q;
}

[InlineArray(16)]
public struct FilterBuffer16
{
    private AuroraFilter _element0;
}

[InlineArray(31)]
public struct DoubleBuffer31
{
    private double _element0;
}

[InlineArray(64)]
public struct FloatBuffer64
{
    private float _element0;
}

[InlineArray(256)]
public struct ByteBuffer256
{
    private byte _element0;
}

/// <summary>Mirror of native AuroraDspParams (src/native/common/aurora_api.h, ABI v1).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct AuroraDspParams
{
    public int EqEnabled;
    public int Bypass;
    public double PreampDb;
    public int GraphicBandCount;
    public DoubleBuffer31 GraphicGains;

    public int ParametricEnabled;
    public int ParametricCount;
    public FilterBuffer16 ParametricFilters;

    public int HeadphoneEnabled;
    public double HeadphonePreampDb;
    public int HeadphoneCount;
    public FilterBuffer16 HeadphoneFilters;

    public int BassBoostEnabled;
    public double BassBoostIntensity;
    public double BassBoostFrequencyHz;
    public double BassBoostGainDb;

    public int TrebleEnabled;
    public double TrebleIntensity;
    public double TrebleFrequencyHz;
    public double TrebleGainDb;

    public int CompressorEnabled;
    public double CompThresholdDb;
    public double CompRatio;
    public double CompAttackMs;
    public double CompReleaseMs;
    public double CompMakeupDb;
    public double CompKneeDb;

    public int LimiterEnabled;
    public double LimiterThresholdDb;
    public double LimiterCeilingDb;
    public double LimiterReleaseMs;

    public int StereoEnabled;
    public double StereoWidth;
    public double StereoBalance;
    public int StereoMonoBass;

    public int CrossfeedEnabled;
    public double CrossfeedIntensity;
    public double CrossfeedCutoffHz;

    public int SurroundEnabled;
    public double SurroundIntensity;

    public int LoudnessEnabled;
    public double LoudnessTargetDb;
    public double LoudnessSmoothingMs;
}

[StructLayout(LayoutKind.Sequential)]
public struct AuroraDspMetrics
{
    public float PeakDb;
    public float RmsDb;
    public uint LimiterEngaged;
    public uint GraphRevision;
    public ulong FramesProcessed;
    public ulong ClippedSamples;
    public ulong NonFiniteSamples;
}

/// <summary>Mirror of native AuroraAnalysis (64 log-spaced bins, 20 Hz .. 20 kHz).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct AuroraAnalysis
{
    public uint Sequence;
    public uint SampleRate;
    public uint FftSize;
    public uint SignalActive;
    public FloatBuffer64 BinsDb;
    public float PeakDb;
    public float RmsDb;
    public float LowFrequencyHz;
    public float HighFrequencyHz;
    public ulong FramesSeen;
}

[StructLayout(LayoutKind.Sequential)]
public struct AuroraEngineInfo
{
    public int Running;
    public int LastError;
    public int SampleRate;
    public int Channels;
    public int BitsPerSample;
    public int IsFloat;
    public int FftSize;
    public double StreamLatencyMs;
    public double DefaultPeriodMs;
    public double MinPeriodMs;
    public ulong FramesProcessed;
    public ByteBuffer256 DeviceName;
}

public enum AuroraDeviceEventType
{
    Added = 0,
    Removed = 1,
    StateChanged = 2,
    DefaultChanged = 3,
    PropertyChanged = 4
}

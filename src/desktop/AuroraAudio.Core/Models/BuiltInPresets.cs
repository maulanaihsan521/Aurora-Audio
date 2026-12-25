using AuroraAudio.Core.Native;

namespace AuroraAudio.Core.Models;

/// <summary>The 12 built-in presets seeded into SQLite on first run.</summary>
public static class BuiltInPresets
{
    public static readonly string[] Categories = { "Reference", "Music", "Movies", "Gaming" };

    private static Preset Make(string id, string name, string category, string description, int order,
        double[] gains, double preamp = 0, Action<DspState>? configure = null)
    {
        var state = DspState.CreateDefault();
        state.GraphicBandCount = 10;
        for (int i = 0; i < Math.Min(gains.Length, 10); i++) state.GraphicGains[i] = gains[i];
        state.PreampDb = preamp;
        configure?.Invoke(state);
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return new Preset
        {
            Id = id,
            Name = name,
            Category = category,
            Description = description,
            IsFactory = true,
            IsCustom = false,
            SortOrder = order,
            Params = state,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static List<Preset> CreateAll() => new()
    {
        Make("factory-flat", "Flat", "Reference",
            "Respons datar tanpa perubahan warna suara.", 1,
            new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),

        Make("factory-vocal-clarity", "Vocal Clarity", "Music",
            "Menonjolkan kejelasan vokal dan detail tengah-atas.", 2,
            new double[] { 0.9, 4.0, 1.4, -1.1, 0.2, 0.4, -0.6, 1.6, 4.2, 1.5 }, -1.0, s =>
            {
                // Parametric section: remove rumble, add presence and air around the vocal.
                s.ParametricEnabled = true;
                s.ParametricFilters = new List<FilterData>
                {
                    new() { Type = AuroraFilterType.HighPass, FrequencyHz = 70.0, GainDb = 0.0, Q = 0.707, Enabled = true },
                    new() { Type = AuroraFilterType.Peak, FrequencyHz = 2800.0, GainDb = 1.2, Q = 1.2, Enabled = true },
                    new() { Type = AuroraFilterType.HighShelf, FrequencyHz = 11000.0, GainDb = 1.0, Q = 0.707, Enabled = true }
                };
            }),

        Make("factory-bass-boost", "Bass Boost", "Music",
            "Low-end lebih dalam dan bertenaga dengan limiter pengaman.", 3,
            new double[] { 4.0, 6.0, 4.2, 1.2, 0, 0, 0, 0, 0, 0 }, -4.0, s =>
            {
                s.LimiterEnabled = true;
                s.LimiterThresholdDb = -1.0;
                s.LimiterCeilingDb = -1.0;
                s.LimiterReleaseMs = 80.0;
            }),

        Make("factory-rock", "Rock", "Music",
            "Bass dan treble bertambah dengan kompresi ringan untuk gitar dan drum.", 4,
            new double[] { 3.2, 2.6, 0.4, -1.4, -1.2, 0.6, 2.2, 3.2, 3.0, 2.4 }, -3.0, s =>
            {
                s.CompressorEnabled = true;
                s.CompThresholdDb = -18.0;
                s.CompRatio = 2.0;
                s.CompAttackMs = 15.0;
                s.CompReleaseMs = 140.0;
                s.CompMakeupDb = 1.5;
            }),

        Make("factory-pop", "Pop", "Music",
            "Punchy di rendah-tengah dengan vokal yang bersih.", 5,
            new double[] { 1.2, 2.2, 2.6, 1.4, 0, -0.6, 0.2, 1.6, 2.2, 1.6 }, -2.2),

        Make("factory-jazz", "Jazz", "Music",
            "Hangat dan natural untuk ansambel kecil maupun big band.", 6,
            new double[] { 1.6, 1.0, 0.4, 0, -0.4, 0.6, 1.2, 1.8, 1.6, 1.2 }, -1.6),

        Make("factory-classical", "Classical", "Music",
            "Membuka ruang dan dinamika orkestra tanpa menambah warna berlebihan.", 7,
            new double[] { 1.8, 1.2, 0.6, 0.2, 0, 0.4, 1.0, 1.6, 2.2, 1.8 }, -2.2, s =>
            {
                s.StereoEnabled = true;
                s.StereoWidth = 1.12;
                s.StereoMonoBass = true;
            }),

        Make("factory-electronic", "Electronic", "Music",
            "Sub-bass tebal dan high-end berkilau untuk musik elektronik.", 8,
            new double[] { 4.2, 3.6, 1.2, -0.2, -1.0, 0, 1.0, 2.2, 3.6, 2.6 }, -3.6, s =>
            {
                s.LimiterEnabled = true;
                s.LimiterThresholdDb = -1.5;
                s.LimiterCeilingDb = -1.0;
                s.LimiterReleaseMs = 60.0;
            }),

        Make("factory-hiphop", "Hip-Hop", "Music",
            "Kick dan 808 yang padat dengan vokal tetap di depan.", 9,
            new double[] { 5.0, 4.2, 2.2, 0.8, -0.6, 0, 0.6, 1.4, 2.0, 1.0 }, -4.2, s =>
            {
                s.CompressorEnabled = true;
                s.CompThresholdDb = -16.0;
                s.CompRatio = 2.5;
                s.CompAttackMs = 12.0;
                s.CompReleaseMs = 160.0;
                s.CompMakeupDb = 1.5;
                s.LimiterEnabled = true;
                s.LimiterThresholdDb = -1.0;
                s.LimiterCeilingDb = -1.0;
                s.LimiterReleaseMs = 70.0;
            }),

        Make("factory-acoustic", "Acoustic", "Music",
            "Alami dan terbuka untuk gitar akustik dan vokal intim.", 10,
            new double[] { 1.2, 1.0, 0.6, 0.4, 0.4, 0.8, 1.2, 1.6, 1.4, 1.0 }, -1.4),

        Make("factory-movie-night", "Movie Night", "Movies",
            "Dialog lebih jelas, efek surround virtual, dan loudness stabil.", 11,
            new double[] { 3.0, 2.4, 1.0, 0, 0.2, 1.2, 1.6, 1.8, 2.2, 2.0 }, -2.6, s =>
            {
                s.SurroundEnabled = true;
                s.SurroundIntensity = 45.0;
                s.LoudnessEnabled = true;
                s.LoudnessTargetDb = -20.0;
                s.LoudnessSmoothingMs = 400.0;
                s.LimiterEnabled = true;
                s.LimiterThresholdDb = -1.0;
                s.LimiterCeilingDb = -1.0;
                s.LimiterReleaseMs = 90.0;
            }),

        Make("factory-gaming-immersion", "Gaming Immersion", "Gaming",
            "Posisi dan detail langkah kaki dengan surround virtual dan kompresi ringan.", 12,
            new double[] { 2.0, 2.4, 1.2, 0, -0.4, 0.2, 1.4, 2.0, 2.6, 1.8 }, -2.4, s =>
            {
                s.SurroundEnabled = true;
                s.SurroundIntensity = 60.0;
                s.CompressorEnabled = true;
                s.CompThresholdDb = -16.0;
                s.CompRatio = 2.0;
                s.CompAttackMs = 8.0;
                s.CompReleaseMs = 100.0;
                s.CompMakeupDb = 1.0;
                s.LimiterEnabled = true;
                s.LimiterThresholdDb = -1.0;
                s.LimiterCeilingDb = -1.0;
                s.LimiterReleaseMs = 80.0;
            })
    };
}

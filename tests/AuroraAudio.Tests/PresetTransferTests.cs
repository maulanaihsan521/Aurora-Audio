using AuroraAudio.Core.Models;
using AuroraAudio.Core.Native;

namespace AuroraAudio.Tests;

public class PresetTransferTests
{
    [Fact]
    public void Single_preset_roundtrip_preserves_params()
    {
        var source = BuiltInPresets.CreateAll().Single(p => p.Id == "factory-vocal-clarity");
        string json = PresetTransfer.SerializePreset(source);
        var parsed = PresetTransfer.ParseImported(json);

        var one = Assert.Single(parsed);
        Assert.Equal(source.Id, one.Id);
        Assert.Equal(source.Name, one.Name);
        Assert.Equal(source.Params.PreampDb, one.Params.PreampDb);
        Assert.Equal(source.Params.GraphicGains.Take(10), one.Params.GraphicGains.Take(10));
        Assert.Equal(3, one.Params.ParametricFilters.Count);
        Assert.Equal(AuroraFilterType.HighPass, one.Params.ParametricFilters[0].Type);
    }

    [Fact]
    public void Backup_wrapper_and_raw_array_are_both_accepted()
    {
        var all = BuiltInPresets.CreateAll();
        string backup = PresetTransfer.SerializeBackup(all);
        Assert.Equal(12, PresetTransfer.ParseImported(backup).Count);

        string rawArray = System.Text.Json.JsonSerializer.Serialize(all.Take(3).ToList(), PresetTransfer.JsonOptions);
        Assert.Equal(3, PresetTransfer.ParseImported(rawArray).Count);
    }

    [Fact]
    public void Legacy_pascal_case_json_is_still_accepted()
    {
        string backup = "{\"Presets\":[{\"Id\":\"legacy-1\",\"Name\":\"Legacy\",\"Params\":{\"PreampDb\":-1.5}}]}";
        var fromBackup = Assert.Single(PresetTransfer.ParseImported(backup));
        Assert.Equal("Legacy", fromBackup.Name);
        Assert.Equal(-1.5, fromBackup.Params.PreampDb);

        string single = "{\"Name\":\"Old Single\",\"Params\":{\"PreampDb\":-2.5,\"GraphicGains\":[1,2,3]}}";
        var one = Assert.Single(PresetTransfer.ParseImported(single));
        Assert.Equal("Old Single", one.Name);
        Assert.Equal(-2.5, one.Params.PreampDb);
        // ImportAsync runs NormalizeState, which pads short gain arrays to 31 entries.
        var normalized = PresetTransfer.NormalizeState(one.Params);
        Assert.Equal(31, normalized.GraphicGains.Length);
        Assert.Equal(1, normalized.GraphicGains[0]);
        Assert.Equal(3, normalized.GraphicGains[2]);
        Assert.Equal(0, normalized.GraphicGains[5]);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"foo\":123}")]
    [InlineData("{\"presets\":{}}")]
    public void Unrelated_json_is_rejected_as_empty(string json)
    {
        Assert.Empty(PresetTransfer.ParseImported(json));
    }

    [Fact]
    public void Invalid_json_throws()
    {
        Assert.ThrowsAny<Exception>(() => PresetTransfer.ParseImported("not json {"));
    }

    [Fact]
    public void NormalizeState_clamps_gains_and_band_count()
    {
        var wild = DspState.CreateDefault();
        wild.GraphicBandCount = 99;
        wild.PreampDb = 100;
        wild.Bypass = true;
        wild.GraphicGains[0] = 50;
        wild.GraphicGains[1] = -50;
        wild.GraphicGains[2] = double.NaN;
        wild.GraphicGains[3] = double.PositiveInfinity;

        var n = PresetTransfer.NormalizeState(wild);

        Assert.Equal(10, n.GraphicBandCount);
        Assert.Equal(24, n.PreampDb);
        Assert.False(n.Bypass);
        Assert.Equal(12, n.GraphicGains[0]);
        Assert.Equal(-12, n.GraphicGains[1]);
        Assert.Equal(0, n.GraphicGains[2]);
        Assert.Equal(0, n.GraphicGains[3]);
        Assert.All(n.GraphicGains.Skip(4), g => Assert.Equal(0, g));
    }

    [Theory]
    [InlineData(15, 15)]
    [InlineData(31, 31)]
    [InlineData(10, 10)]
    [InlineData(0, 10)]
    public void NormalizeState_keeps_only_supported_band_counts(int input, int expected)
    {
        var s = DspState.CreateDefault();
        s.GraphicBandCount = input;
        Assert.Equal(expected, PresetTransfer.NormalizeState(s).GraphicBandCount);
    }

    [Fact]
    public void NormalizeState_limits_filters_and_sanitizes_filter_fields()
    {
        var s = DspState.CreateDefault();
        s.ParametricFilters = Enumerable.Range(0, 25)
            .Select(i => i == 0
                ? new FilterData { Type = (AuroraFilterType)999, FrequencyHz = 1e9, GainDb = -500, Q = -5 }
                : new FilterData { Type = AuroraFilterType.Peak, FrequencyHz = 1000, GainDb = 1, Q = 1 })
            .ToList();

        var n = PresetTransfer.NormalizeState(s);

        Assert.Equal(DspConstants.MaxFilters, n.ParametricFilters.Count);
        var first = n.ParametricFilters[0];
        Assert.Equal(AuroraFilterType.Peak, first.Type);
        Assert.Equal(24000, first.FrequencyHz);
        Assert.Equal(-24, first.GainDb);
        Assert.Equal(0.05, first.Q);
    }

    [Fact]
    public void NormalizeState_clears_imported_headphone_correction()
    {
        var s = DspState.CreateDefault();
        s.HeadphoneEnabled = true;
        s.HeadphonePreampDb = -6;
        s.HeadphoneFilters.Add(new FilterData { Type = AuroraFilterType.LowShelf, FrequencyHz = 100, GainDb = 4 });

        var n = PresetTransfer.NormalizeState(s);

        Assert.False(n.HeadphoneEnabled);
        Assert.Equal(0, n.HeadphonePreampDb);
        Assert.Empty(n.HeadphoneFilters);
    }

    [Fact]
    public void NormalizeState_clamps_effect_sliders_to_ui_ranges()
    {
        var s = DspState.CreateDefault();
        s.BassBoostIntensity = 500;
        s.BassBoostFrequencyHz = 10;
        s.BassBoostGainDb = 99;
        s.TrebleIntensity = -20;
        s.TrebleFrequencyHz = 99999;
        s.TrebleGainDb = -5;
        s.CompThresholdDb = 10;
        s.CompRatio = 0.1;
        s.CompAttackMs = 0;
        s.CompReleaseMs = 1;
        s.CompMakeupDb = 50;
        s.CompKneeDb = -3;
        s.LimiterThresholdDb = 4;
        s.LimiterCeilingDb = -40;
        s.LimiterReleaseMs = 5000;
        s.StereoWidth = 9;
        s.StereoBalance = -9;
        s.CrossfeedIntensity = 300;
        s.CrossfeedCutoffHz = 50;
        s.SurroundIntensity = -5;
        s.LoudnessTargetDb = 0;
        s.LoudnessSmoothingMs = 10000;

        var n = PresetTransfer.NormalizeState(s);

        Assert.Equal(100, n.BassBoostIntensity);
        Assert.Equal(40, n.BassBoostFrequencyHz);
        Assert.Equal(12, n.BassBoostGainDb);
        Assert.Equal(0, n.TrebleIntensity);
        Assert.Equal(14000, n.TrebleFrequencyHz);
        Assert.Equal(0, n.TrebleGainDb);
        Assert.Equal(0, n.CompThresholdDb);
        Assert.Equal(1, n.CompRatio);
        Assert.Equal(0.1, n.CompAttackMs);
        Assert.Equal(5, n.CompReleaseMs);
        Assert.Equal(24, n.CompMakeupDb);
        Assert.Equal(0, n.CompKneeDb);
        Assert.Equal(0, n.LimiterThresholdDb);
        Assert.Equal(-12, n.LimiterCeilingDb);
        Assert.Equal(1000, n.LimiterReleaseMs);
        Assert.Equal(2, n.StereoWidth);
        Assert.Equal(-1, n.StereoBalance);
        Assert.Equal(100, n.CrossfeedIntensity);
        Assert.Equal(300, n.CrossfeedCutoffHz);
        Assert.Equal(0, n.SurroundIntensity);
        Assert.Equal(-6, n.LoudnessTargetDb);
        Assert.Equal(2000, n.LoudnessSmoothingMs);
    }

    [Fact]
    public void NormalizeState_tolerates_null_collections_and_nan_values()
    {
        var s = DspState.CreateDefault();
        s.GraphicGains = null!;
        s.ParametricFilters = null!;
        s.HeadphoneFilters = null!;
        s.CompThresholdDb = double.NaN;

        var n = PresetTransfer.NormalizeState(s);

        Assert.Equal(DspConstants.MaxGraphicBands, n.GraphicGains.Length);
        Assert.Empty(n.ParametricFilters);
        Assert.Equal(-18, n.CompThresholdDb); // fallback default for non-finite value
    }

    [Theory]
    [InlineData("Vocal Clarity", "Vocal Clarity")]
    [InlineData("Rock/Pop: Live?", "Rock_Pop_ Live_")]
    [InlineData("   ", "aurora-preset")]
    [InlineData("", "aurora-preset")]
    public void SanitizeFileName_removes_invalid_characters(string input, string expected)
    {
        Assert.Equal(expected, PresetTransfer.SanitizeFileName(input));
    }

    [Fact]
    public void EnsureUserId_keeps_free_user_ids_and_replaces_collisions_or_factory_ids()
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "user-keep", "factory-flat" };

        Assert.Equal("user-keep", PresetTransfer.EnsureUserId("user-keep", new HashSet<string> { "user-other" }));
        Assert.StartsWith("user-", PresetTransfer.EnsureUserId("user-keep", existing));
        Assert.NotEqual("user-keep", PresetTransfer.EnsureUserId("user-keep", existing));

        var fromFactory = PresetTransfer.EnsureUserId("factory-flat", existing);
        Assert.StartsWith("user-", fromFactory);
        Assert.NotEqual("factory-flat", fromFactory);

        var fromBlank = PresetTransfer.EnsureUserId("", existing);
        Assert.StartsWith("user-", fromBlank);
        Assert.True(fromBlank.Length > 10);
    }
}

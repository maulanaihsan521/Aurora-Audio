using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Core.Native;

namespace AuroraAudio.Tests;

public class NativeBridgeTests
{
    [Fact]
    public void Native_abi_is_v1_and_selftest_passes()
    {
        Assert.Equal((uint)AppInfo.NativeAbiVersion, NativeMethods.aurora_abi_version());
        Assert.Equal(0, NativeMethods.aurora_selftest());
        Assert.False(string.IsNullOrWhiteSpace(NativeMethods.ReadUtf8(NativeMethods.aurora_version_string())));
    }
}

public class DspConstantsTests
{
    [Fact]
    public void Graphic_frequency_tables_have_expected_lengths_and_ranges()
    {
        Assert.Equal(10, DspConstants.GetGraphicFrequencies(10).Length);
        Assert.Equal(15, DspConstants.GetGraphicFrequencies(15).Length);
        Assert.Equal(31, DspConstants.GetGraphicFrequencies(31).Length);
        // Unknown band counts fall back to the 10-band table.
        Assert.Equal(DspConstants.Graphic10, DspConstants.GetGraphicFrequencies(7));

        foreach (var table in new[] { DspConstants.Graphic10, DspConstants.Graphic15, DspConstants.Graphic31 })
        {
            Assert.Equal(table.OrderBy(f => f).ToArray(), table);
            Assert.All(table, f => Assert.InRange(f, 20.0, 20000.0));
        }
    }

    [Theory]
    [InlineData("Hi-Res Quality", 4096)]
    [InlineData("Seimbang", 2048)]
    [InlineData("Responsif", 1024)]
    [InlineData("tidak dikenal", 4096)]
    [InlineData(null, 4096)]
    public void Audio_mode_catalog_maps_fft_sizes(string? name, int expected)
    {
        Assert.Equal(expected, AudioModeCatalog.FftSizeFor(name));
    }

    [Theory]
    [InlineData(4096, "Hi-Res Quality")]
    [InlineData(2048, "Seimbang")]
    [InlineData(1024, "Responsif")]
    [InlineData(512, "Hi-Res Quality")]
    public void Audio_mode_catalog_maps_back_from_fft(int fft, string expected)
    {
        Assert.Equal(expected, AudioModeCatalog.ModeForFft(fft));
    }
}

public class DspMapperTests
{
    [Fact]
    public unsafe void ToNative_clamps_counts_and_copies_fields()
    {
        var state = DspState.CreateDefault();
        state.GraphicBandCount = 99;
        state.EqEnabled = false;
        state.Bypass = true;
        state.PreampDb = -3.5;
        state.GraphicGains[0] = 4.5;
        state.GraphicGains[9] = -2.25;
        state.ParametricEnabled = false;
        state.ParametricFilters = Enumerable.Range(0, 20)
            .Select(i => new FilterData { Type = AuroraFilterType.Peak, FrequencyHz = 100 + i, GainDb = 1, Q = 1.2 })
            .ToList();
        state.HeadphoneFilters = Enumerable.Range(0, 18)
            .Select(_ => new FilterData { Type = AuroraFilterType.LowShelf, FrequencyHz = 120, GainDb = 2, Q = 0.707 })
            .ToList();
        state.LimiterEnabled = true;
        state.LimiterCeilingDb = -1.5;

        var native = DspMapper.ToNative(state);

        Assert.Equal(0, native.EqEnabled);
        Assert.Equal(1, native.Bypass);
        Assert.Equal(-3.5, native.PreampDb);
        Assert.Equal(10, native.GraphicBandCount);
        Assert.Equal(4.5, native.GraphicGains[0]);
        Assert.Equal(-2.25, native.GraphicGains[9]);
        Assert.Equal(0, native.ParametricEnabled);
        Assert.Equal(DspConstants.MaxFilters, native.ParametricCount);
        Assert.Equal(DspConstants.MaxFilters, native.HeadphoneCount);
        Assert.Equal(1, native.LimiterEnabled);
        Assert.Equal(-1.5, native.LimiterCeilingDb);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(31)]
    public unsafe void ToNative_keeps_supported_band_counts(int bands)
    {
        var state = DspState.CreateDefault();
        state.GraphicBandCount = bands;
        Assert.Equal(bands, DspMapper.ToNative(state).GraphicBandCount);
    }

    [Fact]
    public unsafe void FromNative_maps_known_and_unknown_filter_types()
    {
        var native = new AuroraFilter
        {
            Type = (int)AuroraFilterType.HighShelf,
            Enabled = 0,
            FrequencyHz = 9000,
            GainDb = -2.5,
            Q = 0.707
        };
        var managed = DspMapper.FromNative(native);
        Assert.Equal(AuroraFilterType.HighShelf, managed.Type);
        Assert.False(managed.Enabled);
        Assert.Equal(9000, managed.FrequencyHz);
        Assert.Equal(-2.5, managed.GainDb);

        native.Type = 12345;
        Assert.Equal(AuroraFilterType.Peak, DspMapper.FromNative(native).Type);
    }
}

public class DspStateTests
{
    [Fact]
    public void Clone_is_a_deep_copy()
    {
        var original = DspState.CreateDefault();
        original.GraphicGains[2] = 3.0;
        original.ParametricFilters.Add(new FilterData { FrequencyHz = 250, GainDb = 2 });
        original.HeadphoneFilters.Add(new FilterData { FrequencyHz = 100, GainDb = 1.5 });
        original.BassBoostEnabled = true;

        var clone = original.Clone();
        clone.GraphicGains[2] = -9.0;
        clone.ParametricFilters[0].GainDb = 10.0;
        clone.HeadphoneFilters[0].GainDb = 9.0;
        clone.BassBoostEnabled = false;

        Assert.Equal(3.0, original.GraphicGains[2]);
        Assert.Equal(2.0, original.ParametricFilters[0].GainDb);
        Assert.Equal(1.5, original.HeadphoneFilters[0].GainDb);
        Assert.True(original.BassBoostEnabled);
    }

    [Fact]
    public void CopyPresetFieldsFrom_keeps_headphone_section_untouched()
    {
        var preset = DspState.CreateDefault();
        preset.PreampDb = -2.5;
        preset.GraphicGains[0] = 5.0;
        preset.ParametricFilters.Add(new FilterData { FrequencyHz = 2800, GainDb = 1.2 });
        preset.BassBoostEnabled = true;
        preset.HeadphoneEnabled = true;
        preset.HeadphonePreampDb = -6.0;
        preset.HeadphoneFilters.Add(new FilterData { FrequencyHz = 105, GainDb = 3 });

        var target = DspState.CreateDefault();
        target.HeadphoneEnabled = true;
        target.HeadphonePreampDb = -3.5;
        target.HeadphoneFilters.Add(new FilterData { FrequencyHz = 2700, GainDb = 2 });

        target.CopyPresetFieldsFrom(preset);

        Assert.Equal(-2.5, target.PreampDb);
        Assert.Equal(5.0, target.GraphicGains[0]);
        Assert.Single(target.ParametricFilters);
        Assert.True(target.BassBoostEnabled);
        // Headphone fields remain those of target, not preset.
        Assert.True(target.HeadphoneEnabled);
        Assert.Equal(-3.5, target.HeadphonePreampDb);
        Assert.Equal(2700, Assert.Single(target.HeadphoneFilters).FrequencyHz);
    }

    [Fact]
    public void CopyPresetFieldsFrom_tolerates_null_collections()
    {
        var source = DspState.CreateDefault();
        source.GraphicGains = null!;
        source.ParametricFilters = null!;
        source.HeadphoneFilters = null!;
        var target = DspState.CreateDefault();
        target.CopyPresetFieldsFrom(source);
        Assert.Equal(DspConstants.MaxGraphicBands, target.GraphicGains.Length);
        Assert.All(target.GraphicGains, g => Assert.Equal(0, g));
        Assert.Empty(target.ParametricFilters);
    }

    [Fact]
    public void ResetGraphicEq_only_clears_graphic_section()
    {
        var state = DspState.CreateDefault();
        state.PreampDb = 3;
        state.GraphicGains[0] = 6;
        state.BassBoostEnabled = true;
        state.ParametricFilters.Add(new FilterData());

        state.ResetGraphicEq();

        Assert.Equal(0, state.PreampDb);
        Assert.All(state.GraphicGains, g => Assert.Equal(0, g));
        Assert.True(state.BassBoostEnabled);
        Assert.Single(state.ParametricFilters);
    }

    [Fact]
    public void ResetAllEffects_restores_defaults_and_keeps_eq_sections()
    {
        var state = DspState.CreateDefault();
        state.GraphicGains[0] = 6;
        state.ParametricFilters.Add(new FilterData());
        state.BassBoostEnabled = true;
        state.BassBoostGainDb = 11;
        state.CompressorEnabled = true;
        state.CompRatio = 8;
        state.LimiterEnabled = true;
        state.StereoEnabled = true;
        state.CrossfeedEnabled = true;
        state.SurroundEnabled = true;
        state.LoudnessEnabled = true;

        state.ResetAllEffects();

        var d = DspState.CreateDefault();
        Assert.Equal(d.BassBoostGainDb, state.BassBoostGainDb);
        Assert.Equal(d.CompRatio, state.CompRatio);
        Assert.False(state.BassBoostEnabled);
        Assert.False(state.CompressorEnabled);
        Assert.False(state.LimiterEnabled);
        Assert.False(state.StereoEnabled);
        Assert.False(state.CrossfeedEnabled);
        Assert.False(state.SurroundEnabled);
        Assert.False(state.LoudnessEnabled);
        Assert.Equal(6, state.GraphicGains[0]);
        Assert.Single(state.ParametricFilters);
    }

    [Fact]
    public void ResetAllEffects_preserves_headphone_correction_state()
    {
        var state = DspState.CreateDefault();
        state.HeadphoneEnabled = true;
        state.HeadphonePreampDb = -4.5;
        state.HeadphoneFilters.Add(new FilterData { Type = AuroraFilterType.Peak, FrequencyHz = 3000, GainDb = 3.0, Q = 1.4 });
        state.BassBoostEnabled = true;

        state.ResetAllEffects();

        Assert.True(state.HeadphoneEnabled);
        Assert.Equal(-4.5, state.HeadphonePreampDb);
        var f = Assert.Single(state.HeadphoneFilters);
        Assert.Equal(3000, f.FrequencyHz);
        Assert.Equal(3.0, f.GainDb);
        Assert.False(state.BassBoostEnabled);
    }
}

public class BuiltInPresetTests
{
    [Fact]
    public void There_are_12_unique_factory_presets()
    {
        var presets = BuiltInPresets.CreateAll();
        Assert.Equal(12, presets.Count);
        Assert.Equal(12, presets.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(12, presets.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(presets, p =>
        {
            Assert.True(p.IsFactory);
            Assert.False(p.IsCustom);
            Assert.Equal("factory-", p.Id[..8]);
            Assert.False(string.IsNullOrWhiteSpace(p.Description));
            Assert.Contains(p.Category, BuiltInPresets.Categories);
        });
        Assert.Equal(Enumerable.Range(1, 12), presets.Select(p => p.SortOrder).OrderBy(o => o));
    }

    [Fact]
    public void Every_preset_has_safe_gains_and_preamp()
    {
        foreach (var preset in BuiltInPresets.CreateAll())
        {
            Assert.Equal(10, preset.Params.GraphicBandCount);
            Assert.All(preset.Params.GraphicGains, g => Assert.InRange(g, DspConstants.MinGraphicGainDb, DspConstants.MaxGraphicGainDb));
            Assert.InRange(preset.Params.PreampDb, -12.0, 0.0);
            Assert.True(preset.Params.ParametricFilters.Count <= DspConstants.MaxFilters);
        }
    }

    [Fact]
    public void Vocal_clarity_matches_the_reference_design()
    {
        var preset = BuiltInPresets.CreateAll().Single(p => p.Id == "factory-vocal-clarity");
        Assert.Equal("Vocal Clarity", preset.Name);
        Assert.Equal("Music", preset.Category);
        Assert.Equal(-1.0, preset.Params.PreampDb);
        Assert.Equal(new[] { 0.9, 4.0, 1.4, -1.1, 0.2, 0.4, -0.6, 1.6, 4.2, 1.5 }, preset.Params.GraphicGains.Take(10).ToArray());
        Assert.Equal(3, preset.Params.ParametricFilters.Count);
        Assert.Equal(AuroraFilterType.HighPass, preset.Params.ParametricFilters[0].Type);
        Assert.Equal(70.0, preset.Params.ParametricFilters[0].FrequencyHz);
        Assert.Equal(AuroraFilterType.Peak, preset.Params.ParametricFilters[1].Type);
        Assert.Equal(2800.0, preset.Params.ParametricFilters[1].FrequencyHz);
        Assert.Equal(AuroraFilterType.HighShelf, preset.Params.ParametricFilters[2].Type);
        Assert.Equal(11000.0, preset.Params.ParametricFilters[2].FrequencyHz);
    }

    [Fact]
    public void Preset_to_string_and_clone_are_safe()
    {
        var preset = BuiltInPresets.CreateAll()[1];
        Assert.Equal("Vocal Clarity", preset.ToString());
        var copy = preset.Clone();
        copy.Params.GraphicGains[0] = 11;
        copy.Name = "Changed";
        Assert.Equal(0.9, preset.Params.GraphicGains[0]);
        Assert.Equal("Vocal Clarity", preset.Name);
    }
}

public class HeadphoneProfileTests
{
    [Fact]
    public void Catalog_has_six_profiles_with_unique_ids()
    {
        Assert.Equal(6, HeadphoneProfiles.All.Count);
        Assert.Equal(6, HeadphoneProfiles.All.Select(p => p.Id).Distinct().Count());
        Assert.All(HeadphoneProfiles.All, p => Assert.False(string.IsNullOrWhiteSpace(p.Description)));
    }

    [Fact]
    public void Find_unknown_id_falls_back_to_balanced()
    {
        Assert.Equal("balanced", HeadphoneProfiles.Find("does-not-exist").Id);
        Assert.Equal("warm", HeadphoneProfiles.Find("WARM").Id);
        Assert.Equal("flat", HeadphoneProfiles.Find("flat").Id);
    }

    [Fact]
    public void ApplyTo_copies_filters_and_preamp_without_sharing_references()
    {
        var profile = HeadphoneProfiles.Find("balanced");
        var state = DspState.CreateDefault();
        HeadphoneProfiles.ApplyTo(state, profile, true);

        Assert.True(state.HeadphoneEnabled);
        Assert.Equal(profile.PreampDb, state.HeadphonePreampDb);
        Assert.Equal(profile.Filters.Count, state.HeadphoneFilters.Count);
        state.HeadphoneFilters[0].GainDb = 99;
        Assert.NotEqual(99, profile.Filters[0].GainDb);
    }
}

public class DspResponseTests
{
    [Fact]
    public void Flat_zero_gain_curve_is_silent_in_db_terms()
    {
        var state = DspState.CreateDefault();
        var curve = DspResponse.ComputeCurve(state, 48000, 64);
        Assert.Equal(64, curve.Length);
        Assert.All(curve, db => Assert.True(double.IsFinite(db)));
        Assert.All(curve, db => Assert.InRange(db, -0.05, 0.05));
    }

    [Fact]
    public void Preamp_only_curve_equals_preamp_gain()
    {
        var state = DspState.CreateDefault();
        state.PreampDb = 3.0;
        var curve = DspResponse.ComputeCurve(state, 48000, 32);
        Assert.All(curve, db => Assert.InRange(db, 2.95, 3.05));
    }

    [Fact]
    public void Graphic_curve_ignores_preamp_parametric_headphone_and_effects()
    {
        var a = DspState.CreateDefault();
        a.GraphicGains[3] = 6.0;

        var b = a.Clone();
        b.PreampDb = 9.0;
        b.ParametricFilters.Add(new FilterData { Type = AuroraFilterType.Peak, FrequencyHz = 1000, GainDb = 9 });
        b.HeadphoneFilters.Add(new FilterData { Type = AuroraFilterType.LowShelf, FrequencyHz = 100, GainDb = 6 });
        b.HeadphoneEnabled = true;
        b.BassBoostEnabled = true;
        b.BassBoostGainDb = 6;

        var curveA = DspResponse.ComputeGraphicCurve(a, 48000, 60);
        var curveB = DspResponse.ComputeGraphicCurve(b, 48000, 60);

        Assert.Equal(curveA.Length, curveB.Length);
        for (int i = 0; i < curveA.Length; i++) Assert.Equal(curveA[i], curveB[i], 6);
        Assert.Contains(curveA, db => db > 1.0); // the 6 dB boost at 250 Hz is visible
    }

    [Fact]
    public void Graphic_curve_follows_a_single_boosted_band()
    {
        var state = DspState.CreateDefault();
        state.GraphicGains[5] = 10.0; // 1 kHz band
        var curve = DspResponse.ComputeGraphicCurve(state, 48000, 201);

        // Find the sample nearest to 1 kHz in the log sweep.
        int nearest = Enumerable.Range(0, curve.Length)
            .OrderBy(i => Math.Abs(DspResponse.FrequencyAt(i, curve.Length) - 1000.0))
            .First();
        Assert.InRange(curve[nearest], 8.0, 10.5);
        // Far below the band the boost is much smaller than at the centre.
        Assert.True(curve[0] < curve[nearest]);
    }

    [Fact]
    public void Parametric_curve_uses_only_parametric_section()
    {
        var state = DspState.CreateDefault();
        state.GraphicGains[0] = 12;
        state.BassBoostEnabled = true;
        state.ParametricFilters.Add(new FilterData { Type = AuroraFilterType.Peak, FrequencyHz = 2000, GainDb = 6, Q = 2.0 });

        var curve = DspResponse.ComputeParametricCurve(state, 48000, 121);
        int nearest = Enumerable.Range(0, curve.Length)
            .OrderBy(i => Math.Abs(DspResponse.FrequencyAt(i, curve.Length) - 2000.0))
            .First();
        Assert.InRange(curve[nearest], 4.5, 7.0);
        Assert.True(curve[0] < 1.0);
        Assert.All(curve, db => Assert.True(double.IsFinite(db)));
    }

    [Fact]
    public void Headphone_curve_for_flat_profile_is_flat()
    {
        var flat = HeadphoneProfiles.Find("flat");
        var curve = DspResponse.ComputeHeadphoneCurve(flat, true, 48000, 48);
        Assert.All(curve, db => Assert.InRange(db, -0.05, 0.05));

        var balanced = HeadphoneProfiles.Find("balanced");
        var corrected = DspResponse.ComputeHeadphoneCurve(balanced, true, 48000, 48);
        Assert.Contains(corrected, db => db < -0.5); // correction curve is active
    }

    [Fact]
    public void Frequency_at_spans_20hz_to_20khz()
    {
        Assert.Equal(20.0, DspResponse.FrequencyAt(0, 101), 6);
        Assert.Equal(20000.0, DspResponse.FrequencyAt(100, 101), 6);
    }
}

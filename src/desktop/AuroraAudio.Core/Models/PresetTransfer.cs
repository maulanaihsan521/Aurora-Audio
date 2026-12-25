using System.Text.Json;
using System.Text.Json.Serialization;

namespace AuroraAudio.Core.Models;

/// <summary>
/// JSON export/import validation for presets. Accepts a single preset object, a raw array
/// of presets, or the backup wrapper ({ "presets": [...] }). Imported values are clamped
/// to the same safe ranges the UI sliders enforce, headphone correction is never imported,
/// and invalid band counts fall back to 10 bands.
/// </summary>
public static class PresetTransfer
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed class PresetBackup
    {
        public List<Preset> Presets { get; set; } = new();
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        foreach (var property in obj.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    public static string SerializePreset(Preset preset) => JsonSerializer.Serialize(preset, JsonOptions);

    public static string SerializeBackup(IEnumerable<Preset> presets) =>
        JsonSerializer.Serialize(new PresetBackup { Presets = presets.Select(p => p.Clone()).ToList() }, JsonOptions);

    public static List<Preset> ParseImported(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            return JsonSerializer.Deserialize<List<Preset>>(json, JsonOptions) ?? new();
        }
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            if (TryGetPropertyIgnoreCase(doc.RootElement, "presets", out var presetsEl) && presetsEl.ValueKind == JsonValueKind.Array)
            {
                return presetsEl.Deserialize<List<Preset>>(JsonOptions) ?? new();
            }
            if (TryGetPropertyIgnoreCase(doc.RootElement, "name", out _) &&
                TryGetPropertyIgnoreCase(doc.RootElement, "params", out _))
            {
                var one = doc.RootElement.Deserialize<Preset>(JsonOptions);
                return one == null ? new() : new List<Preset> { one };
            }
        }
        return new();
    }

    /// <summary>Clamps imported DSP state to the supported ranges without touching headphone filters.</summary>
    public static DspState NormalizeState(DspState s)
    {
        var n = DspState.CreateDefault();
        n.CopyPresetFieldsFrom(s);
        n.Bypass = false;

        n.GraphicBandCount = s.GraphicBandCount is 10 or 15 or 31 ? s.GraphicBandCount : 10;
        var gains = s.GraphicGains ?? Array.Empty<double>();
        for (int i = 0; i < n.GraphicGains.Length; i++)
        {
            double g = i < gains.Length ? gains[i] : 0.0;
            n.GraphicGains[i] = double.IsFinite(g)
                ? Math.Clamp(g, DspConstants.MinGraphicGainDb, DspConstants.MaxGraphicGainDb)
                : 0.0;
        }

        n.PreampDb = FiniteClamp(s.PreampDb, -24.0, 24.0, 0.0);

        n.ParametricFilters = (s.ParametricFilters ?? new())
            .Where(f => f != null)
            .Take(DspConstants.MaxFilters)
            .Select(NormalizeFilter)
            .ToList();
        n.HeadphoneFilters = new();

        n.BassBoostIntensity = FiniteClamp(s.BassBoostIntensity, 0, 100, 60);
        n.BassBoostFrequencyHz = FiniteClamp(s.BassBoostFrequencyHz, 40, 250, 100);
        n.BassBoostGainDb = FiniteClamp(s.BassBoostGainDb, 0, 12, 6);

        n.TrebleIntensity = FiniteClamp(s.TrebleIntensity, 0, 100, 50);
        n.TrebleFrequencyHz = FiniteClamp(s.TrebleFrequencyHz, 2000, 14000, 8000);
        n.TrebleGainDb = FiniteClamp(s.TrebleGainDb, 0, 12, 4);

        n.CompThresholdDb = FiniteClamp(s.CompThresholdDb, -60, 0, -18);
        n.CompRatio = FiniteClamp(s.CompRatio, 1, 20, 2.5);
        n.CompAttackMs = FiniteClamp(s.CompAttackMs, 0.1, 200, 15);
        n.CompReleaseMs = FiniteClamp(s.CompReleaseMs, 5, 2000, 150);
        n.CompMakeupDb = FiniteClamp(s.CompMakeupDb, 0, 24, 0);
        n.CompKneeDb = FiniteClamp(s.CompKneeDb, 0, 24, 6);

        n.LimiterThresholdDb = FiniteClamp(s.LimiterThresholdDb, -24, 0, -1);
        n.LimiterCeilingDb = FiniteClamp(s.LimiterCeilingDb, -12, 0, -1);
        n.LimiterReleaseMs = FiniteClamp(s.LimiterReleaseMs, 5, 1000, 80);

        n.StereoWidth = FiniteClamp(s.StereoWidth, 0, 2, 1);
        n.StereoBalance = FiniteClamp(s.StereoBalance, -1, 1, 0);

        n.CrossfeedIntensity = FiniteClamp(s.CrossfeedIntensity, 0, 100, 30);
        n.CrossfeedCutoffHz = FiniteClamp(s.CrossfeedCutoffHz, 300, 2000, 700);

        n.SurroundIntensity = FiniteClamp(s.SurroundIntensity, 0, 100, 50);

        n.LoudnessTargetDb = FiniteClamp(s.LoudnessTargetDb, -30, -6, -18);
        n.LoudnessSmoothingMs = FiniteClamp(s.LoudnessSmoothingMs, 50, 2000, 300);

        n.HeadphoneEnabled = false;
        n.HeadphonePreampDb = 0;
        return n;
    }

    private static FilterData NormalizeFilter(FilterData f) => new()
    {
        Type = Enum.IsDefined(typeof(Native.AuroraFilterType), f.Type) ? f.Type : Native.AuroraFilterType.Peak,
        Enabled = f.Enabled,
        FrequencyHz = FiniteClamp(f.FrequencyHz, 10, 24000, 1000),
        GainDb = FiniteClamp(f.GainDb, -24, 24, 0),
        Q = FiniteClamp(f.Q, 0.05, 30, 1.0)
    };

    private static double FiniteClamp(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    public static string SanitizeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "aurora-preset" : name.Trim();
    }

    /// <summary>Imported presets always become user presets with unique user- ids.</summary>
    public static string EnsureUserId(string? id, ISet<string> existingIds)
    {
        if (!string.IsNullOrWhiteSpace(id) &&
            id.StartsWith("user-", StringComparison.OrdinalIgnoreCase) &&
            !existingIds.Contains(id))
        {
            return id;
        }
        string candidate;
        do
        {
            candidate = "user-" + Guid.NewGuid().ToString("N");
        } while (existingIds.Contains(candidate));
        return candidate;
    }
}

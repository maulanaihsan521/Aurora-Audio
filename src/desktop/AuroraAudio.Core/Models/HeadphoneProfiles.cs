using AuroraAudio.Core.Native;

namespace AuroraAudio.Core.Models;

/// <summary>
/// Parametric headphone correction curves. These are generic target-curve
/// approximations built from biquad filters, NOT per-unit measured profiles and
/// not convolution impulse responses. Kept honest in UI and docs.
/// </summary>
public static class HeadphoneProfiles
{
    private static FilterData Peak(double hz, double gain, double q) =>
        new() { Type = AuroraFilterType.Peak, FrequencyHz = hz, GainDb = gain, Q = q };

    private static FilterData Shelf(AuroraFilterType type, double hz, double gain) =>
        new() { Type = type, FrequencyHz = hz, GainDb = gain, Q = 0.707 };

    public static readonly IReadOnlyList<HeadphoneProfile> All = new List<HeadphoneProfile>
    {
        new()
        {
            Id = "flat",
            Name = "Flat / Reference",
            Description = "Tanpa koreksi. Respons apa adanya dari headphone Anda.",
            PreampDb = 0,
            Filters = new List<FilterData>()
        },
        new()
        {
            Id = "balanced",
            Name = "Balanced (Harman-style)",
            Description = "Menambah sedikit low-end dan kejelasan sekitar 2.7 kHz, meredakan treble tinggi.",
            PreampDb = -3.5,
            Filters = new List<FilterData>
            {
                Shelf(AuroraFilterType.LowShelf, 105, 3.0),
                Peak(2700, 2.0, 1.4),
                Shelf(AuroraFilterType.HighShelf, 9000, -1.5)
            }
        },
        new()
        {
            Id = "warm",
            Name = "Warm & Smooth",
            Description = "Low-end hangat dengan puncak atas yang lembut dan tidak melelahkan.",
            PreampDb = -2.5,
            Filters = new List<FilterData>
            {
                Shelf(AuroraFilterType.LowShelf, 120, 2.5),
                Peak(3500, -2.0, 1.0),
                Shelf(AuroraFilterType.HighShelf, 8000, -2.5)
            }
        },
        new()
        {
            Id = "bright",
            Name = "Bright & Detailed",
            Description = "Membuka detail dan udara di atas 3 kHz.",
            PreampDb = -3.0,
            Filters = new List<FilterData>
            {
                Shelf(AuroraFilterType.LowShelf, 100, -1.0),
                Peak(3000, 2.5, 1.2),
                Shelf(AuroraFilterType.HighShelf, 10000, 2.5)
            }
        },
        new()
        {
            Id = "bass-focus",
            Name = "Bass Focus",
            Description = "Sub-bass dan kick yang lebih padat untuk genre elektronik/hip-hop.",
            PreampDb = -4.0,
            Filters = new List<FilterData>
            {
                Shelf(AuroraFilterType.LowShelf, 80, 4.0),
                Peak(200, 1.5, 1.0),
                Shelf(AuroraFilterType.HighShelf, 6000, -1.0)
            }
        },
        new()
        {
            Id = "studio",
            Name = "Studio Monitor",
            Description = "Perataan ringan: mengurangi resonansi rendah-puncak dan menambah keterbukaan atas.",
            PreampDb = -1.0,
            Filters = new List<FilterData>
            {
                Shelf(AuroraFilterType.LowShelf, 150, -1.0),
                Peak(1200, -1.5, 1.0),
                Shelf(AuroraFilterType.HighShelf, 7000, 1.0)
            }
        }
    };

    public static HeadphoneProfile Find(string? id) =>
        All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[1];

    public static void ApplyTo(DspState state, HeadphoneProfile profile, bool enabled)
    {
        state.HeadphoneEnabled = enabled;
        state.HeadphonePreampDb = profile.PreampDb;
        state.HeadphoneFilters = profile.Filters.Select(f => f.Clone()).ToList();
    }
}

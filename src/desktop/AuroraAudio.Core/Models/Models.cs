namespace AuroraAudio.Core.Models;

public sealed class AudioDevice
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string DeviceDesc { get; set; } = string.Empty;
    public string InterfaceName { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string Flow { get; set; } = "render";
    public int FormFactor { get; set; } = 10;
    public string FormFactorName { get; set; } = "UnknownFormFactor";
    public int State { get; set; }
    public string StateName { get; set; } = "Unknown";
    public bool Active { get; set; }
    public bool IsDefault { get; set; }
    public bool IsDefaultConsole { get; set; }
    public bool IsDefaultMultimedia { get; set; }
    public bool IsDefaultCommunications { get; set; }
    public int SampleRate { get; set; }
    public int Channels { get; set; }
    public int BitsPerSample { get; set; }
    public bool IsFloat { get; set; }
    public int MixSampleRate { get; set; }
    public int MixChannels { get; set; }
    public int MixBitsPerSample { get; set; }
    public bool MixIsFloat { get; set; }
    public double DefaultPeriodMs { get; set; }
    public double MinPeriodMs { get; set; }
    public int Error { get; set; }

    public bool IsRender => string.Equals(Flow, "render", StringComparison.OrdinalIgnoreCase);
    public string FlowLabel => IsRender ? "Output" : "Input";

    public bool HasDefaultRole => IsDefaultConsole || IsDefaultMultimedia || IsDefaultCommunications || IsDefault;

    /// <summary>Short, unambiguous badge text for the endpoint list (the detail panel lists full roles).</summary>
    public string DefaultBadgeText
    {
        get
        {
            bool console = IsDefaultConsole, media = IsDefaultMultimedia, comms = IsDefaultCommunications;
            int count = (console ? 1 : 0) + (media ? 1 : 0) + (comms ? 1 : 0);
            if (count == 0) return IsDefault ? "Default" : string.Empty;
            if (count >= 3) return "Default (All)";
            if (count == 2) return console && media ? "Default" : console ? "Default Console/Comms" : "Default Multimedia/Comms";
            return console ? "Default Console" : media ? "Default Multimedia" : "Default Comms";
        }
    }

    public string BitsLabel => BitsPerSample > 0
        ? $"{BitsPerSample}-bit{(IsFloat ? " float" : " PCM")}"
        : "Belum tersedia.";

    public string SampleRateLabel => SampleRate > 0 ? $"{SampleRate:N0} Hz" : "Belum tersedia.";

    public override string ToString() => Name;
}

public sealed class DeviceSnapshot
{
    public bool Supported { get; set; }
    public string Error { get; set; } = string.Empty;
    public string DefaultOutputId { get; set; } = string.Empty;
    public string DefaultInputId { get; set; } = string.Empty;
    public string DefaultOutputMultimediaId { get; set; } = string.Empty;
    public string DefaultInputCommunicationsId { get; set; } = string.Empty;
    public string DefaultOutputCommunicationsId { get; set; } = string.Empty;
    public List<AudioDevice> Devices { get; set; } = new();

    public AudioDevice? DefaultOutput => Devices.FirstOrDefault(d => d.Id == DefaultOutputId)
                                         ?? Devices.FirstOrDefault(d => d.IsRender && d.IsDefault);

    public AudioDevice? DefaultInput => Devices.FirstOrDefault(d => d.Id == DefaultInputId)
                                        ?? Devices.FirstOrDefault(d => !d.IsRender && d.IsDefault);
}

public sealed class Preset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Music";
    public string Description { get; set; } = string.Empty;
    public bool IsFactory { get; set; }
    public bool IsFavorite { get; set; }
    public bool IsCustom { get; set; }
    public int SortOrder { get; set; }
    public DspState Params { get; set; } = DspState.CreateDefault();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public string DisplayCategory => Category switch
    {
        "Reference" => "Referensi",
        "Movies" => "Film",
        "Gaming" => "Gaming",
        "Music" => "Musik",
        _ => Category
    };

    public override string ToString() => Name;

    public Preset Clone()
    {
        var copy = (Preset)MemberwiseClone();
        copy.Params = Params.Clone();
        return copy;
    }
}

public sealed class HeadphoneProfile
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public double PreampDb { get; set; }
    public List<FilterData> Filters { get; set; } = new();
    public bool IsFactory { get; set; } = true;

    public override string ToString() => Name;
}

public sealed class AppSettings
{
    public string Theme { get; set; } = "light"; // light | dark | system
    public string Language { get; set; } = "id";
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTray { get; set; }
    public bool StartMinimized { get; set; }
    public string AudioMode { get; set; } = "Hi-Res Quality";
    public int FftSize { get; set; } = 4096;
    public int UiFps { get; set; } = 30;
    public string HeadphoneProfileId { get; set; } = "balanced";
    public bool HeadphoneEnabled { get; set; } = true;
    public string PresetFilter { get; set; } = "all";
    public string LastPresetId { get; set; } = "factory-vocal-clarity";

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}

public sealed record AudioModeOption(string Name, int FftSize, string Description)
{
    public override string ToString() => Name;
}

public static class AudioModeCatalog
{
    public static readonly IReadOnlyList<AudioModeOption> All = new[]
    {
        new AudioModeOption("Hi-Res Quality", 4096, "FFT 4096 — resolusi frekuensi monitor tertinggi"),
        new AudioModeOption("Seimbang", 2048, "FFT 2048 — seimbang antara resolusi dan beban CPU"),
        new AudioModeOption("Responsif", 1024, "FFT 1024 — pembaruan spektrum paling cepat")
    };

    public static int FftSizeFor(string? name)
    {
        var option = All.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
        return option?.FftSize ?? 4096;
    }

    public static string ModeForFft(int fftSize) =>
        All.FirstOrDefault(o => o.FftSize == fftSize)?.Name ?? "Hi-Res Quality";
}

public static class DiagnosticStatus
{
    public const string Normal = "Normal";
    public const string Warning = "Warning";
    public const string Error = "Error";
    public const string NotAvailable = "Not Available";
    public const string NotTested = "Not Tested";
}

public sealed class DiagnosticCheck
{
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = DiagnosticStatus.NotAvailable;
    public string Detail { get; set; } = string.Empty;

    public bool IsNormal => Status == DiagnosticStatus.Normal;
    public bool IsWarning => Status == DiagnosticStatus.Warning;
    public bool IsError => Status == DiagnosticStatus.Error;
}

public sealed class DiagnosticReport
{
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    public string OverallStatus { get; set; } = DiagnosticStatus.NotAvailable;
    public string Summary { get; set; } = string.Empty;
    public List<DiagnosticCheck> Checks { get; set; } = new();
    public Dictionary<string, string> SystemInfo { get; set; } = new();
    public List<LogEntry> RecentLogs { get; set; } = new();
}

public sealed class LogEntry
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Level { get; set; } = "INFO";
    public string Source { get; set; } = "App";
    public string Message { get; set; } = string.Empty;

    public string LocalTimeText => Timestamp.ToLocalTime().ToString("HH:mm:ss");
    public string Display => $"[{LocalTimeText}] {Message}";
}

public sealed class DeviceEventRecord
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string EventType { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

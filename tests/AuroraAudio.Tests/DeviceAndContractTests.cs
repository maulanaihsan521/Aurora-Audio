using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;

namespace AuroraAudio.Tests;

public class DeviceModelTests
{
    private static AudioDevice Device(string id, string name, bool render = true, bool isDefault = false,
        bool console = false, bool multimedia = false, bool comms = false) => new()
    {
        Id = id,
        Name = name,
        Flow = render ? "render" : "capture",
        IsDefault = isDefault || console || multimedia || comms,
        IsDefaultConsole = console,
        IsDefaultMultimedia = multimedia,
        IsDefaultCommunications = comms
    };

    [Fact]
    public void Default_badge_is_unambiguous_for_single_roles()
    {
        var console = Device("a", "Speakers", console: true);
        Assert.True(console.HasDefaultRole);
        Assert.Equal("Default Console", console.DefaultBadgeText);

        var comms = Device("b", "Headset", render: false, comms: true);
        Assert.Equal("Default Comms", comms.DefaultBadgeText);

        var media = Device("c", "TV", multimedia: true);
        Assert.Equal("Default Multimedia", media.DefaultBadgeText);
    }

    [Fact]
    public void Default_badge_summarizes_combined_roles()
    {
        Assert.Equal("Default", Device("a", "A", console: true, multimedia: true).DefaultBadgeText);
        Assert.Equal("Default Console/Comms", Device("b", "B", console: true, comms: true).DefaultBadgeText);
        Assert.Equal("Default Multimedia/Comms", Device("c", "C", multimedia: true, comms: true).DefaultBadgeText);
        Assert.Equal("Default (All)", Device("d", "D", console: true, multimedia: true, comms: true).DefaultBadgeText);
        Assert.Equal("Default", Device("e", "E", isDefault: true).DefaultBadgeText);
    }

    [Fact]
    public void Non_default_device_has_empty_badge()
    {
        var d = Device("a", "Speakers");
        Assert.False(d.HasDefaultRole);
        Assert.Equal(string.Empty, d.DefaultBadgeText);
    }

    [Fact]
    public void Snapshot_resolves_default_endpoints_by_id_then_fallback()
    {
        var speakers = Device("out-1", "Speakers", console: true);
        var tv = Device("out-2", "TeamViewer", multimedia: true);
        var mic = Device("in-1", "Microphone", render: false, console: true, multimedia: true, comms: true);

        var snapshot = new DeviceSnapshot
        {
            Devices = new List<AudioDevice> { speakers, tv, mic },
            DefaultOutputId = "out-1",
            DefaultInputId = "in-1"
        };
        Assert.Same(speakers, snapshot.DefaultOutput);
        Assert.Same(mic, snapshot.DefaultInput);

        // Missing ids fall back to the first IsDefault entry of the right flow.
        snapshot.DefaultOutputId = "missing";
        snapshot.DefaultInputId = "missing";
        Assert.Same(speakers, snapshot.DefaultOutput);
        Assert.Same(mic, snapshot.DefaultInput);
    }

    [Fact]
    public void Device_labels_are_honest_when_data_is_missing()
    {
        var empty = new AudioDevice();
        Assert.Equal("Belum tersedia.", empty.SampleRateLabel);
        Assert.Equal("Belum tersedia.", empty.BitsLabel);
        Assert.Equal("render", empty.Flow);
        Assert.Equal("Output", empty.FlowLabel);
        Assert.Equal("Input", Device("i", "Mic", render: false).FlowLabel);

        var device = new AudioDevice { SampleRate = 48000, BitsPerSample = 32, IsFloat = true, Channels = 2 };
        Assert.EndsWith("Hz", device.SampleRateLabel);
        Assert.Equal("32-bit float", device.BitsLabel);
    }
}

public class ContractModelTests
{
    [Fact]
    public void Engine_snapshot_reports_latency_only_when_really_available()
    {
        var initial = EngineSnapshot.Initial;
        Assert.False(initial.HasSampleFormat);
        Assert.False(initial.StreamLatencyAvailable);
        Assert.Equal("Belum tersedia.", initial.LatencyLabel);
        Assert.Equal("Belum tersedia.", initial.SampleRateLabel);
        Assert.Equal("Belum tersedia.", initial.BitDepthLabel);
        Assert.Equal("Belum tersedia.", initial.ChannelsLabel);

        // Shared-mode WASAPI exposes 0 latency: never fabricate a value.
        var zeroLatency = new EngineSnapshot { IsRunning = true, SampleRate = 48000, Channels = 2, BitsPerSample = 32, IsFloat = true, StreamLatencyMs = 0 };
        Assert.True(zeroLatency.HasSampleFormat);
        Assert.False(zeroLatency.StreamLatencyAvailable);
        Assert.Equal("Belum tersedia.", zeroLatency.LatencyLabel);
        Assert.EndsWith("Hz", zeroLatency.SampleRateLabel);
        Assert.Equal("32-bit float", zeroLatency.BitDepthLabel);
        Assert.Equal("2 ch", zeroLatency.ChannelsLabel);

        var withLatency = new EngineSnapshot { IsRunning = true, StreamLatencyMs = 12.34, SampleRate = 48000, Channels = 2 };
        Assert.True(withLatency.StreamLatencyAvailable);
        Assert.Equal($"{12.34:0.0} ms", withLatency.LatencyLabel);
    }

    [Fact]
    public void Apo_status_is_never_reported_as_verified()
    {
        var none = new ApoRegistrationStatus();
        Assert.False(none.Active);
        Assert.Equal("Not Available", none.StatusLabel);

        var sharedOnly = new ApoRegistrationStatus { SharedBlockOpen = true };
        Assert.False(sharedOnly.Active);
        Assert.Equal("Not Available", sharedOnly.StatusLabel);

        var registered = new ApoRegistrationStatus { ComRegistered = true, EndpointRegistered = true };
        Assert.True(registered.Active);
        Assert.Equal("Registered (not verified)", registered.StatusLabel);
        Assert.DoesNotContain("verified", registered.StatusLabel.Replace("not verified", string.Empty), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void App_info_constants_match_release_contract()
    {
        Assert.Equal("1.0.0", AppInfo.Version);
        Assert.Equal("AURORA AUDIO PROFESSIONAL", AppInfo.ProductName);
        Assert.Equal("Stable", AppInfo.BuildChannel);
        Assert.Equal(1, AppInfo.NativeAbiVersion);
        Assert.Equal("{7C2E9C4B-6A1F-4E77-9B1E-5B6D1A9F0A01}", AppInfo.ApoClsid);
        Assert.True(Guid.TryParse(AppInfo.ApoClsid.Trim('{', '}'), out _));
    }
}

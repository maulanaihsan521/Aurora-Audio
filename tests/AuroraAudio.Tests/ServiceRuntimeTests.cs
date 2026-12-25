using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Services;

namespace AuroraAudio.Tests;

public class ServiceRuntimeTests
{
    private sealed class EmptyDeviceService : IDeviceService
    {
        public DeviceSnapshot Snapshot { get; } = new() { Supported = true, Devices = new List<AudioDevice>() };
        public event EventHandler? DevicesChanged { add { } remove { } }
        public event EventHandler<string>? RawDeviceEvent { add { } remove { } }
        public Task<DeviceSnapshot> RefreshAsync() => Task.FromResult(Snapshot);
        public void Dispose() { }
    }

    [Fact]
    public void ApplyParams_opens_and_publishes_the_shared_parameter_block()
    {
        using var engine = new AudioEngineService();
        Assert.False(engine.SharedBlockOpen);
        Assert.False(engine.ParamsPublished);

        var state = DspState.CreateDefault();
        state.PreampDb = -3.5;
        state.GraphicGains[0] = 4.0;
        engine.ApplyParams(state);

        // Regression: native aurora_shared_open/publish return S_OK (0) on success.
        Assert.True(engine.SharedBlockOpen);
        Assert.True(engine.ParamsPublished);

        // Subsequent updates reuse the open block and re-publish new parameters.
        state.PreampDb = 2.0;
        engine.ApplyParams(state);
        Assert.True(engine.SharedBlockOpen);
        Assert.True(engine.ParamsPublished);
    }

    [Fact]
    public void Apo_status_reports_open_shared_block_without_claiming_apo_is_active()
    {
        using var engine = new AudioEngineService();
        engine.ApplyParams(DspState.CreateDefault());

        var service = new ApoStatusService(new EmptyDeviceService(), engine);
        var status = service.Check();

        Assert.True(status.SharedBlockOpen);
        Assert.Contains("Shared parameter block terbuka", status.Detail, StringComparison.OrdinalIgnoreCase);
        // An open shared block must never be presented as an active / verified APO.
        if (!status.ComRegistered || !status.EndpointRegistered)
        {
            Assert.False(status.Active);
            Assert.Equal("Not Available", status.StatusLabel);
        }
    }

    [Fact]
    public void Startup_command_for_apphost_quotes_exe_and_passes_minimized()
    {
        string dir = Path.Combine(Path.GetTempPath(), "aurora-startup-" + Guid.NewGuid().ToString("N"));
        string exe = Path.Combine(dir, "AuroraAudio.exe");
        Assert.Equal($"\"{exe}\" --minimized", StartupRegistrationService.BuildStartupCommand(exe, dir));
    }

    [Fact]
    public void Startup_command_for_dotnet_host_includes_the_managed_dll()
    {
        string dir = Path.Combine(Path.GetTempPath(), "aurora-startup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string dll = Path.Combine(dir, "AuroraAudio.dll");
            File.WriteAllBytes(dll, Array.Empty<byte>());
            string host = Path.Combine(dir, "dotnet.exe");
            Assert.Equal($"\"{host}\" \"{dll}\" --minimized",
                StartupRegistrationService.BuildStartupCommand(host, dir));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void Startup_command_for_dotnet_without_dll_falls_back_to_apphost()
    {
        string dir = Path.Combine(Path.GetTempPath(), "aurora-startup-" + Guid.NewGuid().ToString("N"));
        string host = Path.Combine(dir, "dotnet.exe");
        string fallback = Path.Combine(dir, "AuroraAudio.exe");
        Assert.Equal($"\"{fallback}\" --minimized", StartupRegistrationService.BuildStartupCommand(host, dir));
    }

    [Fact]
    public void Startup_command_without_process_path_falls_back_to_apphost()
    {
        string dir = Path.Combine(Path.GetTempPath(), "aurora-startup-" + Guid.NewGuid().ToString("N"));
        string fallback = Path.Combine(dir, "AuroraAudio.exe");
        Assert.Equal($"\"{fallback}\" --minimized", StartupRegistrationService.BuildStartupCommand(null, dir));
    }
}

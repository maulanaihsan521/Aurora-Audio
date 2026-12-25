using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Core.Native;

namespace AuroraAudio.Services;

/// <summary>Core Audio endpoint enumeration + hotplug notifications via the native bridge.</summary>
public sealed class DeviceService : IDeviceService
{
    private const int JsonCapacity = 131072;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly NativeMethods.AuroraDeviceEventCallback _callback; // rooted
    private readonly Action<string, string>? _log;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private IntPtr _handle;
    private DeviceSnapshot _snapshot = new() { Supported = false, Error = "Belum tersedia." };
    private CancellationTokenSource? _debounce;
    private volatile bool _disposed;

    public DeviceService(Action<string, string>? log = null)
    {
        _log = log;
        _callback = OnNativeDeviceEvent;
        _handle = NativeMethods.aurora_devices_create();
        if (_handle != IntPtr.Zero)
        {
            NativeMethods.aurora_devices_set_callback(_handle, _callback, IntPtr.Zero);
        }
    }

    public DeviceSnapshot Snapshot => Volatile.Read(ref _snapshot);
    public event EventHandler? DevicesChanged;

    /// <summary>Raised with event type name and device id (already formatted) before debounced refresh.</summary>
    public event EventHandler<string>? RawDeviceEvent;

    public async Task<DeviceSnapshot> RefreshAsync()
    {
        if (_disposed) return Volatile.Read(ref _snapshot);
        if (_handle == IntPtr.Zero)
        {
            var failed = new DeviceSnapshot { Supported = false, Error = "Native bridge tidak tersedia." };
            Publish(failed);
            return failed;
        }

        await _refreshLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return Volatile.Read(ref _snapshot);
            var result = await Task.Run(RefreshCore).ConfigureAwait(false);
            if (_disposed) return result;
            Publish(result);
            return result;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private void Publish(DeviceSnapshot snapshot)
    {
        Volatile.Write(ref _snapshot, snapshot);
        DevicesChanged?.Invoke(this, EventArgs.Empty);
    }

    private unsafe DeviceSnapshot RefreshCore()
    {
        try
        {
            int written;
            var bytes = new byte[JsonCapacity];
            lock (_gate)
            {
                if (_disposed || _handle == IntPtr.Zero)
                {
                    return new DeviceSnapshot { Supported = false, Error = "Layanan perangkat sudah ditutup." };
                }
                // The native refresh is a handle-validating call; enumeration always queries Core Audio live.
                int hr = NativeMethods.aurora_devices_refresh(_handle);
                if (hr != 0)
                {
                    _log?.Invoke("WARN", $"Device refresh returned 0x{hr:X8}");
                }
                fixed (byte* p = bytes)
                {
                    written = NativeMethods.aurora_devices_get_json(_handle, p, JsonCapacity);
                }
            }
            // The native contract returns the required size including the terminating NUL.
            if (written <= 1)
            {
                return new DeviceSnapshot { Supported = false, Error = $"Device enumeration failed (0x{written:X8})." };
            }
            if (written > JsonCapacity)
            {
                return new DeviceSnapshot { Supported = false, Error = "Device enumeration JSON exceeds buffer capacity." };
            }
            int length = written - 1;
            if (length > 0 && bytes[length - 1] == 0) length--;
            var json = Encoding.UTF8.GetString(bytes, 0, length);
            var snap = JsonSerializer.Deserialize<DeviceSnapshot>(json, JsonOptions);
            return snap ?? new DeviceSnapshot { Supported = false, Error = "Empty device JSON." };
        }
        catch (Exception ex)
        {
            _log?.Invoke("ERROR", $"Device enumeration exception: {ex.Message}");
            return new DeviceSnapshot { Supported = false, Error = ex.Message };
        }
    }

    private void OnNativeDeviceEvent(int eventType, int flow, IntPtr deviceIdUtf8, IntPtr userData)
    {
        try
        {
            if (_disposed) return;
            var id = NativeMethods.ReadUtf8(deviceIdUtf8);
            var typeName = eventType switch
            {
                0 => "Added",
                1 => "Removed",
                2 => "StateChanged",
                3 => "DefaultChanged",
                4 => "PropertyChanged",
                _ => $"Event{eventType}"
            };
            var flowName = flow == 0 ? "Output" : "Input";
            RawDeviceEvent?.Invoke(this, $"{flowName} {typeName}: {id}");

            // Debounce bursts of Core Audio callbacks into one refresh.
            var cts = new CancellationTokenSource();
            var old = Interlocked.Exchange(ref _debounce, cts);
            try { old?.Cancel(); } catch { /* already disposed */ }
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(350, cts.Token).ConfigureAwait(false);
                    if (!_disposed) await RefreshAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    _log?.Invoke("WARN", $"Device hotplug refresh failed: {ex.Message}");
                }
                finally
                {
                    Interlocked.CompareExchange(ref _debounce, null, cts);
                    cts.Dispose();
                    old?.Dispose();
                }
            });
        }
        catch
        {
            // Never throw across native COM callback boundary.
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                var cts = Interlocked.Exchange(ref _debounce, null);
                try { cts?.Cancel(); } catch { /* ignore */ }
                cts?.Dispose();
                if (_handle != IntPtr.Zero)
                {
                    NativeMethods.aurora_devices_set_callback(_handle, null!, IntPtr.Zero);
                    NativeMethods.aurora_devices_destroy(_handle);
                    _handle = IntPtr.Zero;
                }
            }
            catch { /* native teardown must never crash shutdown */ }
        }
    }
}

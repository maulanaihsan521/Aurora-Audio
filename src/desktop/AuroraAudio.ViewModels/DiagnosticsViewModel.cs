using System.Collections.ObjectModel;
using System.Text;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class DiagnosticsViewModel : PageViewModelBase
{
    private readonly AudioSession _session;
    private readonly IUserDialogService _dialogs;
    private bool _isBusy;
    private string _overallStatus = DiagnosticStatus.NotAvailable;
    private string _summary = "Belum dijalankan.";
    private string _generatedAtText = "Belum tersedia.";
    private DateTime _lastRun = DateTime.MinValue;

    public DiagnosticsViewModel(AudioSession session, IUserDialogService dialogs)
    {
        _session = session;
        _dialogs = dialogs;
        RunCommand = new AsyncRelayCommand(() => RunAsync(force: true));
        ExportCommand = new RelayCommand(Export, () => Checks.Count > 0);
        _session.Log.Logged += (_, entry) => OnUi(() =>
        {
            Logs.Insert(0, entry);
            while (Logs.Count > 80) Logs.RemoveAt(Logs.Count - 1);
        });
    }

    public AsyncRelayCommand RunCommand { get; }
    public RelayCommand ExportCommand { get; }

    public ObservableCollection<DiagnosticCheck> Checks { get; } = new();
    public ObservableCollection<InfoRow> SystemInfoItems { get; } = new();
    public ObservableCollection<LogEntry> Logs { get; } = new();
    public ObservableCollection<DeviceEventRecord> DeviceEvents { get; } = new();

    public bool IsBusy
    {
        get => _isBusy;
        private set { if (SetProperty(ref _isBusy, value)) { RunCommand.RaiseCanExecuteChanged(); ExportCommand.RaiseCanExecuteChanged(); } }
    }

    public string OverallStatus
    {
        get => _overallStatus;
        private set { if (SetProperty(ref _overallStatus, value)) { RaisePropertyChanged(nameof(OverallIsNormal)); RaisePropertyChanged(nameof(OverallIsWarning)); RaisePropertyChanged(nameof(OverallIsError)); } }
    }
    public bool OverallIsNormal => OverallStatus == DiagnosticStatus.Normal;
    public bool OverallIsWarning => OverallStatus == DiagnosticStatus.Warning;
    public bool OverallIsError => OverallStatus == DiagnosticStatus.Error;

    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }
    public string GeneratedAtText { get => _generatedAtText; private set => SetProperty(ref _generatedAtText, value); }
    public string CheckCountText
    {
        get
        {
            int normal = Checks.Count(c => c.Status == DiagnosticStatus.Normal);
            int notAvailable = Checks.Count(c => c.Status == DiagnosticStatus.NotAvailable || c.Status == DiagnosticStatus.NotTested);
            int problem = Checks.Count(c => c.Status is DiagnosticStatus.Warning or DiagnosticStatus.Error);
            return $"{normal} normal • {notAvailable} belum tersedia/belum diuji • {problem} peringatan/error";
        }
    }

    public override async Task OnNavigatedToAsync()
    {
        if (DateTime.UtcNow - _lastRun > TimeSpan.FromSeconds(3))
        {
            await RunAsync(force: false).ConfigureAwait(true);
        }
    }

    public async Task RunAsync(bool force)
    {
        if (IsBusy) return;
        if (!force && DateTime.UtcNow - _lastRun < TimeSpan.FromSeconds(2)) return;
        IsBusy = true;
        try
        {
            var report = await _session.Diagnostics.RunAsync(_session.Store.DatabasePath).ConfigureAwait(true);
            _lastRun = DateTime.UtcNow;
            Checks.Clear();
            foreach (var c in report.Checks) Checks.Add(c);
            SystemInfoItems.Clear();
            foreach (var kv in report.SystemInfo) SystemInfoItems.Add(new InfoRow(kv.Key, kv.Value));
            Logs.Clear();
            foreach (var l in report.RecentLogs) Logs.Add(l);
            try
            {
                var events = await _session.Store.GetRecentDeviceEventsAsync(12).ConfigureAwait(true);
                DeviceEvents.Clear();
                foreach (var e in events) DeviceEvents.Add(e);
            }
            catch { /* non-critical */ }
            OverallStatus = report.OverallStatus;
            Summary = report.Summary;
            GeneratedAtText = report.GeneratedAt.ToLocalTime().ToString("dd MMM yyyy • HH:mm:ss");
            RaisePropertyChanged(nameof(CheckCountText));
            ExportCommand.RaiseCanExecuteChanged();
        }
        catch (Exception ex)
        {
            _session.Log.Error("Diagnostics", $"Diagnostik gagal: {ex.Message}");
            _dialogs.Alert("Diagnostik Gagal", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Export()
    {
        var path = _dialogs.SaveTextFile($"aurora-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt", "Laporan teks (*.txt)|*.txt");
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("AURORA AUDIO PROFESSIONAL — Laporan Diagnostik");
            sb.AppendLine($"Dibuat: {GeneratedAtText}");
            sb.AppendLine($"Status keseluruhan: {OverallStatus}");
            sb.AppendLine($"Ringkasan: {Summary}");
            sb.AppendLine();
            sb.AppendLine("== PEMERIKSAAN ==");
            foreach (var c in Checks) sb.AppendLine($"[{c.Status}] {c.Name}: {c.Detail}");
            sb.AppendLine();
            sb.AppendLine("== INFORMASI SISTEM ==");
            foreach (var kv in SystemInfoItems) sb.AppendLine($"{kv.Key}: {kv.Value}");
            sb.AppendLine();
            sb.AppendLine("== LOG TERAKHIR ==");
            foreach (var l in Logs) sb.AppendLine($"[{l.Timestamp.ToLocalTime():yyyy-MM-dd HH:mm:ss}] [{l.Level}] [{l.Source}] {l.Message}");
            if (DeviceEvents.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("== PERISTIWA PERANGKAT ==");
                foreach (var e in DeviceEvents) sb.AppendLine($"[{e.Timestamp.ToLocalTime():yyyy-MM-dd HH:mm:ss}] [{e.EventType}] {e.Message}");
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            _session.Notify("Laporan diagnostik diekspor.");
        }
        catch (Exception ex)
        {
            _dialogs.Alert("Ekspor Gagal", ex.Message);
        }
    }
}

public sealed record InfoRow(string Key, string Value);

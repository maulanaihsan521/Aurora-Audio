using System.Collections.ObjectModel;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class PresetItemViewModel : ObservableObject
{
    private bool _isActive;

    public PresetItemViewModel(Preset model, bool isActive)
    {
        Model = model;
        _isActive = isActive;
    }

    public Preset Model { get; }
    public string Id => Model.Id;
    public string Name => Model.Name;
    public string Description => string.IsNullOrWhiteSpace(Model.Description) ? "Tanpa deskripsi." : Model.Description;
    public string CategoryDisplay => Model.DisplayCategory;
    public bool IsFavorite => Model.IsFavorite;
    public bool IsCustom => Model.IsCustom;
    public bool IsFactory => Model.IsFactory;
    public string BadgeText => IsCustom ? "Kustom" : "Bawaan";
    public IconKind Icon => Model.Category switch
    {
        "Reference" => IconKind.Equalizer,
        "Movies" => IconKind.Monitor,
        "Gaming" => IconKind.Speaker,
        _ => IconKind.Music
    };
    public IconKind FavoriteIcon => IsFavorite ? IconKind.StarFilled : IconKind.Star;
    public string Summary => $"{Model.Params.GraphicBandCount}-band • Preamp {(Model.Params.PreampDb > 0 ? "+" : "")}{Model.Params.PreampDb:0.0} dB" +
                             (Model.Params.CompressorEnabled ? " • Comp" : "") +
                             (Model.Params.LimiterEnabled ? " • Limiter" : "") +
                             (Model.Params.SurroundEnabled ? " • Surround" : "");
    public bool IsActive { get => _isActive; set { if (SetProperty(ref _isActive, value)) RaisePropertyChanged(nameof(ApplyLabel)); } }
    public string ApplyLabel => IsActive ? "Aktif" : "Terapkan";
}

public sealed class PresetsViewModel : PageViewModelBase
{
    private readonly AudioSession _session;
    private readonly IUserDialogService _dialogs;
    private string _searchText = string.Empty;
    private string _selectedCategory = "Semua";
    private bool _reloading;

    public PresetsViewModel(AudioSession session, IUserDialogService dialogs)
    {
        _session = session;
        _dialogs = dialogs;
        _session.PresetsChanged += (_, _) => OnUi(Reload);
        _session.PresetStateChanged += (_, _) => OnUi(UpdateActiveState);

        ApplyCommand = new AsyncRelayCommand(async p =>
        {
            if (p is PresetItemViewModel item) await ApplyAsync(item).ConfigureAwait(true);
        });
        ToggleFavoriteCommand = new AsyncRelayCommand(async p =>
        {
            if (p is PresetItemViewModel item) await _session.ToggleFavoriteAsync(item.Id).ConfigureAwait(true);
        });
        DeleteCommand = new AsyncRelayCommand(async p =>
        {
            if (p is PresetItemViewModel item && item.IsCustom)
            {
                if (!_dialogs.Confirm("Hapus Preset", $"Hapus preset kustom '{item.Name}'? Tindakan ini tidak dapat dibatalkan.")) return;
                await _session.DeleteCustomPresetAsync(item.Id).ConfigureAwait(true);
            }
        });
        CreateCommand = new AsyncRelayCommand(CreateAsync);
        SaveCurrentCommand = new AsyncRelayCommand(() => _session.SaveCurrentPresetAsync());
        RestoreFactoryCommand = new AsyncRelayCommand(RestoreFactoryAsync);
        ImportCommand = new AsyncRelayCommand(ImportAsync);
        ExportCommand = new AsyncRelayCommand(ExportAsync);
        Reload();
    }

    public AsyncRelayCommand ApplyCommand { get; }
    public AsyncRelayCommand ToggleFavoriteCommand { get; }
    public AsyncRelayCommand DeleteCommand { get; }
    public AsyncRelayCommand CreateCommand { get; }
    public AsyncRelayCommand SaveCurrentCommand { get; }
    public AsyncRelayCommand RestoreFactoryCommand { get; }
    public AsyncRelayCommand ImportCommand { get; }
    public AsyncRelayCommand ExportCommand { get; }

    public IReadOnlyList<string> Categories { get; } = new[] { "Semua", "Favorit", "Referensi", "Musik", "Film", "Gaming", "Kustom" };
    public ObservableCollection<PresetItemViewModel> FilteredPresets { get; } = new();

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value ?? string.Empty)) ApplyFilters(); }
    }

    public string SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (!SetProperty(ref _selectedCategory, string.IsNullOrEmpty(value) ? "Semua" : value)) return;
            ApplyFilters();
        }
    }

    public string ActivePresetName => _session.CurrentPresetName;
    public string ActivePresetSummary
    {
        get
        {
            var p = _session.CurrentPreset;
            if (p == null) return "Belum ada preset aktif.";
            return $"{p.DisplayCategory} • {(p.IsCustom ? "Kustom" : "Bawaan")} • {(p.IsFactory ? "12 preset bawaan tersedia" : "preset pengguna")}";
        }
    }
    public string CountText
    {
        get
        {
            int factory = _session.Presets.Count(p => p.IsFactory);
            int user = _session.Presets.Count(p => p.IsCustom);
            return $"{_session.Presets.Count} preset • {factory} bawaan • {user} kustom";
        }
    }
    public string EmptyText => _session.Presets.Count == 0 ? "Belum ada preset." : "Tidak ada preset yang cocok dengan filter.";
    public bool IsEmpty => FilteredPresets.Count == 0;
    public bool IsDirty => _session.IsDirty;

    public override void RefreshFromSession() => Reload();

    private void Reload()
    {
        if (_reloading) return;
        _reloading = true;
        try
        {
            FilteredPresets.Clear();
            foreach (var preset in _session.Presets)
            {
                FilteredPresets.Add(new PresetItemViewModel(preset, preset.Id == _session.CurrentPreset?.Id) { IsActive = _session.IsDirty && preset.Id == _session.CurrentPreset?.Id });
            }
        }
        finally
        {
            _reloading = false;
        }
        ApplyFilters();
        RaisePropertyChanged(nameof(ActivePresetName));
        RaisePropertyChanged(nameof(ActivePresetSummary));
        RaisePropertyChanged(nameof(CountText));
        RaisePropertyChanged(nameof(IsDirty));
        RaisePropertyChanged(nameof(EmptyText));
    }

    private void UpdateActiveState()
    {
        foreach (var item in FilteredPresets)
        {
            item.IsActive = item.Id == _session.CurrentPreset?.Id;
        }
        RaisePropertyChanged(nameof(ActivePresetName));
        RaisePropertyChanged(nameof(ActivePresetSummary));
        RaisePropertyChanged(nameof(IsDirty));
    }

    private void ApplyFilters()
    {
        IEnumerable<PresetItemViewModel> query = _session.Presets.Select(p => new PresetItemViewModel(p, p.Id == _session.CurrentPreset?.Id));
        var cat = SelectedCategory;
        query = cat switch
        {
            "Favorit" => query.Where(p => p.IsFavorite),
            "Kustom" => query.Where(p => p.IsCustom),
            "Referensi" => query.Where(p => p.Model.Category == "Reference"),
            "Musik" => query.Where(p => p.Model.Category == "Music"),
            "Film" => query.Where(p => p.Model.Category == "Movies"),
            "Gaming" => query.Where(p => p.Model.Category == "Gaming"),
            _ => query
        };
        var q = SearchText.Trim();
        if (q.Length > 0)
        {
            query = query.Where(p => p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                                     p.Description.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                                     p.CategoryDisplay.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        }
        FilteredPresets.Clear();
        foreach (var item in query) FilteredPresets.Add(item);
        RaisePropertyChanged(nameof(IsEmpty));
        RaisePropertyChanged(nameof(CountText));
    }

    private async Task ApplyAsync(PresetItemViewModel item)
    {
        await _session.SelectPresetAsync(item.Id).ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(_session.InitializeError)) return;
        UpdateActiveState();
    }

    private async Task CreateAsync()
    {
        var name = _dialogs.PromptSavePreset("Simpan Preset Baru", "Preset Kustom", out var category, out var description);
        if (string.IsNullOrWhiteSpace(name)) return;
        var preset = await _session.SaveAsNewPresetAsync(name, category, description).ConfigureAwait(true);
        if (preset != null)
        {
            SelectedCategory = "Semua";
            SearchText = string.Empty;
            Reload();
        }
    }

    private async Task RestoreFactoryAsync()
    {
        if (!_dialogs.Confirm("Pulihkan Preset Bawaan",
                "Kembalikan 12 preset bawaan ke nilai pabrik? Perubahan Anda pada preset bawaan akan hilang. Preset kustom tidak terhapus."))
            return;
        await _session.RestoreFactoryDefaultsAsync().ConfigureAwait(true);
        Reload();
    }

    private async Task ExportAsync(object? parameter)
    {
        bool all = parameter as string == "all";
        string suggested = all ? "aurora-presets-backup.json" : PresetTransfer.SanitizeFileName(_session.CurrentPresetName) + ".json";
        var path = _dialogs.SaveJsonFile(suggested);
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            string json;
            if (all)
            {
                json = PresetTransfer.SerializeBackup(_session.Presets);
            }
            else if (_session.CurrentPreset != null)
            {
                json = PresetTransfer.SerializePreset(_session.CurrentPreset);
            }
            else
            {
                _dialogs.Alert("Ekspor", "Belum ada preset aktif untuk diekspor.");
                return;
            }
            await File.WriteAllTextAsync(path, json).ConfigureAwait(true);
            _session.Log.Info("Presets", $"Preset diekspor ke {path}");
            _session.Notify(all ? "Semua preset diekspor." : $"Preset '{_session.CurrentPresetName}' diekspor.");
        }
        catch (Exception ex)
        {
            _dialogs.Alert("Ekspor Gagal", ex.Message);
            _session.Log.Error("Presets", $"Ekspor gagal: {ex.Message}");
        }
    }

    private async Task ImportAsync()
    {
        var path = _dialogs.OpenJsonFile();
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var json = await File.ReadAllTextAsync(path).ConfigureAwait(true);
            var imported = PresetTransfer.ParseImported(json);
            if (imported.Count == 0)
            {
                _dialogs.Alert("Impor", "File tidak berisi preset Aurora Audio yang valid.");
                return;
            }
            int count = 0;
            var existingIds = _session.Presets.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var p in imported)
            {
                if (p.Params == null) continue;
                p.Params = PresetTransfer.NormalizeState(p.Params);
                p.Name = string.IsNullOrWhiteSpace(p.Name) ? "Preset Impor" : p.Name.Trim();
                p.Description ??= string.Empty;
                if (string.IsNullOrWhiteSpace(p.Category)) p.Category = "Music";
                p.IsFactory = false;
                p.IsCustom = true;
                p.Id = PresetTransfer.EnsureUserId(p.Id, existingIds);
                existingIds.Add(p.Id);
                p.CreatedAt = DateTime.UtcNow;
                p.UpdatedAt = DateTime.UtcNow;
                p.SortOrder = 100 + count;
                await _session.Store.UpsertAsync(p).ConfigureAwait(true);
                count++;
            }
            await _session.ReloadPresetsAsync().ConfigureAwait(true);
            _session.Log.Info("Presets", $"{count} preset diimpor dari {path}");
            _session.Notify($"{count} preset diimpor sebagai preset kustom.");
            SelectedCategory = "Semua";
            Reload();
        }
        catch (Exception ex)
        {
            _dialogs.Alert("Impor Gagal", $"File tidak dapat dibaca sebagai preset: {ex.Message}");
            _session.Log.Error("Presets", $"Impor gagal: {ex.Message}");
        }
    }
}

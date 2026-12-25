using System.Collections.ObjectModel;
using AuroraAudio.Core.Models;
using AuroraAudio.Core.Native;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class ParametricFilterItem : ObservableObject
{
    private readonly Action<ParametricFilterItem> _changed;
    private bool _loading;

    public ParametricFilterItem(FilterData data, Action<ParametricFilterItem> changed)
    {
        _changed = changed;
        _loading = true;
        TypeIndex = (int)data.Type;
        Enabled = data.Enabled;
        FrequencyHz = data.FrequencyHz;
        GainDb = data.GainDb;
        Q = data.Q;
        _loading = false;
    }

    public string[] TypeNames => DspConstants.FilterTypeNames;

    private int _typeIndex;
    public int TypeIndex
    {
        get => _typeIndex;
        set
        {
            if (!SetProperty(ref _typeIndex, Math.Clamp(value, 0, 6))) return;
            RaisePropertyChanged(nameof(TypeName));
            Notify();
        }
    }

    public string TypeName => TypeNames[Math.Clamp(TypeIndex, 0, TypeNames.Length - 1)];

    private bool _enabled;
    public bool Enabled
    {
        get => _enabled;
        set { if (SetProperty(ref _enabled, value)) Notify(); }
    }

    private double _frequencyHz;
    public double FrequencyHz
    {
        get => _frequencyHz;
        set
        {
            var v = Math.Clamp(Math.Round(value, 1), 20.0, 20000.0);
            if (SetProperty(ref _frequencyHz, v))
            {
                RaisePropertyChanged(nameof(FrequencyLabel));
                Notify();
            }
        }
    }

    private double _gainDb;
    public double GainDb
    {
        get => _gainDb;
        set
        {
            var v = Math.Clamp(Math.Round(value, 1), -18.0, 18.0);
            if (SetProperty(ref _gainDb, v))
            {
                RaisePropertyChanged(nameof(GainLabel));
                Notify();
            }
        }
    }

    private double _q;
    public double Q
    {
        get => _q;
        set
        {
            var v = Math.Clamp(Math.Round(value, 2), 0.1, 12.0);
            if (SetProperty(ref _q, v))
            {
                RaisePropertyChanged(nameof(QLabel));
                Notify();
            }
        }
    }

    public string FrequencyLabel => DspConstants.FormatFrequency(FrequencyHz);
    public string GainLabel => (GainDb > 0 ? "+" : "") + GainDb.ToString("0.0") + " dB";
    public string QLabel => Q.ToString("0.00");

    public FilterData ToFilter() => new()
    {
        Type = (AuroraFilterType)Math.Clamp(TypeIndex, 0, 6),
        Enabled = Enabled,
        FrequencyHz = FrequencyHz,
        GainDb = GainDb,
        Q = Q
    };

    private void Notify()
    {
        if (!_loading) _changed(this);
    }
}

public sealed class ParametricViewModel : PageViewModelBase
{
    private readonly AudioSession _session;
    private bool _suppress;
    private bool _suppressRefresh;
    private ParametricFilterItem? _selectedFilter;

    public ParametricViewModel(AudioSession session)
    {
        _session = session;
        _session.StateChanged += (_, _) => { if (!_suppressRefresh) OnUi(ReloadFromState); };
        _session.PresetStateChanged += (_, _) => { if (!_suppressRefresh) OnUi(ReloadFromState); };

        AddFilterCommand = new RelayCommand(AddFilter, () => Filters.Count < DspConstants.MaxFilters);
        RemoveFilterCommand = new RelayCommand(RemoveFilter, () => SelectedFilter != null);
        ClearFiltersCommand = new RelayCommand(ClearFilters, () => Filters.Count > 0);

        ReloadFromState();
    }

    public RelayCommand AddFilterCommand { get; }
    public RelayCommand RemoveFilterCommand { get; }
    public RelayCommand ClearFiltersCommand { get; }

    public ObservableCollection<ParametricFilterItem> Filters { get; } = new();
    public int MaxFilters => DspConstants.MaxFilters;
    public string ActiveCountText => $"{Filters.Count} / {DspConstants.MaxFilters} filter";

    public ParametricFilterItem? SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (!SetProperty(ref _selectedFilter, value)) return;
            RemoveFilterCommand.RaiseCanExecuteChanged();
            RaisePropertyChanged(nameof(HasSelection));
        }
    }

    public bool HasSelection => SelectedFilter != null;
    public bool IsEmpty => Filters.Count == 0;
    public bool ParametricEnabled
    {
        get => _session.Working.ParametricEnabled;
        set
        {
            if (value == _session.Working.ParametricEnabled) return;
            ApplyState(s => s.ParametricEnabled = value, reload: false);
        }
    }

    public double[] Curve { get; private set; } = new double[220];
    public double[] MarkerFrequencies => Filters.Where(f => f.Enabled).Select(f => f.FrequencyHz).ToArray();
    public int SampleRate => _session.SampleRate;

    public void AddFilter()
    {
        if (Filters.Count >= DspConstants.MaxFilters)
        {
            _session.Notify("Maksimum 16 filter parametrik.");
            return;
        }
        // Pick a sensible free centre frequency near 1 kHz for the new band.
        double[] seeds = { 1000, 250, 4000, 125, 8000, 500, 2000, 63, 6000, 16000, 3500, 160, 300, 700, 1400, 280 };
        double freq = seeds[Filters.Count % seeds.Length];
        var data = new FilterData { Type = AuroraFilterType.Peak, FrequencyHz = freq, GainDb = 0.0, Q = 1.0, Enabled = true };
        ApplyState(s =>
        {
            if (s.ParametricFilters.Count < DspConstants.MaxFilters) s.ParametricFilters.Add(data);
            s.ParametricEnabled = true;
        });
        if (Filters.Count > 0) SelectedFilter = Filters[^1];
    }

    public void RemoveFilter()
    {
        if (SelectedFilter == null) return;
        int index = Filters.IndexOf(SelectedFilter);
        if (index < 0) return;
        ApplyState(s =>
        {
            if (index < s.ParametricFilters.Count) s.ParametricFilters.RemoveAt(index);
        });
        if (Filters.Count > 0) SelectedFilter = Filters[Math.Min(index, Filters.Count - 1)];
        else SelectedFilter = null;
    }

    public void ClearFilters()
    {
        ApplyState(s =>
        {
            s.ParametricFilters.Clear();
            s.ParametricEnabled = true;
        });
        SelectedFilter = null;
    }

    private void OnFilterChanged(ParametricFilterItem item)
    {
        int index = Filters.IndexOf(item);
        if (index < 0) return;
        ApplyState(s =>
        {
            if (index < s.ParametricFilters.Count)
            {
                var wasEnabled = s.ParametricFilters[index].Enabled;
                var f = item.ToFilter();
                f.Enabled = item.Enabled;
                s.ParametricFilters[index] = f;
            }
            s.ParametricEnabled = true;
        }, reload: false);
    }

    private void ApplyState(Action<DspState> mutation, bool reload = true)
    {
        _suppressRefresh = true;
        _suppress = true;
        try
        {
            _session.Mutate(mutation);
        }
        finally
        {
            _suppress = false;
            _suppressRefresh = false;
        }
        if (reload || !ReferenceEquals(SelectedFilter, null) && !Filters.Contains(SelectedFilter))
        {
            ReloadFromState();
        }
        else
        {
            UpdateChart();
            RaiseCounts();
        }
    }

    public override void RefreshFromSession() => ReloadFromState();

    private void ReloadFromState()
    {
        if (_suppress || _session.Working == null) return;
        int selectedIndex = SelectedFilter != null ? Filters.IndexOf(SelectedFilter) : -1;
        _suppress = true;
        try
        {
            Filters.Clear();
            foreach (var f in _session.Working.ParametricFilters.Take(DspConstants.MaxFilters))
            {
                Filters.Add(new ParametricFilterItem(f, OnFilterChanged));
            }
            if (Filters.Count > 0)
            {
                if (selectedIndex >= 0) SelectedFilter = Filters[Math.Min(selectedIndex, Filters.Count - 1)];
                else if (SelectedFilter == null) SelectedFilter = Filters[0];
            }
            else
            {
                SelectedFilter = null;
            }
        }
        finally
        {
            _suppress = false;
        }
        RaiseCounts();
        RaisePropertyChanged(nameof(ParametricEnabled));
        AddFilterCommand.RaiseCanExecuteChanged();
        RemoveFilterCommand.RaiseCanExecuteChanged();
        ClearFiltersCommand.RaiseCanExecuteChanged();
        UpdateChart();
    }

    private void RaiseCounts()
    {
        RaisePropertyChanged(nameof(ActiveCountText));
        RaisePropertyChanged(nameof(IsEmpty));
        RaisePropertyChanged(nameof(HasSelection));
        AddFilterCommand.RaiseCanExecuteChanged();
        RemoveFilterCommand.RaiseCanExecuteChanged();
        ClearFiltersCommand.RaiseCanExecuteChanged();
    }

    private void UpdateChart()
    {
        Curve = DspResponse.ComputeParametricCurve(_session.Working, _session.SampleRate, 220);
        RaisePropertyChanged(nameof(Curve));
        RaisePropertyChanged(nameof(MarkerFrequencies));
        RaisePropertyChanged(nameof(SampleRate));
        RaisePropertyChanged(nameof(ParametricEnabled));
    }
}

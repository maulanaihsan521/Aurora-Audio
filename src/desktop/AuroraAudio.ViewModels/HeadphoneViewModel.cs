using System.Collections.ObjectModel;
using AuroraAudio.Core.Models;
using AuroraAudio.Core.Native;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class HeadphoneViewModel : PageViewModelBase
{
    private readonly AudioSession _session;
    private bool _suppress;

    public HeadphoneViewModel(AudioSession session)
    {
        _session = session;
        _session.StateChanged += (_, _) => OnUi(RefreshFromSession);
        _session.SettingsChanged += (_, _) => OnUi(RefreshFromSession);
        SelectProfileCommand = new RelayCommand(p =>
        {
            if (p is HeadphoneProfile hp) SelectedProfile = hp;
        });
        DisableCommand = new RelayCommand(() => IsEnabled = false, () => IsEnabled);
        RefreshFromSession();
    }

    public RelayCommand SelectProfileCommand { get; }
    public RelayCommand DisableCommand { get; }

    public IReadOnlyList<HeadphoneProfile> Profiles => HeadphoneProfiles.All;

    public HeadphoneProfile SelectedProfile
    {
        get => _session.CurrentHeadphoneProfile;
        set
        {
            if (value == null || _suppress) return;
            if (string.Equals(value.Id, _session.CurrentHeadphoneProfile.Id, StringComparison.OrdinalIgnoreCase)) return;
            _session.SetHeadphoneProfile(value.Id, IsEnabled);
            _session.Log.Info("Headphone", $"Profil koreksi dipilih: {value.Name} ({(IsEnabled ? "aktif" : "nonaktif")}).");
            RefreshFromSession();
        }
    }

    public bool IsEnabled
    {
        get => _session.Settings.HeadphoneEnabled;
        set
        {
            if (_suppress) return;
            if (value == _session.Settings.HeadphoneEnabled) return;
            _session.SetHeadphoneProfile(SelectedProfile.Id, value);
            _session.Log.Info("Headphone", $"Koreksi headphone {(value ? "diaktifkan" : "dinonaktifkan")}.");
            RefreshFromSession();
        }
    }

    public double[] Curve { get; private set; } = new double[200];
    public double PreampDb => SelectedProfile.PreampDb;
    public string PreampLabel => PreampDb <= -0.05 ? $"{PreampDb:0.0} dB" : "0 dB";
    public ObservableCollection<string> FilterSummary { get; } = new();

    public string StatusHeadline
    {
        get
        {
            if (!IsEnabled) return "Koreksi nonaktif";
            return SelectedProfile.Id == "flat" ? "Flat — tanpa koreksi" : "Koreksi diterapkan pada monitor DSP";
        }
    }

    public string StatusMessage
    {
        get
        {
            if (!IsEnabled) return "Aktifkan koreksi untuk menerapkan profil ini pada pemrosesan monitor.";
            if (SelectedProfile.Id == "flat") return "Profil Flat tidak mengubah respons frekuensi.";
            return "Profil ini memberikan respons frekuensi yang lebih seimbang.";
        }
    }

    public override void RefreshFromSession()
    {
        _suppress = true;
        try
        {
            Curve = DspResponse.ComputeHeadphoneCurve(SelectedProfile, IsEnabled, _session.SampleRate, 200);
            FilterSummary.Clear();
            if (SelectedProfile.Filters.Count == 0) FilterSummary.Add("Tidak ada filter — respons datar.");
            else
            {
                foreach (var f in SelectedProfile.Filters)
                {
                    var type = FilterData.TypeDisplayName(f.Type);
                    FilterSummary.Add(f.Type is AuroraFilterType.LowShelf or AuroraFilterType.HighShelf
                        ? $"{type} • {DspConstants.FormatFrequency(f.FrequencyHz)} • {f.GainDb:+0.0;-0.0;0.0} dB"
                        : $"{type} • {DspConstants.FormatFrequency(f.FrequencyHz)} • {f.GainDb:+0.0;-0.0;0.0} dB • Q {f.Q:0.00}");
                }
            }
        }
        finally
        {
            _suppress = false;
        }
        RaisePropertyChanged(nameof(SelectedProfile));
        RaisePropertyChanged(nameof(IsEnabled));
        RaisePropertyChanged(nameof(Curve));
        RaisePropertyChanged(nameof(PreampDb));
        RaisePropertyChanged(nameof(PreampLabel));
        RaisePropertyChanged(nameof(StatusHeadline));
        RaisePropertyChanged(nameof(StatusMessage));
        DisableCommand.RaiseCanExecuteChanged();
    }
}

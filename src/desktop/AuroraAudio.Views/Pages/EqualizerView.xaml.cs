using System.Windows.Controls;
using AuroraAudio.ViewModels;
using AuroraAudio.Views.Controls;

namespace AuroraAudio.Views.Pages;

public partial class EqualizerView : UserControl
{
    public EqualizerView()
    {
        InitializeComponent();
        Chart.BandChanged += (_, e) =>
        {
            if (DataContext is EqualizerViewModel vm) vm.SetBandGain(e.Index, e.Gain);
        };
        Chart.BandResetRequested += (_, e) =>
        {
            if (DataContext is EqualizerViewModel vm) vm.ResetBand(e.Index);
        };
    }
}

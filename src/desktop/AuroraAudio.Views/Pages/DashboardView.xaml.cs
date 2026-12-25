using System.Windows.Controls;
using System.Windows.Media;
using AuroraAudio.ViewModels;

namespace AuroraAudio.Views.Pages;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Hook();
        Loaded += (_, _) => Hook();
    }

    private DashboardViewModel? _vm;

    private void Hook()
    {
        if (_vm != null) _vm.PropertyChanged -= Vm_PropertyChanged;
        _vm = DataContext as DashboardViewModel;
        if (_vm != null) _vm.PropertyChanged += Vm_PropertyChanged;
        UpdatePill();
    }

    private void Vm_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DashboardViewModel.EngineRunning) or nameof(DashboardViewModel.EngineError) or nameof(DashboardViewModel.PillText))
            UpdatePill();
    }

    private void UpdatePill()
    {
        if (_vm == null) return;
        string key = _vm.EngineRunning ? "Success" : _vm.EngineError ? "Danger" : "Warning";
        if (TryFindResource(key + "SoftBrush") is Brush soft) PillBorder.Background = soft;
        if (TryFindResource(key + "Brush") is Brush strong)
        {
            PillDot.Fill = strong;
            PillTextBlock.Foreground = strong;
        }
        PillTextBlock.Text = _vm.PillText;
    }
}

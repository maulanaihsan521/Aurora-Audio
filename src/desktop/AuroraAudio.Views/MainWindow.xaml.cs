using System.Windows;
using AuroraAudio.ViewModels;

namespace AuroraAudio.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _vm;

    /// <summary>Set to false by screenshot automation so the window can be rendered at reference dimensions.</summary>
    public static bool ClampToWorkArea { get; set; } = true;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        if (ClampToWorkArea) FitToWorkArea();
    }

    public ShellView Shell => ShellHost;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Re-apply on Loaded as well: DPI/monitor metrics can settle after the constructor.
        if (ClampToWorkArea) FitToWorkArea();
    }

    /// <summary>
    /// Keeps the initial window fully inside the primary work area. On displays smaller than the
    /// reference 1672x941 (or at 125% scaling) shrinking the window is not enough: CenterScreen
    /// positioned it for the old size, leaving the custom title bar and sidebar off-screen.
    /// </summary>
    public void FitToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        if (area.Width <= 0 || area.Height <= 0) return;
        double w = Math.Min(Width, Math.Max(MinWidth, area.Width - 16));
        double h = Math.Min(Height, Math.Max(MinHeight, area.Height - 16));
        Width = w;
        Height = h;
        if (WindowState == WindowState.Normal)
        {
            Left = area.Left + Math.Max(0, (area.Width - w) / 2);
            Top = area.Top + Math.Max(0, (area.Height - h) / 2);
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm != null) _vm.ThemeChangeRequested -= Vm_ThemeChangeRequested;
        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.ThemeChangeRequested += Vm_ThemeChangeRequested;
            ThemeManager.ApplyTheme(_vm.IsDarkMode);
        }
    }

    private void Vm_ThemeChangeRequested(object? sender, bool dark) => ThemeManager.ApplyTheme(dark);
}

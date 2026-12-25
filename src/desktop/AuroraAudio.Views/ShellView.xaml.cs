using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AuroraAudio.Views;

/// <summary>
/// Full application shell (sidebar, header, page host, status bar, toast). Hosted by
/// <see cref="MainWindow"/> at runtime and by the screenshot renderer off-screen at
/// reference dimensions (1672x941) for pixel-accurate verification.
/// </summary>
public partial class ShellView : UserControl
{
    private Window? _host;

    public ShellView()
    {
        InitializeComponent();
        _shellShadow = Shell.Effect;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _host = Window.GetWindow(this);
        if (_host != null)
        {
            _host.StateChanged -= Host_StateChanged;
            _host.StateChanged += Host_StateChanged;
            ApplyChromeState(_host.WindowState == WindowState.Maximized);
        }
        else
        {
            ApplyChromeState(false);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_host != null) _host.StateChanged -= Host_StateChanged;
        _host = null;
    }

    private void Host_StateChanged(object? sender, EventArgs e)
    {
        if (_host != null) ApplyChromeState(_host.WindowState == WindowState.Maximized);
    }

    /// <summary>Applies maximized visuals; public so the screenshot renderer can preview it.</summary>
    public void ApplyChromeState(bool maximized)
    {
        MaxIcon.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
        RestoreIcon.Visibility = maximized ? Visibility.Visible : Visibility.Collapsed;
        Shell.Margin = maximized ? new Thickness(7) : new Thickness(16);
        Shell.CornerRadius = maximized ? new CornerRadius(0) : new CornerRadius(26);
        Shell.Effect = maximized ? null : _shellShadow;
    }

    private System.Windows.Media.Effects.Effect? _shellShadow;

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        var win = _host ?? Window.GetWindow(this);
        if (win == null) return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize(win);
            e.Handled = true;
            return;
        }
        try
        {
            if (win.WindowState == WindowState.Maximized) return;
            win.DragMove();
        }
        catch (InvalidOperationException) { /* mouse released before drag started */ }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        var win = _host ?? Window.GetWindow(this);
        if (win != null) win.WindowState = WindowState.Minimized;
    }

    private void MaximizeRestore_Click(object sender, RoutedEventArgs e)
    {
        var win = _host ?? Window.GetWindow(this);
        if (win != null) ToggleMaximize(win);
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        var win = _host ?? Window.GetWindow(this);
        win?.Close();
    }

    private static void ToggleMaximize(Window win)
        => win.WindowState = win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}

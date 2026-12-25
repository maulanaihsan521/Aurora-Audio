using System.Windows;
using System.Windows.Controls;

namespace AuroraAudio.Views.Pages;

public partial class PresetsView : UserControl
{
    private const double SearchMaxWidth = 318;
    private const double SearchMinWidth = 140;

    public PresetsView()
    {
        InitializeComponent();
    }

    /// <summary>Keeps the search box at its reference width on wide windows and lets it shrink on narrow ones so the action buttons never overlap it.</summary>
    private void SearchSlot_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double width = Math.Clamp(e.NewSize.Width, SearchMinWidth, SearchMaxWidth);
        if (double.IsNaN(SearchBox.Width) || Math.Abs(SearchBox.Width - width) > 0.5)
            SearchBox.Width = width;
    }
}

using System.Windows;
using System.Windows.Media;

namespace AuroraAudio.Views.Controls;

/// <summary>Embedded Inter typefaces (packaged as resources in AuroraAudio.Views).</summary>
public static class UiFonts
{
    public static readonly FontFamily Inter = new("pack://application:,,,/AuroraAudio.Views;component/Assets/Fonts/#Inter");
    public static readonly Typeface Regular = new(Inter, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    public static readonly Typeface Medium = new(Inter, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
    public static readonly Typeface SemiBold = new(Inter, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    public static readonly Typeface Bold = new(Inter, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
}

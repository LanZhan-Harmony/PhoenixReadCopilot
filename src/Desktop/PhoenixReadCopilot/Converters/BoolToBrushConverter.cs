using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    public static Brush? BoolToBrush(bool value) =>
        value
            ? Application.Current.Resources["TextOnAccentFillColorPrimaryBrush"] as Brush
            : Application.Current.Resources["TextFillColorPrimaryBrush"] as Brush;

    public static Brush? BoolToAccentBorderBrush(bool value) =>
        value
            ? Application.Current.Resources["AccentFillColorDefaultBrush"] as Brush
            : new SolidColorBrush(Colors.Transparent);
}

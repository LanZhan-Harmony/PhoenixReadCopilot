using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    public static Brush? UserProfileFollowContentBrush(bool isFollowed) =>
        isFollowed
            ? Application.Current.Resources["TextOnAccentFillColorPrimaryBrush"] as Brush
            : Application.Current.Resources["TextFillColorPrimaryBrush"] as Brush;
}

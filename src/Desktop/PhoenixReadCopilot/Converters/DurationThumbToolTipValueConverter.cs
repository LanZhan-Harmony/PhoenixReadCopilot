using Microsoft.UI.Xaml.Data;
using PhoenixReadCopilot.Helpers;

namespace PhoenixReadCopilot.Converters;

/// <summary>
/// 进度条滑块提示值转换器，将秒数格式化为时长文本.
/// </summary>
internal sealed partial class DurationThumbToolTipValueConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is double seconds
            ? FormatHelper.FormatDuration(
                TimeSpan.FromSeconds(System.Convert.ToInt32(Math.Max(0, seconds)))
            )
            : string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

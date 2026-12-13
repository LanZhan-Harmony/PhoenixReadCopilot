using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.Controls.Calendar;

/// <summary>
/// 上新日历卡片数据模板字典.
/// </summary>
internal sealed partial class CalendarDramaItemTemplate : ResourceDictionary
{
    private readonly ConditionalWeakTable<Button, FlyoutBase> _contextFlyouts = [];

    public CalendarDramaItemTemplate()
    {
        InitializeComponent();
    }

    private void OnItemDataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (sender is not Button button)
        {
            return;
        }

        if (!_contextFlyouts.TryGetValue(button, out FlyoutBase? flyout))
        {
            if (button.ContextFlyout is null)
            {
                return;
            }

            flyout = button.ContextFlyout;
            _contextFlyouts.Add(button, flyout);
        }

        button.ContextFlyout = args.NewValue is DailyReleaseItemViewModel { IsOnline: true }
            ? flyout
            : null;
    }
}

using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.Controls.User;

/// <summary>
/// 他人空间作品预约卡片数据模板字典（模仿上新日历待播卡片风格，保留预约状态交互）.
/// </summary>
internal sealed partial class UserReservationDramaItemTemplate : ResourceDictionary
{
    private readonly ConditionalWeakTable<Button, FlyoutBase> _contextFlyouts = [];

    public UserReservationDramaItemTemplate()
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

        button.ContextFlyout =
            args.NewValue is DailyReleaseItemViewModel item && (item.IsOnline || item.CanManage)
                ? flyout
                : null;
    }

    private void OnContextFlyoutOpening(object? sender, object e)
    {
        if (
            sender is not MenuFlyout flyout
            || flyout.Target is not FrameworkElement { DataContext: DailyReleaseItemViewModel item }
        )
        {
            return;
        }

        bool beforeSeparator = true;
        foreach (MenuFlyoutItemBase menuItem in flyout.Items)
        {
            if (menuItem is MenuFlyoutSeparator separator)
            {
                separator.Visibility =
                    item.IsOnline && item.CanManage ? Visibility.Visible : Visibility.Collapsed;
                beforeSeparator = false;
                continue;
            }

            if (beforeSeparator && menuItem is MenuFlyoutItem flyoutItem)
            {
                bool isVisible =
                    item.IsOnline
                    && (flyoutItem.Command != item.AddToViewLaterCommand || item.CanAddToViewLater);
                flyoutItem.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }
}

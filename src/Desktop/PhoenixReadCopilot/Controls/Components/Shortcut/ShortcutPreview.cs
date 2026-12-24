using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Controls.Components;

[TemplatePart(Name = KeysItemsControlPartName, Type = typeof(ItemsControl))]
public partial class ShortcutPreview : BaseShortcut
{
    private const string KeysItemsControlPartName = "KeysItemsControl";

    private ItemsControl? _keysItemsControl;

    public ShortcutPreview()
    {
        DefaultStyleKey = typeof(ShortcutPreview);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _keysItemsControl = GetTemplateChild(KeysItemsControlPartName) as ItemsControl;
        ScheduleUpdateKeyVisualErrors();
    }

    protected override void OnBasePropertyChanged(
        DependencyProperty property,
        object oldValue,
        object newValue
    )
    {
        base.OnBasePropertyChanged(property, oldValue, newValue);

        if (property == IsErrorProperty || property == KeysProperty)
        {
            ScheduleUpdateKeyVisualErrors();
        }
    }

    private void ScheduleUpdateKeyVisualErrors()
    {
        if (_keysItemsControl is null)
        {
            return;
        }

        UpdateKeyVisualErrors();
        DispatcherQueue?.TryEnqueue(UpdateKeyVisualErrors);
    }

    private void UpdateKeyVisualErrors()
    {
        if (_keysItemsControl is null)
        {
            return;
        }

        int count = _keysItemsControl.Items.Count;
        for (int i = 0; i < count; i++)
        {
            DependencyObject container = _keysItemsControl.ContainerFromIndex(i);
            if (FindKeyVisual(container) is KeyVisual keyVisual)
            {
                keyVisual.IsError = IsError;
            }
        }
    }

    private static KeyVisual? FindKeyVisual(DependencyObject? root)
    {
        if (root is null)
        {
            return null;
        }

        if (root is KeyVisual keyVisual)
        {
            return keyVisual;
        }

        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < childCount; i++)
        {
            if (FindKeyVisual(VisualTreeHelper.GetChild(root, i)) is KeyVisual found)
            {
                return found;
            }
        }

        return null;
    }
}

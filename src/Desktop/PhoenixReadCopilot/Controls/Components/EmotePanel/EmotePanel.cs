using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using PhoenixReadCopilot.Helpers;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 表情面板.
/// </summary>
[TemplatePart(Name = EmoteRepeaterPartName, Type = typeof(ItemsRepeater))]
internal sealed partial class EmotePanel : Control
{
    private const string EmoteRepeaterPartName = "PART_EmoteRepeater";

    private ItemsRepeater? _emoteRepeater;

    /// <summary>
    /// 表情被选中.
    /// </summary>
    public event EventHandler<string>? ItemClick;

    public EmotePanel()
    {
        DefaultStyleKey = typeof(EmotePanel);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (_emoteRepeater is not null)
        {
            _emoteRepeater.ElementPrepared -= OnElementPrepared;
            _emoteRepeater.ElementClearing -= OnElementClearing;
        }

        _emoteRepeater = GetTemplateChild(EmoteRepeaterPartName) as ItemsRepeater;
        if (_emoteRepeater is not null)
        {
            _emoteRepeater.ElementPrepared += OnElementPrepared;
            _emoteRepeater.ElementClearing += OnElementClearing;
            _emoteRepeater.ItemsSource = EmojiHelper.AllEmojis;
        }
    }

    private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (
            args is { Element: Button button, Index: >= 0 }
            && args.Index < EmojiHelper.AllEmojis.Count
        )
        {
            EmojiItem emoji = EmojiHelper.AllEmojis[args.Index];
            button.Tag = emoji;
            ToolTipService.SetToolTip(button, emoji.Name);
            AutomationProperties.SetName(button, emoji.Name);
            button.Click -= OnEmoteButtonClick;
            button.Click += OnEmoteButtonClick;

            if (button.Content is Image image)
            {
                image.Source = new BitmapImage(emoji.Uri)
                {
                    DecodePixelWidth = 28,
                    DecodePixelType = DecodePixelType.Logical,
                };
            }
        }
    }

    private void OnElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is Button button)
        {
            button.Click -= OnEmoteButtonClick;
            button.Tag = null;
        }
    }

    private void OnEmoteButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: EmojiItem emoji })
        {
            ItemClick?.Invoke(this, emoji.Key);
        }
    }
}

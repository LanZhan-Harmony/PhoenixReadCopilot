using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using PhoenixReadCopilot.Core.Models.Appearance;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 表情富文本.
/// </summary>
internal sealed partial class EmoteTextBlock : UserControl
{
    private bool _isExpanded;

    /// <summary>
    /// 最大行数.
    /// </summary>
    public int MaxLines
    {
        get => (int)GetValue(MaxLinesProperty);
        set => SetValue(MaxLinesProperty, value);
    }

    public static readonly DependencyProperty MaxLinesProperty = DependencyProperty.Register(
        nameof(MaxLines),
        typeof(int),
        typeof(EmoteTextBlock),
        new PropertyMetadata(4, OnMaxLinesChanged)
    );

    /// <summary>
    /// 输入的文本.
    /// </summary>
    public EmoteText Text
    {
        get => (EmoteText)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(EmoteText),
        typeof(EmoteTextBlock),
        new PropertyMetadata(null, new PropertyChangedCallback(OnTextChanged))
    );

    public EmoteTextBlock()
    {
        InitializeComponent();
        UpdateExpandedState();
    }

    private static void OnMaxLinesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is EmoteTextBlock instance && !instance._isExpanded)
        {
            instance.UpdateExpandedState();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Text is not null && (RichBlock?.Blocks.Count == 0))
        {
            InitializeContent();
        }
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is EmoteTextBlock instance)
        {
            instance._isExpanded = false;
            instance.UpdateExpandedState();
            instance.InitializeContent();
        }
    }

    private void InitializeContent()
    {
        if (RichBlock is not null)
        {
            RichBlock.Blocks.Clear();
            Paragraph? para = null;
            if (Text is not null)
            {
                para = ParseText();
            }

            if (para is not null)
            {
                RichBlock.Visibility = Visibility.Visible;
                RichBlock.Blocks.Add(para);
            }
            else
            {
                RichBlock.Visibility = Visibility.Collapsed;
            }

            CheckTextTrim();
        }

        if (Text?.Pictures?.Count > 0)
        {
            ItemsRepeater? gallery = FindName("Gallery") as ItemsRepeater;
            if (gallery is not null)
            {
                gallery.ItemsSource = Text.Pictures;
                gallery.Visibility = Visibility.Visible;
            }
        }
        else if (Gallery is not null)
        {
            Gallery.ItemsSource = null;
            Gallery.Visibility = Visibility.Collapsed;
        }
    }

    private void OnTextTrimChanged(RichTextBlock sender, IsTextTrimmedChangedEventArgs args) =>
        CheckTextTrim();

    private Paragraph? ParseText()
    {
        if (string.IsNullOrEmpty(Text?.Text))
        {
            return null;
        }

        string text = Text.Text;
        Dictionary<string, AppImage>? emotes = Text.Emotes;
        Paragraph para = new();

        Regex emojiRegex = EmojiRegex();
        string[] splitContents = [.. emojiRegex.Split(text).Where(p => p.Length > 0)];
        foreach (string content in splitContents)
        {
            if (emojiRegex.IsMatch(content))
            {
                if (
                    EmojiHelper.TryGetEmoji(content, out EmojiItem? localEmoji)
                    && localEmoji?.Uri is not null
                )
                {
                    InlineUIContainer inlineCon = new();
                    Image img = new()
                    {
                        Width = 20,
                        Height = 20,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(2, 0, 2, -4),
                    };
                    BitmapImage bitmap = new(localEmoji.Uri) { DecodePixelWidth = 40 };
                    img.Source = bitmap;
                    inlineCon.Child = img;
                    para.Inlines.Add(inlineCon);
                }
                else if (
                    emotes is not null
                    && emotes.TryGetValue(content, out AppImage? emoji)
                    && emoji?.Uri is not null
                )
                {
                    InlineUIContainer inlineCon = new();
                    Image img = new()
                    {
                        Width = 20,
                        Height = 20,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(2, 0, 2, -4),
                    };
                    BitmapImage bitmap = new(emoji.Uri) { DecodePixelWidth = 40 };
                    img.Source = bitmap;
                    inlineCon.Child = img;
                    para.Inlines.Add(inlineCon);
                }
                else
                {
                    para.Inlines.Add(new Run { Text = content });
                }
            }
            else
            {
                para.Inlines.Add(new Run { Text = content });
            }
        }

        return para;
    }

    private void CheckTextTrim()
    {
        if (_isExpanded)
        {
            OverflowButton.Visibility = Visibility.Visible;
            return;
        }

        OverflowButton.Visibility = RichBlock.IsTextTrimmed
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void UpdateExpandedState()
    {
        if (RichBlock is not null)
        {
            RichBlock.MaxLines = _isExpanded ? 0 : MaxLines;
        }

        if (OverflowButton is not null)
        {
            OverflowButton.Content = _isExpanded
                ? Strings.Resources.Collapse
                : Strings.Resources.ExpandFullText;
        }
    }

    private void OnImageTapped(object sender, TappedRoutedEventArgs e)
    {
        AppImage? image = (sender as Image)?.DataContext as AppImage;
        if (image is not null && Text?.Pictures is not null)
        {
            new GalleryWindow(image, [.. Text.Pictures]).Activate();
        }
    }

    private void OnOverflowButtonClick(object sender, RoutedEventArgs e)
    {
        _isExpanded = !_isExpanded;
        UpdateExpandedState();
        CheckTextTrim();
    }

    [GeneratedRegex(@"(\[.*?\])")]
    private static partial Regex EmojiRegex();
}

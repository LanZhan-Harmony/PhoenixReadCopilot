using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using PhoenixReadCopilot.Converters;
using PhoenixReadCopilot.ViewModels.Items;
using FluentSymbolIcon = FluentIcons.WinUI.SymbolIcon;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 评论点赞按钮.
/// </summary>
[TemplatePart(Name = LikeButtonPartName, Type = typeof(ToggleButton))]
[TemplatePart(Name = IconPartName, Type = typeof(FluentSymbolIcon))]
[TemplatePart(Name = CountTextPartName, Type = typeof(TextBlock))]
internal sealed partial class CommentLikeButton : Control
{
    private const string LikeButtonPartName = "PART_LikeButton";
    private const string IconPartName = "PART_Icon";
    private const string CountTextPartName = "PART_CountText";

    private ToggleButton? _likeButton;
    private FluentSymbolIcon? _icon;
    private TextBlock? _countText;
    private CommentItemViewModel? _subscribedViewModel;

    public CommentItemViewModel? ViewModel
    {
        get => (CommentItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(CommentItemViewModel),
        typeof(CommentLikeButton),
        new PropertyMetadata(null, OnViewModelChanged)
    );

    public CommentLikeButton()
    {
        DefaultStyleKey = typeof(CommentLikeButton);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _likeButton = GetTemplateChild(LikeButtonPartName) as ToggleButton;
        _icon = GetTemplateChild(IconPartName) as FluentSymbolIcon;
        _countText = GetTemplateChild(CountTextPartName) as TextBlock;
        UpdateContent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SubscribeViewModel(ViewModel);
        UpdateContent();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        UnsubscribeViewModel();
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CommentLikeButton control)
        {
            control.SubscribeViewModel(e.NewValue as CommentItemViewModel);
            control.UpdateContent();
        }
    }

    private void SubscribeViewModel(CommentItemViewModel? vm)
    {
        if (ReferenceEquals(_subscribedViewModel, vm))
        {
            return;
        }

        UnsubscribeViewModel();
        if (vm is not null && IsLoaded)
        {
            vm.PropertyChanged += OnViewModelPropertyChanged;
            _subscribedViewModel = vm;
        }
    }

    private void UnsubscribeViewModel()
    {
        _subscribedViewModel?.PropertyChanged -= OnViewModelPropertyChanged;
        _subscribedViewModel = null;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (
            string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName
                is nameof(CommentItemViewModel.IsLiked)
                    or nameof(CommentItemViewModel.LikeCount)
                    or nameof(CommentItemViewModel.ToggleLikeCommand)
        )
        {
            UpdateContent();
        }
    }

    private void UpdateContent()
    {
        bool isLiked = ViewModel?.IsLiked ?? false;
        long likeCount = ViewModel?.LikeCount ?? 0;

        if (_likeButton is not null)
        {
            _likeButton.Command = ViewModel?.ToggleLikeCommand;
            _likeButton.IsChecked = isLiked;
        }

        _icon?.IconVariant = Converter.BoolToIconVariant(isLiked);
        _countText?.Text = Converter.LongCountToText(likeCount);
    }
}

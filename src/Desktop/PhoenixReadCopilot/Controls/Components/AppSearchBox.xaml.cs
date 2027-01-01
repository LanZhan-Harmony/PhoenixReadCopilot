using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 应用搜索框.
/// </summary>
internal sealed partial class AppSearchBox : UserControl
{
    public SearchBoxViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<SearchBoxViewModel>();

    public AppSearchBox()
    {
        InitializeComponent();
    }

    private void OnKeywordChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            _ = ViewModel.ReloadSuggestionsAsync();
        }
    }

    private void OnBoxGettingFocus(UIElement sender, GettingFocusEventArgs args)
    {
        if (!Box.IsSuggestionListOpen)
        {
            _ = ViewModel.ReloadSuggestionsAsync();
        }
    }

    private void OnQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (args.ChosenSuggestion is SearchSuggestionItemViewModel item)
        {
            ViewModel.Search(item);
        }
        else if (!string.IsNullOrEmpty(args.QueryText))
        {
            ViewModel.Search(args.QueryText);
        }

        ViewModel.TryCancelSuggest();
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, ViewModel.Suggestion.Clear);
    }
}

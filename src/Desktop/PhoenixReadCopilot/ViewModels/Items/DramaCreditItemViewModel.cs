using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Strings;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 制作人员项视图模型.
/// </summary>
internal sealed partial class DramaCreditItemViewModel : ViewModelBase
{
    private readonly INotificationService _notificationService;
    private readonly ILogger<DramaCreditItemViewModel> _logger;

    /// <summary>
    /// 制作人员数据实体.
    /// </summary>
    public DramaCredit Data { get; }

    public DramaCreditItemViewModel(
        DramaCredit credit,
        INotificationService? notificationService = null,
        ILogger<DramaCreditItemViewModel>? logger = null
    )
    {
        Data = credit;
        _notificationService = notificationService ?? ItemServices.Notification;
        _logger = logger
            ?? CommunityToolkit.Mvvm.DependencyInjection.Ioc.Default.GetRequiredService<
                ILogger<DramaCreditItemViewModel>
            >();

        User = credit.User;
        Name = credit.User?.Name ?? string.Empty;

        if (
            !string.IsNullOrEmpty(credit.User?.AvatarUrl)
            && Uri.TryCreate(credit.User.AvatarUrl, UriKind.Absolute, out Uri? avatarUri)
        )
        {
            AvatarUri = avatarUri;
        }

        if (credit.Roles is { Count: > 0 })
        {
            List<string> roleTexts = [with(credit.Roles.Count)];
            foreach (DramaCreditRole role in credit.Roles)
            {
                if (!string.IsNullOrWhiteSpace(role.Label))
                {
                    roleTexts.Add(role.Label);
                }
            }

            RoleText = string.Join(" / ", roleTexts);
        }

        if (string.IsNullOrWhiteSpace(RoleText))
        {
            RoleText = Resources.CastRoleActed;
        }

        IsFollowing =
            User is not null
            && !string.IsNullOrEmpty(User.Id)
            && ItemServices.Follow.IsFollowing(User.Id);
    }

    public User? User { get; }

    public string Name { get; }

    public Uri? AvatarUri { get; }

    public string RoleText { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowButtonText))]
    public partial bool IsFollowing { get; set; }

    public string FollowButtonText => IsFollowing ? Resources.Following : Resources.Follow;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [RelayCommand]
    public void ShowUserSpace()
    {
        if (Data is not null)
        {
            ItemServices.Navigation.NavigateToOver(typeof(UserSpacePage), Data);
        }
        else if (User is not null && !string.IsNullOrEmpty(User.Id))
        {
            ItemServices.Navigation.NavigateToOver(typeof(UserSpacePage), User.Id);
        }
    }

    [RelayCommand]
    private async Task ToggleFollowAsync()
    {
        if (User is null || string.IsNullOrEmpty(User.Id))
        {
            return;
        }

        IsLoading = true;
        try
        {
            bool next = !IsFollowing;
            PhoenixOperationResult res = await ItemServices.Follow.SetFollowAsync(
                User.Id,
                next,
                User
            );
            if (res.Succeeded)
            {
                IsFollowing = next;
                _notificationService.ShowInAppNotification(
                    next ? Resources.FollowSucceed : Resources.Unfollowed,
                    NotificationType.Success
                );
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    res.Message ?? Resources.OperationFailed,
                    NotificationType.Error
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"关注用户操作异常.");
            _notificationService.ShowInAppNotification(
                Resources.FollowFailed,
                NotificationType.Error
            );
        }
        finally
        {
            IsLoading = false;
        }
    }
}

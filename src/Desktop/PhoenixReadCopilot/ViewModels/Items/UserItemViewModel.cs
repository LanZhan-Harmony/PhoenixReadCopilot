using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.Core.Models.User;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Strings;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 用户项视图模型.
/// </summary>
internal sealed partial class UserItemViewModel : UserSpaceManageableItemViewModel
{
    private static readonly ILogger<UserItemViewModel> _logger = Ioc.Default.GetRequiredService<
        ILogger<UserItemViewModel>
    >();

    /// <summary>
    /// 用户数据实体.
    /// </summary>
    public UserCard Data { get; }

    [ObservableProperty]
    public partial bool IsFollowing { get; set; }

    /// <summary>
    /// 用户名.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// 用户描述.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// 用户头像.
    /// </summary>
    public Uri? AvatarUri { get; init; }

    /// <summary>
    /// 用户 Id.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// 红果用户数据.
    /// </summary>
    public PhoenixReadApi.User? UserData { get; }

    public UserItemViewModel(UserCard data)
    {
        Data = data;
        Id = data.Profile.User.Id;
        Name = data.Profile.User.Name;
        AvatarUri = data.Profile.User.AvatarUri;
        Description = string.IsNullOrEmpty(data.Profile.Description)
            ? Resources.NoSelfIntroduce
            : data.Profile.Description;
        IsFollowing = ItemServices.Follow.IsFollowing(Id);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="UserItemViewModel"/> class from <see cref="PhoenixReadApi.User"/>.
    /// </summary>
    public UserItemViewModel(PhoenixReadApi.User user)
    {
        Data = CreateUserCard(user);
        UserData = user;
        Id = user.Id;
        Name = user.Name;
        if (
            !string.IsNullOrEmpty(user.AvatarUrl)
            && Uri.TryCreate(user.AvatarUrl, UriKind.Absolute, out Uri? uri)
        )
        {
            AvatarUri = uri;
        }
        Description = string.IsNullOrEmpty(user.Description)
            ? Resources.NoSelfIntroduce
            : user.Description;
        IsFollowing = ItemServices.Follow.IsFollowing(Id);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="UserItemViewModel"/> class from <see cref="UserRelationItem"/>.
    /// </summary>
    public UserItemViewModel(UserRelationItem item)
        : this(item.User)
    {
        IsFollowing = item.IsFollowing || ItemServices.Follow.IsFollowing(Id);
    }

    private static UserCard CreateUserCard(PhoenixReadApi.User user)
    {
        Uri? avatar = Uri.TryCreate(user.AvatarUrl, UriKind.Absolute, out Uri? uri) ? uri : null;

        return new UserCard
        {
            Profile = new UserDetailProfile
            {
                User = new PhoenixReadCopilot.Core.Models.User.User
                {
                    Id = user.Id,
                    Name = user.Name,
                    AvatarUri = avatar,
                },
                Description = user.Description,
            },
            Community = new UserCommunity(),
        };
    }

    [RelayCommand]
    private void ShowUserSpace()
    {
        if (TryToggleSelection())
        {
            return;
        }

        ItemServices.Navigation.NavigateToOver(typeof(UserSpacePage), Id);
    }

    [RelayCommand]
    private void Pin()
    {
        string coverUri = AvatarUri?.ToString() ?? string.Empty;
        PinItem pinItem = new(Id, Name, coverUri, PinType.User);
        ItemServices.Pinner.AddItem(pinItem);
    }

    [RelayCommand]
    private async Task ToggleFollowAsync()
    {
        try
        {
            bool next = !IsFollowing;
            PhoenixOperationResult res = await ItemServices.Follow.SetFollowAsync(
                Id,
                next,
                UserData
            );
            if (res.Succeeded)
            {
                IsFollowing = next;
                ItemServices.Notification.ShowInAppNotification(
                    IsFollowing ? Resources.Following : Resources.Unfollowed,
                    NotificationType.Success
                );
            }
            else
            {
                ItemServices.Notification.ShowInAppNotification(
                    res.Message ?? Resources.FailedToFollowUser,
                    NotificationType.Error
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"修改关注状态失败");
            ItemServices.Notification.ShowInAppNotification(
                Resources.FailedToFollowUser,
                NotificationType.Error
            );
        }
    }
}

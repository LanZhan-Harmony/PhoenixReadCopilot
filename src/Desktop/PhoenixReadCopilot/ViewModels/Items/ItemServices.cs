using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Core;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 为大量复用的 ItemViewModel 提供静态统一服务访问.
/// </summary>
internal static class ItemServices
{
    public static readonly INavigationService Navigation =
        Ioc.Default.GetRequiredService<INavigationService>();

    public static readonly INotificationService Notification =
        Ioc.Default.GetRequiredService<INotificationService>();

    public static readonly PinnerViewModel Pinner =
        Ioc.Default.GetRequiredService<PinnerViewModel>();

    public static readonly AppSettings Settings = Ioc
        .Default.GetRequiredService<ISettingsService>()
        .Settings;

    public static readonly IViewLaterService ViewLater =
        Ioc.Default.GetRequiredService<IViewLaterService>();

    public static readonly IReservationService Reservation =
        Ioc.Default.GetRequiredService<IReservationService>();

    public static readonly IFavoriteService Favorite =
        Ioc.Default.GetRequiredService<IFavoriteService>();

    public static readonly IFollowService Follow = Ioc.Default.GetRequiredService<IFollowService>();

    public static readonly ICommentService Comment =
        Ioc.Default.GetRequiredService<ICommentService>();

    public static readonly IContentService Content =
        Ioc.Default.GetRequiredService<IContentService>();

    public static readonly AccountViewModel Account =
        Ioc.Default.GetRequiredService<AccountViewModel>();

    public static async Task AddToViewLaterAsync<T>(T item, ViewLaterType type, ILogger logger)
        where T : notnull
    {
        try
        {
            bool added = await ViewLater.AddItemAsync(item, type);
            Notification.ShowInAppNotification(
                added ? Resources.AddViewLaterSucceed : Resources.AlreadyInViewLater,
                added ? NotificationType.Success : NotificationType.Warning
            );
        }
        catch (Exception ex)
        {
            logger.ZLogError(ex, $"添加稍后再看失败 (Type={type})");
            Notification.ShowInAppNotification(
                Resources.AddViewLaterFailed,
                NotificationType.Error
            );
        }
    }

    public static void PinItem(string id, string title, Uri? coverUri, PinType type)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        Pinner.AddItem(new PinItem(id, title, coverUri?.AbsoluteUri ?? string.Empty, type));
    }
}

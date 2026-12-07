using CommunityToolkit.Mvvm.DependencyInjection;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Core;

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

    public static readonly IDramaService Drama = Ioc.Default.GetRequiredService<IDramaService>();

    public static AccountViewModel Account = Ioc.Default.GetRequiredService<AccountViewModel>();
}

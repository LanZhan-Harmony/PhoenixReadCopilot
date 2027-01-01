using System.Net;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using PhoenixReadCopilot.Activation;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Services;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Core;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Helpers;

internal static class ServiceHelper
{
    /// <summary>
    /// 配置依赖注入容器服务.
    /// </summary>
    public static void ConfigureServices()
    {
        IServiceCollection services = new ServiceCollection()
            // 0. 生命周期与激活服务
            .AddTransient<IActivationHandler, NotificationActivationHandler>()
            .AddTransient<IActivationHandler, DefaultActivationHandler>()
            .AddSingleton<IActivationService, ActivationService>()
            .AddSingleton<IAppLifecycleService, AppLifecycleService>()
            .AddSingleton<IWindowService, WindowService>()
            .AddTransient<ISmtcService, SmtcService>()
            .AddSingleton<IGlobalKeyboardHookService, GlobalKeyboardHookService>()
            .AddSingleton<IBossKeyService, BossKeyService>()
            .AddSingleton<IThemeSelectorService, ThemeSelectorService>()
            .AddSingleton<IMaterialSelectorService, MaterialSelectorService>()
            .AddSingleton<IAudiobookPlaybackService, AudiobookPlaybackService>()
            .AddSingleton<IImageCacheService, ImageCacheService>()
            // 1. 通用工具
            .AddSingleton<IPathService, PathService>()
            .AddSingleton<ILocalizationService, LocalizationService>()
            .AddSingleton(DispatcherQueue.GetForCurrentThread())
            .AddSingleton<INotificationService, NotificationService>()
            .AddTransient<IDialogService, DialogService>()
            .AddSingleton<IPageService, PageService>()
            .AddSingleton<NavigationService>()
            .AddSingleton<INavigationService>(sp => sp.GetRequiredService<NavigationService>())
            .AddSingleton<INavigationViewService, NavigationViewService>()
            .AddSingleton<AppUpdateService>()
            // 2. ViewModels
            // Core
            .AddTransient<DanmakuViewModel>()
            .AddTransient<DramaReviewSectionDetailViewModel>()
            .AddTransient<MpvPlayerViewModel>()
            .AddSingleton<RootLayoutViewModel>()
            .AddSingleton<PinnerViewModel>()
            .AddTransient<SubtitleViewModel>()
            .AddSingleton<AccountViewModel>()
            .AddSingleton<SearchBoxViewModel>()
            // View
            .AddTransient<HomePageViewModel>()
            .AddTransient<CalendarPageViewModel>()
            .AddTransient<FilterPageViewModel>()
            .AddTransient<CommunityPageViewModel>()
            .AddTransient<NovelDiscoverPageViewModel>()
            .AddTransient<ComicDiscoverPageViewModel>()
            .AddTransient<AudiobookDiscoverPageViewModel>()
            .AddTransient<LeaderboardPageViewModel>()
            .AddTransient<SearchPageViewModel>()
            .AddSingleton<SettingsPageViewModel>()
            .AddSingleton<LoginWindowViewModel>()
            .AddTransient<UserSpacePageViewModel>()
            .AddTransient<PostPageViewModel>()
            .AddTransient<VideoPlayerSession>()
            .AddTransient<VideoPlayerPageViewModel>()
            .AddTransient<NovelPageViewModel>()
            .AddTransient<ComicPageViewModel>()
            .AddTransient<AudiobookPageViewModel>()
            // Components
            .AddTransient<CommentMainViewModel>();

        services
            .AddHttpClient(ImageCacheService.HttpClientName)
            .RemoveAllLoggers()
            .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(15))
            .UseSocketsHttpHandler(
                (handler, _) =>
                {
                    handler.AutomaticDecompression = DecompressionMethods.All;
                    handler.AllowAutoRedirect = true;
                    handler.PooledConnectionLifetime = TimeSpan.FromMinutes(15);
                    handler.PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2);
                    handler.EnableMultipleHttp2Connections = true;
                    handler.MaxConnectionsPerServer = 8;
                    handler.UseCookies = false;
                }
            )
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

        Core.Helpers.ServiceHelper.ConfigureCoreServices(services);
        ServiceProvider provider = services.BuildServiceProvider();
        Ioc.Default.ConfigureServices(provider);
    }
}

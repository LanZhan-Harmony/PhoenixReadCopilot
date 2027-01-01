using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Services;
using ZLogger;
using ZLogger.Providers;

namespace PhoenixReadCopilot.Core.Helpers;

public static class ServiceHelper
{
    public static void ConfigureCoreServices(IServiceCollection services)
    {
        services.AddLogging(logging =>
        {
#if DEBUG
            logging.SetMinimumLevel(LogLevel.Debug);
#else
            logging.SetMinimumLevel(LogLevel.Information);
#endif
            logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
            logging.AddZLoggerRollingFile(
                (options, sp) =>
                {
                    IPathService pathService = sp.GetRequiredService<IPathService>();
                    options.FilePathSelector = (dt, index) =>
                        Path.Combine(
                            pathService.LogFolderPath,
                            $"{dt.ToLocalTime():yyyy-MM-dd}_{index}.log"
                        );
                    options.RollingInterval = RollingInterval.Day;
                    options.RollingSizeKB = 5120;
                    options.UsePlainTextFormatter(formatter =>
                    {
                        formatter.SetPrefixFormatter(
                            $"{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] [{2}] ",
                            (in template, in info) =>
                                template.Format(
                                    info.Timestamp.Local.DateTime,
                                    FormatLogLevel(info.LogLevel),
                                    GetShortCategoryName(info.Category.Name)
                                )
                        );
                    });
                }
            );
        });

        services
            .AddHttpClient("PhoenixReadClient")
            .UseSocketsHttpHandler(
                (handler, _) =>
                {
                    handler.AutomaticDecompression = DecompressionMethods.All;
                    handler.AllowAutoRedirect = false;
                    handler.PooledConnectionLifetime = TimeSpan.FromMinutes(15);
                    handler.PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2);
                    handler.EnableMultipleHttp2Connections = true;
                    handler.UseCookies = false;
                }
            )
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

        services
            .AddHttpClient("MediaDownloadClient")
            .UseSocketsHttpHandler(
                (handler, _) =>
                {
                    handler.AutomaticDecompression = DecompressionMethods.All;
                    handler.AllowAutoRedirect = true;
                    handler.PooledConnectionLifetime = TimeSpan.FromMinutes(15);
                    handler.PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2);
                    handler.EnableMultipleHttp2Connections = true;
                    handler.UseCookies = false;
                }
            )
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

        services.AddSingleton<IMediaMetadataCacheService, MediaMetadataCacheService>();
        services.AddSingleton<INovelService, NovelService>();
        services.AddSingleton<INovelStoreService, NovelStoreService>();
        services.AddSingleton<INovelDownloadService, NovelDownloadService>();
        services.AddSingleton<IComicService, ComicService>();
        services.AddSingleton<IComicStoreService, ComicStoreService>();
        services.AddSingleton<IComicDownloadService, ComicDownloadService>();
        services.AddSingleton<IAudiobookService, AudiobookService>();
        services.AddSingleton<IAudiobookStoreService, AudiobookStoreService>();
        services.AddSingleton<IAudiobookDownloadService, AudiobookDownloadService>();
        services.AddSingleton<IAuthenticationService, AuthenticationService>();
        services.AddSingleton<ICalendarService, CalendarService>();
        services.AddSingleton<ICommentService, CommentService>();
        services.AddSingleton<IDanmakuService, DanmakuService>();
        services.AddSingleton<IDiscoverService, DiscoverService>();
        services.AddSingleton<IPostDownloadService, PostDownloadService>();
        services.AddSingleton<IVideoDownloadService, VideoDownloadService>();
        services.AddSingleton<IContentService, ContentService>();
        services.AddSingleton<IFavoriteService, FavoriteService>();
        services.AddSingleton<IFilterService, FilterService>();
        services.AddSingleton<IFollowService, FollowService>();
        services.AddSingleton<IHistoryService, HistoryService>();
        services.AddSingleton<ILikeService, LikeService>();
        services.AddSingleton<IPinService, PinService>();
        services.AddSingleton<IPlaybackMediaService, PlaybackMediaService>();
        services.AddSingleton<ILeaderboardService, LeaderboardService>();
        services.AddSingleton<IRecommendService, RecommendService>();
        services.AddSingleton<IReservationService, ReservationService>();
        services.AddSingleton<ISearchService, SearchService>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IShareService, ShareService>();
        services.AddSingleton<IStatisticsService, StatisticsService>();
        services.AddSingleton<ISubtitleService, SubtitleService>();
        services.AddSingleton<IUserService, UserService>();
        services.AddSingleton<IViewLaterService, ViewLaterService>();

        services.AddSingleton(sp =>
        {
            IPathService pathService = sp.GetRequiredService<IPathService>();
            string sessionPath = Path.Combine(pathService.AuthFolderPath, "phoenix_session.json");
            return new PhoenixReadApiClient(
                new PhoenixReadApiOptions
                {
                    AuthenticationStateFilePath = sessionPath,
                    RequestTimeout = TimeSpan.FromSeconds(25),
                    RetryCount = 2,
                }
            );
        });
    }

    private static string FormatLogLevel(LogLevel level) =>
        level switch
        {
            LogLevel.Trace => "TRC",
            LogLevel.Debug => "DBG",
            LogLevel.Information => "INF",
            LogLevel.Warning => "WRN",
            LogLevel.Error => "ERR",
            LogLevel.Critical => "CRT",
            _ => "NON",
        };

    private static string GetShortCategoryName(string? categoryName)
    {
        if (string.IsNullOrEmpty(categoryName))
        {
            return "App";
        }

        int lastDot = categoryName.LastIndexOf('.');
        return lastDot >= 0 && lastDot < categoryName.Length - 1
            ? categoryName[(lastDot + 1)..]
            : categoryName;
    }
}

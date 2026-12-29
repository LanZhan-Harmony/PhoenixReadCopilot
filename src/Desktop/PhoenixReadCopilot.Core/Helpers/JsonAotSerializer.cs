using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Like;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.Core.Models.Playback;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Core.Models.Statistics;
using PhoenixReadCopilot.Core.Models.Storage;

namespace PhoenixReadCopilot.Core.Helpers;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true
)]
// 基础类型与通用集合
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(char))]
[JsonSerializable(typeof(byte))]
[JsonSerializable(typeof(short))]
[JsonSerializable(typeof(ushort))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(uint))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(ulong))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
// 枚举类型
[JsonSerializable(typeof(AppTheme))]
[JsonSerializable(typeof(BackdropMaterialType))]
[JsonSerializable(typeof(LikeType))]
[JsonSerializable(typeof(MediaCodec))]
[JsonSerializable(typeof(MediaDefinition))]
[JsonSerializable(typeof(MpvDecodeMode))]
[JsonSerializable(typeof(MpvHrSeekMode))]
[JsonSerializable(typeof(MpvLogVerbosity))]
[JsonSerializable(typeof(MpvProfileMode))]
[JsonSerializable(typeof(MpvVideoOutputMode))]
[JsonSerializable(typeof(MTCBehavior))]
[JsonSerializable(typeof(AudiobookBackgroundMode))]
[JsonSerializable(typeof(AudiobookSectionType))]
[JsonSerializable(typeof(ComicCanvasTheme))]
[JsonSerializable(typeof(ComicSectionType))]
[JsonSerializable(typeof(ComicWidthMode))]
[JsonSerializable(typeof(NovelColumnLayout))]
[JsonSerializable(typeof(NovelPageTransition))]
[JsonSerializable(typeof(NovelReaderMode))]
[JsonSerializable(typeof(NovelSectionType))]
[JsonSerializable(typeof(NovelTextAlignment))]
[JsonSerializable(typeof(NovelThemePreset))]
[JsonSerializable(typeof(PhoenixContentType))]
[JsonSerializable(typeof(PinType))]
[JsonSerializable(typeof(PlayerDisplayMode))]
[JsonSerializable(typeof(PlayerType))]
[JsonSerializable(typeof(VideoQualityPreference))]
[JsonSerializable(typeof(ViewLaterType))]
// 设置与通用标识
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(MediaIdentifier))]
// 领域内容模型
[JsonSerializable(typeof(Audiobook))]
[JsonSerializable(typeof(List<Audiobook>))]
[JsonSerializable(typeof(AudiobookBookSettingsEntry))]
[JsonSerializable(typeof(List<AudiobookBookSettingsEntry>))]
[JsonSerializable(typeof(AudiobookChapterLocalManifest))]
[JsonSerializable(typeof(AudiobookListeningProgress))]
[JsonSerializable(typeof(List<AudiobookListeningProgress>))]
[JsonSerializable(typeof(AudiobookReaderSettings))]
[JsonSerializable(typeof(AudiobookTimepoint))]
[JsonSerializable(typeof(List<AudiobookTimepoint>))]
[JsonSerializable(typeof(ToneGender))]
[JsonSerializable(typeof(Comic))]
[JsonSerializable(typeof(List<Comic>))]
[JsonSerializable(typeof(ComicBookmark))]
[JsonSerializable(typeof(List<ComicBookmark>))]
[JsonSerializable(typeof(ComicBookSettingsEntry))]
[JsonSerializable(typeof(List<ComicBookSettingsEntry>))]
[JsonSerializable(typeof(ComicChapterLocalManifest))]
[JsonSerializable(typeof(ComicLocalImageEntry))]
[JsonSerializable(typeof(List<ComicLocalImageEntry>))]
[JsonSerializable(typeof(ComicReaderSettings))]
[JsonSerializable(typeof(ComicReadingProgress))]
[JsonSerializable(typeof(List<ComicReadingProgress>))]
[JsonSerializable(typeof(Drama))]
[JsonSerializable(typeof(List<Drama>))]
[JsonSerializable(typeof(Novel))]
[JsonSerializable(typeof(List<Novel>))]
[JsonSerializable(typeof(NovelBookmark))]
[JsonSerializable(typeof(List<NovelBookmark>))]
[JsonSerializable(typeof(NovelBookSettingsEntry))]
[JsonSerializable(typeof(List<NovelBookSettingsEntry>))]
[JsonSerializable(typeof(NovelCachedChapter))]
[JsonSerializable(typeof(NovelChapterContent))]
[JsonSerializable(typeof(NovelReaderSettings))]
[JsonSerializable(typeof(NovelReadingProgress))]
[JsonSerializable(typeof(List<NovelReadingProgress>))]
[JsonSerializable(typeof(PinItem))]
[JsonSerializable(typeof(List<PinItem>))]
[JsonSerializable(typeof(Post))]
[JsonSerializable(typeof(List<Post>))]
[JsonSerializable(typeof(ShortVideo))]
[JsonSerializable(typeof(List<ShortVideo>))]
[JsonSerializable(typeof(VideoAlbum))]
[JsonSerializable(typeof(List<VideoAlbum>))]
// 历史记录模型
[JsonSerializable(typeof(HistoryItem<Audiobook>))]
[JsonSerializable(typeof(List<HistoryItem<Audiobook>>))]
[JsonSerializable(typeof(HistoryItem<Comic>))]
[JsonSerializable(typeof(List<HistoryItem<Comic>>))]
[JsonSerializable(typeof(HistoryItem<Drama>))]
[JsonSerializable(typeof(List<HistoryItem<Drama>>))]
[JsonSerializable(typeof(HistoryItem<Novel>))]
[JsonSerializable(typeof(List<HistoryItem<Novel>>))]
[JsonSerializable(typeof(HistoryItem<Post>))]
[JsonSerializable(typeof(List<HistoryItem<Post>>))]
[JsonSerializable(typeof(HistoryItem<ShortVideo>))]
[JsonSerializable(typeof(List<HistoryItem<ShortVideo>>))]
[JsonSerializable(typeof(HistoryItem<VideoAlbum>))]
[JsonSerializable(typeof(List<HistoryItem<VideoAlbum>>))]
// 播放与媒体缓存
[JsonSerializable(typeof(PlaybackMedia))]
[JsonSerializable(typeof(List<PlaybackMedia>))]
[JsonSerializable(typeof(DramaPlaybackMediaCache))]
[JsonSerializable(typeof(Dictionary<string, List<PlaybackMedia>>))]
// 预约、弹幕与用户关系
[JsonSerializable(typeof(DanmakuItem))]
[JsonSerializable(typeof(List<DanmakuItem>))]
[JsonSerializable(typeof(DanmakuPage))]
[JsonSerializable(typeof(DramaLikeItem))]
[JsonSerializable(typeof(List<DramaLikeItem>))]
[JsonSerializable(typeof(ReservationItem))]
[JsonSerializable(typeof(List<ReservationItem>))]
[JsonSerializable(typeof(ReservationPage))]
[JsonSerializable(typeof(User))]
[JsonSerializable(typeof(List<User>))]
[JsonSerializable(typeof(UserRelationItem))]
[JsonSerializable(typeof(List<UserRelationItem>))]
[JsonSerializable(typeof(UserRelationPage))]
// 本地下载元数据
[JsonSerializable(typeof(LocalMediaMetadata))]
[JsonSerializable(typeof(LocalEpisodeMetadata))]
[JsonSerializable(typeof(List<LocalEpisodeMetadata>))]
// 持久化存储模型
[JsonSerializable(typeof(StoredAudiobook))]
[JsonSerializable(typeof(List<StoredAudiobook>))]
[JsonSerializable(typeof(StoredBook))]
[JsonSerializable(typeof(List<StoredBook>))]
[JsonSerializable(typeof(StoredDrama))]
[JsonSerializable(typeof(List<StoredDrama>))]
[JsonSerializable(typeof(StoredHistoryIndex))]
[JsonSerializable(typeof(List<StoredHistoryIndex>))]
[JsonSerializable(typeof(StoredPost))]
[JsonSerializable(typeof(List<StoredPost>))]
[JsonSerializable(typeof(StoredReservationIndex))]
[JsonSerializable(typeof(List<StoredReservationIndex>))]
[JsonSerializable(typeof(StoredShortVideo))]
[JsonSerializable(typeof(List<StoredShortVideo>))]
[JsonSerializable(typeof(StoredUser))]
[JsonSerializable(typeof(List<StoredUser>))]
[JsonSerializable(typeof(StoredUserItemIndex))]
[JsonSerializable(typeof(List<StoredUserItemIndex>))]
[JsonSerializable(typeof(StoredUserRelationItem))]
[JsonSerializable(typeof(List<StoredUserRelationItem>))]
[JsonSerializable(typeof(StoredVideoAlbum))]
[JsonSerializable(typeof(List<StoredVideoAlbum>))]
// 统计模型
[JsonSerializable(typeof(DailyMediaStats))]
[JsonSerializable(typeof(DailyStatistics))]
[JsonSerializable(typeof(MonthlyStatistics))]
[JsonSerializable(typeof(StatisticsCatalog))]
[JsonSerializable(typeof(StatisticsMediaInfo))]
[JsonSerializable(typeof(StatisticsOverview))]
public sealed partial class SourceGenerationContext : JsonSerializerContext;

public static class JsonAotSerializer
{
    private static readonly SourceGenerationContext Context = new(
        new JsonSerializerOptions(SourceGenerationContext.Default.Options)
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }
    );

    private static class TypeCache<T>
    {
        internal static readonly JsonTypeInfo<T> Info =
            Context.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
            ?? throw new ArgumentException(
                $"{typeof(T)} is not declared in the SourceGenerationContext attributes."
            );
    }

    /// <summary>
    /// Serializes an object to a JSON string.
    /// </summary>
    public static string Serialize<T>(T value)
    {
        return JsonSerializer.Serialize(value, TypeCache<T>.Info);
    }

    /// <summary>
    /// Deserializes a JSON string to the specified type.
    /// </summary>
    public static T? Deserialize<T>(string value)
    {
        return JsonSerializer.Deserialize(value, TypeCache<T>.Info);
    }

    public static JsonTypeInfo<T> GetTypeInfo<T>()
    {
        return TypeCache<T>.Info;
    }
}

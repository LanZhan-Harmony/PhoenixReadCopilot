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
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Core.Models.Storage;

namespace PhoenixReadCopilot.Core.Helpers;

[JsonSourceGenerationOptions(
    WriteIndented = false,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true
)]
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
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(AppTheme))]
[JsonSerializable(typeof(BackdropMaterialType))]
[JsonSerializable(typeof(PlayerDisplayMode))]
[JsonSerializable(typeof(VideoQualityPreference))]
[JsonSerializable(typeof(PlayerType))]
[JsonSerializable(typeof(MTCBehavior))]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(DanmakuLocation))]
[JsonSerializable(typeof(MediaIdentifier))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(PinItem))]
[JsonSerializable(typeof(List<PinItem>))]
[JsonSerializable(typeof(Drama))]
[JsonSerializable(typeof(List<Drama>))]
[JsonSerializable(typeof(VideoAlbum))]
[JsonSerializable(typeof(List<VideoAlbum>))]
[JsonSerializable(typeof(ShortVideo))]
[JsonSerializable(typeof(List<ShortVideo>))]
[JsonSerializable(typeof(Post))]
[JsonSerializable(typeof(List<Post>))]
[JsonSerializable(typeof(Novel))]
[JsonSerializable(typeof(List<Novel>))]
[JsonSerializable(typeof(Comic))]
[JsonSerializable(typeof(List<Comic>))]
[JsonSerializable(typeof(Audiobook))]
[JsonSerializable(typeof(List<Audiobook>))]
[JsonSerializable(typeof(HistoryItem<Drama>))]
[JsonSerializable(typeof(List<HistoryItem<Drama>>))]
[JsonSerializable(typeof(HistoryItem<VideoAlbum>))]
[JsonSerializable(typeof(List<HistoryItem<VideoAlbum>>))]
[JsonSerializable(typeof(HistoryItem<ShortVideo>))]
[JsonSerializable(typeof(List<HistoryItem<ShortVideo>>))]
[JsonSerializable(typeof(HistoryItem<Post>))]
[JsonSerializable(typeof(List<HistoryItem<Post>>))]
[JsonSerializable(typeof(HistoryItem<Novel>))]
[JsonSerializable(typeof(List<HistoryItem<Novel>>))]
[JsonSerializable(typeof(HistoryItem<Audiobook>))]
[JsonSerializable(typeof(List<HistoryItem<Audiobook>>))]
[JsonSerializable(typeof(HistoryContentType))]
[JsonSerializable(typeof(MediaDefinition))]
[JsonSerializable(typeof(MediaCodec))]
[JsonSerializable(typeof(PlaybackMedia))]
[JsonSerializable(typeof(List<PlaybackMedia>))]
[JsonSerializable(typeof(DramaPlaybackMediaCache))]
[JsonSerializable(typeof(Dictionary<string, List<PlaybackMedia>>))]
[JsonSerializable(typeof(ReservationItem))]
[JsonSerializable(typeof(List<ReservationItem>))]
[JsonSerializable(typeof(ReservationPage))]
[JsonSerializable(typeof(DanmakuItem))]
[JsonSerializable(typeof(List<DanmakuItem>))]
[JsonSerializable(typeof(DanmakuPage))]
[JsonSerializable(typeof(PhoenixReadApi.User))]
[JsonSerializable(typeof(List<PhoenixReadApi.User>))]
[JsonSerializable(typeof(UserRelationItem))]
[JsonSerializable(typeof(List<UserRelationItem>))]
[JsonSerializable(typeof(UserRelationPage))]
[JsonSerializable(typeof(PinType))]
[JsonSerializable(typeof(ViewLaterType))]
[JsonSerializable(typeof(LikeType))]
[JsonSerializable(typeof(DramaLikeItem))]
[JsonSerializable(typeof(List<DramaLikeItem>))]
[JsonSerializable(typeof(LocalMediaMetadata))]
[JsonSerializable(typeof(LocalEpisodeMetadata))]
[JsonSerializable(typeof(List<LocalEpisodeMetadata>))]
[JsonSerializable(typeof(StoredDrama))]
[JsonSerializable(typeof(List<StoredDrama>))]
[JsonSerializable(typeof(StoredVideoAlbum))]
[JsonSerializable(typeof(List<StoredVideoAlbum>))]
[JsonSerializable(typeof(StoredShortVideo))]
[JsonSerializable(typeof(List<StoredShortVideo>))]
[JsonSerializable(typeof(StoredPost))]
[JsonSerializable(typeof(List<StoredPost>))]
[JsonSerializable(typeof(StoredBook))]
[JsonSerializable(typeof(List<StoredBook>))]
[JsonSerializable(typeof(StoredAudiobook))]
[JsonSerializable(typeof(List<StoredAudiobook>))]
[JsonSerializable(typeof(StoredUser))]
[JsonSerializable(typeof(List<StoredUser>))]
[JsonSerializable(typeof(StoredUserRelationItem))]
[JsonSerializable(typeof(List<StoredUserRelationItem>))]
[JsonSerializable(typeof(StoredHistoryItem<StoredDrama>))]
[JsonSerializable(typeof(List<StoredHistoryItem<StoredDrama>>))]
[JsonSerializable(typeof(StoredHistoryItem<StoredVideoAlbum>))]
[JsonSerializable(typeof(List<StoredHistoryItem<StoredVideoAlbum>>))]
[JsonSerializable(typeof(StoredHistoryItem<StoredShortVideo>))]
[JsonSerializable(typeof(List<StoredHistoryItem<StoredShortVideo>>))]
[JsonSerializable(typeof(StoredHistoryItem<StoredPost>))]
[JsonSerializable(typeof(List<StoredHistoryItem<StoredPost>>))]
[JsonSerializable(typeof(StoredHistoryItem<StoredBook>))]
[JsonSerializable(typeof(List<StoredHistoryItem<StoredBook>>))]
[JsonSerializable(typeof(StoredHistoryItem<StoredAudiobook>))]
[JsonSerializable(typeof(List<StoredHistoryItem<StoredAudiobook>>))]
public sealed partial class SourceGenerationContext : JsonSerializerContext;

public static class JsonAotSerializer
{
    private static class TypeCache<T>
    {
        internal static readonly JsonTypeInfo<T> Info =
            SourceGenerationContext.Default.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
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

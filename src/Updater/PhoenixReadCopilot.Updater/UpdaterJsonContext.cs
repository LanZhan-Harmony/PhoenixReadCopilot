using System.Text.Json.Serialization;
using PhoenixReadCopilot.Updater.Models;

namespace PhoenixReadCopilot.Updater;

/// <summary>
/// System.Text.Json 源生成器上下文，确保更新器在 NativeAOT / 裁剪模式下无反射警告.
/// </summary>
[JsonSerializable(typeof(List<GitHubRelease>))]
[JsonSerializable(typeof(MirrorApiResponse))]
internal sealed partial class UpdaterJsonContext : JsonSerializerContext;

namespace PhoenixReadCopilot.Core.Models.Player;

/// <summary>
/// 播放格式与画质信息.
/// </summary>
/// <param name="Quality">画质得分或分辨率.</param>
/// <param name="Description">画质文本描述.</param>
public sealed record PlayerFormatInformation(int Quality, string Description);

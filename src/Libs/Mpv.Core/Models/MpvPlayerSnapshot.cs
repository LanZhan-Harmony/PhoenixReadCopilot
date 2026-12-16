namespace Mpv.Core.Models;

internal sealed class MpvPlayerSnapshot(string? filePath, MpvPlayOptions? options)
{
    public string? FilePath { get; } = filePath;

    public MpvPlayOptions? Options { get; internal set; } = options;
}

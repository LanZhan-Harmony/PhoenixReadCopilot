using System.Runtime.InteropServices;

namespace Mpv.Core.Interop;

/// <summary>Since API version 1.108.</summary>
[StructLayout(LayoutKind.Sequential, Size = 8)]
internal struct MpvEventStartFile
{
    /// <summary>Playlist entry ID of the file being loaded now.</summary>
    public long PlaylistEntryId;
}

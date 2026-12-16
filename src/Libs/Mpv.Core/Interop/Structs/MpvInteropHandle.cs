namespace Mpv.Core.Interop;

/// <summary>
/// Represents a handle to an Mpv instance.
/// </summary>
internal struct MpvInteropHandle
{
    /// <summary>
    /// Pointer to this struct. This is used as a unique identifier.
    /// </summary>
    public nint Handle { get; set; }

    /// <summary>
    /// Creates a new MpvHandle instance with a handle set to nint.Zero, representing a null or non-existent handle.
    /// </summary>
    public static MpvInteropHandle None => new() { Handle = nint.Zero };

    /// <summary>
    /// Converts an instance of MpvHandle to a boolean value. The result indicates whether the handle is valid based on
    /// its internal pointer.
    /// </summary>
    /// <param name="handle">The parameter represents an instance that is checked for validity by examining its internal pointer.</param>
    public static implicit operator bool(MpvInteropHandle handle) => handle.Handle != nint.Zero;

    /// <summary>
    /// Converts an instance of MpvHandle to a boolean value. The result indicates whether the handle is valid based on
    /// its internal pointer.
    /// </summary>
    /// <param name="handle">The parameter represents an instance that is checked for validity by examining its internal pointer.</param>
    /// <returns>True if the handle is valid, otherwise false.</returns>
    public static bool ToBoolean(MpvInteropHandle handle) => handle.Handle != nint.Zero;
}

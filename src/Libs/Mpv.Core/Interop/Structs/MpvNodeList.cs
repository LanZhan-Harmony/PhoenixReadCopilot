using System.Runtime.InteropServices;

namespace Mpv.Core.Interop;

/// <summary>(see mpv_node)</summary>
[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct MpvNodeList
{
    /// <summary>Number of entries. Negative values are not allowed.</summary>
    [FieldOffset(0)]
    public int Num;

    [FieldOffset(8)]
    internal nint _nodesPtr;

    /// <summary>
    /// <para>Mpv_FORMAT_NODE_ARRAY:</para>
    /// <para>unused (typically NULL), access is not allowed</para>
    /// </summary>
    /// <remarks>
    /// <para>Mpv_FORMAT_NODE_MAP:</para>
    /// <para>keys[N] refers to key of the Nth key/value pair. If num &gt; 0, keys[0] to</para>
    /// <para>keys[num-1] (inclusive) are valid. Otherwise, this can be NULL.</para>
    /// <para>The keys are in random order. The only guarantee is that keys[N] belongs</para>
    /// <para>to the value values[N]. NULL keys are not allowed.</para>
    /// </remarks>
    [FieldOffset(16)]
    internal nint _keysPtr;

    /// <summary>
    /// <para>Mpv_FORMAT_NODE_ARRAY:</para>
    /// <para>values[N] refers to value of the Nth item</para>
    /// </summary>
    public readonly MpvNodeList[]? ValuesArray => ToArray();

    /// <summary>
    /// <para>Mpv_FORMAT_NODE_MAP:</para>
    /// <para>values[N] refers to value of the Nth key/value pair</para>
    /// <para>If num &gt; 0, values[0] to values[num-1] (inclusive) are valid.</para>
    /// <para>Otherwise, this can be NULL</para>
    /// </summary>
    public readonly Dictionary<string, MpvNodeList>? ValuesMap => ToDictionary();

    /// <summary>
    /// Initializes a new instance of MpvNodeList using an array of existing MpvNodeList instances. Allocates memory for
    /// the nodes.
    /// </summary>
    /// <param name="values">An array of existing instances is used to populate the new instance and allocate the necessary memory.</param>
    public MpvNodeList(params MpvNodeList[] values)
    {
        Num = values.Length;
        _nodesPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<MpvNodeList>() * Num);
        for (int i = 0; i < Num; i++)
        {
            Marshal.StructureToPtr(
                values[i],
                _nodesPtr + (i * Marshal.SizeOf<MpvNodeList>()),
                false
            );
        }
    }

    /// <summary>
    /// Initializes a new instance of MpvNodeList using a dictionary of string keys and MpvNodeList values.
    /// </summary>
    /// <param name="values">The dictionary provides key-value pairs where each key is a string and each value is an MpvNodeList.</param>
    public MpvNodeList(Dictionary<string, MpvNodeList> values)
    {
        Num = values.Count;
        string[] valKeys = [.. values.Keys];
        _keysPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<nint>() * Num);
        for (int i = 0; i < Num; i++)
        {
            nint ptr = Marshal.StringToCoTaskMemUTF8(valKeys[i]);
            Marshal.WriteIntPtr(_keysPtr, i * Marshal.SizeOf<nint>(), ptr);
        }

        _nodesPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<MpvNodeList>() * Num);
        int c = 0;
        foreach (KeyValuePair<string, MpvNodeList> item in values)
        {
            Marshal.StructureToPtr(
                item.Value,
                _nodesPtr + (c * Marshal.SizeOf<MpvNodeList>()),
                false
            );
            c++;
        }
    }

    private readonly MpvNodeList[]? ToArray()
    {
        if (_nodesPtr == nint.Zero)
        {
            return null;
        }

        MpvNodeList[] result = new MpvNodeList[Num];
        for (int i = 0; i < Num; i++)
        {
            result[i] = Marshal.PtrToStructure<MpvNodeList>(
                _nodesPtr + (i * Marshal.SizeOf<MpvNodeList>())
            );
        }

        return result;
    }

    private readonly Dictionary<string, MpvNodeList>? ToDictionary()
    {
        if (_keysPtr == nint.Zero || _nodesPtr == nint.Zero)
        {
            return null;
        }

        Dictionary<string, MpvNodeList> result = [with(Num)];
        for (int i = 0; i < Num; i++)
        {
            MpvNodeList val = Marshal.PtrToStructure<MpvNodeList>(
                _nodesPtr + (i * Marshal.SizeOf<MpvNodeList>())
            );
            nint keyPtr = Marshal.ReadIntPtr(_keysPtr, i * Marshal.SizeOf<nint>());
            string? key = Marshal.PtrToStringUTF8(keyPtr);
            result.Add(key!, val);
        }

        return result;
    }
}

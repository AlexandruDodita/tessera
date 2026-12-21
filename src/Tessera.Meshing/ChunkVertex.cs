using System.Numerics;
using System.Runtime.InteropServices;

namespace Tessera.Meshing;

/// <summary>One mesh vertex exactly as the GPU reads it: 16 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ChunkVertex
{
    /// <summary>Chunk-local position in blocks.</summary>
    public Vector3 Position;

    /// <summary>RGBA8: bytes R, G, B, A in memory, i.e. 0xAABBGGRR on little-endian. Read by the GPU as R8G8B8A8 UNORM.</summary>
    public uint Color;
}

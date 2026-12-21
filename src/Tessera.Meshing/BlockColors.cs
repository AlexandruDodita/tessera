using Tessera.Voxel;

namespace Tessera.Meshing;

/// <summary>Flat colour per block type, packed for <see cref="ChunkVertex.Color"/>.</summary>
public static class BlockColors
{
    public static uint Get(ushort blockId) => blockId switch
    {
        BlockIds.Stone => Rgba(125, 125, 125),
        BlockIds.Dirt => Rgba(134, 96, 67),
        BlockIds.Grass => Rgba(95, 159, 53),
        BlockIds.Sand => Rgba(219, 207, 163),
        _ => Rgba(255, 0, 255), // Unknown ids (and Air, which is never drawn) stand out in magenta.
    };

    private static uint Rgba(byte r, byte g, byte b, byte a = 255) => (uint)(r | g << 8 | b << 16 | a << 24);
}

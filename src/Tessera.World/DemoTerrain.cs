using Tessera.Common;
using Tessera.Voxel;

namespace Tessera.World;

/// <summary>
/// Hand-made test terrain: rolling ground (stone, three layers of dirt, grass or sand on top),
/// a stone ball and a stone arch. Every block is a function of its world coordinates using
/// integer math only, so output is identical on every machine and chunk borders line up.
/// </summary>
public static class DemoTerrain
{
    public static Chunk Generate(ChunkPos pos)
    {
        var chunk = new Chunk();
        int ox = pos.X * Chunk.Size, oy = pos.Y * Chunk.Size, oz = pos.Z * Chunk.Size;
        for (int z = 0; z < Chunk.Size; z++)
            for (int x = 0; x < Chunk.Size; x++)
            {
                int height = GroundHeight(ox + x, oz + z);
                for (int y = 0; y < Chunk.Size; y++)
                    chunk[x, y, z] = BlockAt(ox + x, oy + y, oz + z, height);
            }
        return chunk;
    }

    /// <summary>Ground surface height of the column: blocks with world y below it are ground.</summary>
    private static int GroundHeight(int x, int z) => 10 + Triangle(x, 40, 4) + Triangle(z, 56, 3);

    private static ushort BlockAt(int x, int y, int z, int height)
    {
        if (InArch(x, y, z) || InBall(x, y, z))
            return BlockIds.Stone;
        if (y >= height)
            return BlockIds.Air;
        if (y == height - 1)
            return height <= 11 ? BlockIds.Sand : BlockIds.Grass;
        return y >= height - 4 ? BlockIds.Dirt : BlockIds.Stone;
    }

    // Ball of radius 7 around (20, 17, 10). r*r + r rounds the surface like a radius of 7.5.
    private static bool InBall(int x, int y, int z)
    {
        int dx = x - 20, dy = y - 17, dz = z - 10;
        return dx * dx + dy * dy + dz * dz <= 7 * 7 + 7;
    }

    // Two pillars joined by a bridge at y 19..21; the bridge's underside is an overhang.
    private static bool InArch(int x, int y, int z)
    {
        if (z < 22 || z > 25 || y > 21)
            return false;
        bool pillar = x is >= 3 and <= 5 or >= 11 and <= 13;
        bool bridge = x is >= 3 and <= 13 && y >= 19;
        return pillar || bridge;
    }

    /// <summary>Triangle wave: 0..amplitude and back over one period, defined for negative v too.</summary>
    private static int Triangle(int v, int period, int amplitude)
    {
        int phase = ((v % period) + period) % period;
        return amplitude * Math.Abs(2 * phase - period) / period;
    }
}

using System.Buffers.Binary;
using Tessera.Common;
using Tessera.Voxel;

namespace Tessera.World.Tests;

public class DemoTerrainTests
{
    // FNV-1a 64 of chunk (0,0,0): block ids as little-endian ushorts in Chunk.Index order.
    // Changes only when DemoTerrain's output changes; update it if that was intended.
    private const ulong GoldenHash = 0x8E85CAF531DCDBF0;

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(-1, 0, 2)]
    [InlineData(3, -1, -4)]
    public void Same_position_gives_identical_bytes(int x, int y, int z) =>
        Assert.Equal(Bytes(DemoTerrain.Generate(new ChunkPos(x, y, z))), Bytes(DemoTerrain.Generate(new ChunkPos(x, y, z))));

    [Fact]
    public void Origin_chunk_matches_golden_hash() =>
        Assert.Equal(GoldenHash, Fnv1a64(Bytes(DemoTerrain.Generate(new ChunkPos(0, 0, 0)))));

    [Theory]
    [InlineData(0, 16, 0, BlockIds.Grass)]
    [InlineData(0, 17, 0, BlockIds.Air)]
    [InlineData(0, 13, 0, BlockIds.Dirt)]
    [InlineData(0, 12, 0, BlockIds.Stone)]
    [InlineData(20, 9, 28, BlockIds.Sand)]
    [InlineData(20, 24, 10, BlockIds.Stone)] // top of the ball
    [InlineData(20, 25, 10, BlockIds.Air)]
    [InlineData(8, 19, 23, BlockIds.Stone)] // underside of the arch
    [InlineData(8, 18, 23, BlockIds.Air)]
    [InlineData(-1, 15, 0, BlockIds.Grass)]
    [InlineData(-1, 16, 0, BlockIds.Air)]
    public void Known_blocks(int x, int y, int z, ushort expected) => Assert.Equal(expected, BlockAt(x, y, z));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-3, 5)]
    public void Chunks_above_the_terrain_are_air_and_below_are_stone(int cx, int cz)
    {
        var above = DemoTerrain.Generate(new ChunkPos(cx, 1, cz));
        var below = DemoTerrain.Generate(new ChunkPos(cx, -1, cz));
        for (int i = 0; i < Chunk.Volume; i++)
        {
            int x = i % Chunk.Size, z = i / Chunk.Size % Chunk.Size, y = i / (Chunk.Size * Chunk.Size);
            Assert.Equal(BlockIds.Air, above[x, y, z]);
            Assert.Equal(BlockIds.Stone, below[x, y, z]);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(2, 3)]
    public void Ground_height_does_not_jump_at_chunk_borders(int cx, int cz)
    {
        var here = DemoTerrain.Generate(new ChunkPos(cx, 0, cz));
        var east = DemoTerrain.Generate(new ChunkPos(cx + 1, 0, cz));
        var south = DemoTerrain.Generate(new ChunkPos(cx, 0, cz + 1));
        for (int i = 0; i < Chunk.Size; i++)
        {
            Assert.InRange(Top(east, 0, i) - Top(here, Chunk.Size - 1, i), -1, 1);
            Assert.InRange(Top(south, i, 0) - Top(here, i, Chunk.Size - 1), -1, 1);
        }
    }

    private static ushort BlockAt(int x, int y, int z)
    {
        int cx = FloorDiv(x), cy = FloorDiv(y), cz = FloorDiv(z);
        var chunk = DemoTerrain.Generate(new ChunkPos(cx, cy, cz));
        return chunk[x - cx * Chunk.Size, y - cy * Chunk.Size, z - cz * Chunk.Size];
    }

    private static int FloorDiv(int v) => v >= 0 ? v / Chunk.Size : (v + 1) / Chunk.Size - 1;

    // One above the highest solid block in the column; 0 if the column is all air.
    private static int Top(Chunk chunk, int x, int z)
    {
        for (int y = Chunk.Size - 1; y >= 0; y--)
            if (chunk[x, y, z] != BlockIds.Air)
                return y + 1;
        return 0;
    }

    private static byte[] Bytes(Chunk chunk)
    {
        var bytes = new byte[Chunk.Volume * sizeof(ushort)];
        for (int y = 0; y < Chunk.Size; y++)
            for (int z = 0; z < Chunk.Size; z++)
                for (int x = 0; x < Chunk.Size; x++)
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(Chunk.Index(x, y, z) * sizeof(ushort)), chunk[x, y, z]);
        return bytes;
    }

    private static ulong Fnv1a64(byte[] bytes)
    {
        ulong hash = 14695981039346656037;
        foreach (byte b in bytes)
            hash = (hash ^ b) * 1099511628211;
        return hash;
    }
}

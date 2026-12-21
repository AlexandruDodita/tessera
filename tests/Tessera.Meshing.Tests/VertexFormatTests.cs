using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Tessera.Voxel;

namespace Tessera.Meshing.Tests;

public class VertexFormatTests
{
    [Fact]
    public void ChunkVertex_is_16_bytes_with_color_last()
    {
        Assert.Equal(16, Unsafe.SizeOf<ChunkVertex>());
        Assert.Equal(16, Marshal.SizeOf<ChunkVertex>());
        Assert.Equal(12, (int)Marshal.OffsetOf<ChunkVertex>(nameof(ChunkVertex.Color)));
    }

    [Fact]
    public void Colors_are_stored_as_R_G_B_A_bytes()
    {
        byte[] grass = ColorBytes(BlockIds.Grass);
        Assert.True(grass[1] > grass[0] && grass[1] > grass[2], "grass: green must be the second byte");
        Assert.Equal(255, grass[3]);

        byte[] sand = ColorBytes(BlockIds.Sand);
        Assert.True(sand[0] > sand[2], "sand: red must be the first byte, blue the third");
    }

    [Fact]
    public void Unknown_blocks_are_opaque_magenta() =>
        Assert.Equal(new byte[] { 255, 0, 255, 255 }, ColorBytes(ushort.MaxValue));

    // The color's bytes as they sit in a vertex in memory.
    private static byte[] ColorBytes(ushort blockId)
    {
        var vertex = new ChunkVertex { Color = BlockColors.Get(blockId) };
        return MemoryMarshal.AsBytes(new ReadOnlySpan<ChunkVertex>(ref vertex))[12..].ToArray();
    }
}

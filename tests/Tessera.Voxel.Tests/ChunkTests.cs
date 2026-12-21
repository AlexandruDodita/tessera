namespace Tessera.Voxel.Tests;

public class ChunkTests
{
    [Fact]
    public void Block_array_stays_under_the_large_object_heap_threshold() =>
        Assert.True(Chunk.Volume * sizeof(ushort) < 85_000);

    [Fact]
    public void Index_runs_x_fastest_then_z_then_y()
    {
        Assert.Equal(0, Chunk.Index(0, 0, 0));
        Assert.Equal(1, Chunk.Index(1, 0, 0));
        Assert.Equal(Chunk.Size, Chunk.Index(0, 0, 1));
        Assert.Equal(Chunk.Size * Chunk.Size, Chunk.Index(0, 1, 0));
        Assert.Equal(Chunk.Volume - 1, Chunk.Index(Chunk.Size - 1, Chunk.Size - 1, Chunk.Size - 1));
    }

    [Fact]
    public void Index_maps_every_cell_to_its_own_slot()
    {
        var seen = new bool[Chunk.Volume];
        for (int y = 0; y < Chunk.Size; y++)
            for (int z = 0; z < Chunk.Size; z++)
                for (int x = 0; x < Chunk.Size; x++)
                {
                    int i = Chunk.Index(x, y, z);
                    Assert.False(seen[i]);
                    seen[i] = true;
                }
    }

    [Fact]
    public void New_chunk_is_all_air()
    {
        var chunk = new Chunk();
        for (int y = 0; y < Chunk.Size; y++)
            for (int z = 0; z < Chunk.Size; z++)
                for (int x = 0; x < Chunk.Size; x++)
                    Assert.Equal(BlockIds.Air, chunk[x, y, z]);
    }

    [Fact]
    public void Set_block_reads_back_and_leaves_neighbours_alone()
    {
        var chunk = new Chunk();
        chunk[3, 4, 5] = BlockIds.Stone;
        chunk[31, 31, 31] = BlockIds.Sand;

        Assert.Equal(BlockIds.Stone, chunk[3, 4, 5]);
        Assert.Equal(BlockIds.Sand, chunk[31, 31, 31]);
        Assert.Equal(BlockIds.Air, chunk[2, 4, 5]);
        Assert.Equal(BlockIds.Air, chunk[3, 5, 5]);
        Assert.Equal(BlockIds.Air, chunk[3, 4, 6]);
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(Chunk.Size, 0, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, Chunk.Size, 0)]
    [InlineData(0, 0, -1)]
    [InlineData(0, 0, Chunk.Size)]
    public void Out_of_range_coordinates_throw(int x, int y, int z)
    {
        var chunk = new Chunk();
        Assert.Throws<ArgumentOutOfRangeException>(() => chunk[x, y, z]);
        Assert.Throws<ArgumentOutOfRangeException>(() => chunk[x, y, z] = BlockIds.Stone);
    }
}

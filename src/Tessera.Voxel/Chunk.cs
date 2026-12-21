namespace Tessera.Voxel;

/// <summary>
/// A 32x32x32 cube of block ids. The ushort[Volume] array is 64 KiB, deliberately under the
/// 85,000-byte threshold where .NET would put it on the large object heap.
/// </summary>
public sealed class Chunk
{
    public const int Size = 32;
    public const int Volume = Size * Size * Size;

    private readonly ushort[] _blocks = new ushort[Volume];

    /// <summary>Block id at chunk-local (x, y, z), each in 0..Size-1.</summary>
    public ushort this[int x, int y, int z]
    {
        get => _blocks[CheckedIndex(x, y, z)];
        set => _blocks[CheckedIndex(x, y, z)] = value;
    }

    /// <summary>Array index of (x, y, z): x varies fastest, then z, then y.</summary>
    public static int Index(int x, int y, int z) => (y * Size + z) * Size + x;

    private static int CheckedIndex(int x, int y, int z)
    {
        // The uint cast turns negative values into huge ones, so one comparison covers both ends.
        if ((uint)x >= Size || (uint)y >= Size || (uint)z >= Size)
            throw new ArgumentOutOfRangeException(null, $"({x}, {y}, {z}) is outside the chunk (0..{Size - 1} on each axis).");
        return Index(x, y, z);
    }
}

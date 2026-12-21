namespace Tessera.Common;

/// <summary>Position of a chunk, in chunks (world block coordinate / chunk size).</summary>
public readonly record struct ChunkPos(int X, int Y, int Z);

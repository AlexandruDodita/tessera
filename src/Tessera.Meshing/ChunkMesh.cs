namespace Tessera.Meshing;

/// <summary>Indexed triangle list for one chunk: every 3 indices form one triangle.</summary>
public sealed class ChunkMesh
{
    public List<ChunkVertex> Vertices { get; } = new();
    public List<uint> Indices { get; } = new();
}

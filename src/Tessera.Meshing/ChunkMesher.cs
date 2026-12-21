using Tessera.Voxel;

namespace Tessera.Meshing;

/// <summary>
/// Turns a chunk into triangles: one quad (4 vertices, 6 indices, counter-clockwise seen from
/// outside) per block face whose neighbour is Air or outside the chunk.
/// </summary>
public static class ChunkMesher
{
    public static ChunkMesh Build(Chunk chunk) => throw new NotImplementedException("Task 003: see docs/tasks/003-chunk-mesher.md");
}

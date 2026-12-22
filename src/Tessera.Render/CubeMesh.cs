using System.Numerics;
using Tessera.Meshing;

namespace Tessera.Render;

public static class CubeMesh
{
    private const uint Magenta = 0xFFFF00FF;

    // 4 corners per face, counter-clockwise seen from outside.
    private static readonly Vector3[] Corners =
    [
        new(1, 0, 1), new(1, 0, 0), new(1, 1, 0), new(1, 1, 1), // +X
        new(0, 0, 0), new(0, 0, 1), new(0, 1, 1), new(0, 1, 0), // -X
        new(0, 1, 1), new(1, 1, 1), new(1, 1, 0), new(0, 1, 0), // +Y
        new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(0, 0, 1), // -Y
        new(0, 0, 1), new(1, 0, 1), new(1, 1, 1), new(0, 1, 1), // +Z
        new(1, 0, 0), new(0, 0, 0), new(0, 1, 0), new(1, 1, 0), // -Z
    ];

    public static ChunkMesh Create()
    {
        var mesh = new ChunkMesh();

        foreach (var corner in Corners)
        {
            mesh.Vertices.Add(new ChunkVertex { Position = corner, Color = Magenta });
        }

        for (uint first = 0; first < Corners.Length; first += 4)
        {
            mesh.Indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }

        return mesh;
    }
}

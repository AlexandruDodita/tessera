using System.Globalization;
using System.Numerics;
using Tessera.Common;
using Tessera.Voxel;
using Tessera.World;
using Int3 = (int X, int Y, int Z);

namespace Tessera.Meshing.Tests;

/// <summary>
/// Task 003 (docs/tasks/003-chunk-mesher.md): run with scripts/task.sh 003. check.sh skips these
/// while the class carries the Task trait. Failure messages say in plain words what went wrong.
/// </summary>
[Trait("Task", "003")]
public class ChunkMesherTests
{
    private static readonly Int3[] Sides = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];

    public static TheoryData<string> Samples => ["demo terrain", "full", "random blocks"];

    [Fact]
    public void Empty_chunk_gives_an_empty_mesh()
    {
        var mesh = ChunkMesher.Build(new Chunk());
        if (mesh.Vertices.Count != 0 || mesh.Indices.Count != 0)
            Assert.Fail($"An all-air chunk has nothing to draw, so the mesh should be empty. Got {mesh.Vertices.Count} vertices and {mesh.Indices.Count} indices.");
    }

    [Fact]
    public void One_block_shows_all_six_faces()
    {
        var mesh = ChunkMesher.Build(ChunkWith((5, 6, 7)));
        if (mesh.Vertices.Count != 24 || mesh.Indices.Count != 36)
            Assert.Fail($"A block alone in the chunk shows all 6 faces: 6 x 4 = 24 vertices and 6 x 6 = 36 indices. Got {mesh.Vertices.Count} vertices and {mesh.Indices.Count} indices.");
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(5, 6, 7)]
    [InlineData(2, 30, 17)]
    [InlineData(31, 31, 31)]
    public void One_block_uses_exactly_its_eight_corners(int x, int y, int z)
    {
        var corners = new HashSet<Vector3>();
        for (int i = 0; i < 8; i++)
            corners.Add(new Vector3(x + (i & 1), y + (i >> 1 & 1), z + (i >> 2)));
        var used = ChunkMesher.Build(ChunkWith((x, y, z))).Vertices.Select(v => v.Position).ToHashSet();

        var unused = corners.Except(used).ToList();
        var strays = used.Except(corners).ToList();
        if (unused.Count > 0 || strays.Count > 0)
            Assert.Fail($"The block at ({x}, {y}, {z}) fills x {x}..{x + 1}, y {y}..{y + 1}, z {z}..{z + 1}. Every vertex should sit on one of its 8 corners, and every corner should be used. "
                + $"Corners never used: {List(unused)}. Positions that aren't corners: {List(strays)}.");
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 0, 1)]
    public void Touching_blocks_hide_the_faces_between_them(int dx, int dy, int dz)
    {
        var mesh = ChunkMesher.Build(ChunkWith((5, 6, 7), (5 + dx, 6 + dy, 7 + dz)));
        if (mesh.Indices.Count != 60)
            Assert.Fail($"The blocks at (5, 6, 7) and ({5 + dx}, {6 + dy}, {7 + dz}) touch, so the 2 faces pressed together can't be seen: 12 - 2 = 10 faces, 60 indices. "
                + $"Got {mesh.Indices.Count} indices ({mesh.Indices.Count / 6.0:0.#} faces).");
    }

    [Fact]
    public void Full_chunk_shows_only_its_outer_shell()
    {
        const int Expected = 6 * Chunk.Size * Chunk.Size;
        int faces = ChunkMesher.Build(Sample("full")).Indices.Count / 6;
        if (faces != Expected)
            Assert.Fail($"A completely full chunk only shows its outer shell: 6 sides x 32 x 32 = {Expected} faces. Got {faces}. "
                + "Faces between two solid blocks can't be seen and must be skipped; faces on the chunk's edge must be kept.");
    }

    [Theory]
    [InlineData(0, 9, 9, -1, 0, 0)]
    [InlineData(31, 9, 9, 1, 0, 0)]
    [InlineData(9, 0, 9, 0, -1, 0)]
    [InlineData(9, 31, 9, 0, 1, 0)]
    [InlineData(9, 9, 0, 0, 0, -1)]
    [InlineData(9, 9, 31, 0, 0, 1)]
    public void Blocks_on_the_chunk_edge_keep_their_outer_face(int x, int y, int z, int dx, int dy, int dz)
    {
        var mesh = ChunkMesher.Build(ChunkWith((x, y, z)));
        int axis = dx != 0 ? 0 : dy != 0 ? 1 : 2;
        int plane = dx + dy + dz > 0 ? Chunk.Size : 0;
        bool found = Enumerable.Range(0, mesh.Indices.Count / 6).Any(f => mesh.Indices.GetRange(6 * f, 6)
            .All(i => i < mesh.Vertices.Count && mesh.Vertices[(int)i].Position[axis] == plane));
        if (!found)
            Assert.Fail($"The block at ({x}, {y}, {z}) touches the chunk's edge. Past the edge counts as air, so its {SideName((dx, dy, dz))} face, "
                + $"on the plane {"XYZ"[axis]} = {plane}, must be drawn. The mesh has {mesh.Indices.Count / 6} faces, none of them there.");
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Every_index_points_at_a_vertex(string sample)
    {
        var mesh = ChunkMesher.Build(Sample(sample));
        for (int i = 0; i < mesh.Indices.Count; i++)
            if (mesh.Indices[i] >= mesh.Vertices.Count)
                Assert.Fail($"Index #{i} is {mesh.Indices[i]}, but there are only {mesh.Vertices.Count} vertices, numbered from 0. An index is a position in the Vertices list.");
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Positions_are_whole_numbers_inside_the_chunk(string sample)
    {
        var vertices = ChunkMesher.Build(Sample(sample)).Vertices;
        for (int i = 0; i < vertices.Count; i++)
        {
            var p = vertices[i].Position;
            if (p != Vector3.Round(p) || p != Vector3.Clamp(p, Vector3.Zero, new Vector3(Chunk.Size)))
                Assert.Fail($"Vertex #{i} is at {Fmt(p)}. Block corners are whole numbers from 0 to 32 (chunk-local, in blocks): block (x, y, z) spans x..x+1, y..y+1, z..z+1.");
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Every_six_indices_draw_one_square_face(string sample) => ReadFaces(ChunkMesher.Build(Sample(sample)));

    [Theory]
    [InlineData(5, 6, 7)]
    [InlineData(0, 0, 0)]
    [InlineData(31, 31, 31)]
    public void Triangles_wind_counter_clockwise_seen_from_outside(int x, int y, int z)
    {
        var mesh = ChunkMesher.Build(ChunkWith((x, y, z)));
        var centre = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
        for (int t = 0; t + 2 < mesh.Indices.Count; t += 3)
        {
            Vector3 p0 = mesh.Vertices[(int)mesh.Indices[t]].Position;
            Vector3 p1 = mesh.Vertices[(int)mesh.Indices[t + 1]].Position;
            Vector3 p2 = mesh.Vertices[(int)mesh.Indices[t + 2]].Position;
            string triangle = $"Triangle #{t / 3} ({Fmt(p0)}, {Fmt(p1)}, {Fmt(p2)})";
            var normal = Vector3.Cross(p1 - p0, p2 - p0);
            if (normal == Vector3.Zero)
                Assert.Fail($"{triangle} has its corners on one line (or repeated), so it has no area and draws nothing.");
            var outward = Outward((p0 + p1 + p2) / 3 - centre);
            if (!(Vector3.Distance(Vector3.Normalize(normal), outward) < 1e-4f))
                Assert.Fail($"{triangle} is on the block's {SideName(ToInt3(outward))} side but faces the wrong way: cross(v1 - v0, v2 - v0) = {Fmt(normal)}, while outward there is {Fmt(outward)}. "
                    + "Seen from outside the block, its corners must go counter-clockwise. Swapping any two of them flips the triangle.");
        }
    }

    [Fact]
    public void Faces_take_their_block_colour()
    {
        // Blocks at x = 2, 5, 8, ...: never touching, so every vertex is a corner of exactly one block.
        ushort[] ids = [BlockIds.Stone, BlockIds.Dirt, BlockIds.Grass, BlockIds.Sand, 99];
        var chunk = new Chunk();
        for (int i = 0; i < ids.Length; i++)
            chunk[2 + 3 * i, 4, 4] = ids[i];

        var vertices = ChunkMesher.Build(chunk).Vertices;
        for (int v = 0; v < vertices.Count; v++)
        {
            var p = vertices[v].Position;
            int offset = (int)MathF.Floor(p.X) - 2, block = offset / 3;
            if (offset < 0 || offset % 3 == 2 || block >= ids.Length)
                Assert.Fail($"Vertex #{v} at {Fmt(p)} is not a corner of any block in this chunk.");
            uint expected = BlockColors.Get(ids[block]), actual = vertices[v].Color;
            if (actual != expected)
                Assert.Fail($"Vertex #{v} at {Fmt(p)} is a corner of the {Name(ids[block])} block at ({2 + 3 * block}, 4, 4), "
                    + $"so its Color should be BlockColors.Get({ids[block]}) = 0x{expected:X8}. Got 0x{actual:X8}.");
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Faces_appear_exactly_where_a_block_meets_air(string sample)
    {
        var chunk = Sample(sample);
        var drawn = new HashSet<(Int3, Int3)>();
        foreach (var (number, block, side) in ReadFaces(ChunkMesher.Build(chunk)))
        {
            var front = Add(block, side);
            if (!IsSolid(chunk, block))
                Assert.Fail($"Face #{number} points {SideName(side)} away from {block}, but that cell is {What(chunk, block)}. A face belongs to the solid block behind it and points away from it. "
                    + "Either the face is in the wrong place, or its triangles are wound backwards so it points into its own block.");
            if (IsSolid(chunk, front))
                Assert.Fail($"Face #{number} is the {SideName(side)} face of the {What(chunk, block)} at {block}, but the {What(chunk, front)} at {front} covers it. "
                    + "A face between two solid blocks can't be seen, so skip it.");
            if (!drawn.Add((block, side)))
                Assert.Fail($"Face #{number}, the {SideName(side)} face of the block at {block}, is drawn more than once.");
        }

        var visible = VisibleFaces(chunk);
        var missing = visible.Where(f => !drawn.Contains(f)).ToList();
        if (missing.Count > 0)
        {
            var (block, side) = missing[0];
            Assert.Fail($"{missing.Count} of the {visible.Count} visible faces are missing, for example the {SideName(side)} face of the {What(chunk, block)} at {block}. "
                + $"On that side its neighbour is {What(chunk, Add(block, side))}, so the face can be seen.");
        }
    }

    // Splits the mesh into faces of 6 indices each. Fails with a plain description of the first face that
    // isn't a 1x1 square on a block side, made of two same-facing triangles that share its diagonal.
    private static List<(int Number, Int3 Block, Int3 Side)> ReadFaces(ChunkMesh mesh)
    {
        var (vertices, indices) = (mesh.Vertices, mesh.Indices);
        if (indices.Count % 6 != 0)
            Assert.Fail($"There are {indices.Count} indices, which isn't a multiple of 6. Every face is 2 triangles of 3 indices each.");
        int count = indices.Count / 6;
        if (vertices.Count != 4 * count)
            Assert.Fail($"{count} faces need 4 vertices each, {4 * count} in total, but there are {vertices.Count} vertices.");

        var faces = new List<(int, Int3, Int3)>(count);
        var owner = new int?[vertices.Count];
        for (int f = 0; f < count; f++)
        {
            var ids = indices.GetRange(6 * f, 6);
            string face = $"Face #{f} (indices {string.Join(", ", ids)})";
            if (ids.Any(i => i >= vertices.Count))
                Assert.Fail($"{face} uses a vertex number past the end of Vertices, which has {vertices.Count} vertices.");
            Vector3 P(int k) => vertices[(int)ids[k]].Position;

            var corners = ids.Distinct().Select(i => vertices[(int)i].Position).ToList();
            if (corners.Count != 4)
                Assert.Fail($"{face} uses {corners.Count} different vertices. A square face uses exactly 4: two triangles that share 2 of them.");
            foreach (uint i in ids.Distinct())
            {
                if (owner[i] is int earlier)
                    Assert.Fail($"{face} uses vertex {i}, which belongs to face #{earlier}. Every face gets its own 4 vertices, so its indices should point at the 4 vertices added for it.");
                owner[i] = f;
            }
            Vector3 min = corners.Aggregate(Vector3.Min), max = corners.Aggregate(Vector3.Max);
            float[] size = [max.X - min.X, max.Y - min.Y, max.Z - min.Z];
            Array.Sort(size);
            bool onBoxCorners = corners.All(c => (c.X == min.X || c.X == max.X) && (c.Y == min.Y || c.Y == max.Y) && (c.Z == min.Z || c.Z == max.Z));
            if (size is not [0f, 1f, 1f] || min != Vector3.Round(min) || !onBoxCorners || corners.Distinct().Count() != 4)
                Assert.Fail($"{face}: the corners {List(corners)} aren't the 4 corners of a 1 x 1 square lying on a block side.");

            if (ids.Take(3).Distinct().Count() != 3 || ids.Skip(3).Distinct().Count() != 3)
                Assert.Fail($"{face}: each triangle (first 3 indices, last 3 indices) must use 3 different vertices.");
            var shared = ids.Take(3).Intersect(ids.Skip(3)).Select(i => vertices[(int)i].Position).ToList();
            var edge = Vector3.Abs(shared[0] - shared[1]);
            if (edge.X + edge.Y + edge.Z != 2)
                Assert.Fail($"{face}: the two triangles share the edge {Fmt(shared[0])} to {Fmt(shared[1])}, which is a side of the square, not its diagonal. "
                    + "So they overlap and leave half the square empty.");

            var normal = Vector3.Cross(P(1) - P(0), P(2) - P(0));
            var other = Vector3.Cross(P(4) - P(3), P(5) - P(3));
            if (Vector3.Dot(normal, other) <= 0)
                Assert.Fail($"{face}: its two triangles face opposite ways (cross(v1 - v0, v2 - v0) is {Fmt(normal)} for the first, {Fmt(other)} for the second). "
                    + "Both must go counter-clockwise seen from outside.");

            // Both triangles span half the unit square, so the normal is 1 long and half of it steps into the block.
            faces.Add((f, ToInt3((min + max) / 2 - normal / 2), ToInt3(normal)));
        }
        return faces;
    }

    private static HashSet<(Int3, Int3)> VisibleFaces(Chunk chunk)
    {
        var faces = new HashSet<(Int3, Int3)>();
        for (int y = 0; y < Chunk.Size; y++)
            for (int z = 0; z < Chunk.Size; z++)
                for (int x = 0; x < Chunk.Size; x++)
                    foreach (var side in Sides)
                        if (IsSolid(chunk, (x, y, z)) && !IsSolid(chunk, Add((x, y, z), side)))
                            faces.Add(((x, y, z), side));
        return faces;
    }

    private static Chunk Sample(string name)
    {
        if (name == "demo terrain")
            return DemoTerrain.Generate(new ChunkPos(0, 0, 0));
        var random = new Random(2026);
        var chunk = new Chunk();
        for (int y = 0; y < Chunk.Size; y++)
            for (int z = 0; z < Chunk.Size; z++)
                for (int x = 0; x < Chunk.Size; x++)
                    chunk[x, y, z] = name == "full" ? BlockIds.Stone : random.Next(2) == 0 ? BlockIds.Air : (ushort)random.Next(1, 5);
        return chunk;
    }

    private static Chunk ChunkWith(params Int3[] stones)
    {
        var chunk = new Chunk();
        foreach (var (x, y, z) in stones)
            chunk[x, y, z] = BlockIds.Stone;
        return chunk;
    }

    private static bool Inside(Int3 c) => (uint)c.X < Chunk.Size && (uint)c.Y < Chunk.Size && (uint)c.Z < Chunk.Size;

    private static bool IsSolid(Chunk chunk, Int3 c) => Inside(c) && chunk[c.X, c.Y, c.Z] != BlockIds.Air;

    private static Int3 Add(Int3 a, Int3 b) => (a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    private static Int3 ToInt3(Vector3 v) => ((int)MathF.Floor(v.X), (int)MathF.Floor(v.Y), (int)MathF.Floor(v.Z));

    // Unit vector along d's largest component: the block side nearest to a point at offset d from the block centre.
    private static Vector3 Outward(Vector3 d)
    {
        var a = Vector3.Abs(d);
        return a.X >= a.Y && a.X >= a.Z ? new(MathF.Sign(d.X), 0, 0) : a.Y >= a.Z ? new(0, MathF.Sign(d.Y), 0) : new(0, 0, MathF.Sign(d.Z));
    }

    private static string What(Chunk chunk, Int3 c) =>
        !Inside(c) ? "outside the chunk (counts as air)" : chunk[c.X, c.Y, c.Z] == BlockIds.Air ? "air" : $"{Name(chunk[c.X, c.Y, c.Z])} block";

    private static string Name(ushort id) =>
        typeof(BlockIds).GetFields().FirstOrDefault(f => (ushort)f.GetRawConstantValue()! == id)?.Name ?? $"unknown (id {id})";

    private static string SideName(Int3 side) => side switch
    {
        (1, 0, 0) => "+X",
        (-1, 0, 0) => "-X",
        (0, 1, 0) => "+Y (top)",
        (0, -1, 0) => "-Y (bottom)",
        (0, 0, 1) => "+Z",
        (0, 0, -1) => "-Z",
        _ => side.ToString(),
    };

    private static string Fmt(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"({v.X}, {v.Y}, {v.Z})");

    private static string List(IEnumerable<Vector3> points) => points.Any() ? string.Join(", ", points.Select(Fmt)) : "none";
}

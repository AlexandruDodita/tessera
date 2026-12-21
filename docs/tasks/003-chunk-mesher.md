# Task 003: The chunk mesher

**Goal:** turn the demo chunk into triangles and draw it with your Task 002 renderer. The magenta cube of shame finally gets to retire.

A chunk is just 32 x 32 x 32 numbers. The GPU has no idea what a block is; it only draws triangles. The mesher is the translator in between: for every block side you can actually see, it emits one square (two triangles). Sides that touch another block get skipped, which is why a completely full chunk needs 6,144 faces instead of 196,608.

## What you're given

| Piece | Where | What it does |
|---|---|---|
| `Chunk` | [`src/Tessera.Voxel/Chunk.cs`](../../src/Tessera.Voxel/Chunk.cs) | 32³ block ids. `chunk[x, y, z]` reads one; it throws if a coordinate is outside 0..31. |
| `BlockIds` | [`src/Tessera.Voxel/BlockIds.cs`](../../src/Tessera.Voxel/BlockIds.cs) | `Air = 0`, then Stone, Dirt, Grass, Sand. |
| `DemoTerrain.Generate(pos)` | [`src/Tessera.World/DemoTerrain.cs`](../../src/Tessera.World/DemoTerrain.cs) | A hand-made test chunk: rolling ground, a stone ball and an arch with an overhang. |
| `ChunkVertex` | [`src/Tessera.Meshing/ChunkVertex.cs`](../../src/Tessera.Meshing/ChunkVertex.cs) | One vertex, 16 bytes: `Vector3 Position` + `uint Color` (RGBA8). |
| `ChunkMesh` | [`src/Tessera.Meshing/ChunkMesh.cs`](../../src/Tessera.Meshing/ChunkMesh.cs) | The output: a `Vertices` list and an `Indices` list. |
| `BlockColors.Get(id)` | [`src/Tessera.Meshing/BlockColors.cs`](../../src/Tessera.Meshing/BlockColors.cs) | The colour for a block id, already packed for `ChunkVertex.Color`. |

## What you write

`ChunkMesher.Build(Chunk chunk)` in [`src/Tessera.Meshing/ChunkMesher.cs`](../../src/Tessera.Meshing/ChunkMesher.cs). Right now it throws `NotImplementedException`. Then, in the app, swap the cube's vertex and index data for `ChunkMesher.Build(DemoTerrain.Generate(new ChunkPos(0, 0, 0)))`.

## The rules

1. **Coordinates.** Chunk-local and measured in blocks: right-handed, +Y up. Block `(x, y, z)` fills the box from `(x, y, z)` to `(x+1, y+1, z+1)`. So every vertex position is a whole number from 0 to 32.
2. **Which faces.** A block side gets a face only if the neighbour on that side is Air, or lies outside the chunk (outside counts as air for now). Air blocks get no faces at all.
3. **4 vertices + 6 indices per face.** Each face adds its own 4 corner vertices (no sharing with other faces) and 6 indices: two triangles that share the square's diagonal. An index is a position in the `Vertices` list.
4. **Counter-clockwise, seen from outside.** Look at the face from outside the block: each triangle's corners go counter-clockwise. Equivalently, `cross(v1 - v0, v2 - v0)` points out of the block. This matters because the pipeline has back-face culling on: the GPU throws away any triangle that shows up clockwise on screen. Think of a theatre set where only the painted fronts are ever drawn. Get the order backwards and that face vanishes from outside, while from inside the block it shows. Spooky.
5. **Colours.** All 4 vertices of a face get `BlockColors.Get(id)` of the block the face belongs to.

Here's one face, the +Z one, worked out:

![The +Z face of a block: corners v0 to v3 counter-clockwise seen from outside, split into two triangles along the v0-v2 diagonal](img/003-face-winding.png)

The other five sides follow the same idea; working them out is the fun part. (Diagram source: [`tools/py/face_winding.py`](../../tools/py/face_winding.py).)

## Running the tests

```bash
scripts/task.sh 003
```

It works from any folder and runs only this task's tests (they carry `[Trait("Task", "003")]`, and `scripts/check.sh` skips them while the task is open). Each test prints `PASS` or `FAIL`, and each failure says in plain words what went wrong, e.g.:

```
FAIL  Touching_blocks_hide_the_faces_between_them(dx: 1, dy: 0, dz: 0)
      The blocks at (5, 6, 7) and (6, 6, 7) touch, so the 2 faces pressed together can't be seen: 12 - 2 = 10 faces, 60 indices. Got 72 indices (12 faces).
```

In VS Code, **Terminal → Run Task…** has an entry for the task tests that runs this same script.

The tests live in [`tests/Tessera.Meshing.Tests/ChunkMesherTests.cs`](../../tests/Tessera.Meshing.Tests/ChunkMesherTests.cs) if you want to see exactly what they check. They start small (an empty chunk, one block, two touching blocks), then check every face of the demo chunk, a full chunk and a random one.

## Hints

Open them only as far as you need. They go from gentle to concrete.

<details>
<summary>1. Where do I even start?</summary>

Three nested loops over all 32³ cells. Skip air. For every solid block, look at its 6 neighbours: one step along +X, -X, +Y, -Y, +Z and -Z. Each neighbour that isn't solid means one face.

Get the single-block tests passing first (`One_block_...`). Everything else builds on them.
</details>

<details>
<summary>2. The neighbour lookup crashes at the chunk edge</summary>

That's the indexer protecting you: `chunk[32, 5, 5]` throws on purpose. Write a tiny helper, something like "is the cell at (x, y, z) solid?", that answers "no" for anything outside 0..31 before it touches the indexer. `Chunk.cs` has a neat one-comparison bounds check you can borrow.
</details>

<details>
<summary>3. Six sides without six copies of the same code</summary>

Put the sides in a small table: for each side, the neighbour offset (like `(1, 0, 0)`) and the face's 4 corner offsets relative to the block's `(x, y, z)` (each 0 or 1 per axis). Then one loop over the table handles all six sides, and a mistake in one side is easy to spot.
</details>

<details>
<summary>4. Getting the corner order right</summary>

Right-hand rule: curl the fingers of your right hand along v0 → v1 → v2. Your thumb is the normal, and it must point out of the block.

Or stand outside the face and look at it, as in the right half of the diagram. Write down the corners in counter-clockwise order, starting anywhere. Two tricks:
- The -Z face is the same square as +Z seen from behind, so its order is flipped.
- For the X sides, picture standing at +X and looking back at the block: +Y is still up, but +Z is now on your *left*.

If one side comes out wrong, the winding test names the side and the triangle. Swap two corners and you're done.
</details>

<details>
<summary>5. The indices</summary>

Before adding a face's 4 vertices, remember `first = (uint)mesh.Vertices.Count`. The face's 6 indices are then `first + 0, 1, 2` and `first + 0, 2, 3`: two triangles sharing the v0–v2 diagonal, as in the diagram.
</details>

<details>
<summary>6. Getting it on screen</summary>

- The demo chunk has 5168 visible faces, so 20,672 vertices (16 bytes each) and 31,008 indices. Size the GPU buffers and the transfer buffer from the mesh, not from the cube's fixed numbers.
- `CollectionsMarshal.AsSpan(mesh.Vertices)` gives you a `Span<ChunkVertex>` over the list's own memory, ready to copy into the mapped transfer buffer. Same for `Indices`.
- Indices are `uint`: bind the index buffer with `SDL_GPU_INDEXELEMENTSIZE_32BIT`, and draw `mesh.Indices.Count` indices.
- Vertex layout, stride 16: position as `SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3` at offset 0, colour as `SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM` at offset 12 (it reaches the shader as a float4 from 0 to 1). If your cube already used `ChunkVertex`, nothing changes here.
- The chunk is 32 blocks wide and the cube was 1. It spans 0..32 on every axis, with the ground around y = 10..17. Back the camera off, e.g. to (16, 30, 70) looking at (16, 14, 16). The per-draw offset is still "chunk origin minus camera position"; chunk (0, 0, 0) starts at the world origin.
- The arch's bridge has faces on its underside at y = 19. You only see them from below, e.g. with the camera at (8, 16, 50) looking at (8, 19, 23).
</details>

<details>
<summary>7. Tests pass but the screen looks inside out</summary>

If you see the far walls and the ground from below, the GPU is culling the wrong side. Since the tests already prove the mesh is counter-clockwise from outside, look at the pipeline: front face set to counter-clockwise, cull mode back. Also check the projection matrix: one that flips handedness flips every triangle's winding on screen too.
</details>

## Not in scope (yet)

- Neighbouring chunks. The chunk edge counts as air, so a chunk draws walls along its borders. That gets fixed once there's more than one chunk.
- Greedy meshing (merging faces into bigger rectangles), textures, ambient occlusion. Later, and only if profiling asks for it.

## Done when

- `scripts/task.sh 003` shows all tests passing.
- `scripts/run.sh` shows the demo chunk where the cube used to be: grass and sand on top, dirt and stone on the sides, the stone ball, and the arch. Peek under the arch from a low camera: its underside is there too.
- You've removed `[Trait("Task", "003")]` from `ChunkMesherTests`, so the tests join the normal gate, and `scripts/check.sh` passes.

## After this

Task 004: a first noise generator in `Tessera.World`, so the terrain stops being hand-made shapes and starts looking like a place. Brief coming.

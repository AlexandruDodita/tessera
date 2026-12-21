# Voxel worlds beyond the unit-cube grid

*Researched 2026-12-21 (light research). Confidence tags: see [README](README.md#conventions).*

How existing games and engines get "rounder" voxel building than Minecraft's 1 m cubes: sub-block micro-voxels, smooth isosurface terrain, shape catalogues, fine unified grids and free-transform sub-grids. It also covers the data structures behind them, the pitfalls, and three candidate architectures for Tessera.

## Key takeaways for Tessera

- **Build the skeleton on 1 m cells, then add detail inside a cell.** Each cell holds a full block, a catalogue shape in one of 24 orientations, or a sparse 16³ micro-voxel payload (as Vintage Story and Chisels & Bits do). Lighting, collision, netcode and Litematica-style schematics all stay simple. [opinion]
- **Give every grid a transform from day one, with the world as grid #0.** Rotated or offset builds and Create-style contraptions then become an added feature, not a rewrite. Space Engineers, Teardown, Create and Valkyrien Skies all treat moving or rotated structures as separate grids. [opinion]
- **Fine detail must be stored sparsely.** Subdividing to 1/16 multiplies the cell count by 4,096 (arithmetic), so micro-voxels can only live where a player has used them: per-cell payloads, palettes, or sparse 8³ bitmap chunks.
- **Send edits as deterministic commands and sync moving bodies as state.** Teardown never sends voxel data over the network ([80.lv](https://80.lv/articles/teardown-developer-breaks-down-multiplayer-and-voxel-destruction-tech)). Create's 1 MiB contraption sync cap ([source](https://raw.githubusercontent.com/Creators-of-Create/Create/mc1.20.1/dev/src/main/java/com/simibubi/create/content/contraptions/data/ContraptionSyncLimiting.java)) shows what happens when a whole structure is shipped as one blob.
- **Grid-vs-grid collision and joints are the hardest part of off-grid building.** Space Engineers still fights subgrid physics instability ("Clang"). Plan the physics approach early, and only allow two grids to merge when their cells line up exactly (Space Engineers' rule). [opinion]
- **Flood-fill light assumes full, axis-aligned cells.** Micro-voxels and rotated grids break it. Teardown and Gustafsson's newer engine use ray tracing instead. Expect to need light probes or ray tracing once rotated grids exist. [opinion]
- **Smooth SDF terrain (Transvoxel and similar) is a second meshing system.** It leaves seams where it meets cube blocks and fits schematics badly. Add it only if organic terrain is a must-have. [opinion]
- **Placement UX already has proven patterns to borrow:** size-adaptive snapping with fine nudge steps (SE2), a placement grid separate from the scale step (Avorion), a grid size chosen per action (LittleTiles), and face-adhesion previews (Enshrouded).

## 1. Sub-block (micro-voxel) detail on a coarse grid

| Game or mod | Sub-cell resolution | Storage | Notes |
|---|---|---|---|
| Vintage Story chisel | 16×16×16 per block ([wiki](https://wiki.vintagestory.at/Special:MyLanguage/Chisel)); 32³ with the Chisel32 mod ([mod](https://mods.vintagestory.at/eternalschisel32)) | A per-block block entity (`BlockEntityChisel` in `BEChisel.cs`, `SetVoxel(pos, add, materialId)`), inferred from a crash trace on a mod page ([mod](https://mods.vintagestory.at/show/mod/31566)) [community] | Off unless the "Microblock chiseling" world setting is on ([wiki](https://wiki.vintagestory.at/Special:MyLanguage/Chisel)) |
| Chisels & Bits (Minecraft) | 16³ = 4,096 bits per block ([FTB wiki](https://ftb.fandom.com/wiki/Chisels_%26_Bits)) [community] | Not researched | Builds listed up to MC 26.1.x ([9minecraft](https://www.9minecraft.net/chisels-bits-mod/wiki/)) [community] |
| LittleTiles (Minecraft) | Grid chosen from 1/1 down to 1/64 ([9minecraft](https://www.9minecraft.net/littletiles-mod/wiki/)) [community]. The official page says tiles can be "4096 (or even more) times smaller" than a block ([Modrinth](https://modrinth.com/mod/littletiles)) | Not researched | Forge and NeoForge, MC 1.19.4 to 1.21.1 ([Modrinth](https://modrinth.com/mod/littletiles)). Must be installed on both client and server ([Modrinth](https://modrinth.com/mod/littletiles/version/1.6.0-pre209)) |
| Teardown | About 10 cm voxels everywhere, inspired by MagicaVoxel ([SE Daily transcript](https://softwareengineeringdaily.com/wp-content/uploads/2024/12/SED1772-Teardown.txt)) | One dense voxel volume per object (see §3) | No coarse grid at all |
| Enshrouded | Unknown [unverified] | Custom "Holistic Engine" built for a sculptable voxel world ([MeinMMO](https://mein-mmo.de/en/enshrouded-dcp-interview-antony-christoulakis,1475032)) | Mixes small voxels with prefabs. Shows which face a new voxel will stick to ([hostedgg](https://hostedgg.com/wiki/enshrouded/building)) [community] |

## 2. Smooth (isosurface) voxels

### Meshing algorithms

- **Transvoxel** (Eric Lengyel) is marching cubes plus special transition cells, so meshes at different LOD levels meet without cracks ([docs.rs transvoxel](https://docs.rs/crate/transvoxel/2.0.0/source/README.md)).
- **Surface nets and dual contouring** need their own seam stitching between LODs. Practitioners call Transvoxel the only "100%" LOD answer ([gamedev.net](https://gamedev.net/forums/topic/719387-surface-nets-lod-chunk-structure)) [community].
- **Dual contouring on an octree** carries a lot of overhead on large surfaces ([RWTH paper](https://animation.rwth-aachen.de/media/papers/2015-CGF-IsosurfaceExtraction.pdf)).

### Engines and games

**Zylann Voxel Tools (Godot)** offers blocky meshing with baked AO, plus smooth Transvoxel terrain with LOD ([GitHub](https://github.com/Zylann/godot_voxel)). Its smooth-terrain docs ([docs](https://voxel-tools.readthedocs.io/en/latest/smooth_terrain/)) note:

- The SDF is quantized to 16 bits by default. 8 bits causes blockiness at high LODs.
- Texturing is triplanar because there are no UVs. The "Mixel4" format blends up to 4 textures per voxel.
- The octree streamer supports only one viewer. The clipbox streamer supports several.
- Small seam steps between LODs still show.
- Releases have no separate schedule. They follow Godot's version numbers and are tagged, most recently `v1.7` on 2026-08-20 ([changelog](https://voxel-tools.readthedocs.io/en/latest/changelog/)).

**Voxel Plugin 2 (Unreal Engine 5)** was announced for early 2025 with runtime Nanite, Lumen and sculpting, and is incompatible with 1.x assets ([80.lv](https://80.lv/articles/voxel-plugin-2-for-unreal-engine-5-announced/)). In December 2026 its docs list `2.0p8` as the latest version, labelled "v2 (beta)", and say it is "actively being developed and can be buggy at times" ([docs](https://docs.voxelplugin.com/)).

**7 Days to Die** switched terrain to "diamond shaped" voxels when it added smoothing, and smooths terrain next to cube blocks to close gaps ([TFP forum](https://community.thefunpimps.com/threads/block-density.4719)) [community].

**Astroneer and Deep Rock Galactic** are both voxel-based and destructible on Unreal Engine 4 ([IGF](https://igf.com/astroneer), [PCGamesN](https://www.pcgamesn.com/deep-rock-galactic/deep-rock-galactic-unreal-engine-4)). Whether they use marching cubes or CSG is only community guesswork [unverified].

## 3. Multiple free-transform grids

| Game or mod | Grid model | How separate grids work | Known problems |
|---|---|---|---|
| Space Engineers 1 | Large grid 2.5 m, small grid 0.5 m ([fandom](https://spaceengineers.fandom.com/wiki/Blocks)) [community] | Rotors and hinges create subgrids: separate bodies joined by mechanical parts [community]. A merge fails if two blocks would land in the same cell of the merged grid ([Steam](https://steamcommunity.com/app/244850/discussions/0/2243301553218556336)) [community] | Subgrid physics instability ("Clang") is a long-running problem ([support](https://support.keenswh.com/spaceengineers/pc/topic/connector-rotor-merge-block)) |
| Space Engineers 2 | One 25 cm unified grid for all block sizes (see §4) | Early Access since 27 January 2025, planned to last about three years, to the end of 2027 ([Steam](https://store.steampowered.com/app/1133870/Space_Engineers_2/)) | |
| Teardown | Every object is its own dense 3D voxel texture with an oriented bounding box ([breakdown](https://juandiegomontoya.github.io/teardown_breakdown.html)) [community] | Objects move freely. Renderer in §5 | |
| Create (Minecraft) | Contraptions are turned into entities and synced to clients | Sync is capped by the clientbound custom payload limit: `SIZE_LIMIT = 1_048_576` bytes minus a 20,000-byte buffer. Mods that raise packet limits raise it. An oversized contraption is written as `null` so the client can detect the failure ([source](https://raw.githubusercontent.com/Creators-of-Create/Create/mc1.20.1/dev/src/main/java/com/simibubi/create/content/contraptions/data/ContraptionSyncLimiting.java)). Collision is handled by `ContraptionCollider` ([source tree](https://github.com/Creators-of-Create/Create/tree/mc1.20.1/dev/src/main/java/com/simibubi/create/content/contraptions)) | Contraptions that fail to sync reportedly have no collision [unverified]. OBB collision (`ContinuousOBBCollider`) reportedly has null-axis crash cases [unverified]. Contraption sync has caused server crashes ([issue #4761](https://github.com/Creators-of-Create/Create/issues/4761), Create 0.5.0i, MC 1.19.2) |
| Valkyrien Skies 2 (Minecraft) | Ships are separate physics bodies | An unofficial port offers swappable Krunch, PhysX or Jolt physics backends ([Modrinth](https://modrinth.com/mod/valkyrien-skies-unnof-port)). The official repo is at `2.5.0-beta.3` on a 1.20.1 branch ([GitHub](https://github.com/ValkyrienSkies/Valkyrien-Skies-2)) | "Shipyard" storage, where ship blocks live in a far-off region of the world, is background knowledge only [unverified] |
| Avorion | Blocks stretch freely on 3 axes, smallest step 10 cm | The placement grid is separate from the scale step, and the grid can be turned off ([old wiki revision](https://avorion.fandom.com/wiki/Build?oldid=6179)) [community] | |
| Stormworks | Pasted sections become independent sub-objects until merged with a tool ([Steam](https://steamcommunity.com/app/573090/discussions/0/2958292387826970714)) [community] | | |

Scrap Mechanic and Medieval Engineers were not researched [unverified].

## 4. Shape catalogues and fine unified grids

- **7 Days to Die:** players pick a block's shape from a radial menu (hold Reload, then Shape) ([Sportskeeda](https://www.sportskeeda.com/esports/7-days-die-how-change-block-shapes)). Alpha 20 added "hundreds" of shapes ([A20 notes](https://7d2d.net/7d2dgamepedia/GameFeatures_Alpha20ReleaseNotes)) [community]. A total of about 1,200 shapes is a community claim [unverified].
- **Space Engineers 2 unified grid (VRAGE3, announced November 2024):** one 25 cm grid holds blocks of 25 cm, 0.5 m, 2.5 m and larger, with no upper bound ([Keen](https://spaceengineersgame.com/vrage3-25cm-unified-grid-system)).
  - Slopes use 25 cm precision, so a 2.5 m slope fills only half its cube.
  - Snapping adapts to block size and can be fine-tuned in 25 cm steps.
  - Parallax materials give rounded-looking bevels.
- **Hytale** (Early Access since 13 January 2026, Update 8 out in December 2026 ([news](https://hytale.com/news))): a block is drawn as a cube, a custom model (made in Blockbench from cubes and quads only), or a cross-shaped plant ([modding docs](https://nevesb.github.io/hytale-modding-docs/tutorials/beginner/create-a-block) [community], [PCGamesN](https://www.pcgamesn.com/hytale/entity-tool)).

## 5. Data structures and rendering

### Storage formats

| Structure | Memory cost | Editing | Source |
|---|---|---|---|
| Minecraft palette section (16³ = 4,096 entries) | 0 bits per entry if uniform. 1–4 bits (linear palette) or 5–8 bits (hash palette). From 9 bits up, global IDs are stored directly (about 15 bits) | Cheap | [protocol ref](https://voidminecraft.github.io/VoidMC/reference/protocol-specs/v26.1.2/chunks.html) [community] |
| Sparse voxel DAG (SVDAG) | Geometry can drop to about 0.08 bits per voxel on static scenes. Per-voxel colour (3 bytes uncompressed) wipes out most of the gain unless attributes are compressed separately | Hard. GPU SVDAG editing was still a research topic in a 2025 Delft dissertation [unverified] | [Chalmers thesis](https://research.chalmers.se/publication/502709/file/502709_Fulltext.pdf), [TU Delft](https://publications.graphics.tudelft.nl/rails/active_storage/blobs/redirect/eyJfcmFpbHMiOnsibWVzc2FnZSI6IkJBaHBBZ1lIIiwiZXhwIjpudWxsLCJwdXIiOiJibG9iX2lkIn19--2e1f63f3ce91627634b1d7d02b179d60743f751f/voxel_compression.pdf) |
| Sparse 64-tree (4³ children plus a 64-bit mask per node) | About 0.19 bytes per voxel when fully populated. On the Bistro scene, 0.62 bytes per voxel against 1.02 for ESVO | "Quite a bit more complicated", so the author suggests many small trees under a top-level grid | [guide](https://dubiousconst282.github.io/2024/10/03/voxel-ray-tracing) |
| Sparse 8×8×8 chunks tracked by a 3D bitmap | Not measured | Not described | Gustafsson's new engine ([Voxagon](https://blog.voxagon.se/2024/12/29/year-summary.html)) |
| Brickmap | Not measured | Not described | Example: a CUDA path tracer ([BrickMap](https://relatedrepos.com/gh/stijnherfst/BrickMap)) [community] |
| Dense volume per object | Grows with object size | Direct writes | Teardown ([breakdown](https://juandiegomontoya.github.io/teardown_breakdown.html)) [community] |

### Meshing

**Binary greedy meshing** works on 62³ chunks padded to 64³ and takes about 74 µs single-threaded on a Ryzen 3800X ([repo](https://github.com/cgerikj/binary-greedy-meshing)). Ports report 50–200 µs ([docs.rs](https://docs.rs/crate/binary-greedy-meshing/0.5.2/source/README.md)).

### Renderers that skip meshing

**Teardown** ([breakdown](https://juandiegomontoya.github.io/teardown_breakdown.html)) [community]:

- It rasterizes each object's bounding box and ray-marches the voxels (DDA) in the fragment shader, on OpenGL 3.3.
- A world "shadow volume" of 1252×128×1252 texels (2×2×2 voxels per byte) takes more than 200 MB.
- Lighting depends on ray tracing; the world goes black if it is turned off ([TechRadar](https://www.techradar.com/gaming/consoles-pc/ray-tracing-is-so-crucial-to-teardown-that-the-world-goes-black-if-you-turn-it-off)).

**Dennis Gustafsson's new engine (December 2024)** ([Voxagon](https://blog.voxagon.se/2024/12/29/year-summary.html)):

- Storage is sparse 8×8×8 chunks tracked by a 3D bitmap.
- Rendering is a hardware ray-traced path tracer (Vulkan, intersection shaders, DLSS Ray Reconstruction) with no shadow volume.
- Physics uses substepping ("Temporal Gauss-Seidel").

**gvox** is an MIT-licensed C++ voxel engine and format, last updated July 2025 ([relatedrepos](https://relatedrepos.com/gh/GabeRundlett/gvox)) [community]. No verifiable 2025–26 details were found for John Lin's or Douglas Dwyer's voxel engines [unverified].

## 6. Pitfalls of off-grid voxels

- **Memory.** Detail grows with the cube of resolution. At 1/16 resolution a 1 m cell holds 4,096 sub-cells, so a 16 m section holds about 16.7 million (arithmetic). Only sparse or per-cell storage works: Vintage Story's block entities, 8³ bitmap chunks, palettes.
- **Multiplayer.** Teardown never sends voxel data ([80.lv, 17 March 2026](https://80.lv/articles/teardown-developer-breaks-down-multiplayer-and-voxel-destruction-tech)):
  - Destruction goes out as commands that every machine applies "in exactly the same way and order".
  - Physics uses traditional state synchronization.
  - Late joiners receive a queue of past events and replay it while joining.
  - Join-in-progress is turned off after "a lot of changes", because joining "would take forever".
  - Create hits the payload cap described in §3.
- **Collision.** Grid-to-grid contacts are fragile (Create crash reports, Space Engineers "Clang"). Merging only works when grids line up cell for cell (Space Engineers merge rule).
- **Lighting.** Minecraft-style flood-fill light assumes full cells, and micro or rotated geometry breaks it. Teardown and Gustafsson's new engine use ray tracing instead. Smooth meshes need triplanar texturing and blended materials (Voxel Tools, §2).
- **Placement UX.** Fixes seen so far: size-adaptive snapping with fine nudge steps (SE2), separate placement and scale grids (Avorion), a grid size chosen per action (LittleTiles), and face-adhesion previews (Enshrouded).
- **Seams.** Smooth terrain next to cube blocks leaves gaps (7 Days to Die), and LOD boundaries crack without Transvoxel.

## 7. Trade-offs by approach

All ratings in this table are judgements drawn from the sections above. [opinion]

| Approach | Roundness | Memory | Collision and physics | Netcode | Lighting | Schematic and printer tooling | Complexity |
|---|---|---|---|---|---|---|---|
| 1 m grid plus shape catalogue (7DTD, SE armour) | Low to medium | Very low | Trivial | Trivial | Flood-fill works | Trivial | Low |
| Per-cell micro-voxels (Vintage Story, Chisels & Bits, LittleTiles) | Medium, within a cell | Low if sparse, explodes if used everywhere | Per-cell AABB sets | Small diffs | Needs per-cell masks | Easy (grid-aligned) | Medium |
| Fine unified grid with multi-size blocks (SE2, 25 cm) | Medium (offsets, not rotations) | 64× the cells of a 1 m grid at 25 cm | Easy | Easy | Works | Easy | Medium |
| Smooth SDF terrain (Transvoxel, Voxel Plugin) | High (organic) | Medium | Mesh colliders, re-baked on edit | Send edit operations | Normal rasterization | Awkward for builds | Medium to high |
| Free-transform sub-grids (SE, Teardown, Create, VS2) | High (any angle) | Per object | Hard (grid-vs-grid contacts, joints) | Hard (state sync and determinism) | Ray tracing helps | Each grid is a schematic | High |
| Tiny voxels everywhere plus ray tracing (Teardown, new Voxagon engine) | High | High; needs sparse storage and GPU | Custom engine | Command replay | Requires ray tracing | Fine | Very high |

## 8. Candidate architectures for Tessera

These are proposals, not established facts. [opinion]

### A. "Minecraft plus microblocks plus shapes" (safest)

The world is 1 m cells in palette-compressed 32³ chunks. Each cell holds one of three things: a full block, a shape ID from a catalogue in one of 24 orientations, or a sparse 16³ micro-voxel payload stored like a block entity.

- **Pros:**
  - Flood-fill lighting, AABB collision and diff-based netcode all stay simple.
  - Litematica-style schematics and a printer map onto it one to one.
  - Greedy meshing (around 100 µs per chunk, §5) is fast enough to render it.
- **Cons:** roundness stops at cell boundaries, and nothing rotates freely.

### B. "A plus free-transform sub-grids" (recommended target)

The static world is built as in A. Builds, contraptions and vehicles are separate voxel grids, each with its own chunk store and a position-plus-quaternion transform. A grid can be anchored into the world at any angle (rotated or offset builds), or it can move as a Create- or VS2-style contraption.

- **Pros:**
  - Off-grid placement and Create-style machines are part of the design from day one.
  - A grid doubles as a schematic.
  - Two grids merge only when they line up cell for cell (Space Engineers rule).
- **Cons:**
  - Grid-vs-grid collision and joints are hard.
  - Moving grids need state-synced physics, while world edits can go out as deterministic commands (Teardown's split).
  - Lighting across rotated grids pushes toward light probes or ray tracing.

### C. "Fine unified grid plus smooth terrain" (SE2 plus Enshrouded flavour)

A 25 cm (or 1/8 m) base grid with multi-size blocks and 25 cm-precision shapes, plus a separate SDF/Transvoxel terrain layer.

- **Pros:** organic terrain, and offsets without rotation maths.
- **Cons:**
  - Up to 64× the cell count, so sparse 8³ bitmap chunks are required.
  - Two meshing systems.
  - Seams where blocks meet terrain.
  - Schematic tooling gets harder.

### Suggested path

Build A as the skeleton, but give every grid a transform field from the start (the world is grid #0), so B becomes an additive step later. Store chunks as sparse bricks (8³ or 16³ with a palette) so a GPU ray-traced renderer stays possible later. Send edits as commands and sync moving bodies as state. [opinion]

## Open questions and unverified claims

**Not verified in this pass:**

- Enshrouded's voxel size.
- The terrain methods in Astroneer and Deep Rock Galactic (marching cubes, CSG or other).
- Valkyrien Skies 2 "shipyard" storage. The official README does not describe it.
- Create: whether contraptions that fail to sync lose collision, and the reported null-axis crash in `ContinuousOBBCollider`.
- LittleTiles' grid range of 1/1 to 1/64. Only a third-party wiki states it.
- Chisels & Bits builds for MC 26.1.x. Only a third-party listing states it.
- The 7 Days to Die total of about 1,200 shapes.
- Vintage Story's `BlockEntityChisel` internals, inferred from a crash trace.
- Whether Voxel Plugin 2 has left beta, and whether Nanite and Lumen support shipped as announced.
- The 2025 Delft dissertation on GPU SVDAG editing (no direct link found).
- Recent work by John Lin and Douglas Dwyer, and gvox's current status.
- Internals of Stormworks, Scrap Mechanic and Medieval Engineers.

**Open design questions for Tessera:**

- What micro-voxel resolution: 16³ like Vintage Story and Chisels & Bits, or finer?
- Is organic (smooth) terrain a must-have, or are cube terrain plus a shape catalogue enough?
- How should light work across rotated grids: probes, ray tracing, or a simplified approximation?
- Which physics engine handles grid-vs-grid collision and joints? See [02-platform-and-backend.md](02-platform-and-backend.md).
- How should an off-grid (rotated) build be represented in schematics and in a printer-style tool? See [03-tooling-inspiration.md](03-tooling-inspiration.md).

## See also

- [02-platform-and-backend.md](02-platform-and-backend.md): engine, platform and backend options, including physics and voxel plugins.
- [03-tooling-inspiration.md](03-tooling-inspiration.md): building and automation tooling (Create, Litematica, editors, other games).
- [04-scope-and-skeleton.md](04-scope-and-skeleton.md): scope lessons, skeleton architecture, milestone ladder, risks.
- [05-runtime-memory-and-lod.md](05-runtime-memory-and-lod.md): runtime memory, chunk streaming, rendering and far LOD.
- [06-world-storage.md](06-world-storage.md): on-disk world size and persistence.
- [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md): coordinates, determinism, performance budgets, profiling.
- [README.md](README.md): index and tag conventions.

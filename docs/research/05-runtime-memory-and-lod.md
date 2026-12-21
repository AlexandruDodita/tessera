# Runtime memory, streaming and far LOD

*Researched 2026-12-21, fact-checked the same day. Confidence tags: see [README](README.md#conventions).*

How shipped voxel games and mods keep an infinite world small and fast while it runs: chunk generation and streaming throughput, the in-RAM voxel layout, mesh and VRAM cost, far-distance LOD and simulation cost. It ends with how these ideas map to a C# / .NET engine and a proposed layout for Tessera. On-disk formats are covered in [06-world-storage.md](06-world-storage.md); the single RAM/VRAM budget sheet is in [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md#budgets).

Most figures come from mod authors, game developers or forum posts, and many are self-reported; that is said next to each one. Lines tagged [derived] are arithmetic on the cited numbers.

## Key takeaways for Tessera

- **Most chunks should cost almost nothing in RAM.** Minecraft stores no data array for a single-block section ([chunk format](https://minecraft.wiki/w/Chunk_format)) [community]. A uniform 32³ chunk can be a header, and a 4-bit paletted one is 16 KiB [derived]. Minecraft keeps light as two dense 2,048 B nibble arrays per section, which makes light larger than the 4-bit block indices (4 KiB vs 2 KiB) [derived]. Don't copy dense light arrays.
- **Compress idle chunks in RAM.** Vintage Story, written in C#, packs chunks nobody is touching: code calls `Unpack()` before reading blocks or light, and a chunk modified on the client is "preserved from packing for next ~8 seconds" ([VS API](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.IWorldChunk.html)). On general data, LZ4 decompresses at 3,850 MB/s and zstd -1 at 1,550 MB/s ([zstd README](https://github.com/facebook/zstd)). That is fast enough to unpack on demand.
- **Keep chunk payloads off the .NET GC's books.** Managed arrays of 85,000 B or more go on the large object heap, which is collected only with gen 2 and is not compacted by default ([MS Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap)). A 16-bit 32³ chunk (64 KiB) stays under that threshold; Voxy's 8 B/voxel layout (256 KiB per section) would not [derived]. Use pooled arrays or `NativeMemory` for chunk data. [opinion]
- **Generation scales only if chunk jobs are independent.** Vanilla Minecraft tops out at 42 chunks/s whatever the thread count. C2ME reaches 1,382 chunks/s on 96 threads ([C2ME](https://modrinth.com/mod/c2me-fabric)). Plan for a job system with no main-thread dependency, distance priority, cancellation and unload hysteresis from the start. [opinion]
- **The vertex format sets the VRAM bill.** Binary greedy meshing packs a quad into 8 B but handles only axis-aligned unit faces ([cgerikj](https://github.com/cgerikj/binary-greedy-meshing)). Sodium's 20 B vertex (80 B per quad [derived]) has the sub-block position precision that off-grid shapes need ([Sodium source](https://github.com/CaffeineMC/sodium/blob/dev/common/src/main/java/net/caffeinemc/mods/sodium/client/render/chunk/vertex/format/impl/CompactChunkVertex.java)). Tessera probably needs both paths. [opinion]
- **Far LOD is the biggest memory item, and Distant Horizons sets the bar to beat.** Its own FAQ says to expect "at least 2–4 GB more" RAM for higher settings ([FAQ](https://blog.curseforge.com/distant-horizons-frequently-asked-questions/)). Generating far LOD straight from the deterministic noise, into a separate rebuildable LOD store, avoids generating full chunks just to throw away detail. [opinion]
- **Ray-marched DAGs shrink geometry, not materials.** SVDAGs store geometry at about 0.05–0.12 bits/voxel ([JCGT 2017](https://jcgt.org/published/0006/02/01/paper.pdf)). In Aokana, though, the San Miguel scene needs 2.2 GB of geometry and 21 GB of colour on disk ([Aokana](https://arxiv.org/html/2505.02017v1)).
- **Per-block detail must not become per-block blobs.** Minecraft limits a chunk to 1020 KiB inside a region file and spills larger chunks to `.mcc` files ([region format](https://minecraft.wiki/w/Region_file_format)) [community]. Paper needed an "oversized chunk" fallback ([patch](https://ayakael.net/mirrors/papermc/src/commit/017af785ff3ca4925e91f9e1b9a2cf7b2a26b6e7/patches/server/0320-Allow-Saving-of-Oversized-Chunks.patch)). Content-addressed shapes shared through the palette avoid this. [opinion]

## 1. Chunk generation and streaming

### Minecraft generation benchmarks

C2ME's published benchmark: MC 26.2 on a Xeon 8558P capped at 3.2 GHz, dated Aug 14 2026. Units are 16×384×16 chunks per second (cps) ([C2ME](https://modrinth.com/mod/c2me-fabric)). The numbers come from the mod author.

| Threads | Vanilla | Paper | C2ME |
|---|---|---|---|
| 1 | 13.2 | 12.8 | 29.1 |
| 16 | 42.0 | 142 | 459 |
| 96 | 42.0 | 167 | 1,382 |

- Vanilla stops scaling at 42 cps, about 4.1M blocks/s [derived]. On one thread it manages about 1.3M blocks/s [derived].
- Paper "fully stops at roughly 20 threads", and C2ME scales almost linearly up to about 45 threads (about 1,200 cps) ([C2ME](https://modrinth.com/mod/c2me-fabric)). Single-threaded, C2ME reaches about 2.9M blocks/s [derived].
- Paper's chunk-system rewrite (Spottedleaf, patch dated 2021) set out to scale chunk work past about 10 threads and remove main-thread scheduling ([patch mirror](https://ayakael.net/mirrors/papermc/src/commit/ac554ad46dabb20bbfee5f3b576baa53485b2ac7/patches/server/0980-Rewrite-chunk-system.patch)).
- Moonrise ports that rewrite, plus the Starlight light engine, to Fabric and NeoForge. It is incompatible with C2ME ([Moonrise](https://modrinth.com/mod/moonrise-opt)).
- **Lesson:** generation has to be lock-free per-chunk jobs with nothing serialized through the main thread. [opinion]

### Streaming policy

Engines tend to settle on the same rules [opinion]:

- Priority goes by distance, then by frustum, then surface before deep underground.
- Jobs for chunks that have left range are cancelled.
- Load and unload radii use hysteresis, so chunks at the edge don't thrash.
- Recently edited chunks stay unpacked for a while. Vintage Story uses about 8 s ([VS API](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.IWorldChunk.html)).

### Demand estimate

This research track assumed a 384 m full-detail radius, a player moving at 30 m/s and 32³ chunks. A front 25 chunks wide by 8 tall then needs about 190 new chunks/s, or about 6M voxels/s [derived]. The precision track assumed a different radius and speed and got about 330 chunks/s. The two estimates were reconciled in [07](07-precision-determinism-budgets.md#budgets). Generating far LOD directly (section 5) removes most of this load beyond the near radius. [opinion]

### GPU compute worldgen

No per-chunk throughput numbers were found. The main cost to avoid is the GPU-to-CPU readback ([GPU Gems 3, ch. 1](https://developer.nvidia.com/gpugems/gpugems3/part-i-geometry/chapter-1-generating-complex-procedural-terrains-using-gpu)). GPU generation suits render-only far-LOD data best, because that data never has to come back to the CPU. [opinion]

## 2. In-RAM voxel representation

### How shipped games lay out chunks

| Game | Chunk | In-RAM layout | Notes |
|---|---|---|---|
| Minecraft | 16³ sections | Palette plus packed indices: at least 4 bits for blocks, not packed across `long`s. A single-entry palette has no data array. 64 biome entries per section (4×4×4), with no 4-bit minimum (up to 6 bits). Block light and sky light are 2,048 B nibble arrays each ([chunk format](https://minecraft.wiki/w/Chunk_format)) [community] | Above 8 bits the in-memory and network format switches to global IDs ([wiki.vg](https://wiki.vg/Chunk_Format)) [community]. On disk the palette is always written. Entities moved out of chunks into a separate `entities` folder in 20w45a (1.17) ([20w45a](https://minecraft.wiki/w/Java_Edition_20w45a)) [community] |
| Vintage Story (C#) | 32³ | Growing palette stored as bit-planes. Light always fully populated, which the author of a community save analysis calls wasteful ([forum](https://www.vintagestory.at/forums/topic/19778-understanding-and-improving-the-games-savefiles-serialization-and-compression/)) [community] | Compresses cold chunks in RAM (see below) |
| Luanti | 16³ mapblocks | About 4 B per node, so about 16 KiB raw [derived] ([world_format.md](https://raw.githubusercontent.com/luanti-org/luanti/master/doc/world_format.md)) | |
| Veloren | 32×32 columns | Lossy palette compression reached 6% of in-memory size vs 17% for deflate, but was "an order of magnitude slower" and was rejected ([devblog 127](https://veloren.net/devblog-127), 5 Jul 2021) | |
| Voxy (LOD mod) | 32³ LOD sections | `long[32*32*32]`, so 8 B/voxel and 256 KiB per active section. Block ID in bits 27–46, biome in 47–55, light in 56–63, low 27 bits unused ([Mapper.java](https://github.com/MCRcortex/voxy/blob/dev/src/main/java/me/cortex/voxy/common/world/other/Mapper.java), [WorldSection.java](https://github.com/MCRcortex/voxy/blob/dev/src/main/java/me/cortex/voxy/common/world/WorldSection.java)) | Serialized as 16-bit palette indices in Morton order plus a lookup table ([SaveLoadSystem3.java](https://github.com/MCRcortex/voxy/blob/dev/src/main/java/me/cortex/voxy/common/world/SaveLoadSystem3.java)) |

In a typical Minecraft section, 4-bit indices take 2 KiB and the two light arrays 4 KiB, so **light outweighs blocks** [derived].

### Index width vs chunk size [derived]

Payload of one 32³ chunk (32,768 voxels), not counting palette or header. The last column matters for .NET (section 3).

| Layout | Bytes per 32³ chunk | Reaches the 85,000 B LOH threshold as one managed array? |
|---|---|---|
| Uniform (single value) | header only | no |
| 1-bit indices | 4,096 | no |
| 2-bit indices | 8,192 | no |
| 4-bit indices | 16,384 | no |
| 8-bit indices | 32,768 | no |
| 16-bit indices or IDs | 65,536 | no |
| 32-bit dense IDs | 131,072 | yes |
| 64-bit per voxel (Voxy-style) | 262,144 | yes |

Halving the voxel edge multiplies the voxel count by 8 [derived].

### Compressing cold chunks in RAM

Vintage Story's chunk API shows the pattern ([VS API](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.IWorldChunk.html)):

- `Unpack()`: "Blockdata and Light might be compressed, always call this method if you want to access these". `Unpack_ReadOnly()` is the variant for read-only access.
- `MarkFresh()` marks the chunk as recently accessed, which keeps it from being compressed.
- `MarkModified()` on the client preserves the chunk "from packing for next ~8 seconds".
- `MaybeBlocks` gives "faster (non-blocking) access to blocks at the cost of sometimes returning 0". Bulk reads take a read lock and should finish within 8 seconds.

Codec speeds on general data (Silesia corpus, i7-9700K, gcc 14.2; not voxel data) ([zstd README](https://github.com/facebook/zstd)):

| Codec | Ratio | Compress | Decompress |
|---|---|---|---|
| zstd 1.5.7 -1 | 2.896 | 510 MB/s | 1,550 MB/s |
| LZ4 1.10 | 2.101 | 675 MB/s | 3,850 MB/s |
| zlib 1.3.1 -1 | 2.743 | 105 MB/s | 390 MB/s |

Vintage Story's saves use zstd at level -3 into SQLite ([forum](https://www.vintagestory.at/forums/topic/19778-understanding-and-improving-the-games-savefiles-serialization-and-compression/)) [community]. A community member's fast-lzma2 proof of concept got about 12× on chunk data and about 3.4× overall. He calls it non-robust, and it is not shipped code. The team lead only said they would "take a closer look at this likely for 1.23", which is not a commitment (same thread).

### Sub-voxel detail

- No hard memory data was found for Chisels & Bits or LittleTiles. LittleTiles has a separate performance add-on ([LPI](https://www.curseforge.com/minecraft/mc-mods/lpi)).
- Players, not developers, blame Vintage Story's chiselling lag on polygon count and multiplayer sync. It is worst for unique statues and detailed roofs ([VS forum](https://www.vintagestory.at/forums/topic/20340-why-do-chiselled-blocks-lag-game-clients/)) [community].
- Minecraft's on-disk limit is 1020 KiB per chunk inside a region file; larger chunks overflow to `.mcc` files ([region format](https://minecraft.wiki/w/Region_file_format)) [community]. Paper added an "oversized chunk" fallback ([patch](https://ayakael.net/mirrors/papermc/src/commit/017af785ff3ca4925e91f9e1b9a2cf7b2a26b6e7/patches/server/0320-Allow-Saving-of-Oversized-Chunks.patch)).
- *Correction:* the raw research cited [MC-258210](https://bugs.mojang.com/browse/MC-258210) as a "~2 MB NBT cap since 1.19.3". That bug is titled "NBT sizes are calculated inconsistently". It concerns command NBT size checks and was closed as a duplicate. The 2,097,152 B figure is the network NBT limit, not a save limit.
- **Lesson:** storing per-block detail as block-entity blobs is the failure mode to avoid. [opinion]

## 3. Mapping the layout to C# / .NET

The [decisions log](../decisions.md) already says hot paths use structs, spans, pooled or native memory, and no per-voxel allocations. These .NET facts bear on how to do that:

- **Large object heap.** Objects of 85,000 bytes or more are allocated on the LOH. The LOH is collected only during generation 2 (full) collections, and is swept into a free list rather than compacted unless `GCSettings.LargeObjectHeapCompactionMode` asks for it. Microsoft recommends "a pool of large objects that you reuse instead of allocating temporary ones" ([MS Learn: LOH](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap)). That article covers Windows only.
- **Reference-free arrays are cheap for the GC.** "If the element doesn't contain any references, the garbage collector doesn't need to go through the array at all" (same source). Chunk data built from primitive or unmanaged structs costs the GC no scan time.
- **`ArrayPool<T>`** rents and returns arrays. `Rent` returns a buffer "at least the requested length". The class is thread-safe and helps "where arrays are created and destroyed frequently" ([MS Learn](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.arraypool-1)).
- **`NativeMemory`** (.NET 6+) offers `Alloc`, `AllocZeroed`, `AlignedAlloc`, `Realloc` and `Free` for native memory outside the managed heap, which code must free explicitly ([MS Learn](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.nativememory)).
- **`GC.AllocateArray<T>(length, pinned: true)`** (.NET 5+) allocates a managed array that never moves, which helps when a buffer is handed to native code or the GPU. In .NET 7 and earlier, `T` could not contain references ([MS Learn](https://learn.microsoft.com/en-us/dotnet/api/system.gc.allocatearray)).
- **GC latency modes.** `GCLatencyMode.SustainedLowLatency` suppresses foreground gen-2 collections, leaving only gen 0, gen 1 and background gen-2 collections. The cost is a larger managed heap and possible fragmentation, and it cannot be used if background GC is disabled ([MS Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency)).
- **Compression libraries:**
  - [K4os.Compression.LZ4](https://www.nuget.org/packages/K4os.Compression.LZ4), "Port of LZ4 compression algorithm for .NET": 1.3.10, Dec 9 2026, MIT.
  - [ZstdSharp.Port](https://www.nuget.org/packages/ZstdSharp.Port), "Port of zstd compression library to c#": 0.9.1, Nov 24 2026, MIT.
  - .NET's own [`System.IO.Compression.ZstandardStream`](https://learn.microsoft.com/en-us/dotnet/api/system.io.compression.zstandardstream), with a `ZstandardDictionary` constructor, is documented for .NET 11 only.
  - Neither NuGet page says whether the package is fully managed.
- **A C# precedent.** Vintage Story exposes chunk blocks through an `IChunkBlocks` interface indexed `(y * chunksize + z) * chunksize + x`, and `Dispose()` is documented as "Free up chunk data and pool" ([VS API](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.IWorldChunk.html)). Pooled chunk storage with compression in RAM therefore ships in a C# game. Its internals are not public.

What follows for Tessera [opinion]:

- Store chunk payloads as reference-free data: palette indices in `ushort`/`uint` words, a palette of unmanaged structs, no per-voxel objects.
- Allocate them from fixed-size pools, one per index width. With 32³ chunks every width up to 16 bits stays under the LOH threshold (table above), so pooled managed arrays are a safe start.
- Move to `NativeMemory` slabs only if profiling shows GC cost. Native memory doesn't appear in GC heap statistics, so the engine has to count its own bytes per tier (uniform, paletted, cold, LOD). That count is also what the budget sheet in [07](07-precision-determinism-budgets.md#budgets) needs.
- Hand meshing and compression workers `Span<T>` views over pooled buffers, so they allocate nothing per chunk.

## 4. Rendering memory and speed

### Vertex formats

| Format | Size | Precision and limits | Source |
|---|---|---|---|
| Sodium `CompactChunkVertex` | 20 B/vertex, so 80 B per quad [derived] | `STRIDE = 20`; 20-bit positions per axis over `MODEL_RANGE = 32` with `MODEL_ORIGIN = 8`. That covers about -8 to +24 blocks per axis in steps of about 30 µm, enough for arbitrary off-grid geometry | [source](https://github.com/CaffeineMC/sodium/blob/dev/common/src/main/java/net/caffeinemc/mods/sodium/client/render/chunk/vertex/format/impl/CompactChunkVertex.java) |
| Binary greedy meshing | 8 B per quad: 6-bit x, y, z, width and height plus an 8-bit type, read in the shader by vertex pulling | Axis-aligned unit-grid faces only. 10× less VRAM per quad than Sodium [derived] | [cgerikj](https://github.com/cgerikj/binary-greedy-meshing) |

Sodium 0.5.x advertised up to 20% less VRAM and bandwidth than before ([Sodium 0.5.6](https://modrinth.com/mod/sodium/version/mc1.20.3-0.5.6)).

### Meshing speed

Binary greedy meshing ([cgerikj](https://github.com/cgerikj/binary-greedy-meshing)):

- 50–200 µs per chunk, averaging 74 µs single-threaded and 108 µs threaded on a Ryzen 3800X. The README doesn't give the chunk size behind the average. The maximum chunk is 64³ including neighbour padding, so 62³ is usable.
- Draws everything with one `glMultiDrawElementsIndirect` call and skips faces pointing away from the camera.
- The Rust port is about 15–30× faster than block-mesh-rs, which takes 3–4.5 ms per chunk. Transparency raises the cost to about 600 µs on an old Xeon ([lib.rs](https://lib.rs/crates/binary-greedy-meshing), [0.5.2 README](https://docs.rs/crate/binary-greedy-meshing/0.5.2/source/README.md)). No C# port was benchmarked.

### Mesh shaders

- Nvidium is NVIDIA-only (GTX 16xx and newer), using an OpenGL NVIDIA extension ([Nvidium](https://modrinth.com/mod/nvidium)).
- Meshelium uses the cross-vendor `VK_EXT_mesh_shader` ([Meshelium](https://modrinth.com/mod/meshelium)):
  - It requires Minecraft's experimental Vulkan backend.
  - It lists the Steam Deck as supported but gives no Deck test data.
  - The developer's own benchmark on one RX 9070 XT machine (self-reported; MC version not stated) is below. On top of Sodium it adds about 1.9× at render distance 64.

| Render distance | Vanilla FPS | Meshelium FPS | Speedup [derived] |
|---|---|---|---|
| 12 | 1,621 | 2,437 | 1.5× |
| 32 | 393 | 1,206 | 3.1× |
| 64 | 114 | 607 | 5.3× |

### Ray-marched and dense alternatives

| Approach | Memory figure | Caveat | Source |
|---|---|---|---|
| SSVDAG (symmetry-aware sparse voxel DAG) | 0.048 bits/voxel (JCGT 2017); 0.123 bits/voxel for PowerPlant 64K³ (i3D 2016) | Geometry only | [JCGT](https://jcgt.org/published/0006/02/01/paper.pdf), [i3D 2016](https://www.crs4.it/vic/data/papers/i3d2016-symmetry-dags.pdf) |
| Aokana (2025, RTX 3060 Ti) | San Miguel 64K: 2,217 MB of geometry vs 21,016 MB of colour on disk. 424 MB of VRAM vs 3,475 MB for HashDAG, about 8× less [derived] | Streams 256³ chunks over 9 LOD levels with about 5% of the scene resident, about 6 ms per frame. The body says "ten billion scale", the abstract "tens of billions" | [arXiv](https://arxiv.org/html/2505.02017v1) |
| Sparse 64-tree | 358M voxels in 224 MB, about 0.63 B/voxel [derived] | No materials | [guide](https://dubiousconst282.github.io/2024/10/03/voxel-ray-tracing) |
| Teardown | 1 B/voxel 3D textures with a 256-entry palette | Dense per object, so it doesn't scale to infinite worlds [opinion] | [acko.net](https://acko.net/blog/teardown-frame-teardown/) |

PC Games Hardware estimates that a 100×100×25 m area at 5 cm voxels would need about 2 GiB ([PCGH](https://www.pcgameshardware.de/Teardown-Spiel-73677/Specials/PC-Game-Test-Benchmark-Voxel-Dynamic-Destruction-1394545/3/)) [unverified]. Other sources give Teardown's voxel as about 10 cm (see [01](01-off-grid-voxel-tech.md)).

## 5. Far-distance LOD

### Distant Horizons over time

| Version | Memory and storage | Source |
|---|---|---|
| Early builds | About 4 GB of VRAM and more than 8 GB of RAM at render distance 1024 [community] | [issue #157](https://gitlab.com/distant-horizons-team/distant-horizons/-/issues/157) |
| 2.1.0 | Ran render distance 1024 at medium within 4 GB of RAM. Made LZMA the default, with "3× the compression vs the previous compressor" (not a measured database size) | [2.1.0](https://modrinth.com/mod/distanthorizons/version/2.1.0-a-1.20.1) |
| 2.3.0 | Can run in 2–4 GB | [2.3.0](https://modrinth.com/mod/distanthorizons/version/2.3.0-b-1.21.1) |
| 2.4.0 (about Dec 2025) | Block zstd: database about 40% smaller (new databases only), reads 6× faster, writes 3× faster, LOD loading 5× faster | [2.4.0](https://modrinth.com/mod/distanthorizons/version/2.4.0-b-1.20.2) |
| FAQ (Aug 17 2025) | "at least 2–4 GB more" RAM than vanilla "for higher settings" | [FAQ](https://blog.curseforge.com/distant-horizons-frequently-asked-questions/) |

No absolute Distant Horizons database sizes were found.

### Voxy and smooth terrain

- Voxy is an octree of 32³ sections, needs OpenGL 4.6 and keeps its own LOD database ([Voxy](https://modrinth.com/mod/voxy)). Its section layout is in section 2.
- For smooth terrain, Transvoxel stitches LOD levels that differ by 2× using 73 transition-cell classes, needs only local data and is patent-free ([transvoxel.org](https://transvoxel.org/)). See [01](01-off-grid-voxel-tech.md) for why it is a second meshing system.

## 6. Simulation cost

- Minecraft 1.18 (Nov 30 2021) split simulation distance (minimum 5 chunks) from render distance. Entities, blocks and fluids outside it are not updated ([1.18](https://minecraft.wiki/w/Java_Edition_1.18)) [community].
- **Create contraptions on the client:** Flywheel draws repeated parts with GPU instancing ([Flywheel](https://github.com/Engine-Room/Flywheel)). A third-party explainer uses 1,000 entities in one draw call as an illustration, and warns that baking everything into one combined mesh costs CPU on every change and duplicates geometry ([colorwheel docs](https://djefrey.github.io/colorwheel/whatis/flywheel)) [community].
- **Create on servers:** the community fixes are:
  - skipping contraption ticks when no player is nearby ([Create Optimizer](https://www.curseforge.com/minecraft/mc-mods/create-optimizer));
  - tick divisors, which took one server from 8 to about 20 TPS and cut Create block entities from 45% to 12% of tick time (self-reported) ([Create Tick Control](https://www.curseforge.com/minecraft/mc-mods/create-tick-control)).

## 7. Reference points

### Observed RAM, VRAM and disk use

| Game and setting | Figure | Source |
|---|---|---|
| Minecraft 1.18, render distance 32 vs a moderate distance | About 2.0 vs 0.7 GiB of non-heap memory (anecdote) [community] | [lemm.ee](https://lemm.ee/comment/14155075) |
| Vintage Story, view distance 256 / 512 while moving (2022) | RAM about 2 / 4.2 GB, VRAM about 3 / 3.8 GB [community] [unverified] | [VS forum](https://www.vintagestory.at/forums/topic/10307-how-much-vram-do-you-really-need/) |
| Vintage Story, medium settings | 4–6 GB free RAM plus 2 GB for drivers; above 512 blocks it can run out of VRAM [community] | [VS wiki](https://wiki.vintagestory.at/Framerate_and_Performance) |
| Enshrouded, launch-era spec | Minimum = recommended: 16 GB RAM, 6 GB GPUs [community] [unverified] | [Dexerto](https://dexerto.com/gaming/enshrouded-system-requirements-minimum-recommended-pc-specs-2515117) |
| Minecraft Anvil vs zstd "Linear" region format, 4,624 regions | 20.49 GB shrinks to 8.99 GB at zstd 6 (2 min 14 s) and 8.14 GB at zstd 15 (18 min 11 s). That is 56–60% smaller [derived]. No MC version or chunk fill level given | [gist](https://gist.github.com/Aaron2550/5701519671253d4c6190bde6706f9f98) |
| ChunkSqueeze test (1.21.1 or 1.20.1; the page doesn't say which) | 281.64 MiB for 20,480 overworld chunks, about 14 KiB per chunk [derived]; 191.54 MiB after compaction, about 9.6 KiB per chunk [derived] | [ChunkSqueeze](https://www.curseforge.com/minecraft/mc-mods/chunksqueeze) |

**Anvil bytes per chunk:** use the ChunkSqueeze figure of about 14 KiB per chunk. An earlier derivation of about 4.3 KB per chunk from the Linear gist assumed every region held 1,024 chunks. The gist gives neither chunk counts nor the version, so that figure was dropped. Disk sizes are covered in [06](06-world-storage.md).

### Steam Deck (LCD) hardware

- 16 GB of LPDDR5 at 5,500 MT/s on four 32-bit channels, about 88 GB/s ([specs](https://www.steamdeck.com/en/tech/deck)) [derived].
- 4-core/8-thread Zen 2 CPU; 8-CU GPU at 1.6 TFLOPS (same source).
- The 1 GB UMA frame buffer, which can be raised to 4 GB in the BIOS, is only a minimum reservation. SteamOS shares RAM and VRAM dynamically, so it is not a GPU cap ([Windows Central](https://www.windowscentral.com/gaming/pc-gaming/how-to-increase-vram-on-steam-deck)). CPU data and GPU data compete for the same 16 GB and the same bandwidth. [derived]

### Budgets

This track's budget reasoning:

- On a desktop, near-field voxels should be a small slice once most chunks are uniform or low-bit paletted.
- Far-LOD meshes, textures, entities and assets take most of the RAM and VRAM.
- On the Steam Deck, everything comes out of one shared pool, so a smaller near radius and the 8 B/quad mesh path matter most.

The research tracks proposed conflicting numbers, which were reconciled into one sheet in [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md#budgets). This doc deliberately publishes no budget table. [opinion]

## Recommendations for Tessera

All of this section is [opinion], built on the sources above.

1. **Grid and storage tiers.**
   - Use 32³ world chunks, grouped 32×32×N per region file.
   - Each chunk is in one of four states:
     - **uniform:** a header of about 16 B;
     - **paletted:** 1, 2, 4, 8 or 16-bit indices in power-of-two widths that never straddle words, plus a `uint` palette; 4–64 KiB [derived];
     - **cold:** LZ4 or zstd -1 in RAM after N seconds idle, the Vintage Story `Unpack`/`MarkFresh` pattern;
     - **on disk** ([06](06-world-storage.md)).
   - Store light the same uniform/paletted way, or derive it at mesh time. Never keep dense nibble arrays.
2. **Keep the base cell coarse and add sparse detail**, matching [01](01-off-grid-voxel-tech.md).
   - A palette entry is `(material, shapeID, rotation/offset)`.
   - Shapes are content-addressed: a global table keyed by hash holds an 8³ or 16³ occupancy mask (64 B or 512 B [derived]) plus a small material list.
   - Repeated stairs, arches and carvings then cost one shared shape plus a palette slot, and only truly unique carvings add a table entry.
   - This is one level of DAG-style deduplication, and it avoids per-block blob entities.
3. **Free-transform sub-grids for contraptions and rotated builds.**
   - Each one is a small voxel body with a rigid transform.
   - Render them with instancing, and tick them only inside simulation distance.
   - Merge them back into the world grid when they stop, as Create does with assembly and disassembly.
4. **Meshing and rendering.**
   - Mesh on worker threads.
   - Full-cube faces use binary greedy meshing at 8 B per quad.
   - Shaped cells use pre-baked meshes per shape ID with a 12–16 B vertex: 16-bit chunk-local position (about 0.5 mm steps over 32 m [derived]), oct-encoded normal, and material/UV.
   - Put everything in one GPU buffer arena drawn with multi-draw indirect, with compute frustum and Hi-Z culling, bucketed by face direction.
   - Treat `VK_EXT_mesh_shader` as an optional fast path. The API choice belongs to [10](10-graphics-api-choice.md).
5. **LOD.**
   - Use a Voxy/Distant Horizons-style clipmap of 32³ sections, each level 2× coarser.
   - Far levels drop light, entities and micro-detail; a detailed cell becomes its dominant material.
   - Generate far LOD directly from the deterministic noise functions, then overwrite it with real data once a chunk is visited or edited.
   - Keep LOD in a separate, rebuildable store (zstd, Morton order) so it never counts as save data.
6. **Saves.** Save only chunks that differ from worldgen, regenerate the rest from the seed, and stamp each region with its worldgen version. Details, including trained zstd dictionaries, are in [06](06-world-storage.md).
7. **Threads.**
   - Use a job system with no main-thread dependency, distance and frustum priority, cancellation, and unload hysteresis.
   - As a target, aim for at least 2–3M voxels/s per worker thread [unverified]. Single-threaded, vanilla Minecraft manages about 1.3M blocks/s and C2ME about 2.9M [derived].
8. **.NET memory.**
   - Keep chunk data as reference-free, pooled buffers under the 85,000 B LOH threshold.
   - Count bytes per tier in the engine itself.
   - Try `GCLatencyMode.SustainedLowLatency` on the client.
   - Consider `NativeMemory` only when profiling shows GC pauses tied to chunk churn.
   - Library picks belong to [08](08-csharp-engineless-stack.md).

## Open questions and unverified claims

- **GPU worldgen throughput:** no per-chunk figures found.
- **Micro-detail memory:** no byte counts found for Chisels & Bits or LittleTiles.
- **Distant Horizons on disk:** no absolute database sizes found.
- **RAM at a given render distance:** no first-party figures for Minecraft or Enshrouded. The Enshrouded and Vintage Story RAM/VRAM figures are anecdotes or third-party listings.
- **Teardown:** the PCGH estimate of 5 cm voxels and about 2 GiB is unverified, and so is the 10 cm voxel size.
- **zstd trained dictionaries:** gains on voxel data are unverified.
- **Self-reported numbers:**
  - Meshelium's FPS table comes from one machine, has no MC version and no Steam Deck data.
  - Create Tick Control's TPS numbers.
  - C2ME's benchmark comes from the mod author.
- **Vintage Story chiselling lag:** the causes come from players, not developers.
- **Throughput target:** 2–3M voxels/s per worker is a target, not a measurement. Binary greedy meshing speed in C# is unknown, since only C++ and Rust were benchmarked.
- **Streaming demand:** this track's 190 chunks/s and the precision track's 330 chunks/s rest on different radius and speed assumptions. Use the reconciled figure in [07](07-precision-determinism-budgets.md#budgets).
- **.NET:**
  - The LOH article covers Windows only, so Linux and Steam Deck GC behaviour should be measured.
  - `ZstandardStream` is documented for .NET 11 only.
  - The NuGet pages don't say whether ZstdSharp.Port and K4os.Compression.LZ4 are fully managed.
  - Vintage Story's chunk pooling internals are not public.
- **Checking gaps:** the Nvidium Vulkan FPS table could not be re-checked (the page returned 403) and was left out. The web-search budget ran out during curation, so the .NET facts were checked only by fetching the Microsoft Learn and NuGet pages directly.

## See also

- [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md): voxel worlds beyond the unit-cube grid (micro-voxels, shape catalogues, free-transform grids).
- [02-platform-and-backend.md](02-platform-and-backend.md): engine options (superseded: Tessera is engineless); backend, persistence and modding notes still apply.
- [03-tooling-inspiration.md](03-tooling-inspiration.md): Create, Litematica, WorldEdit and other building tools.
- [04-scope-and-skeleton.md](04-scope-and-skeleton.md): scope lessons, skeleton architecture, milestones, risks.
- [06-world-storage.md](06-world-storage.md): on-disk world size, seed plus deltas, compression, save robustness.
- [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md): coordinates, deterministic worldgen, and the single RAM/VRAM budget sheet.
- [08-csharp-engineless-stack.md](08-csharp-engineless-stack.md): .NET runtime and libraries for the custom engine.
- [09-cpp-engineless-stack.md](09-cpp-engineless-stack.md): C++ libraries, in case a native core is ever needed.
- [10-graphics-api-choice.md](10-graphics-api-choice.md): OpenGL, Vulkan, SDL3 GPU and WebGPU for the renderer.
- [11-ai-assisted-development.md](11-ai-assisted-development.md): structuring the work for one developer plus AI agents.
- [README.md](README.md): index and tag conventions.
- [../decisions.md](../decisions.md): decisions log.

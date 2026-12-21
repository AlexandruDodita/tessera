# World storage and save size

*Researched 2026-12-21, fact-checked the same day. Confidence tags: see [README](README.md#conventions).*

This doc covers how much disk an infinitely generating voxel world costs and how to keep that small. It looks at what shipped games persist, the "seed + deltas" model and what makes it safe, chunk encoding and compression, micro-voxel detail and contraptions, save robustness, and the .NET options for SQLite and compression. Runtime memory (RAM and VRAM) is covered in [05](05-runtime-memory-and-lod.md).

## Key takeaways for Tessera

- **Untouched terrain is most of a Minecraft-style save.** Anvil costs about 14 KiB per stored chunk ([ChunkSqueeze](https://www.curseforge.com/minecraft/mc-mods/chunksqueeze)), which is about 37–54 MiB per km² of generated area [derived]. Games that store only the player's changes on top of the seed (Veloren, Space Engineers asteroids, the Godot voxel module's default) store close to nothing for terrain nobody touched.
- **Seed + deltas is only safe if world generation is deterministic and versioned.** Each delta record needs the generator version and a hash of the baseline it was diffed against. If the generator changes, explored but unbuilt terrain changes with it. Minecraft's blending of old and new terrain still leaves seams ([MC-243089](https://bugs.mojang.com/browse/MC-243089)), so Tessera needs an explicit pinning policy [opinion].
- **Never store derived data.** Minecraft stores two 2048 B light arrays per 16³ section ([Chunk format](https://minecraft.wiki/w/Chunk_format)) [community]. That is more raw bytes than the block data of a section with a small palette [derived]. A Vintage Story save analysis calls stored light "incredibly wasteful" ([forum](https://www.vintagestory.at/forums/topic/19778-understanding-and-improving-the-games-savefiles-serialization-and-compression/)) [community]. Light, heightmaps, meshes and collision data should be rebuilt on load [opinion].
- **Use SQLite in WAL mode as the container, on a dedicated storage thread.** Microsoft.Data.Sqlite runs its async methods synchronously and recommends WAL instead ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async)). The `-wal` file is part of the database and must be copied with it ([sqlite.org](https://www.sqlite.org/wal.html)).
- **Compress with zstd, using a trained dictionary for small records.** .NET 11 ships `ZstandardStream`, `ZstandardEncoder` and `ZstandardDictionary.Train` in `System.IO.Compression` ([What's new in .NET 11](https://learn.microsoft.com/dotnet/core/whats-new/dotnet-11/libraries)). LZ4 (K4os.Compression.LZ4 on .NET) suits the network and in-memory caches. How much a dictionary gains on voxel data is unmeasured [unverified].
- **Micro-voxel detail and contraptions are the real bloat risk.** Detail stored per instance could add 5–80 MB per 10,000 detailed cells [derived]. Use a content-addressed shape library, so a placed piece costs a shape ID, a material and an orientation [opinion]. Create contraptions full of items have hit Minecraft's 2 MiB network NBT limit and kicked players ([report](https://lightrun.com/answers/creators-of-create-create-bug-crash-minecart-creations-with-too-much-nbt-data)) [community], so large records need caps and chunked streaming.
- **Target sizes [derived, unvalidated]:** close to 0 B of terrain per untouched explored km², and about 0.1–0.3 MB for a heavily built 128 × 128 × 64 m base. Build a benchmark early to check these.

## How shipped games persist procedural worlds

### Comparison

| Game | Persistence policy | Size evidence |
|---|---|---|
| **Minecraft Java** | Stores every generated chunk in Anvil region files. A region holds 32 × 32 chunks in 4 KiB sectors ([Region format](https://minecraft.wiki/w/Region_file_format)) [community]. | ~14 KiB per chunk (see [below](#minecraft-java-what-a-stored-chunk-costs)) |
| **Minecraft Bedrock** | LevelDB (a fork with zlib/raw-deflate support), one key per 16³ subchunk (tag 0x2f) ([wikivg](https://wikivg.booky.dev/Bedrock_Edition_level_format), [docs.rs](https://docs.rs/bedrock-world/0.2.1/src/bedrock_world/chunk.rs.html)) [community] | One server reportedly reached 27.3 GB in 16,000+ `.ldb` files after 5 years ([feedback.minecraft.net](https://feedback.minecraft.net/hc/en-us/community/posts/43092190258317--BDS-Technical-Case-Study-LevelDB-Stability-at-27GB-16-000-Files)) [unverified]. A log-growth bug produced a 752 MB `.log` ([MCPE-87446](https://bugs-legacy.mojang.com/browse/MCPE-87446)). |
| **Luanti** | `map.sqlite` with 16³ mapblocks. Since 5.12.0 the table is `blocks(x, y, z, data)` with primary key (x, z, y); before 5.12 it was `blocks(pos, data)`. Raw data is 4 B per node, so 16 KiB per mapblock [derived]. The whole block has been zstd-compressed since serialization version 29, with the version byte left uncompressed ([world_format.md](https://raw.githubusercontent.com/luanti-org/luanti/master/doc/world_format.md)). Whether it stores every generated block is not stated in the doc [unverified]. | 4.2 GB after a large pregeneration in 2017 ([forum](https://forums.minetest.org/viewtopic.php?p=253636)) [community]. A 10 GB database plus an 8.5 GB leftover `-wal` after a failed checkpoint (March 2026) [unverified]: the source URL now redirects to an expired-domain page ([original link](https://longform.social/post/did:plc:pvz7ox4x2ehjiezsahttqyyz/3mhdbyxokcdt2)). |
| **Vintage Story** (custom C# engine, see [decisions](../decisions.md)) | SQLite `.vcdbs` file holding protobuf blobs ([wiki](https://wiki.vintagestory.at/Modding:VCDBS_format)). Chunks are 32³, stored as palette + bit-planes, with zstd hardcoded at level -3. Light is stored for every block ([forum analysis](https://www.vintagestory.at/forums/topic/19778-understanding-and-improving-the-games-savefiles-serialization-and-compression/)) [community]. | The forum analysis uses a 245 MB sample world. A hosting company reports a median of 680 MB and a largest of 11.6 GB across 99 hosted worlds ([supercraft](https://supercraft.host/article/vintage-story-big-worlds-guide/)) [community]. For the LZMA2 numbers see [Compression](#compression-proposals-in-other-games). |
| **Veloren** | **True seed + deltas.** Each chunk file holds a `HashMap<pos, Block>` of changed blocks only, overlaid on freshly generated terrain. Unmodified chunks are never written. Files are written atomically. On load, stored blocks that equal the freshly generated block are dropped, so deltas heal themselves. An LRU cache of 64M blocks keeps deltas for unloaded chunks ([source](https://docs.veloren.net/src/veloren_server/terrain_persistence.rs.html)). | No size figures. The code notes that writeback on unload does not survive power loss. |
| **Space Engineers** (C# VRage engine, see [decisions](../decisions.md)) | Procedural asteroids are generated from seed and position and dropped from memory. Only altered asteroids are persisted ([Marek Rosa, 2014](https://blog.marekrosa.org/2014/12/space-engineers-super-large-worlds_17/)). | An untouched procedural asteroid takes about 2 KB in the save, a prefab asteroid with full octree data 200–700+ KB ([GitHub issue](https://github.com/zrisher/GardenPerformance/issues/26)) [community]. |
| **No Man's Sky** | Terrain is procedural. Edits go into per-save edit buffers with a cap. Since Synthesis 2.2 (November 2019), edits inside a base are protected from regeneration ([Gematsu](https://gematsu.com/2019/11/no-mans-sky-synthesis-update-launches-november-28)). | Cap of about 20k edits per save ([Steam forum](https://steamcommunity.com/app/275850/discussions/0/3092275748074322669)) [unverified]. |
| **Godot Voxel Tools** (engine module, reference only) | Saves only modified blocks by default, with an option to save everything when generation is expensive ([docs](https://voxel-tools.readthedocs.io/en/latest/streams/)). Tessera is engineless, so this is a design reference, not a dependency. | n/a |
| Terraria, 7 Days to Die | Finite worlds, stored in full. | A large Terraria world is about 12 MB ([zap-hosting](https://zap-hosting.com/en/tools/terraria/map-viewer)) [community]. 7 Days to Die saves 20–300 MB ([Steam forum](https://steamcommunity.com/app/251570/discussions/0/364042262878109375)) [community]. |

No verified information was found on Astroneer's save layout.

### Minecraft Java: what a stored chunk costs

The research tracks disagreed on Anvil bytes per chunk by about 3×. The fact-check resolved it in favour of ChunkSqueeze.

| Source | Figure | Per chunk | Use it? |
|---|---|---|---|
| ChunkSqueeze, Overworld sample ([CurseForge](https://www.curseforge.com/minecraft/mc-mods/chunksqueeze)) | 281.64 MiB for 20,480 chunks; 191.54 MiB after the mod's compaction. The mod supports 1.21.1 and 1.20.1; the page does not say which version was tested. | ~14.1 KiB; ~9.6 KiB compacted [derived] | **Yes** |
| Linear format gist ([gist](https://gist.github.com/Aaron2550/5701519671253d4c6190bde6706f9f98)) | 20.49 GB across 4,624 region files, so ~4.4 MB per region [derived] | ~4.3 KB only if every region holds all 1,024 chunks [derived]. The gist states neither chunk count nor version. | No |
| Bukkit forum anecdote ([Bukkit](https://www.bukkit.org/posts/1445445/)) | ~4.5 MB per full region | ~4.4 KB [derived] | No. Old, and likely from before 1.18 raised world height [unverified]. |

Per area: one km² is 3,906 chunk columns of 16 × 16 m, so ChunkSqueeze's figures give **about 54 MiB per km² as stored, or 37 MiB compacted** [derived]. This counts every generated chunk, and Minecraft generates out to the view distance, not only where the player walked.

### Size anecdotes from other genres

- **Factorio:** biter unit commanders pushed one save past 500 MB. Killing the biters brought it to 115 MB, and a developer fix to 95 MB ([forum](https://forums.factorio.com/73749)) [community]. Unbounded simulation state can outgrow terrain.
- **Teardown** saves full snapshots for robustness: about 0.5 billion voxels come to about 80 MB after RLE (15–20% of raw) ([Voxagon](https://blog.voxagon.se/2020/11/18/teardown-quicksave.html)). The "~20 MB per mission (zlib)" figure in the same post is for the baked mission files that ship with the game, not for saves.

## Seed + deltas: what makes it safe

A delta only means something if the baseline it was diffed against comes back bit-identical. Coordinate precision and cross-platform determinism are covered in depth in [07](07-precision-determinism-budgets.md). The points below are the ones that bear directly on storage.

### Deterministic generation

- IEEE-754 guarantees correctly rounded results for basic operations but **not for transcendental functions** (sin, exp, and so on). A lockstep-simulation study found basic operations reliable across platforms and transcendentals not ([arXiv 1705.09704](https://arxiv.org/pdf/1705.09704)).
- Blender hit `sinf`/`cosf` differences between Apple Silicon and x86 ([Blender #107829](https://projects.blender.org/blender/blender/issues/107829)).
- **FMA contraction** rounds once instead of twice, so it changes result bits. Intel's C/C++ compiler defaults to `-ffp-contract=fast` on Linux ([Intel docs](https://www.intel.com/content/www/us/en/docs/dpcpp-cpp-compiler/developer-guide-reference/2025-0/ffp-contract.html)). Whether and when the .NET JIT fuses multiply-adds was not researched [unverified]; see [07](07-precision-determinism-budgets.md) and [08](08-csharp-engineless-stack.md).
- Java 17 made all floating-point math strict (JEP 306) ([OpenJDK](https://openjdk.org/jeps/306)). This is the Java reference point; no C# equivalent was researched.
- **Noise libraries.**
  - FastNoise2 (C++) picks a SIMD level at runtime: Scalar, SSE2, SSE4.1, AVX2, AVX512 or NEON ([GitHub](https://github.com/Auburn/FastNoise2)). Its README makes no claim of identical output across those levels, and it warns that MSVC SIMD bugs can give incorrect output.
  - FastNoiseLite has a C# version and supports floats and/or doubles. Its README describes it as portable and makes no determinism claim either ([GitHub](https://github.com/Auburn/FastNoiseLite)).
  - Either way, cross-platform identity has to be tested, not assumed [opinion].
- **Integer hash RNGs avoid the problem.** Squirrel Eiserloh's GDC 2017 noise-based RNG, and SquirrelNoise5, which fixes a weakness in the version shown in the talk ([gist](https://gist.github.com/kevinmoran/0198d8e9de0da7057abe8b8b34d50f86)). These are a few lines of integer arithmetic and port directly to C# [opinion].

### When the world generator changes

- Every Minecraft chunk carries a `DataVersion`; Java 26.4.1 is DataVersion 5141 ([wiki](https://minecraft.wiki/w/Data_version)) [community].
- Minecraft 1.18 added `blending_data` (16 edge heights) and `below_zero_retrogen` to blend old chunks into new terrain ([Chunk format](https://minecraft.wiki/w/Chunk_format)) [community].
- Blending only works for chunks saved by older versions, and seams and cliffs were still reported ([MC-243089](https://bugs.mojang.com/browse/MC-243089), [Modrinth mod](https://modrinth.com/mod/BL6LuRxD)).
- **What this means for Tessera:** with seed + deltas, explored but untouched terrain *changes* when the generator changes. No Man's Sky accepts this and protects bases. A Minecraft-like game needs a pinning policy (see [Recommendations](#recommendations-for-tessera)) [opinion].

### Self-healing deltas

Veloren drops a stored block on load if it equals what the generator now produces ([source](https://docs.veloren.net/src/veloren_server/terrain_persistence.rs.html)). Stale deltas clean themselves up. One side effect to plan for: a player who restores a block to its generated state leaves no delta, so a later generator change can alter that block again [opinion].

## Encoding and compression

### Chunk encoding: the Minecraft reference

Per 16³ section ([Chunk format](https://minecraft.wiki/w/Chunk_format)) [community]:

| Part | Encoding | Raw size |
|---|---|---|
| Block states | Palette + packed indices, at least 4 bits per index, indices never span two longs. A single-entry palette has no data array. On disk the palette is always written; switching to global IDs above 8 bits is an in-memory and network rule. | 2 KiB at 4 bits [derived] |
| Biomes | 64 entries per section, palette-indexed, no 4-bit minimum (up to 6 bits) | small |
| BlockLight + SkyLight | 2048 B each | 4 KiB [derived] |
| Heightmaps (per chunk column) | 37 longs each | 296 B each [derived] |

Light and heightmaps are derived data, yet raw light takes twice the bytes of a 4-bit block array [derived].

### Measured voxel compression (Roblox terrain)

About 1 billion voxels at 2 B per voxel ([zeux.io](https://zeux.io/2017/03/27/voxel-terrain-storage/)):

| Format | Size | Bytes per voxel |
|---|---|---|
| RLE | 73 MB | 0.07 |
| RLE + LZ4 | 50 MB | 0.05 |
| RLE + zstd | 38 MB | 0.04 |
| In memory, unpacked | 2973 MB | 2.97 |
| In memory, row-packed | 488 MB | 0.49 |

RLE alone gave 2–30× on real content.

### General-purpose codecs

From the zstd README, measured on the Silesia corpus (general data, not voxels) on an i7-9700K with gcc 14.2 ([zstd](https://github.com/facebook/zstd)):

| Codec | Ratio | Compress | Decompress |
|---|---|---|---|
| zstd 1.5.7 -1 | 2.896 | 510 MB/s | 1550 MB/s |
| lz4 1.10 | 2.101 | 675 MB/s | 3850 MB/s |
| zlib 1.3.1 -1 | 2.743 | 105 MB/s | 390 MB/s |

**Trained dictionaries** help most within the first few KB of a stream. RocksDB measured a benefit for blocks of 16 KB or smaller ([RocksDB](https://rocksdb.org/blog/2021/05/31/dictionary-compression.html)), which is the size range of small delta records. No measurement on voxel data was found [unverified].

### Minecraft region compression and the Linear format

- **Region compression types:** 1 gzip, 2 zlib (default), 3 uncompressed, 4 LZ4 (from 24w04a, so 1.20.5), 127 custom (24w05a). A chunk over 1020 KiB (255 × 4 KiB sectors) spills into a separate `.mcc` file ([Region format](https://minecraft.wiki/w/Region_file_format)) [community]. The `region-file-compression` server property added in 24w04a takes `deflate` (default) or `lz4` ([24w04a](https://minecraft.wiki/w/Java_Edition_24w04a)) [community]. Mojang says LZ4 uses less CPU but more disk space, and gives no figures ([snapshot notes](https://www.minecraft.net/en-us/article/minecraft-snapshot-24w04a)).
- **Linear format** stores a whole region in one zstd frame. These are the authors' own measurements:

  | Benchmark | Baseline | Result |
  |---|---|---|
  | 4,624 regions converted, no MC version or fill level stated ([gist](https://gist.github.com/Aaron2550/5701519671253d4c6190bde6706f9f98)) | 20.49 GB Anvil | 8.99 GB at zstd 6 (2m14s), 2.3× smaller [derived]; 8.14 GB at zstd 15 (18m11s), 2.5× smaller [derived] |
  | LinearReader, Overworld ([Modrinth](https://modrinth.com/mod/linearreader)) | 8.38 GB zlib-6 | 6.21 GB at zstd-4; 4.28 GB at zstd-22 (recompressed when idle) |
  | LinearReader, End | 2.16 GB | 141 MB |

  Some ratios on the LinearReader page are internally inconsistent, so treat them as rough.

### Compression proposals in other games

- **Vintage Story LZMA2.** A community member's fast-lzma2 proof of concept reached about 12× on chunk data and about 3.4× overall. He calls it non-robust, and it is not shipped code. The team lead only said "we will take a closer look at this likely for 1.23", which is not a commitment ([forum](https://www.vintagestory.at/forums/topic/19778-understanding-and-improving-the-games-savefiles-serialization-and-compression/)) [community].
- **Distant Horizons**, a Minecraft LOD mod whose database is an on-disk LOD cache:
  - 2.1.0 made LZMA the default, described as "3× the compression vs the previous compressor", which is not a measured database size ([2.1.0](https://modrinth.com/mod/distanthorizons/version/2.1.0-a-1.20.1)).
  - 2.4.0 (about December 2025) moved to block-level zstd. The developers report the database 40% smaller (new databases only), reads 6× faster, writes 3× faster and LOD loading 5× faster ([2.4.0](https://modrinth.com/mod/distanthorizons/version/2.4.0-b-1.20.2)).
  - A real voxel project moved from LZMA to zstd and got both speed and size. See [05](05-runtime-memory-and-lod.md) for the runtime side.

### SQLite as the container

- For blobs of about 10 KB, SQLite reads about 35% faster than one file per blob and uses about 20% less disk ([sqlite.org](https://www.sqlite.org/fasterthanfs.html)). These are 2017 measurements, and the results are less favourable with a cold cache.
- Vintage Story and Luanti both use SQLite. Luanti's docs warn that LevelDB "suffers from serious reliability issues" (see [02](02-platform-and-backend.md#persistence)).

### .NET options

| Need | .NET option | What the docs say |
|---|---|---|
| SQLite access | Microsoft.Data.Sqlite (docs list `Microsoft.Data.Sqlite.Core` up to 11.0.0) | Async ADO.NET methods "will execute synchronously"; Microsoft says to avoid them and use WAL instead ([async limitations](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async)). |
| Streaming large blobs | `SqliteBlob` (added in version 3.0) | Insert a `zeroblob(n)` row, then open a `SqliteBlob` stream on its rowid. When reading, select the rowid or an alias, or the whole object is loaded into memory ([blob I/O](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/blob-io)). |
| Online backup | `SqliteConnection.BackupDatabase(destination)` | "Backup of the connected database", available from 2.1 to 11.0 ([API](https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlite.sqliteconnection.backupdatabase)) |
| zstd | `System.IO.Compression.ZstandardStream`, `ZstandardEncoder`, `ZstandardDecoder` (.NET 11) | Built in, next to `BrotliStream` and `GZipStream`. `ZstandardDictionary.Train(samples, sampleLengths, maxDictionarySize)` trains a dictionary and `ZstandardDictionary.Create(data, quality)` builds one ([What's new in .NET 11, GA](https://learn.microsoft.com/dotnet/core/whats-new/dotnet-11/libraries)). Marked unsupported on browser and WASI ([API](https://learn.microsoft.com/en-us/dotnet/api/system.io.compression.zstandardstream)). |
| LZ4 | K4os.Compression.LZ4 1.3.10, MIT | "Port of LZ4 compression algorithm for .NET"; targets include .NET Standard 2.0, .NET 6, 8, 10 and 11; NuGet page last updated 2026-12-09 ([NuGet](https://www.nuget.org/packages/K4os.Compression.LZ4/)). Stream support is a separate package ([K4os.Compression.LZ4.Streams](https://www.nuget.org/packages/K4os.Compression.LZ4.Streams)). |

Built-in zstd needs .NET 11. Which runtime Tessera targets is decided in [08](08-csharp-engineless-stack.md).

## Detail, micro-voxels and contraptions

- **No hard byte counts were found for Chisels & Bits or LittleTiles** [unverified]. The closest evidence is Chisels & Bits issue #890, "Chiselled water causes server OOM" ([GitHub](https://github.com/AlgorithmX2/Chisels-and-Bits/issues?q=size)) [community].
- **Minecraft's per-chunk limit on disk** is 1020 KiB inside a region file, with overflow into `.mcc` files ([Region format](https://minecraft.wiki/w/Region_file_format)) [community]. Paper carried a patch titled "Allow Saving of Oversized Chunks" ([patch](https://ayakael.net/mirrors/papermc/src/commit/0a76e7d1aabc4d531e85251c6f6fca75524ca7d1/Spigot-Server-Patches/0416-Allow-Saving-of-Oversized-Chunks.patch)). Tile-entity-heavy detail mods push against this.
- **Per-instance detail cost [derived]:** a 16³ sub-voxel cell stored per instance is 8 KiB at 2 B per voxel, or 512 B at 1 bit per voxel. 10,000 detailed cells without deduplication is therefore about 5–80 MB.
- **Fix [opinion]:** a content-addressed shape library (hash to canonical shape). Each placed piece then costs a shape ID, a material and an orientation. This matches the shape-catalogue idea in [01](01-off-grid-voxel-tech.md).

## Entities, machines and inventories

- **Create contraptions.** Minecart contraptions full of items exceeded the 2,097,152 B NBT limit and kicked players; the packet limit is 8,388,608 B ([report](https://lightrun.com/answers/creators-of-create-create-bug-crash-minecart-creations-with-too-much-nbt-data)) [community]. The 2,097,152 B figure is Minecraft's **network** NBT read limit, not a save cap. On disk the limit is the 1020 KiB per-chunk region limit above. (An earlier claim of a "~2 MB NBT cap since 1.19.3" was wrong: [MC-258210](https://bugs.mojang.com/browse/MC-258210) is a duplicate bug about command NBT size checks.)
- **Minecraft 1.20.5** replaced free-form item NBT with typed components that override per-item defaults ([1.20.5](https://www.minecraft.net/en-us/article/minecraft-java-edition-1-20-5)). An item stores only what differs from its defaults.
- **Minecraft moved entities out of chunk data in 20w45a (1.17).** They now live in a separate `entities` folder of NBT region files ([20w45a](https://minecraft.wiki/w/Java_Edition_20w45a)) [community].
- **Factorio's** biter commanders show that simulation state can dominate a save (see [Size anecdotes](#size-anecdotes-from-other-genres)).

## Robustness

### SQLite WAL

All from [sqlite.org/wal](https://www.sqlite.org/wal.html):

- A commit appends a record to the WAL file.
- Auto-checkpoint runs when a statement finishes and the WAL is 1000 pages or larger.
- With `synchronous=NORMAL`, "transactions are no longer durable and might rollback following a power failure or hard reset", but the database is not corrupted.
- If there is always at least one active reader, "no checkpoints will be able to complete and hence the WAL file will grow without bound". The unverified Luanti 8.5 GB `-wal` anecdote fits this mechanism.
- "The WAL file is part of the persistent state of the database and should be kept with the database if the database is copied or moved." This contradicts Vintage Story forum advice that the `-wal` file need not be copied. **Follow sqlite.org.**
- "WAL does not work over a network filesystem." All processes using the database must be on the same host. This matters for dedicated servers on network storage.

**Backups** ([VACUUM](https://www.sqlite.org/lang_vacuum.html)):

- `VACUUM INTO` writes a consistent, minimal-size snapshot of a live database. The target file must not already exist or must be empty.
- The backup API uses fewer CPU cycles and can run incrementally.
- An interrupted `VACUUM INTO` (power loss) can leave an incomplete, corrupt copy, so write it to a temporary name first.
- In .NET the backup API is exposed as `SqliteConnection.BackupDatabase` (see [.NET options](#net-options)).

### Versioning and recovery in other games

| Game | Technique | Source |
|---|---|---|
| Luanti | Version byte kept uncompressed, ahead of the zstd payload | [world_format.md](https://raw.githubusercontent.com/luanti-org/luanti/master/doc/world_format.md) |
| Veloren | Version magic; tries V3, then V2, then V1, and rewrites old records as V3 on the next save. Undecodable files are renamed `dat_backup_N`. | [source](https://docs.veloren.net/src/veloren_server/terrain_persistence.rs.html) |
| Minecraft | DataFixerUpper: schemas plus rewrite rules, MIT licensed, Java ([GitHub](https://github.com/Mojang/DataFixerUpper)). Keeps `level.dat_old` and locks the world with `session.lock` ([Level format](https://minecraft.wiki/w/Java_Edition_level_format)) [community]. | as linked |

No C# equivalent of DataFixerUpper was researched. Versioned migration functions per record type are probably enough at Tessera's scale [opinion].

### Atomic file replacement

For files outside SQLite (world metadata, config): write a temp file, fsync it, rename it over the target, then fsync the directory ([LWN](https://lwn.net/Articles/789600/)). How to do each step from .NET on Windows and Linux, especially the directory fsync, was not researched [unverified].

## Recommendations for Tessera

All items in this section are [opinion] unless they carry a source.

1. **Store nothing for untouched terrain.**
   - A chunk record (32³) exists only once a player or the simulation changes it.
   - Lighting, meshes, heightmaps, collision data and pathing caches are never stored.
   - Map tiles are regenerated from seed + deltas.
2. **Two delta modes per chunk.**
   - **Sparse:** a list of (15-bit local index, palette ref) pairs, about 3–4 B per changed voxel [derived: 32³ = 2^15]. Values are always *absolute*, never relative (Veloren's model), so a drifted baseline only affects voxels the player didn't edit.
   - **Snapshot:** palette + bit-packing + RLE, used once edits exceed about 10% of the chunk, or for structural builds.
   - On load or save, drop sparse entries that equal the generated block, as Veloren does.
   - Each record header holds the format version (uncompressed), the generator ID and version, and a 64-bit hash of the baseline it was diffed against.
3. **Generator pinning.**
   - Make the world generator data-driven (a versioned noise graph) and keep old generator versions loadable.
   - A region that contains deltas stays on its generator version. Optionally "bake" it into snapshots during an explicit upgrade, similar to Minecraft's `forceUpgrade`.
   - Untouched regions pick up the new generator, with Minecraft-style blending at the seams.
4. **Deterministic world generation.**
   - Material decisions use integer or fixed-point hash noise (SquirrelNoise5-style).
   - Float paths avoid library trig (use our own polynomial approximations) and must be checked for fused multiply-adds. The C/C++ advice is `-ffp-contract=off` and no fast-math; the .NET equivalent is an open question for [07](07-precision-determinism-budgets.md).
   - The scalar path is the reference implementation.
   - CI generates N seeds × M chunks and compares chunk hashes on every build, on Windows x64 and Linux x64 and with each SIMD path enabled. The Steam Deck is x86-64 (Zen 2) ([Steam Deck specs](https://www.steamdeck.com/en/tech/deck)). Add ARM64 if macOS or ARM targets are ever added.
5. **Storage container.**
   - One SQLite file per dimension in WAL mode, accessed through Microsoft.Data.Sqlite from a single dedicated writer thread behind a `WorldStore` interface (as in [02](02-platform-and-backend.md#persistence)). Microsoft.Data.Sqlite's async calls block anyway, so a dedicated thread is the natural shape.
   - Key chunks by a Morton-coded position stored as `INTEGER PRIMARY KEY`, so the key is the rowid and `SqliteBlob` can stream large records. With 21 bits per axis and 32 m chunks, a 64-bit key covers about ±33,500 km per axis [derived].
   - zstd level 3 for live writes, with a game-shipped dictionary trained by `ZstandardDictionary.Train`, and the dictionary ID stored in each record. Recompress cold regions at zstd 19 when idle.
   - LZ4 (K4os.Compression.LZ4) only for network traffic and the in-memory cache.
   - Run an explicit `PRAGMA wal_checkpoint(TRUNCATE)` on save and quit ([pragma docs](https://www.sqlite.org/pragma.html#pragma_wal_checkpoint)). Keep no long-lived readers. Use `BackupDatabase` or `VACUUM INTO` (to a temporary name) for backups.
6. **Detail.**
   - Shape library keyed by hash. A palette entry is {shapeID, material, orientation: 24 rotations + mirror}.
   - Free-transform sub-grids and contraptions are entities with a transform (fixed-point position plus compressed quaternion) and their own sparse chunk set, using the same codec.
   - Schematic placements are stored as {schematic hash, transform, overlay delta} and copied only when edited (copy-on-write).
7. **Entities and inventories.**
   - Entities live in a separate table (Minecraft made the same split in 1.17).
   - Ambient mobs are not persisted; they respawn from seeded rules.
   - Items are stored as a varint ID, a count, and a reference to an interned component blob (similar to Minecraft's 1.20.5 components).
   - Machines store minimal state; networks and caches are rebuilt on load.
   - Large records have hard caps and are chunked for streaming, on disk and over the network.

### Size estimates [derived, unvalidated]

The inputs below are assumptions, not measurements.

- **Untouched explored area:** about 0 B of terrain. An exploration bitmap and a few placed entities come to under 1–10 KB per km² [opinion], against about 37–54 MiB per km² for Minecraft [derived].
- **A 1 km tunnel with a 3 × 3 cross-section** is 9,000 changed voxels: about 27–36 KB as sparse deltas at 3–4 B each [derived], and perhaps 10 KB compressed [opinion].
- **A heavily built 128 × 128 × 64 m base** at 1 m voxels is 1,048,576 voxels, or 32 chunks of 32³ [derived]:

  | Component | Assumption | Estimate |
  |---|---|---|
  | Snapshots | 20 KB raw per chunk at 5 bits/voxel [derived]; 1–4 KB compressed [opinion] | 32–128 KB |
  | Shape library | 200 unique detail shapes at up to 512 B each, compressed | 20–100 KB |
  | Machines | 500 machines at about 50 B | ~25 KB |
  | Containers | 200 containers | ~30 KB |
  | **Total** | | **~0.1–0.3 MB** |

  Storing the same detail per instance instead of through the shape library would add 5–80 MB.

### Main risks and mitigations

| Risk | Mitigation [opinion] |
|---|---|
| Non-deterministic world generation silently changes what deltas mean | Baseline hash in every record; cross-platform CI hashing; write a snapshot whenever the hash doesn't match |
| Generator updates move unbuilt terrain | Pinning policy, blending at seams, clear patch notes |
| Large terraforming or explosions bloat sparse deltas | Automatic switch to snapshot mode |
| WAL growth or checkpoint starvation (as reported for Luanti) | Bounded checkpoints, no long-lived readers, `TRUNCATE` checkpoint on save |
| Corruption | Per-record checksum, quarantine bad records instead of crashing (like Veloren's `dat_backup_N`), rolling backups (cheap because saves are small) |
| Copying a live world without its `-wal` loses data | Checkpoint before copying, or copy through `BackupDatabase` / `VACUUM INTO` |
| Oversized contraption or container records | Hard caps, chunked records, streamed network sync |
| Multiplayer | Server-authoritative single writer, saves off the main thread, clients never persist world state |

## Open questions and unverified claims

- **zstd dictionary gains on voxel delta records** are unmeasured. Benchmark them, with `ZstandardDictionary`, before locking the format.
- **.NET floating-point determinism:** whether RyuJIT contracts multiply-adds into FMA, and whether `Math.Sin` and similar give identical bits on Windows and Linux. Not researched; see [07](07-precision-determinism-budgets.md) and [08](08-csharp-engineless-stack.md).
- **Cross-SIMD bit identity** for FastNoise2 is unclaimed by its README. Whether FastNoise2 has usable C# bindings was not checked. FastNoiseLite's C# port makes no determinism claim either.
- **.NET runtime target.** Built-in zstd needs .NET 11. On an older runtime a third-party binding would be needed; packages such as ZstdSharp.Port and NativeCompressions.Zstandard exist but were not evaluated (the search budget ran out). See [08](08-csharp-engineless-stack.md).
- **Microsoft.Data.Sqlite details** not checked: which SQLite version it bundles per platform, and how `SqliteBlob` behaves under WAL with a concurrent writer.
- **Atomic file replace from .NET** (temp file, flush, rename, directory fsync) on Windows and Linux.
- **A C# schema-migration approach** comparable to DataFixerUpper.
- **Unverified game figures:** Bedrock's 27 GB server case; the Luanti 10 GB + 8.5 GB WAL anecdote (source link dead); No Man's Sky's ~20k edit cap; Chisels & Bits and LittleTiles byte counts; whether Luanti stores every generated block; Astroneer's save layout.
- **LinearReader figures** are partly inconsistent on its own page. ChunkSqueeze does not state the Minecraft version tested.
- **All Tessera size estimates** are arithmetic on assumptions. Validate them with a prototype that writes real deltas, snapshots and shape-library records.

## See also

- [README.md](README.md): index and tag conventions
- [../decisions.md](../decisions.md): decisions log (engineless, C# / .NET)
- [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md): voxel worlds beyond the unit-cube grid (shape catalogues, free-transform grids)
- [02-platform-and-backend.md](02-platform-and-backend.md): engine options (superseded: Tessera is engineless); the backend, persistence and modding findings still apply
- [03-tooling-inspiration.md](03-tooling-inspiration.md): Create, Litematica, WorldEdit and other building tools
- [04-scope-and-skeleton.md](04-scope-and-skeleton.md): scope lessons, skeleton architecture, milestones
- [05-runtime-memory-and-lod.md](05-runtime-memory-and-lod.md): runtime memory, chunk streaming, rendering and far LOD
- [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md): coordinates, deterministic worldgen, budgets, profiling
- [08-csharp-engineless-stack.md](08-csharp-engineless-stack.md): .NET runtime and libraries for a custom engine
- [09-cpp-engineless-stack.md](09-cpp-engineless-stack.md): C++ libraries and tooling, for comparison
- [10-graphics-api-choice.md](10-graphics-api-choice.md): graphics API and shader language choice
- [11-ai-assisted-development.md](11-ai-assisted-development.md): structuring the codebase and workflow for one developer plus AI agents

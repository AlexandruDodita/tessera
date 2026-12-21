# Engine, platform and backend options

*Researched 2026-12-21 (light research). Confidence tags: see [README](README.md#conventions).*

> **Superseded in part (2026-12-21):** after this research, the developer ruled out engines, including Bevy and Godot, and Rust. Tessera will be built without an engine, in C# or C++. The engine recommendations below are kept as reference only. The architecture, persistence, modding and platform findings still apply. For the stack decision see [08](08-csharp-engineless-stack.md), [09](09-cpp-engineless-stack.md) and [10](10-graphics-api-choice.md).

This doc compares engines and languages for Tessera, lists what shipped voxel games are built on, and covers the backend choices that follow: server architecture, networking libraries, save storage, modding and target platforms. Memory, storage format details and coordinate precision have their own docs (see [See also](#see-also)).

## Key takeaways for Tessera

- **First choice is Rust + Bevy, pinned to one version, with our own voxel render pipeline** [opinion]. Veloren shows a full Rust stack works for a voxel game. The cost is no editor and a breaking Bevy release about every 4 months ([Bevy news](https://bevy.org/news/)), so upgrade only between milestones.
- **Fallback is Godot 4.8 with the voxel core in a Rust or C++ GDExtension** [opinion], if we want an editor and tools now. Do not use C# there if web builds matter: C# web export is still not official ([forum](https://forum.godotengine.org/t/is-there-an-update-on-exporting-c-projects-to-web/128821)).
- **Model the world as a terrain grid plus many voxel structures, each with its own transform and resolution.** Teardown (one grid per object) and Space Engineers 2 (blocks of many sizes on one 25 cm grid) are the closest shipped references. Replicate structures as entities and send edits as "place shape S at transform T", not per-block diffs [opinion].
- **Build server-authoritative from day one, with singleplayer running an integrated server**, as Minecraft and Hytale do ([Hytale](https://hytale.com/news/2025/11/hytale-modding-strategy-and-status)). Split the code into `sim`, `server` and `client` like Veloren [opinion].
- **Store worlds in SQLite (WAL mode) behind a `WorldStore` interface** [opinion]. Vintage Story and Luanti both use SQLite; Luanti warns LevelDB "suffers from serious reliability issues" ([Luanti docs](https://docs.luanti.org/for-server-hosts/database-backends/)). Avoid sled: its newest release is a 2024 alpha of 1.0 and its last stable release is from 2021 ([crates.io](https://crates.io/api/v1/crates/sled)).
- **Modding: data-driven JSON first, WASM (wasmtime) later for sandboxed code** [opinion]. Create-style contraptions and kinetics must be engine features with stable APIs, not something mods bolt on.
- **Ship Windows and Linux first and avoid OpenGL** [opinion]. Apple is dropping OpenGL, which already keeps Cubyz off macOS and is pushing Minecraft Java to Vulkan (see [Target platforms](#target-platforms)). Run the client natively on Windows, not in WSL2.
- **Expect ecosystem lag in Rust.** The latest lightyear release (0.30.0) still targets Bevy 0.19, two months after Bevy 0.20 shipped ([crates.io](https://crates.io/api/v1/crates/lightyear/0.30.0/dependencies)). Pin versions and check crates before each upgrade.

## Engine options

### Comparison

The ratings in this table are judgements [opinion].

| Option | Off-grid / custom rendering control | Multiplayer and server | Modding story | Maturity and churn | Cost and licence | Small-team fit |
|---|---|---|---|---|---|---|
| Bevy 0.20 | High (wgpu, render graph) | lightyear or replicon + renet; headless server is easy | wasmtime is native to Rust | Pre-1.0, no editor | MIT / Apache | High |
| Rust + wgpu, no engine | Highest | Build your own | Same as Bevy | Stable but slow to build | Free | Medium-high |
| Godot 4.8 + GDExtension | Medium (RenderingDevice) | High-level API is fine; headless export | GDScript, or Lua/WASM added on | Stable, has an editor; no C# web export | MIT | High |
| C# custom (OpenTK; Silk.NET [unverified]) | High | Build your own | Strong C# modder base | Stable | Free | Medium-high |
| Unity 6 | Medium | Netcode packages | C#, but hard to mod | ECS and CoreCLR still changing | Per-seat; trust risk | Medium |
| Unreal 5 + Voxel Plugin 2 | Smooth terrain, not block-like | Strong replication | Poor | Heavy | 5% royalty above $1M | Low |
| Zig (Cubyz-style) | High | Build your own | Build your own | Language is pre-1.0 | Free | Low-medium |

### Bevy (Rust)

- **Releases.** 0.20 is current, released 2026-10-08. Earlier: 0.19 on 2026-06-19 (added BSN scenes), 0.18 on 2026-01-13, 0.17 on 2025-09-30 ([Bevy news](https://bevy.org/news/), [0.20](https://bevy.org/news/bevy-0-20/), [0.19 summary](https://alternativeto.net/news/2026/6/bevy-0-19-brings-next-gen-scenes-faster-rendering-contact-shadows-and-new-feathers-widgets/), [0.18](https://bevy.org/news/bevy-0-18/)). Each is a breaking release with a migration guide, roughly every 4 months.
- **No editor yet.** The Feathers widgets are described as building blocks for a future editor, and a `.bsn` scene asset format is planned ([0.20](https://bevy.org/news/bevy-0-20/)).
- **Rendering.**
  - Shaders moved to WESL ([GameDev.net](https://gamedev.net/news/6348-bevy-020-rust-powered-game-engine-released/)).
  - Solari path tracing now runs on macOS, and mesh shaders are not supported on web ([0.20](https://bevy.org/news/bevy-0-20/)).
- **Fit.** Built on wgpu, so it suits a team that will write its own voxel renderer [opinion]. Still pre-1.0.

### Godot 4.x

- **Releases.**
  - 4.6 (2026-01-26) made Jolt the default 3D physics engine for new projects and dropped its experimental label ([release](https://godotengine.org/releases/4.6/), [Phoronix](https://phoronix.com/news/godot-4.6-released)).
  - 4.7 (2026-06-18) added HDR output ([release](https://godotengine.org/releases/4.7/), [Phoronix](https://phoronix.com/news/godot-4.7-released)).
  - 4.8 is the new stable branch. Its announcement is dated 2026-12-10 on the blog, after RC 3 on 2026-12-08 ([blog](https://godotengine.org/blog/), [release](https://godotengine.org/releases/4.8/)). It requires .NET 10 for C#.
- **C# web export is still not official.** A March 2026 maintainer quote says "we cannot commit to a specific timeline yet". Only a draft PR (#106125) and a community build exist ([forum](https://forum.godotengine.org/t/is-there-an-update-on-exporting-c-projects-to-web/128821)). The 4.8 release page does not mention it ([release](https://godotengine.org/releases/4.8/)).
- **Networking.** The high-level multiplayer API uses ENet (`ENetMultiplayerPeer`) by default ([docs](https://docs.godotengine.org/en/stable/tutorials/networking/high_level_multiplayer.html)).
- **Zylann's voxel module.**
  - Available as a C++ module or a GDExtension ([docs](https://voxel-tools.readthedocs.io/en/latest/getting_the_module/)).
  - Has a `VoxelTerrainMultiplayerSynchronizer`, but multiplayer is still only an "area of interest" on its roadmap ([changelog](https://voxel-tools.readthedocs.io/en/latest/changelog/)).
  - Assumes terrain on a single grid, so off-grid structures would be our own code [opinion].

### Unity 6

- **Pricing.**
  - The Runtime Fee was cancelled on 2024-09-12 ([Unity](https://unity.com/blog/unity-is-canceling-the-runtime-fee)).
  - From 2025-01-01, Personal is free up to $200k revenue and funding, and Pro costs $2,200 per seat per year ([Unity](https://unity.com/blog/news/plan-pricing-and-packaging-updates)).
  - A further 5% rise to $2,310 per seat on 2026-01-12, and Havok being removed from Pro plans, were reported but are not on that page [unverified].
- **Core still changing.**
  - "ECS for all" is arriving piece by piece across Unity 6.x. ECS became core packages in 6.4 to 6.6, and GameObjects and Entities are moving to a shared EntityId ([Dec 2025 status](https://discussions.unity.com/t/ecs-development-status-december-2025/1699284/1), [6.6 status](https://discussions.unity.com/t/ecs-development-status-for-unity-6-6/1724480)).
  - The CoreCLR migration is also in progress ([Digital Production](https://digitalproduction.com/2025/11/26/unitys-2026-roadmap-coreclr-verified-packages-fewer-surprises/)).

### Unreal Engine 5

- **Licence.** 5% royalty on lifetime gross above $1M. Sales on the Epic Games Store pay no royalty ([licence](https://www.unrealengine.com/en-US/license)).
- **Voxel Plugin 2.**
  - Built for smooth, SDF-style terrain with runtime Nanite and Lumen ([80.lv](https://80.lv/articles/voxel-plugin-2-for-unreal-engine-5-announced/)).
  - Targets UE 5.6 and 5.7 only, and its own docs say it "can be buggy" ([docs](https://voxelpluginvitedocs.pages.dev/2.0p8)).
- **Downsides.** Slow C++ iteration and hard to mod [opinion].

### Custom engines

| Stack | Example | Notes |
|---|---|---|
| Rust + wgpu | Veloren | Authoritative server crate, separate from client ([Veloren book](https://book.veloren.net/contributors/developers/codebase-structure.html)) |
| C# + OpenTK | Vintage Story | Built on a fork of the ManicDigger engine ([VS wiki](https://wiki.vintagestory.at/index.php/Modding:Understanding_the_VS_Engine)) |
| Java + LWJGL | Minecraft Java | Moving from OpenGL to a multithreaded Vulkan renderer because Apple is dropping OpenGL; snapshot testing was due around summer 2026 ([minecraft.net](https://www.minecraft.net/en-us/article/another-step-towards-vibrant-visuals-for-java-edition), [Tom's Hardware](https://www.tomshardware.com/video-games/after-17-years-minecraft-java-edition-starts-replacing-opengl-with-a-vulkan-multi-threaded-renderer-update-will-prove-a-boon-for-performance-and-modding)) |

### Zig

- **Cubyz** is the main example. Its Java-to-Zig rewrite started in August 2022 and it released v0.0.0 in October 2025 ([GitHub](https://github.com/pixelguys/cubyz)).
- It has LOD and 3D chunks with no height limit. It has no macOS support because it needs OpenGL 4.3 ([GitHub](https://github.com/pixelguys/cubyz)).
- Zig is pre-1.0 and few developers know it, which matters for hiring [opinion]. Cubyz's LOD work is still worth studying.

## What shipped voxel games use

| Game | Stack | Lesson for Tessera |
|---|---|---|
| Minecraft Java / Bedrock | Java + LWJGL, moving to Vulkan (see above). Bedrock is C++ [unverified] | Singleplayer runs on an integrated server; mods are Java |
| Vintage Story | C#, OpenTK, SQLite saves ([VS wiki](https://wiki.vintagestory.at/index.php/Modding:VCDBS_format)) | C# DLL mods plus JSON assets |
| Hytale | The founders bought it back from Riot on 2025-11-17 and returned to the "legacy" C# + Java engine, dropping the cross-platform rewrite ([PC Gamer](https://www.pcgamer.com/games/adventure/hytale-is-saved-riot-sells-cancelled-game-back-to-original-co-founder-who-promises-to-take-it-back-to-the-original-vision-for-hytale)). Early access since 2026-01-13. C# as the client language comes from press reports only [unverified] | Server plugins are Java JARs, data is JSON, no client mods, and singleplayer "joins a local server". Server source was planned for 1 to 2 months after launch ([Hytale](https://hytale.com/news/2025/11/hytale-modding-strategy-and-status)). Plugin APIs still break in Update 8 and 9, Dec 2026 ([patch notes](https://hytale.com/news/2026/12/pre-release-patch-notes-update-9)) |
| Veloren | Rust, wgpu, specs ECS ([Veloren book](https://book.veloren.net/contributors/developers/ecs.html)). Its network crate enables QUIC (quinn) by default ([Cargo.toml](https://gitlab.com/veloren/veloren/-/raw/master/network/Cargo.toml)); TCP support is [unverified] | A full Rust stack is workable |
| Luanti | C++ with a Lua API. Moved to SDL2 in 5.12, May 2025 ([blog](https://blog.luanti.org/2025/05/24/5.12.0-released/)). 5.15 (Jan 2026) removed the non-SDL2 Irrlicht devices; 5.16.1 released 2026-05-10 ([changelog](https://docs.luanti.org/about/changelog/)) | Lua modding; pluggable database backends |
| Teardown | Custom engine on OpenGL 3.3, voxel ray tracing for secondary effects [community] ([breakdown](https://juandiegomontoya.github.io/teardown_breakdown.html)). Objects are separate voxel volumes. The author's newer engine uses sparse 8×8×8 chunks ([80.lv](https://80.lv/articles/see-what-s-new-in-teardown-creator-s-custom-voxel-physics-engine)) | Closest model to off-grid: each object has its own grid and transform |
| Enshrouded | Keen Games' in-house Holistic engine ([FAQ](https://enshrouded.com/FAQ)); Vulkan per a single press source [unverified] ([PCGH](https://www.pcgameshardware.de/Enshrouded-Spiel-74267/Specials/Test-Release-Steam-Gameplay-1438724/)) | Voxels serve both terrain and building |
| Space Engineers 2 | VRAGE3 uses one 25 cm grid where blocks of any size (0.25 m, 0.5 m, 2.5 m and up) coexist ([SE2](https://spaceengineersgame.com/vrage3-25cm-unified-grid-system)) | Strong reference for building at several resolutions |

## Backend architecture

### Server-authoritative with an integrated server

- Singleplayer runs a local server in the same process. Minecraft and Hytale both do this ([Hytale](https://hytale.com/news/2025/11/hytale-modding-strategy-and-status)).
- Split the code into `shared/sim`, `server` (a headless binary) and `client` from day one, as Veloren's crates do [opinion] ([Veloren book](https://book.veloren.net/contributors/developers/codebase-structure.html)).
- A fixed tick of 20 to 30 Hz is typical [opinion]. Minecraft runs at a fixed 20 ticks per second [community] ([Minecraft Wiki](https://minecraft.wiki/w/Tick)).

### Replicating an off-grid world

These are design proposals, not facts [opinion].

- Treat the world as a terrain grid plus many voxel structures, each with its own transform and resolution (Teardown and SE2 style).
- Replicate structures as entities: a transform plus a voxel-volume asset id.
- Sync edits as compact operations ("place shape S at transform T"), not as per-block diffs.
- Stream terrain chunks by area of interest, with delta encoding and zstd compression.

### Networking libraries

| Library | Ecosystem | What it gives you | Status |
|---|---|---|---|
| lightyear | Bevy | Prediction and rollback, interpolation, replication through Replicon. Transports: UDP, WebTransport, WebSocket, Steam ([releases](https://github.com/cBournhonesque/lightyear/releases)) | Latest release 0.30.0 (2026-09-14) depends on Bevy 0.19 ([crates.io](https://crates.io/api/v1/crates/lightyear/0.30.0/dependencies)). The main branch (0.31.0, unreleased) has moved to Bevy 0.20 ([Cargo.toml](https://raw.githubusercontent.com/cBournhonesque/lightyear/main/Cargo.toml)) |
| renet | Rust | `renet_netcode` for UDP, `renet_steam` for Steam ([GitHub](https://github.com/lucaspoffo/renet)) | Fork: renet2 ([GitHub](https://github.com/UkoeHB/renet2)) |
| Valve GameNetworkingSockets | C++ | v1.5 released 2026-04-28 ([Phoronix](https://phoronix.com/news/gamenetworkingsockets-1.5)) | Rust bindings are early and community-written |
| Godot high-level multiplayer | Godot | ENet by default ([docs](https://docs.godotengine.org/en/stable/tutorials/networking/high_level_multiplayer.html)), plus the voxel module's synchronizer | See Godot section |

## Persistence

| Format | Used by | Notes |
|---|---|---|
| Anvil region files | Minecraft | A `.mca` file holds 32×32 chunks behind an 8 KiB header (offset table plus timestamp table). Chunk payloads are NBT [community] ([wiki](https://minecraft.fandom.com/wiki/Region_file_format)) |
| SQLite | Vintage Story, Luanti (default) | Vintage Story's save uses very few SQLite features ([VS wiki](https://wiki.vintagestory.at/index.php/Modding:VCDBS_format)) |
| LevelDB | Luanti (optional) | Luanti's docs say it "suffers from serious reliability issues" ([Luanti docs](https://docs.luanti.org/for-server-hosts/database-backends/)) |
| PostgreSQL | Luanti (large servers) | Recommended by Luanti for large servers ([Luanti docs](https://docs.luanti.org/for-server-hosts/database-backends/)) |
| sled (Rust) | none found | Newest version is 1.0.0-alpha.124 from 2024-10-11; newest stable is 0.34.7 from 2021-09-12 ([crates.io](https://crates.io/api/v1/crates/sled)) |

**Recommendation** [opinion]: SQLite in WAL mode, one blob per chunk or region, plus a table for structures and entities. Put it behind a `WorldStore` trait so region files can replace it later. RocksDB and LMDB were not researched. Size and format details belong in [06-world-storage.md](06-world-storage.md).

## Modding

| Approach | Used by | Power | Sandbox | Notes |
|---|---|---|---|---|
| Data-driven JSON (blocks, items, recipes, worldgen) | Hytale, Vintage Story | Low to medium | Safe | Do this first [opinion] |
| Lua | Luanti | Medium | Moderately sandboxable [opinion] | Easy to learn |
| C# assemblies | Vintage Story | Full | None (full trust) | Proven mod culture |
| Java JARs | Minecraft, Hytale server | Full | None (full trust) | Hytale cites "safety concerns" and wants sandboxed visual scripting long term ([Hytale](https://hytale.com/news/2025/11/hytale-modding-strategy-and-status)) |
| WASM (wasmtime, component model) | No shipped voxel game found [unverified] | High | Real sandbox, deterministic, many source languages | Bevy has wasvy, which is alpha ([docs.rs](https://docs.rs/crate/wasvy/latest)). wasmtime cannot run inside the browser [community] ([design doc](https://iron-curtain-engine.github.io/iron-curtain-design-docs/modding/wasm-modules.html)) |

**For a Create-style mod culture** [opinion]: Create relies on deep engine hooks for kinetics and contraptions. Build "moving voxel assemblies" and a kinetic or logistics graph into the engine as stable APIs. Expose them through JSON plus WASM, and allow trusted native plugins only on servers.

## Platform and development notes

### Target platforms

- Windows and Linux first [opinion]. Steam Deck works through native Vulkan or Proton.
- macOS needs Metal or a Vulkan translation layer. OpenGL is a dead end there: Cubyz cannot ship on macOS because it needs OpenGL 4.3 ([GitHub](https://github.com/pixelguys/cubyz)), and Minecraft Java is leaving OpenGL partly because Apple is dropping it ([minecraft.net](https://www.minecraft.net/en-us/article/another-step-towards-vibrant-visuals-for-java-edition)).
- Web through WebGPU is possible with wgpu, but you lose mesh shaders ([Bevy 0.20](https://bevy.org/news/bevy-0-20/)) and wasmtime. Treat web as a later spinoff, for example a schematic viewer [opinion].

### Developing on WSL2

- Vulkan in WSL2 goes through Mesa's "dozen" driver on top of D3D12, which reports itself as non-conformant and for "testing use only" ([Phoronix](https://www.phoronix.com/news/Mesa-Dozen-VLK-D3D12)).
- Users report silent fallback to llvmpipe software rendering [community] ([wslg issue](https://github.com/microsoft/wslg/issues/1399)).
- Build and run the client natively on Windows. Use WSL2 for the headless server, tests and CI [opinion].

### Team, hiring and iteration

- Unity and Unreal have the largest talent pools, and C# has the largest modder pool [unverified].
- Rust has a small but strong community [opinion]. Bevy needs an upgrade about every 4 months ([Bevy news](https://bevy.org/news/)).
- Rust compile times can be kept manageable with dynamic linking and a workspace split [unverified].

## Recommended stacks

All of this section is [opinion].

1. **Rust + Bevy, version pinned, with a custom voxel render pipeline (first choice).**
   - Bevy provides ECS, assets, input and UI. We write voxel meshing or ray marching ourselves in wgpu/WESL.
   - Crates: `sim`, `server`, `client`. Networking with lightyear or replicon + renet. Storage with SQLite (rusqlite). Mods with JSON plus wasmtime.
   - Veloren proves the Rust stack. Bevy's ECS suits many voxel structures, each with its own transform.
   - Cost: no editor, and an upgrade about every 4 months. Upgrade only between milestones, and only once the networking crates have caught up.
2. **Godot 4.8 + a Rust or C++ GDExtension voxel core (if we want an editor and tools now).**
   - Godot gives the editor, UI, audio, Jolt physics and export pipelines. The off-grid voxel and meshing core lives in GDExtension, with Zylann's module as reference or for terrain.
   - Run a separate headless authoritative server.
   - Avoid C# if web builds matter.
3. **C#/.NET custom engine (the Vintage Story route), to maximise mod culture.**
   - Good iteration speed, a large C# modding talent pool, and C# DLL mods are proven by Vintage Story.
   - Costs: garbage-collector tuning and no sandbox. Add WASM later for untrusted mods.

**Avoid:**

- Unreal: Voxel Plugin 2 is built for smooth terrain, and Unreal games are hard to mod.
- Unity: pricing trust, and the core ECS and runtime are still changing.
- Zig for a team, though Cubyz's LOD work is worth studying.

## Open questions and unverified claims

- **Unity 2026 pricing.** The 5% rise to $2,310 per Pro seat (2026-01-12) and Havok's removal from Pro are not on the cited Unity page, which only covers the 2025 change [unverified]. Check Unity's current plans page if Unity comes back into consideration.
- **Minecraft Java's Vulkan renderer.** Snapshot testing was due around summer 2026. Neither source could be loaded on 2026-12-21, so the current status is unknown.
- **Godot C# web export.** No sign of it in 4.8, but only page 1 of the forum thread (to April 2026) was read.
- **Hytale.** Whether the server source was released 1 to 2 months after launch, as planned, was not checked. The C# client is from press reports only [unverified].
- **Bedrock is C++, Enshrouded uses Vulkan, Veloren supports TCP** [unverified].
- **Silk.NET** as a C# graphics binding was not researched [unverified].
- **No shipped voxel game uses WASM mods.** This is "none found", not a confirmed absence [unverified].
- **Storage engines.** RocksDB and LMDB were not researched. See [06-world-storage.md](06-world-storage.md).
- **Talent pools and Rust compile-time mitigation** are general claims without a source [unverified].
- **Version churn.** Bevy, Godot, lightyear and Hytale all move fast. Recheck crates.io and the release pages before committing to versions.

## See also

- [README.md](README.md): index and tag conventions
- [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md): voxel worlds beyond the unit-cube grid (how to represent off-grid structures)
- [03-tooling-inspiration.md](03-tooling-inspiration.md): building and automation tooling (Create, Litematica, editors, other games)
- [04-scope-and-skeleton.md](04-scope-and-skeleton.md): scope lessons, skeleton architecture, milestone ladder, risks
- [05-runtime-memory-and-lod.md](05-runtime-memory-and-lod.md): runtime memory, chunk streaming, rendering and far LOD
- [06-world-storage.md](06-world-storage.md): on-disk world size and persistence
- [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md): coordinates, determinism, performance budgets, profiling

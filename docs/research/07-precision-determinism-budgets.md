# Precision, determinism, bandwidth and budgets

*Researched 2026-12-21, fact-checked the same day. Confidence tags: see [README](README.md#conventions).*

This doc covers four things: keeping positions precise in an infinite world, making world generation bit-exact on every platform Tessera ships on, what multiplayer chunk traffic costs, and which hardware to target. Its [Budgets](#budgets) section is the project's single budget sheet for RAM, VRAM, frame time, streaming and network. The perf harness that will validate those budgets is described under [Recommendations](#recommendations-for-tessera).

## Key takeaways for Tessera

- **Never store an absolute float position.** Keep an integer chunk key plus a small float offset inside the chunk, and give the GPU only camera-relative floats. In Minecraft, float jitter is visible from about 4,096 blocks ([minecraft.wiki](https://minecraft.wiki/w/Far_Lands_(Java_Edition))). `System.Numerics.Vector3` holds single-precision floats only ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.vector3)), so Tessera needs its own world-position type [opinion].
- **World generation must be bit-exact on Windows and Linux, x64 and ARM64.** Build it from integer hashes, fixed point, or plain `+ - * / sqrt` float maths. In .NET:
  - Keep `Math.Sin` and similar functions out of worldgen. They call the C runtime, and results "may differ between different operating systems or architectures" ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.math.sin)).
  - Ban the `*Estimate` and `*Native` vector APIs, and any float reduction whose order depends on the width of `Vector<T>`.
  - Nothing documents whether RyuJIT ever fuses `a*b+c` into an FMA on its own. A CI job must compare worldgen hashes across platforms.
- **Gameplay physics does not need cross-platform determinism.** With server-authoritative state sync and quantization, Gaffer on Games' state-sync demo stayed in sync under 256 kbit/s; naive snapshots needed about 18 Mbit/s ([Gaffer](https://gafferongames.com/post/state_synchronization/)). Same-binary determinism is enough for replays and tests, and BepuPhysics v2 and Jolt both offer it ([Bepu Q&A](https://github.com/bepu/bepuphysics2/blob/master/Documentation/QuestionsAndAnswers.md), [Jolt](https://jrouwe.github.io/JoltPhysics/index.html)).
- **Split the seed.**
  - Clients generate untouched terrain from a public terrain-shape seed.
  - Ores, loot and structure contents come from a server-secret salt and are sent only when revealed. A client that knows the full seed knows "the real location of every generated ore" ([Paper](https://docs.papermc.io/paper/anti-xray)).
  - Streaming full chunks instead would cost roughly 6-31 Mbit/s at Steam Deck flight speeds, far above the 4 Mbit/s burst budget [derived].
- **One budget sheet, with starting numbers** [opinion]:
  - Steam Deck: target 2.5 GB process RAM plus 1.5 GB VRAM, both drawn from one shared 16 GB pool, with a hard ceiling of 5 GB combined.
  - Typical desktop (16 GB RAM, 8 GB VRAM): target 4 GB RAM plus 4 GB VRAM, with a ceiling of 5 GB each.
- **One streaming requirement covers every target.** To keep up with fast flight at 40 blocks/s on a diagonal, each worker thread must generate, light and mesh a full 32³ chunk in about 12 ms, roughly 2.7M voxels/s [derived]. That is about C2ME's single-thread rate and twice vanilla Minecraft's ([C2ME](https://modrinth.com/mod/c2me-fabric)).
- **Build the perf harness in milestone 1.** It needs headless `bench-worldgen` and `bench-mesh` tools, a scripted `flythrough`, memory budgets as hard asserts, and a cross-platform worldgen hash job. Every number in this doc is a starting budget until that harness measures it [opinion].

## Floating-point precision far from the origin

### Where float32 breaks

Minecraft shows two separate failure modes ([minecraft.wiki](https://minecraft.wiki/w/Far_Lands_(Java_Edition))):

- **The Far Lands** start at about X/Z = 12,550,821. They come from integer overflow, not float error. Noise input grows by 171.103 units per block, and 2³¹ / 171.103 ≈ 12,550,824. The overflow was fixed in Beta 1.8.
- **Float jitter** is a separate problem:
  - visible in rendering from about 4,096 blocks;
  - the position error reaches a whole block past 8,388,608 (2²³) blocks;
  - terrain flickers at 2²⁸.

Single-precision step sizes, from the Godot large-world docs ([Godot](https://docs.godotengine.org/en/stable/tutorials/physics/large_world_coordinates.html)):

| Distance from origin (m) | float32 step | Godot docs note |
|---|---|---|
| 2,048 to 4,096 | ~0.24 mm [derived] | Limit for first-person games |
| 4,096 to 8,192 | ~0.5 mm | Limit for third-person games |
| 32,768 to 65,536 | ~3.9 mm | "double usually needed beyond this" |
| Over 262,144 | ~3 cm | |

[derived] Assume 1 block = 1 m and micro-voxels of 1/16 block. An absolute float32 coordinate then cannot address individual micro-voxels past 524,288 m (2¹⁹). The sub-millimetre precision that smooth rendering needs is gone after about 4-8 km.

### How engines and libraries handle it

| Engine or library | Approach |
|---|---|
| **Unreal Engine 5** (Large World Coordinates) | Uses doubles on the CPU. The current docs (UE 5.9) say "The default WORLD_MAX size is 88 million kilometers". 21 km was the UE 5.0 beta default, and setting `UE_USE_UE4_WORLD_MAX` now reverts to 21 km ([Epic](https://dev.epicgames.com/documentation/unreal-engine/large-world-coordinates-in-unreal-engine-5)). Rendering converts early to camera-relative "translated world space". Before 5.4, shaders used tile plus offset (TileSize 256k), which jittered near tile edges. Since 5.4, two-float "DoubleFloat" types fix that ([Epic rendering](https://dev.epicgames.com/documentation/en-us/unreal-engine/large-world-coordinates-rendering-in-unreal-engine-5)). |
| **Godot** | Needs a custom `precision=double` build, which costs performance and memory. Shaders still use float and emulate double. Triplanar mapping, world-space GPU particles and `world_vertex_coords` still jitter. Server and clients must use the same build type ([Godot](https://docs.godotengine.org/en/stable/tutorials/physics/large_world_coordinates.html)). |
| **Bevy `big_space` 0.13.0** (Rust) | Stores an integer `CellCoord` plus an f32 `Transform` inside the cell. That is about 64 bits with i32 cells, and cells can go up to i128. Grids nest, so a rotating frame such as a planet or a ship holds its children at high precision ([docs.rs](https://docs.rs/big_space)). |

All three follow the same rule. The authoritative position is integers plus a small local float, and the GPU only ever sees camera-relative float32.

**Free-transform sub-grids (contraptions, ships).** The `big_space` nested-grid pattern fits Tessera's voxel bodies. Store each sub-grid's pose as an integer anchor cell, a float offset inside that cell, and a rotation. Never store an absolute float world position. No source describes how Valkyrien Skies or Create store poses internally, so this is design reasoning [opinion].

### Large coordinates in C#

These are the C#/engineless equivalents of the engine features above:

- **The standard library.** `System.Numerics.Vector3` "represents a vector with three single-precision floating-point values" ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.vector3)). The SIMD types do have double lanes, such as `Vector128<double>` ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.intrinsics.vector128.fusedmultiplyadd)). No double-precision 3D game-maths vector was found in `System.Numerics` [unverified].
- **Silk.NET.Maths** describes itself as "akin to System.Numerics.Vectors, only with extra types and generics", where "any numerical type can be used rather than just float", double included. Version 2.23.0 was last updated 2026-01-23 ([NuGet](https://www.nuget.org/packages/Silk.NET.Maths)).
- **No C# equivalent of `big_space` was found.** The pattern is small enough to write ourselves: a `WorldPos` struct with `int` chunk coordinates and a `Vector3` local offset that rebases when the offset leaves the cell. Use `long` for intermediate block maths [opinion].

## Determinism

### What has to be deterministic

| System | Required level [opinion] | Why |
|---|---|---|
| World generation | Bit-exact on every OS, CPU and .NET version for a given generator version | Saves store only deltas from worldgen, clients generate terrain from the seed, and far LOD is generated from the same noise (see [06](06-world-storage.md), [05](05-runtime-memory-and-lod.md)) |
| Gameplay physics | Same binary only | The server is authoritative. Gaffer: "we don't need perfect determinism to stay in sync" ([Gaffer](https://gafferongames.com/post/state_synchronization/)) |
| Replays and automated tests | Same binary | Tests run against a fixed build |

### Physics engines

| Engine | Same machine | Across platforms | Access from C# |
|---|---|---|---|
| **BepuPhysics v2** (pure C#) | Deterministic when single-threaded, or multithreaded with `Simulation.Deterministic = true`. That flag defaults to false and has "a slight performance impact". Every interaction, including adds and removes, must replay in the same order. | Only with "exactly the same architecture". In general this would need software floats or fixed point, which the library does not ship. Results are not guaranteed across library versions ([Bepu Q&A](https://github.com/bepu/bepuphysics2/blob/master/Documentation/QuestionsAndAnswers.md)). | Native C# |
| **Jolt v5.7.0** (C++) | Always deterministic with the same binary. | Needs the `CROSS_PLATFORM_DETERMINISTIC` build flag. That costs about 8%, requires precise FP mode and no FP contraction, and uses Jolt's own trig, sort and hash. Verified on MSVC 2022, clang, gcc and emscripten across x86, ARM and RISC-V, though the docs call it "less tested" ([Jolt](https://jrouwe.github.io/JoltPhysics/index.html), [release notes](https://raw.githubusercontent.com/jrouwe/JoltPhysics/master/Docs/ReleaseNotes.md)). | JoltPhysicsSharp 2.30.0 (last updated 2026-11-29): "bindings for JoltPhysics using joltc" targeting .NET 10 and 11 ([GitHub](https://github.com/amerkoleci/JoltPhysicsSharp), [NuGet](https://www.nuget.org/packages/JoltPhysicsSharp)). Neither page mentions double precision or the cross-platform flag [unverified]. |
| **Rapier** (Rust, reference only) | Deterministic on the same machine, version and compiler by default. | Needs the `enhanced-determinism` feature and IEEE-754-2008 targets. Trig must come from nalgebra's `ComplexField`. The feature cannot be combined with `simd8`, but the parallel solver matches the serial one ([Rapier](https://www.rapier.rs/docs/user_guides/rust/determinism)). | No C# binding was looked for. Rust is out per [decisions](../decisions.md). |

Godot-Rapier v0.35 (2026-08-08) says its builds have both the parallel SIMD solver and cross-platform determinism always on ([blog](https://godot.rapier.rs/blog/v0-35-0)). The fact-check judged this probably not a real conflict with the Rapier docs. Rapier bars only `simd8`, and Godot-Rapier likely uses the 4-lane SIMD path. The point is moot under a server-authoritative design anyway.

### Compiler and language traps

| Toolchain | Behaviour | Source |
|---|---|---|
| **C/C++, clang 14+** | Defaults to `-ffp-contract=on`, which fuses multiply-adds. This gave different results on aarch64 than on x86; the issue was closed as expected behaviour. Pass `-ffp-contract=off`. An earlier claim that this happens "even at -O0" is not confirmed. | [LLVM discourse](https://discourse.llvm.org/t/fp-contraction-fma-on-by-default/64975), [llvm #54927](https://github.com/llvm/llvm-project/issues/54927) |
| **C runtime libm** | `sin`, `exp` and `ln` differ in the last ulp between glibc, MSVC, macOS and wasm. | [alice-det-math](https://docs.rs/alice-det-math) |
| **Rust** (reference) | RFC 3514 specifies `+ - * / % sqrt mul_add` and casts; only NaN bits are non-deterministic. The claim that rustc never fuses into an FMA implicitly was not confirmed by a source. | [RFC 3514](https://rust-lang.github.io/rfcs/3514-float-semantics.html) |
| **Java** (reference) | Always strict since JDK 17 (JEP 306). | [JEP 306](https://openjdk.org/jeps/306) |
| **.NET** | See the next section. | |

The C/C++ rows still matter for Tessera. They apply to any native library it calls (Jolt, FastNoise2) and to the small native core that [decisions](../decisions.md) allows if profiling demands one [opinion].

### .NET floating point for deterministic worldgen

| API or behaviour | What the docs say | Rule for worldgen code [opinion] |
|---|---|---|
| `Math.Sin` (and probably the other transcendental `Math` functions [unverified]) | "This method calls into the underlying C runtime, and the exact result or valid input range may differ between different operating systems or architectures." ([Math.Sin](https://learn.microsoft.com/en-us/dotnet/api/system.math.sin)) | Ban. Use integer or fixed-point maths, or polynomials built from `+ - * /`. |
| `Math.FusedMultiplyAdd` (.NET Core 3.0+) | Returns `(x * y) + z` "rounded as one ternary operation", computed "as if to infinite precision" ([docs](https://learn.microsoft.com/en-us/dotnet/api/system.math.fusedmultiplyadd)). | Allowed where a fused result is wanted, because rounding is defined. |
| `Vector128.FusedMultiplyAdd` (.NET 9+) | Same single-rounding definition, per element ([docs](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.intrinsics.vector128.fusedmultiplyadd)). | Allowed. |
| `Vector128.MultiplyAddEstimate`, `Vector3.MultiplyAddEstimate` (.NET 9+) | On hardware with FMA it "might return a result that was rounded as one ternary operation". Without it, it "might just return (left * right) + addend" ([docs](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.intrinsics.vector128.multiplyaddestimate)). | Ban: the result depends on the CPU. |
| `Vector3.MinNative`, `MaxNative`, `ClampNative` | Use "platform specific behavior for `NaN` and `NegativeZero`" ([Vector3](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.vector3)). | Ban. Use `Min`, `Max` and `Clamp`. |
| `Vector<T>` | "The count of Vector<T> instances is fixed, but its upper limit is CPU-register dependent." ([docs](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.vector-1)) | No float reductions over `Vector<T>` in worldgen. A different lane count adds in a different order, which changes rounding. Use fixed-width `Vector128` or integers. |
| Implicit FMA contraction by RyuJIT | No documented policy was found ([Stack Overflow mirror](https://kiwix.lema.org/stackoverflow.com_en_all_2023-11/questions/53989518/floating-point-determinism-for-gamedev-in-net-core) [community]). | [unverified]. Catch it with the cross-platform hash job. |

### Lessons from shipped games and libraries

- **Realms of Ruin** (Frontier, GDC 2024) shipped on PC, PS5, Xbox and Linux servers ([GDC slides](https://media.gdcvault.com/gdc2024/Slides/GDC+slide+presentations/Pollard_Bradley_CrossPlatformDeterminism+2024-03-26+09.34.19.pdf)):
  - They switched to fixed point and blocked `float` at compile time in the simulation.
  - Uninitialised padding bytes were the most common cause of desyncs.
  - The C# equivalent would be to put worldgen in its own assembly, use an analyzer or banned-API list to block `float`, `double` and `Math` there, and hash fields rather than raw struct bytes [opinion].
- **SquirrelNoise5** (GDC 2017, CC-BY-3.0) is an integer position hash, bit-exact by construction ([docs.rs](https://docs.rs/crate/squirrel_noise5/1.1.1)). It uses integers only, so a C# port keeps that property [opinion].
- **FastNoise2** (C++):
  - Speed: on AVX2, 3D Perlin runs at 261.10M points/s and Simplex at 268.44M points/s, on a 7820X at 4.9 GHz ([GitHub](https://github.com/Auburn/FastNoise2)).
  - Determinism: it picks a SIMD level at runtime. The README makes no claim of identical output across SIMD levels and warns that MSVC SIMD bugs give incorrect output. Treat it as non-deterministic until tested.
  - C# bindings were not checked [unverified].

## Multiplayer bandwidth

### Minecraft's chunk packets

- A chunk column is 24 sections in the 384-block overworld. Each section is a paletted container ([protocol wiki](https://minecraft.wiki/w/Java_Edition_protocol/Chunk_format)):
  - 0 bits per entry when the whole section is one block;
  - 4-8 bits per entry with an indirect palette;
  - 15 bits per entry with direct global IDs.
- Empty sections need not be sent. The switch to global IDs above 8 bits is an in-memory and network rule. On disk, the palette is always written ([chunk format](https://minecraft.wiki/w/Chunk_format)).
- The default network compression threshold is 256 bytes ([Gate proxy docs](https://www.mintlify.com/minekube/gate/configuration/compression) [community]).
- [derived] A 16³ section at 4 bits per entry is 2 KB of block data, plus up to 2 × 2 KB of light.
- Hosting vendors claim zlib ratios of 3:1 to 5:1 [unverified]. No measured average packet size was found.

### Real-world traffic

- Hosting vendor data puts steady upload under 1 Mbit/s per player, with chunk-loading bursts far above that ([ZAP-Hosting](https://zap-hosting.com/en/advice/minecraft-server-at-home-or-rented) [community]).
- The Not Enough Bandwidth mod batches packets every 20 ms and uses an 8 MB compression context. The author reports outbound traffic at 13.8-18% of raw, 18% on vanilla; these numbers are self-reported ([Modrinth](https://modrinth.com/mod/not-enough-bandwidth)).
- Paper's anti-xray mode 3 roughly halves join traffic ([Paper](https://docs.papermc.io/paper/anti-xray)).
- Gaffer's state-sync demo ran under a 256 kbit/s cap; naive snapshots needed about 18 Mbit/s ([Gaffer](https://gafferongames.com/post/state_synchronization/)).

### Seed plus edit deltas

- **Godot Voxel Tools.** For blocks that were never edited, the server tells the client to generate them itself. A proposed, unbuilt idea sends a 1-bit-per-voxel diff when under 30% of a block changed ([docs](https://voxel-tools.readthedocs.io/en/latest/multiplayer/)).
- **The ore leak.** A client with the seed knows every ore. Paper: "If the client is able to obtain the world seed, it is able to know the real location of every generated ore." Separate feature seeds help but are "not a complete solution" ([Paper](https://docs.papermc.io/paper/anti-xray)).
- **Minecraft's hashed seed.** The join packet carries only a hashed seed, the first 8 bytes of a SHA-256 ([ozelot docs](https://docs.rs/ozelot/0.9.0/ozelot/clientbound/struct.JoinGame.html)). The field is confirmed; its exact use is unverified.
- **[derived] Why the server cannot simply stream every chunk:**
  - A 32³ chunk at 4 bits per entry is 16 KB raw.
  - At the Steam Deck's diagonal flight demand of 240 chunks/s (see [Budgets](#streaming-throughput)), that is about 31 Mbit/s raw.
  - Even at the claimed 3:1 to 5:1 compression it is 6-10 Mbit/s. Uniform chunks, such as all-air ones, would cost almost nothing, but the rest still breaks a 4 Mbit/s burst budget.

## Hardware baseline

**Steam Hardware Survey, November 2026** ([Steam](https://store.steampowered.com/hwsurvey/)):

| Category | Figures |
|---|---|
| System RAM | 16 GB 41.39%, 32 GB 37.38%, 8 GB 7.26%; 8 GB or less in total about 8.6% |
| VRAM | 8 GB 35.01%, 12 GB 20.81%, 16 GB 17.07%, 6 GB 7.11%; 4 GB or less about 12.8% |
| Physical cores | 8 cores 29.00%, 6 cores 27.13%, 4 cores 12.14%; 4 or fewer about 15% |
| OS | Windows 93.57%, Linux 4.18%, macOS 2.25% |

The FPS Review says to "treat November's VRAM data as unreliable" after a detection change; the cause is unconfirmed ([The FPS Review](https://www.thefpsreview.com/2026/12/02/november-steam-survey-the-rtx-5070-breaks-the-tie-and-this-time-simplified-chinese-cant-take-the-credit/)).

**Target devices:**

| Device | Specs | Source |
|---|---|---|
| **Steam Deck** (LCD model figures) | 4C/8T Zen 2 CPU; 8-CU RDNA2 GPU, 1.6 TFLOPS; 16 GB LPDDR5 at 5500 MT/s on quad 32-bit channels (about 88 GB/s [derived]), shared by CPU and GPU. The 1 GB UMA frame buffer is only a minimum reservation, adjustable up to 4 GB in the BIOS. SteamOS shares RAM and VRAM dynamically, so it is not a GPU cap. | [steamdeck.com](https://www.steamdeck.com/en/tech/deck), [Windows Central](https://www.windowscentral.com/gaming/pc-gaming/how-to-increase-vram-on-steam-deck) |
| **Steam Machine** (2026) | Zen 4 6C/12T; RDNA3 28 CU; 16 GB DDR5 plus 8 GB GDDR6. Confirmed by secondary sources. | [Tom's Hardware](https://www.tomshardware.com/video-games/console-gaming/valve-brings-back-steam-machine-and-steam-controller-hands-on-with-valves-new-amd-based-living-room-gaming-hardware) |

## Budgets

*These are starting budgets, to be validated by the first perf harness. Everything in this section is [opinion] or [derived] unless a link says otherwise.*

### Assumptions

| Assumption | Value | Basis |
|---|---|---|
| Frame rate | 60 fps, so 16.67 ms per frame | Both research tracks |
| Chunk | 32³ blocks; 1 block = 1 m. Micro-voxel detail lives inside a cell. | Both tracks; [01](01-off-grid-voxel-tech.md) |
| Vertical band kept loaded | 8 chunk layers (256 m) | Both tracks |
| Load region | Square, (2r + 1)² chunk columns | [opinion] |
| Near (full-detail) radius r | Deck 8 chunks (256 m); desktop 12 (384 m); high setting 16 (512 m) | The runtime track's Deck range of 6-8 chunks and its 384 m desktop radius; this track's radius of 16 |
| Far LOD | Deck out to 1-2 km; desktops as far as the VRAM budget allows | Runtime track |
| Design speed | 40 blocks/s (fast flight). The harness also tests 10 and 100 blocks/s. | This track |
| Per-chunk cost | Generation, light and mesh for a full 32³ chunk, measured by the harness. Plan for about 12 ms per worker (see below). | [derived] |

**Target tiers:**

| Tier | Hardware | Share of Steam survey |
|---|---|---|
| **Min-spec: Steam Deck** | As above. RAM and VRAM come from one 16 GB pool. | Linux 4.18% (all Linux) |
| **Low-VRAM desktop preset** | Desktops with 4 GB VRAM or less. Uses the Deck's VRAM budget and radius. | About 12.8% (VRAM data unreliable) |
| **Typical desktop** (Steam Machine fits here) | 6-8 cores, 16 GB RAM, 8 GB VRAM | 6-8 cores 56.13% [derived]; 16 GB RAM 41.39%; 8 GB VRAM 35.01% |
| **High desktop** | 32 GB RAM, 12-16 GB VRAM. Same memory budget as typical; the extra hardware buys radius and LOD distance [opinion]. | 32 GB 37.38%; 12-16 GB VRAM 37.88% [derived] |

### How the two research tracks were reconciled

- **Memory.**
  - The two tracks disagreed:
    - The runtime track ([05](05-runtime-memory-and-lod.md)) allowed 5-6 GB combined on the Deck (about 3 GB CPU and 1.5 GB GPU) and 4-5 GB RAM on desktop.
    - This track allowed at most 2.5 GB process RAM and 1.5-2 GB VRAM on the Deck, and at most 4 GB RAM on desktop.
  - Resolution: Tessera's first priority is a low footprint, so the lower numbers become the **target**. The upper numbers, trimmed to where the two overlap, become the **ceiling**, and crossing it fails the build [opinion].
  - As a cross-check, the low ends of the runtime track's itemised desktop allocation sum to 2.85 GB RAM and 2.6 GB VRAM. The high ends sum to 5.0 GB and 4.7 GB. Those line up with the target and the ceiling [derived].
- **Deck VRAM.** SteamOS shares RAM and VRAM dynamically, and the 1 GB UMA setting is a minimum, not a cap. So the combined figure is the real limit, and the RAM/VRAM split is a planning guide [opinion].
- **Streaming demand.**
  - Both tracks used the same formula: (2r + 1) × 8 × v / 32 new chunks per second for straight-line travel [derived].
    - The runtime track used r = 12 and 30 m/s, giving about 190 chunks/s.
    - This track used r = 16 and 40 blocks/s, giving about 330 chunks/s.
    - Neither matched the Deck's 6-8 chunk radius.
  - The sheet below fixes a radius per target and uses one design speed.
- **Diagonal travel.** This track said diagonal flight "roughly doubles" demand. For a square load region the factor is √2, about 1.41. For a circular region, direction does not matter [derived].
- **Per-chunk cost.** The two tracks differ by 5-8×. The sheet plans for the slower figure and treats 2 ms as headroom [opinion].
  - This track assumed 2 ms per chunk for generation, light and mesh.
  - The runtime track targeted 2-3M voxels/s per worker, which is 11-16 ms per full 32³ chunk [derived].
- **Worker threads.** This track proposed 3 on the Deck; the runtime track proposed 4-5. Start with 3. Allow up to 5, since the Deck has 8 hardware threads, if the main and render threads stay within budget in the flythrough test [opinion].

### Memory budget

| Budget | Deck target | Deck ceiling | Desktop target | Desktop ceiling |
|---|---|---|---|---|
| Process RAM: the whole working set, including the .NET runtime, JIT and GC heap, not just live managed objects | 2.5 GB | 3 GB | 4 GB | 5 GB |
| VRAM | 1.5 GB | 2 GB | 4 GB | 5 GB |
| Combined | 4 GB | 5 GB | 8 GB | 10 GB |

[derived] A 5 GB ceiling on the Deck leaves 11 GB of the 16 GB pool for SteamOS, Steam and the file cache. How much SteamOS itself uses was not checked [unverified]. The low-VRAM desktop preset uses the Deck's VRAM column.

**Planning allocation.** The desktop column comes from the runtime track. The Deck column is scaled down from it [opinion], except where marked.

| RAM item | Desktop | Deck |
|---|---|---|
| Near voxels | 100-300 MB (r = 12, about 5,000 chunks) | 50-150 MB (r = 8, 17 × 17 × 8 = 2,312 chunks, 46% of desktop [derived]) |
| Shape tables | 50-200 MB | 50-100 MB |
| Cold-compressed chunk cache | 200-500 MB | 100-250 MB |
| LOD source data | 0.5-1 GB | 0.25-0.5 GB |
| Entities and contraptions | 0.5-1 GB | 0.25-0.5 GB |
| Per-thread scratch | About 0.5 GB | About 0.25 GB |
| Assets | 1-1.5 GB | 0.75-1 GB |
| **Sum** [derived] | **2.85-5.0 GB** | **1.7-2.75 GB** |

| VRAM item | Desktop | Deck |
|---|---|---|
| Near meshes | 0.5-1 GB | 0.25-0.5 GB |
| Far LOD meshes | 1-1.5 GB | 0.3-0.5 GB |
| Texture arrays | 0.5-1 GB | 0.25-0.5 GB |
| Render targets and shadows | 0.5-1 GB | 0.2-0.4 GB |
| Instance buffers | 0.1-0.2 GB | 0.05-0.1 GB |
| **Sum** [derived] | **2.6-4.7 GB** | **1.05-2.0 GB** |

**Reference points from other games**, for sanity checks:

| Game and setting | RAM | VRAM | Source |
|---|---|---|---|
| Distant Horizons, higher settings | "at least 2-4 GB more" than vanilla | – | [FAQ, Aug 2025](https://blog.curseforge.com/distant-horizons-frequently-asked-questions/) |
| Distant Horizons 2.1.0, render distance 1024 at medium | Within 4 GB | – | [2.1.0 notes](https://modrinth.com/mod/distanthorizons/version/2.1.0-a-1.20.1) |
| Vintage Story, view distance 256 / 512 blocks while moving (2022) | About 2 / 4.2 GB | About 3 / 3.8 GB | [VS forum](https://www.vintagestory.at/forums/topic/10307-how-much-vram-do-you-really-need/) [community] |
| Vintage Story, medium settings | 4-6 GB free plus 2 GB for drivers; over 512 blocks can run out of VRAM | – | [VS wiki](https://wiki.vintagestory.at/Framerate_and_Performance) [community] |
| Enshrouded, launch-era spec (minimum = recommended) | 16 GB | 6 GB GPUs | [Dexerto](https://dexerto.com/gaming/enshrouded-system-requirements-minimum-recommended-pc-specs-2515117) [community] |
| Minecraft 1.18 vanilla, render distance 32 vs moderate | About 2.0 vs 0.7 GiB non-heap | – | [lemm.ee](https://lemm.ee/comment/14155075) [community] |

The Deck target of 4 GB combined is well below what Vintage Story used at a 256-block view distance, so it is an ambitious target [derived].

### Frame-time budget

| Per-frame item (60 fps = 16.67 ms) | Deck | Typical desktop |
|---|---|---|
| Main thread: simulation and game logic | 4 ms or less | 4 ms or less |
| Render submission (CPU) | 4 ms or less | 3 ms or less |
| Mesh uploads, capped per frame | 1 ms or less | 1.5 ms or less |
| Slack left for GC, OS and spikes | About 7.7 ms [derived] | About 8.2 ms [derived] |
| Managed allocations on hot paths | None per frame [opinion] | None per frame [opinion] |
| Worker threads (generation, light, mesh) | 3, up to 5 | Cores − 2 |

At the Deck's diagonal demand of 240 chunks/s, about 4 chunk meshes must upload per frame inside the 1 ms upload cap [derived]. GPU frame time is not budgeted yet (see open questions).

### Streaming throughput

All figures are [derived] from the assumptions above, at 40 blocks/s.

| Target | Near radius | Front (chunks) | Straight (chunks/s) | Diagonal (chunks/s) | Workers | Maximum time per full 32³ chunk per worker |
|---|---|---|---|---|---|---|
| Deck | 8 (256 m) | 17 × 8 = 136 | 170 | 240 | 3 | 12.5 ms (about 2.6M voxels/s) |
| Typical desktop | 12 (384 m) | 25 × 8 = 200 | 250 | 354 | 4 (6-core) to 6 (8-core) | 11.3-17 ms (about 1.9-2.9M voxels/s) |
| High setting | 16 (512 m) | 33 × 8 = 264 | 330 | 467 | 6 | 12.9 ms (about 2.5M voxels/s) |

- **The unified requirement** is about 12 ms or less per full 32³ chunk per worker for generation, light and mesh, which is about 2.7M voxels/s [derived]. Uniform chunks (all air or all stone) should cost almost nothing, so the full-chunk figure is the worst case [opinion].
- **How that compares with Minecraft:**

  | Generator, single thread | Rate | Source |
  |---|---|---|
  | Vanilla | 13.2 chunks/s of 16×384×16 blocks, about 1.3M blocks/s [derived] | [C2ME](https://modrinth.com/mod/c2me-fabric) |
  | C2ME | 29.1 chunks/s, about 2.9M blocks/s [derived] | [C2ME](https://modrinth.com/mod/c2me-fabric) |

  The C2ME benchmark ran Minecraft 26.2 on a Xeon 8558P capped at 3.2 GHz (Aug 14 2026), a different CPU from the Deck's.
- **This track's 2 ms per chunk estimate would leave about 6× headroom.** The runtime track's 2-3M voxels/s target lands right on the requirement.
- **Speed sensitivity.** At 10 blocks/s, demand is a quarter of the table. At 100 blocks/s it is 2.5×, which the Deck cannot meet with 3 workers. There, either cap flight speed on the Deck or accept that the far LOD fills in first [opinion].
- **Lead time.** On the Deck, a chunk enters the load ring 256 m ahead of the player, which is 6.4 s of warning at 40 blocks/s [derived]. That is the queueing slack the chunk-ready latency metric should be judged against.

### Network and disk

| Item | Budget, all targets |
|---|---|
| Steady traffic per player | 256 kbit/s or less. Gaffer's state-sync demo cap is the reference ([Gaffer](https://gafferongames.com/post/state_synchronization/)). |
| Streaming burst per player | 4 Mbit/s or less [opinion] |
| Untouched chunk on the wire | 0 B: the client generates it from the public seed |
| Untouched chunk on disk | 0 B: it is regenerated from the seed (see [06](06-world-storage.md)) |

### Throughput anchors

- **Binary greedy meshing** ([GitHub](https://github.com/cgerikj/binary-greedy-meshing)):
  - Speed: 50-200 µs per chunk; 74 µs average single-threaded on a Ryzen 3800X, 108 µs threaded.
  - Output: 8 bytes per quad.
  - Chunk size: the README gives none for the 74 µs figure. The maximum is 64³ including neighbour padding, so 62³ usable.
  - This is C/C++ (with a Rust port). A C# port's speed is unknown.
- **FastNoise2** [derived]: one 3D layer over a 32³ chunk (32,768 samples) takes about 0.12 ms at 268M points/s.

## Profiling and regression tooling

### Tools

| Tool | Notes | For Tessera |
|---|---|---|
| **Tracy 0.15.1** (18 Dec; year inferred as 2026) | GPU zones in trace compare, deadlock detection, and `tracy-monitor` for profiling Linux binaries without recompiling ([releases](https://github.com/wolfpld/tracy/releases)) | Frame and GPU timeline profiler. Its client API is C/C++; .NET bindings were not checked [unverified]. |
| **Superluminal** | Linux support is in beta, using an eBPF unwinder ([Superluminal](https://superluminal.eu/applications/linux/)) | .NET support not checked [unverified] |
| **RenderDoc v1.45** (July 2026) | GPU frame capture ([SourceForge mirror](https://sourceforge.net/projects/renderdoc.mirror/files/v1.45/)) | Graphics debugging, whatever API [10](10-graphics-api-choice.md) picks |
| **PIX, Nsight** | Standard tools for D3D12 and NVIDIA work. Not rechecked in this session [unverified]. | Vendor-specific GPU profiling |

For .NET-specific profilers and benchmark libraries, see [08](08-csharp-engineless-stack.md).

### How others catch regressions

- **Godot** runs a daily benchmark suite ([benchmarks.godotengine.org](https://benchmarks.godotengine.org/)).
- **Unity** takes the median of many samples to avoid false positives ([Unity blog](https://unity.com/blog/engine-platform/performance-benchmarking-in-unity-how-to-get-started)).
- **Epic's Automated Perf Testing plugin** runs static-camera, sequence and replay tests on Gauntlet. It caught a CPU regression before UE 5.6 ([Unreal forums](https://forums.unrealengine.com/t/automated-performance-testing-plugin-guidance/2666136)).
- **Instruction-count benchmarks** stay stable on noisy CI runners. Examples are Gungraun (formerly iai-callgrind) for Rust, and CodSpeed ([bencher.dev](https://bencher.dev/learn/benchmarking/rust/iai)). Whether instruction counting works well for JIT-compiled .NET code is unverified.

## Recommendations for Tessera

### Coordinate scheme [opinion]

| Layer | Representation |
|---|---|
| Chunk key (saves, network) | `int` × 3 with 32³ chunks, giving ±6.9×10¹⁰ blocks per axis [derived], effectively infinite. Use `long` for intermediate block maths. |
| Entity and sub-grid pose | Chunk `int` × 3 plus a local float `Vector3` in [0, 32). The float32 step inside 32 m is at most about 4 µm [derived]. Rebase when the offset leaves the cell. |
| Server physics | Local float frames, rebased around each player cluster or sub-grid. Consider double-precision physics only once a C# option is confirmed; Jolt's `JPH_DOUBLE_PRECISION` through JoltPhysicsSharp is unverified. |
| GPU | Chunk-local vertices only:<ul><li>Grid faces use 6-bit positions (binary greedy meshing, 8 B per quad).</li><li>Shaped cells use 16-bit positions, about 0.5 mm steps over 32 m [derived]. This is the 12-16 B vertex proposed in [05](05-runtime-memory-and-lod.md).</li><li>The per-draw offset is `(chunk − cameraChunk)` in integers, then `× 32 − cameraLocal` in float32.</li><li>Never upload absolute coordinates.</li></ul> |
| Sub-grids (contraptions, ships) | Each has its own integer lattice at fine resolution, a parent anchor cell plus float offset, and a float quaternion. Store mechanically driven rotation as an integer phase (`uint`, where 2³² is one turn) and derive the quaternion from it. Rotation then cannot drift, and saves and netcode stay exact. |

### Determinism policy [opinion]

1. **Worldgen is bit-exact on every platform.**
   - Use integer hashes plus fixed point or "safe float": only `+ - * / sqrt`, the deterministic set in Rust RFC 3514.
   - No `Math` transcendentals, no `*Estimate` or `*Native` vector APIs, no float reductions over `Vector<T>`, and a fixed reduction order with no parallel float reductions.
   - Compile any native code used by worldgen with `-ffp-contract=off` and without fast-math.
   - Stamp each chunk with its generator version.
   - Run a CI job that compares golden worldgen hashes on win-x64 and linux-x64, on a real Steam Deck, and on one ARM64 runner as an early warning.
2. **Gameplay physics:** server-authoritative state sync with quantization, without cross-platform determinism. Same-binary determinism (Bepu's `Deterministic` flag, or Jolt) is enough for replays and tests.
3. **Split the seed.** A public terrain-shape seed may go to clients. A server-secret salt drives ores, loot and structure contents, which are sent only when revealed.

### Minimal perf harness for milestone 1 [opinion]

1. **`bench-worldgen`** is a headless console app that runs on Windows and Linux/WSL2. Over fixed seeds and regions it reports chunks/s per thread, p50 and p99 µs per chunk, resident bytes per chunk, compressed bytes per chunk, and a golden output hash.
2. **`bench-mesh`** reports quads per chunk, bytes per chunk and µs per chunk.
3. **`flythrough`** flies a scripted spline at 10, 40 and 100 blocks/s over a fixed seed. It writes to JSON:
   - frame-time p50, p95 and p99, and the worst hitch;
   - chunk-ready latency;
   - process working set and VRAM.

   A Tracy capture is optional.
4. **CI:**
   - instruction-count or tightly controlled micro-benchmarks on every PR, failing on regressions over 3-5%;
   - nightly wall-clock runs on dedicated hardware, taking the median of at least 5 runs;
   - the memory targets and ceilings above as hard asserts;
   - the determinism hash job.
5. **Profiler zones from day one:** gen, light, mesh, upload and tick, plus memory tracking.

## Open questions and unverified claims

- **RyuJIT and FMA.** Whether RyuJIT ever contracts `a*b+c` into an FMA on its own. No documented policy was found.
- **Other `Math` functions.** Whether every transcendental `Math` function carries the same "calls into the underlying C runtime" caveat as `Math.Sin`. Only `Math.Sin` was checked.
- **Noise libraries:**
  - Bit-identity of FastNoise2 across SIMD levels (both performance reports say to test it in CI).
  - Whether maintained C# bindings exist.
  - Which pure-C# noise libraries exist and how deterministic they are. None were checked.
- **C# physics:**
  - Whether JoltPhysicsSharp's native package is built with `JPH_DOUBLE_PRECISION` or `CROSS_PLATFORM_DETERMINISTIC`.
  - Whether BepuPhysics v2 has any large-world support; its Q&A page does not cover it.
- **Godot-Rapier v0.35 vs the Rapier docs.** Probably not a conflict (4-lane SIMD rather than `simd8`), and moot under server authority.
- **Unconfirmed toolchain claims:**
  - The clang `-ffp-contract=on` "even at -O0" detail.
  - That rustc never fuses into an FMA implicitly.
- **Network figures:**
  - Measured average Minecraft chunk packet size.
  - The vendor-claimed 3:1 to 5:1 zlib ratios.
  - What Minecraft uses the hashed seed for.
- **Steam Hardware Survey, November 2026.** The VRAM figures were flagged unreliable by The FPS Review.
- **Steam Deck:**
  - Memory used by SteamOS and the Steam client, which decides the real headroom under the 5 GB ceiling.
  - OLED model figures, which were not checked.
- **Tooling:**
  - The Tracy 0.15.1 release year (inferred).
  - Tracy .NET bindings and Superluminal .NET support.
  - Current PIX and Nsight status.
  - Whether instruction-count benchmarking suits JIT-compiled .NET.
- **Budget gaps:**
  - GPU frame time.
  - A headless server budget (tick rate, RAM per player, chunks/s per player).
  - Real per-chunk cost on the Deck's Zen 2 (2 ms versus 12 ms).
- **Search limits.** During curation the web-search budget ran out after one query. The C#/.NET facts above were checked by fetching the cited Microsoft Learn, Bepu, JoltPhysicsSharp and Silk.NET pages directly.

## See also

- [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md): voxel worlds beyond the unit-cube grid (micro-voxels, free-transform grids, shape catalogues).
- [02-platform-and-backend.md](02-platform-and-backend.md): engine options (superseded: Tessera is engineless); the backend, persistence and modding sections still apply.
- [03-tooling-inspiration.md](03-tooling-inspiration.md): building and automation tooling (Create, Litematica, editors).
- [04-scope-and-skeleton.md](04-scope-and-skeleton.md): scope lessons, skeleton architecture, milestone ladder, risks.
- [05-runtime-memory-and-lod.md](05-runtime-memory-and-lod.md): chunk streaming, in-memory voxel layout, rendering memory, far LOD. Its budget figures are merged into the [Budgets](#budgets) section here.
- [06-world-storage.md](06-world-storage.md): save size, seed plus deltas, compression, save robustness.
- [08-csharp-engineless-stack.md](08-csharp-engineless-stack.md): .NET runtime, libraries, profilers and benchmark tools.
- [09-cpp-engineless-stack.md](09-cpp-engineless-stack.md): C++ libraries and build tooling, relevant if a native core is ever added.
- [10-graphics-api-choice.md](10-graphics-api-choice.md): OpenGL, Vulkan, SDL3 GPU, WebGPU and shader languages.
- [11-ai-assisted-development.md](11-ai-assisted-development.md): structuring the codebase and workflow for one developer plus AI agents.
- [README.md](README.md): index and tag conventions.
- [../decisions.md](../decisions.md): the decisions log (engineless, C# / .NET, learning project).

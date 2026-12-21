# C# / .NET engineless stack

*Researched 2026-12-21. Confidence tags: see [README](README.md#conventions).*

This doc checks whether Tessera can be built in C# on .NET with no engine, only libraries. It covers the runtime and its game-relevant features, the libraries to build on (with versions, dates and maintenance status), C# games that show what works, and the main pitfalls with their fixes. Library versions and dates come straight from the NuGet and GitHub feeds on 2026-12-21.

## Key takeaways for Tessera

- **C# is a proven route for this kind of game.** Vintage Story is a C# voxel survival game whose singleplayer starts a server "in a separate thread" and connects to it through memory ([VS wiki](https://wiki.vintagestory.at/index.php/Modding:Understanding_the_VS_Engine)). It moved to .NET 10 in version 1.22.0 ([VS wiki](https://wiki.vintagestory.at/Guide:Dedicated_Server)). s&box's C# engine layer is open source under MIT and builds with the .NET 11 SDK ([sbox-public](https://github.com/Facepunch/sbox-public)).
- **Target .NET 10 (LTS) now.** .NET 10 and .NET 11 (STS) both reach end of support on 2028-11-14. .NET 8 and 9 are no longer on the supported list ([support policy](https://dotnet.microsoft.com/en-us/platform/support/policy)). Moving to .NET 11 costs no support time and adds a built-in Zstandard stream ([API docs](https://learn.microsoft.com/en-us/dotnet/api/system.io.compression.zstandardstream)) [opinion].
- **Ship with the JIT plus ReadyToRun, not NativeAOT.** NativeAOT allows "No dynamic loading, for example, `Assembly.LoadFile`" ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/)), which rules out C# DLL mods. ReadyToRun precompiles code to speed up startup but keeps the JIT ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/core/deploying/ready-to-run)).
- **Keep voxel data off the GC heap, or in arrays that hold no references.** The GC "doesn't need to go through the array at all" when its elements contain no references ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap)). `NativeMemory` gives malloc-style memory the GC never sees ([API docs](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.nativememory)). Never use one object per voxel or per block [opinion].
- **Base stack: SDL3 bindings for windows and input, plus Vortice.Vulkan or the SDL3 GPU API for rendering** [opinion]. Veldrid's author stopped public updates in February 2023 ([README](https://github.com/veldrid/veldrid)). Silk.NET 3.0 has no release yet, and 2.x still uses GLFW and SDL2 ([2.23.0 notes](https://github.com/dotnet/Silk.NET/releases/tag/v2.23.0)).
- **The rest of the stack is current and maintained:** LiteNetLib 2.1.5, Microsoft.Data.Sqlite 11.0.1, ZstdSharp 0.9.1, K4os LZ4 1.3.10, JoltPhysicsSharp 2.30.0, Hexa.NET.ImGui, and OpenAL Soft or miniaudio. Versions and dates are in [Libraries](#libraries).
- **.NET cannot sandbox mod code inside the game process.** Code access security and extra AppDomains are gone, and Microsoft says to use OS boundaries such as processes, containers or user accounts ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/core/porting/net-framework-tech-unavailable)). Choose a trust model early: full-trust DLLs (the Vintage Story model), compiling mod source against an API whitelist (the s&box model), or WASM (see [Mod security](#mod-security-options)).
- **Mod hot reload is possible but fragile.** A collectible `AssemblyLoadContext` can unload, but only cooperatively. Any leftover reference from a static field, GC handle, thread or event keeps it alive ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/standard/assembly/unloadability)). tModLoader's wiki has a whole page called "Fixing Mod Not Fully Unloaded" ([tModLoader wiki](https://github.com/tModLoader/tModLoader/wiki/tModLoader-guide-for-developers)).

## Runtime: .NET versions and support

| Version | Type | Released | Latest patch | End of support |
|---|---|---|---|---|
| .NET 11 | STS | 2026-11-10 | 11.0.1 (2026-12-08) | 2028-11-14 |
| .NET 10 | LTS | 2025-11-11 | 10.0.16 (2026-12-08) | 2028-11-14 |
| .NET 8, .NET 9 | LTS, STS | 2023, 2024 | - | No longer on the supported list |

Source: [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy). The page says "STS releases get free support and patches for two years" and LTS releases get three. That is why .NET 10 and .NET 11 end on the same day.

- **.NET 11 runtime changes** include JIT bounds-check removal, better devirtualization, faster NativeAOT interface dispatch, FP16 `Half` intrinsics, and a preview "runtime async" mode. The announcement says nothing about GC pauses or games ([.NET blog](https://devblogs.microsoft.com/dotnet/?p=61205)).
- **Built-in Zstandard is .NET 11 only.** `System.IO.Compression.ZstandardStream` has dictionary support (`ZstandardDictionary`) and only the `net-11.0` moniker ([API docs](https://learn.microsoft.com/en-us/dotnet/api/system.io.compression.zstandardstream)).
- **Mod ecosystems lag the runtime.** tModLoader's developer guide still requires the .NET 8 SDK and warns "Don't download the .NET 10.0 or .NET 9.0 versions, those will not work" ([tModLoader wiki](https://github.com/tModLoader/tModLoader/wiki/tModLoader-guide-for-developers)), even though .NET 8 is now out of support. Plan runtime upgrades as breaking changes for modders [opinion].

## Runtime features that matter for a voxel game

### Memory and GC

| Feature | What it does | Caveat | Source |
|---|---|---|---|
| Workstation GC (default) | "designed for client apps", "the default GC flavor for standalone apps" | The collection runs on the thread that triggered it | [Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/workstation-server-gc) |
| Background GC (default on) | Gen 2 is collected on a background thread | Gen 0 and gen 1 collections are still "foreground": "all managed threads are suspended" | [Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/background-gc) |
| Server GC | One heap and one GC thread per logical CPU, threads at highest priority on Windows | Can be "resource-intensive", especially with several server-GC processes on one machine | [Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/workstation-server-gc) |
| DATAS | Sizes the heap to the long-lived data size and adds or removes heaps as needed. Opt-in in .NET 8, default since .NET 9 | Benchmarks: working set down over 80% at 2-3% throughput cost, but many more gen 0 and gen 1 GCs | [Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/datas) |
| `SustainedLowLatency` | Suppresses foreground (blocking) gen 2 collections. Works with workstation and server GC | Larger heap and possible fragmentation, because it does not compact | [Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency) |
| `LowLatency` | Suppresses gen 2 entirely | Workstation GC only, and only "for short periods of time" | [Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency) |
| `GCConserveMemory` (0-9) | Trades more frequent GCs for a smaller heap, and compacts a fragmented LOH | "possibly longer pause times". Docs suggest starting at 5 to 7 | [Learn](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector) |
| `GCHeapHardLimit`, `GCRegionSize`, `GCHighMemPercent` | Cap the heap, shrink GC bookkeeping for small heaps (1 MB regions), or compact sooner | Read only at startup | [Learn](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector) |
| Large object heap (LOH) | Objects of 85,000 bytes or more go here. It is collected only with gen 2 and swept, not compacted | Clearing a new 16 MB object takes about 16 ms on a 2 GHz machine. The docs recommend pooling large buffers | [Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap) |
| `NativeMemory` (.NET 6+) | `Alloc`, `AllocZeroed`, `AlignedAlloc`, `Realloc`, `Free`, `Clear`, `Copy`, `Fill` | Manual lifetime: leaks and use-after-free become possible | [API docs](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.nativememory) |
| `Span<T>` and `stackalloc` | Allocation-free views over managed, native or stack memory | Spans cannot be stored on the heap | [API docs](https://learn.microsoft.com/en-us/dotnet/api/system.span-1) |

**What pauses look like in practice.**

- Gen 0 and gen 1 collections always stop every managed thread. Threads running native code are not suspended ([Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/workstation-server-gc)).
- The GC traces references. A large array of `ushort` block IDs or palette indices has no references, so the GC skips its contents ([Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap)).
- So pause length should follow the count of small, short-lived objects and the size of the reference graph, not the bytes of voxel data [opinion].
- No measured pause times for a voxel workload were found. Measure early with PerfView or `dotnet-counters` [unverified].

### Code generation, startup and native code

| Feature | What it gives | Caveat | Source |
|---|---|---|---|
| SIMD: `Vector128/256/512<T>`, `Vector<T>` | Cross-platform fixed-width vectors. Docs call `Vector128` "the recommended starting point". Check each width with `IsHardwareAccelerated` | `Vector<T>` can stay 256-bit even when AVX-512 is available. Only x86/x64 has widths above 128 bits | [Learn](https://learn.microsoft.com/en-us/dotnet/standard/simd) |
| ReadyToRun (R2R) | Precompiled code, so less JIT work at startup and on the first use of each feature. Composite R2R for self-contained builds | Assemblies grow 2 to 3 times. Tiered compilation re-JITs hot methods. A Windows x64 SDK can cross-compile R2R for Linux and macOS | [Learn](https://learn.microsoft.com/en-us/dotnet/core/deploying/ready-to-run) |
| NativeAOT | Fast startup, small footprint, no JIT | No dynamic assembly loading, no `Reflection.Emit`, trimming required, interpreted `System.Linq.Expressions`, one native image per generic struct instantiation | [Learn](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/) |
| Collectible `AssemblyLoadContext` | Load a mod's assemblies, then unload them for reload | Unloading is "cooperative". R2R code is ignored inside collectible contexts. Common causes of failed unloads: statics, strong GC handles, running threads, `RegisteredWaitHandle` callbacks | [Learn](https://learn.microsoft.com/en-us/dotnet/standard/assembly/unloadability) |
| Hot reload (`dotnet watch`) | Applies supported code edits to a running app. "Rude edits" restart it (or prompt) | Some edits are not supported. Restart behaviour can be set with `DOTNET_WATCH_RESTART_ON_RUDE_EDIT` | [Learn](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-watch) |
| `LibraryImport` (.NET 7+) | Generates P/Invoke marshalling code at compile time: no runtime IL stubs, works with NativeAOT, can be inlined | Requires `AllowUnsafeBlocks` | [Learn](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/pinvoke-source-generation) |
| `SuppressGCTransition` | Skips the GC mode switch on very cheap native calls | Only for calls under 1 microsecond with no I/O, no locks, no callbacks and no exceptions. Misuse can cause "GC starvation", "immediate runtime termination" or "data corruption" | [API docs](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.suppressgctransitionattribute) |

## Libraries

Status key: **active** means a release or commits in the last 3 months. **Slow** means activity in the last year but no recent release. **Abandoned** means more than a year without a release and an explicit notice or no commits. Versions come from nuget.org and dates from NuGet publish times or GitHub release and commit feeds, all checked on 2026-12-21.

### Windowing and input

| Library | Latest version (date) | Status | Notes |
|---|---|---|---|
| ppy.SDL3-CS | 2026.1217.0 (2026-12-17) | Active | MIT. Ships native binaries for Windows, macOS and Linux (x64, x86 and Arm), iOS and Android. Separate packages for SDL3_image, SDL3_ttf and SDL3_mixer ([README](https://github.com/ppy/SDL3-CS)). Maintained by ppy, the osu! developers [unverified] |
| SDL3-CS (edwardgushchin) | 3.4.20 (2026-11-06) | Active | zlib. Pins SDL 3.4.20. Per-platform native packages. Targets .NET 7 to 10. Includes SDL_shadercross ([README](https://github.com/edwardgushchin/SDL3-CS)) |
| SDL3-CS (flibitijibibo, FNA's author) | No NuGet package; last commit 2026-07-07 | Slow | zlib. Generated thin bindings; `SDL3.Core.cs` needs .NET 8+ ([README](https://github.com/flibitijibibo/SDL3-CS)). Binds the SDL GPU API (`SDL_CreateGPUDevice` is present in `SDL3.Core.cs`) |
| SDL itself | 3.4.22 (2026-12-01); a 3.5.2 tag dated 2026-12-19 | Active | Release feed of [libsdl-org/SDL](https://github.com/libsdl-org/SDL). Whether 3.5.x is a development line is [unverified] |
| Silk.NET.Windowing / Input | 2.23.0 (2026-01-23) | 2.x in maintenance; 3.0 active but unreleased | 2.23 updated "SDL 2.x binaries to 2.32.10" and fixed GLFW issues, so it does not support SDL3. The notes say "hard at work on 3.0, with 2.X updates continuing with the support of contributors and sponsors" ([release](https://github.com/dotnet/Silk.NET/releases/tag/v2.23.0)). The `develop/3.0` branch had commits on 2026-12-20, but nuget.org has no 3.0 package |
| OpenTK | 4.9.4 stable (2025-03-17); 5.0.0-pre.16 (2026-05-17) | 4.x slow; 5.0 still in preview | OpenTK 4 uses GLFW-based windowing ([README](https://github.com/opentk/opentk)). 5.0-pre.16 moved to .NET 10, reworked the PAL2 windowing and input (Win32, X11 and SDL backends) and updated the Vulkan bindings to 1.4.352. No stable 5.0 date ([release](https://github.com/opentk/opentk/releases/tag/5.0-pre.16)) |

### Graphics bindings

| Library | Latest version (date) | Status | Notes |
|---|---|---|---|
| Vortice.Vulkan | 3.4.0 (2026-11-24) | Active | MIT. Low-level Vulkan bindings for .NET 10 and 11; the README badge shows Vulkan 1.4.363 ([README](https://github.com/amerkoleci/Vortice.Vulkan)). Sister packages from the same day: Vortice.VulkanMemoryAllocator 1.9.0, Vortice.ShaderCompiler 1.10.0 (shaderc), Vortice.SpirvCross 1.7.0. One maintainer, who asks for sponsors |
| Silk.NET.Vulkan / OpenGL / WebGPU | 2.23.0 (2026-01-23) | Maintenance | Vulkan 1.4.336, MoltenVK 1.4.1 ([release](https://github.com/dotnet/Silk.NET/releases/tag/v2.23.0)). Expect API changes in 3.0 [opinion] |
| SDL3 GPU API (through any SDL3 binding above) | Follows SDL 3.4.x | Active | Cross-API GPU layer. Its feature limits compared with raw Vulkan are covered in [10-graphics-api-choice.md](10-graphics-api-choice.md). MoonWorks is a zlib-licensed C# framework built on SDL3 through SDL3-CS ([README](https://github.com/MoonsideGames/MoonWorks); last commit 2026-11-20) |
| OpenTK (OpenGL) | 4.9.4 (2025-03-17) | Slow | OpenGL is a dead end on macOS (see [02-platform-and-backend.md](02-platform-and-backend.md)) |
| Veldrid | 4.9.0 (2023-02-03) | Abandoned | "As of February 2023, I'm no longer able to publicly share updates to Veldrid" ([README](https://github.com/veldrid/veldrid)) |
| Evergine.Bindings.WebGPU | 2026.12.13.30 (2026-12-13) | Active | WebGPU bindings with date-based versions (NuGet). Not evaluated further |
| WGPU.NET | 0.6.0 (2023-08-21) | Abandoned | No release since 2023 (NuGet) |

### Physics

| Library | Latest version (date) | Status | Notes |
|---|---|---|---|
| JoltPhysicsSharp | 2.30.0 (2026-11-29) | Active | MIT. ".net10.0 and .net11.0 bindings for JoltPhysics using joltc" ([README](https://github.com/amerkoleci/JoltPhysicsSharp)). The maintainer says feature requests need a sponsor. Which platforms its native binaries cover is [unverified] |
| BepuPhysics v2 | 2.4.0 stable (2022-02-18); 2.5.0-beta.33 (2026-10-11) | Active (beta releases only) | Pure C#, so no interop. Targets .NET 8 and "heavily uses `System.Numerics.Vectors`" ([README](https://github.com/bepu/bepuphysics2)). Its determinism guarantees were not checked [unverified] |

Neither engine knows about voxels. Terrain collision against the voxel grid will probably be our own code, with a physics engine used for free bodies and contraptions [opinion]. See [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md).

### Networking

| Library | Latest version (date) | Status | Notes |
|---|---|---|---|
| LiteNetLib | 2.1.5 (2026-10-26); commits to 2026-12-17 | Active | MIT. Reliable ordered, unordered and sequenced channels plus unreliable ones. Fragmentation, automatic MTU, NAT punch-through, IPv6, and "1 byte for unreliable, 4 bytes for reliable packets" of overhead. ".NET8 optimized socket calls (much less gc)" ([README](https://github.com/RevenantX/LiteNetLib)). Encryption is not mentioned, so plan our own or use DTLS [opinion] |
| Valve GameNetworkingSockets (native) | 1.6.1 (2026-10-03) | Active | Reliable and unreliable messages, fragmentation, P2P, NAT traversal and encryption (NuGet description). C# wrapper options are weak: GameNetworkingSockets.Net 0.3.3 (2026-10-27) is small, and ValveSockets-CSharp's last commit was in 2022 (abandoned) |
| ENet-CSharp | GitHub 2.5.3 (2025-07-03); NuGet 2.4.8 (2022) | Slow | The NuGet package is out of date |
| Steamworks.NET | GitHub release 2025.165.0 (2026-10-30) | Active | The NuGet package (2024.8.0) is out of date. Install from the GitHub releases |
| Facepunch.Steamworks | GitHub 2.5.2 (2026-04-23); commits to 2026-12-17 | Active | The NuGet package (2.3.3, 2020) is out of date |

### Storage, compression and serialization

| Library | Latest version (date) | Status | Notes |
|---|---|---|---|
| Microsoft.Data.Sqlite | 11.0.1 (2026-12-08) | Active | Microsoft's SQLite provider. Native SQLite comes from SQLitePCLRaw.bundle_e_sqlite3 (3.0.5, 2026-07-27) |
| ZstdSharp.Port | 0.9.1 (2026-11-24) | Active | MIT. Pure C# port, "Based on Zstandard v1.6.0". The author's own benchmarks put it near native speed on .NET 9 and 10 ([README](https://github.com/oleg-st/ZstdSharp)) |
| ZstdNet | 1.6.0 (2026-12-14) | Active | Wrapper around native zstd (NuGet) |
| `ZstandardStream` (in the runtime) | .NET 11 | Active | Built in, with dictionaries ([API docs](https://learn.microsoft.com/en-us/dotnet/api/system.io.compression.zstandardstream)) |
| K4os.Compression.LZ4 | 1.3.10 (2026-12-09) | Active | Fast LZ4 for hot data and the network |
| MemoryPack / MessagePack | 1.22.0 (2026-11-11) / 4.1.1 (2026-12-10) | Active | Binary serializers for save metadata and packets. Chunk payloads should use our own format (see [06-world-storage.md](06-world-storage.md)) [opinion] |

### Developer UI and in-game UI

| Library | Latest version (date) | Status | Notes |
|---|---|---|---|
| Hexa.NET.ImGui | 2.2.9 stable (2025-10-10); 3.1.0-experimental (2026-07-31); last commit 2026-08-01 | Slow | MIT. Docking with DockBuilder, multi-viewport, ImPlot, ImGuizmo and ImNodes packages, backends including Vulkan and OpenGL3, SDL2 and GLFW packages, and an SDL3 backend folder in the repo. UTF-8 overloads avoid allocations ([README](https://github.com/HexaEngine/Hexa.NET.ImGui)) |
| ImGui.NET | 1.91.6.1 (2025-01-06); last commit 2026-07-20 | Slow | The original author stepped back in 2023, and "@zaafar ... continues to actively maintain the library" ([README](https://github.com/ImGuiNET/ImGui.NET)). The README does not mention docking |
| Myra | 1.6.8 (2026-10-18) | Active | Retained-mode game UI (NuGet). Whether it works outside MonoGame, FNA or Stride is [unverified] |
| Gum (Gum.MonoGame) | 2026.12.2.1 (2026-12-02) | Active | Tied to MonoGame |
| RmlUi.Net | 1.0.1 | Unknown | Small, little-used binding (NuGet search) |

For the in-game UI, a small retained UI drawn by our own renderer is likely simpler than adapting a framework-bound library [opinion]. ImGui stays for debug and editor tools.

### Audio

| Library | Latest version (date) | Status | Notes |
|---|---|---|---|
| OpenAL Soft (native) | 1.25.2 (May 2026; the release page shows no year) | Active | 3D positional audio ([releases](https://github.com/kcat/openal-soft/releases)). Bindings: Silk.NET.OpenAL 2.23.0 or OpenTK.Audio.OpenAL 4.9.4. The NuGet native package Silk.NET.OpenAL.Soft.Native is still on 1.23.1 (2024), so ship our own native build |
| miniaudio (native) | 0.11.26 (2026-10-31) | Active | Single-file C library. Bindings: Hexa.NET.MiniAudio 1.0.1 (2026-03-08) and JAJ.Packages.MiniAudioEx 4.0.1 (2026-11-05). SoundFlow 1.4.2 (2026-10-22) is a full .NET audio engine (NuGet) |
| SDL3_mixer | ppy.SDL3_mixer-CS 2026.1217.0 (2026-12-17) | Active | Comes with the SDL3 bindings |
| SoLoud | Upstream release 2020; last commit 2024-08 | Abandoned | Avoid |

### Modding and scripting tools

| Library | Latest version (date) | Status | Notes |
|---|---|---|---|
| Lib.Harmony | 2.4.3 (2026-10-11); 3.0.0-rc.11 (2026-12-12) | Active | Runtime method patching. Vintage Story ships it as `0Harmony.dll` ([VS wiki](https://wiki.vintagestory.at/Modding:Monkey_patching)) |
| Wasmtime (.NET) | 51.0.2 (2026-12-19) | Active | Bytecode Alliance embedding of Wasmtime ([repo](https://github.com/bytecodealliance/wasmtime-dotnet)) |
| Roslyn (Microsoft.CodeAnalysis.CSharp) | 5.13.0 (2026-12-14) | Active | Compiles mod source in-game (the s&box model) |
| Mono.Cecil | 0.11.6 (2024-10-02) | Slow | IL inspection for checking mod DLLs against an API whitelist |
| Jint / NLua / MoonSharp | 4.18.2 (2026-11-30) / 1.7.9 (2026-05-01) / 3.0.0-beta.1 (2026-07-04) | Active / slow / slow | Interpreted scripting if we want a lighter mod tier |
| Arch / Friflo.Engine.ECS | 3.2.0 (2026-12-04) / 3.6.0 (2026-03-23) | Active / slow | Optional ECS libraries for entities (not for voxels) |

## Precedents

| Game | Stack | Mods | What it shows |
|---|---|---|---|
| **Vintage Story** | C#, engine "extensively rewritten in C# and OpenTK" from ManicDigger ([Wikipedia](https://en.wikipedia.org/wiki/Vintage_Story)). .NET 7 before 1.21, .NET 8 from 1.21, .NET 10 from 1.22 ([VS wiki](https://wiki.vintagestory.at/Guide:Dedicated_Server)). Singleplayer runs a server thread with an in-memory connection ([VS wiki](https://wiki.vintagestory.at/index.php/Modding:Understanding_the_VS_Engine)) | Theme packs, content mods (JSON, no C#) and code mods (C# DLLs) ([VS wiki](https://wiki.vintagestory.at/Modding:Mod_Types)). Harmony is bundled; patches "are often fragile and break easily" ([VS wiki](https://wiki.vintagestory.at/Modding:Monkey_patching)) | The closest match to Tessera. Dedicated server estimate: "1 GB base RAM + 300 MB per player" ([VS wiki](https://wiki.vintagestory.at/Guide:Dedicated_Server)). Wikipedia cites *Rock Paper Shotgun* praising its "much better performance" than Minecraft. No sourced memory or performance complaints were found in this pass [unverified] |
| **Space Engineers** (VRage 2) | C#. The source repo has `VRage`, `VRage.Game`, `VRage.Render` and others as `.csproj` projects, built with Visual Studio 2013 ([GitHub](https://github.com/KeenSoftwareHouse/SpaceEngineers)). Source published 2015-05-14; public updates stopped at the end of 2016 ([Wikipedia](https://en.wikipedia.org/wiki/Space_Engineers)). Archived 2022-01-06, under an EULA rather than an open licence | In-game scripts and mods (not researched) | A large C# voxel-physics game shipped years ago on .NET Framework |
| **Space Engineers 2** (VRage 3) | Early access 2025-01-27 on VRage 3.0 ([Wikipedia](https://en.wikipedia.org/wiki/Keen_Software_House)). Whether VRage 3 is C# is [unverified] | Not researched | Grid/block design is covered in [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md) |
| **Terraria + tModLoader** | tModLoader pins FNA as a submodule, is MIT-licensed ([GitHub](https://github.com/tModLoader/tModLoader)) and needs the .NET 8 SDK ([wiki](https://github.com/tModLoader/tModLoader/wiki/tModLoader-guide-for-developers)). Vanilla Terraria's XNA/FNA split by platform is [unverified] | C# mods that the game unloads; the wiki has a "Fixing Mod Not Fully Unloaded" page. In-game rebuild and reload is [unverified] | C# mod culture works at scale. Unloading needs ongoing effort |
| **Stardew Valley + SMAPI** | SMAPI 4.0.0 for Stardew 1.6 (2024-03-19): "Updated to .NET 6" ([release notes](https://github.com/Pathoschild/SMAPI/blob/develop/docs/release-notes.md)). Use of MonoGame is [unverified] | C# mods through a community loader | Mod loaders follow the game's runtime upgrades |
| **s&box** | Source 2 (C++) with a C# layer. Released 2026-04-28, Linux build September 2026, free to play since 2026-12-15 ([Wikipedia](https://en.wikipedia.org/wiki/S%26box)). Engine C# is MIT on GitHub and needs the .NET 11 SDK ([sbox-public](https://github.com/Facepunch/sbox-public)) | User C# with hotload; docs mention "API whitelist information" ([docs](https://sbox.game/dev/doc/code)). How the whitelist is enforced is [unverified] | A current, open-source reference for C# hotload and restricting mod code |
| **Hytale** | Client "written in C#", server in Java. A C++ rewrite was abandoned. Early access 2026-01-13 on Windows, macOS and Linux ([Wikipedia](https://en.wikipedia.org/wiki/Hytale)) [community] | Server-side Java plugins plus JSON (see [02-platform-and-backend.md](02-platform-and-backend.md)) | A C# client for a large voxel sandbox, shipped in 2026 |
| **FNA / FNA3D** (framework) | Monthly releases (26.12 on 2026-12-01). Has a NativeAOT guide using .NET 8 ([FNA docs](https://fna-xna.github.io/docs/appendix/Appendix-A%3A-NativeAOT-on-PC/)). Will need glibc 2.41 (Steam Linux Runtime 4.0) from 2027-04-01 ([FNA docs](https://fna-xna.github.io/docs/appendix/Appendix-F%3A-Upcoming-Support-Changes/)) | - | C# games ship on Linux and Steam Deck. Build Linux binaries in the Steam Linux Runtime container |

**What they show** [opinion]:

- C# is fast enough for a large voxel sandbox if the voxel core is data-oriented.
- An integrated-server design is normal in C# games.
- A JSON content tier plus a C# DLL tier creates a strong mod scene.
- The weak points are fragile Harmony patches, mod unloading, and keeping modders on an old runtime for years.

## Pitfalls and mitigations

| Pitfall | Why it happens | Mitigation |
|---|---|---|
| GC pauses with huge voxel data | Gen 0 and gen 1 collections stop all managed threads ([Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/background-gc)). Many small objects and references make tracing expensive | Store chunks as reference-free arrays (palette indices, `ushort` IDs) or in `NativeMemory`. Pool chunk buffers and meshing scratch space; reuse large buffers rather than allocating them ([Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap)). Make zero allocations per frame a tested budget [opinion] |
| LOH churn | Each new array of 85,000 bytes or more is cleared (about 16 ms for 16 MB) and is freed only by gen 2 ([Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap)) | Fixed-size chunk buffers below the LOH threshold, or native slabs. `ArrayPool<T>` for transient work |
| Heap bloat on the server | Server GC grows the heap aggressively, and DATAS trades throughput for size ([Learn](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/datas)) | Client: workstation GC with background GC, and `SustainedLowLatency` during play. Server: try DATAS (the default with server GC) against workstation GC, using `GCConserveMemory` and `GCHeapHardLimit` for hosted servers. Measure both [opinion] |
| Per-object memory overhead | Every managed object carries a header. Per-block objects multiply it by millions | No per-voxel or per-block objects. Struct-of-arrays, and block states as integer IDs into tables [opinion]. Header size per object is not stated here [unverified] |
| Interop cost | Each P/Invoke switches GC mode. `DllImport` stubs are generated at runtime ([Learn](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/pinvoke-source-generation)) | Batch native calls (one draw-list submit, not one call per chunk). Use `LibraryImport` and function pointers. Use `SuppressGCTransition` only for trivial calls ([API docs](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.suppressgctransitionattribute)) |
| Startup and JIT warm-up | Tier-0 JIT code is slow and the first use of each feature compiles code | ReadyToRun (composite for self-contained builds) ([Learn](https://learn.microsoft.com/en-us/dotnet/core/deploying/ready-to-run)). Warm up mesher and worldgen paths on the loading screen [opinion]. Mods loaded into collectible contexts always use the JIT, because R2R code is ignored there ([Learn](https://learn.microsoft.com/en-us/dotnet/standard/assembly/unloadability)) |
| NativeAOT tempts but blocks mods | No `Assembly.LoadFile` and no `Reflection.Emit` ([Learn](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/)). Harmony patches methods at runtime, so it needs the JIT [opinion] | Use NativeAOT only for tools such as a world converter or a mod-free benchmark server |
| Mod unload leaks | Unloading is cooperative. Statics, GC handles, threads and event subscriptions keep the context alive ([Learn](https://learn.microsoft.com/en-us/dotnet/standard/assembly/unloadability)) | The mod API hands out IDs and handles, not engine objects, and subscriptions go through a per-mod registry the engine can clear. Run unload checks in CI with a `WeakReference` loop [opinion] |
| Harmony patch fragility | Patches break when engine internals change ([VS wiki](https://wiki.vintagestory.at/Modding:Monkey_patching)) | Offer stable events, registries and data hooks so most mods never need to patch [opinion] |
| No in-process sandbox | CAS and AppDomains are gone; use OS boundaries ([Learn](https://learn.microsoft.com/en-us/dotnet/core/porting/net-framework-tech-unavailable)) | See below |
| Linux and Steam Deck builds | Linux binaries depend on glibc (FNA will require 2.41 from 2027-04-01) | Build Linux releases in the Steam Linux Runtime container, as FNA does ([FNA docs](https://fna-xna.github.io/docs/appendix/Appendix-A%3A-NativeAOT-on-PC/)). Do not rely on AVX-512: the Steam Deck's CPU lacks it [unverified] |
| WSL2 development | The WSL2 Vulkan path goes through Mesa's "dozen" layer (see [10-graphics-api-choice.md](10-graphics-api-choice.md)) | Run the client natively on Windows. Run the headless server and tests in WSL2. The same .NET code runs on both |

### Mod security options

| Option | Precedent | Protection | Cost |
|---|---|---|---|
| Full-trust C# DLLs | Vintage Story, tModLoader, SMAPI | None (any code runs) | Lowest. Proven mod culture |
| Source mods compiled in-game by Roslyn, checked against an API whitelist | s&box ("API whitelist" in its docs; details [unverified]) | Medium. Without CAS this is not a hard security boundary [opinion] | Medium: maintain the whitelist and the compiler pipeline |
| Mod DLLs checked by IL inspection (Mono.Cecil) | None found | Same weakness as the whitelist, plus obfuscation risk [opinion] | Medium |
| WASM modules in Wasmtime 51.0.2 | No shipped voxel game found (see [02-platform-and-backend.md](02-platform-and-backend.md)) | Strong: a real sandbox | High: a separate API surface and mod toolchain |
| Mods in a separate process | Microsoft's recommended boundary | Strong | High: IPC latency, which is bad for per-tick gameplay hooks [opinion] |

## A C# skeleton sketch

This is a sketch only. The milestone plan is in [04-scope-and-skeleton.md](04-scope-and-skeleton.md). All of it is [opinion].

- `Tessera.Core`: math, IDs, a fixed-point or double world position type, and pooled buffers. No native dependencies.
- `Tessera.Sim`: voxel storage (native slabs), worldgen, ticking and contraptions. No graphics. Unit-testable in WSL2.
- `Tessera.Server`: a headless host on top of Sim, with networking (LiteNetLib) and storage (SQLite plus zstd).
- `Tessera.Client`: SDL3 windowing and input, the Vulkan or SDL_GPU renderer, meshing jobs, UI and audio. It hosts an integrated `Tessera.Server` for singleplayer.
- `Tessera.Modding.Api`: the only assembly mods reference. Stable interfaces, events and registries.
- `Tessera.Tools`: world converter, benchmarks and asset baking. NativeAOT is fine here.

Suggested starting runtime settings for the client, to tune once profiling data exists:

```json
{
  "configProperties": {
    "System.GC.Server": false,
    "System.GC.Concurrent": true,
    "System.GC.ConserveMemory": 5
  }
}
```

## Recommendation

All judgements in this section are [opinion].

1. **If we go C#: .NET 10, engineless, with SDL3 (ppy.SDL3-CS) and Vortice.Vulkan,** with the SDL3 GPU API as the simpler fallback if raw Vulkan costs too much time. These bindings are all active and target .NET 10. They avoid two risks: Silk.NET's unreleased 3.0 and Veldrid's frozen codebase.
2. **Design the voxel core as data, not objects.** Use native or reference-free chunk storage, pooled buffers and zero per-frame allocations, and treat any GC pause over budget as a bug. This one rule decides whether C# works for Tessera.
3. **Use the JIT plus ReadyToRun for the client and server,** so C# DLL mods stay possible. Use NativeAOT only for tools.
4. **Copy Vintage Story's mod tiers** (JSON content, then full-trust C# code mods behind an opt-in warning). Shape the API so that a whitelist or WASM tier can be added later without breaking content mods.
5. **Library picks:** LiteNetLib (add encryption), Microsoft.Data.Sqlite with ZstdSharp (or the built-in `ZstandardStream` on .NET 11), K4os LZ4, JoltPhysicsSharp for free bodies, Hexa.NET.ImGui for dev tools, and OpenAL Soft or miniaudio for audio.
6. **C# versus C++.** C# fits the developer's skills and suits AI agents: strong typing, fast builds and good analyzers. The price is GC discipline and no in-process mod sandbox. Compare with [09-cpp-engineless-stack.md](09-cpp-engineless-stack.md) before deciding.

## Open questions and unverified claims

- **Research limits.** The shared web-search budget ran out after the first search. Every version and date here comes directly from the nuget.org registration API and GitHub release and commit feeds. Narrative claims come from official docs, project READMEs and Wikipedia.
- **GC pause numbers.** No measured pause times for a voxel-scale C# game were found. Build a benchmark early: stream chunks while flying and record GC pauses with PerfView or `dotnet-counters`.
- **Vintage Story performance and memory complaints.** None were sourced in this pass. Wikipedia only cites praise. The forums were not searched.
- **Space Engineers 2 / VRage 3 language.** Not confirmed as C#.
- **Hytale's C# client.** Sourced from Wikipedia [community], which cites Hytale's own posts. The primary posts were not read.
- **s&box API whitelist.** How it is enforced (IL check, compile-time check, or both) was not read.
- **SDL 3.5.x.** Whether the 3.5.2 tag is a development or a stable release.
- **JoltPhysicsSharp native platforms, and BepuPhysics determinism.** Not checked.
- **Myra outside MonoGame.** Not checked.
- **Steam Deck and AVX-512.** Lack of AVX-512 on the Deck's Zen 2 CPU is from general knowledge.
- **ppy.SDL3-CS used by osu!.** Inferred from the ppy organisation name.
- **OpenAL Soft 1.25.2 date.** The release page shows "12 May" without a year. 2026 is inferred from its order among the other releases.
- **Silk.NET 3.0 timeline.** No date was announced. Its windowing backend (SDL3 or not) was not confirmed from the README.

## See also

- [README.md](README.md): index and tag conventions
- [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md): off-grid voxel representation, voxel bodies
- [02-platform-and-backend.md](02-platform-and-backend.md): engine and language comparison, backend, modding overview
- [03-tooling-inspiration.md](03-tooling-inspiration.md): Create, Litematica and building tools
- [04-scope-and-skeleton.md](04-scope-and-skeleton.md): scope lessons, skeleton and milestones
- [05-runtime-memory-and-lod.md](05-runtime-memory-and-lod.md): runtime memory, chunk streaming, LOD
- [06-world-storage.md](06-world-storage.md): on-disk world format and compression
- [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md): coordinates, determinism, performance budgets
- [09-cpp-engineless-stack.md](09-cpp-engineless-stack.md): the C++ alternative to this doc
- [10-graphics-api-choice.md](10-graphics-api-choice.md): Vulkan, SDL3 GPU, WebGPU and others
- [11-ai-assisted-development.md](11-ai-assisted-development.md): working with AI coding agents

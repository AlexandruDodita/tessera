# C++ engineless stack

*Researched 2026-12-21. Confidence tags: see [README](README.md#conventions).*

This doc lists the C and C++ libraries a custom Tessera engine would be built from, with versions and maintenance status as of 2026-12-21. It then compares a C++ codebase with a C# codebase for one developer working with AI coding agents, and looks at a hybrid of the two. Version dates come from each project's GitHub release or tag pages unless another source is linked. "Active" means a release or commit in the last few months, "slow" means no release for over a year, and "abandoned" means no activity at all.

## Key takeaways for Tessera

- **Every library Tessera needs is a mature, active C or C++ library.** That includes SDL3, Jolt, Dear ImGui, RmlUi, miniaudio, zstd, SQLite, GameNetworkingSockets, Luau and wasmtime. C# reaches the same libraries through bindings. So the real question is not which libraries to use but which language *our own* code is written in [opinion].
- **Use SDL3, not GLFW, for the platform layer.** SDL 3.4.22 is the current stable release (2026-12-01), and the 3.6 beta (2026-12-19) says 3.6.0 ships "next month" ([SDL releases](https://github.com/libsdl-org/SDL/releases)). SDL also covers audio, gamepads and a GPU API. GLFW covers only windows, input and context or surface creation [opinion].
- **Start rendering on the SDL3 GPU API, behind our own thin renderer interface.** It has compute, indirect draws and storage buffers, and runs on Vulkan, D3D12 and Metal. It has no mesh shaders, no ray tracing and no bindless resources ([SDL wiki](https://wiki.libsdl.org/SDL3/CategoryGPU)). If Tessera later needs ray-traced lighting for rotated grids (see [01](01-off-grid-voxel-tech.md)), move to raw Vulkan with volk, vk-bootstrap and VMA, or to NVRHI [opinion].
- **Jolt 5.7 fits contraptions, with one catch.** It is deterministic only when the same binary runs the same API calls in the same order. Determinism across platforms (a Windows client with a Linux server) needs a CMake option that costs about 8% and is "less tested" ([Jolt docs](https://jrouwe.github.io/JoltPhysics/index.html)). Sync moving bodies as state, not by lockstep [opinion].
- **Keep the C++ build simple: CMake 4.5, vcpkg, precompiled headers and optional unity builds.** Do not use C++20 modules yet: CMake still does not support header units, `import std` works only with Ninja, and about 10% of tracked libraries support modules ([CMake](https://cmake.org/cmake/help/latest/manual/cmake-cxxmodules.7.html), [arewemodulesyet](https://arewemodulesyet.org/)).
- **C++ debugging costs more on Windows.** MSVC's AddressSanitizer cannot be combined with Edit and Continue (Hot Reload) or incremental linking, and MSVC has no UBSan ([Microsoft](https://learn.microsoft.com/en-us/cpp/sanitizers/asan)). Run ASan and UBSan builds of the headless server and tests on Linux or WSL2 in CI [opinion].
- **Mods: Luau for scripts, WASM for heavier or compiled mods, and never native DLL mods.** Luanti and Teardown use Lua, and Minecraft Bedrock uses JavaScript with JSON add-ons. Luau ships a sandbox and an interrupt hook for runaway scripts ([Luau](https://luau.org/sandbox)). wasmtime ships prebuilt C and C++ API binaries, so no Rust toolchain is needed ([wasmtime](https://docs.wasmtime.dev/c-api/)).
- **For this team, C# is the better main language. Do not start with a hybrid** [opinion]. C++ wins on library access, low-level control and a future console path. C# wins on memory safety, build speed, debugging and how reliably agents produce working code. Add a small C++ core later only if profiling finds a hot loop that C# SIMD cannot fix. Keep hot-loop interfaces flat (arrays in, buffers out) so that stays possible.

## Platform layer

| Library | Latest version | Status | Covers | Notes |
|---|---|---|---|---|
| SDL3 | 3.4.22 stable (2026-12-01). 3.6 beta "preview-3.5.2" (2026-12-19) ([releases](https://github.com/libsdl-org/SDL/releases)) | Active, monthly bugfix releases | Window, input, gamepads, audio, threads, filesystem, 2D renderer, GPU API, and OpenXR in 3.6 | 3.4.0 was announced 2026-01-01 and improved GPU and 2D interop, built-in PNG support and Emscripten builds ([announcement](https://discourse.libsdl.org/t/announcing-sdl-3-4-0/65438)) |
| GLFW | 3.5.1 (2026-07-31). Version 3.5 was skipped "because of an accidentally published incorrect Git tag" ([glfw.org](https://www.glfw.org/)) | Slow (3.4 came out in Feb 2024) | Window, input, OpenGL context or Vulkan surface | No audio, no gamepad rumble or haptics [unverified], no GPU abstraction |

- **Why SDL3 for Tessera** [opinion]: one dependency covers the platform, the GPU API and audio fallback. It works the same on Windows, Linux and Steam Deck. Luanti also moved its platform layer to SDL2 (see [02](02-platform-and-backend.md)).
- **SDL 3.6 GPU additions** (beta notes): occlusion queries, timestamp queries, storage writes from vertex and fragment shaders, GPU buffer-to-texture copies, a 10-bit packed vertex format, a WebGPU backend, and OpenXR sessions ([3.6 preview](https://github.com/libsdl-org/SDL/releases/tag/preview-3.5.2)). Occlusion queries and packed vertex formats both help voxel rendering [opinion].

## Graphics

### Raw Vulkan helpers

These libraries cut Vulkan setup code without hiding the API.

| Library | Latest | Status | What it does |
|---|---|---|---|
| volk | 1.4.350 (2026-05-04) ([releases](https://github.com/zeux/volk/releases)) | Active (commit activity not checked) | Loads Vulkan entry points without linking the loader [unverified detail] |
| vk-bootstrap | v1.4.371 (2026-12-15), tagged with each Vulkan-Headers update ([tags](https://github.com/charles-lunarg/vk-bootstrap/tags)) | Active | Instance creation, physical device selection, device and queue creation, swapchain. Needs C++17 and Vulkan Headers 1.1+. The README says to pin a tag ([repo](https://github.com/charles-lunarg/vk-bootstrap)) |
| VulkanMemoryAllocator (VMA) | v3.5.0 (2026-10-26) ([releases](https://github.com/GPUOpen-LibrariesAndSDKs/VulkanMemoryAllocator/releases)) | Active | GPU memory sub-allocation. Matters for thousands of chunk mesh buffers [opinion] |

Raw Vulkan gives full control: bindless, mesh shaders, ray queries. It is also the most code to write and the most code that can be subtly wrong. Agents can write it, but sync and barrier bugs show up only on some drivers [opinion]. Steam Deck runs Vulkan natively. WSL2's Vulkan goes through Mesa's non-conformant "dozen" layer (per the project's setup notes), so the client must be built and tested natively on Windows.

### Abstraction layers

| Layer | Latest | Status | Backends | Voxel-relevant features | Fit for Tessera [opinion] |
|---|---|---|---|---|---|
| SDL3 GPU API | Ships with SDL 3.4.22. 3.6 in beta | Active | Vulkan, D3D12, Metal, WebGPU ([wiki](https://wiki.libsdl.org/SDL3/CategoryGPU)) | Compute, indirect draw and dispatch, storage buffers. No mesh shaders, ray tracing or bindless. Left-handed coordinates. 4 uniform slots per stage. Shaders cross-compiled with SDL_shadercross | Best first choice. Small API, same vendor as the platform layer. Its own FAQ says "If you need cutting-edge features with limited hardware support, this API is probably not for you" |
| bgfx | No tagged releases. Last commit 2026-12-18 | Active | D3D11, D3D12, Metal, OpenGL 4.3+, GLES 3+, Vulkan, WebGL 2, WebGPU (Dawn) ([repo](https://github.com/bkaradzic/bgfx)) | Compute and indirect draw [unverified]. Bindings for C#, Python and others | Proven (MAME, Crypt of the NecroDancer). Its own shader dialect and build tooling add learning cost |
| Diligent Engine | Last GitHub release v2.5.6 (2024-09-02). Commits up to 2026-12-17 | Active code, rare releases | D3D11, D3D12, Vulkan, Metal, OpenGL/GLES, WebGPU ([repo](https://github.com/DiligentGraphics/DiligentEngine)) | Compute, mesh shaders, ray tracing, bindless, sparse resources | Most features, but large. Pin a commit, not a release. Apache 2.0 |
| NVRHI | No releases. Last commit 2026-11-23 | Active | D3D12 and Vulkan 1.3. Windows and Linux, x64 and ARM64 ([repo](https://github.com/NVIDIA-RTX/NVRHI)) | Graphics, compute, ray tracing and meshlet pipelines. Optional automatic barrier tracking | Good "Vulkan without the barrier pain" step if we outgrow SDL GPU. No macOS. MIT |
| sokol_gfx | No releases. Changelog entries up to 2026-12-20 | Active | GL, GLES, D3D11, Metal, WebGPU, plus an experimental Vulkan backend (Linux Dec 2025, Windows Jan 2026) ([changelog](https://github.com/floooh/sokol/blob/master/CHANGELOG.md)) | Compute, storage buffers, and indirect draw and dispatch (added 2026-11-21) | Nice single-header design, but its Vulkan backend is still experimental |
| The Forge | v1.63 (2025-03-20). The README says development of 1.64 "continued on" Codeberg ([repo](https://github.com/ConfettiFX/The-Forge)) | Unclear on GitHub | D3D12 on Windows (Vulkan was removed from the Windows runtime in 1.59), Vulkan on Steam Deck, Android and Quest, Metal on Apple. Consoles need a commercial licence | Ray tracing, GPU-driven rendering | AAA pedigree (Starfield, Forza), but it rewrites its interfaces often (a C99 rewrite in 1.62). Too much churn for us |
| Filament | v1.82.0 (2026-12-14) ([releases](https://github.com/google/filament/releases)) | Active | Vulkan, Metal, OpenGL, WebGL [unverified] | PBR renderer with its own material system | Wrong level. It is a renderer, not a GPU abstraction, so custom voxel meshing and GPU culling fight its design |
| WebGPU in C++ (Dawn or wgpu-native) | Not checked | [unverified] | Vulkan, D3D12, Metal | Compute, no ray tracing [unverified] | An option if a web build ever matters. Not researched here |

**Fit for voxel rendering** [opinion]. Tessera's base renderer needs chunk meshes (with greedy or face-packed vertices), frustum and occlusion culling, indirect multi-draw and compute-based meshing or LOD. SDL GPU covers all of these (occlusion queries arrive in 3.6). The features it lacks (bindless textures, mesh shaders and ray queries) matter only for a later GPU-driven or ray-traced renderer. Graphics API choice is covered in [10-graphics-api-choice.md](10-graphics-api-choice.md).

## Core libraries

| Area | Library | Latest | Status | Notes for Tessera |
|---|---|---|---|---|
| Physics | Jolt Physics | v5.7.0 (2026-11-14) ([release notes](https://github.com/jrouwe/JoltPhysics/blob/master/Docs/ReleaseNotes.md)) | Active | See below. Builds with VS 2022+, Clang 16+ or GCC 12+. Used by Horizon Forbidden West and Death Stranding 2, and integrated into Godot ([repo](https://github.com/jrouwe/JoltPhysics)) |
| ECS | EnTT | v4.0.0 (2026-07-23) ([release](https://github.com/skypjack/entt/releases/tag/v4.0.0)) | Active | 4.0 requires C++20 and CMake 3.28, with many breaking renames. Sparse-set design, header-only [unverified] |
| ECS | flecs | v4.2.0 (2026-11-04) ([release](https://github.com/SanderMertens/flecs/releases/tag/v4.2.0)) | Active | C core with a C++ API [unverified], a REST server for its web explorer, and Flecs Script (4.2 added "fine grained reactivity" and async blocks). 4.2 also breaks some APIs (`scoped_world` removed) |
| Debug and tools UI | Dear ImGui | v1.93.1 (2026-11-26) ([releases](https://github.com/ocornut/imgui/releases)) | Active | 1.93.0 reworked `ImDrawList` strokes and broke `AddLine()` pixel offsets ([1.93.0](https://github.com/ocornut/imgui/releases/tag/v1.93.0)). Use it for dev tools and editors, not player UI [opinion] |
| Game UI | RmlUi | 6.3 (2026-08-22) ([repo](https://github.com/mikke89/RmlUi)) | Active | HTML and CSS based, with data binding (MVC) and a Lua plugin. Renderers for GL3, Vulkan, D3D11, D3D12 and SDL GPU. The SDL GPU renderer lacks clip masks, filters and shaders. Used by the Thief and System Shock 2 remasters. MIT |
| Audio | miniaudio | 0.11.26 (2026-10-31) ([releases](https://github.com/mackron/miniaudio/releases)) | Active | Single-file C library. Enough for survival-game audio [opinion] |
| Compression | zstd | v1.6.0 (2026-11-23) ([releases](https://github.com/facebook/zstd/releases)) | Active | For chunk saves and network snapshots. Use trained dictionaries for small chunks (see [06](06-world-storage.md)) [opinion] |
| Compression | LZ4 | v1.11.1 (2026-11-10) ([releases](https://github.com/lz4/lz4/releases)) | Active | For hot in-memory chunk compression, where speed matters more than ratio [opinion] |
| Storage | SQLite | 3.55.0 (2026-12-07) ([sqlite.org](https://www.sqlite.org/index.html)) | Active | Same choice as Luanti and Vintage Story (see [02](02-platform-and-backend.md)) |
| Networking | GameNetworkingSockets | v1.6.1 (2026-10-03) ([releases](https://github.com/ValveSoftware/GameNetworkingSockets/releases)) | Active | Reliable and unreliable messages. In 1.6.0, P2P and ICE are on by default and TURN was added. 1.6.1 adds iOS support. Builds with vcpkg features |
| Networking | ENet | v1.3.18 (2024-04-15) ([tags](https://github.com/lsalzman/enet/tags)) | Slow but stable | Small and simple. No encryption [unverified] |
| Networking | yojimbo | v1.16.1 (2026-11-20) ([repo](https://github.com/mas-bandwidth/yojimbo)) | Active | Encrypted, authenticated client/server, "designed for client/server games with 100 players or less". The README mentions no P2P mode. BSD-3 |
| Math | GLM | 1.0.3 (2025-12-31) ([releases](https://github.com/g-truc/glm/releases)) | Slow | Fine for a start. Tessera needs its own fixed-point or 64-bit world coordinates anyway (see [07](07-precision-determinism-budgets.md)) [opinion] |

### Jolt Physics in detail

- **Determinism.** In v5.7.0 the simulation "is now always deterministic". The setting that turned it off was removed because turning it off hurt stacking ([release notes](https://github.com/jrouwe/JoltPhysics/blob/master/Docs/ReleaseNotes.md)).
- **Conditions.** Determinism needs "the same binary code", and "the APIs that modify the simulation are called in exactly the same order" ([docs](https://jrouwe.github.io/JoltPhysics/index.html)).
- **Cross-platform determinism** needs `CROSS_PLATFORM_DETERMINISTIC` in CMake. That makes Jolt "approximately 8% slower", and the docs call it "less tested than other features". It is tested with MSVC 2022, Clang, GCC and Emscripten on Windows, macOS and Linux ([docs](https://jrouwe.github.io/JoltPhysics/index.html)). Version 5.6.0 fixed an ARM64 versus x64 determinism bug in double-precision builds ([release notes](https://github.com/jrouwe/JoltPhysics/blob/master/Docs/ReleaseNotes.md)).
- **Large worlds.** `JPH_DOUBLE_PRECISION` stores positions as doubles and runs "5-10% slower" ([docs](https://jrouwe.github.io/JoltPhysics/index.html)). An infinite world needs either this or origin rebasing (see [07](07-precision-determinism-budgets.md)).
- **Voxels.** Jolt has no voxel shape. Tessera would build collision from grids itself, for example as compound shapes of boxes per structure [opinion]. 5.7.0 added a `ModifyShapes` overload for `MutableCompoundShape`, which is useful when a contraption's block set changes.
- **For C#,** Jolt is reached through a binding. See [08-csharp-engineless-stack.md](08-csharp-engineless-stack.md).

### EnTT or flecs

| | EnTT 4.0 | flecs 4.2 |
|---|---|---|
| Language and API | Modern C++20 templates | C core plus C++ wrapper [unverified] |
| Tooling | None built in [unverified] | REST server for its web explorer, Flecs Script |
| Relationships and queries | Basic [unverified] | First-class relationships and a query language [unverified] |
| Compile-time cost | Heavy template use [opinion] | Lighter in C++ (C core) [opinion] |
| Recent breaking changes | Many in 4.0 | Some in 4.2 |

Use the ECS for entities, items and contraption parts, not for voxels. Voxels belong in chunk arrays [opinion]. flecs' explorer and C core make it the easier choice for a mixed C#/C++ project [opinion].

## Build and iteration

### Build system and packages

| Tool | Latest | Status | Role |
|---|---|---|---|
| CMake | 4.5.2 (2026-12-18) ([releases](https://github.com/Kitware/CMake/releases)) | Active | Build system. Has "Visual Studio 18 2026" and Ninja generators ([docs](https://cmake.org/cmake/help/latest/manual/cmake-cxxmodules.7.html)) |
| vcpkg | 2026.10.16 tag, published 2026-10-20 ([releases](https://github.com/microsoft/vcpkg/releases)) | Active | Package manager with a manifest file and binary caching. GameNetworkingSockets documents vcpkg features directly |
| Conan | 2.35.0 (2026-11-30) ([releases](https://github.com/conan-io/conan/releases)) | Active | Python-based package manager. Familiar to a Python developer, but adds a second build language [opinion] |
| CPM.cmake | v0.43.2 (2026-09-24) ([releases](https://github.com/cpm-cmake/CPM.cmake/releases)) | Active | Pulls sources at configure time. Simplest for header-only and small libraries |

Use CMake presets with vcpkg in manifest mode, and use CPM only for single-header libraries [opinion]. The same presets serve MSVC on Windows (the client) and GCC or Clang in WSL2 (server and tests).

### C++20 modules in 2026

- **Named modules work** in CMake with MSVC 14.34+ (VS 17.4+), Clang 16+, clang-cl 19.1+ (not with the Visual Studio generators) and GCC 14+ ([CMake](https://cmake.org/cmake/help/latest/manual/cmake-cxxmodules.7.html)).
- **`import std`** was "Added in version 4.5". It needs Clang 19.1+, MSVC 14.36+ or GCC 15+, and works only with the Ninja generators. Ubuntu releases before 26.04 ship broken libstdc++ module files ([CMake](https://cmake.org/cmake/help/latest/manual/cmake-cxxmodules.7.html)).
- **Not supported:** header units under every generator, and building BMIs for imported targets under the Visual Studio generators ([CMake](https://cmake.org/cmake/help/latest/manual/cmake-cxxmodules.7.html)).
- **Library uptake is low:** 269 of 2,700 tracked projects (about 10%) support modules ([arewemodulesyet](https://arewemodulesyet.org/)).
- **Verdict** [opinion]: skip modules for Tessera. Most of our dependencies are C libraries or headers, so modules would add toolchain risk for little gain.

### Compile-time mitigations

- **Unity builds.** CMake's `UNITY_BUILD` (since 3.16) combines sources into batches. It can cause ODR errors and anonymous-namespace clashes, and CMake advises letting developers opt in through `CMAKE_UNITY_BUILD` rather than forcing it ([CMake](https://cmake.org/cmake/help/latest/prop_tgt/UNITY_BUILD.html)).
- **Precompiled headers.** Use them for heavy third-party headers such as the STL, GLM, EnTT and Jolt [opinion]. Luanti offers precompiled headers as an experimental CMake option ([Luanti](https://github.com/luanti-org/luanti/blob/master/doc/compiling/README.md)).
- **Code rules** [opinion]: keep headers lean, use forward declarations, use a C-style API between subsystems, and avoid template-heavy code in widely included headers. Agents tend to write header-only, template-heavy code unless told otherwise.

### Hot reload

| Option | Platforms | Cost | Notes |
|---|---|---|---|
| Live++ | Windows. Xbox and PlayStation for licensed developers ([site](https://liveplusplus.tech/)) | €119 per seat per year (Individual) or €199 (Business), as a subscription. Free 30-day trial ([pricing](https://liveplusplus.tech/pricing.html)) | Patches machine code in the running process. Supports MSVC, Clang and LLD. No Linux. Version not checked |
| Visual Studio Hot Reload (Edit and Continue) | Windows, MSVC | Free | Works with CMake projects. Needs `/ZI` and `/INCREMENTAL` ([Microsoft](https://learn.microsoft.com/en-us/visualstudio/debugger/hot-reload)). Cannot be combined with ASan (below) |
| Runtime Compiled C++ | Windows, Linux, macOS ([repo](https://github.com/RuntimeCompiledCPlusPlus/RuntimeCompiledCPlusPlus)) | Free | Needs code structured around its interfaces. Last commit date not checked [unverified] |
| jet-live | Linux x86_64 and macOS arm. "I have no plans to support windows" ([repo](https://github.com/ddovod/jet-live)) | Free | Useful for the headless server in WSL2 only |
| blink | Windows ([repo](https://github.com/crosire/blink)) | Free | Not checked [unverified] |
| Gameplay in a reloadable DLL | Any | Free | Hand-rolled. Works if game state lives outside the DLL [opinion] |
| Gameplay in Luau | Any | Free | The best lever: data and scripts reload without recompiling. Bedrock's `/reload` command reloads scripts in a running world ([Microsoft](https://learn.microsoft.com/en-us/minecraft/creator/documents/scripting/introduction)) |

### Sanitizers and debugging cost

- **MSVC has AddressSanitizer** for x86 and x64 on Windows 10+, set with `/fsanitize=address`. It "isn't compatible with edit-and-continue, incremental linking, and `/RTC`" ([Microsoft](https://learn.microsoft.com/en-us/cpp/sanitizers/asan)).
- **MSVC has no UBSan, TSan or MSan.** Microsoft lists them only as possible future work ([Microsoft](https://learn.microsoft.com/en-us/cpp/sanitizers/asan)).
- **What this means for Tessera** [opinion]:
  - Keep two Windows debug configurations: "hot reload" (`/ZI`) and "ASan".
  - Run ASan, UBSan and TSan builds of the headless server and tests with Clang or GCC in WSL2 or Linux CI. Chunk meshing, compression and threading code is exactly where memory and data-race bugs hide.
- **The real cost** [opinion]: memory corruption in C++ often crashes far from its cause. Agent-written C++ compiles and passes simple tests, yet still contains lifetime bugs. Sanitizer CI and fuzzing of save and network parsers are mandatory, not optional. C# removes most of this class of bug.

## Modding from C++

### Runtimes

| Runtime | Latest | Status | Sandbox | Speed | Notes |
|---|---|---|---|---|---|
| Lua 5.x or LuaJIT | LuaJIT uses rolling releases (not checked) [unverified] | [unverified] | Hand-built: remove `io`, `os` and so on | LuaJIT is fast [unverified] | Luanti can build with LuaJIT ([Luanti](https://github.com/luanti-org/luanti/blob/master/doc/compiling/README.md)). The common C++ binding, sol2, last released v3.3.0 on 2022-06-25 ([releases](https://github.com/ThePhD/sol2/releases)) |
| Luau | 0.751 (2026-12-18), released weekly ([releases](https://github.com/luau-lang/luau/releases)) | Active | Built in: no `io` or `package`, a reduced `os`, no bytecode loading, read-only globals, per-script global tables, and an interrupt callback to stop runaway scripts. No memory limit by default, but the host can set one ([Luau](https://luau.org/sandbox)) | Native codegen exists [unverified] | Typed Lua, used by Roblox. Our best fit for gameplay scripts [opinion] |
| wasmtime | v52.0.0 (2026-12-21), a new major version roughly monthly ([releases](https://github.com/bytecodealliance/wasmtime/releases)) | Active | WASM memory isolation. Fuel and epoch interruption limits not checked in the C API docs [unverified] | JIT, close to native [unverified] | C API (`wasmtime.h`) plus a C++ header (`wasmtime.hh`). Prebuilt "-c-api" archives, or build with cargo ([docs](https://docs.wasmtime.dev/c-api/)) |
| WAMR | 2.4.6 (2026-11-17) ([repo](https://github.com/bytecodealliance/wasm-micro-runtime)) | Active | WASM isolation | Interpreter, Fast JIT, LLVM JIT with tier-up, and AOT: "Near to native speed by AOT and JIT" | Tiny footprint (about 56–59 KB interpreter), C API, builds with MSVC. No Rust needed |
| wasm3 | v0.9.1-beta.1 (2026-09-10) ([releases](https://github.com/wasm3/wasm3/releases)) | Slow or uncertain: the README still says "minimal maintenance phase" ([repo](https://github.com/wasm3/wasm3)) | WASM isolation, gas metering in 0.9.1 | Interpreter only | 2026 releases suggest a revival, but do not bet on it [opinion] |
| Native DLL or .so mods | n/a | n/a | None: full process access | Fastest | Needs C++ ABI compatibility per compiler and OS, crashes take the game down, and every mod is a malware risk. Avoid [opinion] |

### Who does what

| Game | Engine language | Mod language | Notes |
|---|---|---|---|
| Luanti | C++ (server, client and main menu, each with a Lua API, see [04](04-scope-and-skeleton.md)) | Lua, optionally LuaJIT | 5.18.1 released 2026-12-01 ([releases](https://github.com/luanti-org/luanti/releases)) |
| Teardown | Custom engine on OpenGL. "It's not built on any existing framework", "I do use some libraries for compression, reading images" ([SE Daily](https://softwareengineeringdaily.com/wp-content/uploads/2024/12/SED1772-Teardown.txt)). C++ is likely but unconfirmed [unverified] | Lua: "Teardown uses the Lua language for scripting" | Mods add levels (XML plus `.vox` files), tools via `RegisterTool()`, and spawnable prefabs ([modding docs](https://teardowngame.com/modding/)) |
| Minecraft Bedrock | C++, inherited from Pocket Edition ("written in C++ rather than Java"), per [Wikipedia](https://en.wikipedia.org/wiki/Minecraft:_Bedrock_Edition) | JavaScript or TypeScript through `@minecraft/server` and `@minecraft/server-ui`, plus JSON behaviour packs ([Microsoft](https://learn.microsoft.com/en-us/minecraft/creator/documents/scripting/introduction), [Script API](https://learn.microsoft.com/en-us/minecraft/creator/scriptapi/)) | Engine in C++, mods in a sandboxed script language, data in JSON: the model Tessera should copy if it goes C++ [opinion] |
| Roblox | C++ [unverified] | Luau | Luau's sandbox was designed for untrusted user code ([Luau](https://luau.org/sandbox)) |

## Precedents

| Project | Lesson for a C++ Tessera |
|---|---|
| Luanti | A C++ engine with Lua on top can carry a large mod ecosystem for 15 years. It also shows the engine-first trap: a strong platform, not a standout game (see [04](04-scope-and-skeleton.md)) [opinion]. |
| Teardown | One experienced developer built a custom OpenGL engine with a few libraries and Lua modding, and it shipped. The developer was a physics veteran (see [04](04-scope-and-skeleton.md)). |
| Minecraft Bedrock | A C++ engine on every platform, with JavaScript and JSON for creators. Consoles and mobile are where C++ earns its cost [opinion]. |
| Hytale | The studio's cross-platform C++ engine was about three years in and "significantly behind" in gameplay. It was dropped in Nov 2025, and the game shipped on its older engine instead ([Hytale](https://hytale.com/news/2025/11/hytale-is-saved)). The Forge README lists a "Hypixel Game Engine" among custom engines built on it ([The Forge](https://github.com/ConfettiFX/The-Forge)). That this is the dropped engine is an inference [unverified]. Lesson: a C++ rewrite is slow even for a funded team. |
| Vintage Story, Veloren, Cubyz | Shipped or playable voxel games in C#, Rust and Zig. C++ is not required for a voxel survival game (see [02](02-platform-and-backend.md)). |

## C++ versus C# for this team

All ratings in this table are judgements [opinion]. The developer is comfortable in C#, fairly comfortable in C++, and uses Python most. AI agents will write a large share of the code.

| Factor | C++ | C# (.NET) |
|---|---|---|
| Developer comfort | Fairly comfortable | Comfortable |
| Agent output | Compiles, but lifetime and undefined-behaviour bugs slip through. Needs sanitizer CI | Fewer silent failures. Exceptions and stack traces point at the bug |
| Build and iteration speed | Slow full rebuilds. Hot reload is partial or paid, and conflicts with ASan | Fast incremental builds and built-in Hot Reload |
| Debugging | Hard: memory corruption, two toolchains | Easy, except at native boundaries |
| Build complexity for agents | CMake, vcpkg, presets and two compilers are a common source of agent mistakes | `dotnet build` and NuGet |
| Library access | Direct, always the latest version, every option available | Through bindings, which may lag or be thin (see [08](08-csharp-engineless-stack.md)) |
| Performance ceiling | Highest, with full layout and SIMD control | Close for data-oriented code (structs, `Span`, SIMD intrinsics). GC needs care |
| World memory footprint | Full control | Equal if chunk data lives in arrays or native memory. Larger if voxels become objects |
| Modding | Luau or WASM (sandboxed). Native mods are unsafe | Same options, plus C# assembly mods (Vintage Story style, not sandboxed) |
| Headless Linux server | Native build | .NET runs on Linux |
| Consoles (later) | The norm on consoles | Possible but more work [unverified] |

## When C++ would be the better choice

The following are judgements [opinion]. C++ is the better choice if one or more of these becomes true:

- **Consoles become a real target.** Console SDKs and middleware are C++ first.
- **The renderer needs bleeding-edge features** (mesh shaders, ray queries, bindless) through NVRHI, Diligent or raw Vulkan. C# would then wrap a large, fast-moving C++ API.
- **Profiling shows GC pauses or managed overhead in the hot paths** (meshing, lighting, worldgen, physics glue) that data-oriented C# cannot fix.
- **The developer wants to grow as a systems programmer** and accepts the slower pace that comes with it.
- **Agents are reliably producing sanitizer-clean C++ in our CI.** If that happens, the main safety argument for C# weakens.

## Hybrid: C# game plus a small C++ core

A C# Tessera that uses SDL3, Jolt, zstd, SQLite and Luau is already a hybrid: those are all native libraries called through bindings. The question is whether to also write **our own** C++ library for hot loops.

**Costs:**

- Two languages and two build systems, and the native library must be built for each OS.
- Crashes in native code are harder to diagnose, and the interop layer can corrupt data silently. Microsoft's troubleshooting table lists access violations, silent corruption and intermittent crashes from interop mistakes ([Microsoft](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/best-practices)).
- In Visual Studio, mixed-mode (managed plus native) debugging does not support Hot Reload ([Microsoft](https://learn.microsoft.com/en-us/visualstudio/debugger/hot-reload)). Debugging across the boundary therefore costs the main C# iteration advantage.

**How to keep it cheap if we do it:**

- Use `[LibraryImport]`, blittable structs, function pointers with `UnmanagedCallersOnly` for callbacks, and `sizeof()` rather than `Marshal.SizeOf` ([Microsoft](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/best-practices)).
- Export an `extern "C"` API with no C++ types across the boundary.
- Make calls per chunk or per batch, never per voxel [opinion].

**Verdict** [opinion]: not worth it at the start. Write hot loops in C# first, using structs, `Span<T>`, `System.Runtime.Intrinsics` and native memory for chunk data. Measure them. Shape them as pure functions over flat buffers (for example, a chunk palette and indices in, packed vertices out) so that any one of them can later move to C++ behind the same signature. Do that only if a profiler shows at least about 2× to gain on a path that matters.

## Recommendation

All of the following are judgements [opinion].

1. **Main language: C#** (see [08-csharp-engineless-stack.md](08-csharp-engineless-stack.md)). Use the native libraries listed here through bindings. The deciding factors are the developer's comfort, the safety of agent-written code, and iteration speed for a one-person team.
2. **If C++ is chosen anyway** (for example, for consoles or a ray-traced renderer), use this stack:
   - Platform: SDL3 3.4, moving to 3.6 once it is stable.
   - Rendering: SDL3 GPU first, behind a thin interface. Use volk, vk-bootstrap and VMA, or NVRHI, only when we need features SDL GPU lacks.
   - Physics: Jolt 5.7. Turn on cross-platform determinism only if the design relies on it.
   - ECS: flecs.
   - UI: Dear ImGui for tools, RmlUi for game UI.
   - Audio, compression and storage: miniaudio, zstd plus LZ4, SQLite.
   - Networking: GameNetworkingSockets.
   - Mods: Luau for scripts, WAMR or wasmtime for WASM mods.
   - Build: CMake presets plus vcpkg, PCH, opt-in unity builds, no modules.
   - CI: sanitizer runs on Linux.
3. **Hybrid:** do not start with one. Design hot loops as swappable pure functions over flat buffers and decide from profiler data, not up front.
4. **Whichever language we pick, put gameplay content in data and scripts** (JSON plus Luau). Iteration speed then depends less on the engine language, and modders get the same tools we use.

## Open questions and unverified claims

- **Search budget.** The shared web-search budget ran out early in this session. Most facts here come from direct fetches of official pages and the GitHub API, and a few planned checks were not done (listed below).
- **Not checked:** volk's commit activity, sokol_gfx's non-Vulkan backend list (GL, GLES, D3D11, Metal, from general knowledge), LuaJIT and blink status, RCC++ commit recency, ENet encryption, bgfx compute and indirect-draw support, Filament's backends, Dawn and wgpu-native versions, Roblox's engine language, and wasmtime fuel and epoch limits in the C API.
- **EnTT and flecs internals** (sparse sets, header-only, C core, relationships) are from general knowledge, not from pages fetched today [unverified].
- **Teardown's engine language** is not stated in the sources found. C++ is likely [unverified].
- **The Hytale and The Forge link:** that The Forge's "Hypixel Game Engine" is the C++ engine Hytale dropped is an inference [unverified].
- **zstd and WAMR repository moves.** GitHub's API reported "Moved Permanently" for `facebook/zstd` and `bytecodealliance/wasm-micro-runtime`. The data above comes from following the redirect, and the new canonical locations were not recorded.
- **SDL 3.6.0** is expected about January 2027, per the beta notes. Recheck its GPU changes before committing.
- **C# on consoles** and **C# binding quality** for SDL3 GPU, Jolt, RmlUi and Luau are covered in [08](08-csharp-engineless-stack.md), not here.
- **Agent reliability in C++ versus C#** is a judgement with no benchmark behind it [opinion]. See [11-ai-assisted-development.md](11-ai-assisted-development.md).

## See also

- [README.md](README.md): index and tag conventions
- [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md): off-grid voxel representations and lighting
- [02-platform-and-backend.md](02-platform-and-backend.md): engines, server architecture, storage and modding options
- [03-tooling-inspiration.md](03-tooling-inspiration.md): Create, Litematica and other building tools
- [04-scope-and-skeleton.md](04-scope-and-skeleton.md): scope lessons, skeleton architecture, milestones
- [05-runtime-memory-and-lod.md](05-runtime-memory-and-lod.md): runtime memory, chunk streaming and far LOD
- [06-world-storage.md](06-world-storage.md): on-disk world size and persistence
- [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md): coordinates, determinism, performance budgets
- [08-csharp-engineless-stack.md](08-csharp-engineless-stack.md): the C# alternative to this doc
- [10-graphics-api-choice.md](10-graphics-api-choice.md): Vulkan, SDL GPU and other graphics API options
- [11-ai-assisted-development.md](11-ai-assisted-development.md): working with AI coding agents

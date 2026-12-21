# Graphics API choice

*Researched 2026-12-21. Confidence tags: see [README](README.md#conventions).*

This doc covers which graphics API or abstraction Tessera's custom engine should target, given an intermediate graphics developer and AI agents writing much of the code. It compares OpenGL 4.6, Vulkan 1.3/1.4, the SDL3 GPU API, native WebGPU and higher-level abstractions (bgfx, Diligent, NVRHI) against what a voxel renderer needs, then covers shader languages and C#/C++ bindings.

## Key takeaways for Tessera

- **Start on the SDL3 GPU API, behind a thin Tessera renderer interface, and plan a raw Vulkan 1.3 backend as the "power" path** [opinion]. This matches the C++ stack doc ([09](09-cpp-engineless-stack.md)). SDL GPU covers the first year of a voxel renderer: persistent buffers, indirect multi-draw, compute, storage buffers, 3D textures and texture arrays. It also handles barriers for you, and barriers are the bug class agents get wrong most often.
- **SDL GPU's real limits for voxels:** the draw count of an indirect multi-draw is set by the CPU (there is no GPU count buffer). There is also no bindless, no mesh shaders, no ray tracing and no queue selection (so no async compute) ([SDL_gpu.h](https://github.com/libsdl-org/SDL/blob/main/include/SDL3/SDL_gpu.h)). Timestamp queries arrive only in SDL 3.6, which is in beta (preview 3.5.2, 2026-12-19) ([release](https://github.com/libsdl-org/SDL/releases/tag/preview-3.5.2)).
- **The CPU-built multi-draw model is proven at Minecraft scale.** Sodium 0.9.4 (2026-12-08) builds one draw per region from CPU-side command lists. It has three backends: OpenGL multidraw, `VK_EXT_multi_draw` and Vulkan indirect ([DrawBackend.java](https://github.com/CaffeineMC/sodium/blob/dev/common/src/main/java/net/caffeinemc/mods/sodium/client/gpu/device/backend/DrawBackend.java)). GPU-written draw counts and mesh shaders matter for extreme view distances (Voxy, Nvidium), not for a first renderer [opinion].
- **Do not build on OpenGL.** It has every feature needed on Windows and Linux, but it is deprecated on macOS ([Apple](https://developer.apple.com/library/archive/documentation/GraphicsImaging/Conceptual/OpenGL-MacProgGuide/opengl_intro/opengl_intro.html)) and has no validation layer. Minecraft Java made Vulkan its default graphics API in 26.4 Snapshot 1 (2026-09-22) ([minecraft.net](https://www.minecraft.net/en-us/article/minecraft-26-4-snapshot-1)).
- **When Tessera outgrows SDL GPU, go to Vulkan 1.3, not to another abstraction** [opinion]. Draw-indirect-count, descriptor indexing and buffer device address are core in Vulkan 1.2. Dynamic rendering and synchronization2 are core in 1.3. Steam Deck's RADV driver supports Vulkan 1.4 ([Mesa features](https://gitlab.freedesktop.org/mesa/mesa/-/blob/main/docs/features.txt)). macOS can follow through MoltenVK, as Minecraft does ([26.2 Snapshot 1](https://www.minecraft.net/en-us/article/minecraft-26-2-snapshot-1)).
- **Write shaders in Slang and compile them offline** [opinion]. Slang v2026.24.2 (2026-12-18) is Khronos-hosted and ships in the Vulkan SDK. It is the main shading language of Khronos's 2026 Vulkan tutorial ([tutorial](https://docs.vulkan.org/tutorial/latest/00_Introduction.html)). One source can produce SPIR-V for Vulkan now and MSL, DXIL or WGSL for other SDL GPU backends later. GLSL through glslang is the fallback.
- **Both languages are covered.** C# has active SDL3 bindings (ppy.SDL3-CS, 2026-12-17) and Vulkan bindings (Vortice.Vulkan 3.4.0, 2026-11-24). C++ uses SDL3 directly and has volk, vk-bootstrap and VMA for Vulkan. Avoid Veldrid (last release 2023-02-03). Prefer Vortice over Silk.NET for Vulkan until Silk.NET 3.0 ships [opinion].
- **SDL upstream does not accept AI-written contributions** ([AGENTS.md](https://github.com/libsdl-org/SDL/blob/main/AGENTS.md)). Agents can use SDL freely, but bug reports and patches sent upstream must be written by the developer.

## What a voxel renderer needs from the GPU

The "when" column is a judgement about Tessera's milestones [opinion].

| Need | Why Tessera needs it | When |
|---|---|---|
| Large persistent vertex/index buffers (an arena) | Thousands of chunk meshes sub-allocated from a few big buffers, so draws can be batched (see [05](05-runtime-memory-and-lod.md)) | First renderer |
| Multi-draw (CPU-built command list) | One submit per region or per buffer, as Sodium does | First renderer |
| Multi-draw indirect with a GPU-written count | Compute culling writes only visible draws and their count, so the CPU never walks every section | Far view distance, LOD |
| Compute shaders | Culling (frustum, Hi-Z), LOD building, maybe GPU meshing | Early |
| Storage buffers and vertex pulling | Packed face data (a few bytes per face) read in the vertex shader. Per-grid transforms for off-grid structures | First renderer |
| 3D textures / sparse bricks | Ray-marched micro-voxel detail, Teardown-style (see [01](01-off-grid-voxel-tech.md)) | Optional, later |
| Texture arrays or bindless | Block materials. Arrays are enough for uniform-size block textures; bindless helps with many mixed-size modded textures | Arrays first |
| Async compute | Overlap meshing or culling with rendering | Optimisation |
| Timestamp queries | GPU profiling per pass, needed for performance budgets ([07](07-precision-determinism-budgets.md)) | First renderer |
| Mesh shaders | GPU-driven culling and LOD per meshlet (Nvidium, Meshelium) | Optional |
| Hardware ray tracing or ray queries | Lighting across rotated grids (see [01](01-off-grid-voxel-tech.md)) | Optional, late |

## How existing voxel renderers use the GPU

| Project | API | Technique | Source |
|---|---|---|---|
| Sodium 0.9.4 (Minecraft mod) | OpenGL or Minecraft's Vulkan backend | One draw per region. The CPU fills the command list per section. On Vulkan it picks `VK_EXT_multi_draw` if the device supports it, else indirect draws | [DrawBackend.java](https://github.com/CaffeineMC/sodium/blob/dev/common/src/main/java/net/caffeinemc/mods/sodium/client/gpu/device/backend/DrawBackend.java), [DefaultChunkRenderer.java](https://github.com/CaffeineMC/sodium/blob/dev/common/src/main/java/net/caffeinemc/mods/sodium/client/render/chunk/DefaultChunkRenderer.java), [releases](https://github.com/CaffeineMC/sodium/releases) |
| Minecraft Java 26.x | Vulkan, with OpenGL fallback | Vulkan entered snapshot testing in 26.2 Snapshot 1 (2026-04-07) with "Vulkan 1.2 with dynamic rendering and push descriptors" as the requirement and MoltenVK on macOS. It became the default in 26.4 Snapshot 1 (2026-09-22) | [26.2 S1](https://www.minecraft.net/en-us/article/minecraft-26-2-snapshot-1), [26.4 S1](https://www.minecraft.net/en-us/article/minecraft-26-4-snapshot-1) |
| Nvidium | OpenGL with NVIDIA-only mesh shader extensions | "A near fully gpu driven rendering pipeline". Needs Turing (GTX 16xx) or newer. Builds still appear on Modrinth (0.4.4-beta8, 2026-11-22), but the public GitHub repo's last commit is 2024-08-20 | [Modrinth](https://modrinth.com/mod/nvidium), [GitHub](https://github.com/MCRcortex/nvidium) |
| Meshelium | Minecraft's Vulkan backend, `VK_EXT_mesh_shader` | Cross-vendor mesh shaders. Covered in [05](05-runtime-memory-and-lod.md) | [Modrinth](https://modrinth.com/mod/meshelium) |
| Voxy | OpenGL 4.6 | LOD renderer for extreme distances. Mac users are told to add a mod (GLA) for the OpenGL support it needs | [Modrinth](https://modrinth.com/mod/voxy) |
| Distant Horizons | "OpenGL or Vulkan" | LOD system | [Modrinth FAQ](https://modrinth.com/mod/distanthorizons) |
| Teardown | OpenGL 3.3 | Rasterises each object's bounding box and ray-marches voxels in the fragment shader [community] | [01](01-off-grid-voxel-tech.md) |
| Gustafsson's new engine | Vulkan | Hardware ray-traced path tracer over sparse 8³ chunks | [01](01-off-grid-voxel-tech.md) |
| Cubyz | OpenGL 4.3 | No macOS build because of the GL version | [02](02-platform-and-backend.md) |
| Vintage Story | OpenGL | The wiki's troubleshooting guide has an "OpenGL crash" section [community] | [wiki](https://wiki.vintagestory.at/Troubleshooting_Guide) |
| Veloren | wgpu | Rust, see [02](02-platform-and-backend.md) | [02](02-platform-and-backend.md) |

**Pattern** [opinion]. Shipped block games still run on CPU-built multi-draw over big buffers. GPU-driven pipelines (count buffers, mesh shaders) show up in mods that push view distance far beyond vanilla. The whole Minecraft ecosystem is moving off OpenGL toward Vulkan.

## Options compared

### Feature support

"Native ext." means the feature exists only as a native extension, outside the WebGPU standard.

| Need | OpenGL 4.6 | Vulkan 1.3 / 1.4 | SDL3 GPU (3.4, 3.6 beta) | WebGPU native (wgpu-native, Dawn) | bgfx | Diligent | NVRHI |
|---|---|---|---|---|---|---|---|
| Multi-draw indirect | Core since 4.3 | Core | Yes, but the draw count is a CPU argument | Native ext. (both) | `DRAW_INDIRECT` cap | Yes [unverified] | Yes [unverified] |
| GPU-written draw count | Core in 4.6 (`ARB_indirect_parameters`) | Core in 1.2 | No | Native ext.: wgpu `MULTI_DRAW_INDIRECT_COUNT`; Dawn "multi draw indirect" with a draw count buffer | `DRAW_INDIRECT_COUNT` cap | [unverified] | [unverified] |
| Compute | Core since 4.3 | Core | Yes, plus indirect dispatch | Yes | `COMPUTE` cap | Yes | Yes |
| Storage buffers in vertex shaders | Yes | Yes | Read in 3.4. Writes from vertex and fragment shaders in 3.6 | Yes (write limits apply) [unverified] | `IMAGE_RW` cap [unverified detail] | Yes | Yes |
| 3D textures and 2D arrays | Yes | Yes | Yes | Yes (default limits: 256 array layers, 2048³ 3D) | Yes | Yes | Yes |
| Bindless | `ARB_bindless_texture`: Mesa has it only on nvc0, radeonsi and zink, not Intel's iris | Descriptor indexing (1.2). Also descriptor buffers and the newer ratified `VK_EXT_descriptor_heap` | No | wgpu native binding arrays. Dawn experimental "resource table" | No cap listed | Yes | Yes [unverified detail] |
| Mesh shaders | NV extensions. Mesa has `GL_EXT_mesh_shader` on radeonsi (gfx10.3+) and zink | `VK_EXT_mesh_shader` (RADV, ANV gfx12.5+, NVK) | No | wgpu `EXPERIMENTAL_MESH_SHADER` | No cap listed | Yes | Yes ("Meshlet" pipelines) |
| Async compute / multiple queues | No queue API [unverified] | Yes | No queue selection in the header | One queue per device in the spec | [unverified] | Yes | Yes |
| Timestamp queries | `ARB_timer_query` [unverified] | Yes | 3.6 only, at pass start and end | Feature-gated. wgpu native adds timestamps inside passes and encoders | [unverified] | [unverified] | [unverified] |
| Hardware ray tracing | No | Yes | No | wgpu experimental ray query and pipelines | No cap listed | Yes | Yes |

Sources: Mesa feature matrix ([features.txt](https://gitlab.freedesktop.org/mesa/mesa/-/blob/main/docs/features.txt)), [SDL_gpu.h](https://github.com/libsdl-org/SDL/blob/main/include/SDL3/SDL_gpu.h), [SDL 3.6 GPU notes](https://github.com/libsdl-org/SDL/blob/main/docs/README-GPU-3.6.md), [wgpu features.rs](https://github.com/gfx-rs/wgpu/blob/trunk/wgpu-types/src/features.rs), [wgpu-native wgpu.h](https://github.com/gfx-rs/wgpu-native/blob/trunk/ffi/wgpu.h), [dawn.json](https://github.com/google/dawn/blob/main/src/dawn/dawn.json), [WebGPU spec](https://www.w3.org/TR/webgpu/), [bgfx defines.h](https://github.com/bkaradzic/bgfx/blob/master/include/bgfx/defines.h), [Diligent README](https://github.com/DiligentGraphics/DiligentEngine), [NVRHI README](https://github.com/NVIDIA-RTX/NVRHI), [VK_EXT_descriptor_heap](https://registry.khronos.org/vulkan/specs/latest/man/html/VK_EXT_descriptor_heap.html).

### Practicalities

Learning-curve ratings are judgements [opinion].

| Option | Latest version (date) | Status | Learning curve | Debugging | Windows / Linux / Deck / macOS |
|---|---|---|---|---|---|
| OpenGL 4.6 | Spec frozen. C++ loader glad v2.0.8 (2024-09-29) | Legacy API | Low to start, high to make fast | `KHR_debug` (core 4.3). RenderDoc supports core profile 3.2–4.6 but "most vendor extensions will not be supported" ([RenderDoc](https://renderdoc.org/docs/behind_scenes/opengl_support.html)) | Yes / yes (Mesa GL 4.6) / yes / deprecated since macOS 10.14 |
| Vulkan 1.3 / 1.4 | SDK 1.4.370.0 ([LunarG](https://vulkan.lunarg.com/sdk/latest.json)). Spec 1.4.372 (2026-12-18) ([Vulkan-Docs](https://github.com/KhronosGroup/Vulkan-Docs/releases)) | Active | High, but 1.3-era features remove most boilerplate | Validation layers with core checks, synchronization validation and GPU-assisted validation ([repo](https://github.com/KhronosGroup/Vulkan-ValidationLayers)). RenderDoc supports Vulkan 1.4 ([RenderDoc](https://renderdoc.org/docs/behind_scenes/vulkan_support.html)) | Yes / yes / yes (RADV 1.4) / MoltenVK or KosmicKrisp |
| SDL3 GPU | SDL 3.4.22 (2026-12-01). 3.6 beta 3.5.2 (2026-12-19), 3.6.0 "next month" ([releases](https://github.com/libsdl-org/SDL/releases)) | Active, monthly releases | Low to medium. One header, automatic barriers | `debug_mode` turns on backend validation. RenderDoc on Windows/Linux, Xcode on Metal (header docs) | Vulkan or D3D12 / Vulkan / Vulkan / native Metal |
| wgpu-native | v29.0.1.1 (2026-06-23), behind wgpu v31.0.1 (2026-12-05) ([releases](https://github.com/gfx-rs/wgpu-native/releases), [wgpu](https://github.com/gfx-rs/wgpu/releases)) | Active, lags upstream by about two majors | Medium | WebGPU validates every call. RenderDoc on the Vulkan or D3D12 backend [unverified] | Yes / yes / yes / Metal |
| Dawn | Daily tags, latest v20261218.113410 (2026-12-19) ([repo](https://github.com/google/dawn)) | Active (Chrome's implementation) | Medium. Large build | Same as above | Yes / yes / yes / Metal |
| bgfx | No tagged releases. Commits up to 2026-12-18 ([repo](https://github.com/bkaradzic/bgfx)) | Active | Medium. Own shader dialect and `shaderc` tool [unverified detail] | Underlying API tools | D3D11/12, GL 4.3+, Vulkan / same / same / Metal |
| Diligent | Tag API256021 (2026-11-15). Commits to 2026-12-17 ([releases](https://github.com/DiligentGraphics/DiligentEngine/releases)) | Active | Medium-high. Large codebase | Own validation plus API tools | D3D11/12, GL, Vulkan, WebGPU / GL, Vulkan / Vulkan / Vulkan via MoltenVK. The native Metal backend needs a commercial licence |
| NVRHI | No releases. Last commit November 2026 ([repo](https://github.com/NVIDIA-RTX/NVRHI)) | Active | Medium-high | Own validation layer, plus API tools | D3D12, Vulkan 1.3 / Vulkan / Vulkan [unverified] / no |

### OpenGL 4.6

- **Features are there on Windows and Linux.** Multi-draw indirect and compute have been core since 4.3, direct state access since 4.5, and indirect count since 4.6. On Linux, Mesa's radeonsi, iris, zink and llvmpipe all implement GL 4.6 ([Mesa features](https://gitlab.freedesktop.org/mesa/mesa/-/blob/main/docs/features.txt)).
- **Bindless is uneven.** In Mesa, `ARB_bindless_texture` exists only on nvc0, radeonsi and zink, not on Intel's iris ([Mesa features](https://gitlab.freedesktop.org/mesa/mesa/-/blob/main/docs/features.txt)).
- **macOS is a dead end.** Apple: "OpenGL was deprecated in macOS 10.14. To create high-performance code on GPUs, use the Metal framework instead" ([Apple](https://developer.apple.com/library/archive/documentation/GraphicsImaging/Conceptual/OpenGL-MacProgGuide/opengl_intro/opengl_intro.html)). macOS stops at OpenGL 4.1 [unverified], so Voxy (GL 4.6) asks Mac users to install an extra mod ([Voxy](https://modrinth.com/mod/voxy)).
- **Windows driver quality** varies by vendor. AMD's and Intel's Windows GL drivers have a weaker reputation than their Vulkan and D3D drivers [unverified].
- **Agent fit** [opinion]. There is a lot of OpenGL training data, but much of it is legacy fixed-function or GL 2–3 code. Without a validation layer, agent mistakes show up as black screens rather than errors.
- **Verdict** [opinion]: the fastest way to a first triangle, but a bad foundation for a game that ships in 2027 or later.

### Vulkan 1.3 / 1.4

- **Everything Tessera could want is core or widely available.**
  - Core in 1.2: draw-indirect-count, descriptor indexing, buffer device address, timeline semaphores.
  - Core in 1.3: dynamic rendering, synchronization2.
  - Core in 1.4: push descriptors, maintenance5, dynamic rendering local read.
  - Optional: `VK_EXT_mesh_shader`, ray query, device-generated commands.
  - Source for all of the above: [Mesa features](https://gitlab.freedesktop.org/mesa/mesa/-/blob/main/docs/features.txt).
- **Descriptor model is still moving.** `VK_EXT_descriptor_heap` is ratified. It was "developed based on issues discovered with VK_EXT_descriptor_buffer" ([registry](https://registry.khronos.org/vulkan/specs/latest/man/html/VK_EXT_descriptor_heap.html)), and Mesa implements it on anv, lvp, radv and venus. NVIDIA driver support was not checked [unverified]. Plain descriptor indexing is the safe bindless baseline [opinion].
- **Steam Deck.** The Deck has 8 RDNA 2 compute units ([steamdeck.com](https://www.steamdeck.com/en/tech)). RADV implements Vulkan 1.4 on gfx8+, mesh shaders, and ray query on gfx10.3+ ([Mesa features](https://gitlab.freedesktop.org/mesa/mesa/-/blob/main/docs/features.txt)). That RDNA 2 corresponds to gfx10.3 is [unverified].
- **Older hardware.** Mesa's Vulkan 1.3 list does not include hasvk, the driver for older Intel (Gen7/8) GPUs ([Mesa features](https://gitlab.freedesktop.org/mesa/mesa/-/blob/main/docs/features.txt)). Minecraft chose a "Vulkan 1.2 with dynamic rendering and push descriptors" minimum to reach more hardware ([26.2 S1](https://www.minecraft.net/en-us/article/minecraft-26-2-snapshot-1)).
- **macOS, option 1: MoltenVK v1.4.2** (2026-07-24) ([release](https://github.com/KhronosGroup/MoltenVK/releases/tag/v1.4.2)).
  - It is "a layered implementation of Vulkan 1.4" (a near-complete subset).
  - Its extension list includes draw-indirect-count, descriptor indexing, buffer device address, dynamic rendering, synchronization2 and `VK_EXT_multi_draw` ([user guide](https://github.com/KhronosGroup/MoltenVK/blob/main/Docs/MoltenVK_Runtime_UserGuide.md)).
  - 1.4.2 added `gl_DrawID` support on macOS, which multi-draw shaders use for per-draw data.
  - No mesh shader or ray tracing extension appears in its list.
  - Minecraft uses MoltenVK on macOS.
- **macOS, option 2: KosmicKrisp**, LunarG's Mesa driver.
  - Mesa describes it as "a Vulkan conformant implementation for macOS on Apple Silicon hardware", built on Metal 4 and requiring macOS 26 ([Mesa docs](https://gitlab.freedesktop.org/mesa/mesa/-/blob/main/docs/drivers/kosmickrisp.rst)).
  - LunarG said in October 2025 that it passed the Vulkan 1.3 conformance tests and would ship in the macOS SDK. No date was given ([LunarG](https://www.lunarg.com/lunarg-at-xdc-2025-kosmickrisp-overview/)).
- **The learning curve is much lower than in 2016-era tutorials.**
  - "How to Vulkan in 2026" (updated 2026-12-18) uses a 1.3 baseline with dynamic rendering, buffer device address, descriptor indexing, synchronization2, VMA and Slang ([howtovulkan.com](https://www.howtovulkan.com/)).
  - Khronos's own tutorial teaches "Vulkan 1.4 as a baseline", dynamic rendering, timeline semaphores and "Slang as the primary shading language" ([Khronos tutorial](https://docs.vulkan.org/tutorial/latest/00_Introduction.html)).
  - vkguide uses Vulkan 1.3 and C++20 ([vkguide](https://vkguide.dev/)).
- **Risk** [opinion]: barrier and synchronization bugs. They pass on one driver and corrupt frames on another, and they are exactly what agent-written code gets subtly wrong (see [11](11-ai-assisted-development.md)). Synchronization validation catches many of them, but not all.

### SDL3 GPU API

- **What it is.** A thin, portable layer over Vulkan, D3D12 and Metal, plus WebGPU in 3.6 ([SDL_gpu.h](https://github.com/libsdl-org/SDL/blob/main/include/SDL3/SDL_gpu.h)). Its stated aim: the app "won't have to branch itself by querying feature support. If you need cutting-edge features with limited hardware support, this API is probably not for you."
- **Hardware floor is low.**
  - Vulkan: 1.0 plus a few features.
  - D3D12: feature level 11_0 with Resource Binding Tier 2.
  - Metal: Apple Silicon or Intel Mac2-family GPUs.
- **What it has for voxels.**
  - Indirect draw and indexed indirect draw with a `draw_count` argument.
  - Indirect compute dispatch, storage buffers, 3D textures and 2D array textures.
  - Up to three frames in flight.
  - Since 3.4.14, buffers and textures can have several read usages ([releases](https://github.com/libsdl-org/SDL/releases)).
- **What 3.6 adds** ([3.6 notes](https://github.com/libsdl-org/SDL/blob/main/docs/README-GPU-3.6.md), [preview 3.5.2](https://github.com/libsdl-org/SDL/releases/tag/preview-3.5.2)):
  - Occlusion queries, which the notes call "a legacy feature" ("you probably want to use a different technique (like Hi-Z culling)").
  - Timestamp queries at pass start and end only, because tile-based GPUs cannot take them mid-pass.
  - Storage writes from vertex and fragment shaders.
  - Buffer-to-texture copies and a 10-bit packed vertex format.
- **What it lacks** ([SDL_gpu.h](https://github.com/libsdl-org/SDL/blob/main/include/SDL3/SDL_gpu.h)):
  - No count buffer for indirect draws.
  - No bindless or binding arrays. Resources go in fixed sets and slots in a strict order.
  - No queue selection, so no async compute.
  - No mesh shaders or ray tracing. The FAQ says these are "not in the 'never' category" but "definitely not 'near future' items".
- **A per-draw data gotcha.** `first_instance` and `first_vertex` "are NOT compatible with built-in vertex/instance ID variables in shaders", so portable code must pass 0 if the shader reads them ([SDL_gpu.h](https://github.com/libsdl-org/SDL/blob/main/include/SDL3/SDL_gpu.h)). For multi-draw, put each draw's section or grid ID in an instance-rate vertex attribute selected by `first_instance`, rather than reading the instance ID in the shader [opinion, untested].
- **Workaround for the missing count buffer** [opinion]. Either cull on the CPU and upload the command list, as Sodium does, or let a compute pass write `num_instances = 0` for culled entries in a fixed-size command buffer. The GPU still walks the zeroed commands, which is fine up to tens of thousands of sections [unverified, needs a benchmark].
- **Shaders.** Each backend needs its own format (SPIR-V, DXIL/DXBC, MSL, WGSL in 3.6).
  - SDL_shadercross "takes SPIRV or HLSL as the source and outputs DXBC, DXIL, SPIRV, MSL, or HLSL". It has no tagged releases and last had a commit on 2026-12-18 ([repo](https://github.com/libsdl-org/SDL_shadercross)).
  - Slang can emit SPIR-V, DXIL, MSL and WGSL directly (see [Shader language](#shader-language)).
  - During development, force the Vulkan driver on Windows and Linux (`SDL_PROP_GPU_DEVICE_CREATE_NAME_STRING`), so only one backend needs debugging with validation layers and RenderDoc [opinion].
- **Who uses it.**
  - FNA3D, the graphics library behind FNA, has an SDL_GPU implementation alongside OpenGL and Direct3D ([FNA3D](https://github.com/FNA-XNA/FNA3D)). FNA releases monthly (26.12 on 2026-12-01) ([releases](https://github.com/FNA-XNA/FNA/releases)).
  - MoonWorks is a C# framework that creates an SDL GPU device through FNA's SDL3# bindings. Its last commit was 2026-11-20 ([repo](https://github.com/MoonsideGames/MoonWorks)).
- **Upstream AI policy.** SDL's and SDL_shadercross's AGENTS.md say generative AI "should not be used in any way when contributing" ([SDL](https://github.com/libsdl-org/SDL/blob/main/AGENTS.md)). FNA's SDL3# bindings added the same rule on 2026-07-07 ([commit](https://github.com/flibitijibibo/SDL3-CS/commit/c42d07ed852beb522b0e3195ad0cc7884579ab0a)).

### WebGPU native (wgpu-native, Dawn)

- **The standard is conservative.**
  - The spec is a W3C Candidate Recommendation Draft dated 16 November 2026, with one queue per device ([spec](https://www.w3.org/TR/webgpu/)).
  - Default limits: 16 sampled textures per shader stage, 4 bind groups, 256 texture array layers, 256 MiB buffers and 128 MiB storage-buffer bindings.
  - Native adapters can usually request more [unverified].
- **Native extensions fill the voxel gaps, but each library spells them differently.**
  - wgpu-native exposes `MultiDrawIndirectCount` (Vulkan 1.2+ or DX12), texture and buffer binding arrays, and timestamps inside encoders ([wgpu.h](https://github.com/gfx-rs/wgpu-native/blob/trunk/ffi/wgpu.h)).
  - Dawn has a "multi draw indirect" feature with an optional draw count buffer, an experimental sampling "resource table", and timestamps inside passes ([dawn.json](https://github.com/google/dawn/blob/main/src/dawn/dawn.json)).
- **Pros** [opinion]. Validation is always on, which suits agent-written code. One API covers Vulkan, D3D12 and Metal, and a browser build stays possible.
- **Cons** [opinion].
  - WGSL is the native shader language.
  - wgpu-native trails wgpu (v29 against v31).
  - Once Tessera depends on native extensions, the web advantage is gone.
- **SDL 3.6** already adds a WebGPU backend for browsers, so a web viewer (for example a schematic viewer) is reachable from SDL GPU too.

### Higher-level abstractions

- **bgfx.**
  - Backends: Direct3D 11 and 12, Metal, OpenGL 4.3+, OpenGL ES 3.0+, Vulkan, WebGPU and console APIs ([bgfx.h](https://github.com/bkaradzic/bgfx/blob/master/include/bgfx/bgfx.h)).
  - It has capability flags for compute, draw indirect and draw-indirect-count, but none for bindless, mesh shaders or ray tracing ([defines.h](https://github.com/bkaradzic/bgfx/blob/master/include/bgfx/defines.h)).
  - C# bindings ship in the repo (`bindings/cs`).
  - Fit [opinion]: proven and portable, but it adds a shader dialect and a view/submit model on top of what SDL GPU gives.
- **Diligent Engine.**
  - Apache 2.0. Supports D3D11/12, OpenGL/GLES, Vulkan, Metal (commercial licence) and WebGPU via Dawn.
  - Offers "async compute and multiple command queues", ray tracing, mesh shaders and bindless resources.
  - Has C, C++ and C# APIs ([README](https://github.com/DiligentGraphics/DiligentEngine)). The .NET package DiligentGraphics.DiligentEngine.Core is at 2.5.6-api21 (2026-11-16) ([NuGet](https://www.nuget.org/packages/DiligentGraphics.DiligentEngine.Core)).
  - Fit [opinion]: the strongest "everything without raw Vulkan" option for a C# project, at the cost of a large dependency.
- **NVRHI.**
  - "A common abstraction layer over Direct3D 12 and Vulkan 1.3" on Windows and Linux.
  - Offers optional automatic barriers, multi-queue, and ray tracing and meshlet pipelines. Used by RBDoom3-BFG and NVIDIA's SDKs ([README](https://github.com/NVIDIA-RTX/NVRHI)).
  - C++ only, no macOS.
  - Fit [opinion]: a good middle step if Tessera is C++ and wants Vulkan features without writing barrier code.

## Shader language

| Language | Compiler (latest) | Targets | Notes |
|---|---|---|---|
| GLSL | glslang 16.7.0 (2026-12-02) ([releases](https://github.com/KhronosGroup/glslang/releases)) | SPIR-V. Other targets through SPIRV-Cross (tag vulkan-sdk-1.4.370.0, 2026-12-02) ([repo](https://github.com/KhronosGroup/SPIRV-Cross)) | Most training data. Vulkan-native. No modules or generics |
| HLSL | DXC v1.10.2611 (2026-12-02) ([releases](https://github.com/microsoft/DirectXShaderCompiler/releases)) | DXIL and SPIR-V. MSL through SPIRV-Cross or SDL_shadercross | SDL_shadercross takes HLSL as input. Large training corpus from D3D work [opinion] |
| Slang | v2026.24.2 (2026-12-18) ([releases](https://github.com/shader-slang/slang/releases)) | SPIR-V, DXIL, MSL, WGSL, GLSL, HLSL, CUDA, CPU ([targets](https://github.com/shader-slang/slang/blob/master/docs/user-guide/09-targets.md)) | Khronos-hosted since 2024-11-21 ([press release](https://www.khronos.org/news/press/khronos-group-launches-slang-initiative-hosting-open-source-compiler-contributed-by-nvidia)). In the Vulkan SDK since 1.3.296.0. HLSL-like syntax with modules, generics and interfaces, plus a GLSL compatibility module. Language server for VS Code and Visual Studio. Debuggable in RenderDoc ([README](https://github.com/shader-slang/slang)) |
| WGSL | Naga (in wgpu) or Tint (in Dawn) | WebGPU | Only worth it on a WebGPU-first stack [opinion] |

- **Recommendation: Slang, compiled offline during the build** [opinion].
  - Why:
    - Modules and generics help with block-material variants and mod shaders.
    - One source covers SPIR-V now and the other SDL GPU backends later.
    - Both 2026 Vulkan tutorials use it.
    - Release packages include "agent skills" for AI assistants ([README](https://github.com/shader-slang/slang)).
  - Caveat: Slang's Metal support is documented as "a work in progress" ([targets](https://github.com/shader-slang/slang/blob/master/docs/user-guide/09-targets.md)), so test MSL output early if macOS matters.
- **Fallback: GLSL with glslang** if Slang tooling gets in the way.
- **Compile in the build** so shader errors arrive as build errors, which agents can read and fix (see [11](11-ai-assisted-development.md)).
- **From C#**, call `slangc` as a build step. The Slang.Sdk NuGet package is at 0.5.1 (2025-08-09) and looks immature [opinion].

## Bindings for C# and C++

Versions are from NuGet's registration API and GitHub release feeds, checked 2026-12-21.

| Option | C# | C++ |
|---|---|---|
| SDL3 (platform and GPU) | ppy.SDL3-CS 2026.1217.0 (2026-12-17), from the osu! team ([repo](https://github.com/ppy/SDL3-CS)). SDL3-CS 3.4.20 (2026-11-06) ([NuGet](https://www.nuget.org/packages/SDL3-CS)). FNA's SDL3# (zlib, no NuGet, last commit 2026-07-07). MoonWorks wraps SDL GPU in a C# framework | Native C API |
| Vulkan | Vortice.Vulkan 3.4.0 and Vortice.VulkanMemoryAllocator 1.9.0 (both 2026-11-24) ([NuGet](https://www.nuget.org/packages/Vortice.Vulkan)). Its GitHub release page stops at 2021, but NuGet is current. Silk.NET.Vulkan 2.23.0 (2026-01-23), with 3.0 still in development ([develop/3.0](https://github.com/dotnet/Silk.NET/tree/develop/3.0), commits to 2026-12-20). Evergine.Bindings.Vulkan 2026.12.13.31 (2026-12-13) | Vulkan-Hpp v1.4.371 (2026-12-14). volk (tag vulkan-sdk-1.4.370.0, 2026-12-04). vk-bootstrap v1.4.371 (2026-12-15). VMA v3.5.0 (2026-10-26). See [09](09-cpp-engineless-stack.md) |
| OpenGL | OpenTK 4.9.4 stable (2025-03-17) and 5.0.0-pre.16 (2026-05-17) ([releases](https://github.com/opentk/opentk/releases)). Silk.NET.OpenGL 2.23.0 | glad v2.0.8 (2024-09-29). It is a loader generator, so release age matters little [opinion] |
| WebGPU | Evergine.Bindings.WebGPU 2026.12.13.30. WebGpuSharp 0.5.8 (2026-10-16). Silk.NET.WebGPU 2.23.0 | wgpu-native C header. Dawn's C and C++ headers [unverified detail] |
| bgfx | In-repo `bindings/cs` | Native |
| Diligent | DiligentGraphics.DiligentEngine.Core 2.5.6-api21 | Native |
| NVRHI | None found | Native |
| Avoid | Veldrid: last release 4.9.0 (2023-02-03) ([NuGet](https://www.nuget.org/packages/Veldrid)) | – |

## Debugging and profiling

| Tool | Version (date) | Covers |
|---|---|---|
| RenderDoc | v1.47 (2026-10-31) ([releases](https://github.com/baldurk/renderdoc/releases)) | Vulkan 1.4, D3D12, OpenGL core 3.2–4.6. For Metal, SDL's docs point to Xcode's GPU frame capture |
| Vulkan validation layers | In SDK 1.4.370.0 | Core checks, synchronization validation, GPU-assisted validation ([repo](https://github.com/KhronosGroup/Vulkan-ValidationLayers)) |
| Tracy | 0.15.1 (2026-12-18) ([releases](https://github.com/wolfpld/tracy/releases)) | GPU zones for "OpenGL, Vulkan, Direct3D 11/12, Metal, OpenCL, CUDA, WebGPU". C# through a third-party binding ([README](https://github.com/wolfpld/tracy)) |

Under SDL GPU, Tracy's GPU zones need the underlying API handles, which SDL may not expose [unverified]. SDL 3.6 per-pass timestamps are the built-in alternative [opinion].

## Recommendation

All judgements in this section are [opinion].

**Decision: SDL3 GPU as the first backend, a Vulkan 1.3 backend as the planned upgrade, and Slang shaders throughout.** OpenGL is rejected. WebGPU, bgfx, Diligent and NVRHI stay as fallbacks.

Why this order fits a solo intermediate developer working with agents:

- SDL3 is already the platform layer ([09](09-cpp-engineless-stack.md)), so its GPU API adds no dependency.
- Its small API and automatic synchronisation keep agent-written renderer code reviewable. The human can debug it with RenderDoc.
- It gives native Metal on macOS for free.
- Its model (passes, pipelines, transfer buffers, indirect draws) is a subset of Vulkan's, so the Tessera renderer interface can be shaped to fit both.

### Staged path

1. **Stage 0: bring-up.**
   - SDL3 window and input, an SDL GPU device forced to the Vulkan driver, `debug_mode` on, and validation layers installed.
   - Slang compiled to SPIR-V in the build.
   - Screenshot tests in CI (see [11](11-ai-assisted-development.md)).
2. **Stage 1: Sodium-class chunk renderer.**
   - One big vertex buffer arena per region with packed faces (see [05](05-runtime-memory-and-lod.md)).
   - CPU frustum and visibility culling that builds an indirect command list. One indexed indirect multi-draw per region and pass.
   - Block textures in a 2D array texture.
   - Per-grid transforms in a storage buffer, indexed through an instance-rate ID attribute. The world is grid #0 and off-grid structures are more grids.
   - Timestamps once SDL 3.6 ships.
3. **Stage 2: GPU culling within SDL GPU.**
   - Compute frustum and Hi-Z culling that zeroes `num_instances` in a fixed-size command buffer.
   - Far LOD as in [05](05-runtime-memory-and-lod.md).
   - Measure the cost of walking zeroed commands at target view distances.
4. **Stage 3: Vulkan 1.3 backend, only when an exit criterion is hit.** Implement the same renderer interface with Vulkan.
   - Libraries: volk, vk-bootstrap and VMA in C++, or Vortice.Vulkan and Vortice.VulkanMemoryAllocator in C#.
   - Features: `vkCmdDrawIndexedIndirectCount`, descriptor indexing for materials, buffer device address for vertex pulling.
   - Capability-gated extras: `VK_EXT_mesh_shader`, ray query.
   - Keep SDL GPU as the macOS and low-end fallback, or try MoltenVK (Minecraft's choice) or KosmicKrisp on macOS 26.
5. **Exit criteria for Stage 3:**
   - Zeroed-command culling costs more than about 1 ms of GPU time at target view distance.
   - Materials or mods outgrow a texture array.
   - Lighting across rotated grids needs ray queries ([01](01-off-grid-voxel-tech.md)).
   - Profiling shows async compute would pay off.

**If raw Vulkan looks too costly at Stage 3:**

- C++: use NVRHI (Windows and Linux).
- C#: use Diligent (and accept MoltenVK on macOS).

Both give mesh shaders, bindless and multi-queue without hand-written barriers.

**Keep the interface narrow.** It should expose buffers, textures, samplers, pipelines, passes, indirect draws, dispatches and queries. It should never leak SDL or Vulkan types into game code. This lets agents work on game rendering without touching backend code, and lets backend work be tested on its own.

## Open questions and unverified claims

- **Search coverage.** The web-search quota ran out after three searches. Most facts here come from primary sources fetched directly: GitHub release feeds and raw headers, the NuGet API, Mesa's feature matrix, the Khronos registry, minecraft.net and Modrinth. Claims not checked that way are tagged.
- **SDL GPU indirect behaviour.** Does SDL turn multi-draw into a loop of single draws on backends or devices without native multi-draw (for example Vulkan without `multiDrawIndirect`, or Metal)? Measure before relying on it.
- **SDL 3.6.0** is "expected next month" (January 2027). Recheck the final GPU feature list, and look for any roadmap for an indirect count buffer.
- **Zeroed-command culling cost** at 20k–100k sections is a guess. Benchmark it in Stage 2.
- **Native API handles from SDL GPU** (for Tracy GPU zones or Vulkan interop) were not checked.
- **KosmicKrisp.** Mesa now says Metal 4 and macOS 26 are required, while LunarG's 2025 talk said macOS 13+ (Vulkan 1.2) and 15+ (Vulkan 1.3). Neither its SDK release date nor whether it performs better than MoltenVK for multi-draw-heavy rendering was found.
- **NVIDIA driver support for `VK_EXT_descriptor_heap`**, and the timestamp, indirect-count and queue details of bgfx, Diligent and NVRHI, were not verified.
- **Facts taken from memory, not fetched:**
  - macOS's OpenGL 4.1 ceiling.
  - OpenGL having no queue API.
  - `ARB_timer_query` for GL timestamps.
  - Windows OpenGL driver quality.
  - RDNA 2 corresponding to gfx10.3.
- **Vintage Story's renderer** is known only from its wiki [community]. Its exact OpenGL version and techniques were not found.
- **Nvidium's source.** Modrinth builds continue (2026-11), but the public repo has not changed since 2024-08. Where current development happens is unknown.
- **Silk.NET 3.0** has no release date. Recheck before choosing a C# Vulkan binding.

## See also

- [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md): off-grid voxel techniques, ray-marched renderers, lighting across rotated grids.
- [02-platform-and-backend.md](02-platform-and-backend.md): what shipped voxel games run on, target platforms, WSL2 notes.
- [03-tooling-inspiration.md](03-tooling-inspiration.md): Create, Litematica and building tools that drive rendering needs (ghost blocks, previews).
- [04-scope-and-skeleton.md](04-scope-and-skeleton.md): milestone ladder these render stages should map onto.
- [05-runtime-memory-and-lod.md](05-runtime-memory-and-lod.md): buffer arenas, meshing, far LOD, mesh shader mods.
- [06-world-storage.md](06-world-storage.md): on-disk world format.
- [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md): frame budgets and profiling.
- [08-csharp-engineless-stack.md](08-csharp-engineless-stack.md): the .NET side of the stack.
- [09-cpp-engineless-stack.md](09-cpp-engineless-stack.md): the C++ side, including Vulkan helper libraries and other GPU abstractions.
- [11-ai-assisted-development.md](11-ai-assisted-development.md): how agents should work with shaders and GPU code.
- [README.md](README.md): index and tag conventions.

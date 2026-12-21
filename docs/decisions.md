# Decisions log

Decisions about Tessera, newest last. Each entry gives the decision, why it was made, and what follows from it. Research behind them lives in [`research/`](research/README.md).

## 2026-12-21: Codename "Tessera"

- **Decision:** the project's working codename is Tessera. It is not expected to be the public title.
- **Why:** a tessera is a mosaic tile. Roman mosaics laid tiles either on a grid (*opus tessellatum*) or along curves (*opus vermiculatum*), which matches the idea of round shapes built from small cubes.

## 2026-12-21: Built by the developer plus AI agents, as a learning project

- **Decision:** one human developer and AI coding agents build Tessera. The developer wants to learn along the way and will write parts of the code themselves; agents speed up the rest.
- **Consequences:** code must stay readable and well documented, with each subsystem understandable on its own. Some work is deliberately left for the developer to write, with agents providing tests, scaffolding and review.

## 2026-12-21: No engine

- **Decision:** Tessera is built without an engine: no Unity, Unreal, Godot or Bevy. It is a custom engine assembled from libraries.
- **Why:** the developer prefers it. Learning is a goal, and the off-grid voxel core needs full control over storage, meshing and rendering anyway.
- **Consequences:** the engine recommendations in [research/02](research/02-platform-and-backend.md) are superseded. To avoid the engine-instead-of-game trap ([research/04](research/04-scope-and-skeleton.md)), we write the voxel core ourselves and use existing libraries for physics, audio, networking and UI.

## 2026-12-21: C# / .NET as the main language

- **Decision:** C# on .NET is the main language for the client, server and tools that ship with the game. Python is fine for side tooling (analysis, previews, scripts).
- **Why:**
  - The developer is most comfortable in C# and wants to write code themselves.
  - C# engines and games in this genre exist:
    - Space Engineers' VRage engine is C#.
    - Vintage Story is a custom C# engine.
    - Mount & Blade II: Bannerlord runs its gameplay and modding in C#, on top of TaleWorlds' C++ engine ([NexusMods developer wiki](https://nexus-mods.github.io/NexusMods.App/developers/games/0004-MountAndBlade2Bannerlord)).
  - Mods written in C# are proven to work (Vintage Story, Bannerlord).
- **Consequences:**
  - Hot paths (voxel storage, meshing, generation) are written data-oriented: structs, spans, pooled or native memory, and no per-voxel allocations.
  - If profiling ever demands it, a small native C++ core can be called from C#, the same split Bannerlord uses. We don't start there.
  - Rust and Bevy are out.

## 2026-12-21: SDL3 for the platform layer and its GPU API for rendering; Vulkan later if needed

- **Decision:**
  - SDL3 handles the window, input and audio.
  - Rendering uses SDL3's GPU API, run on its Vulkan backend with validation during development.
  - The renderer sits behind a small Tessera interface, so no SDL or Vulkan types leak into game code.
  - Shaders are written in Slang and compiled to SPIR-V at build time.
- **Why** ([research/10](research/10-graphics-api-choice.md)):
  - SDL3's GPU API reaches a first chunk on screen far sooner than raw Vulkan, and it covers what a first voxel renderer needs.
  - It teaches the same concepts as Vulkan: command buffers, pipelines, passes, upload buffers and compute.
  - It handles memory allocation and synchronization, which is the bug class agents get wrong most.
- **Consequences:**
  - A raw Vulkan 1.3 backend gets added only when a concrete limit is hit:
    - GPU-side draw counts are needed;
    - materials outgrow texture arrays;
    - ray queries are needed to light rotated grids;
    - async compute would pay off.
  - SDL's project refuses AI-written contributions, so any upstream SDL bug report or patch is written by the developer.

## 2026-12-21: VS Code, with the repo inside WSL

- **Decision:** the user writes and debugs code in VS Code. The repo lives on WSL's filesystem (`~/projects/tessera`), and VS Code edits it through its WSL connection.
- **Why:** agents running in WSL stay fast (directory walks on `/mnt/c` were 6-10x slower), and VS Code handles WSL-hosted repos well. The Windows client is built and run with `dotnet.exe` from WSL ([research/11](research/11-ai-assisted-development.md)).
- **To verify at setup:** stepping through the Windows client in VS Code's debugger.

## 2026-12-21: Project structure and toolchain

- **Toolchain:**
  - .NET SDK 11.0.101, pinned in `global.json` and installed to `~/.dotnet` by `scripts/setup.sh`.
  - ppy.SDL3-CS 2026.1217.0. It bundles an SDL 3.5.0 development build; edwardgushchin's SDL3-CS 3.4.x is the fallback if that causes trouble.
  - LunarG Vulkan SDK 1.4.370.0 in `.deps/` for `slangc` and the validation layers, so no sudo is needed.
  - xUnit v3 on Microsoft.Testing.Platform.
  - uv-managed Python for `tools/py`.
- **Layout:** `src/Tessera.{Common,Voxel,World,Meshing,Render,App}`, with dependencies pointing one way. Only Render and App touch SDL. Server and Client projects arrive with the integrated server. See AGENTS.md.
- **Shaders:** `shaders/**/*.slang` compiled by `src/Tessera.App/Shaders.targets`. `vertexMain` becomes `<name>.vert.spv` and `fragmentMain` becomes `<name>.frag.spv`. They go through `-emit-spirv-via-glsl` to SPIR-V 1.0, because SDL creates a Vulkan 1.0 device.
- **Determinism guard:** `BannedSymbols.txt` makes platform-dependent APIs build errors in Tessera.World. It only catches direct calls: System.Numerics helpers such as `Matrix4x4.CreateRotation*` call MathF internally and are not caught, so keep them out of World by review.
- **Gates:** `scripts/check.sh` builds, tests and compiles shaders. Tests tagged `[Trait("Task", …)]` are skipped while a developer task is open; `scripts/task.sh <id>` runs them.
- **Running:**
  - `scripts/run.sh` runs the app in WSL on lavapipe with validation on.
  - `scripts/win-client.sh` cross-publishes and runs it on the Windows GPU (an Intel Iris Xe on the dev laptop), without validation.
  - F5 in VS Code matches `run.sh`.

## Open

- Ambition and scope: what "going well" looks like (personal or with friends, early access, a commercial release).
- First hands-on work for the developer: a first chunk on screen, then a first version of noise generation (open to change).
- Player-made models: players build models out of micro-voxels, the game ships some designs, and models can be imported from the net. Leaning towards:
  - **Physics is derived.** Mass, strength and similar properties are computed from the voxels' materials and shape, and cached per shape in the shape library.
  - **Behaviour is declared.** Sitting, rails, hinges and similar abilities come from special parts placed inside a model, not from guessing its shape. Bundled designs use the same parts.
  - **Imports.** Voxel formats (MagicaVoxel `.vox`, Minecraft schematics) map almost directly; meshes (`.obj`, `.gltf`) need voxelising. Imported shapes keep a source and licence field.
  - Still open: one material per model, or a material per voxel (more expressive, but strength then needs real structural analysis and the editor needs material painting).

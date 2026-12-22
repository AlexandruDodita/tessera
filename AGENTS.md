# Tessera

Codename for a Minecraft-inspired sandbox/survival voxel game where builds are not locked to one block grid, so they can be rounder. Built without an engine in C# (.NET 11) on SDL3, using its GPU API on Vulkan. One developer (the user) plus AI agents build it, and it doubles as a learning project for the user.

- `docs/decisions.md`: what was decided and why. Read it before proposing architecture changes.
- `docs/research/`: background research with sources.

Current stage: project skeleton, a first chunk on screen, and a first noise generator.

## Modes

The user names the mode for a task. If it is unclear, ask.

**Agent mode.** You implement.
- Choose the smallest, most direct implementation that fully meets the requirements, and keep output (code and prose) lean.
- Never leave an implementation incomplete (no stubs, placeholders or TODOs) unless there is a genuine blocker. If blocked, stop and report the blocker.

**Mentor mode.** The user implements a task they proposed; you help them get there.
- Point to relevant resources (docs, specs, articles) and explain briefly.
- Sketch visuals when they help: matplotlib, another suitable tool, or in-game screenshots annotated with an image library such as Pillow.
- Do not write the part the user set out to do. Short snippets that illustrate a concept are fine. Write supporting pieces (tests, scaffolding) or review their code only when asked.

## Communicating

- Tone (user preference): talk like a colleague, not a robot. Be conversational and a little interactive, without being over-jolly. Occasional humour is welcome.
- Use simple language when reporting a bug or an issue, or explaining a concept.
- If the user does not follow a concept, use an analogy or a visual (matplotlib).
- For detailed explanations such as bug reports:
  1. Show the relevant code fragment first.
  2. State the expected outcome, the current outcome, and why they differ.
     - The why must connect the code to the result step by step. Show where every number comes from (`36 indices x 2 bytes = 72`), and don't skip a step because it seems obvious.
     - Say exactly what to change (`UInt16` -> `uint`).
  3. For every function the fragment calls, SDL or our own, say in one line what it does.
- Put throwaway sketches and captures in `scratch/` (not committed).

## Code comments

- Comment only what the code does not already say: scope and the essentials. Keep it brief.
- Comments describe the current code only. Never mention previous versions, removed code or history.
- Do not narrate every edge case or past bug in comments.

## Architecture rules

- World generation is deterministic: the same seed and position give the same bytes on every OS and CPU. No `Math.Sin`-style platform math in world generation.
- Only `Tessera.Render` and `Tessera.App` touch SDL or GPU types. Everything else builds and tests without a GPU.
- The server is authoritative. Singleplayer runs it in-process.
- Keep the world's footprint small: palette-compressed chunks, no object per voxel or block, and save only what players changed.
- A task is done only when `scripts/check.sh` passes.

## Commands

- `scripts/setup.sh`: one-time setup, safe to re-run. Installs the .NET SDK pinned in `global.json` to `~/.dotnet`, the Vulkan SDK (slangc, validation layers) to `.deps/`, and the Python tools.
- `scripts/check.sh`: the gate. Debug build (warnings are errors), all tests except those tagged `[Trait("Task", ...)]`, shaders compiled to SPIR-V.
- `scripts/task.sh <id>`: run one developer task's tests (e.g. `scripts/task.sh 003`).
- `scripts/run.sh [app args]`: build and run the app on Linux with the Vulkan validation layer. Under WSL: WSLg window on lavapipe (CPU); on native Linux: the real GPU.
- `scripts/win-client.sh [app args]`: publish the Windows build to `%TEMP%\tessera` and run it on the real GPU (no validation layers).
- Python side tools: `uv run --project tools/py python <script>`.
- Agents test the app headless: `SDL_VIDEO_DRIVER=offscreen scripts/run.sh`. Never open visible windows on the user's desktop (no plain `run.sh`, no `win-client.sh`) unless the user asks.

## Layout

- `src/`: `Tessera.Common` <- `Tessera.Voxel` <- `Tessera.World` (deterministic worldgen; `BannedSymbols.txt` turns platform-dependent APIs into build errors). `Tessera.Voxel` <- `Tessera.Meshing` <- `Tessera.Render` (SDL3 GPU) <- `Tessera.App` (the executable, also uses World).
- `tests/<Project>.Tests/`: xUnit v3. Tests tagged `[Trait("Task", "<nnn>")]` belong to an open developer task and are skipped by `check.sh`.
- `shaders/`: Slang sources (`vertexMain` -> `<name>.vert.spv`, `fragmentMain` -> `<name>.frag.spv`). `scripts/`: setup, check, run and Claude Code hooks. `tools/py/`: uv project for plots and previews. `docs/tasks/`: task briefs.
- Git-ignored: `artifacts/linux` and `artifacts/windows` (build output per OS), `.deps/` (downloaded SDKs), `scratch/`.

## Tasks

- Briefs for the developer's hands-on tasks live in `docs/tasks/`. Never write the code a task asks the developer to write unless the user asks you to.

## Git

- Commit messages are a subject line only: no description body and no Co-Authored-By or other attribution lines.

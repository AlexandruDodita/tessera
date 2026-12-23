# Tasks

Hands-on tasks the developer writes (agents help in mentor mode; see [AGENTS.md](../../AGENTS.md)). Each brief says what to build, where the code goes, and when it's done.

| # | Task | What you build | Status |
|---|---|---|---|
| 001 | [Open a window](001-open-a-window.md) | SDL window, Vulkan GPU device with validation, a loop that clears the screen | Done |
| 002 | [The cube of shame](002-cube-of-shame.md) | GPU code moved into `Tessera.Render`, then shaders, pipeline, upload, camera and depth: a magenta placeholder cube | Cube done, fly camera open |
| 003 | [The chunk mesher](003-chunk-mesher.md) | `ChunkMesher.Build`: a chunk in, visible faces out; replaces the cube | Open (tests: `scripts/task.sh 003`) |
| 004 | Noise v1 | A first noise generator in `Tessera.World` | Planned, brief not written yet |

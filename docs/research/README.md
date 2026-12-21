# Tessera research

Curated research and references gathered while setting up Tessera. Each doc opens with **key takeaways for Tessera** and keeps source links next to the claims they support.

These docs record what was found and when. Decisions taken after the research are noted where they supersede a doc's recommendations.

## Index

| Doc | Covers | Researched |
|---|---|---|
| [01 Off-grid voxel tech](01-off-grid-voxel-tech.md) | Micro-voxels, smooth voxels, free-transform grids, shape catalogues, data structures, rendering, pitfalls; candidate hybrid architectures | 2026-12-21 |
| [02 Platform and backend](02-platform-and-backend.md) | Engine options (superseded in part: Tessera is engineless), what shipped voxel games use, server architecture, networking, persistence, modding, platforms | 2026-12-21 |
| [03 Tooling inspiration](03-tooling-inspiration.md) | Create, Litematica and the Printer, WorldEdit, Axiom, building mods, and similar features in other games, mapped to off-grid building | 2026-12-21 |
| [04 Scope and skeleton](04-scope-and-skeleton.md) | Production histories, scope lessons, skeleton architecture, milestone ladder, risks | 2026-12-21 |
| [05 Runtime memory and LOD](05-runtime-memory-and-lod.md) | Chunk streaming, in-memory voxel layout (and .NET heap notes), rendering memory, far LOD, simulation cost | 2026-12-21, fact-checked |
| [06 World storage](06-world-storage.md) | Save size for infinite worlds, seed + deltas, compression, SQLite, save robustness and versioning | 2026-12-21, fact-checked |
| [07 Precision, determinism, budgets](07-precision-determinism-budgets.md) | Coordinates far from the origin, deterministic worldgen in .NET, bandwidth, **the project budget sheet**, perf harness | 2026-12-21, fact-checked |
| [08 C# engineless stack](08-csharp-engineless-stack.md) | .NET 10/11 runtime for games (GC, NativeAOT vs mods), library picks with versions, C# precedents, mod loading and sandboxing | 2026-12-21 |
| [09 C++ engineless stack](09-cpp-engineless-stack.md) | C++ libraries, build tooling and modding (reference only: Tessera chose C#) | 2026-12-21 |
| [10 Graphics API choice](10-graphics-api-choice.md) | SDL3 GPU vs Vulkan vs OpenGL vs WebGPU for a voxel renderer, shader language (Slang), staged path | 2026-12-21 |
| [11 AI-assisted development](11-ai-assisted-development.md) | Repo layout, checks and tests that keep agents honest, WSL2/Windows build setup, where Python fits | 2026-12-21 |

## Conventions

- **Source links** sit inline, next to the claim they support. A plain claim with a link needs no tag.
- **`[unverified]`**: no solid source was found. Treat it as a lead, not a fact.
- **`[community]`**: the only source is a fan wiki, forum post or third-party listing.
- **`[opinion]`**: a recommendation or judgement, not a fact.
- **Dates:** library versions, release dates and prices go stale quickly. Recheck them before committing to a choice.
- Some docs were spot-checked after the first pass, and the corrections are already applied in the text.

# Building Tessera with AI coding agents

*Researched 2026-12-21. Confidence tags: see [README](README.md#conventions).*

This doc covers what helps or hurts a codebase written mostly by AI coding agents with one human reviewer, and what that means for the language choice (C# or C++, with Python for tooling). It ends with a proposed repo layout, test strategy and agent workflow for a Windows + WSL2 setup.

## Key takeaways for Tessera

- **Benchmarks do not settle C# vs C++, but they point away from C++.** In the SWE-bench Multilingual launch run, C/C++ had the lowest resolve rate of the 7 language groups: 28.6% against 42.7% overall ([swebench.com](https://www.swebench.com/multilingual.html)). C# is not in the common multilingual benchmarks. The C#-only SWE-Sharp-Bench found C# about as hard as Java once patch size is controlled for ([arXiv 2511.02352](https://arxiv.org/html/2511.02352)).
- **The bigger difference is how failures show up** [opinion]. An agent's mistake in C# usually becomes a compiler error, an analyzer warning or an exception with a stack trace. In C++ it can be silent undefined behaviour that surfaces much later. On Windows, MSVC offers only AddressSanitizer, not UBSan or TSan ([Microsoft Learn](https://learn.microsoft.com/en-us/cpp/sanitizers/asan)).
- **Choose C# (.NET 10 LTS) for the engine and game, and keep C++ out unless a profiled hot spot needs it** [opinion]. The developer already knows C#, and agents get faster, clearer feedback from it.
- **Agents are only as good as their checks.** Anthropic's guidance is to give the agent "a check to run", ask for evidence, and enforce must-pass checks with hooks rather than prose ([Claude Code best practices](https://code.claude.com/docs/en/best-practices)). Tessera needs fast, layered checks: build with analyzers, unit tests, golden worldgen tests, headless scenario tests, replays, budget gates and screenshot capture.
- **Split the code into a headless core (voxels, worldgen, simulation, server) and a thin renderer.** The core is where agents work best: it is deterministic, builds and tests on Linux in WSL2, and needs no GPU [opinion].
- **Keep the repo on WSL's ext4 filesystem and have the agent call `dotnet.exe` for the Windows client.** On this machine, `dotnet.exe` built a project on a `\\wsl.localhost` path without problems, about 25-30% slower than on the Windows filesystem for a hello-world project. Directory walks on `/mnt/c` were about 6-10x slower than on ext4 (measured 2026-12-21, see [Windows + WSL2 setup](#windows--wsl2-setup)).
- **Python stays at the edge**: worldgen previews, profiling analysis, Blender and asset scripts, and CI reports. It reads data that a C# CLI exports and never re-implements engine logic [opinion]. Small tools that need engine code can be C# file-based apps (`dotnet run tool.cs`, .NET 10+) ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps)).
- **Treat agent instructions as code**: one short `AGENTS.md`, a `CLAUDE.md` that imports it, a short note per subsystem, ADRs for decisions, and hooks for rules that allow no exceptions ([Claude Code memory docs](https://code.claude.com/docs/en/memory), [agents.md](https://agents.md/)).

## LLM coding performance by language

### Benchmark evidence

| Benchmark | Languages | What it shows for Tessera | Source |
|---|---|---|---|
| SWE-bench Multilingual (launch run: Claude 3.7 Sonnet + SWE-agent) | C/C++, Go, Java, JS/TS, PHP, Ruby, Rust; 300 tasks. **No C#.** | Rust highest at 58.1%, then Java 53.5%. C/C++ lowest at 28.6% (12 of 42). 42.7% overall. | [swebench.com](https://www.swebench.com/multilingual.html) |
| SWE-bench Multilingual, Dec 2026 aggregator | Same | Top self-reported scores: Claude Fable 5.2 at 96.6%, Claude Opus 5.5 at 93.9%. The benchmark is close to saturated, so language gaps on it no longer tell much. | [llm-stats](https://llm-stats.com/benchmarks/swe-bench-multilingual) [community] |
| Multi-SWE-bench (ByteDance, Apr 2025) | Java, TS, JS, Go, Rust, C, C++; 1,632 tasks. **No C#.** | Claude 3.7 Sonnet scored 3-15% on C++ and 2-9% on C, against 45-52% on Python. The authors blame manual memory management and "complex compilation pipelines". TS/JS scored lowest of all. | [arXiv 2504.02605](https://arxiv.org/html/2504.02605v1) |
| SWE-Sharp-Bench (Microsoft, Nov 2025) | C# only; 150 tasks from 17 repos | Best result 47.3% (OpenHands + GPT-5), against about 70% for Python on SWE-bench Verified. C# patches are much larger (mean 131 lines and 10 hunks, against 14 lines and 2.4 hunks for Python). After controlling for complexity, "Java and C# are similarly difficult". | [arXiv 2511.02352](https://arxiv.org/html/2511.02352) |
| Aider polyglot | C++, Go, Java, JS, Python, Rust; 225 Exercism exercises. **No C#.** | Single-file exercises with no per-language breakdown. Top score 88.0% (gpt-5 high). Leaderboard last updated 2025-11-20, so it is stale. | [aider.chat](https://aider.chat/docs/leaderboards/) |
| MultiPL-E | HumanEval/MBPP translated into 18 languages | Codex "matches or even exceeds" its Python results in several languages. C# coverage could not be confirmed from the pages fetched. | [arXiv 2208.08227](https://arxiv.org/abs/2208.08227), [GitHub](https://github.com/nuprl/MultiPL-E) [unverified for C#] |

How to read these numbers [opinion]:

- No benchmark compares C# and C++ on the same tasks. Every cross-language comparison mixes different repositories and difficulty.
- C/C++ scored at or near the bottom in both repository-level benchmarks from 2025. The authors' explanations are build complexity and memory management. Both apply to a C++ game engine.
- C# landed in the middle, alongside Java. Its gap with Python is explained mostly by larger, multi-file patches, not by the language.
- Frontier models in late 2026 score above 90% on SWE-bench Multilingual. Model quality is no longer the bottleneck; feedback loops and architecture matter more.

### Memory safety and undefined behaviour

- **LLM-written C is often unsafe.** FormAI-v2 had several models write 331,000 compilable C programs from neutral prompts. "At least 62.07%" were vulnerable ([arXiv 2404.18353](https://arxiv.org/abs/2404.18353), revised Dec 2024). An earlier Copilot study found about 40% of 1,689 programs vulnerable ([arXiv 2108.09293](https://arxiv.org/abs/2108.09293), 2021). Both studies predate current models, and no comparable study of 2026 agents on C++ was found [unverified].
- **Types catch many LLM errors before anything runs.** A 2025 study found that LLMs "frequently generate code with typing errors", and that type-constrained decoding "reduces compilation errors by more than half" ([arXiv 2504.09246](https://arxiv.org/abs/2504.09246)). GitHub's Octoverse 2025 says "typed systems help identify LLM-generated compile errors earlier". It cites a 2025 study in which 94% of LLM compile errors were type-check failures ([GitHub blog](https://blog.github.com/news-insights/octoverse/octoverse-a-new-developer-joins-github-every-second-as-ai-leads-typescript-to-1/)). The underlying study was not checked [unverified].
- **Sanitizer coverage differs by platform.** MSVC has supported AddressSanitizer since Visual Studio 2019 16.9. Thread, leak, memory and undefined-behaviour sanitizers are only listed as possible future work ([Microsoft Learn](https://learn.microsoft.com/en-us/cpp/sanitizers/asan), updated 2026-07-09). Clang on Linux has all of them, so a C++ Tessera would need Linux sanitizer CI to catch UB that Windows builds miss [opinion].

### Shader code (GLSL, HLSL, Slang)

No benchmark of LLM shader-writing ability was found in this pass [unverified]. A Hugging Face space named "shadermatch" exists but its page does not describe a method or results ([HF](https://huggingface.co/spaces/Vipitis/shadermatch)). Plan as if shader code gets the least reliable agent output [opinion]:

- keep shaders small;
- compile them during the normal build, so errors arrive as build errors;
- check output with screenshot tests;
- expect the human to do GPU debugging (RenderDoc and similar).

See [10-graphics-api-choice.md](10-graphics-api-choice.md) for shader-language options.

### Does AI actually speed up a developer?

- **Early 2025: slower.** METR's randomized study found experienced open-source developers took 19% longer with AI tools, though they believed they were about 20% faster. The study covered 16 developers, 246 issues and mature repositories of 1M+ lines ([METR, 2025-07-10](https://metr.org/blog/2025-07-10-early-2025-ai-experienced-os-dev-study/)).
- **Late 2025: probably faster, but unmeasured.** METR's follow-up (57 developers, 800+ tasks, agentic tools such as Claude Code and Codex) estimated about an 18% speedup for returning developers and 4% for new ones. Both confidence intervals include no effect. METR calls the estimate unreliable because developers increasingly refused to work without AI ([METR, 2026-02-24](https://metr.org/blog/2026-02-24-uplift-update/)).
- **Lesson for Tessera** [opinion]: gains are not automatic. They depend on the agent being able to check its own work. A new greenfield codebase designed for that is the favourable case.

## C# vs C++ for an agent-built engine

The ratings and judgements in this table are [opinion], except where a source is linked.

| Factor | C# (.NET 10) | C++ (C++20/23, CMake) |
|---|---|---|
| Agent benchmark evidence | Middle of the pack, about the same as Java ([SWE-Sharp-Bench](https://arxiv.org/html/2511.02352)) | Bottom or near-bottom in 2025 repository-level benchmarks ([SWE-bench ML](https://www.swebench.com/multilingual.html), [Multi-SWE-bench](https://arxiv.org/html/2504.02605v1)) |
| How mistakes surface | Compiler or nullable warning, analyzer, or exception with stack trace | Often silent UB; needs sanitizers, and MSVC has only ASan |
| Error messages for the agent | Short and specific | Template and linker errors can be long and indirect |
| Incremental build | About 2.5-3.5 s incremental for a small project, measured here (see below); larger solutions are slower | Depends on header hygiene, PCH and ccache; can be minutes |
| Static analysis | Roslyn analyzers built into the SDK, configured in `.editorconfig` ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/overview)) | clang-tidy via clangd plus `compile_commands.json` ([clangd](https://clangd.llvm.org/config)); more setup |
| Dependencies | NuGet with central versions; one command | vcpkg or Conan plus CMake; agents lose time on build config |
| Hot-path performance | Good with spans, structs, SIMD and pooling; GC pauses need care | Highest ceiling |
| Developer's own review ability | Comfortable | Comfortable, but reviewing agent-written C++ for UB is harder |
| Modding (Create-style culture) | Mods in C# are natural; sandboxing is hard | Needs a scripting or WASM layer |

Recommendation from the agent angle [opinion]: **C# for all engine and game code**. Use C++ only behind a narrow interop boundary, and only if a profiled hot spot (for example a meshing or compression kernel) cannot be made fast enough in C#. The full stack comparison is in [08-csharp-engineless-stack.md](08-csharp-engineless-stack.md) and [09-cpp-engineless-stack.md](09-cpp-engineless-stack.md).

## Feedback loops that make agents effective

The agent stops when work "looks done". Without a check to run, "you are the test suite". Ask for evidence (the command and its output), not "all tests pass" ([Claude Code best practices](https://code.claude.com/docs/en/best-practices)). Anthropic's long-running-agent harness found agents marked features done too early when they relied only on unit tests, and fixed this with end-to-end checks ([Anthropic, 2025-11-26](https://www.anthropic.com/engineering/effective-harnesses-for-long-running-agents)).

### The loops Tessera should have

| Loop | Catches | Run time | Tooling (C#) |
|---|---|---|---|
| Build with analyzers, warnings as errors | Type and null errors, API misuse, banned APIs | Seconds | SDK analyzers (on by default for .NET 5+), `AnalysisLevel=latest-Recommended`, `EnforceCodeStyleInBuild` ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/overview)); `<Nullable>enable</Nullable>` ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/null-safety/nullable-reference-types)) |
| Unit and property tests | Logic errors in voxel math, rotations, palettes, serialization | Seconds | xUnit v3, FsCheck |
| Golden (snapshot) tests | Unintended changes to worldgen output, save bytes or mesh output | Seconds | Verify: `.received` vs committed `.verified` files, with image plugins ([GitHub](https://github.com/VerifyTests/Verify)) |
| Headless scenario tests | Gameplay and contraption behaviour over many ticks | Seconds to a minute | Own framework modelled on Minecraft's GameTest, whose headless entry point "runs all available game tests and then exits", reporting the failure count as the exit code and optionally JUnit XML ([minecraft.wiki](https://minecraft.wiki/w/GameTest)) [community] |
| Determinism and replay | Desyncs and nondeterministic bugs, reproducible from a seed | Seconds | Record inputs, replay, compare per-tick state hashes. FoundationDB's single-threaded deterministic simulation gives "perfect repeatability" ([FoundationDB](https://apple.github.io/foundationdb/testing.html)) |
| Budget gates | Memory and size regressions | Seconds | Deterministic counters can be hard CI gates: bytes per saved chunk, bytes per loaded chunk, allocations per tick [opinion] |
| Timing benchmarks | Performance regressions | Minutes | BenchmarkDotNet; track trends, do not hard-fail on noisy CI timings [opinion] |
| Screenshot capture | Rendering bugs | Seconds per scene | Client flag such as `--capture scene.json --out shots/` that renders a fixed seed and camera and writes PNGs the agent can open. Compare with a tolerance [opinion] |

### Notes on the loops

- **Ban nondeterminism in the simulation.** Use a banned-API list (Microsoft.CodeAnalysis.BannedApiAnalyzers with a `BannedSymbols.txt`) to forbid things like `System.Random` and `DateTime.Now` inside `Sim` and `World`. This turns a convention into a build error [opinion].
- **Golden worldgen tests.** For fixed seeds and coordinates, snapshot a hash of the generated chunks plus a small heightmap or biome PNG. A changed snapshot is then a visible, reviewable diff. Accepting it means committing the new `.verified` file, which the human can veto [opinion].
- **Hooks enforce the loops.** A Claude Code `Stop` hook that exits with code 2 sends the agent back to work until the check passes. Prose rules in `CLAUDE.md` are guidelines the agent may decide do not apply ([best practices](https://code.claude.com/docs/en/best-practices)). Keep the enforced set small: every hook "will occasionally fire when it shouldn't" (same source).
- **Rendering on CI.** SwiftShader is a CPU Vulkan 1.3 implementation that loads as a normal driver ([GitHub](https://github.com/google/swiftshader)); its maintenance status was not checked [unverified]. Mesa's lavapipe CPU Vulkan driver is already installed in this WSL2 distro (Mesa 26.1.6, `lvp_icd.json`, checked 2026-12-21). Either can produce reference screenshots without a GPU. Real-GPU checks stay manual on Windows and the Steam Deck [opinion].

## Codebase structure that agents handle well

What makes a structure agent-friendly [opinion, informed by the sources cited]:

- **Small projects with one-way references.** Make the dependency graph physical: separate `.csproj` projects, so `Sim` cannot reference `Render` at all. An agent cannot accidentally create a cycle that the build allows.
- **A headless core separate from the renderer.** Doc 04's layout (common / world / server / client / frontend) already does this ([04-scope-and-skeleton.md](04-scope-and-skeleton.md)). For agents, the payoff is that about 80% of the code can be built, tested and replayed in WSL2 with no GPU or window [opinion].
- **Data-driven content.** Materials, shapes, recipes and kinetic parts live in JSON with a schema, checked by a test that loads every file. Agents add content without touching engine code. The same files become the modding surface.
- **One short doc per subsystem**, next to the code: purpose, invariants, public API, how to test it, known traps. Claude Code loads a subdirectory's `CLAUDE.md` (or `AGENTS.md`) on demand when it works in that folder ([memory docs](https://code.claude.com/docs/en/memory)). `AGENTS.md` follows the same nearest-file-wins rule ([agents.md](https://agents.md/)).
- **ADRs for decisions.** An ADR "captures a single AD and its rationale" ([adr.github.io](https://adr.github.io/)). Agents should read ADRs before changing an area and propose a new ADR rather than silently reversing one.
- **Stable formats get extra protection.** Save format, network protocol and the modding API are expensive to change. Keep them behind versioned interfaces with round-trip tests. Protect them with a hook or deny rule, so agent edits need explicit approval [opinion].

### Agent instruction files

| File | Role | Facts |
|---|---|---|
| `AGENTS.md` (repo root) | Canonical, tool-neutral instructions: overview, build, test and lint commands, conventions | Open format stewarded by the Agentic AI Foundation under the Linux Foundation. Read by Codex, Cursor, Copilot's agent, Gemini CLI, Aider and others. Nearest file wins ([agents.md](https://agents.md/)). |
| `CLAUDE.md` (repo root) | One line, `@AGENTS.md`, plus anything Claude-specific | Claude Code reads `AGENTS.md` directly only when no `CLAUDE.md` exists (v2.1.277+). Importing it from `CLAUDE.md` works everywhere. Imports nest up to four hops ([memory docs](https://code.claude.com/docs/en/memory)). |
| `src/<Project>/AGENTS.md` | Subsystem notes | Loaded on demand when the agent touches that folder (same source). |
| `.claude/rules/*.md` with `paths:` | Rules for file types, such as shaders or tests | Loaded only for matching files (same source). |
| `.claude/settings.json` hooks | Must-pass checks, formatting, protected paths | Enforced by the harness, not by the model ([best practices](https://code.claude.com/docs/en/best-practices)). |

Keep each instruction file under 200 lines. Longer files "consume more context and reduce adherence" ([memory docs](https://code.claude.com/docs/en/memory)). Write only what the agent cannot work out from the code: commands, invariants and gotchas ([best practices](https://code.claude.com/docs/en/best-practices)).

## Windows + WSL2 setup

### What was measured on the dev machine (2026-12-21)

These are single-run measurements on one machine, so treat them as rough.

- **Interop works.** Windows `dotnet.exe` is on the WSL `PATH` and interop is enabled.
- **Installed SDKs.** The only .NET SDK installed is Windows 9.0.314, and .NET 9 reached end of support on 2026-11-10 ([.NET release index](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/releases-index.json)). No Linux .NET SDK is installed in WSL.
- **File walks.** Walking directories took about 70 µs per file on `/mnt/c`, against about 7-11 µs per file on ext4, so `/mnt/c` was about 6-10x slower.
- **Building from a WSL path.** `dotnet.exe new console` and `dotnet.exe build` ran fine on a project under `\\wsl.localhost\...`.
  - Warm no-op build: 2.7 s, against 2.1 s for the same project on the Windows filesystem.
  - Incremental build: 3.3 s, against 2.6 s on the Windows filesystem.
  - The first build was 11.6 s because the build server was cold.
- **`cmd.exe` cannot start in a WSL directory.** Started from a WSL directory, it printed "UNC paths are not supported. Defaulting to Windows directory." Wrapper scripts must `cd` into a `/mnt/c` path before calling `cmd.exe`, or avoid `cmd.exe`.

### What Microsoft documents

- Store files on the filesystem of the tools that use them. Linux tools are fastest on the WSL filesystem, Windows tools on the Windows filesystem ([Microsoft Learn](https://learn.microsoft.com/en-us/windows/wsl/filesystems), updated 2026-06-02).
- WSL2 is slower than WSL1 across filesystems. Microsoft's fix is to keep files on the side of the tools that use them ([compare versions](https://learn.microsoft.com/en-us/windows/wsl/compare-versions)).
- Windows tools run from WSL need the `.exe` extension.
  - They run as the active Windows user and "appear in the Windows Task Manager as if directly executed from the CMD prompt".
  - Batch files need `cmd.exe /C`.
  - `wslpath` and `WSLENV` translate paths and environment variables ([Microsoft Learn](https://learn.microsoft.com/en-us/windows/wsl/filesystems)).
- So a client launched from WSL is a normal Windows process on the real GPU driver. It does not go through dozen [opinion, based on the above].

### Where things live

| Thing | Where | Why |
|---|---|---|
| Git repo, agent sessions, Python tools | WSL ext4 (`~/projects/tessera`) | Fast git and search for the agent |
| Headless projects and their tests | Built by the **Linux** .NET SDK in WSL | Native speed, same as Linux CI |
| Client (`Tessera.App`) build and run | `dotnet.exe build` / `run` from WSL on the same tree | Works as measured. If builds get slow, mirror the tree to a Windows folder and build there [opinion] |
| Build outputs | Separate per OS, for example artifacts output with an OS-specific path | Linux and Windows restores write different `obj/` assets; sharing one folder invites conflicts [unverified] |
| GPU debugging (RenderDoc), profilers | Windows | Native tools |
| Linux client validation | lavapipe screenshots in WSL; real perf on Linux hardware or Steam Deck | WSL2 Vulkan goes through dozen and is not representative |

Pin one .NET SDK in `global.json` and install it on both sides. Both .NET 10.0.16 (LTS) and 11.0.1 (STS) were released 2026-12-08 and are supported until 2028-11-14 ([.NET release index](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/releases-index.json)). Choosing between them belongs to [08-csharp-engineless-stack.md](08-csharp-engineless-stack.md).

## Where Python fits

| Use | How | Guard against fragmentation [opinion] |
|---|---|---|
| Worldgen previews (biome maps, noise tuning) | A C# CLI (`tessera-cli worldgen dump --seed --area`) writes NPY/PNG/JSON; Python plots it | Python never re-implements noise or worldgen, so previews cannot drift from the game |
| Save inspection | The C# CLI decodes region files to JSON; Python analyses size per chunk, palette stats and so on | One reference decoder, in C# |
| Profiling and benchmark analysis | Parse BenchmarkDotNet and frame-stat CSVs, plot trends, write CI summaries | Output only |
| Asset pipeline | Blender scripts, texture packing, shape-catalogue generation | Outputs land in `content/` under the same JSON schema the game validates |
| Quick engine-adjacent scripts | Prefer C# file-based apps: `#:project ../src/Tessera.World/Tessera.World.csproj` gives a one-file script the real engine code ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps)) | No second implementation |

Rules [opinion]:

- Use one uv project under `tools/py/` with a committed `uv.lock`. One-off scripts can use PEP 723 inline metadata with `uv lock --script` ([uv docs](https://docs.astral.sh/uv/guides/scripts/)).
- Run ruff and a type checker in CI.
- Python is never shipped and never imported by the game.
- pythonnet can load .NET assemblies from Python. Avoid it at first, because it couples the tools to runtime internals.

## Library versions

All checked 2026-12-21 against NuGet, PyPI or the .NET release index.

| Library / tool | Latest | Date | Status | Role |
|---|---|---|---|---|
| .NET SDK / runtime | 10.0.16 (LTS), 11.0.1 (STS) | 2026-12-08 | Active | Runtime ([release index](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/releases-index.json)) |
| xunit.v3 | 4.0.4 | 2026-12-04 | Active | Unit tests ([NuGet](https://www.nuget.org/packages/xunit.v3)) |
| Verify | 33.9.4 | 2026-12-17 | Active | Snapshot and golden tests ([NuGet](https://www.nuget.org/packages/Verify)) |
| FsCheck | 3.6.0 | 2026-10-21 | Active | Property-based tests ([NuGet](https://www.nuget.org/packages/FsCheck)) |
| BenchmarkDotNet | 0.15.8 stable; 0.16.0-preview.2 | 2025-11-30; 2026-09-23 | Slow (no stable release for a year) | Micro-benchmarks ([NuGet](https://www.nuget.org/packages/BenchmarkDotNet)) |
| Meziantou.Analyzer | 3.0.359 | 2026-12-19 | Active | Extra analyzers ([NuGet](https://www.nuget.org/packages/Meziantou.Analyzer)) |
| Microsoft.CodeAnalysis.BannedApiAnalyzers | 5.6.0 | 2026-07-02 | Active | Banned-API lists ([NuGet](https://www.nuget.org/packages/Microsoft.CodeAnalysis.BannedApiAnalyzers)) |
| Microsoft.Extensions.StaticAnalysis | 11.0.1 (per docs) | Not checked | Active | Curated analyzer profiles: ProdLib, Test, Benchmark and others ([Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/overview)) |
| CSharpier | 1.4.3 | 2026-12-13 | Active | Formatter, for a PostToolUse hook ([NuGet](https://www.nuget.org/packages/CSharpier)) |
| uv | 0.14.0 | 2026-12-17 | Active | Python env and lock ([PyPI](https://pypi.org/project/uv/)) |
| ruff | 0.17.8 | 2026-12-17 | Active | Python lint and format ([PyPI](https://pypi.org/project/ruff/)) |
| ty / pyright | 1.5.0 / 1.1.414 | 2026-12-17 / 2026-09-10 | Active / active | Python type checking ([PyPI ty](https://pypi.org/project/ty/), [PyPI pyright](https://pypi.org/project/pyright/)) |
| numpy, pillow, matplotlib, pytest | 2.5.5, 13.0.0, 3.11.2, 9.2.0 | 2026-11-15, 2026-10-16, 2026-09-11, 2026-10-27 | Active | Tool scripts (PyPI) |
| pythonnet | 3.2.1 | 2026-10-08 | Active | Not recommended at first ([PyPI](https://pypi.org/project/pythonnet/)) |
| clang-tidy (PyPI wheel) | 23.1.8 | 2026-12-21 (wheel upload) | Active | Only if C++ is used; the LLVM 23.1.8 release date was not checked [unverified] ([PyPI](https://pypi.org/project/clang-tidy/)) |
| CMake / Ninja (PyPI wheels) | 4.5.1 / 1.13.2 | 2026-12-01 / 2026-08-30 | Active | Only if C++ is used ([PyPI cmake](https://pypi.org/project/cmake/), [PyPI ninja](https://pypi.org/project/ninja/)) |
| SwiftShader | Not checked | Not checked | [unverified] | CPU Vulkan for screenshot CI ([GitHub](https://github.com/google/swiftshader)) |

## Recommendation

All judgements in this section are [opinion].

### Language

- **Use C# on .NET 10 or 11 for the engine, game, server and tools CLI.** Python is for analysis and asset scripts only.
- **Do not start any C++.** Revisit only with a profiler trace showing a kernel that C# cannot make fast enough.

### Repo layout

```
tessera/
  AGENTS.md                  # under 200 lines: overview, commands, conventions, gotchas
  CLAUDE.md                  # "@AGENTS.md" plus Claude-only notes
  global.json                # pinned SDK
  Directory.Build.props      # Nullable, warnings as errors, AnalysisLevel, artifacts path per OS
  Directory.Packages.props   # central package versions
  .editorconfig  BannedSymbols.txt
  .claude/settings.json      # Stop hook -> scripts/check.sh; protect save/protocol/mod-API folders
  docs/
    research/                # this folder
    adr/                     # 0001-language-csharp.md, 0002-world-model.md, ...
    progress.md              # running log the agent appends to each session
    features.json            # feature list with pass/fail status (agents may only flip status)
  src/
    Tessera.Common/          # math, ids, registry, serialization primitives; no dependencies
    Tessera.Voxel/           # chunk storage, micro-voxel cells, free-transform grids
    Tessera.World/           # worldgen f(seed, coords): pure, deterministic
    Tessera.Sim/             # tick simulation, kinetics, contraptions
    Tessera.Server/          # authoritative server; also runs in-process for singleplayer
    Tessera.Client/          # headless client: prediction, chunk cache
    Tessera.Render/          # the only project that references graphics bindings
    Tessera.App/             # Windows/Linux executable: window, input, UI glue
    Tessera.ServerCli/
    */AGENTS.md              # one per project: purpose, invariants, how to test
  shaders/                   # compiled during the build
  content/                   # JSON data + JSON Schema
  tests/
    Tessera.*.Tests/         # unit + property tests
    Tessera.GameTests/       # headless scenario tests, GameTest-style
    Tessera.Replays/         # recorded sessions + per-tick hash checks
  bench/                     # BenchmarkDotNet + budget gates
  tools/
    cli/                     # tessera-cli: worldgen dump, save inspect, capture
    scripts/                 # C# file-based apps
    py/                      # one uv project (pyproject.toml, uv.lock)
  scripts/
    check.sh                 # fast gate: build + unit + golden (Linux SDK)
    check-full.sh            # + scenarios, replays, budgets
    win-client.sh            # dotnet.exe build/run of Tessera.App, optional --capture
```

### Test strategy

1. **Every change:** `check.sh` must pass, enforced by the Stop hook. This covers the build with analyzers as errors, unit and property tests, and golden worldgen and save snapshots. Target under 60 seconds.
2. **Every merge:** `check-full.sh` adds headless scenario tests, replay determinism and budget gates (bytes per chunk on disk and in RAM, allocations per tick).
3. **Nightly or manual:** BenchmarkDotNet trends, lavapipe screenshot comparisons, and a Windows GPU capture run through `win-client.sh --capture`.
4. **Snapshot changes:** any `.verified` change goes into the PR description for human review.

### Agent workflow

1. **The human writes the ADR and the interfaces.** Agents implement behind them. The human reviews public APIs, save, protocol and mod-API changes closely, and samples the rest.
2. **One feature per session**, following the long-running-harness pattern ([Anthropic](https://www.anthropic.com/engineering/effective-harnesses-for-long-running-agents)):
   - start by reading `progress.md`, `git log` and `features.json`, then run `check.sh`;
   - end with a commit and a progress note.
3. **Write tests first for anything with an observable rule**, such as rotations, palette compaction or contraption motion. The agent shows the command output as evidence.
4. **Run parallel agents only on separate projects**, in separate git worktrees. Use a review subagent with a "correctness only, skip style" brief before merging ([best practices](https://code.claude.com/docs/en/best-practices)).
5. **Rendering work:** the agent runs `win-client.sh --capture`, opens the PNGs and compares them with the expected scene. GPU-level debugging stays with the human.
6. **First setup tasks:**
   - install the pinned .NET SDK in WSL and on Windows, replacing the out-of-support 9.0 SDK;
   - add `scripts/check.sh` and the Stop hook before the first engine code, so every later session inherits the loop.

## Open questions and unverified claims

- **No benchmark compares C# and C++ directly** on the same agentic tasks. The language conclusion rests on separate benchmarks plus judgement.
- **MultiPL-E C# coverage** was not confirmed from the pages fetched [unverified].
- **Shader-writing ability of LLMs**: no benchmark found [unverified].
- **The 94% "type-check failures" figure** comes from GitHub's Octoverse citing a study that was not read here [unverified].
- **The SWE-bench Multilingual Dec 2026 scores** are self-reported numbers on a third-party aggregator [community].
- **Build-output conflicts** between Linux `dotnet` and Windows `dotnet.exe` sharing one `obj/` folder were inferred, not tested [unverified].
- **Measurements on this machine** (filesystem walk, build times) were single runs on a hello-world project. Large solutions may behave differently. Recheck once the real solution exists.
- **Maintenance status of SwiftShader and LLVM release dates** were not checked: the GitHub API rate limit was hit, and the web-search budget ran out during this pass [unverified].
- **Whether `dotnet watch` hot reload works** for a Windows client on a `\\wsl.localhost` tree was not tested [unverified].
- **Any newer METR or similar study** after Feb 2026 was not searched for.

## See also

- [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md): world model the tests must cover
- [02-platform-and-backend.md](02-platform-and-backend.md): server architecture and modding
- [03-tooling-inspiration.md](03-tooling-inspiration.md): Create, Litematica and in-game tools
- [04-scope-and-skeleton.md](04-scope-and-skeleton.md): skeleton layout this doc builds on
- [05-runtime-memory-and-lod.md](05-runtime-memory-and-lod.md): memory budgets to gate in CI
- [06-world-storage.md](06-world-storage.md): save format and round-trip tests
- [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md): determinism and performance budgets
- [08-csharp-engineless-stack.md](08-csharp-engineless-stack.md): the C# stack in detail
- [09-cpp-engineless-stack.md](09-cpp-engineless-stack.md): the C++ alternative
- [10-graphics-api-choice.md](10-graphics-api-choice.md): graphics API and shader languages
- [README.md](README.md): index and conventions

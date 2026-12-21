# Scope lessons, skeleton and milestones

*Researched 2026-12-21 (light research). Confidence tags: see [README](README.md#conventions).*

This doc covers what earlier voxel games teach about scope, team size and early access, and what they suggest for Tessera's code layout. It ends with a proposed milestone ladder and a risk register.

## Key takeaways for Tessera

- **Build the client/server split on day one.** Singleplayer should run an authoritative server in the same process. Minecraft added this late, in 1.3, and it broke many features ([minecraft.wiki](https://minecraft.wiki/w/Java_Edition_1.3.1/Development_versions)).
- **Write only the off-grid voxel core yourself** (storage, meshing, voxel bodies, editing). Use existing libraries for rendering, physics, UI, audio and networking. The "engine instead of game" trap is well documented ([rubenwardy](https://blog.rubenwardy.com/2023/07/14/make-games-not-game-engines/)) [opinion].
- **Use a two-tier off-grid model.** (a) A world terrain grid that can hold sub-voxel detail per cell, like Vintage Story's 16x16x16 chisel ([wiki](https://wiki.vintagestory.at/Copper_Chisel)). (b) Separate "voxel bodies" with their own transform, like Teardown ([SE Daily](https://softwareengineeringdaily.com/wp-content/uploads/2024/12/SED1772-Teardown.txt)) and Hytale's bounded chunk grids ([Hytale Update 8](https://hytale.com/news/2026/12/update-8-patch-notes)). Default to 24 discrete rotations and make free transforms opt-in [opinion].
- **Prove the riskiest tech first with throwaway spikes,** then look for the fun. Teardown's tech worked before any of its early gameplay ideas did ([SE Daily](https://softwareengineeringdaily.com/wp-content/uploads/2024/12/SED1772-Teardown.txt)). Each spike gets a timebox and a keep-or-kill decision [opinion].
- **Never rewrite from scratch before early access.** Hytale's C++ rewrite was still about two years from early access after three years of work. The studio dropped it and shipped the older engine instead ([Hytale blog](https://hytale.com/news/2025/11/hytale-is-saved)).
- **Make content data-driven and saves versioned from the first skeleton.** Use namespaced IDs, per-save palettes and a migration chain (Mojang's [DataFixerUpper](https://github.com/Mojang/DataFixerUpper)). Keep the public mod API unstable until after early access [opinion].
- **Move contraptions kinematically along defined paths** (bearings, rails) on the server, as Create does, rather than with full dynamic physics [opinion].
- **Ship early, keep a public devlog and plan for years of early access.** Enshrouded spent about 2.75 years in early access ([WCCFtech](https://wccftech.com/enshrouded-october-15-1-0-pc-ps5-xbox-spring-2027/)). Cube World's silence cost it badly ([Wikipedia](https://en.wikipedia.org/wiki/Cube_World)).

## Production histories

| Game | Team and timeline | Lesson for Tessera |
|---|---|---|
| **Minecraft** | One developer. Classic from May 2009, Indev from 23 Dec 2009, Infdev from 27 Feb 2010, Alpha from 30 Jun 2010. Sold during development ([Wikipedia](https://en.wikipedia.org/wiki/Development_of_Minecraft:_Java_Edition), [Fandom](https://minecraft.fandom.com/wiki/Java_Edition_Version_History) [community]). In 1.3 (first snapshot 12w18a, May 2012; released Aug 2012) singleplayer became a shell over a local server. This broke many features and raised system requirements ([minecraft.wiki](https://minecraft.wiki/w/Java_Edition_1.3.1/Development_versions), [Destructoid](https://www.destructoid.com/?p=107954)). | Something playable shipped quickly and was sold early. Retrofitting client/server was costly, so build it in from the start. |
| **Vintage Story** | Began as the Minecraft mod Vintagecraft. Standalone development began 5 Apr 2016 on the ManicDigger engine, later heavily rewritten in C# with OpenTK. On sale from 27 Sep 2016 ([Wikipedia](https://en.wikipedia.org/wiki/Vintage_Story)). Sold through its own site, Humble Store and itch.io; the store page does not mention Steam ([store](https://www.vintagestory.at/store/)). Version 1.22.0 came out 21 Apr 2026 ([Wikipedia](https://en.wikipedia.org/wiki/Vintage_Story)). Team: 8 staff in 2021 ([wiki](https://wiki.vintagestory.at/Anego_Studios)). In July 2025 the lead developer wrote "We have now 24 in our team, of which 15 are contributing to the game itself" ([forum](https://www.vintagestory.at/forums/topic/16342-vintage-story-adventure-mode/?page=5)). | Started as a mod, then a small team took over an existing engine. On sale about 6 months after standalone work began. The 16x16x16 microblock chisel is a proven, low-cost route to rounder building ([wiki](https://wiki.vintagestory.at/Copper_Chisel)). |
| **Veloren** | Started May 2018 by people frustrated with Cube World. 0.1 shipped 4 Jul 2018. 0.17 shipped Dec 2024, 9 months after 0.16 ([wiki](https://wiki.veloren.net/wiki/Main_Page?oldid=1489), [GamingOnLinux](https://gamingonlinux.com/2025/01/veloren-the-free-and-open-source-action-adventure-rpg-update-017-brings-plenty-new-to-explore)). 342 contributors ([OpenCollective](https://opencollective.com/veloren)). | Its architecture is a good model to copy. But a large volunteer team still has no 1.0 after more than 7 years. Many contributors do not add up to a finished game [opinion]. |
| **Luanti (Minetest)** | Started Oct 2010 by celeron55, working alone. Grew into an engine plus a games platform. Renamed Luanti in 5.10.0 (Nov 2024); Minetest Game is no longer bundled ([blog](https://blog.luanti.org/2024/10/13/Introducing-Our-New-Name/), [docs](https://docs.luanti.org/about/luanti/)). | Building the engine first produced a strong modding platform, not a standout game [opinion]. |
| **Hytale** | Ten years from start of development to early access ([TechPowerUp](https://www.techpowerup.com/345157/hytale-launched-into-early-access-hypixel-studios-celebrates-milestone-moment)). Cancelled by Riot 23 Jun 2025, bought back by co-founder Simon Collins-Laflamme 17 Nov 2025 ([PC Gamer](https://www.pcgamer.com/games/adventure/hytale-is-saved-riot-sells-cancelled-game-back-to-original-co-founder-who-promises-to-take-it-back-to-the-original-vision-for-hytale), [Engadget](https://www.engadget.com/gaming/pc/hypixel-studios-buys-its-ip-from-riot-so-hytale-is-back-in-development-185040959.html)). Early access 13 Jan 2026 on the legacy engine ([Hytale news](https://hytale.com/news/2025/11/hytale-early-access-january-13-2026)) at $19.99, passing 1M players ([Notebookcheck](https://www.notebookcheck.net/Hytale-s-Early-Access-surges-past-1-Million-players-as-19-99-sandbox-RPG-returns-from-the-brink.1206095.0.html)). See [Hytale in detail](#hytale-in-detail). | The rewrite nearly sank it; shipping the rough but playable build saved it [opinion]. |
| **Cube World** | Two people. Started Jun 2011, alpha Jul 2013, then a DDoS, sales pulled and years of silence. Rebuilt from scratch several times. Steam release 30 Sep 2019 was called shallow and boring, with criticism of region-locked progression ([Wikipedia](https://en.wikipedia.org/wiki/Cube_World), [PC Gamer](https://pcgamer.com/cube-world-ends-a-half-decade-of-silence-announces-imminent-launch-on-steam)). Successor *Cube World Omega* was announced May 2023; the developer's beta patch notes start 6 Oct 2026 ([Wikipedia](https://en.wikipedia.org/wiki/Cube_World), [wollay.com](https://wollay.com/patch-notes/)). | Perfectionist rewrites, silence and late design changes that were not playtested. |
| **Teardown** | Voxel tech from about 2017, gameplay settled about 2019, revealed 1 Oct 2019 ([Wikipedia](https://en.wikipedia.org/wiki/Tuxedo_Labs)). Voxels are 10 cm, and "each object is on its own grid" that can move and rotate freely. Early gameplay prototypes were not fun, and full destructibility makes level design hard ([SE Daily transcript](https://softwareengineeringdaily.com/wp-content/uploads/2024/12/SED1772-Teardown.txt)). | Engine-first works when the tech *is* the hook and the developer is a physics veteran. The closest technical precedent for off-grid voxels. |
| **Enshrouded** | Keen Games, an established studio. Early access Jan 2024; 1.0 on 15 Oct 2026 for PC and PS5; Xbox delayed to spring 2027 ([Game Informer](https://www.gameinformer.com/2026/06/25/after-over-two-years-in-early-access-enshrouded-launches-into-10-this-october), [WCCFtech](https://wccftech.com/enshrouded-october-15-1-0-pc-ps5-xbox-spring-2027/)). | Even an experienced studio spent close to 3 years in early access. |
| **Lay of the Land** | Solo developer (Tooley1998 / Southern Cross Interactive). Progress videos since Sep 2021, supporter builds through Ko-fi and Patreon. Steam release announced for 8 Apr 2026 ([PCGamesN](https://www.pcgamesn.com/lay-of-the-land/minecraft-like-game-steam-release-date), [80.lv](https://80.lv/articles/check-out-this-minecraft-style-game-with-combat-building-farming)). | Solo can work if you allow about 4-5 years and keep a public devlog [opinion]. |
| **Everwind** | Developer Enjoy Studio, published by Bohemia Interactive, funded on Kickstarter in 2025. Early access 17 Mar 2026 at $24.99; solo or co-op up to 4 players; dedicated servers promised on the roadmap with no date ([PCGamesN](https://www.pcgamesn.com/everwind/early-access-launch)). | Listen-server co-op without dedicated servers is acceptable at early-access launch. |

The voxel survival market looks crowded in 2026 [opinion]; one example listing: [Steam](https://store.steampowered.com/app/4428380).

### Hytale in detail

- **Two engines.** The legacy engine (C#/Java, PC only) was "quite advanced" three to four years before Nov 2025 and is the one shown in the trailer. The C++ cross-platform engine had been in development for about three years and was "significantly behind in terms of gameplay". The studio estimated two more years before it could reach early access ([Hytale blog](https://hytale.com/news/2025/11/hytale-is-saved)).
- **Why legacy won.** It was playable, and it let the team "build a game rather than an engine". Cross-platform support was pushed to later. More than 30 former developers were rehired ([Hytale blog](https://hytale.com/news/2025/11/hytale-is-saved), [VGChartz](https://www.vgchartz.com/article/466295/hytale-is-back-as-founder-acquires-the-rights-from-riot-games/)).
- **Update cadence.** Weekly pre-releases, with a stable update every 2-6 weeks ([PCGamesN](https://www.pcgamesn.com/hytale/roadmap)). By Dec 2026 it had reached Update 8, with an Update 9 pre-release the same day ([Hytale news](https://hytale.com/news)).
- **Moving block grids (Update 8, 10 Dec 2026).** "Modders can now create extra bounded chunk grids on the server and attach them to entities." Modders built flying ships, drifting islands and a dungeon with legs. The update also fixed jittery player movement when walking off small ledges on moving grids. The developers called the update "a bit lighter"; its headline feature was a rowable wooden boat ([Hytale Update 8](https://hytale.com/news/2026/12/update-8-patch-notes)).
- **Why this matters for Tessera.** Hytale's bounded chunk grids attached to entities are the same idea as Tessera's voxel bodies. The jitter fix shows that standing on moving grids is a real problem (see M0 spike 3).

## Scope lessons for a solo developer or small team

- **The engine-instead-of-game trap.** Luanti core developer rubenwardy spent about 5 years mostly on engine code for his game RVWP and lost interest in the game. His advice: "if you want to make a game, make a game". If you must build an engine, have "a team and a limited scope" with a specific game in mind ([blog](https://blog.rubenwardy.com/2023/07/14/make-games-not-game-engines/); see also [Write Games, Not Engines](https://geometrian.com/projects/blog/write_games_not_engines.html)). Teardown is the exception. For Tessera: build only the off-grid voxel core, and use existing libraries for the rest [opinion].
- **Prove the risky tech first, then find the fun.** Teardown's first gameplay ideas failed after the tech already worked ([SE Daily](https://softwareengineeringdaily.com/wp-content/uploads/2024/12/SED1772-Teardown.txt)).
- **No ground-up rewrite before early access.** Hytale and Cube World both lost years this way. Refactor in place instead [opinion].
- **Ship and talk early.** Minecraft was sold while still in development. Vintage Story went on sale about 6 months after standalone work began. Cube World's silence earned it a vaporware reputation.
- **Modding timing.** Make internal content data-driven from day one. Vintage Story's JSON content with patching is the model ([wiki](https://wiki.vintagestory.at/index.php/Modding:Mod_Types)). Delay a stable public code API until after early access; Veloren's WASM plugins are still marked experimental ([Veloren book](https://book.veloren.net/contributors/developers/codebase-structure.html)).
- **Expect early access to last years.** Enshrouded: about 2.75 years. Vintage Story: still updating ten years in.

## Skeleton architecture

The proposed layout is modelled on Veloren's crate split. Veloren has `common`, `world`, `server` and `client` as headless libraries, with the frontends `voxygen` and `server-cli` on top ([Veloren book](https://book.veloren.net/contributors/developers/codebase-structure.html)). Proposed layout for Tessera [opinion]:

```
common/     math, voxel storage, registry, components, protocol, shared simulation
world/      worldgen as a pure function f(seed, coords); headless and testable
server/     authoritative simulation library (also runs in-process for singleplayer)
client/     headless client library: prediction, chunk cache
frontend/   renderer, meshing jobs, input and camera, UI, audio
server-cli/ dedicated server binary (can ship later)
content/    data: materials, blocks, shapes, items, recipes, schematics
tools/      asset pipeline, schematic import and export, benchmarks
```

| Concern | Recommendation | Evidence |
|---|---|---|
| Client/server | Split even in singleplayer. | Minecraft 1.3 retrofit ([minecraft.wiki](https://minecraft.wiki/w/Java_Edition_1.3.1/Development_versions)). Luanti has server, client and main-menu components, each C++ with a Lua API ([docs](https://docs.luanti.org/for-engine-devs/structure/)). Cubyz runs an authoritative server for singleplayer too ([DeepWiki](https://deepwiki.com/PixelGuys/Cubyz) [community]). |
| ECS | Use ECS for entities, including voxel bodies. Keep terrain voxels in dedicated chunk storage outside the ECS [opinion]. | Veloren uses `specs` ([Veloren book](https://book.veloren.net/contributors/developers/ecs.html)). |
| Chunks | One chunk unit for storage, networking and meshing. Separate "loaded" from "active" (simulated). | Luanti: 16³ mapblocks, loaded vs active blocks ([API](https://api.luanti.org/map-terminology-and-coordinates/)). Cubyz (written in Zig): 3D chunks with LOD and no height or depth limit ([GitHub](https://github.com/pixelguys/cubyz)). |
| Off-grid model | Two tiers: (a) terrain grid with optional sub-voxel detail per cell; (b) voxel bodies, each an independent grid with a transform, for rotated or offset builds and contraptions [opinion]. | Vintage Story 16³ chisel ([wiki](https://wiki.vintagestory.at/Copper_Chisel)); Teardown per-object grids ([SE Daily](https://softwareengineeringdaily.com/wp-content/uploads/2024/12/SED1772-Teardown.txt)); Hytale bounded chunk grids ([Update 8](https://hytale.com/news/2026/12/update-8-patch-notes)). |
| Jobs | Mesh and generate on a thread pool; upload results on the main thread. Make worldgen deterministic so it can be tested [opinion]. | |
| Registry | Namespaced string IDs (`game:oak_log`) defined in data files, with per-save numeric palettes. Allow JSON patching [opinion]. | Vintage Story mod types ([wiki](https://wiki.vintagestory.at/index.php/Modding:Mod_Types)). |
| Save versioning | A data version in every region or chunk, plus a chain of migrations. | Mojang's DataFixerUpper: a Schema per version plus DataFix rewrite rules ([GitHub](https://github.com/Mojang/DataFixerUpper)). |
| Physics and character | Swept-AABB character controller against the terrain grid. A physics library for body-vs-body contacts [opinion]. | Teardown's developer found voxel-to-voxel collision "much easier than I thought" ([SE Daily](https://softwareengineeringdaily.com/wp-content/uploads/2024/12/SED1772-Teardown.txt)). |
| Testing and CI | Headless server tests, golden tests for worldgen, save-migration round trips, meshing benchmarks [opinion]. | |

## Milestone ladder

The whole ladder is a proposal [opinion].

### M0: tech spikes

Each spike takes 1-3 weeks, uses throwaway code and ends with a keep-or-kill decision.

| # | Spike | Question it answers |
|---|---|---|
| 1 | Data model | Can terrain, sub-voxels and free-transform bodies coexist within memory and meshing budgets? This decides the resolution, for example 1 m blocks with 1/16 detail versus uniform 10-25 cm voxels. |
| 2 | Placement UX | Can a player reliably place, snap and rotate pieces onto rotated bodies? |
| 3 | Character on bodies | Can you walk and stand on a rotated or moving grid without jitter? |
| 4 | Contraption | Can a block group detach, move kinematically (bearing or rail) and merge back without corrupting data? |
| 5 | Replication | With 2 clients on localhost and a moving body, what is the bandwidth, and is there desync? |
| 6 | Schematic round trip | Can you capture a region including bodies, show it as a ghost and paste it (a light version of Litematica)? |
| 7 | Throughput | How many chunks per second can be meshed on minimum-spec hardware? |

### M1: skeleton

Crate layout, integrated server, data-driven registry, chunk streaming, save format v1 with a migration hook, CI, debug overlay.

*Not yet:* survival, mobs, crafting UI, mod API, LOD, dedicated server.

### M2: vertical slice

One biome and a 30-40 minute loop: gather, craft, then build a rounded structure. One power source, 1-2 kinetic machines and one contraption (a drawbridge or windmill). Schematic save with ghost placement. One night-time threat. Playtest with 5-10 outsiders.

*Not yet:* printer automation, multiple biomes, public modding, Steam marketing push.

### M3: early-alpha loop

2-3 biomes and tiered progression. A schematic "printer" that uses up inventory. Listen-server co-op for 2-4 players. A save migration proven across 2 versions. Supporter or closed builds, following the Lay of the Land model, with a regular devlog.

*Not yet:* dedicated hosting, stable mod API, consoles, MMO features, far LOD.

## Top risks and mitigations

The mitigations are recommendations [opinion].

| Risk | Evidence | Mitigation |
|---|---|---|
| Engine trap and scope creep | rubenwardy's RVWP ([blog](https://blog.rubenwardy.com/2023/07/14/make-games-not-game-engines/)) | Build only the voxel core. Timebox spikes. The M2 slice is the gate. |
| Off-grid complexity (two coordinate spaces, overlapping grids) | Hytale's jitter fix on moving grids ([Update 8](https://hytale.com/news/2026/12/update-8-patch-notes)) | Default to 24 discrete rotations with sub-voxel offsets. Free transforms are opt-in. Bodies are rigid. |
| Contraption physics or network desync | | Server-authoritative, kinematic motion along a defined path (as Create does), not full dynamic physics. |
| Memory and performance at fine resolution | Vintage Story chisel ([wiki](https://wiki.vintagestory.at/Copper_Chisel)) | Palette or sparse storage. Sub-voxel detail only where players chisel. |
| Save-format churn | Minecraft's DataFixerUpper ([GitHub](https://github.com/Mojang/DataFixerUpper)) | Data version from M1, migration tests and a stated "alpha worlds may break" policy. |
| Rewrite temptation | Hytale ([blog](https://hytale.com/news/2025/11/hytale-is-saved)), Cube World ([Wikipedia](https://en.wikipedia.org/wiki/Cube_World)) | Incremental refactors only. |
| Fun not found | Teardown ([SE Daily](https://softwareengineeringdaily.com/wp-content/uploads/2024/12/SED1772-Teardown.txt)), Cube World's reception | External playtests from M2; measure session length. |
| Community silence | Cube World | A regular devlog cadence. |
| Mod API locked in too early | Veloren's plugins still experimental ([book](https://book.veloren.net/contributors/developers/codebase-structure.html)) | Data-driven internally; public API stays unstable until after early access. |
| Crowded 2026 market | Everwind, Enshrouded, Hytale and others | Make rounded building plus Create-style automation the headline, and show it in the first seconds of the trailer. |

## Open questions and unverified claims

Research gaps:

- **Cubyz singleplayer server.** That Cubyz runs an authoritative server in singleplayer comes only from DeepWiki, an AI-generated secondary source [community]. The Cubyz README does not say.
- **Lay of the Land release.** The 8 Apr 2026 Steam date comes from a Feb 2026 announcement. Whether it shipped on that date, and whether as early access or 1.0, was not confirmed [unverified].
- **Enshrouded's original 1.0 target.** An earlier spring 2026 target for 1.0 is not stated in the cited articles. Only the Xbox delay to spring 2027 is confirmed [unverified].
- **Cube World Omega beta.** The developer's patch notes are tagged "beta" from 6 Oct 2026. Only Wikipedia calls it a *closed* beta [unverified].
- **Veloren's latest version.** 0.17 (Dec 2024) was the latest release found. A newer release by Dec 2026 was not checked [unverified].
- **Vintage Story on Steam.** The official store page sells through its own site, Humble and itch.io and does not mention Steam. No source was found that says outright that it is not on Steam [unverified].
- **Hytale's original reveal date** was not confirmed (low priority).

Design questions for Tessera, to be settled by the M0 spikes:

- Voxel resolution: 1 m blocks with 1/16 sub-voxel detail, or uniform 10-25 cm voxels (spike 1)?
- Are discrete rotations plus sub-voxel offsets enough, or do players need fully free transforms (spike 2)?
- Is listen-server co-op enough for early access, with dedicated servers later (spike 5, M3)?

## See also

- [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md): voxel worlds beyond the unit-cube grid
- [02-platform-and-backend.md](02-platform-and-backend.md): engine, platform and backend options
- [03-tooling-inspiration.md](03-tooling-inspiration.md): building and automation tooling (Create, Litematica, editors, other games)
- [05-runtime-memory-and-lod.md](05-runtime-memory-and-lod.md): runtime memory, chunk streaming, rendering and far LOD
- [06-world-storage.md](06-world-storage.md): on-disk world size and persistence
- [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md): coordinates, determinism, performance budgets and profiling
- [README.md](README.md): index and tag conventions

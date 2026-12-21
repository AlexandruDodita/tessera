# Building and automation tooling inspiration

*Researched 2026-12-21 (light research). Confidence tags: see [README](README.md#conventions).*

This doc covers the building and automation tools Tessera draws on: the Create mod, Litematica and its Printer, Minecraft editor and placement mods, and building systems in other games. For each one it records what the tool does and what an off-grid version could look like, then sorts the ideas into "shape the engine now" and "can wait".

**Main finding.** Many of the best Minecraft building mods work around one limit: Minecraft has a single global block grid. Create contraptions, Valkyrien Skies and Sable each rebuild "a group of blocks with its own position and rotation". Litematica and its Printer rebuild blueprints on the client, and servers then treat them as cheats. An engine built from the start around many voxel grids, each with its own transform, plus one shared structure format, gets most of these tools cheaply [opinion].

How to read this doc:

- "Tessera take" entries are recommendations, not facts. Treat them all as [opinion].
- Game mechanics cite each game's main reference wiki (minecraft.wiki, the wiki.gg wikis, the Vintage Story and Facepunch wikis) without a tag. Claims backed only by fandom wikis, third-party guides, press listings or forums carry [community].
- Minecraft now uses year-based version numbers. Java Edition 26.1 (released 2026-03-24) was the first release in the "year.drop.hotfix" format announced in December 2025 ([minecraft.wiki](https://minecraft.wiki/w/Java_Edition_26.1)). Mod pages that list "26.x" mean these versions.

## Key takeaways for Tessera

- **Build a grid-of-grids engine from day one.** Terrain is one static grid, and any number of structure grids can sit at any position and rotation. Minecraft needed Create contraption entities, Valkyrien Skies 2 (still beta, newest supported version 1.20.1) and Sable to fake this. It is hard to retrofit [opinion].
- **Use one serialisable structure format** for blueprints, contraptions, world-gen pieces, copy/paste, tutorials and network sync. It must hold nested grids and joints; that is the lesson from the Space Engineers projector [opinion].
- **Send every edit through one server-authoritative, undoable transaction** with hooks for reach, rate and material rules. That makes a Litematica-style printer a legitimate feature instead of a ban risk: both Litematica and the Printer warn about bans, and servers run AntiLitematica [opinion].
- **Make blueprint projection first-party and core**: ghost view with per-voxel differences, layer slicing, a material list checked against nearby storage, and Easy Place. The auto-printer, Schematicannon-style builder or projector is a progression unlock that uses up items [opinion].
- **Separate shape from material and fix the sub-voxel resolution early** (FramedBlocks, Vintage Story's 16×16×16 chisel grid). This is the cheapest route to rounder builds, and the resolution drives storage, meshing, collision and network traffic [opinion].
- **Give off-grid placement its own UX in the vertical slice**: a transform gizmo (Axiom), snap points (Valheim), an orientation preview (Tweakeroo) and radial/polar arrays (Effortless Building) [opinion].
- **Use one generic connection graph** for rotation, power and items, with ports in each grid's local frame and links between grids at any angle. Cross-grid links are a known pain point: Create Aeronautics was still fixing a cogwheel that would not connect diagonally in April 2026 [opinion].
- **Defer content-heavy systems**: trains, logistics, structural integrity, Ponder-style tutorials, and WorldEdit/Axiom-style power tools (creative mode or mods) [opinion].

## Create

### Version status (checked 2026-12-21)

| Item | Status | Source |
|---|---|---|
| Latest Create | 6.0.10 for Minecraft 1.21.1 (NeoForge), published about 7 months before the check. The 1.20.1 line stops at 6.0.8. | [Modrinth versions](https://modrinth.com/mod/create/versions) |
| Create 6.0 "Post Production" | Released about 28 Feb 2025 | [createmod.com](https://createmod.com/news/create-6-released), [6.0 changelog](https://wiki.createmod.net/users/changelogs/6.0.0) |

Modrinth shows only relative dates ("7 months ago"), so publish dates are approximate.

### Kinetics and stress

- **What it does:** rotation travels through shafts and gears. Machines draw Stress Units (SU), scaled by RPM. If total draw exceeds generation, the whole network stops. Goggles or a Stressometer show the numbers ([Create fandom wiki](https://create.fandom.com/wiki/Kinetic_Stress)) [community].
- **Why it matters:** power is physical and visible, and it all comes down to one budget number.
- **Tessera take:** a graph of nodes with connection ports defined in each grid's local frame, with links allowed between grids at any angle. Create Aeronautics v1.1.0 (2026-04-22) fixed "the Swivel Bearing cogwheel not connecting diagonally" ([Aeronautics changelog](https://aeronautics-landing.vercel.app/)), which shows how awkward this is to bolt on later. Build the graph system on day one; machine content comes later.

### Contraptions

- **What it does:** Super Glue or a chassis gathers blocks that then move as one unit on bearings, pistons, gantries or minecarts. Drills, harvesters and deployers keep working while moving ([third-party docs mirror](https://mintlify.wiki/Creators-of-Create/Create/concepts/contraptions/assembly), [FTB wiki](https://ftb.fandom.com/wiki/Create)) [community].
- **Why it matters:** it is Create's signature "wow".
- **Tessera take:** "detach these voxels into their own grid with a transform" becomes a native engine primitive. Architecture on day one; contraption content after the core loop. See [Moving sub-grids in Minecraft](#moving-sub-grids-in-minecraft-how-mods-fake-them).

### Trains

- **What it does:** curved track, named stations, schedules with at least two stops, and signals that split track into sections ([Create fandom wiki](https://create.fandom.com/wiki/Train)) [community]. Since 6.0, schedules can also move packages [unverified].
- **Tessera take:** track as splines, trains as moving grids. Later.

### Schematic and Quill, Schematic Table, Schematicannon

- **What they do:** the Quill selects two corners and saves an .nbt file ([Create fandom wiki](https://create.fandom.com/wiki/Schematic_And_Quill)) [community]. The Schematicannon pulls blocks from neighbouring inventories and burns gunpowder per block. It has 4 replace modes, a "skip missing blocks" option and tile-entity protection, and prints a material list into a book ([Create GitHub wiki](https://github.com/Creators-of-Create/Create/wiki/Printing-a-Schematic)).
- **Why it matters:** the whole blueprint loop happens inside the survival economy.
- **Tessera take:** a blueprint item, plus a builder machine that uses fuel and items and has replace policies. The quill and ghost view are core; the cannon comes mid-game.

### Wrench, Goggles and Ponder

- **What they do:** Ponder plays an animated in-world tutorial when you hold W on an item. It became a standalone library in 6.0 ([Modrinth](https://modrinth.com/mod/create-ponder)).
- **Tessera take:** tutorial scenes are scripted playback of saved structures, so they are nearly free once the structure format exists. A wrench/goggles-style inspect tool belongs in the vertical slice; Ponder-style tutorials come later.

### Logistics

- Deployers, mechanical arms and filters. 6.0 added packagers, frogports, stock tickers and factory gauges ([6.0 changelog](https://wiki.createmod.net/users/changelogs/6.0.0)).
- **Tessera take:** later.

### The "vanilla-plus" feel

- No primary design statement from the Create team was found. The usual community explanation is visible moving parts, vanilla-style art, and no invisible energy units [unverified].

## Moving sub-grids in Minecraft: how mods fake them

Each row below is a separate mod (often a whole library) that adds what Tessera should have natively: a group of voxels with its own transform.

| Approach | What it is | Status (checked 2026-12-21) | Source |
|---|---|---|---|
| Create contraptions | Glued blocks moved as one unit by bearings, pistons, gantries, minecarts | Part of Create | See [Contraptions](#contraptions) |
| Valkyrien Skies 2 | Physics ships made of blocks | Page says "in BETA" and "generally stable". Minecraft 1.12.2, 1.16.5, 1.18.2, 1.19.2 and 1.20.1, on Fabric and Forge. Last updated about 8 months before the check. | [Modrinth](https://modrinth.com/mod/valkyrien-skies) |
| Sable | Library mod adding physics "sub-levels": moving regions of blocks, block entities and entities that stay interactive while assembled. Physics pipeline built on the Rapier engine (Rust). Adds no survival content. | Minecraft 1.21.1, Fabric and NeoForge | [Modrinth](https://modrinth.com/mod/sable) |
| Create Aeronautics | Community Create addon for flying contraptions powered by Create rotation. MIT licence, not affiliated with the Create team. | Initial release v1.0.2 on 2026-04-17; v1.2.1 (2026-04-28) is the latest listed. Minecraft 1.21.1 NeoForge, Create 6.0.10. | [Landing page and changelog](https://aeronautics-landing.vercel.app/) |

The raw research said Create Simulated and Aeronautics build on Sable. Neither the Sable page nor the Aeronautics page says so. The Aeronautics page links a GitHub repo called "Simulated-Project", and Sable's Discord link uses the name "createaeronautics", which hints at a connection [unverified].

## Blueprints, projection and printing

### Litematica

- Client-side mod. Modrinth lists Minecraft 1.12.x through 26.4.x, on Fabric, Forge, LiteLoader, Ornithe and Rift ([Modrinth](https://modrinth.com/mod/litematica)).
- Features ([guide](https://www.digitalcitizen.life/how-to-use-litematica-in-minecraft/), [PunchList](https://modrinth.com/mod/punchlist)) [community]:
  - schematic placements, sub-regions and an area editor
  - render layers (Page Up/Down)
  - a verifier (M+V) that lists missing, wrong-block, wrong-state and extra blocks
  - a material list showing needed, missing and in-inventory counts
  - Easy Place

### Litematica Printer

- Automatically places the correct blocks around you. Speed and range are set in Litematica's own settings ([Modrinth](https://modrinth.com/mod/litematica-printer)).
- It skips blocks it cannot place reliably: grindstones, skulls on the ground, signs, glow lichen, vines, and entities such as item frames and armor stands. The page says it skips them "instead of placing them wrong" (same source).
- Minecraft 1.17.x through 26.4.x, Fabric, client-side (same source).
- **Lesson for Tessera:** auto-placement fails on pieces with tricky orientation or attachment rules. Off-grid placement has many more of these, so placement rules should be data that the printer and Easy Place can read [opinion].

### How servers treat them

- Litematica's page warns: "The Easy Place mode feature may get you banned on some servers!" ([Modrinth](https://modrinth.com/mod/litematica)). The Printer's page warns that using it on a server "may be against the rules and could get you banned!" ([Modrinth](https://modrinth.com/mod/litematica-printer)).
- Servers run [AntiLitematica](https://hangar.papermc.io/LinQingDev_/AntiLitematica), which enforces raytrace (you must look at what you place) and analyses placement vectors.
- The alternative mod [Buildprint](https://www.curseforge.com/minecraft/mc-mods/buildprint) turns the printer and Easy Place off on servers by default.

### Tessera take

Make all of this first-party and server-authoritative:

- a shared projection object, with colour-coded per-voxel differences and layer slicing
- a material list checked against nearby storage
- Easy Place: clicking a ghost voxel places the right item in the right orientation. This matters more off-grid, because precise rotated placement by hand is painful.
- Printer: an unlockable tool or drone that places within reach, at a server-limited rate, using up inventory

Ghost view, verifier, material list and Easy Place are core. The auto-printer is a progression unlock.

### Blueprint systems compared

| System | Capture | Build | Rules and limits | Source |
|---|---|---|---|---|
| Create Schematicannon | Quill: two corners, saved as .nbt | Cannon pulls items from adjacent inventories, uses gunpowder per block | 4 replace modes, skip missing blocks, tile-entity protection, material list book | [Create GitHub wiki](https://github.com/Creators-of-Create/Create/wiki/Printing-a-Schematic) |
| Litematica + Printer | Client-side schematic | Ghost blocks; Printer auto-places around the player | Client-only; ban risk on servers | [Litematica](https://modrinth.com/mod/litematica), [Printer](https://modrinth.com/mod/litematica-printer) |
| Minecraft structure blocks | Save and load NBT | Place saved structure; jigsaw blocks assemble structures during world generation | Max 48×48×48 in Java (32 per axis before 1.16), 64×384×64 in Bedrock | [Structure block](https://minecraft.wiki/w/Structure_Block), [Jigsaw block](https://minecraft.wiki/w/Jigsaw_block), [MCreator](https://mcreator.net/node/94267) |
| Space Engineers projector | Hologram blueprint | Players or welders build it block by block from components | Blueprint grid size must match the projector's; "show buildable blocks only" option ([wiki.gg](https://spaceengineers.wiki.gg/wiki/Version/01.058)). Sub-grids on rotors and pistons need their first block placed by hand ([Steam](https://steamcommunity.com/app/244850/discussions/0/3781373213475341182)) [community]. | as cited |
| Satisfactory Blueprint Designer | Build inside a bounded volume, then save | Place copies | Mk.1 unlocks at Tier 4, Mk.2 at Tier 6, Mk.3 at Tier 9. Mk.2 and Mk.3 came with 1.0. Sizes: see open questions. | [wiki.gg](https://satisfactory.wiki.gg/wiki/Blueprint_Designer), [Prima](https://primagames.com/tips/how-to-use-the-blueprint-designer-in-satisfactory) |
| Enshrouded | None confirmed | n/a | Save-and-share blueprints are a player request; not confirmed shipped [unverified] | [Feature board](https://enshrouded.featureupvote.com/suggestions/524261/building-blueprints-custom-blueprints) |

Lessons for Tessera [opinion]:

- The Space Engineers projector is the closest match to the target. **Printer + projector = a projector block that builds by using up items.**
- The blueprint format must hold nested grids and joints, or blueprints of contraptions break.
- Blueprint size can be gated by progression, as in Satisfactory.
- In Minecraft, structure blocks, jigsaw world generation and Create schematics all work with saved NBT structure files (see the sources above). Tessera should go further and use one format for blueprints, world generation and contraptions.

## Editors and placement helpers

| Tool | What it does | Tessera take [opinion] | When [opinion] |
|---|---|---|---|
| WorldEdit / FAWE | Selections; clipboard copy, paste, rotate and stack; brushes; masks (space means intersection, comma means union); patterns; undo ([EngineHub masks](https://worldedit.enginehub.org/en/latest/usage/general/masks/), [FAWE](https://modrinth.com/plugin/fastasyncworldedit)) | Design the edit API as region + mask predicate + pattern generator inside an undoable transaction. Selections become oriented volumes in a grid's local frame. Also a good modding API. | Creative/admin tools later |
| Axiom | Painting, sculpting, heightmaps, terrain manipulation, magic and cuboid selection with boolean logic ([Modrinth](https://modrinth.com/plugin/axiom)). Stamp tool with rotation gizmo, lasso select, server-shared blueprint browser ([changelog](https://modrinth.com/mod/axiom/changelog?page=2)). | **The gizmo is the core survival UX** for placing rotated grids and blueprints. | Gizmo early; sculpt tools for creative later |
| Building Gadgets | Building, Exchanging, Copy-Paste, Destruction and Template Manager gadgets that run on Forge Energy; available for 1.21.1 and 26.1.2 ([9minecraft](https://www.9minecraft.net/building-gadgets-mod/wiki/), [CurseForge](https://www.curseforge.com/minecraft/mc-mods/building-gadgets)) | A mid-game tier of energy-limited tools | Later |
| Effortless Building | Line, Wall, Floor and Diagonal modes; mirror, radial mirror and array; uses inventory blocks in survival. The Sophisticated fork has 15 modes and tiered reach upgrades ([CurseForge](https://www.curseforge.com/projects/302113), [fork](https://www.curseforge.com/minecraft/mc-mods/effortlessbuilding-sophisticated)) | Shape modes in any grid's local frame. **A radial/polar array is a natural fit for rounder builds.** | Early |
| Tweakeroo flexible/accurate placement | A 5-way overlay that picks the placed block's facing or offset ([dev gist](https://gist.github.com/maruohon/0fcfa9b5a6900f174bc2503ef2c63444), a 1.12-era doc) | An orientation preview on every placement | Early |
| Debug stick | Cycles a block's state properties (hit to pick a property, use to cycle its values). Java only, obtainable only with commands, unusable in Survival or Adventure ([minecraft.wiki](https://minecraft.wiki/w/Debug_Stick)) | A survival-legal "wrench" that edits voxel state directly | Early (with inspect tool) |

Axiom licensing and versions:

- Licensed "ARR" (all rights reserved). Free to use in singleplayer, localhost servers or plot-based servers. Professional builders are asked to buy a commercial licence, which adds multiplayer support, custom server APIs and automatic history persistence ([Modrinth](https://modrinth.com/plugin/axiom)).
- Modrinth lists Minecraft versions up to 26.4 (checked 2026-12-21). An older build, 5.1.0 for 1.21.4, is dated 7 Oct 2025 ([CurseForge file](https://www.curseforge.com/minecraft/mc-mods/axiomtool/files/7076962)).

## Finer-than-block detail

| Approach | How it works | Tessera take [opinion] |
|---|---|---|
| Chisels & Bits (Minecraft mod) | Still updated: 1.21.10/1.21.11 builds in Feb 2026 ([CurseForge](https://www.curseforge.com/minecraft/mc-mods/chisels-bits/files/7657370)) | See Vintage Story row |
| FramedBlocks (Minecraft mod) | 60+ shapes (slopes, arches, prisms) that take on the texture of any block. A collapsible block lets you set each corner's height with a hammer ([guide](https://craftdownunder.co/guides/mods/framedblocks)) [community] | Store **shape and material separately**, plus corner-height data. The cheapest route to rounder builds. A core data-model decision. |
| Vintage Story chisel | Each block splits into a 16×16×16 sub-voxel grid. Needs the "Microblock chiseling" world setting ("stonewood" for stone and wood blocks, "all" for cubic blocks), a chisel in the main hand and a hammer in the off hand. Chisels have durability tiers (copper 600 to steel 5000). In survival, chiselled blocks cannot be copied. Wiki last verified for version 1.20.11 ([Chisel](https://wiki.vintagestory.at/index.php/Chisel), [Copper Chisel](https://wiki.vintagestory.at/Copper_Chisel)). | Fix the sub-voxel resolution early: it drives storage, meshing, collision and network traffic. Decide whether sub-voxel builds can be blueprinted in survival. |

## Building systems in other games

| Game | Mechanic | Tessera take [opinion] |
|---|---|---|
| Valheim | Stability colours from blue to red, based on distance from a grounded piece; snap points; Shift turns snapping off ([Mobalytics](https://mobalytics.gg/gamebase/guides/valheim-general-building-guide), [Sportskeeda](https://www.sportskeeda.com/esports/understanding-structural-integrity-valheim)) [community] | **Snap points are how off-grid pieces and grids attach to each other.** Structural integrity is optional and can come later. |
| Enshrouded | Voxel building where terrain can be reshaped; building blocks are crafted 100 at a time ([PCInvasion](https://www.pcinvasion.com/?p=413835), [Dot Esports](https://dotesports.com/enshrouded/news/all-building-blocks-in-enshrouded)) [community] | Closest genre neighbour; blueprints not confirmed (see table above) |
| Rust | The building plan places cheap "twig" pieces; the hammer upgrades their material; the tool cupboard grants building privilege and stops decay ([building plan](https://wiki.facepunch.com/rust/item/building.planner), [tool cupboard](https://wiki.facepunch.com/rust/The_Tool_Cupboard)) | "Place the shape now, pay for the material later" fits the ghost-to-built workflow. Claims for multiplayer. |
| Space Engineers, Satisfactory | Blueprint projection and bounded blueprint capture | See [Blueprint systems compared](#blueprint-systems-compared) |
| Fortnite | Not researched | n/a |

## Priorities for Tessera

Everything in this section is [opinion].

### A. Build into the architecture now (hard to retrofit)

1. **Grid-of-grids.** Terrain is one static grid. Any number of structure grids sit at any position and rotation, with axis-aligned cells inside each grid. Raycasting, collision, meshing, lighting, networking and saves must all work across grids.
2. **One serialisable structure format.** It holds a palette, per-voxel state, sub-voxel data, nested grids with joints, an anchor, snap points and metadata. Blueprints, contraptions, world generation, copy/paste, tutorials and network sync all use it.
3. **Clear transform rules for oriented voxel state**, so rotating or mirroring a blueprint or contraption is always correct.
4. **Shape × material separation** plus a fixed sub-voxel resolution.
5. **One pipeline for every edit: a server-authoritative, undoable transaction.** Hand placement, Easy Place, printer, cannon, WorldEdit-style operations and contraption assembly all go through it, with hooks for reach, rate and material rules. This builds anti-cheat into the printer.
6. **A generic connection-graph system** (rotation, power, items) with ports in each grid's local frame, links between grids, and networks that keep working while their grid moves.

### B. Early (vertical slice)

- Ghost projection with colour-coded differences, layer slicing, material list and Easy Place
- Transform gizmo and snap points
- Line/wall/floor, mirror, radial and array modes
- A wrench/goggles-style inspect tool
- Blueprint quill

### C. Later

- Printer, Schematicannon and projector-welding builders
- Contraption content (bearings, pistons)
- Trains on splines
- Logistics
- Structural integrity
- Ponder-style tutorials
- Blueprint sharing and browser

### D. Creative mode or mod territory

- WorldEdit-style masks, patterns and brushes
- Axiom-style sculpting and heightmap tools
- Scripting

## Open questions and unverified claims

Unverified or weakly sourced:

- **Create Aeronautics/Simulated depends on Sable.** Neither project page says so; only indirect hints (repo and Discord names) [unverified].
- **Create's "vanilla-plus" design intent.** No primary statement from the Create team found [unverified].
- **Train schedules moving packages since 6.0.** Not tied to a specific source [unverified].
- **Enshrouded blueprints.** Still listed only as a player request in the raw research. The feature board refused automated access on 2026-12-21, so the current status could not be rechecked [unverified].
- **Satisfactory Blueprint Designer sizes.** The wiki contradicts itself: its intro gives 32 m, 40 m and 48 m cubes for Mk.1, Mk.2 and Mk.3, while its dimension section gives 40×40 m, 48×48 m and 56×56 m footprints with heights of 34, 42 and 50 m ([wiki.gg](https://satisfactory.wiki.gg/wiki/Blueprint_Designer)). Possibly buildable volume versus outer footprint [unverified].
- **Space Engineers sub-grid rule** (first block on rotors and pistons placed by hand) comes from a Steam discussion [community].
- **Fortnite.** Fast placement of coarse pieces plus edit templates, from general knowledge only [unverified].
- **Dates from Modrinth** are relative ("7 months ago") and therefore approximate.

Open design questions for Tessera:

- What sub-voxel resolution (if any) do we fix, and can sub-voxel builds be blueprinted and printed in survival? (Vintage Story says no to copying.)
- How do snap points, the transform gizmo and Easy Place interact when placing a rotated piece onto another grid?
- What rate and reach limits make a server-authoritative printer feel useful but not trivialise building?
- How are joints (bearings, pistons, rotors) stored in a blueprint, and what happens when a blueprint of a contraption is projected?

## See also

- [01-off-grid-voxel-tech.md](01-off-grid-voxel-tech.md): voxel worlds beyond the unit-cube grid (grid-of-grids, sub-voxels, rounder shapes)
- [02-platform-and-backend.md](02-platform-and-backend.md): engine, platform and backend options
- [04-scope-and-skeleton.md](04-scope-and-skeleton.md): scope lessons, skeleton architecture, milestone ladder and risks (where the A/B/C/D priorities above should land)
- [05-runtime-memory-and-lod.md](05-runtime-memory-and-lod.md): runtime memory, chunk streaming, rendering and far LOD (being written)
- [06-world-storage.md](06-world-storage.md): on-disk world size and persistence, including how structure grids and sub-voxel data are saved (being written)
- [07-precision-determinism-budgets.md](07-precision-determinism-budgets.md): coordinates, determinism, performance budgets and profiling (being written)
- [README.md](README.md): index and tag conventions

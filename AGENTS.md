# Sea Power Dynamic RCS (`SP_DynamicRCS`) — AI Agent Knowledge Base & Rules

> **Auto-Loaded Workspace Entry Point**: Read this file first in every session. Follow the routing table below to read only the specific `docs/kb/` document needed for the current task, plus [TASK_DYNAMIC_RCS.md](file:///G:/Project/SP_DynamicRCS/TASK_DYNAMIC_RCS.md) before writing or modifying any C# code.

## 1. Project Identity & Core Vision ("Why We Made This Mod")
- **Mod**: `Sea Power Dynamic RCS` (`DynamicRcsMod.dll` / `SP_DynamicRCS`, standalone BepInEx + Anchor Chain plugin)
- **Target Game**: *Sea Power: Naval Combat in the Missile Age* (`Seapower-Scripts.dll`, Unity 2022.3 Mono, .NET Standard 2.1, BepInEx 5.4.21, Harmony 2.2, Anchor Chain Workshop ID `3380210757`)
- **Why This Mod Exists**:
  - Vanilla *Sea Power* freezes each unit's `_sensorData._maxRCS` and `_minRCS` at spawn time from static `.ini` files.
  - Equipping an F-35 in "Beast Mode" (external wing pylons, 2,000 lb JDAMs, wingtip Sidewinders) or a 4th-generation fighter with external fuel tanks and pods only changes `_loadoutMass` in vanilla—it has **zero effect on RCS**, letting loaded stealth aircraft fly right inside SAM rings at clean-stealth detection ranges.
  - Vanilla also calculates target reflection using a single 1D yaw angle (`Vector3.Angle`), ignores roll/belly/dorsal wing-planform flashes and tail-aspect exhaust/cavity returns, forces Fire Control Radars (`Targeting`) to bypass aspect via `_maxRCS` (`SensorSystemRadar.GetRangeInternal`), and ignores weapon-bay door openings and missile motor-burn plumes.
  - `SP_DynamicRCS` solves these realism gaps at runtime with **zero `.ini` file overrides**, operating across Vanilla and Workshop mods out of the box while remaining cleanly interoperable with *Pacific 2027* (`BandRcsPatch`), *ExtendedGuidance*, and *CecMod*.

## 2. Non-Negotiable Rules (HARD GATES)

1. **Strict Real-World Physics & Capability First**:
   - Every platform, external store, pylon/rack dihedral cavity, internal weapon bay, missile plume, and ship RCS behavior **must** reflect verified real-world electromagnetic scattering physics and military doctrine.
   - Never apply arbitrary arcade multipliers or unverified numbers; ground every RCS model choice in real-world physics and verified game `.ini` / `Seapower-Scripts.dll` mechanics.
2. **Zero Assumptions & Zero Fabrication**:
   - **Under NO circumstances** is the AI allowed to assume, guess, or fabricate knowledge, real-world RCS specifications, Workshop unit `.ini` schemas, or game engine code behavior.
   - Always inspect the decompiled files in `scratch/` (or run `scratch/Decompiler/` against live `Seapower-Scripts.dll`) and actual unit/ammunition `.ini` files before citing any symbol name, field, method signature, or INI layout.
   - If the AI does not know or is not 100% certain—or encounters an unresolved design choice in [TASK_DYNAMIC_RCS.md](file:///G:/Project/SP_DynamicRCS/TASK_DYNAMIC_RCS.md)—it is explicitly allowed and required to **ask the user as many questions, and as many times, as needed**.
3. **Realism vs. Game Engine / CPU Trade-Off Protocol**:
   - *Sea Power* runs its radar/sensor echo loop (`SearchRadar`, `RadarCalculator`, `SensorUtils`) synchronously on Unity 2022.3 Mono's **main thread**. Hot paths require zero heap allocations (no LINQ, no closures, no `new`, no runtime physics raycasts) and `O(1)` cached lookups.
   - Whenever real-world electromagnetic physics collides with a game engine limitation, CPU constraint, or cross-mod conflict (e.g., *Pacific 2027* `BandRcsPatch` or *ExtendedGuidance* `MakeEcho`), the AI **must stop, explain the constraint, and ask the user with concrete options/suggestions on which direction to go next** before implementing.
4. **Self-Maintaining Knowledge Base**:
   - Whenever C# source code, `data/` tables, or `tools/` scripts are created or modified, the AI **must** update the corresponding `docs/kb/*.md` file(s) and `CHANGELOG.md` in the same task before claiming completion.

## 3. Working With the User (Non-Coder Protocol)
- **Plain English Only:** Do not dump raw C# or `.ini` walls in chat unless explicitly asked. Explain changes in gameplay and tactical terms (e.g., *"Increased missile seeker lock range and updated the destroyer's loadout"*).
- **Decision Framing:** When a design or balance choice comes up, present 2–3 concrete options with a clear recommendation—never open-ended technical questions.
- **Backup Before Destructive Edits:** Never delete working `.ini` files, missions, or plugin code without confirming first.

## 4. Knowledge Base Routing Table (Read Only What You Need)

| If your task involves... | Read this file |
|---|---|
| Active master blueprint, v1.0->v2.0 audit findings, corrected hook plan, open user design decisions | [TASK_DYNAMIC_RCS.md](file:///G:/Project/SP_DynamicRCS/TASK_DYNAMIC_RCS.md) |
| EM scattering physics, aircraft Beast Mode / bay doors / 3D aspect / missile plumes / ship RCS doctrine | [01_VISION_AND_PHYSICS_DOCTRINE.md](file:///G:/Project/SP_DynamicRCS/docs/kb/01_VISION_AND_PHYSICS_DOCTRINE.md) |
| Verified `Seapower-Scripts.dll` RCS pipeline (`SensorData`, `RCSValues`, `SensorUtils`, `RadarCalculator`, `WeaponSystemHardpoint`, `AircraftLoader`) | [02_GAME_ENGINE_RCS_REFERENCE.md](file:///G:/Project/SP_DynamicRCS/docs/kb/02_GAME_ENGINE_RCS_REFERENCE.md) |
| Anchor Chain + BepInEx dual entry, *Pacific 2027* `BandRcsPatch`, *ExtendedGuidance* `MakeEcho`, *CecMod*, Workshop stealth INIs, F10 overlay | [03_ECOSYSTEM_AND_COMPATIBILITY.md](file:///G:/Project/SP_DynamicRCS/docs/kb/03_ECOSYSTEM_AND_COMPATIBILITY.md) |
| `.csproj` / build commands, staging (`stage_workshop.ps1`), `Decompiler` CLI usage, zero-GC hot-loop rules | [04_WORKFLOWS_AND_BUILD_STANDARDS.md](file:///G:/Project/SP_DynamicRCS/docs/kb/04_WORKFLOWS_AND_BUILD_STANDARDS.md) |
| Future Phase 3 CMO-style RCS (`A–D` vs `E–M` bands, 4-sector aspect tables, `dBsm`, War Thunder comparison, engine hooks) | [05_CMO_RCS_ARCHITECTURE_NOTES.md](file:///G:/Project/SP_DynamicRCS/docs/kb/05_CMO_RCS_ARCHITECTURE_NOTES.md) |
| Vanilla + Workshop ship/aircraft/radar/missile inventory for building future RCS datasets | [data/reference_catalog/README.md](file:///G:/Project/SP_DynamicRCS/data/reference_catalog/README.md) |

## 5. Repository Quick Map

- [TASK_DYNAMIC_RCS.md](file:///G:/Project/SP_DynamicRCS/TASK_DYNAMIC_RCS.md) — **Source of Truth** re-evaluated architectural blueprint & open design decisions (read before coding!)
- `docs/kb/` — Current AI knowledge base (`01` through `05`)
- `docs/reference_templates/` — Clean `.ref` boilerplate templates extracted from `CecMod` (`AnchorChainEntry.cs.ref`, `Plugin.cs.ref`, `CecMod.csproj.ref`, `stage_workshop.ps1.ref`, `_info.ini.ref`)
- `data/reference_catalog/` — Vanilla + Workshop entity inventory CSVs (`03_Ships.csv`, `04_Aircraft.csv`, `05_Radars.csv`, `06_Missiles.csv`) copied from `CecMod` for entity ID cross-referencing
- `scratch/` — Freshly decompiled live `Seapower-Scripts.dll` C# files (`live_*.cs`), `fork_BandRcsPatch.cs`, and `Decompiler/` source tool

# 03 — Workshop Ecosystem, Cross-Mod Compatibility & UI Patterns

`SP_DynamicRCS` must ship with **zero `.ini` overrides** and coexist cleanly with major *Sea Power* Workshop mods installed on this machine.

## 1. Anchor Chain & BepInEx Dual Entry Loader
- **Anchor Chain** (`io.github.seapower_modders.anchorchain`, Workshop ID `3380210757`) loads Workshop and `StreamingAssets` DLL mods via `[ACPlugin(PluginGuid, PluginName, PluginVersion)]` on `IAnchorChainMod`.
- Standalone `BepInEx/plugins` installations load via `[BepInPlugin]` on `BaseUnityPlugin` (`Awake()`).
- Reuse the hardened dual-entry + Mod Manager menu check pattern in:
  - [AnchorChainEntry.cs.ref](file:///G:/Project/SP_DynamicRCS/docs/reference_templates/AnchorChainEntry.cs.ref) (inspects `Singleton<FileManager>.Instance.Directories` and deduplicates via `Chainloader.PluginInfos` + `IsLoaded`)
  - [Plugin.cs.ref](file:///G:/Project/SP_DynamicRCS/docs/reference_templates/Plugin.cs.ref) (patches each `[HarmonyPatch]` class independently with `try/catch` and records errors without crashing the whole plugin)

---

## 2. Critical Cross-Mod Interop Hazards

### 2.1 *Pacific 2027 - Dynamic Campaign* (`3820272150`) — `BandRcsPatch`
See decompiled reference: [fork_BandRcsPatch.cs](file:///G:/Project/SP_DynamicRCS/scratch/fork_BandRcsPatch.cs) and `campaign.json` line `1474` (`"bandRcs"`).

- **How `BandRcsPatch` Works**:
  1. Patches `RadarCalculator.createRadarEcho` (15-param overload, Prefix/Finalizer setting `[ThreadStatic] _band = frequency + 1`).
  2. Patches `SensorUtils.calculateTargetReflectionValue` (Postfix multiplying `__result._rcs *= factor` and updating `__result._signalValue`).
  3. Patches `RadarCalculator.GetFCRDetectionRange` (5-param overload, Prefix multiplying `ref float rcs`).
  4. **Caching Hazard (`fork_BandRcsPatch.cs:176-215`)**: On the **first** radar hit for any unit (`target.GetInstanceID()`), `BandRcsPatch.Compute(target)` caches an array `Factors[instanceID]` permanently for the battle, computed as:
     `BandRcs.Factor(iniName, target._sensorData._minRCS, bandName)` (using `campaign.json`'s `"A-D"` low-band stealth floor divided by `target._sensorData._minRCS`!).
- **Why Naive `_sensorData` Mutation Breaks It**:
  - If `SP_DynamicRCS` mutates `F35._sensorData._minRCS` to `1.2 m²` for Beast Mode, then `BandRcsPatch` will compute `0.00138 / 1.2 ≈ 0.00115` and **crush the Beast Mode F-35 down to 0.001 m² against VHF/UHF/L/S radars**!
  - Even worse, once cached on frame $T_0$, dropping bombs later leaves `Factors[instanceID]` stale unless invalidated via reflection.
- **Architectural Requirement**: Either (Option A) keep `_sensorData._minRCS` / `_maxRCS` untouched and apply Dynamic RCS multipliers strictly at radar evaluation + `ExtendedGuidance` bridge time, OR (Option B) mutate `_sensorData` and reflectively clear `DynamicCampaignModFork.Game.Patches.BandRcsPatch.Factors` while clamping/adjusting band multipliers when external stores dominate. (See Decision 4 in [TASK_DYNAMIC_RCS.md](file:///G:/Project/SP_DynamicRCS/TASK_DYNAMIC_RCS.md).)

### 2.2 *ExtendedGuidance* (`3784474738`) — Worker-Thread Seeker `MakeEcho`
See decompiled snippet in `G:\Project\CEC_mod\scratch\ExtendedGuidance_decompiled.cs` (lines `10145-10189`):
- `ExtendedGuidance` replaces vanilla missile seeker sweeps on a background worker pool.
- Its `MakeEcho(ObjectBase o, ...)` function reads **`o._sensorData._minRCS`** and **`o._sensorData._maxRCS`** directly into an `Echo` struct on the main thread before enqueuing work—**completely bypassing `SensorUtils.calculateTargetReflectionValue`**!
- **Impact & Implemented Interop**: `SP_DynamicRCS` keeps `_sensorData._minRCS` / `_maxRCS` untouched (protecting both `BandRcsPatch` and `ActiveRadarSeeker._sizeGate`) and installs [EgBridge.cs](file:///G:/Project/SP_DynamicRCS/DynamicRcsMod/Bridges/EgBridge.cs), which hooks `ExtendedGuidance.Runtime.MakeEcho` via a compiled closed-generic `MakeEchoPostfix<TEcho>` (`TypedReference.SetValueDirect`) to supply dynamic `RcsMin` / `RcsMax` bounds to worker-thread missile seekers (including Phase 2 missile plume scaling and exact horizontal-plane `RcsMin == RcsMax` vessel bounds so EG's 3D kernel cannot distort look-down ship aspect).
- **Confirmed Stealth Pod Exception**: `usn_f-35_gun_pod.ini` (`3737267013`) omits `[SensorData] RCS` (providing `[Measured]` dimensions only) and is marked `IsStealthPod=true` in [store_rcs_profiles.csv](file:///G:/Project/SP_DynamicRCS/data/rcs_tables/store_rcs_profiles.csv) so it does not trigger non-LO pylon dihedral penalties.
- **Clean Stealth INI Preservation**: In `DynamicRcsManager.InitializeBaseline`, stealth aircraft whose INI `vanillaMax <= 0.05 m²` (e.g., *Pacific 2027*'s `usn_f-35c.ini` `0.00024 m²`) preserve their exact INI `Min`/`Max` clean baseline rather than being overwritten by [aircraft_clean_baselines.csv](file:///G:/Project/SP_DynamicRCS/data/rcs_tables/aircraft_clean_baselines.csv), while curated clean baselines continue to normalize baked-in combat RCS on 4th/4.5-gen non-stealth fighters.
- **User-Requested Gameplay Compromise — F-35B/C Wingtip Sidewinders**: When `F35WingtipSidewinderStealthException` (`true` by default) is enabled, `F-35B` and `F-35C` loadouts carrying only external wingtip `AIM-9` missiles (`pyl_l`/`pyl_r` or `outer_wing_pylon_left`/`right`, with no other non-stealth stores or inner/mid pylons) are exempted (`0 m²` external/pylon penalty), while Beast-Mode spawns remain non-exempt via `HadNonExemptExternalAtSpawn`.

### 2.3 *CecMod* (`com.cecmod.seapower`)
- `CecMod` handles cooperative launch-on-remote, Forward Pass SARH, and mid-flight handoffs. It does **not** patch `SensorUtils.calculateTargetReflectionValue` or mutate `_sensorData._maxRCS`/`_minRCS`.
- `CecMod` calls `SensorSystemRadar.GetRange` and `RadarCalculator.createRadarEcho` (via `CecCapability.RadarCanSee`). As long as `SP_DynamicRCS`'s `createRadarEcho` / `GetFCRDetectionRange` patches maintain clean `[ThreadStatic]` context scoping and never break `GetRange(target, options)` thread safety, both mods work together seamlessly.

---

## 3. Observed Workshop Stealth Aircraft INI Structures

Real Workshop stealth aircraft `.ini` files inspected directly on disk demonstrate the exact patterns our hardpoint/bay classifier must handle:

| Aircraft (Workshop ID) | `[SensorData] RCS` | Internal Bay WeaponSystems | External Wing WeaponSystems | Special Edge Cases / Quirks |
|---|---|---|---|---|
| **F-35C** (`3737267013`, `usn_f-35c.ini`) | `0.001` | `WeaponSystem1`: `Type=Hardpoint`, `SystemName=BombBay1`, `HideWeaponsInsideSystem=True`, `OpenSystemAnimation=Bay_Open` | `WeaponSystem2`: `Type=Hardpoint`, `SystemName=Hardpoint` (wings + centerline `usn_f-35_gun_pod`) | Uses `SubmodelsToHide=wing_pyl_inner,wing_pyl_outer,wing_rail_inner,wing_rail_outer,bru-61a_left,bru-61a_right` to hide empty pylons on stealth loadouts! |
| **F-22A** (`3418252667`, `usaf_f-22.ini`) | `VeryTiny` (`0.001`) | `WeaponSystem1`: `Hardpoint` (`Main_Bay`, `Open_Main_Bay`); `WeaponSystem2/3`: **`Type=Missile`** (`WeaponSystemLauncher`!) `Left_Bay`/`Right_Bay` with `Container1_OpenHatchAnimation=Open_Left_Bay` | Optional wing stations in variants (`_s5`, `_s6`) | Side bays are `WeaponSystemLauncher`, NOT `WeaponSystemHardpoint`! |
| **J-20A** (`3591563716`, `plaaf_j-20a.ini`) | `0.0014` | `WeaponSystem2/3/4`: `Type=Hardpoint`, `SystemName=BombBay`, `OpenSystemAnimation=Sidedoor_L_O` / `Maindoor_O` | `WeaponSystem1`: `Type=Hardpoint`, `SystemName=Hardpoint` | Typo **`HideWeaponsInsideSystem=Ture`** in all 3 bay sections! Do NOT trust `HideWeaponsInsideSystem` bool parsing alone! |
| **Su-57** (`3503594612`, `wp_su-57.ini`) | `0.004` | `WeaponSystem1/2`: `Type=Hardpoint`, `SystemName=Bomb Bays`, `HideWeaponsInsideSystem=True`, `OpenSystemAnimation=Open_Main_Bay` | Wing stations | Multiple `WeaponSystem` entries share `"Bomb Bays"` name. |

---

## 4. In-Game Diagnostics Overlay Pattern (`DM` / F10 Menu)
Implemented in `DynamicRcsMod/UI/DynamicRcsOverlay.cs` (modeled on `CecMod/CecDebugOverlay.cs`):
- Hooks `DM.MenuWindow` (Row 7 Col 5, non-overlapping with `CecMod`'s Row 7 Col 4) and `DM.drawAll` (with an `OnGUI()` fallback if `DM.drawAll` is inactive) to expose Window ID `8942` (`HideFlags.HideAndDontSave` + `DontDestroyOnLoad`), toggleable via `Ctrl+Shift+F10` or the F10 `Dynamic RCS` button.
- Always resets `MouseControlState.setMouseIsOverUIWindow(false)` when closing/hiding/leaving window bounds so mouse clicks are never locked.
- Displays per-unit telemetry for **Aircraft/Helicopters**, **Missiles in Flight**, and **Surface Vessels** (with Quick-Pick tabs for `Air`, `Ships`, and deduplicated `Missiles`), including the painting radar unit (`LastObserverUnit`, preferring hostile hits over friendly self-tracking and tagging friendly-only hits `[Friendly]`), `Nose`/`Tail` or `Bow`/`Stern`/`Beam` orientation, sweep age in seconds, aspect-matched vanilla range comparison, and ExtendedGuidance sine-curve parity (`RcsMin + (RcsMax - RcsMin) * sin(az)`).
- Surfaces live unit `CleanBaseline`, `ExternalStores`, `VisiblePylons`, `EmptyPylonFloor`, `WeaponBayState` (including 5.0s minimum bloom hold), `Motor Plume` (`BOOSTING`/`SUSTAINER`/`COASTING`), `Hull Integrity`/`Fires`/`Damage Degradation`, `Azimuth`/`Bank`, `BandFactor`, `FinalEchoRCS`, and live BepInEx config toggles.

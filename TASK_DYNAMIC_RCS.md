# Source of Truth (v2.0): Dynamic Radar Cross Section (`SP_DynamicRCS`) — Architecture, Audit & Implementation Blueprint

> **Status**: **Phase 1 & Phase 2 Implemented (`v0.2.0`)** — Aircraft, Helicopters, Missiles, and Surface Vessels Active  
> **Target Project**: `SP_DynamicRCS` (Standalone BepInEx + Anchor Chain Mod, zero `.ini` overrides)  
> **Target Game**: *Sea Power: Naval Combat in the Missile Age* (`Seapower-Scripts.dll`, Unity 2022.3 Mono, .NET Standard 2.1, BepInEx 5.4.21, Harmony 2.2)  
> **Supersedes**: `G:\Project\CEC_mod\TASK_DYNAMIC_RCS.md` (v1.0 draft)  

---

## 0. Executive Summary: What v1.0 Got Right vs. Why It Was Re-Evaluated

### What Remains Fundamentally Sound from v1.0
1. **The Decoupled Two-Domain Model** (Event-Driven Intrinsic Target State + Sweep-Driven Extrinsic Observation) is **architecturally optimal**. Computing store/pylon states once on spawn, loadout change, or weapon release—and reading flat cached floats during radar sweeps—keeps hot-loop CPU overhead near zero ($< 0.001\text{ ms/frame}$ at 60 FPS) while requiring zero prior knowledge of enemy emitters.
2. **Zero-GC & No-Raycast Discipline**: Avoiding LINQ, closures, heap allocations, and `Physics.Raycast` in radar echo evaluation is mandatory for Sea Power's single-threaded main sensor loop.

### Why v1.0 Could NOT Be Implemented As-Written
A line-by-line audit of v1.0 against the live `Seapower-Scripts.dll`, Steam Workshop stealth aircraft `.ini` files, *Pacific 2027*, and *ExtendedGuidance* exposed:
- **8 fabricated / non-compiling C# APIs** that do not exist in `Seapower-Scripts.dll`
- **6 severe runtime & cross-mod bugs** (corrupting Visual ID, breaking `scratch` pooling & Submarine periscope RCS, inflating drop tanks/pods to $100\,\text{m}^2$, breaking *Pacific 2027* `BandRcsPatch` & *ExtendedGuidance* seekers, ignoring Save/Load & containers)
- **4 real-world EM physics gaps** (external stealth weapon pylon cavity scattering, 4th-gen baked-in combat RCS double-counting, uncalibrated 3D wing-bank/tail-exhaust/ship-hull aspect, missing missile plumes & ships)

This document (`v2.0`) replaces every broken API with **verified live signatures** from `scratch/live_*.cs` and locks down the exact **Open Design Decisions** required before writing C# code.

---

## 1. Comprehensive Audit of v1.0 (`CEC_mod/TASK_DYNAMIC_RCS.md`)

### 1.1 Non-Compiling / Fabricated Engine APIs in v1.0

| # | v1.0 Draft Symbol | Live `Seapower-Scripts.dll` Reality (Verified) | Correct Hook / Replacement |
|---|---|---|---|
| 1 | `Aircraft.CommonInit` | **Does not exist.** (`ObjectBase.CommonInit` is not what initializes aircraft weapons/parameters.) | Patch `AircraftLoader.loadAircraftFromInternalResources` (`live_AircraftLoader.cs:10`), `HelicopterLoader.loadHelicopterFromInternalResources` (`live_HelicopterLoader.cs:11`), and `Aircraft.init(AircraftParameters)` (`live_Aircraft.cs:725`) / `Helicopter.init()` (`live_Helicopter.cs:230`). |
| 2 | `Aircraft.Destruction` | **Does not exist.** | Patch `ObjectBase.destroyObject` (`live_ObjectBase.cs:9464`) and `ObjectBase.OnDestroy` (`live_ObjectBase.cs:2820`) to unregister `UniqueID` state safely for all object types. |
| 3 | `WeaponBase.Launch` | **Does not exist.** Hardpoints call `WeaponSystemHardpoint.launch(...)` -> `weaponBase.Container_Launch(...)` -> `CommonLaunchSettings(...)` (`DiscardFromLauncher` for fuel tanks). | Patch `WeaponSystemHardpoint.launch` (`live_WeaponSystemHardpoint.cs:1601`) and/or `WeaponBase.CommonLaunchSettings` (`live_WeaponBase.cs:2105`). |
| 4 | `ws.getLoadedAmmunitionName()` | **Does not exist.** `WeaponSystem` holds `_loadedAmmunitionCount` (`Dictionary<string, int>`) and `_associatedAmmunitionNames` (`List<string>`), while `WeaponSystemHardpoint` holds `_weapons` (`List<WeaponBase>`). | Iterate `hardpoint._weapons` directly (or `_loadedAmmunitionCount` on launchers) without calling nonexistent helper methods. |
| 5 | `ws.getAmmunition(string)` & `ws.getLoadedAmmoCount()` (0-arg) | **`WeaponSystem` has neither.** It is `_baseObject.getAmmunitionByName(string)` and `getLoadedAmmoCount(string)` / `getLoadedAmmoCount(Ammunition)`. | Inspect `wb._ap` on `hardpoint._weapons[i]` directly, or call `ws._baseObject.getAmmunitionByName(ammoName)`. |
| 6 | `ws.GetInstanceID()` | **`BaseSystem` (`WeaponSystem`) is NOT a `UnityEngine.Object`** (`BaseSystem.cs:12`)—it has no `GetInstanceID()`! | Key caches by object reference (`ConditionalWeakTable<WeaponSystem, ...>`) or system index / `_sectionName`. |
| 7 | `SensorUtils.calculateTargetReflectionValue` (5 params) | Live method takes **6 parameters** (`live_SensorUtils.cs:129`): `(Vector3 ownPosition, Vector3 ownTrajectory, ObjectBase targetObject, float minReflection, float maxReflection, SensorEcho scratch = null)`. | Match the 6-parameter signature cleanly and prefer **Postfix** (with `[ThreadStatic]` context) over destructive Prefix replacement. |
| 8 | `SensorSystemRadar.GetRange(..., ref float rcsOverride)` | **Wrong signature & private target.** Public `GetRange` overloads have no `rcsOverride` param (`live_SensorSystemRadar.cs:394-406`). Actual range math lives in private `GetRangeInternal` (`409`), which calls 5-param `RadarCalculator.GetFCRDetectionRange(Vector3, float rcs, SensorSystemRadar, ObjectBase, SensorRangeOptions)` (`447`) and `createRadarEcho(..., ignoreAspect: true, options, _rangeQueryEcho)` (`453`). | Patch `RadarCalculator.GetFCRDetectionRange` (5-param overload, `ref float rcs`) and `[ThreadStatic]`-scoped `GetRangeInternal` / `CheckTargetIsDetectableByRadar`. |

---

### 1.2 Severe Runtime & Cross-Mod Bugs Caught in Re-Evaluation

1. **Bug 1 — Visual Identification & IR Range Corruption**:
   - `SensorUtils.calculateTargetReflectionValue` is **not** radar-only! Visual and IR sensors call it at `live_SensorUtils.cs:392` and `536` passing normalized `[num2, 1f]` / `[1f, 1f]`.
   - Replacing `calculateTargetReflectionValue` unconditionally (as v1.0's Prefix did) injects `BayDoorBloom` (`Mathf.Max(rcs, 0.50f)`) and aircraft 3D wing-bank curves into visual/optical spotting calculations!
   - **Fix**: Wrap `RadarCalculator.createRadarEcho` (15-param overload) with a `[ThreadStatic]` flag `_inRadarEchoContext` (`Prefix` + `Finalizer`) so `calculateTargetReflectionValue` postfixes ONLY apply RCS physics during radar calls.
2. **Bug 2 — Clobbering `scratch`, `_emittingSensorSystems`, Submarine Masts, and `_signalValue`**:
   - v1.0's Prefix called `Globals._sensorEchoes.getFreeInstance()`, ignoring the `SensorEcho scratch` parameter (used by `SensorSystemRadar.GetRangeInternal`'s `_rangeQueryEcho`), skipped `sensorEcho._emittingSensorSystems.Clear()`, dropped the submerged Submarine raised-mast sea-state RCS block (`live_SensorUtils.cs:151-164`), and forgot `sensorEcho._signalValue = sensorEcho._rcs` (`live_SensorUtils.cs:165`), corrupting active radar seeker signal strength comparisons!
   - **Fix**: Never replace the whole method with a copy-pasted Prefix. Use a surgical **Postfix** on `calculateTargetReflectionValue` (preserving `scratch`, Submarine mast logic, and updating `echo._signalValue = echo._rcs`) or adjust `minReflection`/`maxReflection` cleanly.
3. **Bug 3 — The `100.0 m²` Default RCS Trap for Fuel Tanks, Pods & Racks**:
   - `AmmunitionParameters` (`live_AmmunitionParameters.cs:1463-1467`) executes:
     `string text = iniHandler.readValue("SensorData", "RCS", "Medium");`
   - Real Workshop drop tanks (`usmc_tank_230_av-8b.ini`), targeting pods (`usn_aaq-28_litening.ini`), gun pods, and bomb racks (`usn_ter_gbu12.ini`) **omit `[SensorData] RCS`**! Therefore `ap._maxRCS` silently evaluates to **`100.0f` (`Medium` — equivalent to an entire frigate!)**.
   - Furthermore, newer Workshop INIs place `FrontalArea`/`SideArea`/`BottomArea` under **`[Measured]`** rather than `[General]`, leaving `ap._sideAreaM2 == 0f` in `AmmunitionParameters`!
   - **Fix**: Never trust raw `ap._maxRCS` blindly when `[SensorData] RCS` was absent or when `ap._maxRCS == 100f`; derive store RCS from verified `IniHandler` inspection (`[SensorData] RCS`, `[General]`/`[Measured]` `SideArea` & `FrontalArea`) + curated store/pylon profiles.
4. **Bug 4 — Missed Containers, Save/Load Desync & Subtraction Drift**:
   - `Type=Container` items (targeting pods, gun pods, ECM pods, MER/TER racks) run through `WeaponSystemHardpoint.LoadWeaponContainer` (`live_WeaponSystemHardpoint.cs:315-357`) and do **not** enter `hardpoint._weapons` unless they hold child `NumberOfAttachments` weapons. v1.0 missed pods and bare racks completely.
   - `WeaponSystem.LoadAmmoCountFromFile` (`live_WeaponSystem.cs:335-425`) deletes weapons on mission/campaign save-load without calling `Launch`, which would leave v1.0 out of sync.
   - **Fix**: Track containers at `LoadWeaponContainer`, AND instead of fragile incremental `+= / -=` deltas, perform **deterministic recomputation** from the unit's current `_weapons` + mounted containers + visible pylons (`SubmodelsToHide`) on spawn, launch, and `LoadAmmoCountFromFile`!
5. **Bug 5 — Missed Native Bay Doors, Launcher Bays & Workshop INI Quirks**:
   - Sea Power already animates internal bays (`WeaponSystem._systemState` transitions `SystemClosed -> OpeningSystem -> SystemOpen -> ClosingSystem` starting ~10 seconds before launch in `CheckMaxRange:1180-1186`!).
   - v1.0 checked only `!_systemName.Contains("internal") && !_systemName.Contains("bay")`, missing F-22 `Type=Missile` side bays (`WeaponSystemLauncher` with `Container1_OpenHatchAnimation`) and failing on `J-20A`'s real INI typo `HideWeaponsInsideSystem=Ture` (`plaaf_j-20a.ini:213`, which causes Sea Power's `HideWeaponsInsideSystem` flag—already inverted to `_alwaysDisplayWeaponsOnSystem` at `live_WeaponSystemHardpoint.cs:683`—to behave unpredictably).
   - **Fix**: Classify internal bays using `_openSystemAnimation != null` / `_vwp._openSystemAnimation`, `_vwp._numberOfHatchesPerContainers > 0`, and bay naming (`"bay"`, `"internal"`), AND drive bay-door bloom directly from live `_systemState` / `_engageState` (`OpeningSystem`/`SystemOpen`/`ClosingSystem`/`OpeningHatches`/`ClosingHatches`)!
6. **Bug 6 — Cross-Mod Conflicts (*Pacific 2027* `BandRcsPatch` & *ExtendedGuidance* `MakeEcho`)**:
   - **Pacific 2027 (`3820272150`)**: `BandRcsPatch` (`scratch/fork_BandRcsPatch.cs`) divides campaign low-band RCS by `target._sensorData._minRCS` **once** on first radar contact and caches `Factors[target.GetInstanceID()]` permanently! If `SP_DynamicRCS` mutates `F35._sensorData._minRCS = 1.2f`, `BandRcsPatch` multiplies Beast Mode down by `0.00138 / 1.2` and erases the Beast Mode signature against VHF/UHF/L/S radars—and retains stale factors after stores drop!
   - **ExtendedGuidance (`3784474738`)**: `MakeEcho` (`ExtendedGuidance_decompiled.cs:10145-10189`) reads `o._sensorData._minRCS` and `o._sensorData._maxRCS` directly before dispatching seeker sweeps to worker threads, completely bypassing `SensorUtils.calculateTargetReflectionValue`!
   - **Design Consequence**: Avoiding `_sensorData` mutation protects `BandRcsPatch` ONLY IF we also add a reflection bridge for `ExtendedGuidance.MakeEcho` (or vice versa, mutate `_sensorData` AND bridge/invalidate `BandRcsPatch`). See **Open Decision #4**.

---

### 1.3 Real-World Electromagnetic Physics Gaps in v1.0

1. **Linear Sum vs. Pylon–Wing Dihedral Cavity Scattering**:
   - Under real EM physics, hanging an externally stealthy cruise missile (`usn_agm-158c-3.ini`, `RCS=0.0024`) or `JSM` (`0.00019`) on an external F-35 wing pylon does **not** add $+0.0024\,\text{m}^2$. The flat wing undersurface + vertical pylon + sway braces + missile body form a $90^\circ$ corner reflector that adds **orders of magnitude more** RCS ($\sim 0.3\text{--}1.5\,\text{m}^2$ per pylon+store assembly).
   - Conversely, when clean stealth loadouts use `SubmodelsToHide=wing_pyl_inner,wing_pyl_outer,...` (`usn_f-35c.ini:311`), no wing pylons exist on the plane at all!
2. **4th-Gen Vanilla Double-Counting Hazard**:
   - Vanilla 4th-gen aircraft INIs (`usaf_f-15c.ini` `RCS=50`) already embed loaded fighter RCS into `[SensorData] RCS`. Adding Beast-Mode store penalties blindly to $50\,\text{m}^2$ inflates an F-15C artificially unless normalized clean airframe baselines are used (or stores scaling is calibrated).
3. **Crude 3D Aspect Formula (`Mathf.Max(yawFactor, elevationFactor)`)**:
   - v1.0 applied `elevationFactor = |dot(losToRadar, up)|` to **all** `ObjectBase` units—meaning a missile diving or climbing, or a coastal patrol radar on a cliff looking down at a ship's deck, would artificially jump to full broadside!
   - v1.0 also kept $180^\circ$ tail-on equal to $0^\circ$ nose-on (`minReflection`), ignoring unshielded fighter exhaust cavities and hot turbine blades.
4. **Aircraft-Only Blind Spot (Missiles & Ships)**:
   - v1.0 ignored missile rocket-motor plume ionization during boost/sustainer burn (`MissileSimulator.CalculateThrustOverTime > 0`) and dynamic surface ship factors (hull/superstructure aspect calibration and severe topside damage degrading LO shaping on stealth ships like *Zumwalt* / *Visby* / *Type 055*).

---

## 2. Corrected Target Architecture (`SP_DynamicRCS`)

### 2.1 Verified Live Engine Hook Map

```
Lifecycle & Deterministic State Recomputation (Event-Driven, Non-Hot-Path):
  1. WeaponSystemHardpoint.LoadWeaponContainer [Postfix]
     -> Records attached external containers (TER/MER, pods, racks) per WeaponSystem / Aircraft
  2. Aircraft.init / Helicopter.init + ObjectBaseLoader.LoadWeaponSystems [Postfix]
     -> Captures immutable CleanBaseline (from INI / table), scans mounted _weapons + containers + SubmodelsToHide,
        and recomputes unit DynamicRcsProfile (CleanFloor, PylonFloor, LoadedMin, LoadedMax)
  3. WeaponSystemHardpoint.launch [Postfix] + WeaponBase.CommonLaunchSettings [Postfix]
     -> Recomputes remaining mounted stores deterministically (clamped to PylonFloor); handles fuel tank discards
  4. WeaponSystem.LoadAmmoCountFromFile [Postfix]
     -> Recomputes remaining stores after save-game load or mission loadout overrides
  5. ObjectBase.destroyObject / ObjectBase.OnDestroy [Postfix]
     -> Cleans per-unit state maps by UniqueID (zero memory leaks)

Real-Time Observation Pipeline (Zero-GC Hot Path):
  6. RadarCalculator.createRadarEcho (15-param overload) [Prefix + Finalizer]
     -> Sets [ThreadStatic] RadarEvalContext (IsRadar=true, SourcePos, Frequency, WaveLength)
        so Visual/IR callers of SensorUtils are 100% isolated
  7. SensorUtils.calculateTargetReflectionValue (6-param overload) [Postfix]
     -> Only runs when [ThreadStatic] IsRadar == true
     -> Reads O(1) cached DynamicRcsProfile + live bay-door state + missile thrust plume state
     -> Applies platform-appropriate 3D aspect (Aircraft yaw/roll/tail vs Missile vs Ship)
     -> Preserves Submarine raised-mast sea-state override and updates _signalValue = _rcs
  8. SensorSystemRadar.GetRangeInternal [Prefix + Finalizer] & WeaponSystem.CheckTargetIsDetectableByRadar [Prefix + Finalizer]
     -> Sets [ThreadStatic] FcrTargetContext so Targeting/DirectedSearch FCR calls respect target aspect
  9. RadarCalculator.GetFCRDetectionRange (5-param overload) [Prefix]
     -> Replaces hardcoded target._sensorData._maxRCS with dynamic aspect-aware RCS (never touches 12-param missile-link overload!)
 10. (Pending Decision #4) Cross-mod bridge for Pacific 2027 BandRcsPatch and/or ExtendedGuidance.MakeEcho
```

### 2.2 Internal Bay & Pylon Detection Rules (Verified Against Live INIs)
1. **Internal Bay Classification (`IsInternalBay(WeaponSystem ws)`)**:
   - Returns `true` if ANY of:
     - `ws._openSystemAnimation != null` (or `!string.IsNullOrEmpty(ws._vwp._openSystemAnimation)`)
     - `ws._vwp._numberOfHatchesPerContainers > 0` (catches F-22 `Type=Missile` side bays)
     - `ws._systemName` contains `"bay"` or `"internal"` (case-insensitive, catches J-20 `BombBay`, Su-57 `Bomb Bays`, F-35 `BombBay1`)
   - Otherwise `false` (external wing/fuselage station or hardpoint).
2. **Real-Time Bay Door Bloom Check (`IsBayDoorOpen(Aircraft / Helicopter)`)**:
   - Check live `WeaponSystem._systemState` (`OpeningSystem`, `SystemOpen`, `ClosingSystem`) or `_engageState` (`OpeningSystem`, `OpeningHatches`, `ClosingHatches`) on any internal bay of the unit, AND hold a minimum bloom floor window (`~5.0s`, configurable via `BayDoorMinBloomSeconds`) from the latest bay-open/launch timestamp so brief bay animations cannot slip between search radar sweeps!
3. **External Pylon Visibility (`CountVisibleExternalPylons`)**:
   - Inspect `obp._objectsDictionary` and `obp._subModelsToHide` at the **aircraft** level (`usn_f-35c.ini` defines `SubmodelsToHide` inside `[WeaponSystem1*]` to hide `[WeaponSystem2]` wing pylons, while `Default`/`AirToAir` keep `pyl_l`/`pyl_r` mounted for external AIM-9X).
   - Match external pylon/rail submodels (`"pyl"`, `"wing_rail"`, `"rail_inner"`, `"rail_outer"`) while **explicitly excluding internal bay racks** (`"bru-61"`, `"bru61"`, `"bay"`, `"internal"`, `"hatch"`, `"door"`), because `StrikePrecision` keeps `bru-61a_left`/`bru-61a_right` active inside the internal bay!

### 2.3 Five Additional Catches From Live-Game Verification (v2.1 Addendum)
1. **Internal Bomb Rack Exclusion (`BRU-61A`)**: `usn_f-35c.ini` `StrikePrecision` keeps `bru-61a_left`/`bru-61a_right` visible inside the bay while hiding external wing pylons. External pylon detection must ignore `"bru"` / `"bru-61"` internal racks.
2. **Aircraft-Level `SubmodelsToHide` & Wingtip Rails**: `SubmodelsToHide` lives in `WeaponSystem1*` sections on `F-35C` and populates `obp._subModelsToHide` at the aircraft level; `Default` and `AirToAir` leave `pyl_l`/`pyl_r` visible for external wingtip AIM-9X.
3. **Multifunction / AESA Launch Checks**: Beyond `RadarType.Targeting`, `SensorSystemRadar.GetRangeInternal` (else-branch, line `453`) and `WeaponSystem.CheckTargetIsDetectableByRadar` (line `809`) force `ignoreAspect: true` and flatten radar `y` to target `y`. Both paths must scope `FcrEvalContext` with true 3D `SensorPosition`.
4. **Seeker `_sizeGate` Protection**: `ActiveRadarSeeker` (`live_ActiveRadarSeeker.cs:146`) gates candidate echoes against `target._sensorData._maxRCS` vs `_originalTargetSize`. Keeping `_sensorData` unmutated prevents mid-flight store drops from falsely breaking active radar missile track locks.
5. **Stealth Centerline Pod & `IsMotorBurning`**: `usn_f-35_gun_pod.ini` omits `[SensorData] RCS` (only `[Measured]` areas exist) and uses a stealth-faceted pod (`IsStealthPod=true`) that must not incur boxy pylon dihedral penalties. Live `Missile.IsMotorBurning` (`live_Missile.cs:1556`) exposes thrust burn directly for Phase 2.

---

## 3. Open Design Decisions — LOCKED (Approved by User)

All 6 design choices were confirmed by the user (agreeing with all recommendations):

- **Decision 1 (Scope & Rollout):** **Option A (Approved)** — Phase 1 delivers Aircraft & Helicopters (external stores, empty pylons, containers/pods, native bay-door bloom + 5s min hold, 3D wing-bank/tail aspect, FCR aspect fix, F10 diagnostic window). Phase 2 will add Missiles (`IsMotorBurning` plumes) and Surface Vessels (hull aspect & topside damage).
- **Decision 2 (4th-Gen Baselines):** **Option A (Approved)** — Curated clean airframe baseline table (`data/rcs_tables/aircraft_clean_baselines.csv` + built-in defaults) with safe ratio/heuristic fallback for unindexed Workshop aircraft.
- **Decision 3 (External Stores & Pylon Cavity):** **Option B (Approved)** — Curated store/pylon categories (`data/rcs_tables/store_rcs_profiles.csv` + built-in defaults) + `[Measured]`/`[General]` area fallback + pylon dihedral cavity floor (`usn_f-35_gun_pod` marked `IsStealthPod`, never trusting the `100.0f` `"Medium"` missing-RCS fallback).
- **Decision 4 (Cross-Mod Interop):** **Option A (Approved)** — Non-mutating `_sensorData` (protects *Pacific 2027* `BandRcsPatch` and `ActiveRadarSeeker._sizeGate`), additive band-factor extraction at `Priority.Last`, plus zero-dependency reflection bridge `EgBridge` for *ExtendedGuidance* `Runtime.MakeEcho`.
- **Decision 5 (3D Aspect Envelope):** **Option A (Approved)** — Platform-specific 3D aspect: Aircraft/Helicopters blend azimuth, smooth wing-planform roll/elevation glint above `25°`, and rear-quarter exhaust multiplier (`1.8x`); Ships stay horizontal-only; Missiles/Chaff/Submarines remain untouched in Phase 1.
- **Decision 6 (FCR Aspect & F10 Diagnostics):** **Option A (Approved)** — Enable FCR aspect realism by default (with BepInEx config toggle), covering both `Targeting` FCRs and multifunction/AESA launch checks, plus a `Ctrl+Shift+F10` / F10 Developer Menu diagnostic overlay.

### Phase 2 Locked Design Decisions (`v0.2.0` — Approved by User)
- **Decision P2-1 (Missile Motor Plumes):** Physics-calibrated aspect-dependent exhaust plume (`+3` to `+6 dBsm`, `~2.8×–3.5×` side/rear during solid-rocket/ramjet/hypersonic boost, `~1.7×–2.2×` during sustainer, `1.0×` unpowered coast; subsonic stealth/turbojet cruise missiles only plume during brief surface-launch booster burn and stay unplumed in turbojet cruise).
- **Decision P2-2 (Surface Ship Aspect):** Preserve vanilla/Workshop broadside `_maxRCS`, fix missing `0.5×` bow ratios on stealth/modern warships via [vessel_rcs_profiles.csv](file:///G:/Project/SP_DynamicRCS/data/rcs_tables/vessel_rcs_profiles.csv), lock ship aspect strictly to the horizontal XZ plane (eliminating AWACS look-down distortion), and add `sin^6(az)` broadside flash + stern asymmetry.
- **Decision P2-3 (Ship Battle Damage & Fires):** Stealth-sensitive degradation from live `Vessel._compartments` (`TotalIntegrity`, `IntegrityPercentage`, `_currentFires`, `_isSinking`): `Stealth` up to `3.8×–5.0×`, `ReducedLO` up to `2.1×–3.0×`, `Conventional` up to `1.30×–1.35×`.
- **Decision P2-4 (Multi-Domain F10 Inspector & Test Missions):** Expanded `Ctrl+Shift+F10` overlay with Air/Ships/Missiles quick-pick tabs, live Phase 2 toggles, and playable `TC-06` & `TC-07` missions.

---

## 4. Proposed Standalone Project Layout (`G:\Project\SP_DynamicRCS\`)

Once Open Decisions 1–6 are approved by the user, implementation will populate:

```
SP_DynamicRCS/
├── AGENTS.md                              [CREATED]
├── TASK_DYNAMIC_RCS.md                    [CREATED - This Source of Truth]
├── CHANGELOG.md                           [CREATE AT CODE START]
├── stage_workshop.ps1                     [FROM docs/reference_templates/stage_workshop.ps1.ref]
├── docs/
│   ├── kb/                                [CREATED: 01..04.md]
│   └── reference_templates/               [CREATED: *.ref templates]
├── data/
│   ├── reference_catalog/                 [CREATED: 03..06 CSVs + README.md]
│   └── rcs_tables/                        [OPTIONAL - if Decision 2/3 selects CSV tables]
├── DynamicRcsMod/
│   ├── DynamicRcsMod.csproj               [FROM docs/reference_templates/CecMod.csproj.ref]
│   ├── Plugin.cs                          [FROM docs/reference_templates/Plugin.cs.ref]
│   ├── AnchorChainEntry.cs                [FROM docs/reference_templates/AnchorChainEntry.cs.ref]
│   ├── DynamicRcsConfig.cs                [BepInEx config toggles]
│   ├── Core/
│   │   ├── DynamicRcsManager.cs           [O(1) profiles, deterministic recompute, context]
│   │   ├── UnitRcsProfile.cs              [Zero-GC cached RCS components & flags]
│   │   └── StoreCatalogResolver.cs        [INI [Measured]/[General] + Area/RCS resolver]
│   ├── Bridges/                           [Optional EgBridge / P2027 BandRcs interop]
│   ├── UI/
│   │   └── DynamicRcsOverlay.cs           [F10 DM diagnostic window]
│   └── Patches/
│       ├── LifecycleAndStoresPatches.cs   [Aircraft/Helicopter init, LoadWeaponContainer, launch, save/load, destroy]
│       ├── RadarEchoAndAspectPatches.cs   [RadarCalculator.createRadarEcho context + SensorUtils Postfix]
│       ├── FireControlAspectPatches.cs    [SensorSystemRadar.GetRangeInternal + 5-param GetFCRDetectionRange]
│       └── MissilePlumePatches.cs         [Optional Phase 2: boost/sustainer plume RCS]
├── workshop/
│   ├── _info.ini                          [FROM docs/reference_templates/_info.ini.ref]
│   └── preview.jpg
└── scratch/                               [CREATED: live_*.cs, fork_BandRcsPatch.cs, Decompiler/]
```

---

## 5. Verification Plan (Post-Implementation)

1. **Zero-Error Release Build**:
   - `dotnet build G:\Project\SP_DynamicRCS\DynamicRcsMod\DynamicRcsMod.csproj -c Release` succeeds with 0 errors and all `[HarmonyPatch]` targets resolve cleanly in `BepInEx/LogOutput.log`.
2. **In-Game Diagnostic Overlay & Regression Matrix**:
   - **TC-01 (Clean F-35C Stealth Ingress)**: Clean internal-only F-35C remains undetected until organic stealth horizon/range; `BayDoorOpen` spike triggers only during `SystemState.OpeningSystem/SystemOpen/ClosingSystem` (~10s prior through release/close).
   - **TC-02 (F-35C Beast Mode -> 2-of-4 Drop -> Empty Pylons)**: External pylons + 4 heavy bombs increase detection range realistically; dropping 2 of 4 decrements RCS incrementally; dropping all 4 retains residual empty pylon RCS (does NOT drop to `0.001 m²`); clean loadout with `SubmodelsToHide` pays zero pylon penalty.
   - **TC-03 (Drop Tank & Pod Resolution)**: Fuel tanks (`Type=Fueltank`) and pods (`Type=Container`) never inherit Sea Power's `100.0 m²` `"Medium"` fallback.
   - **TC-04 (3D Wing Bank vs. Ship Horizon Stability)**: Banking fighter $75^\circ$ spikes return toward broadside/wing-planform; elevated radars looking down at bow-on surface vessels do **not** falsely spike ship RCS.
   - **TC-05 (Visual ID & Submarine Periscope Isolation)**: Optical visual identification ranges and submerged submarine raised-mast sea-state RCS remain 100% identical to vanilla.
   - **TC-06 (Cross-Mod Compatibility)**: Verify alongside *Pacific 2027* (`BandRcsPatch` active), *ExtendedGuidance*, and *CecMod* with zero Harmony conflicts or double-counted band scaling.

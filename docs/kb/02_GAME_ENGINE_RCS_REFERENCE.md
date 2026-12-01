# 02 — Sea Power Game Engine RCS & Loadout Reference (`Seapower-Scripts.dll`)

All symbol names, parameters, and line numbers below are verified directly against the live decompiled `Seapower-Scripts.dll` sources stored in [scratch/](file:///G:/Project/SP_DynamicRCS/scratch).

## 1. Decompiled Source Index (`scratch/`)

| Area | Decompiled Files |
|---|---|
| **RCS & Radar Pipeline** | [live_SensorData.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_SensorData.cs), [live_RCSValues.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_RCSValues.cs), [live_SensorUtils.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_SensorUtils.cs), [live_RadarCalculator.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_RadarCalculator.cs), [live_Radar.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_Radar.cs), [live_SearchRadar.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_SearchRadar.cs), [live_FireControlRadar.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_FireControlRadar.cs), [live_SensorSystemRadar.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_SensorSystemRadar.cs), [live_SensorSystem.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_SensorSystem.cs), [live_RadarParameters.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_RadarParameters.cs), [live_UnitSensorCache.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_UnitSensorCache.cs) |
| **Aircraft, Weapons & Loadouts** | [live_Aircraft.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_Aircraft.cs), [live_AircraftLoader.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_AircraftLoader.cs), [live_Helicopter.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_Helicopter.cs), [live_HelicopterLoader.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_HelicopterLoader.cs), [live_ObjectBaseLoader.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_ObjectBaseLoader.cs), [live_ObjectBase.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_ObjectBase.cs), [live_WeaponSystem.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_WeaponSystem.cs), [live_WeaponSystemHardpoint.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_WeaponSystemHardpoint.cs), [live_WeaponBase.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_WeaponBase.cs), [live_WeaponParameters.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_WeaponParameters.cs), [live_AmmunitionParameters.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_AmmunitionParameters.cs), [live_Missile.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_Missile.cs), [live_ActiveRadarSeeker.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_ActiveRadarSeeker.cs), [live_LaunchTransient.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_LaunchTransient.cs) |
| **Cross-Mod Reference** | [fork_BandRcsPatch.cs](file:///G:/Project/SP_DynamicRCS/scratch/fork_BandRcsPatch.cs) |
| **Phase 2 Vessels & Damage** | [live_Vessel.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_Vessel.cs), [live_Compartments.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_Compartments.cs), [live_MissileSimulator.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_MissileSimulator.cs) |
| **Decompiler Tool** | [Decompiler.csproj](file:///G:/Project/SP_DynamicRCS/scratch/Decompiler/Decompiler.csproj), [Program.cs](file:///G:/Project/SP_DynamicRCS/scratch/Decompiler/Program.cs) |

## 2. Engine Units & Simulation Constants
- **Distance Scale**: `1 Unity unit = 67.200066f` meters (`live_SensorUtils.cs:139`); `1 nmi = 27.559496f` Unity units (`1 Unity unit = 0.036285132f nmi`, `1 meter = 0.0148809375f` Unity units).
- **Simulation Clock**: Use `GameTime.missionElapsedTime` (`double`), never Unity `Time.time` (`float`).

## 3. Verified RCS Parsing & Calculation Pipeline

### 3.1 `SensorData` (`live_SensorData.cs`) & `RCSValues` (`live_RCSValues.cs`)
- `SensorData` stores `_minRCS`, `_maxRCS`, `_size`, `_frontalAreaM2`, `_sideAreaM2`, `_bottomAreaM2`, `_visibilityFromFront`, `_transientMaxRCS`, `_hasTransient`, and `_vidIncrease` / `_vidIncreaseEndTime`.
- `SensorData.ReadSensorData` (`live_SensorData.cs:214-233`):
  - Reads `[SensorData] RCS` (default `"Medium"`). Parses float directly or maps keyword via `Globals.RcsValues.getRCSValue(...)`:
    - `VeryTiny` `0.001f`, `Tiny` `0.01f`, `VerySmall` `0.1f`, `Small` `1f`, `SemiSmall` `10f`, `Meager` `50f`, `Medium` `100f`, `SemiLarge` `1000f`, `Large` `10000f`, `VeryLarge` `100000f` (`live_RCSValues.cs:38-47`).
  - Reads `FrontalArea`, `SideArea`, `BottomArea` from **`[General]`** (defaults `-1f`).
  - `_minRCS = Globals.RcsValues._frontalToBroadsideFactor * _maxRCS` (default factor `0.5f`). If `_frontalAreaM2 > 0f && _sideAreaM2 > 0f`, overrides `_minRCS = Mathf.Clamp(_frontalAreaM2 / _sideAreaM2, 0.02f, 1f) * _maxRCS`.
- **Critical Gotcha — `AmmunitionParameters` (`live_AmmunitionParameters.cs:1444-1467`)**:
  - Reads `_frontalAreaM2`, `_sideAreaM2`, `_bottomAreaM2` from `[General]`, and `_maxRCS = iniHandler.readValue("SensorData", "RCS", "Medium")`.
  - When an ammunition/pod/fuel-tank `.ini` omits `[SensorData] RCS` (e.g., `usmc_tank_230_av-8b.ini`, `usn_aaq-28_litening.ini`, `usn_ter_gbu12.ini`), **`ap._maxRCS` silently defaults to `100f` (`Medium` = frigate-sized!)**, AND newer Workshop INIs store `FrontalArea`/`SideArea` under `[Measured]` rather than `[General]`, leaving `ap._sideAreaM2 == 0f`!

### 3.2 `SensorUtils.calculateTargetReflectionValue` (`live_SensorUtils.cs:129-167`)
- Exact 6-parameter signature:
  ```csharp
  public static SensorEcho calculateTargetReflectionValue(
      Vector3 ownPosition,
      Vector3 ownTrajectory,
      ObjectBase targetObject,
      float minReflection,
      float maxReflection,
      SensorEcho scratch = null)
  ```
- Vanilla computes `num = Vector3.Angle(ownTrajectory, targetObject.getTransform().forward)` and `t = 1f - Mathf.Abs(num - 90f) / 90f`, setting `sensorEcho._rcs = Mathf.Lerp(minReflection, maxReflection, t)` (or `maxReflection` for `Chaff`/`Noisemaker`).
- **Two Critical Side Effects in Vanilla**:
  1. **Submerged Submarine Mast Check (`151-164`)**: If `targetObject is Submarine sub && sub.isSubmerged()`, `raisedMastsCount > 0` overwrites `sensorEcho._rcs` using sea-state attenuation (`0.01f * raisedMastsCount` divided by `10^(seaState/10)`).
  2. **Visual Identification Reuse (`392`, `536`)**: Visual/IR sensors ALSO call `calculateTargetReflectionValue(..., num2, 1f, scratch)` and `calculateTargetReflectionValue(..., 1f, 1f, scratch)`! Any Harmony patch on `calculateTargetReflectionValue` **must** guard with a `[ThreadStatic]` radar context flag set around `RadarCalculator.createRadarEcho` (or verify `targetObject._sensorData` ranges) so optical/IR visual identification ranges are never corrupted.
- Always preserves `scratch ?? Globals._sensorEchoes.getFreeInstance()`, `_emittingSensorSystems.Clear()`, and `sensorEcho._signalValue = sensorEcho._rcs;`.

### 3.3 Radar Detection & FCR Call Paths
1. **Search Radars (`live_SearchRadar.cs:106`)**:
   - Throttled by `SweepPeriod()` + `_nextPaintTime` and `SensorSystemsLink` frame-slicing.
   - Calls `RadarCalculator.createRadarEcho(_parentRadarSystem.SensorPosition, listOfAllObject, _rp._waveLength, _rp._gainFactor, _rp._peakPower, _homeObject._ECMSystemsTryingToJamMe, _rp._frequency, _homeObject._crew, out sensorEcho, ignoreAspect: false, ...)`, then `RadarCalculator.ApplyLookdownPenalty` (`110`).
2. **`RadarCalculator` (`live_RadarCalculator.cs`)**:
   - Two `createRadarEcho` overloads (`103`, `109`) — the 15-parameter overload computes `ownTrajectory = potentialContact.transform.position - sourcePosition`, `minReflection = ignoreAspect ? sensorData._maxRCS : sensorData._minRCS`, calls `SensorUtils.calculateTargetReflectionValue(..., scratch)`, solves `BaseMaxDetectionRangeMeter`, applies `SeaState > 1` surface clutter (`0.95..` factor), and applies `ApplyJammingToDetectionRange`.
   - Two `GetFCRDetectionRange` overloads (`154`: 12-param; `160`: 5-param wrapping the 12-param overload).
3. **Fire Control Radars (`live_SensorSystemRadar.cs:394-463`)**:
   - `GetRange` / `GetRangeInternal`:
     - If `_type == RadarType.Targeting`: calls 5-param `RadarCalculator.GetFCRDetectionRange(base.SensorPosition, targetObject._sensorData._maxRCS, this, targetObject, options)` (`447`) — **hardcoded `_maxRCS`, ignoring aspect!**
     - Otherwise: calls `RadarCalculator.createRadarEcho(sensorPosition, targetObject, this, out var sensorEcho, ignoreAspect: true, options, _rangeQueryEcho)` (`453`).
   - **Important Warning (`live_WeaponSystem.cs:852`)**: `WeaponSystem.FCRDetectionRange` ALSO calls the **12-parameter** `RadarCalculator.GetFCRDetectionRange` passing **the friendly missile's** `ammo._ap._maxRCS` to estimate radar-to-missile command link range! Never treat the `rcs` parameter of the 12-param overload as target aircraft RCS unless scoped to `targetObject`.
4. **Pre-Launch FCR Check (`live_WeaponSystem.cs:796-815`)**:
   - `CheckTargetIsDetectableByRadar` calls `RadarCalculator.createRadarEcho(position, targetObject, ssr, out sensorEcho, ignoreAspect: true, options)`.
5. **Active Radar Missile Seekers (`live_ActiveRadarSeeker.cs:146, 164-166`)**:
   - Calls `RadarCalculator.createRadarEcho(_ammoObject.transform.position, item3, _waveLength, ..., out var sensorEcho)` with default `ignoreAspect = false`. Also enforces `_ap._sizeGate` against `item3._sensorData._maxRCS` vs `_originalTargetSize` (`146`).

## 4. Aircraft Lifecycle, Hardpoints, Containers & Weapon Bay State

1. **Initialization Order**:
   - `AircraftLoader.loadAircraftFromInternalResources` (`live_AircraftLoader.cs:10-455`) sets `aircraft.setSensorData(new SensorData("aircraft", aircraftIniName))` (`35`), calls `ObjectBaseLoader.LoadCommonData(aircraft, ap, iniHandler)` (`40`) which calls `LoadWeaponSystems` (`live_ObjectBaseLoader.cs:2150`), and calls `ApplyLoadoutInfluences(ap)` (`452`).
   - `Aircraft.init(AircraftParameters)` (`live_Aircraft.cs:725`) and `Helicopter.init()` (`live_Helicopter.cs:230`) run on `Aircraft`/`Helicopter` initialization. (Note: `Aircraft.CommonInit` and `Aircraft.Destruction` do **not** exist in Sea Power; destruction goes through `ObjectBase.destroyObject` at `live_ObjectBase.cs:9464` and `OnDestroy` at `2820`, or `notifyOfExternalDestruction` at `6904`.)
2. **Weapon System Identity**:
   - `BaseSystem` (`BaseSystem.cs:12`) is a plain C# class (`INotifyPropertyChanged`), **NOT** a `UnityEngine.Object` — it has **no `GetInstanceID()`**. Use object reference keys (`ConditionalWeakTable<WeaponSystem, ...>`) or `_sectionName` / system index.
3. **Hardpoints & Containers (`live_WeaponSystemHardpoint.cs`)**:
   - Loaded munitions populate `_weapons` (`List<WeaponBase>`, line `43`) and `_loadedAmmunitionCount` (`Dictionary<string, int>`, `live_WeaponSystem.cs:120`).
   - `LoadWeaponContainer` (`315-357`) handles `Type=Container` items (e.g., `usn_ter_gbu12`, `usn_aaq-28_litening` targeting pod, `usmc_25mm_gunpod`, ECM pods). Containers attach 3D models (`LoadWeaponContainerObject`) and add mass/fuel, **without creating a `WeaponBase` entry in `_weapons` unless they contain child `NumberOfAttachments` weapons**! Thus external pods and empty racks live in container loads / `SubmodelsToHide` rather than `_weapons`.
   - Droppable fuel tanks (`Ammunition.Type.Fueltank`) **do** enter `_weapons` (`live_WeaponSystemHardpoint.cs:693, 1096`) and drop via `WeaponBase.DiscardFromLauncher` / `CommonLaunchSettings` (`live_WeaponBase.cs:2053, 2105`).
4. **Release & Save/Load Paths**:
   - Hardpoint release runs `WeaponSystemHardpoint.launch(...)` (`1601-1667`), calling `weaponBase.Container_Launch(...)` -> `CommonLaunchSettings(...)` (`live_WeaponBase.cs:2105`) and `_weapons.RemoveAt(num)` (`1661`).
   - Save-game / partial loadout restoration runs `WeaponSystem.LoadAmmoCountFromFile` (`live_WeaponSystem.cs:335-425`), removing excess `_weapons` directly without calling `Launch`!
5. **Native Bay Door State Machine (`live_WeaponSystemHardpoint.cs:1180-1186, 1521-1599`, `BaseSystem.cs:89-91`)**:
   - Internal bays already use Sea Power's native animation state machine:
     - Hardpoints check `(range - num3) / speed < 10f` and call `openSystem()`, transitioning `WeaponSystem._systemState` (`public`) through `OpeningSystem` -> `SystemOpen` -> `ClosingSystem` -> `SystemClosed`.
     - **Post-Release Close Delay (`live_WeaponSystemRecord.cs:20-21`, `live_WeaponSystemHardpoint.cs:1140-1154`)**: `WeaponSystemRecord.MoveToRestPositionTime` defaults to **`30f` seconds** across hardpoints/turrets unless overridden. Consequently, vanilla `WeaponSystemHardpoint.OnUpdate()` leaves internal stealth weapon bay doors open for 30s after the last release before calling `closeSystem(0f)`. `DynamicRcsManager` clamps `ws._vwp._moveToRestPositionTime` to `StealthBayDoorCloseDelaySeconds` (`3.0f` default) on stealth aircraft internal bays.
     - Launcher bays (e.g., F-22 side bays `Type=Missile`) use `Container1_OpenHatchAnimation` and `WeaponSystem._engageState` (`OpeningHatches`, `ClosingHatches`).
     - **Engine Bug in `HideWeaponsInsideSystem`**: `WeaponSystemHardpoint.LoadFromInI` (`683`) sets `_alwaysDisplayWeaponsOnSystem = ini.readValue(sectionName, "HideWeaponsInsideSystem", defaultValue: true)`, which in `HideWeapons` (`1780`) keeps weapons *visible* when `HideWeaponsInsideSystem=True`! Do **not** rely solely on `_alwaysDisplayWeaponsOnSystem` to classify internal bays; check `_openSystemAnimation != null`, hatch animations (`_vwp._numberOfHatchesPerContainers > 0`), and bay/internal naming.
6. **Missile Motor Plume Check (`live_Missile.cs:1556-1566`, `live_MissileSimulator.cs:2403-2474`)**:
   - Live `Missile.IsMotorBurning` directly evaluates `MissileSimulator.CalculateThrustOverTime(_ap, _airLaunched, (float)(GameTime.missionElapsedTime - _boosterEffectStartTime), GameTime.fixedDeltaTime) > 0f`.
   - `MissileSimulator.GetAccelerationTimes(ap, isAirLaunched)` returns `(primaryTime, secondaryTime)` (`_accelerationTime`, `_sustainerBurnTime` for `KinematicsLevel.Full`). Note that `KinematicsLevel.None` with default `_accelerationTime == 6f` sets `Item1 = 9999999f` in `CalculateThrustOverTime`, so `TurbojetCruise` / `StealthTurbojetCruise` missiles must cap booster duration via `MaxBoostSeconds` and ignore `_airLaunched` turbojet cruise.
7. **Vessel Initialization & Compartment Damage (`live_Vessel.cs:215`, `live_Compartments.cs:307-332, 468-493, 1341-1357`)**:
   - `Vessel.init(VesselParameters)` initializes the ship; `Vessel._compartments` (`public`) exposes `TotalIntegrity` (`float`), `_maxTotalIntegrity` (`float`), `IntegrityPercentage` (`0..100f`, initialized to `1f` before first `OnUpdate()`), `_currentFires` (`DamageValues.FireType[]`: `No=0`, `SelfExtinguishing=1`, `Moderate=2`, `Severe=3`), and `_isSinking` (`bool`).
8. **Internal Bay Rack vs. External Pylon Exclusion (`usn_f-35c.ini`)**:
   - `StrikePrecision` keeps `bru-61a_left`/`bru-61a_right` active inside the internal bay while hiding external wing pylons (`wing_pyl_*`), and `usn_f-35c.ini` defines unused `pyl_inner`/`pyl_outer` submodel entries. External pylon detection in `DynamicRcsManager.IsExternalPylonSubmodelName` explicitly excludes `"bru-61"`, `"bru61"`, `"bay"`, `"internal"`, `"hatch"`, `"door"`, `"_d"`, and `"pyl_inner"`/`"pyl_outer"`.
9. **Multifunction / AESA Launch Checks & Active Seeker `_sizeGate`**:
   - Both `RadarType.Targeting` (`GetFCRDetectionRange`) and multifunction/AESA launch range checks (`GetRangeInternal` else-branch + `WeaponSystem.CheckTargetIsDetectableByRadar`) bypass aspect in vanilla. `FireControlAspectPatches` scopes both via `FcrEvalContext` with true 3D `SensorPosition`.
   - `ActiveRadarSeeker` (`live_ActiveRadarSeeker.cs:146`) gates candidate echoes against `target._sensorData._maxRCS` vs `_originalTargetSize`; keeping `_sensorData` unmutated prevents mid-flight store drops from falsely breaking active radar missile locks.

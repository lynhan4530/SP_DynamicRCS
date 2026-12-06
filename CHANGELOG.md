# Changelog — Sea Power Dynamic RCS (`SP_DynamicRCS`)

## [0.2.2] - 2026-12-06 (External Store & Beast-Mode Recalibration)

### Changed
- **Eliminated `PylonCavityFloor` Double-Counting (`DynamicRcsManager.RecomputeUnitProfile`)**: Store entries in [store_rcs_profiles.csv](file:///G:/Project/SP_DynamicRCS/data/rcs_tables/store_rcs_profiles.csv) already include their pylon/rail hardware; `PylonCavityFloor` (`0.45×` nose, `0.90×` broadside) now acts as a per-station minimum floor via `Mathf.Max` rather than stacking additively on top of every mounted weapon.
- **Broadside Fuselage Shadowing for Wing Stores & Empty Pylons (`DynamicRcsManager.RecomputeUnitProfile`)**: Added near-wing/far-wing broadside shadowing weights (`1.00, 0.25, 0.55, 0.20, 0.45, 0.20`) so opposite-wing stores behind the fuselage are not double-counted at 90° beam aspect, with matching pair shadowing (`0.70, 0.40, 0.30`) on residual empty pylon floors.
- **Updated F-35 Beast Mode Calibration**: F-35C `AntiShipHeavy` (4× JSM + 2× AIM-9X) now evaluates around `~0.61 m²` nose / `~1.06 m²` broadside, and full heavy bomb Beast Mode (4× GBU-31 + 2× AIM-9X) around `~0.98 m²` nose / `~1.76 m²` broadside.

### Fixed
- **Adaptive 6-Decimal RCS Readout (`DynamicRcsOverlay`)**: Ultra-low-RCS stealth missiles and aircraft (`< 0.001 m²`, such as *Pacific 2027* `AGM-158C-3` at `0.00002 / 0.00004 m²`) now display up to 6 decimal places in the `Ctrl+Shift+F10` overlay instead of rounding down to `0 m²`.

## [0.2.1] - 2026-12-01 (F10 Telemetry & Quick-Pick Polish)

### Improved
- **Enemy-Preferred Telemetry (`DynamicRcsManager`, `UnitRcsProfile`, `DynamicRcsOverlay`)**: Friendly guidance/datalink checks (such as a ship tracking its own launched missile) no longer overwrite recent hostile radar hits in the `Ctrl+Shift+F10` overlay, and friendly-only hits are tagged `[Friendly]`.
- **Aspect-Matched Range Comparison (`DynamicRcsOverlay`)**: `Final Echo RCS` now compares against vanilla's RCS **at the same aspect angle** (`vs Vanilla X m²: Y× range`) instead of always dividing by broadside `_maxRCS`.
- **Deduplicated `Missiles` Quick-Pick (`DynamicRcsOverlay`)**: Limits `Missiles` Quick-Pick to one button per missile type/side so multi-missile salvos no longer crowd out enemy missiles.

## [0.2.0] - 2026-12-01 (Phase 2: Missile Motor Plumes & Surface Ship Aspect / Battle Damage)

### Added
- **Missile Rocket Motor Exhaust Plume RCS (`DynamicRcsManager.EvaluateMissileRcs`, [missile_rcs_profiles.csv](file:///G:/Project/SP_DynamicRCS/data/rcs_tables/missile_rcs_profiles.csv))**:
  - Evaluates live `Missile.IsMotorBurning`, `_isBoosterEffectStarted`, `_boosterEffectStartTime`, and `MissileSimulator.GetAccelerationTimes` to distinguish **Boost**, **Sustainer**, and **Coast/Glide** phases.
  - Classifies missiles into `SolidRocket`, `DualPulseOrRamjet`, `BallisticOrHypersonic`, `TurbojetCruise`, `StealthTurbojetCruise`, and `GlideUnpowered`:
    - Solid-rocket / ramjet / hypersonic missiles gain aspect-weighted ionized exhaust plume RCS during boost (`~2.8×–3.5×` side/rear) and sustainer (`~1.7×–2.2×`), with body-shielded nose spillover (`0.08×`) and rear nozzle exposure (`1.15×`), dropping back to `1.0×` during unpowered coast.
    - Subsonic turbojet & stealth cruise missiles (`JSM`, `AGM-158`, `RGM-184`, `Harpoon`, `Tomahawk`, `YJ-83`) apply plume only during brief surface-launched solid booster burn (`!_airLaunched`, capped by `MaxBoostSeconds`) and remain unplumed during turbojet cruise.
- **Surface Ship Horizontal Aspect, Missing Bow-Ratio Fix & Battle Damage/Fire Degradation (`DynamicRcsManager.EvaluateVesselRcs`, [vessel_rcs_profiles.csv](file:///G:/Project/SP_DynamicRCS/data/rcs_tables/vessel_rcs_profiles.csv))**:
  - Preserves every ship's vanilla/Workshop broadside RCS (`_maxRCS`) while fixing Workshop stealth/modern warships that omit `FrontalArea`/`SideArea` (and thus default to `0.5×` in vanilla) with curated `Stealth` / `ReducedLO` / `Conventional` bow-to-beam ratios.
  - Locks vessel aspect strictly to the horizontal XZ plane (eliminating false look-down RCS inflation from high-altitude AWACS/fighters), adds a `sin^6(az)` broadside specular flash, and models stern/transom asymmetry (`1.15×–1.25×` bow).
  - Reads live `Vessel._compartments` (`TotalIntegrity`, `IntegrityPercentage`, `_currentFires`, `_isSinking`) with zero GC to degrade RCS stealth-sensitively (`Stealth` up to `3.8×–5.0×`, `ReducedLO` up to `2.1×–3.0×`, `Conventional` up to `1.30×–1.35×`).
- **Lifecycle, Radar, FCR & ExtendedGuidance Parity (`LifecycleAndStoresPatches`, `RadarEchoAndAspectPatches`, `FireControlAspectPatches`, `EgBridge`)**:
  - Added `VesselInitPatch` (`Vessel.init`) and expanded radar/FCR/`EgBridge` hooks to `Missile` and `Vessel` targets (feeding exact horizontal-plane vessel RCS to `ExtendedGuidance.Runtime.MakeEcho` so EG's 3D kernel cannot distort look-down ship aspect).
- **Multi-Domain `Ctrl+Shift+F10` Diagnostics & Phase 2 Test Missions**:
  - Upgraded [DynamicRcsOverlay.cs](file:///G:/Project/SP_DynamicRCS/DynamicRcsMod/UI/DynamicRcsOverlay.cs) with Air / Ships / Missiles quick-pick tabs, live Missile Plume and Vessel Integrity/Fire telemetry, and live Phase 2 config toggles (`EnableMissilePlumeRcs`, `EnableVesselAspectRealism`, `EnableVesselDamageAndFireRcs`).
  - Added `TC-06` (`DynamicRCS-TC06-Missile-Plumes.ini`) and `TC-07` (`DynamicRCS-TC07-Ships-Aspect-Damage.ini`) to [tests/missions/](file:///G:/Project/SP_DynamicRCS/tests/missions) and `StreamingAssets/user/missions/`.

## [0.1.6] - 2026-12-01 (Preserve Clean Stealth INI Baselines)

### Fixed
- **Clean Stealth INI Baseline Preservation (`DynamicRcsManager.InitializeBaseline`, `DynamicRcsOverlay`)**:
  - Stealth aircraft whose INI `[SensorData] RCS` already defines a clean stealth baseline (`<= 0.05 m²`, such as *Pacific 2027*'s `F-35C` `0.00012 / 0.00024 m²`, `F-35B`, `J-35`, `J-36`, `J-50`, and `B-2`) now preserve their exact INI `Min`/`Max` baseline when flying clean instead of being inflated by [aircraft_clean_baselines.csv](file:///G:/Project/SP_DynamicRCS/data/rcs_tables/aircraft_clean_baselines.csv) (`47 nm` Type 055 detection vs `F-35C` stays `47 nm` instead of jumping to `80 nm`).
  - Lowered internal safety RCS floor from `0.0001` to `1e-6 m²` so ultra-low-RCS stealth INIs (`J-36`, `J-50`) are not clamped upward.
  - Non-stealth 4th/4.5-gen tactical fighters continue using curated clean baselines to strip baked-in combat loads.

## [0.1.5] - 2026-11-28 (F-35B/C Sidewinder-Only Stealth Compromise)

### Added
- **F-35B/C Wingtip Sidewinder Stealth Exception (`DynamicRcsManager`, `DynamicRcsConfig`, `UnitRcsProfile`, `DynamicRcsOverlay`)**:
  - Added `F35WingtipSidewinderStealthException` (default `true`, also live-toggleable in `Ctrl+Shift+F10`): treats `F-35B` and `F-35C` loadouts carrying only external wingtip Sidewinders (`AIM-9*`) with no other non-stealth external weapons, pods/racks, or inner/mid wing pylons as clean stealth (`0 m²` store/pylon penalty).
  - Protected via `HadNonExemptExternalAtSpawn` and `HasNonWingtipPylonsVisible` so Beast-Mode jets never falsely revert to stealth after expending bombs or anti-ship missiles.
- Updated TC-01 documentation row for `F-35C #4` (`Default` wingtip AIM-9X loadout).

## [0.1.4] - 2026-11-28 (Diagnostics Painter/Aspect Readout & EG Sine-Curve Parity)

### Improved
- **F10 Diagnostics Telemetry (`UnitRcsProfile`, `DynamicRcsOverlay`, `RadarEchoAndAspectPatches`, `FireControlAspectPatches`, `EgBridge`)**:
  - Added zero-GC `LastObserverUnit` and `LastHitWasRear` tracking across vanilla search/FCR radar checks and `ExtendedGuidance` sweeps.
  - Updated `Ctrl+Shift+F10` overlay to show **which unit painted the aircraft**, **Nose vs. Tail** aspect indicator, and **sweep age in seconds** (`X.Xs ago`) so slow-sweeping radars (e.g., E-2D `6 RPM`) are immediately distinguishable from fresh ship/fighter hits.
- **ExtendedGuidance Curve Parity (`DynamicRcsManager.GetDynamicBoundsForEg`)**: Aligned `profile.LastFinalRcs` with ExtendedGuidance's exact `Kernel.Evaluate` sine-aspect equation (`RcsMin + (RcsMax - RcsMin) * sqrt(1 - cos^2(az))`) so telemetry matches live EG radar/seeker calculations identically.

## [0.1.3] - 2026-11-28 (Stealth Bay Quick-Close & Overlay Fixes)

### Changed
- **Stealth Weapon Bay Quick-Close Delay (`DynamicRcsManager`, `DynamicRcsConfig`)**: Added `StealthBayDoorCloseDelaySeconds` (default `3.0s`) overriding vanilla Sea Power's hardcoded `30s` `WeaponSystemRecord.MoveToRestPositionTime` on internal bays of stealth aircraft, so bay doors close promptly (~6–7s total open cycle) after weapon release instead of staying wide open for 30+ seconds.
- **Test Case 1 (`DynamicRCS-TC01-Stealth-vs-BeastMode.ini`)**: Switched Blue `F-35C` units from `WeaponStatus=Free` to `Hold` so Beast-Mode external stores remain mounted for baseline inspection before manually firing.

### Fixed
- **Overlay `51s` Hold Formatting Bug (`DynamicRcsOverlay`)**: Fixed custom format typo (`:0.1` printing literal `1` after `5`) and added `UnitRcsProfile.LastBayPhysicallyOpen` so physically open doors display `(doors open, ...)` and post-close hold displays `({holdRemaining:0.0}s hold, ...)`.
- **Non-Stacking Bay Bloom Hold (`DynamicRcsManager.EvaluateBayDoorBloom`)**: Extracted shared helper between `EvaluateDynamicRcs` and `GetDynamicBoundsForEg` and stamped `LastBayOpenTime` on the closed-to-open transition (plus weapon launch) so the `5.0s` minimum hold no longer resets on every sweep while doors are closing.

## [0.1.2] - 2026-11-28 (ExtendedGuidance Telemetry & Aspect Parity)

### Fixed
- **Live Telemetry Under `ExtendedGuidance`**: Updated `DynamicRcsManager.GetDynamicBoundsForEg` so `ExtendedGuidance` search/seeker radar sweeps populate `LastEvalTime`, `LastAzimuthDeg`, `LastBankOrElevDeg`, `LastBayOpen`, `LastBayHoldRemaining`, `LastFinalRcs`, and `LastEvalSource` (`"EG Radar/Seeker"`), instead of leaving the F10 overlay at `"Awaiting first radar sweep"`.
- **Aspect & Shielding Parity in `EgBridge`**: Added rear-quarter exhaust aspect (`TailAspectMultiplier`) and dorsal bay-bloom shielding (`upDot < -0.5f`) to `GetDynamicBoundsForEg` to match the vanilla `EvaluateDynamicRcs` physics model.
- **Bridge Hit Counter & Diagnostics**: Added `EgBridge.MakeEchoHits` and one-shot error reporting in `EgBridge.MakeEchoPostfix<TEcho>`, displayed in the F10 overlay.

## [0.1.1] - 2026-11-28 (Hotfix)

### Fixed
- **Lifecycle Harmony Ambiguity**: Split `LifecycleAndStoresPatches` into individual patch classes with explicit parameter signatures so `ObjectBaseLoader.LoadWeaponSystems` overloads no longer trigger `AmbiguousMatchException`.
- **`ExtendedGuidance` Seeker Bridge**: Replaced `DynamicMethod` Harmony postfix with a closed-generic `MakeEchoPostfix<TEcho>` using `TypedReference.SetValueDirect` so HarmonyX patches `ExtendedGuidance.Runtime.MakeEcho` cleanly without throwing.
- **Large Aircraft / Bomber / AWACS Heuristic**: Restricted the `4th-gen` baked-RCS normalization clamp (`[4, 16] m²`) to non-large tactical fighters (`<= 80 m²`), preserving real-world RCS on heavy bombers, AEW&C, MPA, tankers, and transports (e.g., `wp_tu-95rt` stays `232.7 / 300 m²`).
- **F10 Overlay Polish & Recompute**: Replaced unsupported `<code>` IMGUI tags, adjusted the `X` close button away from the scrollbar, surfaced accurate `EgBridge` hook/error status, and refreshed baselines immediately on `Force Recompute` or baseline toggle changes.

## [0.1.0] - 2026-11-27 (Phase 1: Aircraft & Helicopters)

### Added
- Standalone BepInEx 5 + Anchor Chain dual-entry plugin (`DynamicRcsMod.dll`, GUID `com.dynamicrcs.seapower`).
- **Curated & Data-Driven RCS Tables** (`data/rcs_tables/aircraft_clean_baselines.csv`, `data/rcs_tables/store_rcs_profiles.csv`, `RcsTables.cs`):
  - Clean airframe nose/broadside baselines for 5th-gen stealth, 4.5-gen reduced-RCS, 4th-gen fighters, and legacy aircraft, with automatic fallback for unindexed Workshop aircraft.
  - Store/pylon profiles for drop tanks, targeting/ECM/gun pods, MER/TER racks, external stealth cruise missiles (`JSM`, `AGM-158`), AAMs, and guided/iron bombs, plus `[Measured]`/`[General]` area fallback (eliminating Sea Power's `100.0 m²` `"Medium"` missing-RCS default).
  - Stealth conformal pod flag (`IsStealthPod`) for `usn_f-35_gun_pod` so it does not trigger non-LO pylon cavity penalties.
- **Event-Driven Deterministic Store & Pylon Tracking** (`LifecycleAndStoresPatches.cs`, `DynamicRcsManager.cs`):
  - Tracks attached `Type=Container` items via `LoadWeaponContainer` keyed by `ConditionalWeakTable<WeaponSystem, ...>`.
  - Recomputes remaining mounted external weapons, pods/racks, fuel tanks, and visible external pylons (`obp._objectsDictionary` / `_subModelsToHide`, excluding internal `bru-61a` bay racks) on init, launch, fuel tank discard, and save-game load (`LoadAmmoCountFromFile`), cleaning up on unit destruction.
- **Zero-GC 3D Aspect & Internal Bay-Door Bloom** (`RadarEchoAndAspectPatches.cs`):
  - `[ThreadStatic]` `RadarEvalContext` around 15-param `RadarCalculator.createRadarEcho` isolates radar calls from Visual/IR sensors and preserves submerged submarine raised-mast sea-state RCS and `Chaff`/`Noisemaker`.
  - Aircraft/helicopter 3D aspect blends horizontal azimuth, smooth wing-planform roll/elevation glint above `25°`, and rear-quarter exhaust multiplier.
  - Native internal bay door bloom (`SystemState` / `EngageState`) with configurable minimum hold window (`5.0s`) so opening stealth bays cannot slip invisibly between search radar sweeps.
- **Fire Control Radar (FCR) & Multifunction Launch Aspect Realism** (`FireControlAspectPatches.cs`):
  - Scopes `SensorSystemRadar.GetRangeInternal` and `WeaponSystem.CheckTargetIsDetectableByRadar` with true 3D `SensorPosition` and enables aspect-aware RCS on both 5-param `GetFCRDetectionRange` (`RadarType.Targeting`) and multifunction/AESA radar range checks (`ignoreAspect: false`).
- **Cross-Mod Interop & F10 Diagnostics** (`EgBridge.cs`, `DynamicRcsOverlay.cs`, `DynamicRcsConfig.cs`):
  - Non-mutating `_sensorData` design with `Priority.Last` additive band-factor extraction preserves *Pacific 2027* `BandRcsPatch` low-band stealth scaling and vanilla `ActiveRadarSeeker._sizeGate`.
  - Lazy zero-dependency reflection bridge for *ExtendedGuidance* `Runtime.MakeEcho`.
  - `Ctrl+Shift+F10` / F10 Developer Menu (`DM`) live diagnostic window with per-unit store/pylon/bay/aspect breakdown and live BepInEx feature toggles.

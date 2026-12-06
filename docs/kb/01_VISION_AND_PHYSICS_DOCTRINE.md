# 01 — Vision & Real-World EM Scattering Physics Doctrine

## 1. Why `SP_DynamicRCS` Exists (Vanilla Engine Gaps)

*Sea Power: Naval Combat in the Missile Age* models Radar Cross Section (RCS) using a static 1980s-style approximation:
1. **Static Spawn-Time Signatures**: `_sensorData._maxRCS` and `_minRCS` are parsed once from unit `.ini` files and never change when external bombs, missiles, drop tanks, or pods are mounted or released.
   - **Result — The "Beast Mode" Stealth Exploit**: An F-35C (`usn_f-35c.ini`, `RCS=0.001`) carrying external wing pylons and four JSMs or 2,000 lb JDAMs only pays a fuel/range penalty (`_loadoutMass`), while remaining just as invisible to enemy air-defense radars as a clean internal-only stealth airframe.
   - **Result — Static 4th-Gen Airframes**: An F-15C (`usaf_f-15c.ini`, `RCS=50`) or Su-27 carries the exact same $50\,\text{m}^2$ broadside RCS whether loaded with 8 missiles and 3 external drop tanks or flying home completely clean.
2. **1D Yaw-Only Aspect**: `SensorUtils.calculateTargetReflectionValue` computes aspect strictly from `Vector3.Angle(ownTrajectory, targetTransform.forward)`. Banking $75^\circ$ into a radar beam exposes zero extra wing planform return, and nose-on vs. tail-on (hot jet exhaust cavity/turbine blades) are treated identically (`t = 0` at both $0^\circ$ and $180^\circ$).
3. **Fire Control Radar (FCR) Broadside Cheat**: `SensorSystemRadar.GetRangeInternal` (`Targeting`) passes `targetObject._sensorData._maxRCS` directly to `RadarCalculator.GetFCRDetectionRange`, bypassing aspect calculations altogether.
4. **No Bay-Door Bloom or Rocket Plume Transients**: Internal stealth weapon bays (`Bay_Open` / `Open_Main_Bay`) open for seconds before and during weapon release in real life—creating massive cavity scattering spikes—while vanilla treats stealth bays as permanently sealed. Likewise, rocket motor burn plumes (`CalculateThrustOverTime > 0`) add no radar reflection during boost.

`SP_DynamicRCS` fixes these gaps at runtime with **zero `.ini` file overrides** so Vanilla and Workshop units behave authentically out of the box.

---

## 2. Core Radar Physics & Detection Range Scaling

In Sea Power's radar equation (`RadarCalculator.BaseMaxDetectionRangeMeter`), unjammed free-space detection range scales with the **fourth root** of RCS ($\sigma$):

$$R_{\max} \propto \left(\frac{P_{\text{peak}} \cdot G^2 \cdot \lambda^2 \cdot \sigma}{(4\pi)^3 \cdot P_{\min}}\right)^{0.25} \implies \frac{R_{\text{new}}}{R_{\text{old}}} = \left(\frac{\sigma_{\text{new}}}{\sigma_{\text{old}}}\right)^{0.25}$$

Key physical intuition:
- Increasing $\sigma$ by **$16\times$ (+12 dBsm)** doubles radar detection range ($2.0\times$).
- Increasing $\sigma$ from $0.001\,\text{m}^2$ (clean F-35) to $\sim 1.0\text{--}1.8\,\text{m}^2$ (Beast Mode with external racks & stores — **$1,000\text{--}1,800\times$ / +30.0–32.6 dBsm**) increases radar detection range by $(1000)^{0.25} \approx \mathbf{5.62\times}$ to $(1800)^{0.25} \approx \mathbf{6.51\times}$ (horizon-permitting).
- Conversely, partial expenditure (e.g., dropping 2 of 4 external bombs) reduces total external RCS incrementally rather than back to clean stealth, because remaining stores and empty pylons still scatter radar energy.

---

## 3. Electromagnetic Scattering Principles by Platform Class

### 3.1 Aircraft & Helicopters
Real-world aircraft RCS is **not** a simple arithmetic sum of isolated clean-space weapon values ($\sigma_{\text{airframe}} + \sum \sigma_{\text{weapon}}$):

1. **Pylon–Wing–Store Dihedral & Cavity Interference**:
   - Mounting an unshielded weapon or drop tank on an under-wing pylon creates sharp **$90^\circ$ dihedral and trihedral corner-reflector geometry** between the flat wing undersurface, the vertical pylon, sway braces, umbilical connectors, and the cylindrical store casing.
   - Example: An AGM-158C LRASM (`usn_agm-158c-3.ini`, `RCS=0.0024`) or JSM (`0.00019`–`0.002`) is a stealthy airframe by itself, yet mounting it externally on an F-35 pylon exposes the non-LO pylon/rack hardware and wing-store corner junctions, enforcing a per-station cavity floor (`PylonCavityFloor`) rather than allowing stealth missile skin values to under-predict external pylon returns. At broadside (`90°` beam), opposite-wing stations are fuselage-shadowed (`1.00 / 0.25 / 0.55 / 0.20 / 0.45 / 0.20`) so far-wing stores are not counted at full unoccluded beam RCS.
2. **Empty Pylon / Rack Residual Signature**:
   - After bombs or missiles release, non-jettisonable pylons and ejector racks (`TER`, `BRU-61A`, wing rails) remain bolted to the wing. Even empty, these vertical leading edges and sway braces keep RCS well above a clean stealth airframe (`~0.1–0.6+ m²` vs `0.001 m²`). Only when pylons are physically omitted on clean loadouts (e.g., `SubmodelsToHide` hiding `wing_pyl_inner`, `wing_pyl_outer`, etc.) is the airframe truly clean.
3. **4th-Generation Vanilla Baseline Warning**:
   - Many vanilla and legacy Workshop 4th-gen aircraft `.ini` files already have combat-loaded RCS baked into `SensorData.RCS` (e.g., `usaf_f-15c.ini` has `RCS=50`). Adding external store RCS blindly on top of $50\,\text{m}^2$ risks double-counting unless clean airframe baselines vs. baked-in `.ini` values are explicitly normalized.
4. **3D Azimuth, Elevation/Roll Bank, and Tail Aspect**:
   - **Nose-on ($0^\circ$ level)**: Lowest RCS due to radome/intake/chine shaping (`_minRCS`).
   - **Broadside ($90^\circ$)**: Fuselage side and vertical stabilizers (`_maxRCS`).
   - **High-G Bank / Belly / Dorsal Glint**: Rolling $60^\circ$–$90^\circ$ turns the large flat wing planform and intake lips normal to the radar wave, spiking return toward or beyond broadside $\sigma_{\max}$.
   - **Tail-on ($180^\circ$)**: Vanilla sets $180^\circ$ equal to $0^\circ$ (`_minRCS`). In reality, non-shrouded circular exhaust nozzles and hot turbine cavities typically exhibit higher rear-sector RCS than stealth-shaped noses (except specialized dorsal-shielded flying wings like B-2/B-21).
5. **Internal Weapon Bay Door Bloom**:
   - Stealth fighters (`F-35`, `F-22`, `J-20`, `Su-57`) keep weapons inside internal bays (`BombBay1`, `Main_Bay`, `Left_Bay`, `Right_Bay`). When bay doors swing open prior to and during launch (`SystemState.OpeningSystem` / `SystemOpen` / `ClosingSystem` or `HatchesState`), the open cavity acts as a resonant radar reflector, spiking RCS by **$+15\text{ to }+25\text{ dBsm}$** ($\approx 0.1\text{ to }1.0\,\text{m}^2$) while open.

### 3.2 Weapons (Missiles & Guided Bombs)
1. **Nose vs. Beam Aspect**: Missiles have narrow frontal profiles (`_minRCS = Clamp(FrontalArea / SideArea, 0.02, 1) * _maxRCS`, e.g., `usn_gbu-10.ini` `0.207 / 1.89 = 0.1095 * 0.1 = 0.011 m²`) vs. broadside cylinder/fin returns.
2. **Rocket Motor Exhaust Plume (Implemented in Phase 2)**:
   - During active solid-rocket / ramjet / hypersonic burn (`Missile.IsMotorBurning` + `MissileSimulator.GetAccelerationTimes`), ionized exhaust particles increase radar reflection by **$+3\text{ to }+6\text{ dBsm}$** (`~2.8×–3.5×` side/rear during boost, `~1.7×–2.2×` during sustainer, `1.0×` during unpowered coast).
   - Plume visibility is aspect-weighted: nose-on (`fwdDot = -1`) is body-shielded (`0.08×` spillover), broadside (`0`) exposes full plume (`1.0×`), and tail-on (`+1`) looks into the hot exhaust nozzle (`1.15×`).
   - Subsonic turbojet & stealth cruise missiles (`JSM`, `AGM-158`, `RGM-184`, `Harpoon`, `Tomahawk`, `YJ-83`) only apply boost plume during brief surface-launched solid booster burn (`!_airLaunched`, capped by `MaxBoostSeconds`) and remain unplumed during turbojet cruise.
3. **Chaff vs. Missiles/Bombs**: Chaff/decoys (`ObjectType.Chaff` / `Noisemaker`) represent volumetric dipole clouds and intentionally ignore aspect thinning (`freeInstance._rcs = maxReflection`).

### 3.3 Surface Vessels (Implemented in Phase 2)
1. **Horizontal-Plane Hull Aspect & Bow-Ratio Fix**:
   - Ships are evaluated strictly in the horizontal XZ plane so high-altitude AWACS/fighters looking down at a bow-on ship do not trigger false broadside inflation.
   - Vanilla/Workshop broadside `_maxRCS` is always preserved; stealth/modern warships that omit `FrontalArea`/`SideArea` (which vanilla defaults to `0.5×`) are corrected to realistic `0.10–0.22×` bow-to-beam ratios via `vessel_rcs_profiles.csv`, with `sin^6(az)` broadside specular flash and `1.15×–1.25×` stern/transom asymmetry.
2. **Topside Battle Damage & Active Fires**:
   - Structural hull damage (`1 - TotalIntegrity / _maxTotalIntegrity`), active compartment fires (`_currentFires` weighted `SelfExtinguishing=0.25`, `Moderate=0.60`, `Severe=1.00`), and sinking/listing (`_isSinking`) degrade RCS stealth-sensitively: `Stealth` hulls up to `3.8×–5.0×`, `ReducedLO` up to `2.1×–3.0×`, and `Conventional` hulls up to `1.30×–1.35×`.
3. **Sea-State / Surface Masking**: Vanilla applies `1 - 0.05 * SeaState` to detection range in `RadarCalculator` (`SeaState > 1`).

### 3.4 Frequency-Band Interaction (VHF/UHF vs. S/X-Band)
- Radar-absorbent coatings (RAM) and planform alignment are primarily optimized against high-frequency fire-control bands (X/Ku/C/S bands). Longer-wavelength search radars (VHF/UHF/L-band) induce Rayleigh/Mie resonance on tail fins and fuselage dimensions, mitigating stealth shaping.
- In the *Sea Power* ecosystem, **Pacific 2027** (`DynamicCampaignModFork.Game.Patches.BandRcsPatch`) already implements band-dependent multipliers in campaign mode (see [03_ECOSYSTEM_AND_COMPATIBILITY.md](file:///G:/Project/SP_DynamicRCS/docs/kb/03_ECOSYSTEM_AND_COMPATIBILITY.md)). Any frequency scaling in `SP_DynamicRCS` must coordinate cleanly with it rather than double-multiplying.

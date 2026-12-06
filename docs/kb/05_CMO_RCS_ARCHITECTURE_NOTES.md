# 05 — CMO-Style RCS Architecture & Future Phase 3 Design Notes

> **Status**: **Reference & Design Study (Not Yet Implemented)**  
> Recorded after `SP_DynamicRCS v0.2.2` external store recalibration as a blueprint for potential Phase 3 work.

---

## 1. How CMO (*Command: Modern Operations* / `DB3000`) Models RCS

*Command: Modern Operations* (CMO) models Radar Cross Section (RCS) using a structured multi-band, multi-aspect database (`DB3000`) combined with linear-space external store summation:

1. **Logarithmic (`dBsm`) Storage & Linear ($\text{m}^2$) Summation**:
   - Signatures are stored and displayed in decibels relative to a square meter ($\text{dBsm}$):
     $$\sigma_{\text{dBsm}} = 10 \cdot \log_{10}(\sigma_{\text{m}^2}), \qquad \sigma_{\text{m}^2} = 10^{\left(\frac{\sigma_{\text{dBsm}}}{10}\right)}$$
   - Because decibels cannot be summed directly, CMO converts the clean airframe baseline and each external store back to linear $\text{m}^2$, sums them, and converts back to $\text{dBsm}$:
     $$\sigma_{\text{total, m}^2} = \sigma_{\text{airframe, m}^2} + \sum \sigma_{\text{external store, m}^2}$$
   - Internal weapons bay stores add `0 m²` to the sum.

2. **Two-Band Frequency Split (`A–D` vs. `E–M`)**:
   - **`E–M` Band (High-Frequency: S / C / X / Ku)**: Primary fire-control, AESA, and missile-seeker bands where stealth shaping and RAM coatings are most effective (e.g., clean F-35 frontal signature around **`-29 dBsm`** $\approx 0.0012\,\text{m}^2$).
   - **`A–D` Band (Low-Frequency: VHF / UHF)**: Longer wavelengths induce Rayleigh/Mie resonance on tail fins, wings, and fuselage structures, degrading low-observable shaping and yielding higher RCS than `E–M` band (though still well below unshaped 4th-gen airframes).

3. **4-Sector Aspect Profiles**:
   - Each platform in `DB3000` stores four aspect sectors (**Front**, **Side**, **Rear**, **Top/Bottom**) per frequency band (`4 aspects × 2 bands = 8` values per unit).

4. **CMO Simplifications Where `SP_DynamicRCS` Is Already More Detailed** *(Preserve These)*:
   - **Empty Pylon Floor**: CMO drops empty pylons to `0` once weapons are released; `SP_DynamicRCS` retains residual empty-pylon corner-reflector RCS unless pylons are absent (`SubmodelsToHide`).
   - **Weapon Bay Door Bloom**: CMO does not model temporary RCS spikes when stealth bay doors swing open prior to and during launch.
   - **3D Wing-Bank Glint**: `SP_DynamicRCS` models continuous roll/elevation wing-planform glints above `25°`.
   - **Broadside Fuselage Shadowing (`v0.2.2`)**: `SP_DynamicRCS` shadows far-wing external stores and empty pylons behind the fuselage at `90°` beam aspect rather than summing every station unoccluded.
   - **Missile Plumes & Warship Battle Damage (`v0.2.0`)**: `SP_DynamicRCS` models aspect-weighted rocket motor exhaust plumes and stealth-sensitive ship hull/fire degradation.

---

## 2. Reference Comparison: `SP_DynamicRCS v0.2.2` vs. CMO vs. War Thunder (F-35)

| F-35 Configuration | `SP_DynamicRCS v0.2.2` (Front / Side / Rear) | CMO (`DB3000` `E–M` Band) | War Thunder (2026 Datamine) |
|---|---|---|---|
| **Clean (Internal Bays Only)** | `0.001 / 0.015 / 0.00175 m²` | `~0.0012 m²` (`-29 dBsm` Front) | `0.050 / 0.100 / 0.500 m²` |
| **+ 2× AIM-9X (Wingtip)** | `0.001` *(F-35B/C exempt)* or `0.12 / 0.29 / 0.12 m²` *(unexempt)* | Scales up with external rail + missile $\text{m}^2$ | `0.175 / 0.225 / 0.623 m²` *(`+0.125` isotropic)* |
| **Full Beast Mode** | `~0.61 / 1.06 m²` *(4× JSM + 2× AIM-9X)*<br>`~0.98 / 1.76 m²` *(4× GBU-31 + 2× AIM-9X)* | `~0.5–3.0 m²` *(`-3 to +5 dBsm` depending on loadout/aspect)* | `0.854 / 0.904 / 1.303 m²` *(`+0.804` isotropic)* |

### War Thunder F-35 Formula (Recorded for Reference)
$$\text{RCS} = \Big((\text{wingspan} + \text{length})^{1.9} \times 0.01407 \times \text{aspectRcsMult}\Big) + \sum \Big[\text{exposure} \times \big(\text{rcs} + \text{missilesLeft} \times (\text{caliber} + \text{length})^{1.9} \times 0.0056278 \times \text{radarMult}\big)\Big]$$
- `exposure = 1` for external pylons, and bay-door open fraction (`0–1`) for internal bays.
- External ordnance adds an isotropic scalar (`+0.125 m²` for 2× AIM-9X, `+0.804 m²` for full Beast Mode) across Front, Side, and Rear alike, whereas War Thunder’s clean Rear (`0.50 m²`) reflects the unshielded circular F135 nozzle.

---

## 3. Verified *Sea Power* Engine Hooks for CMO-Style Upgrades

All engine hooks required to read radar frequency bands already exist in `Seapower-Scripts.dll` and are already patched by `SP_DynamicRCS`:

1. **`RadarParameters._frequency` ([live_RadarParameters.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_RadarParameters.cs))**:
   - Maps radar `.ini` frequency strings directly to `Globals.Frequency`: `VHF_Band`, `UHF_Band`, `L_Band`, `S_Band`, `C_Band`, `X_Band`, `Ku_Band`, `K_Band`, `Ka_Band`.
2. **`RadarCalculator.createRadarEcho` ([live_RadarCalculator.cs](file:///G:/Project/SP_DynamicRCS/scratch/live_RadarCalculator.cs))**:
   - The 15-parameter overload already receives `Globals.Frequency frequency`.
   - [RadarEchoAndAspectPatches.cs](file:///G:/Project/SP_DynamicRCS/DynamicRcsMod/Patches/RadarEchoAndAspectPatches.cs) (`CreateRadarEchoScope.Prefix`) already hooks this exact method—capturing `frequency` into `[ThreadStatic] RadarEvalContext` takes ~10–20 lines with zero new Harmony targets.
3. **`RadarCalculator.GetFCRDetectionRange` (5-param overload)**:
   - Receives `SensorSystemRadar radarSystem`, exposing `radarSystem._radar._rp._frequency`.
4. **Zero-GC Evaluation Rule**:
   - Any frequency-band multiplier must scale **only the clean stealth airframe** (`clean3D * effectiveBandFactor + extBase + bayBloom`), never inflating non-LO external stores, empty pylons, or open metallic bays.

---

## 4. The 3 Engineering Constraints & Required Mitigations

1. **Constraint 1 — *Pacific 2027* `BandRcsPatch` Overlap ([fork_BandRcsPatch.cs](file:///G:/Project/SP_DynamicRCS/scratch/fork_BandRcsPatch.cs))**:
   - *Pacific 2027* already hooks `createRadarEcho`, `calculateTargetReflectionValue`, and `GetFCRDetectionRange` during campaign battles to apply low-band (`VHF`, `UHF`, `L`, `S`, `C`) multipliers.
   - **Mitigation**: Keep `Priority.Last` additive extraction (`bandFactor = incomingRcs / vanillaAspectRcs`) and **auto-yield** whenever *Pacific 2027* already applied a non-`1.0` band factor (or when `BandRcsPatch` is active for that unit/band). Our own band scaling would then run in standalone/single missions and non-covered units without double-multiplying.
2. **Constraint 2 — *ExtendedGuidance* `MakeEcho` Per-Radar Band Blind Spot ([EgBridge.cs](file:///G:/Project/SP_DynamicRCS/DynamicRcsMod/Bridges/EgBridge.cs))**:
   - `ExtendedGuidance.Runtime.MakeEcho(ObjectBase o, ObjectBase receiver, ...)` passes the observing `ObjectBase` unit (e.g., a cruiser), not which individual radar band on that unit is sweeping.
   - **Mitigation**: Active missile seekers (`receiver is Missile`) are nearly all high-band (`X`/`Ku`, i.e., `E–M` = `1.0×`). For ships/aircraft with mixed VHF + X-band search radars running under *ExtendedGuidance*, inspect EG’s search caller before applying non-`E–M` multipliers through `EgBridge`.
3. **Constraint 3 — Data Curation (~80% of Effort)**:
   - The C# implementation is small, whereas researching and calibrating physically defensible `A–D` (VHF/UHF) and mid-band (`L`/`S`/`C`) vs. `E–M` (`X`/`Ku`) curves and 4-sector (`Front / Side / Rear / Top-Bottom`) tables across Vanilla + Workshop stealth, 4.5-gen, and 4th-gen units requires careful validation (per `AGENTS.md` Rule 1 & Rule 2).

---

## 5. Phased Revisit Roadmap (When Ready Later)

- **Phase 3A (Low Effort — Aspect Precision)**:
  - Upgrade aircraft baselines from `Nose + Broadside + TailMultiplier` to explicit 4-sector columns (`Front / Side / Rear / Top-Bottom`), allowing realistic rear-nozzle RCS (e.g., F-35 unshielded nozzle vs. F-22 2D TVC vs. B-2 dorsal-shielded exhaust) and optional `dBsm` readout in `Ctrl+Shift+F10`.
- **Phase 3B (Medium Effort — Frequency-Band Scaling)**:
  - Capture `Globals.Frequency` in `RadarEvalContext` and `FcrEvalContext`, apply `VHF/UHF` and `L/S/C` vs. `X/Ku` multipliers to `clean3D` only, add a BepInEx toggle, and auto-yield to *Pacific 2027* `BandRcsPatch`.
- **Phase 3C (Data & Verification)**:
  - Populate curated band/aspect tables in `data/rcs_tables/` and add `TC-08` verifying VHF/UHF early-warning detection range vs. X-band FCR lock range on clean stealth aircraft.

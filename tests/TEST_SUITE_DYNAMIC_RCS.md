# SP_DynamicRCS — Playable In-Game Test Suite & Checklist

All 5 test missions are saved in [tests/missions/](file:///G:/Project/SP_DynamicRCS/tests/missions) and installed directly into your *Sea Power* user missions folder (`Sea Power_Data\StreamingAssets\user\missions\`).

> **How to use:** Launch *Sea Power*, go to **Missions / Custom Missions**, load a `DynamicRCS TC-0X` mission, press **`Ctrl+Shift+F10`** to open the **SP_DynamicRCS Diagnostics** window, and optionally press **`F10` → `TF Sensors`** to watch exact enemy detection states. *(Remember: if using `ACID - Reacquired`, disable its "Hide passive sonar map contacts" option or unload it when using `Truth for player`.)*

---

## TC-01: Stealth vs. Wingtip Rails vs. Stealth Gun Pod vs. Beast Mode
**Mission:** `DynamicRCS TC-01: Stealth vs Beast Mode` (`DynamicRCS-TC01-Stealth-vs-BeastMode.ini`)  
**Units:** 5× `F-35C` starting on **Weapons Hold** (so all external stores stay mounted until you inspect them or manually order a strike) flying North toward a `Slava`-class cruiser (`RadarsActive=True`, weapons on Hold).

| Unit | Loadout | What to Check (`Ctrl+Shift+F10`) | Expected Pass Result |
|---|---|---|---|
| `F-35C #1` | `Strike` | Clean internal only | `External Stores (0 wpn, 0 pod/rack)`, `Visible Pylons (0)`, `Clean Nose=0.001 m²`. Remains invisible far longer than Beast Mode. |
| `F-35C #2` | `StrikePrecision` | Internal `bru-61a` quad racks + GBU-53s | `Visible Pylons (0)` (`bru-61a` internal racks are **not** falsely counted as external pylons!). |
| `F-35C #3` | `CAS` | Centerline `usn_f-35_gun_pod` | `External Stores (0 wpn, 1 pod/rack)`: `Nose=0.015 m²`, `Broad=0.06 m²`, `Visible Pylons (0)` (stealth pod does **not** trigger non-LO pylon cavity floor or `100 m²` bug). |
| `F-35C #4` | `Default` | 6 internal AMRAAMs + 2 external wingtip AIM-9Xs | With `F-35B/C Sidewinder-Only Stealth Compromise` enabled (default): `External Stores (2 wpn, 0 pod/rack)` shows green `(F-35B/C Sidewinder Stealth Compromise active)`, `Nose=0 m² / Broad=0 m²`, `Visible Pylons (0)` (`0.001 m²` clean stealth). Uncheck that toggle in `Ctrl+Shift+F10` → flips live to `~0.12 m²` nose / `~0.29 m²` broadside and leaves empty pylon floor (`~0.09 / 0.25 m²`) after firing AIM-9Xs. |
| `F-35C #5` | `AntiShipHeavy` | 4× external wing `JSM` + 2 internal | Beast-Mode signature (`External Stores` `~0.61 m²` nose / `~1.06 m²` broadside), detected ~`5×–6×` farther than `F-35C #1`. Order it to attack the `Slava`: RCS drops step-by-step as JSMs launch, internal bay doors close ~`3s` after final internal release (no longer stuck open for 30s), and empty wing pylon floor (`~0.14–0.17 m²` nose / `~0.39–0.49 m²` broadside) remains instead of dropping back to `0.001 m²`. |

---

## TC-02: Internal Weapon Bay-Door Bloom (F-35C, F-22A, J-20A)
**Mission:** `DynamicRCS TC-02: Bay-Door Bloom & 5th-Gen Bays` (`DynamicRCS-TC02-BayDoorBloom-5thGen.ini`)  
**Units:** `F-35C` (`Strike`), `F-22A` (`AirToAir`), and `J-20A` (`AirToAir`, testing `HideWeaponsInsideSystem=Ture` typo) attacking `Tu-95RT` + `Slava`.

### Steps & Pass Criteria
1. Pause/select each fighter before weapon release:
   - `F-35C`: `Weapon Bays: CLOSED (1 bay(s), ...)`
   - `F-22A`: `Weapon Bays: CLOSED (3 bay(s), ...)` (catches both `Main_Bay` Hardpoint AND `Left_Bay` / `Right_Bay` `Type=Missile` launchers)
   - `J-20A`: `Weapon Bays: CLOSED (3 bay(s), ...)` and `External Stores (0)` (no false external penalty from the `Ture` INI typo)
2. Order each jet to fire an internal missile (`AIM-120` / `PL-15` / `JSM`) at `Tu-95RT` / `Slava`:
   - Roughly ~10 seconds before launch through release, `Weapon Bays` flips to red **`OPEN / BLOOMING (5.0s hold)`** and `Final Echo RCS` spikes by `+0.50 m²` (or `+0.175 m²` when viewed steeply from above).
   - After doors shut, the bloom holds cleanly through the `5.0s` minimum window so enemy radar sweeps cannot miss it, then returns to `CLOSED` stealth baseline.

---

## TC-03: 4th-Gen Fighters, Drop Tanks, Pods & Giant Bombers/AEW&C
**Mission:** `DynamicRCS TC-03: 4th-Gen, Tanks, Pods & Heavy Air` (`DynamicRCS-TC03-4thGen-DropTanks-Pods.ini`)  
**Units:** `F-15C` (`Ferry` 3× tanks), `F-15C` (`AirToAir` 8× AAMs), `A-7E` (`StrikePrecision` with `usn_pod_aww-9`), `Tu-95RT` (`Recon`), `E-2D` (`Recon`) vs. `Ticonderoga`.

### Steps & Pass Criteria
1. Select `F-15C (Ferry)`:
   - Confirm `Clean Baseline: Nose=3.5 m² | Broad=12 m²`.
   - Confirm the 3× `usaf_tank_610_f-15` drop tanks do **not** show `100 m²` (`Medium` trap defeated); each tank is ~`0.35 nose / 1.25 broad`.
   - Use the unit's **Drop Fuel Tanks** command → `External Stores` drops to `0`, leaving only empty pylon floor (`~0.15 / 0.44 m²`).
2. Select `F-15C (AirToAir)`:
   - Launch missiles in pairs → confirm `External Stores` drops step-by-step after each shot, and `Empty Floor` persists on the remaining pylons.
3. Select `A-7E (StrikePrecision)`:
   - Confirm `usn_pod_aww-9` shows up as `[Ext Pod/Rack]` (`~0.18 / 0.55 m²`, never `100 m²`), and stays mounted after launching both `Walleye II` bombs.
4. Select `Tu-95RT` and `E-2D`:
   - Confirm `Tu-95RT` preserves its full **`232.7 / 300 m²`** baseline and `E-2D` preserves **`~15 / 50 m²`** (heavy/support aircraft are never compressed down to `16 m²`).

---

## TC-04: 3D Wing-Bank Glint, Tail Exhaust & FCR Aspect Realism
**Mission:** `DynamicRCS TC-04: 3D Bank Glint, Tail & FCR Aspect` (`DynamicRCS-TC04-3DAspect-BankGlint-FCR.ini`)  
**Units:** Clean `F-35C` (`Strike`) and clean `F-15C` (`Empty`) flying North toward `Ticonderoga` + `E-2D`, then turning 90° East and 180° South.

### Steps & Pass Criteria
1. **Nose-on leg (Heading 0°, level):**
   - `F-35C` `Az≈0°`, `Bank/El<10°`, `Final Echo RCS` stays near `0.001 m²` (FCR / SPY-1 launch check also sees nose-on RCS instead of cheating with `maxRCS`).
2. **Hard turn East (`>25°` bank angle):**
   - As `Bank/El` climbs past `25°–60°`, watch `Final Echo RCS` flash sharply upward toward `Clean Broadside × 1.25` (`~0.015–0.019 m²` on F-35C, `~12–15 m²` on F-15C).
3. **Tail-chase leg (Heading 180° flying South away from enemy radar):**
   - With `Az≈0°` from behind, `Final Echo RCS` settles at `CleanNose × TailMult` (`~0.00175 m²` on F-35C, `~6.3 m²` on F-15C) — higher than nose-on.
4. **Live A/B Toggle Check:**
   - Uncheck `3D Wing-Bank Glint & Tail Exhaust` or `FCR & AESA Launch Aspect Realism` in `Ctrl+Shift+F10` and verify the telemetry updates immediately.

---

## TC-05: Ship Stability & Cross-Mod Interop (*ExtendedGuidance* / *Pacific 2027* / *CecMod*)
**Mission:** `DynamicRCS TC-05: Ship Stability & Cross-Mod Interop` (`DynamicRCS-TC05-Isolation-Ships-CrossMod.ini`)  
**Units:** `Ticonderoga` + `E-2D` + clean `F-35C` vs. `Slava` + `E-2D` + Beast-Mode `F-35C`.

### Steps & Pass Criteria
1. **Ship Isolation & Horizontal Aspect:** Selecting `Ticonderoga` shows `SURFACE VESSEL RCS & DAMAGE TELEMETRY` with `Horizontal Aspect` locked to the XZ plane (high-altitude `E-2D` look-down never inflates bow-on ship RCS).
2. **ExtendedGuidance Bridge:** Confirm `ExtendedGuidance Bridge: ACTIVE (Hooked, X hits)` increments continuously during radar sweeps with zero errors in `BepInEx/LogOutput.log`.
3. **Visual / IR & F10 Cleanliness:** Confirm `HARMONY PATCH ERRORS` banner never appears, and when using *Pacific 2027* campaign mode, `Band×` scales only the clean stealth airframe while external JSMs on the enemy `F-35C` stay fully detectable.

---

## TC-06: Missile Motor Plumes (Rocket vs. Stealth Turbojet Cruise)
**Mission:** `DynamicRCS TC-06: Missile Motor Plumes` (`DynamicRCS-TC06-Missile-Plumes.ini`)  
**Units:** `Ticonderoga` + `F-35C` (`Strike`) + `F/A-18E` (`Antiship`) vs. `Slava` (`RadarsActive=True`, `WeaponStatus=Free`).

### Steps & Pass Criteria
1. Open `Ctrl+Shift+F10` and switch Quick-Pick to **`Missiles`**.
2. Watch `Slava` fire `SA-N-6` / `P-500` rocket-boosted missiles, and order `F/A-18E` / `F-35C` to fire `AGM-84` / `JSM` / `AIM-120`:
   - Solid-rocket / ramjet missiles (`SA-N-6`, `P-500`, `AIM-120`) show red **`BOOSTING (Plume ×...)`** during initial boost, transition to orange **`SUSTAINER`** (if applicable), and drop to green **`COASTING / UNPLUMED (Plume ×1.00)`** after burnout.
   - Air-launched turbojet cruise missiles (`JSM`, `AGM-84`) stay **`COASTING / UNPLUMED (Plume ×1.00)`** throughout cruise.
   - Toggle `Missile Rocket Motor Plume RCS` off/on live to confirm `Final Echo RCS` drops back to airframe-only and restores immediately.

---

## TC-07: Stealth Ships, Bow-Ratio Fix & Battle Damage / Fire Degradation
**Mission:** `DynamicRCS TC-07: Stealth Ships & Battle Damage` (`DynamicRCS-TC07-Ships-Aspect-Damage.ini`)  
**Units:** `Ticonderoga` + `E-2D` (`25,000 ft`) + `F/A-18E` (`Antiship`) vs. `Type 055` (`ReducedLO`) and `Slava` (`Conventional`).

### Steps & Pass Criteria
1. Select `Type 055` in `Ctrl+Shift+F10` (or Quick-Pick → **`Ships`**):
   - Confirm **`(2:1 Workshop fix)`** corrects the missing Workshop `FrontalArea/SideArea` `0.5×` default to a realistic `0.15×` bow ratio (`Bow` vs `Broad`).
   - Confirm `E-2D` at `25,000 ft` looking down at `Type 055` bow-on still reads `Bow` horizontal aspect (no look-down inflation), and `Final Echo RCS` spikes sharply when `Type 055` turns `90°` beam-on.
2. Strike `Type 055` and `Slava` with `F/A-18E` Harpoons:
   - As `Hull Integrity` drops below `100%` and `Fires` ignite, watch `Damage/Fire Degradation` climb on `Type 055` (up to `~2.8×`) while `Slava` (`Conventional`) increases only modestly (up to `~1.35×`).

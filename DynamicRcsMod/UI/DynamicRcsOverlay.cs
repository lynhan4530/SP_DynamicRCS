using System;
using System.Collections.Generic;
using DynamicRcsMod.Bridges;
using DynamicRcsMod.Core;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace DynamicRcsMod.UI
{
    /// <summary>
    /// Live diagnostic overlay integrated into Sea Power's F10 Developer Menu (<see cref="DM"/>)
    /// and toggleable via <c>Ctrl+Shift+F10</c>. Uses Window ID 8942 and Row 7 Col 5 in
    /// <c>DM.MenuWindow</c> so it never collides with <c>CecMod</c>.
    /// </summary>
    public class DynamicRcsOverlay : MonoBehaviour
    {
        public static DynamicRcsOverlay Instance { get; private set; }
        public static bool IsOpen;

        private const int OverlayWindowId = 8942;
        private static Rect _windowRect = new Rect(60f, 70f, 520f, 620f);
        private static Vector2 _scrollPos = Vector2.zero;
        private static bool _isMouseOverStatic;
        private static bool _bringToFrontPending;
        private static int _lastDmDrawFrame = -1;
        private static ObjectBase _pinnedUnit;
        private static int _quickPickTab; // 0 = Air, 1 = Ships, 2 = Missiles
        private static readonly ObjectBase[] _quickPickBuffer = new ObjectBase[4];
        private static readonly string[] _quickPickLabelBuffer = new string[4];

        internal static void EnsureHostExists()
        {
            if (Instance != null)
                return;

            var go = new GameObject("DynamicRcsOverlayHost")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            DontDestroyOnLoad(go);
            go.AddComponent<DynamicRcsOverlay>();
        }

        internal static void ToggleOpen()
        {
            IsOpen = !IsOpen;
            if (IsOpen)
            {
                _bringToFrontPending = true;
                EnsureHostExists();
            }
            else
            {
                SetMouseOverStatic(false);
            }
        }

        private void Awake()
        {
            Instance = this;
            try
            {
                DM._allowDMHotkey = true;
            }
            catch
            {
                // Ignore if DM static ctor not ready.
            }
        }

        private static void SetMouseOverStatic(bool over)
        {
            if (!Singleton<MouseControlState>.InstanceExists())
            {
                _isMouseOverStatic = false;
                return;
            }

            if (over)
            {
                _isMouseOverStatic = true;
                Singleton<MouseControlState>.Instance.setMouseIsOverUIWindow(isOverUIWindow: true);
            }
            else if (_isMouseOverStatic)
            {
                _isMouseOverStatic = false;
                if (!DM._isMouseOver)
                {
                    Singleton<MouseControlState>.Instance.setMouseIsOverUIWindow(isOverUIWindow: false);
                }
            }
        }

        private void OnDisable()
        {
            SetMouseOverStatic(false);
        }

        private void OnDestroy()
        {
            SetMouseOverStatic(false);
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (!DM._allowDMHotkey)
            {
                DM._allowDMHotkey = true;
            }

            if (!IsOpen && _isMouseOverStatic)
            {
                SetMouseOverStatic(false);
            }
        }

        private void OnGUI()
        {
            if (Mathf.Abs(Time.frameCount - _lastDmDrawFrame) > 2)
            {
                RenderOverlayGui(fromDmDrawAll: false);
            }
        }

        internal static void RenderOverlayGui(bool fromDmDrawAll)
        {
            if (fromDmDrawAll)
            {
                _lastDmDrawFrame = Time.frameCount;
            }

            Event e = Event.current;
            if (e != null &&
                e.type == EventType.KeyDown &&
                e.keyCode == KeyCode.F10 &&
                e.control &&
                e.shift &&
                DynamicRcsConfig.EnableF10Overlay?.Value != false)
            {
                ToggleOpen();
                e.Use();
            }

            if (Singleton<InputHandler>.InstanceExists() && Singleton<InputHandler>.Instance.menuOpen)
            {
                SetMouseOverStatic(false);
                return;
            }

            if (!IsOpen)
            {
                SetMouseOverStatic(false);
                return;
            }

            _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, Screen.width - _windowRect.width));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, Screen.height - _windowRect.height));
            _windowRect = GUI.Window(
                OverlayWindowId,
                _windowRect,
                DrawWindowStatic,
                "SP_DynamicRCS Diagnostics (Ctrl+Shift+F10)");
            _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, Screen.width - _windowRect.width));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, Screen.height - _windowRect.height));

            if (_bringToFrontPending)
            {
                GUI.BringWindowToFront(OverlayWindowId);
                _bringToFrontPending = false;
            }

            bool over = IsOpen && Event.current != null && _windowRect.Contains(Event.current.mousePosition);
            SetMouseOverStatic(over);
        }

        private static void DrawWindowStatic(int windowId)
        {
            GUI.DragWindow(new Rect(0f, 0f, _windowRect.width - 34f, 25f));
            if (GUI.Button(new Rect(_windowRect.width - 28f, 3f, 22f, 18f), "X"))
            {
                IsOpen = false;
                SetMouseOverStatic(false);
                return;
            }

            bool areaStarted = false;
            bool scrollStarted = false;
            try
            {
                GUILayout.BeginArea(new Rect(10f, 25f, _windowRect.width - 24f, _windowRect.height - 35f));
                areaStarted = true;
                _scrollPos = GUILayout.BeginScrollView(_scrollPos);
                scrollStarted = true;

                if (DynamicRcsPlugin.PatchErrors.Count > 0)
                {
                    GUILayout.Label("<color=red><b>=== HARMONY PATCH ERRORS ===</b></color>");
                    for (int i = 0; i < DynamicRcsPlugin.PatchErrors.Count; i++)
                    {
                        GUILayout.Label($"<color=orange>• {DynamicRcsPlugin.PatchErrors[i]}</color>");
                    }
                    GUILayout.Space(6f);
                }

                DrawUnitInspector();
                GUILayout.Space(8f);
                DrawConfigToggles();
            }
            catch (Exception ex)
            {
                GUILayout.Label($"<color=red>Overlay error: {ex.Message}</color>");
            }
            finally
            {
                if (scrollStarted)
                    GUILayout.EndScrollView();
                if (areaStarted)
                    GUILayout.EndArea();
            }
        }

        private static bool IsSupportedUnit(ObjectBase obj)
        {
            return obj is Aircraft || obj is Helicopter || obj is Missile || obj is Vessel;
        }

        private static void DrawUnitInspector()
        {
            ObjectBase selected = Singleton<RenderPosition>.InstanceExists()
                ? Singleton<RenderPosition>.Instance.getSelectedObject()
                : null;

            ObjectBase targetUnit = IsSupportedUnit(selected) ? selected : _pinnedUnit;
            if (targetUnit != null && targetUnit.IsDestroyed)
            {
                targetUnit = null;
                _pinnedUnit = null;
            }

            if (targetUnit is Missile)
                GUILayout.Label("<color=cyan><b>=== MISSILE RCS & PLUME TELEMETRY ===</b></color>");
            else if (targetUnit is Vessel)
                GUILayout.Label("<color=cyan><b>=== SURFACE VESSEL RCS & DAMAGE TELEMETRY ===</b></color>");
            else
                GUILayout.Label("<color=cyan><b>=== AIRCRAFT / HELICOPTER RCS TELEMETRY ===</b></color>");

            if (selected != null && !IsSupportedUnit(selected))
            {
                GUILayout.Label($"<color=silver>Selected unit '{selected.FullIDData()}' is {selected._type}.</color>");
            }

            if (targetUnit == null)
            {
                GUILayout.Label("<color=grey>Select an Aircraft, Helicopter, Missile, or Vessel, or pick one below:</color>");
            }
            else
            {
                UnitRcsProfile p = DynamicRcsManager.GetOrCreateProfile(targetUnit);
                if (p == null)
                {
                    GUILayout.Label("<color=orange>Profile unavailable (unit has no SensorData/Parameters).</color>");
                }
                else
                {
                    if (p.Domain == ProfileDomain.Missile)
                        DrawMissileTelemetry(p);
                    else if (p.Domain == ProfileDomain.Vessel)
                        DrawVesselTelemetry(p);
                    else
                        DrawAircraftTelemetry(p);

                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Force Recompute", GUILayout.Width(135f)))
                    {
                        DynamicRcsManager.RecomputeUnitProfile(targetUnit);
                    }
                    if (_pinnedUnit != targetUnit && GUILayout.Button("Pin Unit", GUILayout.Width(90f)))
                    {
                        _pinnedUnit = targetUnit;
                    }
                    else if (_pinnedUnit != null && GUILayout.Button("Unpin", GUILayout.Width(75f)))
                    {
                        _pinnedUnit = null;
                    }
                    GUILayout.EndHorizontal();
                }
            }

            // Quick-select Air / Ships / Missiles in flight
            if (Singleton<ObjectsManager>.InstanceExists() && Singleton<ObjectsManager>.Instance._listOfAllObjects != null)
            {
                List<ObjectBase> all = Singleton<ObjectsManager>.Instance._listOfAllObjects;
                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                GUILayout.Label("<b>Quick-Pick:</b>", GUILayout.Width(75f));
                if (GUILayout.Button(_quickPickTab == 0 ? "<color=lime>Air</color>" : "Air", GUILayout.Width(65f)))
                    _quickPickTab = 0;
                if (GUILayout.Button(_quickPickTab == 1 ? "<color=lime>Ships</color>" : "Ships", GUILayout.Width(65f)))
                    _quickPickTab = 1;
                if (GUILayout.Button(_quickPickTab == 2 ? "<color=lime>Missiles</color>" : "Missiles", GUILayout.Width(75f)))
                    _quickPickTab = 2;
                GUILayout.EndHorizontal();

                int shown = 0;
                GUILayout.BeginHorizontal();
                for (int i = 0; i < all.Count && shown < 4; i++)
                {
                    ObjectBase obj = all[i];
                    if (obj == null || obj.IsDestroyed)
                        continue;

                    bool match = (_quickPickTab == 0 && (obj is Aircraft || obj is Helicopter)) ||
                                 (_quickPickTab == 1 && obj is Vessel) ||
                                 (_quickPickTab == 2 && obj is Missile);
                    if (!match)
                        continue;

                    string btnLabel = obj._obp?._objectIniName ?? (obj as WeaponBase)?._ap?._ammunitionFileName ?? obj.getName();
                    if (_quickPickTab == 2)
                    {
                        bool duplicate = false;
                        for (int k = 0; k < shown; k++)
                        {
                            if (_quickPickBuffer[k] != null &&
                                _quickPickBuffer[k]._taskforce == obj._taskforce &&
                                string.Equals(_quickPickLabelBuffer[k], btnLabel, StringComparison.OrdinalIgnoreCase))
                            {
                                duplicate = true;
                                break;
                            }
                        }
                        if (duplicate)
                            continue;
                    }

                    _quickPickBuffer[shown] = obj;
                    _quickPickLabelBuffer[shown] = btnLabel;
                    if (GUILayout.Button(btnLabel, GUILayout.MaxWidth(118f)))
                    {
                        _pinnedUnit = obj;
                    }
                    shown++;
                }
                if (shown == 0)
                {
                    string emptyMsg = _quickPickTab == 2 ? "No missiles in flight." : (_quickPickTab == 1 ? "No surface vessels in scene." : "No airborne units in scene.");
                    GUILayout.Label($"<color=grey>{emptyMsg}</color>");
                }
                GUILayout.EndHorizontal();
            }
        }

        private static void DrawAircraftTelemetry(UnitRcsProfile p)
        {
            string stealthTag = p.IsStealthAirframe ? "<color=lime>STEALTH</color>" : "<color=yellow>NON-STEALTH</color>";
            string baselineSource = p.UsedCuratedBaseline ? "Curated Table" : "Heuristic Fallback";

            GUILayout.Label($"<b>Unit:</b> {p.DisplayName} (<color=silver>{p.IniName}</color>)");
            GUILayout.Label($"<b>Loadout:</b> {p.LoadoutVariant}  |  <b>Class:</b> {stealthTag} ({baselineSource})");
            GUILayout.Label($"<b>Vanilla INI RCS:</b> Min={FormatRcs(p.VanillaMinRcs)} m²  |  Max={FormatRcs(p.VanillaMaxRcs)} m²");
            GUILayout.Label($"<b>Clean Baseline:</b> Nose={FormatRcs(p.CleanNoseRcs)} m²  |  Broad={FormatRcs(p.CleanBroadsideRcs)} m²  |  Tail×{p.TailAspectMultiplier:0.##}");
            string extTag = (p.SidewinderStealthExceptionActive && p.MountedExternalWeaponCount > 0)
                ? " <color=lime>(F-35B/C Sidewinder Stealth Compromise active)</color>"
                : string.Empty;
            GUILayout.Label($"<b>External Stores ({p.MountedExternalWeaponCount} wpn, {p.MountedExternalContainerCount} pod/rack):</b> Nose={FormatRcs(p.ExternalStoresNoseRcs)} m²  |  Broad={FormatRcs(p.ExternalStoresBroadsideRcs)} m²{extTag}");
            GUILayout.Label($"<b>Visible Pylons ({p.VisibleExternalPylonCount}):</b> Empty Floor Nose={FormatRcs(p.EmptyPylonFloorNoseRcs)} m²  |  Broad={FormatRcs(p.EmptyPylonFloorBroadsideRcs)} m²");

            string bayStatus;
            if (p.InternalBaySystems.Length == 0)
            {
                bayStatus = "<color=grey>No Internal Bays</color>";
            }
            else if (p.LastBayPhysicallyOpen)
            {
                bayStatus = $"<color=red><b>OPEN / BLOOMING</b></color> (doors open, {p.InternalWeaponCount} internal wpns)";
            }
            else if (p.LastBayOpen)
            {
                bayStatus = $"<color=red><b>OPEN / BLOOMING</b></color> ({p.LastBayHoldRemaining:0.0}s hold, {p.InternalWeaponCount} internal wpns)";
            }
            else
            {
                bayStatus = $"<color=lime>CLOSED</color> ({p.InternalBaySystems.Length} bay(s), {p.InternalWeaponCount} internal wpns)";
            }
            GUILayout.Label($"<b>Weapon Bays:</b> {bayStatus}");

            DrawLastRadarHitBlock(p, isShip: false);

            if (p.DiagnosticStoreLines.Count > 0)
            {
                GUILayout.Label("<b>Mounted External Items:</b>");
                int maxLines = Math.Min(10, p.DiagnosticStoreLines.Count);
                for (int i = 0; i < maxLines; i++)
                {
                    GUILayout.Label($"  • {p.DiagnosticStoreLines[i]}");
                }
                if (p.DiagnosticStoreLines.Count > maxLines)
                {
                    GUILayout.Label($"  <i>... +{p.DiagnosticStoreLines.Count - maxLines} more</i>");
                }
            }
        }

        private static void DrawMissileTelemetry(UnitRcsProfile p)
        {
            string ruleSource = p.UsedCuratedBaseline ? "Curated Table" : "Default Rule";
            GUILayout.Label($"<b>Missile:</b> {p.DisplayName} (<color=silver>{p.IniName}</color>)");
            GUILayout.Label($"<b>Propulsion:</b> {p.MissilePropulsion} ({ruleSource})");
            GUILayout.Label($"<b>Vanilla INI RCS:</b> Min={FormatRcs(p.VanillaMinRcs)} m²  |  Max={FormatRcs(p.VanillaMaxRcs)} m²");

            string motorState = p.LastMissileBurning
                ? (p.LastMissileInBoost
                    ? $"<color=red><b>BOOSTING</b></color> (Plume ×{p.LastMissilePlumeMult:0.##})"
                    : $"<color=orange><b>SUSTAINER</b></color> (Plume ×{p.LastMissilePlumeMult:0.##})")
                : "<color=lime>COASTING / UNPLUMED</color> (Plume ×1.00)";
            GUILayout.Label($"<b>Motor Plume:</b> {motorState}");

            DrawLastRadarHitBlock(p, isShip: false);
        }

        private static void DrawVesselTelemetry(UnitRcsProfile p)
        {
            string tierColor = p.VesselTier == VesselStealthTier.Stealth
                ? "<color=lime>STEALTH</color>"
                : (p.VesselTier == VesselStealthTier.ReducedLO ? "<color=cyan>REDUCED-LO</color>" : "<color=yellow>CONVENTIONAL</color>");
            string ruleSource = p.UsedCuratedBaseline ? "Curated Table" : "Heuristic";

            GUILayout.Label($"<b>Vessel:</b> {p.DisplayName} (<color=silver>{p.IniName}</color>)");
            GUILayout.Label($"<b>Tier:</b> {tierColor} ({ruleSource})  |  <b>Displacement:</b> {p.VesselDisplacement:0} t");
            GUILayout.Label($"<b>Vanilla INI RCS:</b> Min={FormatRcs(p.VanillaMinRcs)} m²  |  Max={FormatRcs(p.VanillaMaxRcs)} m²");
            string bowTag = p.VesselBowFixApplied ? " <color=lime>(2:1 Workshop fix)</color>" : string.Empty;
            GUILayout.Label($"<b>Hull Envelope:</b> Bow={FormatRcs(p.VesselBowRcs)} m²{bowTag}  |  Stern×{p.VesselSternMult:0.##}  |  Broad={FormatRcs(p.VesselBroadsideRcs)} m²");

            string sinkTag = p.LastVesselSinking ? " <color=red><b>[SINKING]</b></color>" : string.Empty;
            string dmgColor = p.LastVesselDamageMult > 1.25f ? "red" : (p.LastVesselDamageMult > 1.02f ? "orange" : "lime");
            GUILayout.Label(
                $"<b>Hull Integrity:</b> {p.LastVesselIntegrityPct:0.#}%  |  <b>Fires:</b> {p.LastVesselFiresCount} (sev {p.LastVesselFireSeverity:0.##}){sinkTag}");
            GUILayout.Label(
                $"<b>Damage/Fire Degradation:</b> <color={dmgColor}><b>×{p.LastVesselDamageMult:0.##}</b></color> (Max ×{p.VesselMaxDamageMult:0.##})");

            DrawLastRadarHitBlock(p, isShip: true);
        }

        private static void DrawLastRadarHitBlock(UnitRcsProfile p, bool isShip)
        {
            if (p.LastEvalTime >= 0.0)
            {
                float vanillaRef = p.LastVanillaAspectRcs > 1e-6f ? p.LastVanillaAspectRcs : p.VanillaMaxRcs;
                float rangeMult = vanillaRef > 1e-6f
                    ? Mathf.Pow(Mathf.Max(1e-6f, p.LastFinalRcs) / vanillaRef, 0.25f)
                    : 1f;
                string aspectLabel = isShip
                    ? (p.LastAzimuthDeg > 60f ? "Beam" : (p.LastHitWasRear ? "Stern" : "Bow"))
                    : (p.LastHitWasRear ? "Tail" : "Nose");
                float hitAge = Mathf.Max(0f, (float)(GameTime.missionElapsedTime - p.LastEvalTime));
                string observerName = p.LastObserverUnit != null
                    ? (!p.LastObserverUnit.IsDestroyed ? p.LastObserverUnit.getUIDAndName() : "Destroyed Unit")
                    : null;
                string friendlyTag = p.LastHitWasFriendly ? " <color=yellow>[Friendly]</color>" : string.Empty;
                string observerPrefix = observerName != null ? $"{observerName}{friendlyTag}  |  " : string.Empty;

                GUILayout.Label($"<b>Last Radar Hit ({p.LastEvalSource}):</b> {observerPrefix}{hitAge:0.0}s ago");
                if (isShip)
                {
                    GUILayout.Label($"<b>Horizontal Aspect:</b> {aspectLabel} {p.LastAzimuthDeg:0.#}°  |  Band×={p.LastBandFactor:0.##}");
                }
                else
                {
                    GUILayout.Label($"<b>Aspect:</b> {aspectLabel} {p.LastAzimuthDeg:0.#}°  |  Bank/El={p.LastBankOrElevDeg:0.#}°  |  Band×={p.LastBandFactor:0.##}");
                }
                GUILayout.Label($"<b>Final Echo RCS:</b> <color=cyan><b>{FormatRcs(p.LastFinalRcs)} m²</b></color>  (vs Vanilla {FormatRcs(vanillaRef)} m²: {rangeMult:0.##}× range)");
            }
            else
            {
                GUILayout.Label("<color=grey>Awaiting first radar sweep on this unit...</color>");
            }
        }

        private static string FormatRcs(float rcs)
        {
            if (rcs <= 0f)
                return "0";
            if (rcs < 0.001f)
                return rcs.ToString("0.######");
            if (rcs < 0.01f)
                return rcs.ToString("0.####");
            if (rcs < 10f)
                return rcs.ToString("0.###");
            return rcs.ToString("0.##");
        }

        private static void DrawConfigToggles()
        {
            GUILayout.Label("<color=cyan><b>=== LIVE SETTINGS & BRIDGES ===</b></color>");

            string egStatus;
            if (!EgBridge.IsActive)
                egStatus = "<color=grey>Not Loaded</color>";
            else if (!string.IsNullOrEmpty(EgBridge.LastError))
                egStatus = $"<color=red>ERROR: {EgBridge.LastError}</color>";
            else if (EgBridge.IsHooked)
                egStatus = $"<color=lime>ACTIVE (Hooked, {EgBridge.MakeEchoHits} hits)</color>";
            else
                egStatus = "<color=yellow>Detected (Pending)</color>";

            GUILayout.Label($"<b>ExtendedGuidance Bridge:</b> {egStatus}");

            bool changed = false;
            changed |= DrawToggle(DynamicRcsConfig.EnableMod, "Master Enable Dynamic RCS");
            bool baselineChanged = DrawToggle(DynamicRcsConfig.EnableCuratedCleanBaselines, "Curated Clean Airframe Baselines");
            if (baselineChanged)
            {
                DynamicRcsManager.RecomputeAllProfiles();
                changed = true;
            }
            changed |= DrawToggle(DynamicRcsConfig.EnableExternalStoresRcs, "External Stores RCS");
            changed |= DrawToggle(DynamicRcsConfig.EnablePylonFloorRcs, "Residual Empty Pylon Floor");
            bool sidewinderChanged = DrawToggle(DynamicRcsConfig.F35WingtipSidewinderStealthException, "F-35B/C Sidewinder-Only Stealth Compromise");
            if (sidewinderChanged)
            {
                DynamicRcsManager.RecomputeAllProfiles();
                changed = true;
            }
            changed |= DrawToggle(DynamicRcsConfig.EnableBayDoorBloom, "Internal Bay-Door Bloom (5s min)");
            changed |= DrawToggle(DynamicRcsConfig.Enable3DAspectAndBankGlint, "3D Wing-Bank Glint & Tail Exhaust");
            changed |= DrawToggle(DynamicRcsConfig.EnableFcrAspectRealism, "FCR & AESA Launch Aspect Realism");
            changed |= DrawToggle(DynamicRcsConfig.EnableMissilePlumeRcs, "Missile Rocket Motor Plume RCS");
            bool vesselAspectChanged = DrawToggle(DynamicRcsConfig.EnableVesselAspectRealism, "Surface Ship Horizontal Aspect & Bow Fix");
            if (vesselAspectChanged)
            {
                DynamicRcsManager.RecomputeAllProfiles();
                changed = true;
            }
            changed |= DrawToggle(DynamicRcsConfig.EnableVesselDamageAndFireRcs, "Surface Ship Battle Damage & Fire Degradation");
            changed |= DrawToggle(DynamicRcsConfig.EnableExtendedGuidanceBridge, "ExtendedGuidance Seeker Bridge");
            changed |= DrawToggle(DynamicRcsConfig.DebugLogging, "Verbose Debug Logging");

            if (changed)
            {
                DynamicRcsConfig.Save();
            }
        }

        private static bool DrawToggle(BepInEx.Configuration.ConfigEntry<bool> entry, string label)
        {
            if (entry == null)
                return false;

            bool next = GUILayout.Toggle(entry.Value, " " + label);
            if (next != entry.Value)
            {
                entry.Value = next;
                return true;
            }
            return false;
        }
    }

    [HarmonyPatch]
    internal static class DmIntegrationPatches
    {
        [HarmonyPatch(typeof(DM), "MenuWindow")]
        [HarmonyPostfix]
        private static void MenuWindowPostfix()
        {
            try
            {
                if (DynamicRcsConfig.EnableF10Overlay?.Value == false)
                    return;

                // Row 7 Col 5 in Sea Power's DM.MenuWindow grid (Col 0..3 vanilla, Col 4 CecMod, Col 5 empty)
                float num = 15f;
                float num2 = 35f;
                float num3 = 15f;
                float num4 = 7f;
                float num5 = 92f;
                float num6 = 4f;

                Rect btnRect = new Rect(5f * (num5 + num6) + num, num3 + num2 * num4, num5, 20f);
                if (GUI.Button(btnRect, DynamicRcsOverlay.IsOpen ? "<color=lime>Dynamic RCS</color>" : "Dynamic RCS"))
                {
                    DynamicRcsOverlay.ToggleOpen();
                }
            }
            catch (Exception ex)
            {
                DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] MenuWindowPostfix error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(DM), nameof(DM.drawAll))]
        [HarmonyPostfix]
        private static void DrawAllPostfix()
        {
            try
            {
                DynamicRcsOverlay.RenderOverlayGui(fromDmDrawAll: true);
            }
            catch (Exception ex)
            {
                DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] DrawAllPostfix error: {ex.Message}");
            }
        }
    }
}

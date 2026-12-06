using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SeaPower;
using UnityEngine;

namespace DynamicRcsMod.Core
{
    internal sealed class ContainerRecord
    {
        public StoreRcsEntry Store;
        public string SourceName;
    }

    /// <summary>
    /// Central event-driven RCS manager and zero-GC hot-path evaluator for <c>SP_DynamicRCS</c>.
    /// </summary>
    internal static class DynamicRcsManager
    {
        private static readonly Dictionary<int, UnitRcsProfile> Profiles = new Dictionary<int, UnitRcsProfile>(128);
        private static readonly ConditionalWeakTable<WeaponSystem, List<ContainerRecord>> AttachedContainers =
            new ConditionalWeakTable<WeaponSystem, List<ContainerRecord>>();

        public static IReadOnlyDictionary<int, UnitRcsProfile> AllProfiles => Profiles;

        public static void ClearAll()
        {
            Profiles.Clear();
        }

        public static void RecordAttachedContainer(WeaponSystemHardpoint hardpoint, IniHandler weaponIni)
        {
            if (hardpoint == null || weaponIni == null)
                return;

            StoreRcsEntry entry = StoreCatalogResolver.ResolveContainer(weaponIni);
            List<ContainerRecord> list = AttachedContainers.GetOrCreateValue(hardpoint);
            list.Add(new ContainerRecord
            {
                Store = entry,
                SourceName = entry.IniName
            });

            if (DynamicRcsConfig.DebugLogging?.Value == true)
            {
                DynamicRcsPlugin.Log?.LogInfo(
                    $"[DynamicRCS] Container '{entry.IniName}' ({entry.Category}) recorded on {hardpoint._baseObject?.getUIDAndName()} [{hardpoint._sectionName}]");
            }
        }

        public static bool IsInternalBay(WeaponSystem ws)
        {
            if (ws == null)
                return false;

            if (ws._openSystemAnimation != null)
                return true;

            if (ws._vwp != null)
            {
                if (!string.IsNullOrEmpty(ws._vwp._openSystemAnimation))
                    return true;

                if (ws._vwp._numberOfHatchesPerContainers > 0)
                    return true;
            }

            string sysName = ws._systemName;
            if (!string.IsNullOrEmpty(sysName))
            {
                if (sysName.IndexOf("bay", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sysName.IndexOf("internal", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        public static UnitRcsProfile GetOrCreateProfile(ObjectBase unit)
        {
            if (unit == null)
                return null;

            if (!Profiles.TryGetValue(unit.UniqueID, out UnitRcsProfile profile))
            {
                RecomputeUnitProfile(unit);
                Profiles.TryGetValue(unit.UniqueID, out profile);
            }

            return profile;
        }

        public static void RecomputeAllProfiles()
        {
            if (!Singleton<ObjectsManager>.InstanceExists() || Singleton<ObjectsManager>.Instance._listOfAllObjects == null)
                return;

            List<ObjectBase> all = Singleton<ObjectsManager>.Instance._listOfAllObjects;
            for (int i = 0; i < all.Count; i++)
            {
                ObjectBase obj = all[i];
                if (obj != null && !obj.IsDestroyed && (obj is Aircraft || obj is Helicopter || obj is Vessel || obj is Missile))
                {
                    RecomputeUnitProfile(obj);
                }
            }
        }

        public static void RecomputeUnitProfile(ObjectBase unit)
        {
            if (unit == null || unit.IsDestroyed)
                return;

            if (unit is Missile missile)
            {
                RecomputeMissileProfile(missile);
                return;
            }

            if (unit is Vessel vessel)
            {
                RecomputeVesselProfile(vessel);
                return;
            }

            if (!(unit is Aircraft || unit is Helicopter))
                return;

            ObjectBaseParameters obp = unit._obp;
            SensorData sd = unit._sensorData;
            if (obp == null || sd == null)
                return;

            bool isNew = !Profiles.TryGetValue(unit.UniqueID, out UnitRcsProfile profile);
            if (isNew)
            {
                profile = new UnitRcsProfile
                {
                    UnitUniqueId = unit.UniqueID,
                    Domain = ProfileDomain.Aircraft,
                    IniName = obp._objectIniName ?? string.Empty,
                    DisplayName = unit.FullIDData(),
                    LoadoutVariant = obp._loadoutVariant ?? "Default",
                    VanillaMinRcs = Mathf.Max(1e-6f, sd._minRCS),
                    VanillaMaxRcs = Mathf.Max(1e-6f, sd._maxRCS)
                };

                Profiles[unit.UniqueID] = profile;
            }
            else
            {
                profile.Domain = ProfileDomain.Aircraft;
                profile.DisplayName = unit.FullIDData();
            }

            InitializeBaseline(unit, profile);

            profile.DiagnosticStoreLines.Clear();
            profile.DiagnosticBayNames.Clear();

            List<WeaponSystem> bayList = new List<WeaponSystem>(4);
            List<StoreRcsEntry> mountedExternalStores = new List<StoreRcsEntry>(16);
            int internalWeaponCount = 0;
            int externalWeaponCount = 0;
            int externalContainerCount = 0;
            int nonStealthExternalCount = 0;
            bool hasNonExemptStore = false;

            List<WeaponSystem> weaponSystems = obp._weaponSystems;
            if (weaponSystems != null)
            {
                for (int i = 0; i < weaponSystems.Count; i++)
                {
                    WeaponSystem ws = weaponSystems[i];
                    if (ws == null)
                        continue;

                    if (ws._weaponType == WeaponSystem.WeaponType.Chaff ||
                        ws._weaponType == WeaponSystem.WeaponType.Noisemaker ||
                        ws._weaponType == WeaponSystem.WeaponType.Gun ||
                        ws._weaponType == WeaponSystem.WeaponType.CIWS)
                    {
                        continue;
                    }

                    bool isBay = IsInternalBay(ws);
                    if (isBay)
                    {
                        bayList.Add(ws);
                        profile.DiagnosticBayNames.Add($"{ws._sectionName}:{ws._systemName}");

                        if (profile.IsStealthAirframe && ws._vwp != null)
                        {
                            float quickClose = DynamicRcsConfig.StealthBayDoorCloseDelaySeconds?.Value ?? 3.0f;
                            if (quickClose > 0f && ws._vwp._moveToRestPositionTime > quickClose)
                            {
                                ws._vwp._moveToRestPositionTime = Mathf.Clamp(quickClose, 0.5f, 30f);
                            }
                        }

                        if (ws is WeaponSystemHardpoint bayHp && bayHp._weapons != null)
                        {
                            for (int w = 0; w < bayHp._weapons.Count; w++)
                            {
                                WeaponBase wb = bayHp._weapons[w];
                                if (wb != null && !wb.isLaunched() && !wb.IsDestroyed)
                                    internalWeaponCount++;
                            }
                        }
                        else if (ws._loadedAmmunitionCount != null)
                        {
                            foreach (KeyValuePair<string, int> kv in ws._loadedAmmunitionCount)
                            {
                                if (kv.Value > 0)
                                    internalWeaponCount += kv.Value;
                            }
                        }
                        continue;
                    }

                    // External stations: Hardpoints & External Launchers
                    if (ws is WeaponSystemHardpoint hp)
                    {
                        if (hp._weapons != null)
                        {
                            for (int w = 0; w < hp._weapons.Count; w++)
                            {
                                WeaponBase wb = hp._weapons[w];
                                if (wb == null || wb.isLaunched() || wb.IsDestroyed)
                                    continue;

                                StoreRcsEntry entry = StoreCatalogResolver.ResolveWeapon(wb._ap);
                                mountedExternalStores.Add(entry);
                                externalWeaponCount++;
                                if (!entry.IsStealthPod)
                                    nonStealthExternalCount++;
                                if (!IsSidewinderWeapon(entry))
                                    hasNonExemptStore = true;

                                profile.DiagnosticStoreLines.Add(
                                    $"[Ext Wpn] {entry.IniName} ({entry.Category}): nose={entry.NoseRcs:0.###}, broad={entry.BroadsideRcs:0.###}");
                            }
                        }

                        if (AttachedContainers.TryGetValue(hp, out List<ContainerRecord> containers) && containers != null)
                        {
                            for (int c = 0; c < containers.Count; c++)
                            {
                                ContainerRecord rec = containers[c];
                                if (rec == null)
                                    continue;

                                mountedExternalStores.Add(rec.Store);
                                externalContainerCount++;
                                if (!rec.Store.IsStealthPod)
                                {
                                    nonStealthExternalCount++;
                                    hasNonExemptStore = true;
                                }

                                profile.DiagnosticStoreLines.Add(
                                    $"[Ext Pod/Rack] {rec.Store.IniName} ({rec.Store.Category}): nose={rec.Store.NoseRcs:0.###}, broad={rec.Store.BroadsideRcs:0.###}");
                            }
                        }
                    }
                    else if (ws is WeaponSystemLauncher && ws._loadedAmmunitionCount != null)
                    {
                        foreach (KeyValuePair<string, int> kv in ws._loadedAmmunitionCount)
                        {
                            if (kv.Value <= 0 || string.IsNullOrEmpty(kv.Key))
                                continue;

                            Ammunition ammo = unit.getAmmunitionByName(kv.Key);
                            StoreRcsEntry entry = StoreCatalogResolver.ResolveWeapon(ammo?._ap);
                            for (int q = 0; q < kv.Value; q++)
                            {
                                mountedExternalStores.Add(entry);
                                externalWeaponCount++;
                                if (!entry.IsStealthPod)
                                    nonStealthExternalCount++;
                                if (!IsSidewinderWeapon(entry))
                                    hasNonExemptStore = true;
                            }

                            profile.DiagnosticStoreLines.Add(
                                $"[Ext Launcher] {kv.Key} x{kv.Value} ({entry.Category}): nose={entry.NoseRcs:0.###}, broad={entry.BroadsideRcs:0.###}");
                        }
                    }
                }
            }

            profile.InternalBaySystems = bayList.Count > 0 ? bayList.ToArray() : Array.Empty<WeaponSystem>();
            profile.InternalWeaponCount = internalWeaponCount;
            profile.MountedExternalWeaponCount = externalWeaponCount;
            profile.MountedExternalContainerCount = externalContainerCount;

            if (hasNonExemptStore)
                profile.HadNonExemptExternalAtSpawn = true;

            bool sidewinderOnlyExempt =
                DynamicRcsConfig.F35WingtipSidewinderStealthException?.Value != false &&
                IsF35BOrC(profile.IniName) &&
                !hasNonExemptStore &&
                !profile.HadNonExemptExternalAtSpawn &&
                !HasNonWingtipPylonsVisible(unit);

            profile.SidewinderStealthExceptionActive = sidewinderOnlyExempt;

            if (sidewinderOnlyExempt)
            {
                profile.DiagnosticStoreLines.Clear();
                if (externalWeaponCount > 0)
                {
                    profile.DiagnosticStoreLines.Add(
                        $"[Ext Wpn - Stealth Exempt] AIM-9 x{externalWeaponCount} (F-35B/C Sidewinder compromise: 0 m²)");
                }
                profile.VisibleExternalPylonCount = 0;
                profile.ExternalStoresNoseRcs = 0f;
                profile.ExternalStoresBroadsideRcs = 0f;
                profile.EmptyPylonFloorNoseRcs = 0f;
                profile.EmptyPylonFloorBroadsideRcs = 0f;
            }
            else
            {
                if (nonStealthExternalCount > 0)
                {
                    profile.HadExternalLoadAtSpawn = true;
                    if (nonStealthExternalCount > profile.InitialExternalStationCount)
                        profile.InitialExternalStationCount = nonStealthExternalCount;
                }

                // Compute sub-linear external store sum + per-station cavity floor + broadside fuselage shadowing
                float extNoseSum = 0f;
                float extBroadSum = 0f;

                // Sort descending by BroadsideRcs without LINQ so largest stores carry 1.0x weight
                for (int a = 0; a < mountedExternalStores.Count - 1; a++)
                {
                    for (int b = a + 1; b < mountedExternalStores.Count; b++)
                    {
                        if (mountedExternalStores[b].BroadsideRcs > mountedExternalStores[a].BroadsideRcs)
                        {
                            StoreRcsEntry tmp = mountedExternalStores[a];
                            mountedExternalStores[a] = mountedExternalStores[b];
                            mountedExternalStores[b] = tmp;
                        }
                    }
                }

                for (int i = 0; i < mountedExternalStores.Count; i++)
                {
                    StoreRcsEntry st = mountedExternalStores[i];
                    float nosePacking = i < 2 ? 1.0f : (i < 4 ? 0.85f : 0.72f);
                    float broadPacking = i == 0 ? 1.00f
                                       : (i == 1 ? 0.25f
                                       : (i == 2 ? 0.55f
                                       : (i == 3 ? 0.20f
                                       : (i == 4 ? 0.45f : 0.20f))));

                    float stationNose = st.IsStealthPod
                        ? st.NoseRcs
                        : Mathf.Max(st.NoseRcs, st.PylonCavityFloor * 0.45f);
                    float stationBroad = st.IsStealthPod
                        ? st.BroadsideRcs
                        : Mathf.Max(st.BroadsideRcs, st.PylonCavityFloor * 0.90f);

                    extNoseSum += stationNose * nosePacking;
                    extBroadSum += stationBroad * broadPacking;
                }

                int visiblePylons = CountVisibleExternalPylons(unit, profile);
                profile.VisibleExternalPylonCount = visiblePylons;

                float emptyFloorBroad = 0f;
                float emptyFloorNose = 0f;
                if (visiblePylons > 0 && profile.EmptyPylonPairRcs > 0f)
                {
                    int pairCount = Mathf.Max(1, (visiblePylons + 1) / 2);
                    float pairWeightSum = 0f;
                    for (int p = 0; p < pairCount; p++)
                    {
                        pairWeightSum += p == 0 ? 0.70f : (p == 1 ? 0.40f : 0.30f);
                    }
                    emptyFloorBroad = pairWeightSum * profile.EmptyPylonPairRcs;
                    emptyFloorNose = emptyFloorBroad * 0.35f;
                }

                profile.ExternalStoresNoseRcs = extNoseSum;
                profile.ExternalStoresBroadsideRcs = extBroadSum;
                profile.EmptyPylonFloorNoseRcs = emptyFloorNose;
                profile.EmptyPylonFloorBroadsideRcs = emptyFloorBroad;
            }

            if (DynamicRcsConfig.DebugLogging?.Value == true)
            {
                DynamicRcsPlugin.Log?.LogInfo(
                    $"[DynamicRCS] Recomputed {profile.DisplayName} ({profile.IniName}, {profile.LoadoutVariant}): " +
                    $"Clean=[{profile.CleanNoseRcs:0.####}, {profile.CleanBroadsideRcs:0.####}], " +
                    $"Ext=[{profile.ExternalStoresNoseRcs:0.###}, {profile.ExternalStoresBroadsideRcs:0.###}], " +
                    $"PylonFloor=[{profile.EmptyPylonFloorNoseRcs:0.###}, {profile.EmptyPylonFloorBroadsideRcs:0.###}], " +
                    $"Bays={profile.InternalBaySystems.Length}, ExtWpn={externalWeaponCount}, ExtPod={externalContainerCount}, Pylons={profile.VisibleExternalPylonCount}, Aim9Exempt={sidewinderOnlyExempt}");
            }
        }

        private static void InitializeBaseline(ObjectBase unit, UnitRcsProfile profile)
        {
            float vanillaMin = profile.VanillaMinRcs;
            float vanillaMax = profile.VanillaMaxRcs;

            if (DynamicRcsConfig.EnableCuratedCleanBaselines?.Value != false &&
                RcsTables.TryResolveAircraftBaseline(profile.IniName, out AircraftBaselineRule rule))
            {
                bool preserveStealthIni = rule.IsStealthAirframe && vanillaMax <= 0.05f;
                profile.CleanNoseRcs = preserveStealthIni ? vanillaMin : rule.CleanNoseRcs;
                profile.CleanBroadsideRcs = preserveStealthIni ? vanillaMax : rule.CleanBroadsideRcs;
                profile.IsStealthAirframe = rule.IsStealthAirframe;
                profile.TailAspectMultiplier = rule.TailMultiplier;
                profile.EmptyPylonPairRcs = rule.EmptyPylonPairRcs;
                profile.UsedCuratedBaseline = !preserveStealthIni;
                return;
            }

            // Heuristic fallback for unindexed Workshop aircraft/helicopters
            bool isHelo = unit is Helicopter;
            bool looksStealth = vanillaMax <= 0.25f;
            Aircraft ac = unit as Aircraft;
            bool isLargeAirframe = (ac?.Ap != null && (ac.Ap._isLarge || ac.Ap._isVeryLarge || ac.Ap._wingSpan > 18f)) || vanillaMax > 80f;
            bool isSupportOrHeavyRole = HasLargeOrSupportRole(unit._obp);
            bool isLargeOrSupport = !isHelo && (isLargeAirframe || isSupportOrHeavyRole);

            profile.UsedCuratedBaseline = false;
            profile.IsStealthAirframe = looksStealth;
            profile.TailAspectMultiplier = looksStealth
                ? 1.75f
                : (isHelo ? 1.25f : (isLargeOrSupport ? 1.20f : DynamicRcsConfig.TailAspectMultiplier?.Value ?? 1.8f));
            profile.EmptyPylonPairRcs = isHelo ? 0.20f : (isLargeOrSupport ? 0.0f : 0.35f);

            if (looksStealth || isLargeOrSupport)
            {
                // Preserve real-world large airframe baselines (e.g., Tu-95RT 300 m², E-2D, E-3A, P-8A, H-6)
                profile.CleanNoseRcs = vanillaMin;
                profile.CleanBroadsideRcs = vanillaMax;
            }
            else if (isHelo)
            {
                // Helicopters carry fixed skids/rotors/stubs; keep ~80% of vanilla baseline as clean floor
                profile.CleanNoseRcs = Mathf.Max(0.4f, vanillaMin * 0.80f);
                profile.CleanBroadsideRcs = Mathf.Max(1.0f, vanillaMax * 0.80f);
            }
            else if (vanillaMax >= 20f && vanillaMax <= 80f)
            {
                // Unindexed non-large 4th-gen tactical fighters often bake combat loads into INI RCS (e.g., 50 m²)
                profile.CleanNoseRcs = Mathf.Clamp(vanillaMin * 0.22f, 1.2f, 5.5f);
                profile.CleanBroadsideRcs = Mathf.Clamp(vanillaMax * 0.28f, 4.0f, 16.0f);
            }
            else
            {
                profile.CleanNoseRcs = Mathf.Max(0.3f, vanillaMin * 0.70f);
                profile.CleanBroadsideRcs = Mathf.Max(0.8f, vanillaMax * 0.75f);
            }
        }

        private static bool HasLargeOrSupportRole(ObjectBaseParameters obp)
        {
            if (obp?._unitRoles == null)
                return false;

            for (int i = 0; i < obp._unitRoles.Count; i++)
            {
                ObjectBaseParameters.UnitRoles role = obp._unitRoles[i];
                if (role == ObjectBaseParameters.UnitRoles.HeavyBomber ||
                    role == ObjectBaseParameters.UnitRoles.AEW ||
                    role == ObjectBaseParameters.UnitRoles.MPA ||
                    role == ObjectBaseParameters.UnitRoles.Tanker ||
                    role == ObjectBaseParameters.UnitRoles.Transport ||
                    role == ObjectBaseParameters.UnitRoles.Airliner ||
                    role == ObjectBaseParameters.UnitRoles.Recon)
                {
                    return true;
                }
            }

            return false;
        }

        private static int CountVisibleExternalPylons(ObjectBase unit, UnitRcsProfile profile)
        {
            ObjectBaseParameters obp = unit._obp;
            if (obp == null)
                return 0;

            int explicitActivePylons = 0;
            bool hasKnownPylonSubmodels = false;

            if (obp._objectsDictionary != null && obp._objectsDictionary.Count > 0)
            {
                foreach (KeyValuePair<string, GameObject> kv in obp._objectsDictionary)
                {
                    string key = kv.Key;
                    if (string.IsNullOrEmpty(key))
                        continue;

                    if (!IsExternalPylonSubmodelName(key))
                        continue;

                    hasKnownPylonSubmodels = true;
                    GameObject go = kv.Value;
                    if (go != null && go.activeSelf && (obp._subModelsToHide == null || !obp._subModelsToHide.Contains(go)))
                    {
                        explicitActivePylons++;
                    }
                }
            }

            if (profile.HadExternalLoadAtSpawn)
            {
                if (hasKnownPylonSubmodels && explicitActivePylons > 0)
                    return Math.Max(explicitActivePylons, profile.InitialExternalStationCount);

                return profile.InitialExternalStationCount;
            }

            // Clean stealth airframes without external spawn loads must NOT incur false pylon penalties
            if (profile.IsStealthAirframe)
                return 0;

            return explicitActivePylons;
        }

        private static bool IsExternalPylonSubmodelName(string name)
        {
            string lower = name.ToLowerInvariant();

            // Explicitly exclude internal bay racks (F-35C bru-61a_left/right), doors, damage meshes, and unused dummy slots
            if (lower.Contains("bru-61") || lower.Contains("bru61") ||
                lower.Contains("bay") || lower.Contains("internal") ||
                lower.Contains("hatch") || lower.Contains("door") ||
                lower.EndsWith("_d", StringComparison.Ordinal) ||
                lower == "pyl_inner" || lower == "pyl_outer")
            {
                return false;
            }

            return lower.Contains("wing_pyl") ||
                   lower.Contains("pylon") ||
                   lower.Contains("wing_rail") ||
                   lower.Contains("rail_inner") ||
                   lower.Contains("rail_outer") ||
                   lower == "pyl_l" ||
                   lower == "pyl_r";
        }

        private static bool IsF35BOrC(string iniName)
        {
            if (string.IsNullOrEmpty(iniName))
                return false;

            string lower = iniName.ToLowerInvariant();
            return lower.Contains("f-35b") ||
                   lower.Contains("f-35c") ||
                   lower.Contains("f35b") ||
                   lower.Contains("f35c");
        }

        private static bool IsSidewinderWeapon(StoreRcsEntry entry)
        {
            if (string.IsNullOrEmpty(entry.IniName))
                return false;

            string lower = entry.IniName.ToLowerInvariant();
            return lower.Contains("aim-9") ||
                   lower.Contains("aim9") ||
                   lower.Contains("sidewinder");
        }

        private static bool HasNonWingtipPylonsVisible(ObjectBase unit)
        {
            ObjectBaseParameters obp = unit?._obp;
            if (obp?._objectsDictionary == null || obp._objectsDictionary.Count == 0)
                return false;

            foreach (KeyValuePair<string, GameObject> kv in obp._objectsDictionary)
            {
                string key = kv.Key;
                if (string.IsNullOrEmpty(key) || !IsExternalPylonSubmodelName(key))
                    continue;

                GameObject go = kv.Value;
                if (go == null || !go.activeSelf || (obp._subModelsToHide != null && obp._subModelsToHide.Contains(go)))
                    continue;

                string lower = key.ToLowerInvariant();
                if (lower == "pyl_l" ||
                    lower == "pyl_r" ||
                    lower == "outer_wing_pylon_left" ||
                    lower == "outer_wing_pylon_right")
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        public static void NotifyWeaponLaunched(WeaponSystem ws)
        {
            if (ws == null || ws._baseObject == null)
                return;

            ObjectBase unit = ws._baseObject;
            if (!(unit is Aircraft || unit is Helicopter))
                return;

            if (Profiles.TryGetValue(unit.UniqueID, out UnitRcsProfile profile) && IsInternalBay(ws))
            {
                profile.LastBayOpenTime = GameTime.missionElapsedTime;
            }

            RecomputeUnitProfile(unit);
        }

        public static void NotifyUnitDestroyed(ObjectBase unit)
        {
            if (unit == null)
                return;

            Profiles.Remove(unit.UniqueID);
        }

        /// <summary>
        /// Zero-GC hot-path RCS evaluator called from radar echo and FCR patches.
        /// Never allocates, never uses LINQ, and never calls Physics.Raycast.
        /// </summary>
        public static float EvaluateDynamicRcs(
            ObjectBase target,
            Vector3 trueSensorPos,
            float incomingRcs,
            float vanillaAspectRcs,
            string evalSource,
            ObjectBase observerUnit = null)
        {
            if (DynamicRcsConfig.EnableMod?.Value == false || target == null)
                return incomingRcs;

            if (target._type == ObjectBase.ObjectType.Chaff || target._type == ObjectBase.ObjectType.Noisemaker)
                return incomingRcs;

            if (target is Missile missileTarget)
            {
                return EvaluateMissileRcs(missileTarget, trueSensorPos, incomingRcs, vanillaAspectRcs, evalSource, observerUnit);
            }

            if (target is Vessel vesselTarget)
            {
                return EvaluateVesselRcs(vesselTarget, trueSensorPos, incomingRcs, vanillaAspectRcs, evalSource, observerUnit);
            }

            if (!(target is Aircraft || target is Helicopter))
                return incomingRcs;

            if (!Profiles.TryGetValue(target.UniqueID, out UnitRcsProfile profile))
            {
                RecomputeUnitProfile(target);
                if (!Profiles.TryGetValue(target.UniqueID, out profile))
                    return incomingRcs;
            }

            // Preserve any low-band scaling injected by Pacific 2027 BandRcsPatch (Priority.First/Normal)
            float bandFactor = 1.0f;
            if (vanillaAspectRcs > 1e-6f && incomingRcs > 0f)
            {
                bandFactor = Mathf.Clamp(incomingRcs / vanillaAspectRcs, 0.01f, 10000f);
            }

            Transform t = target.getTransform();
            Vector3 toTarget = t.position - trueSensorPos;
            float sqrDist = toTarget.sqrMagnitude;
            Vector3 dir = sqrDist > 1e-8f ? toTarget / Mathf.Sqrt(sqrDist) : t.forward;

            // 1. Horizontal / longitudinal aspect + rear-quarter exhaust cavity
            float fwdDot = Mathf.Clamp(Vector3.Dot(dir, t.forward), -1f, 1f);
            float absFwd = Mathf.Abs(fwdDot);
            float tAz = 1f - absFwd;

            float cleanNose = profile.CleanNoseRcs;
            if (DynamicRcsConfig.Enable3DAspectAndBankGlint?.Value != false && fwdDot > 0f)
            {
                // Radar is behind the aircraft (dir points sensor -> target aligned with target.forward = tail chase)
                float rearWeight = fwdDot * fwdDot;
                float tailMult = Mathf.Max(1.0f, profile.TailAspectMultiplier);
                cleanNose = Mathf.Lerp(cleanNose, cleanNose * tailMult, rearWeight);
            }

            // 2. Wing-planform roll / elevation glint
            float upDot = Mathf.Clamp(Vector3.Dot(dir, t.up), -1f, 1f);
            float elevDeg = Mathf.Asin(Mathf.Abs(upDot)) * Mathf.Rad2Deg;
            float tWing = 0f;
            if (DynamicRcsConfig.Enable3DAspectAndBankGlint?.Value != false)
            {
                float startDeg = Mathf.Clamp(DynamicRcsConfig.BankGlintStartDegrees?.Value ?? 25f, 5f, 80f);
                float u = Mathf.Clamp01((elevDeg - startDeg) / Mathf.Max(5f, 75f - startDeg));
                tWing = u * u * (3f - 2f * u);
            }

            float cleanAspectT = Mathf.Max(tAz, tWing);
            float clean3D = Mathf.Lerp(cleanNose, profile.CleanBroadsideRcs, cleanAspectT);
            if (tWing > 0f)
            {
                // Steep wing-planform broadside flash adds a modest belly/dorsal specular boost
                clean3D *= 1f + 0.25f * tWing;
            }

            // 3. External stores + residual empty pylon floor
            float extBase = 0f;
            if (DynamicRcsConfig.EnableExternalStoresRcs?.Value != false)
            {
                float pylonNose = (DynamicRcsConfig.EnablePylonFloorRcs?.Value != false) ? profile.EmptyPylonFloorNoseRcs : 0f;
                float pylonBroad = (DynamicRcsConfig.EnablePylonFloorRcs?.Value != false) ? profile.EmptyPylonFloorBroadsideRcs : 0f;

                float extNose = Mathf.Max(pylonNose, profile.ExternalStoresNoseRcs);
                float extBroad = Mathf.Max(pylonBroad, profile.ExternalStoresBroadsideRcs);
                extBase = Mathf.Lerp(extNose, extBroad, Mathf.Max(tAz, 0.5f * tWing));
            }

            // 4. Internal stealth weapon bay door bloom + minimum hold window
            float bayBloom = EvaluateBayDoorBloom(profile, upDot, out bool bayActiveNow, out float holdRemaining);

            // Apply low-band multiplier ONLY to the clean stealth airframe so non-LO stores/bays aren't warped
            float finalRcs = Mathf.Max(1e-6f, clean3D * bandFactor + extBase + bayBloom);

            if (ShouldRecordTelemetry(profile, target, observerUnit, out bool isFriendly))
            {
                profile.LastEvalTime = GameTime.missionElapsedTime;
                profile.LastObserverUnit = observerUnit;
                profile.LastHitWasFriendly = isFriendly;
                profile.LastVanillaAspectRcs = vanillaAspectRcs > 1e-6f
                    ? vanillaAspectRcs
                    : Mathf.Lerp(profile.VanillaMinRcs, profile.VanillaMaxRcs, tAz);
                profile.LastIncomingRcs = incomingRcs;
                profile.LastBandFactor = bandFactor;
                profile.LastFinalRcs = finalRcs;
                profile.LastAzimuthDeg = Mathf.Acos(absFwd) * Mathf.Rad2Deg;
                profile.LastBankOrElevDeg = elevDeg;
                profile.LastHitWasRear = fwdDot > 0f;
                profile.LastBayPhysicallyOpen = bayActiveNow;
                profile.LastBayOpen = bayActiveNow || holdRemaining > 0f;
                profile.LastBayHoldRemaining = holdRemaining;
                profile.LastEvalSource = evalSource ?? "Radar";
            }

            return finalRcs;
        }

        private static bool ShouldRecordTelemetry(
            UnitRcsProfile profile,
            ObjectBase target,
            ObjectBase observerUnit,
            out bool isFriendly)
        {
            isFriendly = observerUnit != null &&
                         target != null &&
                         observerUnit._taskforce != null &&
                         observerUnit._taskforce == target._taskforce;

            if (isFriendly &&
                !profile.LastHitWasFriendly &&
                profile.LastEvalTime >= 0.0 &&
                (GameTime.missionElapsedTime - profile.LastEvalTime) < 15.0)
            {
                return false;
            }

            return true;
        }

        public static bool GetDynamicBoundsForEg(
            ObjectBase target,
            ObjectBase observerUnit,
            Vector3 receiverPos,
            out double rcsMin,
            out double rcsMax)
        {
            rcsMin = 0.0;
            rcsMax = 0.0;

            if (DynamicRcsConfig.EnableMod?.Value == false || target == null)
                return false;

            if (target is Missile missileTarget)
                return GetDynamicMissileBoundsForEg(missileTarget, observerUnit, receiverPos, out rcsMin, out rcsMax);

            if (target is Vessel vesselTarget)
                return GetDynamicVesselBoundsForEg(vesselTarget, observerUnit, receiverPos, out rcsMin, out rcsMax);

            if (!(target is Aircraft || target is Helicopter))
                return false;

            if (!Profiles.TryGetValue(target.UniqueID, out UnitRcsProfile profile))
            {
                RecomputeUnitProfile(target);
                if (!Profiles.TryGetValue(target.UniqueID, out profile))
                    return false;
            }

            Transform t = target.getTransform();
            Vector3 toTarget = t.position - receiverPos;
            float sqr = toTarget.sqrMagnitude;
            Vector3 dir = sqr > 1e-8f ? toTarget / Mathf.Sqrt(sqr) : t.forward;

            float fwdDot = Mathf.Clamp(Vector3.Dot(dir, t.forward), -1f, 1f);
            float absFwd = Mathf.Abs(fwdDot);
            float azDeg = Mathf.Acos(absFwd) * Mathf.Rad2Deg;

            float upDot = Mathf.Clamp(Vector3.Dot(dir, t.up), -1f, 1f);
            float elevDeg = Mathf.Asin(Mathf.Abs(upDot)) * Mathf.Rad2Deg;

            float cleanNose = profile.CleanNoseRcs;
            float cleanBroad = profile.CleanBroadsideRcs;
            if (DynamicRcsConfig.Enable3DAspectAndBankGlint?.Value != false && fwdDot > 0f)
            {
                float rearWeight = fwdDot * fwdDot;
                float tailMult = Mathf.Max(1.0f, profile.TailAspectMultiplier);
                cleanNose = Mathf.Lerp(cleanNose, cleanNose * tailMult, rearWeight);
            }

            float tWing = 0f;
            if (DynamicRcsConfig.Enable3DAspectAndBankGlint?.Value != false)
            {
                float startDeg = Mathf.Clamp(DynamicRcsConfig.BankGlintStartDegrees?.Value ?? 25f, 5f, 80f);
                float u = Mathf.Clamp01((elevDeg - startDeg) / Mathf.Max(5f, 75f - startDeg));
                tWing = u * u * (3f - 2f * u);
            }

            float extNose = 0f;
            float extBroad = 0f;
            if (DynamicRcsConfig.EnableExternalStoresRcs?.Value != false)
            {
                float pylonNose = (DynamicRcsConfig.EnablePylonFloorRcs?.Value != false) ? profile.EmptyPylonFloorNoseRcs : 0f;
                float pylonBroad = (DynamicRcsConfig.EnablePylonFloorRcs?.Value != false) ? profile.EmptyPylonFloorBroadsideRcs : 0f;
                extNose = Mathf.Max(pylonNose, profile.ExternalStoresNoseRcs);
                extBroad = Mathf.Max(pylonBroad, profile.ExternalStoresBroadsideRcs);
            }

            float bayBloom = EvaluateBayDoorBloom(profile, upDot, out bool bayActiveNow, out float holdRemaining);

            float noseTotal = cleanNose + extNose + bayBloom;
            float broadTotal = cleanBroad + extBroad + bayBloom;
            if (tWing > 0f)
            {
                noseTotal = Mathf.Lerp(noseTotal, broadTotal, tWing);
                broadTotal *= 1f + 0.25f * tWing;
            }

            rcsMin = Math.Max(1e-6, noseTotal);
            rcsMax = Math.Max(rcsMin, broadTotal);

            // Match ExtendedGuidance Kernel.Evaluate exact sine-aspect blend
            double egSinAz = Math.Sqrt(Math.Max(0.0, 1.0 - (double)absFwd * absFwd));
            float estFinal = (float)Math.Max(1e-6, rcsMin + (rcsMax - rcsMin) * egSinAz);

            if (ShouldRecordTelemetry(profile, target, observerUnit, out bool isFriendly))
            {
                profile.LastEvalTime = GameTime.missionElapsedTime;
                profile.LastObserverUnit = observerUnit;
                profile.LastHitWasFriendly = isFriendly;
                profile.LastVanillaAspectRcs = (float)Math.Max(1e-6, profile.VanillaMinRcs + (profile.VanillaMaxRcs - profile.VanillaMinRcs) * egSinAz);
                profile.LastIncomingRcs = profile.VanillaMaxRcs;
                profile.LastBandFactor = 1.0f;
                profile.LastFinalRcs = estFinal;
                profile.LastAzimuthDeg = azDeg;
                profile.LastBankOrElevDeg = elevDeg;
                profile.LastHitWasRear = fwdDot > 0f;
                profile.LastBayPhysicallyOpen = bayActiveNow;
                profile.LastBayOpen = bayActiveNow || holdRemaining > 0f;
                profile.LastBayHoldRemaining = holdRemaining;
                profile.LastEvalSource = "EG Radar/Seeker";
            }

            return true;
        }

        private static float EvaluateBayDoorBloom(
            UnitRcsProfile profile,
            float upDot,
            out bool bayActiveNow,
            out float holdRemaining)
        {
            bayActiveNow = false;
            holdRemaining = 0f;

            if (DynamicRcsConfig.EnableBayDoorBloom?.Value == false || profile.InternalBaySystems.Length == 0)
                return 0f;

            double now = GameTime.missionElapsedTime;
            bayActiveNow = IsAnyInternalBayOpen(profile.InternalBaySystems);
            if (bayActiveNow && !profile.LastBayPhysicallyOpen)
            {
                // Stamp only on the closed -> open edge so post-close hold does not stack on top of open time
                profile.LastBayOpenTime = now;
            }

            float minHold = Mathf.Max(0f, DynamicRcsConfig.BayDoorMinBloomSeconds?.Value ?? 5.0f);
            double elapsedSinceOpen = now - profile.LastBayOpenTime;
            bool inMinHold = profile.LastBayOpenTime >= 0.0 && elapsedSinceOpen >= 0.0 && elapsedSinceOpen <= minHold;

            if (!bayActiveNow && !inMinHold)
                return 0f;

            holdRemaining = inMinHold ? Mathf.Max(0f, (float)(minHold - elapsedSinceOpen)) : 0f;
            float rawBloom = Mathf.Max(0f, DynamicRcsConfig.BayDoorBloomRcsM2?.Value ?? 0.50f);
            // Lower-fuselage weapon bays are partially shielded when viewed steeply from above
            float dorsalShielding = upDot < -0.5f ? 0.35f : 1.0f;
            return rawBloom * dorsalShielding;
        }

        public static bool IsAnyInternalBayOpen(WeaponSystem[] bays)
        {
            if (bays == null || bays.Length == 0)
                return false;

            for (int i = 0; i < bays.Length; i++)
            {
                WeaponSystem ws = bays[i];
                if (ws == null)
                    continue;

                if (ws._systemState == WeaponSystem.SystemState.OpeningSystem ||
                    ws._systemState == WeaponSystem.SystemState.SystemOpen ||
                    ws._systemState == WeaponSystem.SystemState.ClosingSystem)
                {
                    return true;
                }

                if (ws._engageState == WeaponSystem.EngageState.OpeningSystem ||
                    ws._engageState == WeaponSystem.EngageState.OpeningHatches ||
                    ws._engageState == WeaponSystem.EngageState.ClosingHatches)
                {
                    return true;
                }
            }

            return false;
        }

        // =====================================================================
        // Phase 2: Missile Plume RCS
        // =====================================================================

        private static void RecomputeMissileProfile(Missile missile)
        {
            if (missile == null || missile.IsDestroyed)
                return;

            SensorData sd = missile._sensorData;
            AmmunitionParameters ap = missile._ap;
            if (sd == null || ap == null)
                return;

            string ammoName = ap._ammunitionFileName ?? missile.getName() ?? string.Empty;
            if (!Profiles.TryGetValue(missile.UniqueID, out UnitRcsProfile profile))
            {
                profile = new UnitRcsProfile
                {
                    UnitUniqueId = missile.UniqueID,
                    Domain = ProfileDomain.Missile,
                    IniName = ammoName,
                    DisplayName = missile.FullIDData(),
                    LoadoutVariant = ap._displayedType ?? "Missile",
                    VanillaMinRcs = Mathf.Max(1e-6f, sd._minRCS),
                    VanillaMaxRcs = Mathf.Max(1e-6f, sd._maxRCS)
                };
                Profiles[missile.UniqueID] = profile;
            }
            else
            {
                profile.Domain = ProfileDomain.Missile;
                profile.DisplayName = missile.FullIDData();
            }

            if (RcsTables.TryResolveMissileProfile(ammoName, out MissileProfileRule rule))
            {
                profile.MissilePropulsion = rule.PropulsionClass;
                profile.MissileBoostPlumeMult = rule.BoostPlumeMult;
                profile.MissileSustainerPlumeMult = rule.SustainerPlumeMult;
                profile.MissileMaxBoostSeconds = rule.MaxBoostSeconds;
                profile.UsedCuratedBaseline = true;
            }
            else
            {
                profile.UsedCuratedBaseline = false;
                if (ap._type == Ammunition.Type.Bomb)
                {
                    profile.MissilePropulsion = MissilePropulsionClass.GlideUnpowered;
                    profile.MissileBoostPlumeMult = 1.0f;
                    profile.MissileSustainerPlumeMult = 1.0f;
                    profile.MissileMaxBoostSeconds = 0f;
                }
                else
                {
                    profile.MissilePropulsion = MissilePropulsionClass.SolidRocket;
                    profile.MissileBoostPlumeMult = 2.8f;
                    profile.MissileSustainerPlumeMult = 1.7f;
                    profile.MissileMaxBoostSeconds = 0f;
                }
            }
        }

        private static float EvaluateMissilePlumePhase(
            Missile missile,
            UnitRcsProfile profile,
            out bool isBurning,
            out bool inBoost)
        {
            isBurning = false;
            inBoost = false;

            if (DynamicRcsConfig.EnableMissilePlumeRcs?.Value == false ||
                profile.MissilePropulsion == MissilePropulsionClass.GlideUnpowered)
            {
                return 1.0f;
            }

            AmmunitionParameters ap = missile._ap;
            if (ap == null || !missile._isBoosterEffectStarted || !missile.IsMotorBurning)
                return 1.0f;

            float elapsed = Mathf.Max(0f, (float)(GameTime.missionElapsedTime - missile._boosterEffectStartTime));
            bool isTurbojet = profile.MissilePropulsion == MissilePropulsionClass.TurbojetCruise ||
                              profile.MissilePropulsion == MissilePropulsionClass.StealthTurbojetCruise;

            if (isTurbojet)
            {
                // Air-launched turbojet cruise missiles (e.g., JSM/LRASM/AGM-84) ignite turbojet directly with no solid booster
                if (missile._airLaunched)
                    return 1.0f;

                float boostCap = profile.MissileMaxBoostSeconds > 0f
                    ? profile.MissileMaxBoostSeconds
                    : Mathf.Clamp(ap._accelerationTime, 2.0f, 8.0f);
                if (ap._accelerationTime > 0f)
                    boostCap = Mathf.Min(boostCap, ap._accelerationTime);

                if (elapsed <= boostCap)
                {
                    isBurning = true;
                    inBoost = true;
                    return Mathf.Max(1.0f, profile.MissileBoostPlumeMult);
                }

                return 1.0f;
            }

            // Solid rocket / dual-pulse / ramjet / hypersonic
            isBurning = true;
            (float primaryTime, float _) = MissileSimulator.GetAccelerationTimes(ap, missile._airLaunched);
            float boostEnd = primaryTime > 0f ? primaryTime : Mathf.Max(0.5f, ap._accelerationTime);

            if (elapsed <= boostEnd)
            {
                inBoost = true;
                return Mathf.Max(1.0f, profile.MissileBoostPlumeMult);
            }

            return Mathf.Max(1.0f, profile.MissileSustainerPlumeMult);
        }

        private static float ComputeMissilePlumeAspectExposure(float fwdDot)
        {
            if (fwdDot <= 0f)
            {
                // Nose-on (fwdDot = -1) is body-shielded (0.08x), broadside (0) = 1.0x
                float t = 1f - fwdDot * fwdDot;
                return Mathf.Lerp(0.08f, 1.0f, t);
            }

            // Tail-on (fwdDot = +1) looks directly into the exhaust nozzle/plume (1.15x)
            return Mathf.Lerp(1.0f, 1.15f, fwdDot * fwdDot);
        }

        private static float EvaluateMissileRcs(
            Missile missile,
            Vector3 trueSensorPos,
            float incomingRcs,
            float vanillaAspectRcs,
            string evalSource,
            ObjectBase observerUnit)
        {
            if (!Profiles.TryGetValue(missile.UniqueID, out UnitRcsProfile profile))
            {
                RecomputeMissileProfile(missile);
                if (!Profiles.TryGetValue(missile.UniqueID, out profile))
                    return incomingRcs;
            }

            float bandFactor = 1.0f;
            if (vanillaAspectRcs > 1e-6f && incomingRcs > 0f)
            {
                bandFactor = Mathf.Clamp(incomingRcs / vanillaAspectRcs, 0.01f, 10000f);
            }

            Transform t = missile.getTransform();
            Vector3 toTarget = t.position - trueSensorPos;
            float sqrDist = toTarget.sqrMagnitude;
            Vector3 dir = sqrDist > 1e-8f ? toTarget / Mathf.Sqrt(sqrDist) : t.forward;
            float fwdDot = Mathf.Clamp(Vector3.Dot(dir, t.forward), -1f, 1f);
            float absFwd = Mathf.Abs(fwdDot);

            float rawPhaseMult = EvaluateMissilePlumePhase(missile, profile, out bool isBurning, out bool inBoost);
            float exposure = ComputeMissilePlumeAspectExposure(fwdDot);
            float strengthScale = Mathf.Clamp(DynamicRcsConfig.MissilePlumeStrengthMultiplier?.Value ?? 1.0f, 0f, 3.0f);
            float effectivePlumeMult = 1f + (rawPhaseMult - 1f) * exposure * strengthScale;

            float baseAspectRcs = vanillaAspectRcs > 1e-6f
                ? vanillaAspectRcs
                : Mathf.Lerp(profile.VanillaMinRcs, profile.VanillaMaxRcs, 1f - absFwd);

            float airframeRcs = baseAspectRcs * bandFactor;
            float plumeAddedRcs = baseAspectRcs * Mathf.Max(0f, effectivePlumeMult - 1f);
            float finalRcs = Mathf.Max(1e-6f, airframeRcs + plumeAddedRcs);

            if (ShouldRecordTelemetry(profile, missile, observerUnit, out bool isFriendly))
            {
                profile.LastEvalTime = GameTime.missionElapsedTime;
                profile.LastObserverUnit = observerUnit;
                profile.LastHitWasFriendly = isFriendly;
                profile.LastVanillaAspectRcs = baseAspectRcs;
                profile.LastIncomingRcs = incomingRcs;
                profile.LastBandFactor = bandFactor;
                profile.LastFinalRcs = finalRcs;
                profile.LastAzimuthDeg = Mathf.Acos(absFwd) * Mathf.Rad2Deg;
                profile.LastBankOrElevDeg = 0f;
                profile.LastHitWasRear = fwdDot > 0f;
                profile.LastMissileBurning = isBurning;
                profile.LastMissileInBoost = inBoost;
                profile.LastMissilePlumeMult = effectivePlumeMult;
                profile.LastEvalSource = evalSource ?? "Radar";
            }

            return finalRcs;
        }

        private static bool GetDynamicMissileBoundsForEg(
            Missile missile,
            ObjectBase observerUnit,
            Vector3 receiverPos,
            out double rcsMin,
            out double rcsMax)
        {
            rcsMin = 0.0;
            rcsMax = 0.0;

            if (!Profiles.TryGetValue(missile.UniqueID, out UnitRcsProfile profile))
            {
                RecomputeMissileProfile(missile);
                if (!Profiles.TryGetValue(missile.UniqueID, out profile))
                    return false;
            }

            Transform t = missile.getTransform();
            Vector3 toTarget = t.position - receiverPos;
            float sqr = toTarget.sqrMagnitude;
            Vector3 dir = sqr > 1e-8f ? toTarget / Mathf.Sqrt(sqr) : t.forward;
            float fwdDot = Mathf.Clamp(Vector3.Dot(dir, t.forward), -1f, 1f);
            float absFwd = Mathf.Abs(fwdDot);

            float rawPhaseMult = EvaluateMissilePlumePhase(missile, profile, out bool isBurning, out bool inBoost);
            float exposure = ComputeMissilePlumeAspectExposure(fwdDot);
            float strengthScale = Mathf.Clamp(DynamicRcsConfig.MissilePlumeStrengthMultiplier?.Value ?? 1.0f, 0f, 3.0f);
            float effectivePlumeMult = 1f + (rawPhaseMult - 1f) * exposure * strengthScale;

            rcsMin = Math.Max(1e-6, profile.VanillaMinRcs * effectivePlumeMult);
            rcsMax = Math.Max(rcsMin, profile.VanillaMaxRcs * effectivePlumeMult);

            double egSinAz = Math.Sqrt(Math.Max(0.0, 1.0 - (double)absFwd * absFwd));
            float estFinal = (float)Math.Max(1e-6, rcsMin + (rcsMax - rcsMin) * egSinAz);

            if (ShouldRecordTelemetry(profile, missile, observerUnit, out bool isFriendly))
            {
                profile.LastEvalTime = GameTime.missionElapsedTime;
                profile.LastObserverUnit = observerUnit;
                profile.LastHitWasFriendly = isFriendly;
                profile.LastVanillaAspectRcs = (float)Math.Max(1e-6, profile.VanillaMinRcs + (profile.VanillaMaxRcs - profile.VanillaMinRcs) * egSinAz);
                profile.LastIncomingRcs = profile.VanillaMaxRcs;
                profile.LastBandFactor = 1.0f;
                profile.LastFinalRcs = estFinal;
                profile.LastAzimuthDeg = Mathf.Acos(absFwd) * Mathf.Rad2Deg;
                profile.LastBankOrElevDeg = 0f;
                profile.LastHitWasRear = fwdDot > 0f;
                profile.LastMissileBurning = isBurning;
                profile.LastMissileInBoost = inBoost;
                profile.LastMissilePlumeMult = effectivePlumeMult;
                profile.LastEvalSource = "EG Radar/Seeker";
            }

            return true;
        }

        // =====================================================================
        // Phase 2: Surface Vessel Aspect, Bow-Ratio Fix & Damage/Fire RCS
        // =====================================================================

        private static void RecomputeVesselProfile(Vessel vessel)
        {
            if (vessel == null || vessel.IsDestroyed)
                return;

            ObjectBaseParameters obp = vessel._obp;
            SensorData sd = vessel._sensorData;
            if (obp == null || sd == null)
                return;

            string iniName = obp._objectIniName ?? string.Empty;
            if (!Profiles.TryGetValue(vessel.UniqueID, out UnitRcsProfile profile))
            {
                profile = new UnitRcsProfile
                {
                    UnitUniqueId = vessel.UniqueID,
                    Domain = ProfileDomain.Vessel,
                    IniName = iniName,
                    DisplayName = vessel.FullIDData(),
                    LoadoutVariant = obp._loadoutVariant ?? "Default",
                    VanillaMinRcs = Mathf.Max(1e-6f, sd._minRCS),
                    VanillaMaxRcs = Mathf.Max(1e-6f, sd._maxRCS),
                    VesselDisplacement = sd._displacement
                };
                Profiles[vessel.UniqueID] = profile;
            }
            else
            {
                profile.Domain = ProfileDomain.Vessel;
                profile.DisplayName = vessel.FullIDData();
            }

            profile.VesselBroadsideRcs = profile.VanillaMaxRcs;

            VesselProfileRule rule;
            if (RcsTables.TryResolveVesselProfile(iniName, out rule))
            {
                profile.UsedCuratedBaseline = true;
            }
            else
            {
                profile.UsedCuratedBaseline = false;
                if (profile.VanillaMaxRcs <= 150f && profile.VesselDisplacement >= 500f)
                {
                    rule = new VesselProfileRule
                    {
                        StealthTier = VesselStealthTier.Stealth,
                        BowToBeamRatio = 0.14f,
                        SternToBowMult = 1.25f,
                        BeamFlashBoost = 0.25f,
                        MaxDamageRcsMult = 4.0f
                    };
                }
                else if (profile.VanillaMaxRcs <= 1500f && profile.VesselDisplacement >= 3000f)
                {
                    rule = new VesselProfileRule
                    {
                        StealthTier = VesselStealthTier.ReducedLO,
                        BowToBeamRatio = 0.18f,
                        SternToBowMult = 1.25f,
                        BeamFlashBoost = 0.20f,
                        MaxDamageRcsMult = 2.5f
                    };
                }
                else
                {
                    rule = new VesselProfileRule
                    {
                        StealthTier = VesselStealthTier.Conventional,
                        BowToBeamRatio = 0.22f,
                        SternToBowMult = 1.20f,
                        BeamFlashBoost = 0.15f,
                        MaxDamageRcsMult = 1.35f
                    };
                }
            }

            profile.VesselTier = rule.StealthTier;
            profile.IsStealthAirframe = rule.StealthTier == VesselStealthTier.Stealth;
            profile.VesselSternMult = rule.SternToBowMult;
            profile.VesselBeamFlashBoost = rule.BeamFlashBoost;
            profile.VesselMaxDamageMult = rule.MaxDamageRcsMult;

            bool missingAreas = sd._frontalAreaM2 <= 0f || sd._sideAreaM2 <= 0f;
            float curatedBow = Mathf.Max(1e-4f, profile.VanillaMaxRcs * rule.BowToBeamRatio);
            if (missingAreas || profile.VanillaMinRcs >= profile.VanillaMaxRcs * 0.45f)
            {
                profile.VesselBowRcs = Mathf.Min(profile.VanillaMinRcs, curatedBow);
                profile.VesselBowFixApplied = profile.VesselBowRcs < profile.VanillaMinRcs * 0.99f;
            }
            else
            {
                profile.VesselBowRcs = profile.VanillaMinRcs;
                profile.VesselBowFixApplied = false;
            }
        }

        private static float EvaluateVesselDamageAndFires(
            Vessel vessel,
            UnitRcsProfile profile,
            out float integrityPct,
            out int activeFiresCount,
            out float fireSeverity,
            out bool isSinking)
        {
            integrityPct = 100f;
            activeFiresCount = 0;
            fireSeverity = 0f;
            isSinking = false;

            if (DynamicRcsConfig.EnableVesselDamageAndFireRcs?.Value == false)
                return 1.0f;

            Compartments c = vessel._compartments;
            if (c == null)
                return 1.0f;

            isSinking = c._isSinking;

            float integrityFrac = 1.0f;
            if (c._maxTotalIntegrity > 1.5f && c.TotalIntegrity > 1.5f)
            {
                integrityFrac = Mathf.Clamp01(c.TotalIntegrity / c._maxTotalIntegrity);
                integrityPct = integrityFrac * 100f;
            }
            else if (c.IntegrityPercentage > 1.5f)
            {
                integrityFrac = Mathf.Clamp01(c.IntegrityPercentage * 0.01f);
                integrityPct = integrityFrac * 100f;
            }

            float damageFrac = Mathf.Clamp01(1.0f - integrityFrac);

            if (c._currentFires != null)
            {
                float fireSum = 0f;
                for (int i = 0; i < c._currentFires.Length; i++)
                {
                    DamageValues.FireType ft = c._currentFires[i];
                    if (ft == DamageValues.FireType.No)
                        continue;

                    activeFiresCount++;
                    if (ft == DamageValues.FireType.Severe)
                        fireSum += 1.0f;
                    else if (ft == DamageValues.FireType.Moderate)
                        fireSum += 0.60f;
                    else
                        fireSum += 0.25f;
                }

                float denom = Mathf.Max(1.0f, c._currentFires.Length * 0.65f);
                fireSeverity = Mathf.Clamp01(fireSum / denom);
            }

            float degrade01 = Mathf.Clamp01(damageFrac * 0.70f + fireSeverity * 0.55f);
            if (isSinking)
            {
                degrade01 = Mathf.Max(degrade01, 0.85f);
            }

            if (degrade01 <= 0.001f)
                return 1.0f;

            float severityScale = Mathf.Clamp(DynamicRcsConfig.VesselDamageSeverityMultiplier?.Value ?? 1.0f, 0f, 3.0f);
            return 1.0f + (Mathf.Max(1.0f, profile.VesselMaxDamageMult) - 1.0f) * degrade01 * severityScale;
        }

        private static float EvaluateVesselCoreRcs(
            Vessel vessel,
            UnitRcsProfile profile,
            Vector3 receiverPos,
            float vanillaAspectRcs,
            out float azDeg,
            out bool isRear,
            out float integrityPct,
            out int activeFiresCount,
            out float fireSeverity,
            out float damageMult,
            out bool isSinking)
        {
            Transform t = vessel.getTransform();
            Vector3 toTarget = t.position - receiverPos;
            Vector3 dirXZ = new Vector3(toTarget.x, 0f, toTarget.z);
            float dirLenSq = dirXZ.sqrMagnitude;
            Vector3 fwdXZ = new Vector3(t.forward.x, 0f, t.forward.z);
            float fwdLenSq = fwdXZ.sqrMagnitude;

            Vector3 dirN = dirLenSq > 1e-8f ? dirXZ / Mathf.Sqrt(dirLenSq) : Vector3.forward;
            Vector3 fwdN = fwdLenSq > 1e-8f ? fwdXZ / Mathf.Sqrt(fwdLenSq) : Vector3.forward;

            float horizFwdDot = Mathf.Clamp(Vector3.Dot(dirN, fwdN), -1f, 1f);
            float absFwd = Mathf.Abs(horizFwdDot);
            azDeg = Mathf.Acos(absFwd) * Mathf.Rad2Deg;
            isRear = horizFwdDot > 0f;

            float intactRcs;
            if (DynamicRcsConfig.EnableVesselAspectRealism?.Value != false)
            {
                float bowOrStern = isRear
                    ? Mathf.Lerp(profile.VesselBowRcs, profile.VesselBowRcs * profile.VesselSternMult, horizFwdDot * horizFwdDot)
                    : profile.VesselBowRcs;

                float tAz = 1f - absFwd;
                float sinAz = Mathf.Sqrt(Mathf.Max(0f, 1f - absFwd * absFwd));
                float sin2 = sinAz * sinAz;
                float beamFlash = 1f + profile.VesselBeamFlashBoost * (sin2 * sin2 * sin2);
                intactRcs = Mathf.Lerp(bowOrStern, profile.VesselBroadsideRcs, tAz) * beamFlash;
            }
            else
            {
                intactRcs = vanillaAspectRcs > 1e-6f
                    ? vanillaAspectRcs
                    : Mathf.Lerp(profile.VanillaMinRcs, profile.VanillaMaxRcs, 1f - absFwd);
            }

            damageMult = EvaluateVesselDamageAndFires(
                vessel,
                profile,
                out integrityPct,
                out activeFiresCount,
                out fireSeverity,
                out isSinking);

            return intactRcs;
        }

        private static float EvaluateVesselRcs(
            Vessel vessel,
            Vector3 trueSensorPos,
            float incomingRcs,
            float vanillaAspectRcs,
            string evalSource,
            ObjectBase observerUnit)
        {
            if (!Profiles.TryGetValue(vessel.UniqueID, out UnitRcsProfile profile))
            {
                RecomputeVesselProfile(vessel);
                if (!Profiles.TryGetValue(vessel.UniqueID, out profile))
                    return incomingRcs;
            }

            float bandFactor = 1.0f;
            if (vanillaAspectRcs > 1e-6f && incomingRcs > 0f)
            {
                bandFactor = Mathf.Clamp(incomingRcs / vanillaAspectRcs, 0.01f, 10000f);
            }

            float intactRcs = EvaluateVesselCoreRcs(
                vessel,
                profile,
                trueSensorPos,
                vanillaAspectRcs,
                out float azDeg,
                out bool isRear,
                out float integrityPct,
                out int activeFiresCount,
                out float fireSeverity,
                out float damageMult,
                out bool isSinking);

            float damageAddedRcs = intactRcs * Mathf.Max(0f, damageMult - 1.0f);
            float finalRcs = Mathf.Max(1e-6f, intactRcs * bandFactor + damageAddedRcs);

            if (ShouldRecordTelemetry(profile, vessel, observerUnit, out bool isFriendly))
            {
                profile.LastEvalTime = GameTime.missionElapsedTime;
                profile.LastObserverUnit = observerUnit;
                profile.LastHitWasFriendly = isFriendly;
                profile.LastVanillaAspectRcs = vanillaAspectRcs > 1e-6f
                    ? vanillaAspectRcs
                    : Mathf.Lerp(profile.VanillaMinRcs, profile.VanillaMaxRcs, 1f - Mathf.Cos(azDeg * Mathf.Deg2Rad));
                profile.LastIncomingRcs = incomingRcs;
                profile.LastBandFactor = bandFactor;
                profile.LastFinalRcs = finalRcs;
                profile.LastAzimuthDeg = azDeg;
                profile.LastBankOrElevDeg = 0f;
                profile.LastHitWasRear = isRear;
                profile.LastVesselIntegrityPct = integrityPct;
                profile.LastVesselFiresCount = activeFiresCount;
                profile.LastVesselFireSeverity = fireSeverity;
                profile.LastVesselDamageMult = damageMult;
                profile.LastVesselSinking = isSinking;
                profile.LastEvalSource = evalSource ?? "Radar";
            }

            return finalRcs;
        }

        private static bool GetDynamicVesselBoundsForEg(
            Vessel vessel,
            ObjectBase observerUnit,
            Vector3 receiverPos,
            out double rcsMin,
            out double rcsMax)
        {
            rcsMin = 0.0;
            rcsMax = 0.0;

            if (!Profiles.TryGetValue(vessel.UniqueID, out UnitRcsProfile profile))
            {
                RecomputeVesselProfile(vessel);
                if (!Profiles.TryGetValue(vessel.UniqueID, out profile))
                    return false;
            }

            float intactRcs = EvaluateVesselCoreRcs(
                vessel,
                profile,
                receiverPos,
                profile.VanillaMaxRcs,
                out float azDeg,
                out bool isRear,
                out float integrityPct,
                out int activeFiresCount,
                out float fireSeverity,
                out float damageMult,
                out bool isSinking);

            float finalRcs = Mathf.Max(1e-6f, intactRcs * damageMult);

            // Feed exact horizontal-plane RCS as both min & max so EG's 3D kernel cannot distort ship aspect during look-down
            rcsMin = finalRcs;
            rcsMax = finalRcs;

            if (ShouldRecordTelemetry(profile, vessel, observerUnit, out bool isFriendly))
            {
                float sinAz = Mathf.Sin(azDeg * Mathf.Deg2Rad);
                profile.LastEvalTime = GameTime.missionElapsedTime;
                profile.LastObserverUnit = observerUnit;
                profile.LastHitWasFriendly = isFriendly;
                profile.LastVanillaAspectRcs = Mathf.Max(1e-6f, Mathf.Lerp(profile.VanillaMinRcs, profile.VanillaMaxRcs, sinAz));
                profile.LastIncomingRcs = profile.VanillaMaxRcs;
                profile.LastBandFactor = 1.0f;
                profile.LastFinalRcs = finalRcs;
                profile.LastAzimuthDeg = azDeg;
                profile.LastBankOrElevDeg = 0f;
                profile.LastHitWasRear = isRear;
                profile.LastVesselIntegrityPct = integrityPct;
                profile.LastVesselFiresCount = activeFiresCount;
                profile.LastVesselFireSeverity = fireSeverity;
                profile.LastVesselDamageMult = damageMult;
                profile.LastVesselSinking = isSinking;
                profile.LastEvalSource = "EG Radar/Seeker";
            }

            return true;
        }
    }
}

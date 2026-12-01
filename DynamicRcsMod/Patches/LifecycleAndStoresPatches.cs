using System;
using DynamicRcsMod.Core;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace DynamicRcsMod.Patches
{
    /// <summary>
    /// Hooks aircraft/helicopter initialization, external container attachment, weapon launch,
    /// fuel tank discard, save-game ammo restoration, and unit destruction for deterministic
    /// zero-leak <see cref="UnitRcsProfile"/> lifecycle management.
    /// Split into individual patch classes with explicit parameter signatures so no single
    /// overload ambiguity or future update can abort sibling hooks.
    /// </summary>
    internal static class LifecycleAndStoresPatches
    {
        [HarmonyPatch(
            typeof(WeaponSystemHardpoint),
            "LoadWeaponContainer",
            new Type[] { typeof(IniHandler), typeof(Vector3), typeof(Vector3), typeof(GameObject), typeof(ObjectBaseParameters) })]
        internal static class LoadWeaponContainerPatch
        {
            [HarmonyPostfix]
            private static void Postfix(WeaponSystemHardpoint __instance, IniHandler weaponIni)
            {
                try
                {
                    if (__instance?._baseObject is Aircraft || __instance?._baseObject is Helicopter)
                    {
                        DynamicRcsManager.RecordAttachedContainer(__instance, weaponIni);
                    }
                }
                catch (Exception ex)
                {
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] LoadWeaponContainerPatch error: {ex.Message}");
                }
            }
        }

        [HarmonyPatch(
            typeof(ObjectBaseLoader),
            nameof(ObjectBaseLoader.LoadWeaponSystems),
            new Type[] { typeof(IniHandler), typeof(ObjectBaseParameters), typeof(ObjectBase) })]
        internal static class LoadWeaponSystemsPatch
        {
            [HarmonyPostfix]
            private static void Postfix(ObjectBase obj)
            {
                try
                {
                    if (obj is Aircraft || obj is Helicopter)
                    {
                        DynamicRcsManager.RecomputeUnitProfile(obj);
                    }
                }
                catch (Exception ex)
                {
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] LoadWeaponSystemsPatch error: {ex.Message}");
                }
            }
        }

        [HarmonyPatch(
            typeof(Aircraft),
            nameof(Aircraft.init),
            new Type[] { typeof(AircraftParameters) })]
        internal static class AircraftInitPatch
        {
            [HarmonyPostfix]
            private static void Postfix(Aircraft __instance)
            {
                try
                {
                    DynamicRcsManager.RecomputeUnitProfile(__instance);
                }
                catch (Exception ex)
                {
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] AircraftInitPatch error: {ex.Message}");
                }
            }
        }

        [HarmonyPatch(
            typeof(Helicopter),
            nameof(Helicopter.init),
            new Type[0])]
        internal static class HelicopterInitPatch
        {
            [HarmonyPostfix]
            private static void Postfix(Helicopter __instance)
            {
                try
                {
                    DynamicRcsManager.RecomputeUnitProfile(__instance);
                }
                catch (Exception ex)
                {
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] HelicopterInitPatch error: {ex.Message}");
                }
            }
        }

        [HarmonyPatch(
            typeof(Vessel),
            nameof(Vessel.init),
            new Type[] { typeof(VesselParameters) })]
        internal static class VesselInitPatch
        {
            [HarmonyPostfix]
            private static void Postfix(Vessel __instance)
            {
                try
                {
                    DynamicRcsManager.RecomputeUnitProfile(__instance);
                }
                catch (Exception ex)
                {
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] VesselInitPatch error: {ex.Message}");
                }
            }
        }

        [HarmonyPatch(
            typeof(WeaponSystemHardpoint),
            nameof(WeaponSystemHardpoint.launch),
            new Type[] { typeof(ObjectBase), typeof(Vector3), typeof(Vector3), typeof(Vector3) })]
        internal static class HardpointLaunchPatch
        {
            [HarmonyPostfix]
            private static void Postfix(WeaponSystemHardpoint __instance)
            {
                try
                {
                    DynamicRcsManager.NotifyWeaponLaunched(__instance);
                }
                catch (Exception ex)
                {
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] HardpointLaunchPatch error: {ex.Message}");
                }
            }
        }

        [HarmonyPatch(
            typeof(WeaponBase),
            nameof(WeaponBase.CommonLaunchSettings),
            new Type[] { typeof(ObjectBase), typeof(Vector3), typeof(WeaponSystem), typeof(bool) })]
        internal static class CommonLaunchSettingsPatch
        {
            [HarmonyPostfix]
            private static void Postfix(WeaponSystem weaponSystem)
            {
                try
                {
                    if (weaponSystem?._baseObject is Aircraft || weaponSystem?._baseObject is Helicopter)
                    {
                        DynamicRcsManager.NotifyWeaponLaunched(weaponSystem);
                    }
                }
                catch (Exception ex)
                {
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] CommonLaunchSettingsPatch error: {ex.Message}");
                }
            }
        }

        [HarmonyPatch(
            typeof(WeaponSystem),
            nameof(WeaponSystem.LoadAmmoCountFromFile),
            new Type[] { typeof(IniHandler), typeof(string) })]
        internal static class LoadAmmoCountFromFilePatch
        {
            [HarmonyPostfix]
            private static void Postfix(WeaponSystem __instance)
            {
                try
                {
                    if (__instance?._baseObject is Aircraft || __instance?._baseObject is Helicopter)
                    {
                        DynamicRcsManager.RecomputeUnitProfile(__instance._baseObject);
                    }
                }
                catch (Exception ex)
                {
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] LoadAmmoCountFromFilePatch error: {ex.Message}");
                }
            }
        }

        [HarmonyPatch(
            typeof(ObjectBase),
            nameof(ObjectBase.destroyObject),
            new Type[] { typeof(bool), typeof(bool), typeof(TacView.TCEvent) })]
        internal static class DestroyObjectPatch
        {
            [HarmonyPostfix]
            private static void Postfix(ObjectBase __instance)
            {
                try
                {
                    DynamicRcsManager.NotifyUnitDestroyed(__instance);
                }
                catch (Exception ex)
                {
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] DestroyObjectPatch error: {ex.Message}");
                }
            }
        }

        [HarmonyPatch(typeof(ObjectBase), "OnDestroy", new Type[0])]
        internal static class OnDestroyPatch
        {
            [HarmonyPostfix]
            private static void Postfix(ObjectBase __instance)
            {
                try
                {
                    DynamicRcsManager.NotifyUnitDestroyed(__instance);
                }
                catch
                {
                    // Ignore teardown exceptions on application quit.
                }
            }
        }
    }
}

using System;
using System.Reflection;
using DynamicRcsMod.Core;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace DynamicRcsMod.Patches
{
    internal static class FcrEvalContext
    {
        [ThreadStatic]
        public static int Depth;

        [ThreadStatic]
        public static Vector3 TrueSensorPos;

        [ThreadStatic]
        public static string EvalSource;

        [ThreadStatic]
        public static ObjectBase ObserverUnit;
    }

    /// <summary>
    /// Enables aspect-aware 3D and dynamic-store RCS on both dedicated Fire Control Radars
    /// (<see cref="SensorSystemRadar.RadarType.Targeting"/> -> 5-param <c>GetFCRDetectionRange</c>)
    /// and multifunction/AESA launch range checks (<c>GetRangeInternal</c> / <c>CheckTargetIsDetectableByRadar</c>).
    /// Explicitly avoids patching the 12-param <c>GetFCRDetectionRange</c> overload used for friendly missile command links.
    /// </summary>
    [HarmonyPatch]
    internal static class FireControlAspectPatches
    {
        [HarmonyPatch(typeof(SensorSystemRadar), "GetRangeInternal")]
        internal static class GetRangeInternalScope
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(SensorSystemRadar __instance)
            {
                FcrEvalContext.Depth++;
                FcrEvalContext.TrueSensorPos = __instance != null ? __instance.SensorPosition : Vector3.zero;
                FcrEvalContext.EvalSource = __instance != null && __instance._type == SensorSystemRadar.RadarType.Targeting
                    ? "FCR Targeting"
                    : "AESA/MFR Range";
                FcrEvalContext.ObserverUnit = __instance?._baseObject;
            }

            private static void Finalizer()
            {
                if (FcrEvalContext.Depth > 0)
                    FcrEvalContext.Depth--;

                if (FcrEvalContext.Depth == 0)
                    FcrEvalContext.ObserverUnit = null;
            }
        }

        [HarmonyPatch(
            typeof(WeaponSystem),
            nameof(WeaponSystem.CheckTargetIsDetectableByRadar),
            new Type[] { typeof(SensorSystemRadar), typeof(ObjectBase), typeof(ObjectBase.SensorRangeOptions) })]
        internal static class CheckTargetDetectableScope
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(SensorSystemRadar ssr)
            {
                FcrEvalContext.Depth++;
                FcrEvalContext.TrueSensorPos = ssr != null ? ssr.SensorPosition : Vector3.zero;
                FcrEvalContext.EvalSource = "Launch Radar Check";
                FcrEvalContext.ObserverUnit = ssr?._baseObject;
            }

            private static void Finalizer()
            {
                if (FcrEvalContext.Depth > 0)
                    FcrEvalContext.Depth--;

                if (FcrEvalContext.Depth == 0)
                    FcrEvalContext.ObserverUnit = null;
            }
        }

        [HarmonyPatch]
        internal static class GetFcrDetectionRangeAspectPatch
        {
            private static MethodBase TargetMethod()
            {
                MethodInfo[] methods = typeof(RadarCalculator).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo m = methods[i];
                    if (m.Name != nameof(RadarCalculator.GetFCRDetectionRange))
                        continue;

                    ParameterInfo[] ps = m.GetParameters();
                    for (int j = 0; j < ps.Length; j++)
                    {
                        if (ps[j].ParameterType == typeof(SensorSystemRadar))
                            return m;
                    }
                }
                return null;
            }

            [HarmonyPriority(Priority.Last)]
            private static void Prefix(
                Vector3 sourcePosition,
                ref float rcs,
                SensorSystemRadar radarSystem,
                ObjectBase targetObject)
            {
                if (DynamicRcsConfig.EnableMod?.Value == false ||
                    DynamicRcsConfig.EnableFcrAspectRealism?.Value == false)
                {
                    return;
                }

                if (targetObject == null || radarSystem == null)
                    return;

                if (!(targetObject is Aircraft || targetObject is Helicopter || targetObject is Missile || targetObject is Vessel))
                    return;

                float vanillaMax = targetObject._sensorData != null ? targetObject._sensorData._maxRCS : rcs;
                rcs = DynamicRcsManager.EvaluateDynamicRcs(
                    targetObject,
                    sourcePosition,
                    rcs,
                    vanillaMax,
                    "FCR Targeting",
                    radarSystem._baseObject);
            }
        }
    }
}

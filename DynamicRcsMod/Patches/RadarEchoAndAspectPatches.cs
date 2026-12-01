using System;
using System.Reflection;
using DynamicRcsMod.Core;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace DynamicRcsMod.Patches
{
    internal static class RadarEvalContext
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
    /// Scopes radar echo evaluation with a <see cref="ThreadStaticAttribute"/> context so
    /// <see cref="SensorUtils.calculateTargetReflectionValue"/> only applies dynamic RCS physics
    /// during radar sweeps (leaving Visual/IR identification and submarine periscopes untouched).
    /// Runs at <see cref="Priority.Last"/> to preserve Pacific 2027 <c>BandRcsPatch</c> scaling.
    /// </summary>
    [HarmonyPatch]
    internal static class RadarEchoAndAspectPatches
    {
        [HarmonyPatch]
        internal static class CreateRadarEchoScope
        {
            private static MethodBase TargetMethod()
            {
                MethodInfo[] methods = typeof(RadarCalculator).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo m = methods[i];
                    if (m.Name != nameof(RadarCalculator.createRadarEcho))
                        continue;

                    ParameterInfo[] ps = m.GetParameters();
                    for (int j = 0; j < ps.Length; j++)
                    {
                        if (ps[j].ParameterType == typeof(Globals.Frequency) && ps[j].Name == "frequency")
                            return m;
                    }
                }
                return null;
            }

            [HarmonyPriority(Priority.First)]
            private static void Prefix(Vector3 sourcePosition, ref bool ignoreAspect)
            {
                RadarEvalContext.Depth++;
                if (FcrEvalContext.Depth > 0)
                {
                    RadarEvalContext.TrueSensorPos = FcrEvalContext.TrueSensorPos;
                    RadarEvalContext.EvalSource = FcrEvalContext.EvalSource;
                    RadarEvalContext.ObserverUnit = FcrEvalContext.ObserverUnit;
                    if (DynamicRcsConfig.EnableMod?.Value != false &&
                        DynamicRcsConfig.EnableFcrAspectRealism?.Value != false)
                    {
                        ignoreAspect = false;
                    }
                }
                else
                {
                    RadarEvalContext.TrueSensorPos = sourcePosition;
                    RadarEvalContext.EvalSource = "Search/Seeker";
                    RadarEvalContext.ObserverUnit = null;
                }
            }

            private static void Finalizer()
            {
                if (RadarEvalContext.Depth > 0)
                    RadarEvalContext.Depth--;

                if (RadarEvalContext.Depth == 0)
                    RadarEvalContext.ObserverUnit = null;
            }
        }

        [HarmonyPatch(typeof(SensorUtils), nameof(SensorUtils.calculateTargetReflectionValue))]
        internal static class CalculateTargetReflectionPostfix
        {
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(
                Vector3 ownTrajectory,
                ObjectBase targetObject,
                float minReflection,
                float maxReflection,
                SensorEcho __result)
            {
                if (RadarEvalContext.Depth <= 0 || __result == null || targetObject == null)
                    return;

                if (DynamicRcsConfig.EnableMod?.Value == false)
                    return;

                if (!(targetObject is Aircraft || targetObject is Helicopter || targetObject is Missile || targetObject is Vessel))
                    return;

                if (targetObject._type == ObjectBase.ObjectType.Chaff ||
                    targetObject._type == ObjectBase.ObjectType.Noisemaker)
                {
                    return;
                }

                // Reconstruct vanilla horizontal aspect RCS so Pacific 2027's BandRcsPatch multiplier can be extracted accurately
                float num = Vector3.Angle(ownTrajectory, targetObject.getTransform().forward);
                float t = 1f - Mathf.Abs(num - 90f) / 90f;
                float vanillaAspectRcs = Mathf.Lerp(minReflection, maxReflection, t);

                float finalRcs = DynamicRcsManager.EvaluateDynamicRcs(
                    targetObject,
                    RadarEvalContext.TrueSensorPos,
                    __result._rcs,
                    vanillaAspectRcs,
                    RadarEvalContext.EvalSource,
                    RadarEvalContext.ObserverUnit);

                __result._rcs = finalRcs;
                __result._signalValue = finalRcs;
            }
        }
    }
}

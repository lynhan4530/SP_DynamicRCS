using System;
using System.Reflection;
using DynamicRcsMod.Core;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace DynamicRcsMod.Bridges
{
    /// <summary>
    /// Zero-hard-dependency runtime reflection bridge to <c>ExtendedGuidance.dll</c>
    /// (<c>euromod.extended-guidance</c>, Workshop ID 3784474738).
    /// Patches <c>ExtendedGuidance.Runtime.MakeEcho</c> using a compiled closed-generic static
    /// postfix (<see cref="MakeEchoPostfix{TEcho}"/>) so worker-thread missile seekers receive
    /// dynamic store/pylon/bay/bank RCS bounds without mutating <c>_sensorData</c>.
    /// </summary>
    internal static class EgBridge
    {
        public const string EgHarmonyId = "euromod.extended-guidance";
        private const string EgAssemblyName = "ExtendedGuidance";
        private const int ProbeIntervalTicks = 2000;

        private static Harmony _harmony;
        private static volatile bool _probePending = true;
        private static int _lastProbeTick = System.Environment.TickCount - ProbeIntervalTicks;
        private static bool _bound;
        private static bool _runtimeHooksAttempted;
        private static AccessTools.FieldRef<bool> _activeFieldRef;
        private static Type _runtimeType;
        private static Type _echoType;
        private static FieldInfo _echoRcsMinField;
        private static FieldInfo _echoRcsMaxField;

        public static bool IsHooked { get; private set; }
        public static string LastError { get; private set; }
        public static long MakeEchoHits { get; private set; }
        private static bool _loggedRuntimeException;

        public static void Initialize(Harmony harmony)
        {
            _harmony = harmony;
            AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
            _ = IsActive;
        }

        private static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs args)
        {
            try
            {
                string loadedName = args?.LoadedAssembly?.GetName()?.Name;
                if (string.Equals(loadedName, EgAssemblyName, StringComparison.OrdinalIgnoreCase))
                {
                    _probePending = true;
                }
            }
            catch
            {
                // Never throw inside AppDomain.AssemblyLoad.
            }
        }

        public static bool IsActive
        {
            get
            {
                EnsureBound();

                bool active = false;
                if (_bound)
                {
                    try
                    {
                        active = _activeFieldRef != null
                            ? _activeFieldRef()
                            : Harmony.HasAnyPatches(EgHarmonyId);
                    }
                    catch
                    {
                        active = false;
                    }
                }

                if (active && !_runtimeHooksAttempted)
                {
                    ApplyRuntimeHooks();
                }

                return active;
            }
        }

        private static void EnsureBound()
        {
            if (_bound)
                return;

            int nowTicks = System.Environment.TickCount;
            if (!_probePending && unchecked(nowTicks - _lastProbeTick) < ProbeIntervalTicks)
                return;

            _probePending = false;
            _lastProbeTick = nowTicks;

            try
            {
                Assembly egAsm = null;
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Assembly asm = assemblies[i];
                    if (asm != null && string.Equals(asm.GetName().Name, EgAssemblyName, StringComparison.OrdinalIgnoreCase))
                    {
                        egAsm = asm;
                        break;
                    }
                }

                if (egAsm == null)
                    return;

                const BindingFlags AllStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                Type statusApiType = egAsm.GetType("ExtendedGuidance.MissileStatusApi", throwOnError: false);
                if (statusApiType != null)
                {
                    FieldInfo activeField = statusApiType.GetField("Active", AllStatic);
                    if (activeField != null && activeField.FieldType == typeof(bool))
                    {
                        _activeFieldRef = AccessTools.StaticFieldRefAccess<bool>(activeField);
                    }
                }

                _runtimeType = egAsm.GetType("ExtendedGuidance.Runtime", throwOnError: false);
                _echoType = egAsm.GetType("ExtendedGuidance.Echo", throwOnError: false);
                _bound = _runtimeType != null && _echoType != null;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                DynamicRcsPlugin.Log?.LogDebug($"[DynamicRCS] EgBridge.EnsureBound probe exception: {ex.Message}");
            }
        }

        private static void ApplyRuntimeHooks()
        {
            if (_runtimeHooksAttempted || _harmony == null || _runtimeType == null || _echoType == null)
                return;

            _runtimeHooksAttempted = true;
            LastError = null;

            try
            {
                const BindingFlags AllStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                const BindingFlags AllInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

                MethodInfo makeEcho = _runtimeType.GetMethod("MakeEcho", AllStatic);
                if (makeEcho == null)
                {
                    LastError = "Runtime.MakeEcho not found";
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] EgBridge: {LastError}.");
                    return;
                }

                _echoRcsMinField = _echoType.GetField("RcsMin", AllInstance);
                _echoRcsMaxField = _echoType.GetField("RcsMax", AllInstance);
                MethodInfo openPostfix = typeof(EgBridge).GetMethod(nameof(MakeEchoPostfix), AllStatic);

                if (_echoRcsMinField == null || _echoRcsMaxField == null || openPostfix == null)
                {
                    LastError = "Echo.RcsMin/RcsMax fields not found";
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] EgBridge: {LastError}.");
                    return;
                }

                MethodInfo closedPostfix = openPostfix.MakeGenericMethod(_echoType);
                _harmony.Patch(makeEcho, postfix: new HarmonyMethod(closedPostfix));
                IsHooked = true;
                DynamicRcsPlugin.Log?.LogInfo("[DynamicRCS] ExtendedGuidance detected — dynamic RCS seeker bridge active.");
            }
            catch (Exception ex)
            {
                IsHooked = false;
                LastError = ex.Message;
                DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] EgBridge hook installation failed: {ex}");
            }
        }

        private static void MakeEchoPostfix<TEcho>(ObjectBase o, ObjectBase receiver, ref TEcho __result)
            where TEcho : struct
        {
            if (DynamicRcsConfig.EnableMod?.Value == false ||
                DynamicRcsConfig.EnableExtendedGuidanceBridge?.Value == false ||
                o == null ||
                _echoRcsMinField == null ||
                _echoRcsMaxField == null)
            {
                return;
            }

            try
            {
                Vector3 receiverPos = receiver != null ? receiver.transform.position : Vector3.zero;
                if (DynamicRcsManager.GetDynamicBoundsForEg(o, receiver, receiverPos, out double dynMin, out double dynMax))
                {
                    TypedReference tr = __makeref(__result);
                    _echoRcsMinField.SetValueDirect(tr, dynMin);
                    _echoRcsMaxField.SetValueDirect(tr, dynMax);
                    MakeEchoHits++;
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                if (!_loggedRuntimeException)
                {
                    _loggedRuntimeException = true;
                    DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] EgBridge MakeEchoPostfix error: {ex}");
                }
            }
        }
    }
}

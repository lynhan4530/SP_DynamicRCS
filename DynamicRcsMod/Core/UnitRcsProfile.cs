using System.Collections.Generic;
using SeaPower;

namespace DynamicRcsMod.Core
{
    /// <summary>
    /// Cached per-unit RCS profile keyed by <see cref="ObjectBase.UniqueID"/>.
    /// Recomputed only on spawn/loadout/launch/save-load events; read with zero heap allocations
    /// on the main radar sweep hot path.
    /// </summary>
    internal sealed class UnitRcsProfile
    {
        public int UnitUniqueId;
        public string IniName;
        public string DisplayName;
        public string LoadoutVariant;

        // Immutable airframe baselines (clean configuration)
        public float VanillaMinRcs;
        public float VanillaMaxRcs;
        public float CleanNoseRcs;
        public float CleanBroadsideRcs;
        public bool IsStealthAirframe;
        public float TailAspectMultiplier;
        public float EmptyPylonPairRcs;
        public bool UsedCuratedBaseline;

        // Event-recomputed store & pylon totals
        public float ExternalStoresNoseRcs;
        public float ExternalStoresBroadsideRcs;
        public float EmptyPylonFloorNoseRcs;
        public float EmptyPylonFloorBroadsideRcs;

        public int VisibleExternalPylonCount;
        public int MountedExternalWeaponCount;
        public int MountedExternalContainerCount;
        public int InternalWeaponCount;
        public bool HadExternalLoadAtSpawn;
        public bool HadNonExemptExternalAtSpawn;
        public bool SidewinderStealthExceptionActive;
        public int InitialExternalStationCount;

        // Flat array for zero-GC bay-door state polling
        public WeaponSystem[] InternalBaySystems = System.Array.Empty<WeaponSystem>();
        public double LastBayOpenTime = -999.0;

        // Non-hot-path diagnostic summary for F10 overlay (rebuilt only on store events)
        public readonly List<string> DiagnosticStoreLines = new List<string>(8);
        public readonly List<string> DiagnosticBayNames = new List<string>(4);

        // Flat hot-path telemetry (zero GC)
        public double LastEvalTime = -1.0;
        public ObjectBase LastObserverUnit;
        public float LastIncomingRcs;
        public float LastBandFactor = 1.0f;
        public float LastFinalRcs;
        public float LastAzimuthDeg;
        public float LastBankOrElevDeg;
        public bool LastHitWasRear;
        public bool LastBayOpen;
        public bool LastBayPhysicallyOpen;
        public float LastBayHoldRemaining;
        public string LastEvalSource = "None";
    }
}

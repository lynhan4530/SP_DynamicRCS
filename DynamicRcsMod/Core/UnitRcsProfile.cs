using System.Collections.Generic;
using SeaPower;

namespace DynamicRcsMod.Core
{
    internal enum ProfileDomain
    {
        Aircraft,
        Missile,
        Vessel
    }

    /// <summary>
    /// Cached per-unit RCS profile keyed by <see cref="ObjectBase.UniqueID"/>.
    /// Recomputed only on spawn/loadout/launch/save-load events; read with zero heap allocations
    /// on the main radar sweep hot path.
    /// </summary>
    internal sealed class UnitRcsProfile
    {
        public int UnitUniqueId;
        public ProfileDomain Domain;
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
        public bool LastHitWasFriendly;
        public float LastVanillaAspectRcs;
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

        // Phase 2: Missile plume state & telemetry
        public MissilePropulsionClass MissilePropulsion;
        public float MissileBoostPlumeMult = 2.8f;
        public float MissileSustainerPlumeMult = 1.7f;
        public float MissileMaxBoostSeconds;
        public bool LastMissileBurning;
        public bool LastMissileInBoost;
        public float LastMissilePlumeMult = 1.0f;

        // Phase 2: Surface vessel aspect, damage & fire state & telemetry
        public VesselStealthTier VesselTier;
        public float VesselBowRcs;
        public float VesselBroadsideRcs;
        public float VesselSternMult = 1.20f;
        public float VesselBeamFlashBoost = 0.15f;
        public float VesselMaxDamageMult = 1.35f;
        public float VesselDisplacement;
        public bool VesselBowFixApplied;
        public float LastVesselIntegrityPct = 100f;
        public int LastVesselFiresCount;
        public float LastVesselFireSeverity;
        public float LastVesselDamageMult = 1.0f;
        public bool LastVesselSinking;
    }
}

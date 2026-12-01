using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DynamicRcsMod.Core
{
    internal enum MatchMode
    {
        Exact,
        Prefix,
        Contains
    }

    internal struct AircraftBaselineRule
    {
        public string Pattern;
        public MatchMode Mode;
        public float CleanNoseRcs;
        public float CleanBroadsideRcs;
        public bool IsStealthAirframe;
        public float TailMultiplier;
        public float EmptyPylonPairRcs;
        public string Notes;
    }

    internal struct StoreProfileRule
    {
        public string Pattern;
        public MatchMode Mode;
        public string Category;
        public float NoseRcs;
        public float BroadsideRcs;
        public float PylonCavityFloor;
        public bool IsStealthPod;
        public string Notes;
    }

    internal enum MissilePropulsionClass
    {
        SolidRocket,
        DualPulseOrRamjet,
        TurbojetCruise,
        StealthTurbojetCruise,
        BallisticOrHypersonic,
        GlideUnpowered
    }

    internal struct MissileProfileRule
    {
        public string Pattern;
        public MatchMode Mode;
        public MissilePropulsionClass PropulsionClass;
        public float BoostPlumeMult;
        public float SustainerPlumeMult;
        public float MaxBoostSeconds;
        public string Notes;
    }

    internal enum VesselStealthTier
    {
        Stealth,
        ReducedLO,
        Conventional
    }

    internal struct VesselProfileRule
    {
        public string Pattern;
        public MatchMode Mode;
        public VesselStealthTier StealthTier;
        public float BowToBeamRatio;
        public float SternToBowMult;
        public float BeamFlashBoost;
        public float MaxDamageRcsMult;
        public string Notes;
    }

    /// <summary>
    /// Loads and queries curated aircraft, store/pylon, missile plume, and vessel RCS profiles
    /// from <c>rcs_tables/*.csv</c> with built-in defaults so standalone DLL installs work out of the box.
    /// </summary>
    internal static class RcsTables
    {
        private static readonly List<AircraftBaselineRule> AircraftRules = new List<AircraftBaselineRule>(64);
        private static readonly List<StoreProfileRule> StoreRules = new List<StoreProfileRule>(64);
        private static readonly List<MissileProfileRule> MissileRules = new List<MissileProfileRule>(64);
        private static readonly List<VesselProfileRule> VesselRules = new List<VesselProfileRule>(64);
        private static bool _initialized;

        public static void Initialize(string assemblyDir)
        {
            if (_initialized)
                return;

            _initialized = true;
            AircraftRules.Clear();
            StoreRules.Clear();
            MissileRules.Clear();
            VesselRules.Clear();

            SeedDefaultAircraftRules();
            SeedDefaultStoreRules();
            SeedDefaultMissileRules();
            SeedDefaultVesselRules();

            if (string.IsNullOrEmpty(assemblyDir))
                return;

            string primaryDir = Path.Combine(assemblyDir, "rcs_tables");
            string fallbackDir = Path.GetFullPath(Path.Combine(assemblyDir, "..", "..", "data", "rcs_tables"));
            string tableDir = Directory.Exists(primaryDir) ? primaryDir : (Directory.Exists(fallbackDir) ? fallbackDir : null);
            if (tableDir == null)
                return;

            string aircraftCsv = Path.Combine(tableDir, "aircraft_clean_baselines.csv");
            if (File.Exists(aircraftCsv))
                LoadAircraftCsv(aircraftCsv);

            string storeCsv = Path.Combine(tableDir, "store_rcs_profiles.csv");
            if (File.Exists(storeCsv))
                LoadStoreCsv(storeCsv);

            string missileCsv = Path.Combine(tableDir, "missile_rcs_profiles.csv");
            if (File.Exists(missileCsv))
                LoadMissileCsv(missileCsv);

            string vesselCsv = Path.Combine(tableDir, "vessel_rcs_profiles.csv");
            if (File.Exists(vesselCsv))
                LoadVesselCsv(vesselCsv);

            DynamicRcsPlugin.Log?.LogInfo(
                $"[DynamicRCS] Loaded {AircraftRules.Count} aircraft, {StoreRules.Count} store, {MissileRules.Count} missile, {VesselRules.Count} vessel rules from '{tableDir}'.");
        }

        public static bool TryResolveAircraftBaseline(string iniName, out AircraftBaselineRule best)
        {
            best = default;
            if (string.IsNullOrEmpty(iniName))
                return false;

            string key = iniName.Trim().ToLowerInvariant();
            int bestScore = -1;
            bool found = false;

            for (int i = 0; i < AircraftRules.Count; i++)
            {
                AircraftBaselineRule rule = AircraftRules[i];
                if (!Matches(key, rule.Pattern, rule.Mode, out int score))
                    continue;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = rule;
                    found = true;
                }
            }

            return found;
        }

        public static bool TryResolveStoreProfile(string storeName, out StoreProfileRule best)
        {
            best = default;
            if (string.IsNullOrEmpty(storeName))
                return false;

            string key = storeName.Trim().ToLowerInvariant();
            int bestScore = -1;
            bool found = false;

            for (int i = 0; i < StoreRules.Count; i++)
            {
                StoreProfileRule rule = StoreRules[i];
                if (!Matches(key, rule.Pattern, rule.Mode, out int score))
                    continue;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = rule;
                    found = true;
                }
            }

            return found;
        }

        public static bool TryResolveMissileProfile(string ammoName, out MissileProfileRule best)
        {
            best = default;
            if (string.IsNullOrEmpty(ammoName))
                return false;

            string key = ammoName.Trim().ToLowerInvariant();
            int bestScore = -1;
            bool found = false;

            for (int i = 0; i < MissileRules.Count; i++)
            {
                MissileProfileRule rule = MissileRules[i];
                if (!Matches(key, rule.Pattern, rule.Mode, out int score))
                    continue;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = rule;
                    found = true;
                }
            }

            return found;
        }

        public static bool TryResolveVesselProfile(string iniName, out VesselProfileRule best)
        {
            best = default;
            if (string.IsNullOrEmpty(iniName))
                return false;

            string key = iniName.Trim().ToLowerInvariant();
            int bestScore = -1;
            bool found = false;

            for (int i = 0; i < VesselRules.Count; i++)
            {
                VesselProfileRule rule = VesselRules[i];
                if (!Matches(key, rule.Pattern, rule.Mode, out int score))
                    continue;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = rule;
                    found = true;
                }
            }

            return found;
        }

        private static bool Matches(string input, string pattern, MatchMode mode, out int score)
        {
            score = -1;
            if (string.IsNullOrEmpty(pattern))
                return false;

            switch (mode)
            {
                case MatchMode.Exact:
                    if (string.Equals(input, pattern, StringComparison.Ordinal))
                    {
                        score = 10000 + pattern.Length;
                        return true;
                    }
                    return false;
                case MatchMode.Prefix:
                    if (input.StartsWith(pattern, StringComparison.Ordinal))
                    {
                        score = 5000 + pattern.Length;
                        return true;
                    }
                    return false;
                default:
                    if (input.Contains(pattern, StringComparison.Ordinal))
                    {
                        score = 1000 + pattern.Length;
                        return true;
                    }
                    return false;
            }
        }

        private static void LoadAircraftCsv(string path)
        {
            try
            {
                string[] lines = File.ReadAllLines(path);
                List<AircraftBaselineRule> parsed = new List<AircraftBaselineRule>(lines.Length);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#' || line.StartsWith("Pattern,", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string[] cols = line.Split(',');
                    if (cols.Length < 7)
                        continue;

                    if (!TryParseFloat(cols[2], out float nose) ||
                        !TryParseFloat(cols[3], out float broad) ||
                        !TryParseBool(cols[4], out bool isStealth) ||
                        !TryParseFloat(cols[5], out float tailMult) ||
                        !TryParseFloat(cols[6], out float pylonPair))
                        continue;

                    parsed.Add(new AircraftBaselineRule
                    {
                        Pattern = cols[0].Trim().ToLowerInvariant(),
                        Mode = ParseMatchMode(cols[1]),
                        CleanNoseRcs = nose,
                        CleanBroadsideRcs = broad,
                        IsStealthAirframe = isStealth,
                        TailMultiplier = tailMult,
                        EmptyPylonPairRcs = pylonPair,
                        Notes = cols.Length > 7 ? cols[7].Trim() : string.Empty
                    });
                }

                if (parsed.Count > 0)
                {
                    AircraftRules.Clear();
                    AircraftRules.AddRange(parsed);
                }
            }
            catch (Exception ex)
            {
                DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] Failed reading '{path}': {ex.Message} — keeping built-in aircraft defaults.");
            }
        }

        private static void LoadStoreCsv(string path)
        {
            try
            {
                string[] lines = File.ReadAllLines(path);
                List<StoreProfileRule> parsed = new List<StoreProfileRule>(lines.Length);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#' || line.StartsWith("Pattern,", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string[] cols = line.Split(',');
                    if (cols.Length < 7)
                        continue;

                    if (!TryParseFloat(cols[3], out float nose) ||
                        !TryParseFloat(cols[4], out float broad) ||
                        !TryParseFloat(cols[5], out float pylonFloor) ||
                        !TryParseBool(cols[6], out bool stealthPod))
                        continue;

                    parsed.Add(new StoreProfileRule
                    {
                        Pattern = cols[0].Trim().ToLowerInvariant(),
                        Mode = ParseMatchMode(cols[1]),
                        Category = cols[2].Trim(),
                        NoseRcs = nose,
                        BroadsideRcs = broad,
                        PylonCavityFloor = pylonFloor,
                        IsStealthPod = stealthPod,
                        Notes = cols.Length > 7 ? cols[7].Trim() : string.Empty
                    });
                }

                if (parsed.Count > 0)
                {
                    StoreRules.Clear();
                    StoreRules.AddRange(parsed);
                }
            }
            catch (Exception ex)
            {
                DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] Failed reading '{path}': {ex.Message} — keeping built-in store defaults.");
            }
        }

        private static MatchMode ParseMatchMode(string raw)
        {
            if (string.Equals(raw?.Trim(), "Exact", StringComparison.OrdinalIgnoreCase))
                return MatchMode.Exact;
            if (string.Equals(raw?.Trim(), "Prefix", StringComparison.OrdinalIgnoreCase))
                return MatchMode.Prefix;
            return MatchMode.Contains;
        }

        private static bool TryParseFloat(string s, out float value)
        {
            return float.TryParse(s?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryParseBool(string s, out bool value)
        {
            return bool.TryParse(s?.Trim(), out value);
        }

        private static void SeedDefaultAircraftRules()
        {
            void Add(string pat, MatchMode mode, float nose, float broad, bool stealth, float tail, float pylon)
            {
                AircraftRules.Add(new AircraftBaselineRule
                {
                    Pattern = pat,
                    Mode = mode,
                    CleanNoseRcs = nose,
                    CleanBroadsideRcs = broad,
                    IsStealthAirframe = stealth,
                    TailMultiplier = tail,
                    EmptyPylonPairRcs = pylon,
                    Notes = "Built-in"
                });
            }

            // 5th-Gen & Stealth
            Add("b-2", MatchMode.Contains, 0.0005f, 0.003f, true, 1.15f, 0.0f);
            Add("b-21", MatchMode.Contains, 0.0003f, 0.002f, true, 1.10f, 0.0f);
            Add("f-22", MatchMode.Contains, 0.0003f, 0.005f, true, 1.45f, 0.35f);
            Add("f-35", MatchMode.Contains, 0.001f, 0.015f, true, 1.75f, 0.35f);
            Add("f35", MatchMode.Contains, 0.001f, 0.015f, true, 1.75f, 0.35f);
            Add("j-20", MatchMode.Contains, 0.0014f, 0.020f, true, 1.75f, 0.35f);
            Add("j-35", MatchMode.Contains, 0.0012f, 0.016f, true, 1.75f, 0.35f);
            Add("j-50", MatchMode.Contains, 0.0005f, 0.006f, true, 1.30f, 0.0f);
            Add("j36", MatchMode.Contains, 0.0006f, 0.008f, true, 1.30f, 0.0f);
            Add("su-57", MatchMode.Contains, 0.004f, 0.050f, true, 2.20f, 0.40f);

            // 4.5-Gen
            Add("ea-18g", MatchMode.Contains, 0.75f, 3.5f, false, 1.8f, 0.35f);
            Add("ef2000", MatchMode.Contains, 0.50f, 3.0f, false, 1.8f, 0.35f);
            Add("f-16cm", MatchMode.Contains, 0.80f, 3.2f, false, 1.8f, 0.30f);
            Add("f-16v", MatchMode.Contains, 0.80f, 3.2f, false, 1.8f, 0.30f);
            Add("f-2a", MatchMode.Contains, 1.00f, 4.0f, false, 1.8f, 0.30f);
            Add("fa-18e", MatchMode.Contains, 0.70f, 3.2f, false, 1.8f, 0.35f);
            Add("fa-18f", MatchMode.Contains, 0.75f, 3.5f, false, 1.8f, 0.35f);
            Add("j-10c", MatchMode.Contains, 0.65f, 3.0f, false, 1.8f, 0.30f);
            Add("j10c", MatchMode.Contains, 0.65f, 3.0f, false, 1.8f, 0.30f);
            Add("rafale", MatchMode.Contains, 0.55f, 2.8f, false, 1.8f, 0.35f);

            // 4th-Gen
            Add("f-14", MatchMode.Contains, 4.0f, 15.0f, false, 1.8f, 0.45f);
            Add("f-15", MatchMode.Contains, 3.5f, 12.0f, false, 1.8f, 0.40f);
            Add("f15", MatchMode.Contains, 3.5f, 12.0f, false, 1.8f, 0.40f);
            Add("f-16", MatchMode.Contains, 1.5f, 5.0f, false, 1.8f, 0.30f);
            Add("fa-18", MatchMode.Contains, 1.8f, 6.5f, false, 1.8f, 0.35f);
            Add("idf", MatchMode.Contains, 1.2f, 4.5f, false, 1.8f, 0.30f);
            Add("j-10", MatchMode.Contains, 1.4f, 5.0f, false, 1.8f, 0.30f);
            Add("j-11", MatchMode.Contains, 3.5f, 12.0f, false, 1.8f, 0.40f);
            Add("j-15", MatchMode.Contains, 3.8f, 13.0f, false, 1.8f, 0.40f);
            Add("j-16", MatchMode.Contains, 3.8f, 13.0f, false, 1.8f, 0.40f);
            Add("j16", MatchMode.Contains, 3.8f, 13.0f, false, 1.8f, 0.40f);
            Add("m2k", MatchMode.Contains, 1.8f, 6.0f, false, 1.8f, 0.30f);
            Add("mig-29", MatchMode.Contains, 2.2f, 8.0f, false, 1.8f, 0.35f);
            Add("mig-31", MatchMode.Contains, 5.0f, 16.0f, false, 1.8f, 0.45f);
            Add("mirage", MatchMode.Contains, 1.8f, 6.0f, false, 1.8f, 0.30f);
            Add("su-27", MatchMode.Contains, 3.5f, 12.0f, false, 1.8f, 0.40f);
            Add("su-30", MatchMode.Contains, 3.8f, 13.0f, false, 1.8f, 0.40f);
            Add("su-33", MatchMode.Contains, 3.8f, 13.0f, false, 1.8f, 0.40f);
            Add("su-35", MatchMode.Contains, 2.5f, 9.5f, false, 1.8f, 0.40f);

            // Legacy Cold War
            Add("a-6", MatchMode.Contains, 4.0f, 12.0f, false, 1.6f, 0.40f);
            Add("a-7", MatchMode.Contains, 2.5f, 8.0f, false, 1.6f, 0.35f);
            Add("av-8", MatchMode.Contains, 1.8f, 5.5f, false, 1.6f, 0.30f);
            Add("f-4", MatchMode.Contains, 4.5f, 14.0f, false, 1.7f, 0.40f);
            Add("mig-21", MatchMode.Contains, 1.5f, 5.0f, false, 1.6f, 0.25f);
            Add("mig-23", MatchMode.Contains, 2.5f, 8.5f, false, 1.6f, 0.30f);
            Add("su-24", MatchMode.Contains, 4.0f, 13.0f, false, 1.7f, 0.40f);
            Add("su-25", MatchMode.Contains, 3.0f, 9.5f, false, 1.6f, 0.35f);
        }

        private static void SeedDefaultStoreRules()
        {
            void Add(string pat, MatchMode mode, string cat, float nose, float broad, float floor, bool stealthPod)
            {
                StoreRules.Add(new StoreProfileRule
                {
                    Pattern = pat,
                    Mode = mode,
                    Category = cat,
                    NoseRcs = nose,
                    BroadsideRcs = broad,
                    PylonCavityFloor = floor,
                    IsStealthPod = stealthPod,
                    Notes = "Built-in"
                });
            }

            Add("usn_f-35_gun_pod", MatchMode.Exact, "Stealth Gun Pod", 0.015f, 0.06f, 0.01f, true);
            Add("fueltank", MatchMode.Contains, "Drop Tank", 0.35f, 1.25f, 0.20f, false);
            Add("_tank_", MatchMode.Contains, "Drop Tank", 0.35f, 1.25f, 0.20f, false);
            Add("tank_", MatchMode.Contains, "Drop Tank", 0.35f, 1.25f, 0.20f, false);
            Add("litening", MatchMode.Contains, "Targeting Pod", 0.18f, 0.55f, 0.16f, false);
            Add("sniper", MatchMode.Contains, "Targeting Pod", 0.16f, 0.50f, 0.15f, false);
            Add("atflir", MatchMode.Contains, "Targeting Pod", 0.18f, 0.55f, 0.16f, false);
            Add("lantirn", MatchMode.Contains, "Targeting Pod", 0.22f, 0.65f, 0.18f, false);
            Add("alq-", MatchMode.Contains, "ECM Pod", 0.25f, 0.80f, 0.20f, false);
            Add("ngj", MatchMode.Contains, "ECM Pod", 0.22f, 0.70f, 0.18f, false);
            Add("gunpod", MatchMode.Contains, "Gun Pod", 0.25f, 0.85f, 0.20f, false);
            Add("gun_pod", MatchMode.Contains, "Gun Pod", 0.25f, 0.85f, 0.20f, false);
            Add("_ter", MatchMode.Contains, "TER Rack", 0.20f, 0.60f, 0.18f, false);
            Add("_mer", MatchMode.Contains, "MER Rack", 0.30f, 0.90f, 0.25f, false);
            Add("jsm", MatchMode.Contains, "External LO Cruise Missile", 0.14f, 0.45f, 0.22f, false);
            Add("agm-158", MatchMode.Contains, "External LO Cruise Missile", 0.16f, 0.55f, 0.24f, false);
            Add("lrasm", MatchMode.Contains, "External LO Cruise Missile", 0.16f, 0.55f, 0.24f, false);
            Add("jassm", MatchMode.Contains, "External LO Cruise Missile", 0.16f, 0.55f, 0.24f, false);
            Add("scalp", MatchMode.Contains, "External Cruise Missile", 0.20f, 0.70f, 0.24f, false);
            Add("kepd", MatchMode.Contains, "External Cruise Missile", 0.20f, 0.70f, 0.24f, false);
            Add("aim-9", MatchMode.Contains, "IR AAM", 0.06f, 0.22f, 0.10f, false);
            Add("aim-132", MatchMode.Contains, "IR AAM", 0.06f, 0.22f, 0.10f, false);
            Add("iris-t", MatchMode.Contains, "IR AAM", 0.06f, 0.22f, 0.10f, false);
            Add("pl-10", MatchMode.Contains, "IR AAM", 0.06f, 0.22f, 0.10f, false);
            Add("r-73", MatchMode.Contains, "IR AAM", 0.07f, 0.25f, 0.10f, false);
            Add("aa-11", MatchMode.Contains, "IR AAM", 0.07f, 0.25f, 0.10f, false);
            Add("aim-120", MatchMode.Contains, "MRAAM", 0.10f, 0.35f, 0.14f, false);
            Add("aim-260", MatchMode.Contains, "LRAAM", 0.10f, 0.38f, 0.14f, false);
            Add("meteor", MatchMode.Contains, "LRAAM", 0.12f, 0.40f, 0.15f, false);
            Add("pl-15", MatchMode.Contains, "LRAAM", 0.11f, 0.38f, 0.14f, false);
            Add("pl-17", MatchMode.Contains, "VLRAAM", 0.18f, 0.60f, 0.18f, false);
            Add("r-77", MatchMode.Contains, "MRAAM", 0.11f, 0.38f, 0.14f, false);
            Add("aa-12", MatchMode.Contains, "MRAAM", 0.11f, 0.38f, 0.14f, false);
            Add("r-37", MatchMode.Contains, "VLRAAM", 0.20f, 0.68f, 0.18f, false);
            Add("aim-7", MatchMode.Contains, "SARH MRAAM", 0.12f, 0.42f, 0.15f, false);
            Add("aim-54", MatchMode.Contains, "Heavy LRAAM", 0.24f, 0.80f, 0.22f, false);
            Add("agm-84", MatchMode.Contains, "AShM", 0.22f, 0.75f, 0.22f, false);
            Add("agm-88", MatchMode.Contains, "ARM", 0.14f, 0.45f, 0.16f, false);
            Add("agm-65", MatchMode.Contains, "Tactical AGM", 0.14f, 0.42f, 0.15f, false);
            Add("gbu-31", MatchMode.Contains, "2000lb JDAM", 0.24f, 0.80f, 0.24f, false);
            Add("gbu-32", MatchMode.Contains, "1000lb JDAM", 0.18f, 0.60f, 0.20f, false);
            Add("gbu-38", MatchMode.Contains, "500lb JDAM", 0.14f, 0.45f, 0.16f, false);
            Add("gbu-39", MatchMode.Contains, "SDB", 0.08f, 0.26f, 0.12f, false);
            Add("gbu-53", MatchMode.Contains, "SDB-II", 0.08f, 0.26f, 0.12f, false);
            Add("gbu-12", MatchMode.Contains, "500lb LGB", 0.14f, 0.45f, 0.16f, false);
            Add("gbu-10", MatchMode.Contains, "2000lb LGB", 0.24f, 0.80f, 0.24f, false);
            Add("mk-82", MatchMode.Contains, "500lb Bomb", 0.14f, 0.42f, 0.16f, false);
            Add("mk-83", MatchMode.Contains, "1000lb Bomb", 0.18f, 0.58f, 0.20f, false);
            Add("mk-84", MatchMode.Contains, "2000lb Bomb", 0.24f, 0.78f, 0.24f, false);
            Add("yj-12", MatchMode.Contains, "Heavy AShM", 0.32f, 1.10f, 0.26f, false);
            Add("yj-83", MatchMode.Contains, "AShM", 0.22f, 0.75f, 0.22f, false);
            Add("kh-31", MatchMode.Contains, "Supersonic AGM", 0.22f, 0.75f, 0.22f, false);
            Add("kh-59", MatchMode.Contains, "Heavy AGM", 0.26f, 0.88f, 0.24f, false);
        }

        private static void LoadMissileCsv(string path)
        {
            try
            {
                string[] lines = File.ReadAllLines(path);
                List<MissileProfileRule> parsed = new List<MissileProfileRule>(lines.Length);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#' || line.StartsWith("Pattern,", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string[] cols = line.Split(',');
                    if (cols.Length < 6)
                        continue;

                    if (!Enum.TryParse(cols[2].Trim(), ignoreCase: true, out MissilePropulsionClass prop) ||
                        !TryParseFloat(cols[3], out float boostMult) ||
                        !TryParseFloat(cols[4], out float sustMult) ||
                        !TryParseFloat(cols[5], out float maxBoostSec))
                        continue;

                    parsed.Add(new MissileProfileRule
                    {
                        Pattern = cols[0].Trim().ToLowerInvariant(),
                        Mode = ParseMatchMode(cols[1]),
                        PropulsionClass = prop,
                        BoostPlumeMult = boostMult,
                        SustainerPlumeMult = sustMult,
                        MaxBoostSeconds = maxBoostSec,
                        Notes = cols.Length > 6 ? cols[6].Trim() : string.Empty
                    });
                }

                if (parsed.Count > 0)
                {
                    MissileRules.Clear();
                    MissileRules.AddRange(parsed);
                }
            }
            catch (Exception ex)
            {
                DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] Failed reading '{path}': {ex.Message} — keeping built-in missile defaults.");
            }
        }

        private static void LoadVesselCsv(string path)
        {
            try
            {
                string[] lines = File.ReadAllLines(path);
                List<VesselProfileRule> parsed = new List<VesselProfileRule>(lines.Length);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#' || line.StartsWith("Pattern,", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string[] cols = line.Split(',');
                    if (cols.Length < 7)
                        continue;

                    if (!Enum.TryParse(cols[2].Trim(), ignoreCase: true, out VesselStealthTier tier) ||
                        !TryParseFloat(cols[3], out float bowRatio) ||
                        !TryParseFloat(cols[4], out float sternMult) ||
                        !TryParseFloat(cols[5], out float beamFlash) ||
                        !TryParseFloat(cols[6], out float maxDmg))
                        continue;

                    parsed.Add(new VesselProfileRule
                    {
                        Pattern = cols[0].Trim().ToLowerInvariant(),
                        Mode = ParseMatchMode(cols[1]),
                        StealthTier = tier,
                        BowToBeamRatio = bowRatio,
                        SternToBowMult = sternMult,
                        BeamFlashBoost = beamFlash,
                        MaxDamageRcsMult = maxDmg,
                        Notes = cols.Length > 7 ? cols[7].Trim() : string.Empty
                    });
                }

                if (parsed.Count > 0)
                {
                    VesselRules.Clear();
                    VesselRules.AddRange(parsed);
                }
            }
            catch (Exception ex)
            {
                DynamicRcsPlugin.Log?.LogWarning($"[DynamicRCS] Failed reading '{path}': {ex.Message} — keeping built-in vessel defaults.");
            }
        }

        private static void SeedDefaultMissileRules()
        {
            void Add(string pat, MissilePropulsionClass prop, float boost, float sust, float maxBoost)
            {
                MissileRules.Add(new MissileProfileRule
                {
                    Pattern = pat,
                    Mode = MatchMode.Contains,
                    PropulsionClass = prop,
                    BoostPlumeMult = boost,
                    SustainerPlumeMult = sust,
                    MaxBoostSeconds = maxBoost,
                    Notes = "Built-in"
                });
            }

            // Stealth turbojet cruise missiles
            foreach (string p in new[] { "agm-158", "lrasm", "jassm", "jsm", "rgm-184", "nsm", "scalp", "storm_shadow", "kepd", "yj-18c" })
                Add(p, MissilePropulsionClass.StealthTurbojetCruise, 1.8f, 1.0f, 5.0f);

            // Conventional turbojet cruise missiles
            foreach (string p in new[] { "rgm-84", "agm-84", "ugm-84", "rgm-109", "ugm-109", "bgm-109", "agm-86", "3m14", "cj-10", "yj-83", "yj-62", "kh-35", "3m24", "otomat", "mm-38", "am-39", "sm-39", "mm-40", "exocet", "penguin", "agm-119", "asm-1", "asm-2", "type_12", "ssm-700", "ssm-750" })
                Add(p, MissilePropulsionClass.TurbojetCruise, 2.2f, 1.0f, 6.0f);

            // Dual-pulse & ramjet missiles
            foreach (string p in new[] { "meteor", "pl-15", "pl-17", "r-77m", "r-77-pd", "aim-260", "yj-12", "yj-18", "3m54", "3m55", "ss-n-26", "ss-n-22", "p-270", "kh-31", "asmp", "brahmos", "ss-n-19", "ss-n-12" })
                Add(p, MissilePropulsionClass.DualPulseOrRamjet, 3.0f, 1.8f, 0f);

            // Ballistic / hypersonic
            foreach (string p in new[] { "yj-17", "yj-20", "yj-21", "3m22", "zirkon", "cm-401", "cm401", "df-21", "df-26", "kinzhal" })
                Add(p, MissilePropulsionClass.BallisticOrHypersonic, 3.5f, 2.2f, 0f);

            // Unpowered glide munitions
            foreach (string p in new[] { "gbu-39", "gbu-53", "agm-154", "jsow", "gbu-" })
                Add(p, MissilePropulsionClass.GlideUnpowered, 1.0f, 1.0f, 0f);
        }

        private static void SeedDefaultVesselRules()
        {
            void Add(string pat, VesselStealthTier tier, float bowRatio, float sternMult, float beamFlash, float maxDmg)
            {
                VesselRules.Add(new VesselProfileRule
                {
                    Pattern = pat,
                    Mode = MatchMode.Contains,
                    StealthTier = tier,
                    BowToBeamRatio = bowRatio,
                    SternToBowMult = sternMult,
                    BeamFlashBoost = beamFlash,
                    MaxDamageRcsMult = maxDmg,
                    Notes = "Built-in"
                });
            }

            // Stealth warships
            Add("zumwalt", VesselStealthTier.Stealth, 0.10f, 1.25f, 0.28f, 5.0f);
            Add("ddg_1000", VesselStealthTier.Stealth, 0.10f, 1.25f, 0.28f, 5.0f);
            Add("ddg-1000", VesselStealthTier.Stealth, 0.10f, 1.25f, 0.28f, 5.0f);
            Add("visby", VesselStealthTier.Stealth, 0.10f, 1.25f, 0.28f, 4.8f);
            Add("mogami", VesselStealthTier.Stealth, 0.13f, 1.25f, 0.25f, 4.2f);
            Add("aquitaine", VesselStealthTier.Stealth, 0.14f, 1.25f, 0.25f, 4.0f);
            Add("fremm", VesselStealthTier.Stealth, 0.14f, 1.25f, 0.25f, 4.0f);
            Add("fdi", VesselStealthTier.Stealth, 0.13f, 1.25f, 0.25f, 4.2f);
            Add("ronarc", VesselStealthTier.Stealth, 0.13f, 1.25f, 0.25f, 4.2f);
            Add("lafayette", VesselStealthTier.Stealth, 0.15f, 1.25f, 0.22f, 3.8f);
            Add("formidable", VesselStealthTier.Stealth, 0.14f, 1.25f, 0.24f, 4.0f);
            Add("skjold", VesselStealthTier.Stealth, 0.11f, 1.25f, 0.25f, 4.5f);
            Add("type_022", VesselStealthTier.Stealth, 0.12f, 1.25f, 0.25f, 4.2f);
            Add("houbei", VesselStealthTier.Stealth, 0.12f, 1.25f, 0.25f, 4.2f);

            // Reduced-LO warships
            foreach (string p in new[] { "type_055", "type_054", "type_052d", "type_052c", "22350", "gorshkov", "20380", "20385", "20386", "type_45", "daring", "type_26", "horizon", "orizzonte", "ppa", "f125", "f124", "sachsen", "de_zeven", "iver_huitfeldt", "burke", "hobart", "maya", "atago", "sejong", "constellation", "ddx", "holland", "anzac", "kdx", "hdf-3600", "ocean-4300" })
                Add(p, VesselStealthTier.ReducedLO, 0.16f, 1.25f, 0.20f, 2.6f);

            // Conventional warships
            foreach (string p in new[] { "ticonderoga", "bunker_hill", "spruance", "kidd", "adams", "perry", "knox", "iowa", "kirov", "nakhimov", "slava", "sovremenny", "udaloy", "kiev", "kuznetsov", "nimitz", "enterprise", "forrestal", "kitty_hawk", "tarawa", "type_001", "type_003", "charles-de-gaulle" })
                Add(p, VesselStealthTier.Conventional, 0.22f, 1.20f, 0.15f, 1.35f);
        }
    }
}

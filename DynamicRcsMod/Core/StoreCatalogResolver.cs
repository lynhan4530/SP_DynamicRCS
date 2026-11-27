using System;
using System.Collections.Generic;
using System.IO;
using SeaPower;
using UnityEngine;

namespace DynamicRcsMod.Core
{
    internal struct StoreRcsEntry
    {
        public string IniName;
        public string Category;
        public float NoseRcs;
        public float BroadsideRcs;
        public float PylonCavityFloor;
        public bool IsStealthPod;
        public bool IsPermanentContainer;
    }

    /// <summary>
    /// Resolves and caches realistic external store/pod/rack RCS signatures while defeating
    /// Sea Power's <c>100.0 m²</c> ("Medium") missing-RCS fallback and <c>[Measured]</c> area quirk.
    /// </summary>
    internal static class StoreCatalogResolver
    {
        private static readonly Dictionary<string, StoreRcsEntry> Cache = new Dictionary<string, StoreRcsEntry>(StringComparer.OrdinalIgnoreCase);

        public static StoreRcsEntry ResolveWeapon(AmmunitionParameters ap)
        {
            if (ap == null)
            {
                return new StoreRcsEntry
                {
                    IniName = "unknown",
                    Category = "Unknown Store",
                    NoseRcs = 0.14f,
                    BroadsideRcs = 0.45f,
                    PylonCavityFloor = 0.16f,
                    IsStealthPod = false,
                    IsPermanentContainer = false
                };
            }

            string name = ap._ammunitionFileName ?? ap._displayedName ?? "unknown";
            if (Cache.TryGetValue(name, out StoreRcsEntry cached))
                return cached;

            StoreRcsEntry entry;
            if (RcsTables.TryResolveStoreProfile(name, out StoreProfileRule rule))
            {
                entry = new StoreRcsEntry
                {
                    IniName = name,
                    Category = rule.Category,
                    NoseRcs = rule.NoseRcs,
                    BroadsideRcs = rule.BroadsideRcs,
                    PylonCavityFloor = rule.PylonCavityFloor,
                    IsStealthPod = rule.IsStealthPod,
                    IsPermanentContainer = false
                };
            }
            else
            {
                IniHandler ini = null;
                try
                {
                    if (!string.IsNullOrEmpty(ap._ammunitionFileName))
                        ini = Utils.openIniFile("/ammunition", "/" + ap._ammunitionFileName + ".ini");
                }
                catch
                {
                    ini = null;
                }

                entry = BuildFromIniAndParams(name, ini, ap, isContainer: false);
            }

            Cache[name] = entry;
            return entry;
        }

        public static StoreRcsEntry ResolveContainer(IniHandler weaponIni, string fallbackName = null)
        {
            string rawName = fallbackName;
            if (string.IsNullOrEmpty(rawName) && weaponIni != null)
            {
                try
                {
                    rawName = Path.GetFileNameWithoutExtension(weaponIni.getFileName());
                }
                catch
                {
                    rawName = null;
                }
            }

            string name = string.IsNullOrEmpty(rawName) ? "container" : rawName;
            string cacheKey = "container:" + name;
            if (Cache.TryGetValue(cacheKey, out StoreRcsEntry cached))
                return cached;

            StoreRcsEntry entry;
            if (RcsTables.TryResolveStoreProfile(name, out StoreProfileRule rule))
            {
                entry = new StoreRcsEntry
                {
                    IniName = name,
                    Category = rule.Category,
                    NoseRcs = rule.NoseRcs,
                    BroadsideRcs = rule.BroadsideRcs,
                    PylonCavityFloor = rule.PylonCavityFloor,
                    IsStealthPod = rule.IsStealthPod,
                    IsPermanentContainer = true
                };
            }
            else
            {
                entry = BuildFromIniAndParams(name, weaponIni, ap: null, isContainer: true);
            }

            Cache[cacheKey] = entry;
            return entry;
        }

        private static StoreRcsEntry BuildFromIniAndParams(string name, IniHandler ini, AmmunitionParameters ap, bool isContainer)
        {
            bool isFuelTank = ap != null && ap._subType == Ammunition.Type.Fueltank;
            string lower = name.ToLowerInvariant();
            bool nameLooksStealthPod = lower.Contains("f-35") && (lower.Contains("pod") || lower.Contains("gun"));

            bool hasExplicitRcs = false;
            float explicitMaxRcs = 0f;
            float frontalArea = ap != null ? ap._frontalAreaM2 : 0f;
            float sideArea = ap != null ? ap._sideAreaM2 : 0f;

            if (ini != null)
            {
                hasExplicitRcs = ini.doesKeyExist("SensorData", "RCS");
                if (hasExplicitRcs)
                {
                    string raw = ini.readValue("SensorData", "RCS", "0");
                    if (!float.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out explicitMaxRcs))
                    {
                        explicitMaxRcs = Globals.RcsValues != null ? Globals.RcsValues.getRCSValue(raw.ToLowerInvariant()) : 0.35f;
                    }
                }

                if (frontalArea <= 0f)
                    frontalArea = ini.readValue("General", "FrontalArea", 0f, performLogging: false);
                if (frontalArea <= 0f)
                    frontalArea = ini.readValue("Measured", "FrontalArea", 0f, performLogging: false);

                if (sideArea <= 0f)
                    sideArea = ini.readValue("General", "SideArea", 0f, performLogging: false);
                if (sideArea <= 0f)
                    sideArea = ini.readValue("Measured", "SideArea", 0f, performLogging: false);
            }

            // Defeat the 100.0f "Medium" fallback whenever SensorData.RCS was omitted or bogus on a store.
            if (!hasExplicitRcs && ap != null && ap._maxRCS > 0f && Math.Abs(ap._maxRCS - 100f) > 0.01f && ap._maxRCS < 15f)
            {
                hasExplicitRcs = true;
                explicitMaxRcs = ap._maxRCS;
            }

            float noseRcs;
            float broadsideRcs;
            float cavityFloor;
            string category;

            if (isFuelTank)
            {
                category = "Drop Tank (Area)";
                float areaScale = sideArea > 0f ? Mathf.Clamp(sideArea * 0.32f, 0.55f, 1.8f) : 1.15f;
                broadsideRcs = hasExplicitRcs ? Mathf.Clamp(explicitMaxRcs, 0.40f, 2.5f) : areaScale;
                noseRcs = Mathf.Clamp(broadsideRcs * 0.28f, 0.20f, 0.65f);
                cavityFloor = 0.20f;
            }
            else if (isContainer)
            {
                category = nameLooksStealthPod ? "Stealth Pod" : "External Pod/Rack";
                if (nameLooksStealthPod)
                {
                    noseRcs = 0.015f;
                    broadsideRcs = 0.06f;
                    cavityFloor = 0.01f;
                }
                else
                {
                    float areaBroad = sideArea > 0f ? Mathf.Clamp(sideArea * 0.45f, 0.25f, 1.50f) : 0.55f;
                    broadsideRcs = hasExplicitRcs ? Mathf.Clamp(explicitMaxRcs, 0.20f, 1.80f) : areaBroad;
                    float ratio = (frontalArea > 0f && sideArea > 0f) ? Mathf.Clamp(frontalArea / sideArea, 0.18f, 0.50f) : 0.32f;
                    noseRcs = Mathf.Clamp(broadsideRcs * ratio, 0.14f, 0.55f);
                    cavityFloor = 0.16f;
                }
            }
            else
            {
                category = ap != null ? $"External {ap._type}" : "External Store";
                float rawBroad = hasExplicitRcs
                    ? Mathf.Clamp(explicitMaxRcs, 0.05f, 2.0f)
                    : (sideArea > 0f ? Mathf.Clamp(sideArea * 0.35f, 0.18f, 1.20f) : 0.45f);
                float rawNose = hasExplicitRcs && explicitMaxRcs < 0.05f
                    ? 0.12f // LO missile skin still incurs non-LO pylon/sway-brace cavity on external station
                    : Mathf.Clamp(rawBroad * 0.30f, 0.08f, 0.40f);

                // External non-LO pylon + dihedral corner-reflector floor
                noseRcs = Mathf.Max(rawNose, 0.12f);
                broadsideRcs = Mathf.Max(rawBroad, 0.32f);
                cavityFloor = 0.14f;
            }

            return new StoreRcsEntry
            {
                IniName = name,
                Category = category,
                NoseRcs = noseRcs,
                BroadsideRcs = broadsideRcs,
                PylonCavityFloor = cavityFloor,
                IsStealthPod = nameLooksStealthPod,
                IsPermanentContainer = isContainer
            };
        }
    }
}

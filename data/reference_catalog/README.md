# Reference Entity Catalog (`data/reference_catalog/`)

The four CSV files in this directory were copied verbatim from `G:\Project\CEC_mod\data\cec_tables\` as an **entity discovery and cross-reference catalog** spanning Vanilla *Sea Power* and major installed Steam Workshop packs (*Pacific 2027*, *PLAN Pack*, *PLAAF Aircraft Pack*, *Euromod*, *ROCAF/ROCN*, *F-22*, *F-35*, *J-20A*, *SU-57*, etc.).

## File Inventory

| File | Rows (excl. header) | Key Columns Useful for `SP_DynamicRCS` |
|---|---|---|
| [03_Ships.csv](file:///G:/Project/SP_DynamicRCS/data/reference_catalog/03_Ships.csv) | 401 vessels & SAM/radar sites | `EntityId`, `DisplayName`, `Category`, `Role`, `Nations`, `LinkedSensors`, `SourceModName`, `SourceWorkshopId`, `InVanillaBaseGame` |
| [04_Aircraft.csv](file:///G:/Project/SP_DynamicRCS/data/reference_catalog/04_Aircraft.csv) | 170 fixed-wing & rotary aircraft | `EntityId`, `DisplayName`, `Category`, `Role`, `Nations`, `LinkedSensors`, `LinkedWeapons`, `OtherWeaponsOrNotes`, `SourceModName`, `SourceWorkshopId`, `InVanillaBaseGame` |
| [05_Radars.csv](file:///G:/Project/SP_DynamicRCS/data/reference_catalog/05_Radars.csv) | 392 radar systems | `EntityId`, `DisplayName`, `SecondaryName` (includes frequency band text), `Category`, `Role`, `SourceModName`, `SourceWorkshopId` |
| [06_Missiles.csv](file:///G:/Project/SP_DynamicRCS/data/reference_catalog/06_Missiles.csv) | 248 missiles/munitions | `EntityId`, `DisplayName`, `Category`, `Role`, `GuidanceFamily`, `LinkedWeapons`, `SourceModName`, `SourceWorkshopId` |

## Important Notes

1. **CEC-Specific Columns Are Legacy Metadata Only**: Columns such as `ArchitectureGroup`, `CecTier`, `NetworkScope`, `CecNetworks`, `DataLinkType`, and `CecRoleOrCapability` belong to `CecMod`'s datalink qualification engine and have **no direct effect on RCS**. (Note also: `00_Glossary.csv`, `01_Core_CEC_matrix.csv`, and `02_Datalink_Compatibility_Matrix.csv` were intentionally omitted.)
2. **Do Not Edit These Files Directly as Runtime Tables**: When `SP_DynamicRCS` builds its own verified RCS tables (e.g., clean airframe baselines for 4th-gen fighters, internal bay classifications, pylon/pod mappings, or ship/missile RCS overrides), create dedicated CSVs under `data/rcs_tables/` and keep `data/reference_catalog/` as read-only reference inventory.
3. **Workshop `SourceWorkshopId` Formatting**: Some CSV rows exported from Excel/pandas store large workshop IDs in scientific notation (e.g., `3.73727e+09`). Always resolve exact Workshop folder IDs under `<Steam>\steamapps\workshop\content\1286220\` using `EntityId` INI filenames rather than rounded float strings.

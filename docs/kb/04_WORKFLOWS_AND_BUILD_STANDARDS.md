# 04 — Developer Workflows, Build Standards & Zero-GC Rules

## 1. Project & Build Setup

Use the reference `.csproj` and staging scripts in [docs/reference_templates/](file:///G:/Project/SP_DynamicRCS/docs/reference_templates) when initializing C# mod source:
- **Target Framework**: `netstandard2.1` (`<LangVersion>latest</LangVersion>`, `<AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>`).
- **Default Game Paths**:
  - `GameDir`: `G:\Program Files (x86)\Steam\steamapps\common\Sea Power`
  - `ManagedDir`: `$(GameDir)\Sea Power_Data\Managed` (`Seapower-Scripts.dll`, `UnityEngine*.dll`, `UniRx.dll`)
  - `BepInExCore`: `$(GameDir)\BepInEx\core` (`BepInEx.dll`, `0Harmony.dll`)
  - `AnchorChainDll`: `$(GameDir)\..\..\workshop\content\1286220\3380210757\AnchorChain.dll`
  - Mark all game/BepInEx/AnchorChain `<Reference>` entries `<Private>false</Private>`.
- **Build Command**:
  ```powershell
  dotnet build G:\Project\SP_DynamicRCS\DynamicRcsMod\DynamicRcsMod.csproj -c Release
  ```
- **Workshop & StreamingAssets Staging** (see [stage_workshop.ps1.ref](file:///G:/Project/SP_DynamicRCS/docs/reference_templates/stage_workshop.ps1.ref) and [_info.ini.ref](file:///G:/Project/SP_DynamicRCS/docs/reference_templates/_info.ini.ref)):
  - Package compiled `.dll`, `.pdb`, `_info.ini`, and `preview.jpg` (must be `< 1,000,000` bytes for Steam Workshop) into `dist\<ModName>\` and `<GameDir>\Sea Power_Data\StreamingAssets\<ModName>\`.

## 2. Inspecting & Decompiling Live `Seapower-Scripts.dll`

Never guess game assembly internals. Build/run `scratch/Decompiler/Decompiler.csproj` (keep `scratch/Decompiler/bin/` and `obj/` gitignored):
```powershell
# Search types matching pattern
dotnet run --project G:\Project\SP_DynamicRCS\scratch\Decompiler\Decompiler.csproj -- list "G:\Program Files (x86)\Steam\steamapps\common\Sea Power\Sea Power_Data\Managed\Seapower-Scripts.dll" "Sensor"

# Search string usage across all methods in assembly
dotnet run --project G:\Project\SP_DynamicRCS\scratch\Decompiler\Decompiler.csproj -- search "G:\Program Files (x86)\Steam\steamapps\common\Sea Power\Sea Power_Data\Managed\Seapower-Scripts.dll" "calculateTargetReflectionValue"

# Decompile a single class cleanly
dotnet run --project G:\Project\SP_DynamicRCS\scratch\Decompiler\Decompiler.csproj -- decompile "G:\Program Files (x86)\Steam\steamapps\common\Sea Power\Sea Power_Data\Managed\Seapower-Scripts.dll" "SeaPower.SensorData" "G:\Project\SP_DynamicRCS\scratch\live_SensorData.cs"
```

## 3. Zero-GC & Main-Thread Performance Standards

`SearchRadar.createRadarEchoes`, `RadarCalculator.createRadarEcho`, and `SensorUtils.calculateTargetReflectionValue` run synchronously on Unity's **main thread**. Follow these strict invariants in all hot-path code:

1. **Zero Heap Allocations in Hot Paths**:
   - No `new` reference objects, no temporary `List<>` / `Dictionary<>` / `float[]`, no string interpolation or `ToLowerInvariant()` calls inside `calculateTargetReflectionValue` or `GetFCRDetectionRange`.
   - Reuse `scratch ?? Globals._sensorEchoes.getFreeInstance()` identically to vanilla.
2. **No LINQ or Enumerator Boxing**:
   - Never use `.Where()`, `.Sum()`, `.Any()`, `.Select()`, or interface `IEnumerable` iteration inside radar echo loops.
   - Pre-compute store counts, pylon floors, and container penalties during event hooks (`Aircraft.init`, `LoadWeaponContainer`, `WeaponSystemHardpoint.launch`, `WeaponSystem.LoadAmmoCountFromFile`).
3. **No Physics Raycasts in RCS Patches**:
   - Wing/store/aspect occlusion must use analytical `Vector3.Dot` math against `targetTransform.forward`, `targetTransform.up`, and `targetTransform.right`, never `Physics.Raycast`.
4. **`O(1)` State Lookups & Lifecycle Cleanup**:
   - Key per-unit state dictionaries by `int UniqueID` (or `ConditionalWeakTable<ObjectBase, ...>`).
   - Remove destroyed/despawned objects on `ObjectBase.OnDestroy` and `ObjectBase.destroyObject` so dictionaries never leak across long missions or campaigns.
5. **Preserve Existing Hot-Path Side Effects**:
   - When hooking `SensorUtils.calculateTargetReflectionValue`, use `[ThreadStatic]` radar-context gating so Visual/IR callers are untouched, preserve Submarine periscope/mast sea-state reflection (`live_SensorUtils.cs:151-164`), and keep `_signalValue` synchronized (`_signalValue = _rcs`).

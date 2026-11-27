param(
    [string]$GameDir = "G:\Program Files (x86)\Steam\steamapps\common\Sea Power",
    [string]$ModFolderName = "SP_DynamicRCS"
)

$ErrorActionPreference = "Stop"
$RepoRoot = $PSScriptRoot
$Csproj = Join-Path $RepoRoot "DynamicRcsMod\DynamicRcsMod.csproj"
$BuildOut = Join-Path $RepoRoot "DynamicRcsMod\bin\Release"
$WorkshopAssets = Join-Path $RepoRoot "workshop"
$RcsTablesSrc = Join-Path $RepoRoot "data\rcs_tables"
$DistDir = Join-Path $RepoRoot "dist\$ModFolderName"
$StreamingAssetsTarget = Join-Path $GameDir "Sea Power_Data\StreamingAssets\$ModFolderName"

Write-Host "[1/3] Building DynamicRcsMod (Release)..." -ForegroundColor Cyan
dotnet build $Csproj -c Release "-p:GameDir=$GameDir"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE"
}

Write-Host "[2/3] Populating dist\$ModFolderName..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
Get-ChildItem -Path $DistDir -Force | Remove-Item -Recurse -Force

Copy-Item (Join-Path $BuildOut "DynamicRcsMod.dll") -Destination $DistDir
if (Test-Path (Join-Path $BuildOut "DynamicRcsMod.pdb")) {
    Copy-Item (Join-Path $BuildOut "DynamicRcsMod.pdb") -Destination $DistDir
}
Copy-Item (Join-Path $WorkshopAssets "_info.ini") -Destination $DistDir

if (Test-Path $RcsTablesSrc) {
    $RcsTablesDest = Join-Path $DistDir "rcs_tables"
    New-Item -ItemType Directory -Force -Path $RcsTablesDest | Out-Null
    Copy-Item (Join-Path $RcsTablesSrc "*.csv") -Destination $RcsTablesDest -Force
}

$PreviewSrc = Join-Path $WorkshopAssets "preview.jpg"
if (Test-Path $PreviewSrc) {
    Copy-Item $PreviewSrc -Destination $DistDir
    $previewItem = Get-Item (Join-Path $DistDir "preview.jpg")
    if ($previewItem.Length -gt 1000000) {
        throw "preview.jpg ($($previewItem.Length) bytes) exceeds Sea Power's 1,000,000-byte Workshop preview limit!"
    }
} else {
    Write-Warning "workshop\preview.jpg not found — skipping preview image (required only before Steam Workshop upload)."
}

Write-Host "[3/3] Staging to Sea Power StreamingAssets ($StreamingAssetsTarget)..." -ForegroundColor Cyan
if (Test-Path (Join-Path $GameDir "Sea Power_Data\StreamingAssets")) {
    New-Item -ItemType Directory -Force -Path $StreamingAssetsTarget | Out-Null
    Get-ChildItem -Path $StreamingAssetsTarget -Force | Remove-Item -Recurse -Force
    Copy-Item -Path (Join-Path $DistDir "*") -Destination $StreamingAssetsTarget -Recurse -Force
    Write-Host "Staged successfully to: $StreamingAssetsTarget" -ForegroundColor Green
} else {
    Write-Warning "StreamingAssets path not found at '$GameDir'. Only dist\$ModFolderName was updated."
}

Write-Host "`nStaged files:" -ForegroundColor Green
Get-ChildItem $DistDir -Recurse | Select-Object FullName, Length, LastWriteTime | Format-Table -AutoSize

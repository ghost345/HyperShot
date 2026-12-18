# Builds the MSIX package for the Microsoft Store from a finished build (HyperShot.exe, onnxruntime.dll,
# vcrt\, models\ in the repository root). Used by .github/workflows/installer.yml; can be run locally with the
# Windows SDK installed:
#   powershell -ExecutionPolicy Bypass -File tools\make-msix.ps1 -Version 1.0.0
# The package is not signed: the Store signs it on upload. For a local test install, sign it with a
# certificate whose subject equals -Publisher (the workflow's smoke test shows how).
param(
    [Parameter(Mandatory = $true)][string]$Version,
    # Package/Identity/Name and Publisher from Partner Center → Product management → Product identity
    [string]$IdentityName = 'HyperShot',
    [string]$Publisher = 'CN=HyperShot Dev',
    [string]$PublisherDisplayName = 'HyperShot',
    [string]$OutDir = 'dist'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

# MSIX versions have four parts and the Store needs the last one to be 0
$parts = @($Version.Split('.') | ForEach-Object { [int]$_ })
while ($parts.Count -lt 4) { $parts += 0 }
if ($parts.Count -gt 4) { throw "Version has more than four parts: $Version" }
$parts[3] = 0
$msixVersion = ($parts -join '.')

# Windows SDK tools
$kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
$bin = Get-ChildItem -Directory $kits | Where-Object { Test-Path (Join-Path $_.FullName 'x64\makeappx.exe') } |
    Sort-Object { [version]$_.Name } | Select-Object -Last 1
if (-not $bin) { throw "makeappx.exe not found under $kits (install the Windows SDK)" }
$makeappx = Join-Path $bin.FullName 'x64\makeappx.exe'
$makepri = Join-Path $bin.FullName 'x64\makepri.exe'
Write-Host "Windows SDK $($bin.Name), package version $msixVersion"

# Package layout
$stage = Join-Path $root 'obj\msix'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
foreach ($f in 'HyperShot.exe', 'onnxruntime.dll') {
    if (-not (Test-Path $f)) { throw "Missing ${f}: run build.bat first" }
    Copy-Item $f $stage
}
if (Test-Path 'vcrt') { Copy-Item 'vcrt\*.dll' $stage } else { Write-Warning 'vcrt\ not found: onnxruntime.dll will need the Visual C++ runtime on the PC' }
Copy-Item -Recurse 'models' (Join-Path $stage 'models')
Copy-Item -Recurse 'installer\msix\Assets' (Join-Path $stage 'Assets')

$manifest = Get-Content -Raw -Encoding UTF8 'installer\msix\AppxManifest.xml'
$esc = { param($s) [System.Security.SecurityElement]::Escape($s) }
$manifest = $manifest.Replace('$IdentityName$', (& $esc $IdentityName)).Replace('$Publisher$', (& $esc $Publisher)).
    Replace('$PublisherDisplayName$', (& $esc $PublisherDisplayName)).Replace('$Version$', $msixVersion)
[IO.File]::WriteAllText((Join-Path $stage 'AppxManifest.xml'), $manifest, (New-Object Text.UTF8Encoding($false)))

# resources.pri: lets Windows pick the tile and taskbar icons for the screen scale (scale-200, targetsize-48…)
$pri = Join-Path $root 'obj\priconfig.xml'
& $makepri createconfig /cf $pri /dq en-US /pv 10.0.0 /o
if ($LASTEXITCODE) { throw "makepri createconfig failed ($LASTEXITCODE)" }
& $makepri new /pr $stage /cf $pri /mn (Join-Path $stage 'AppxManifest.xml') /of (Join-Path $stage 'resources.pri') /o
if ($LASTEXITCODE) { throw "makepri new failed ($LASTEXITCODE)" }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$out = Join-Path (Resolve-Path $OutDir) "HyperShot-$Version.msix"
& $makeappx pack /d $stage /p $out /o
if ($LASTEXITCODE) { throw "makeappx pack failed ($LASTEXITCODE)" }
Write-Host "Built $out"

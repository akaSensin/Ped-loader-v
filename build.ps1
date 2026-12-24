# Builds PedLoader (ASI + CLI installer + GUI manager) and stages dist\PedLoader.
# Requirements: .NET SDK, Visual Studio with the C++ x64 toolset, ScriptHook V SDK in "Scripthook v sdk".
#
# If PowerShell blocks scripts on your machine, run the same commands manually (see README.md).

param(
    [switch]$SkipInstaller,
    [switch]$SkipManager,
    [switch]$SkipAsi
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root 'dist\PedLoader'

# Ensure dist is a real directory (a stray copy can leave a file with this name).
if (Test-Path $dist -PathType Leaf) { Remove-Item $dist -Force }
New-Item -ItemType Directory -Force -Path $dist | Out-Null

function Copy-ToDist([string]$source, [string]$name = $null) {
    if (-not (Test-Path $source -PathType Leaf)) { Write-Host "  (skipped, not found: $source)"; return }
    if (-not $name) { $name = Split-Path -Leaf $source }
    Copy-Item $source (Join-Path $dist $name) -Force
}

if (-not $SkipInstaller) {
    Write-Host 'Building PedLoader.Install (C#)...'
    dotnet build (Join-Path $root 'src\PedLoader.Installer\PedLoader.Installer.csproj') -c Release -v minimal
    if (-not $?) { throw 'Installer build failed.' }

    $installerOut = Join-Path $root 'src\PedLoader.Installer\bin\Release\net48'
    Copy-ToDist (Join-Path $installerOut 'PedLoader.Install.exe')
}

if (-not $SkipManager) {
    Write-Host 'Building PedLoader.Manager (C# GUI)...'
    dotnet build (Join-Path $root 'src\PedLoader.Manager\PedLoader.Manager.csproj') -c Release -v minimal
    if (-not $?) { throw 'Manager build failed.' }

    $managerOut = Join-Path $root 'src\PedLoader.Manager\bin\Release\net48'
    Copy-ToDist (Join-Path $managerOut 'PedLoader.Manager.exe')
}

if (-not $SkipAsi) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path $vswhere)) { throw 'vswhere.exe was not found. Install Visual Studio with the C++ x64 toolset.' }

    $msbuild = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    if (-not $msbuild) { throw 'MSBuild with the C++ toolset was not found.' }

    Write-Host 'Building PedLoader.asi (C++)...'
    & $msbuild (Join-Path $root 'src\PedLoader.Asi\PedLoader.Asi.vcxproj') /p:Configuration=Release /p:Platform=x64 /v:minimal /nologo
    if (-not $?) { throw 'ASI build failed.' }
}

Write-Host ''
Write-Host "Done. Copy PedLoader.asi to the game root, and the rest to <game>\PedLoader\."
Get-ChildItem $dist | Select-Object Name, Length | Format-Table -AutoSize

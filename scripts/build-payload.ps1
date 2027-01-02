# WinkyIME - assemble a distributable install payload
# Usage: powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\build-payload.ps1
#
# The payload is the "install source" WinkyIME.exe copies from. It mirrors the
# installed layout so a fresh install, a repair, or a reinstall all share one
# code path:
#   dist\payload\program\   binaries, data\, language helpers, client shell
#   dist\payload\config\    default Rime custom configs (repo config\*.yaml)
#   dist\payload\icons\     WinkyIME status icons (repo icons\*.ico)
#   dist\payload\fonts\     Mochi Mono font files, when present
param(
    [string]$Source = 'C:\Program Files\WinkyIME',
    [string]$Out = '',
    [string]$ShellBuild = ''
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if (-not $Out) { $Out = Join-Path $repo 'dist\payload' }
if (-not $ShellBuild) { $ShellBuild = Join-Path $repo 'shell\build' }

if (-not (Test-Path (Join-Path $Source 'WeaselServer.exe'))) {
    throw "Installed program directory not found: $Source"
}

$program = Join-Path $Out 'program'
$config = Join-Path $Out 'config'
$icons = Join-Path $Out 'icons'
$fonts = Join-Path $Out 'fonts'

if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
New-Item -ItemType Directory -Path $program, $config, $icons -Force | Out-Null

# 1. Program files: everything in the installed directory except transient bits
#    and the client shell (taken from the fresh build below).
$clientNames = @(
    'WinkyIME.exe', 'web',
    'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll'
)
Get-ChildItem -Path $Source -Force | ForEach-Object {
    if ($_.Name -in @('uninstall', 'logs')) { return }
    if ($_.Name -in $clientNames) { return }
    Copy-Item -Path $_.FullName -Destination $program -Recurse -Force
}

# 2. Client shell: tray host + setup wizard + settings center (exe, WebView2
#    runtime files, web\ bundle).
$shellExe = Join-Path $ShellBuild 'WinkyIME.exe'
if (-not (Test-Path $shellExe)) {
    throw "Client shell not built: $shellExe (run shell\build.ps1 first)"
}
Copy-Item $shellExe $program -Force
foreach ($name in @('Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll')) {
    $f = Join-Path $ShellBuild $name
    if (Test-Path $f) { Copy-Item $f $program -Force }
}
$shellWeb = Join-Path $ShellBuild 'web'
if (-not (Test-Path (Join-Path $shellWeb 'index.html'))) {
    throw "Client web bundle not found: $shellWeb (run shell\build.ps1 first)"
}
Copy-Item $shellWeb (Join-Path $program 'web') -Recurse -Force

# 3. Default configs and status icons come from the repo so they stay reviewable.
Copy-Item (Join-Path $repo 'config\*.yaml') $config -Force
Copy-Item (Join-Path $repo 'icons\*.ico') $icons -Force

# 3. Mochi Mono fonts are only shipped when they are already available locally.
$fontCandidates = @(
    (Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\Fonts'),
    (Join-Path $env:TEMP 'WinkyIME_install\fonts')
)
$fontFiles = @()
foreach ($dir in $fontCandidates) {
    if (-not (Test-Path $dir)) { continue }
    $fontFiles = @(Get-ChildItem -Path $dir -Filter 'Mochi*' -File -ErrorAction SilentlyContinue)
    if ($fontFiles.Count -gt 0) { break }
}
if ($fontFiles.Count -gt 0) {
    New-Item -ItemType Directory -Path $fonts -Force | Out-Null
    $fontFiles | Copy-Item -Destination $fonts -Force
    Write-Host "[payload] fonts: $($fontFiles.Count) files"
} else {
    Write-Warning 'Mochi Mono fonts not found; the payload will install without bundled fonts.'
}

$size = (Get-ChildItem $Out -Recurse -File | Measure-Object -Property Length -Sum).Sum
Write-Host ("[ok] {0} ({1:N1} MB)" -f $Out, ($size / 1MB))

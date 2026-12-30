# WinkyIME - one-click deploy to the installed Rime user directory
# Usage: powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\deploy.ps1
param(
    [string]$UserDir = 'D:\weasel',
    [string]$WeaselRoot = 'D:\weasel\weasel-0.18.0\weasel-0.18.0'
)

$ErrorActionPreference = 'Stop'
$Repo = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$Deployer = Join-Path $WeaselRoot 'WeaselDeployer.exe'
$Server = Join-Path $WeaselRoot 'WeaselServer.exe'

if (-not (Test-Path $Deployer)) { throw "WeaselDeployer not found: $Deployer" }
if (-not (Test-Path $UserDir)) { New-Item -ItemType Directory -Path $UserDir -Force | Out-Null }

# Stop server before replacing files
Get-Process WeaselServer, WeaselDeployer -ErrorAction SilentlyContinue |
    Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

# Sync config and status icons
Copy-Item (Join-Path $Repo 'config\*.yaml') $UserDir -Force
$IconDir = Join-Path $UserDir 'icons'
if (-not (Test-Path $IconDir)) { New-Item -ItemType Directory -Path $IconDir -Force | Out-Null }
Copy-Item (Join-Path $Repo 'icons\*.ico') $IconDir -Force

# Compile schema and restart server
& $Deployer /deploy
if ($LASTEXITCODE -ne 0) { throw "Rime deploy failed ($LASTEXITCODE)" }
Start-Process -FilePath $Server

Write-Output "WinkyIME deployed to $UserDir"

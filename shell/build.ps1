param(
    [switch]$SkipWeb,
    [switch]$NoDeps,
    [switch]$Run,
    [string]$AppArgs = ''
)

# Build WinkyIME.exe (WinForms + WebView2 shell) and stage it into shell\build.
# -SkipWeb : reuse the existing client\dist
# -Run     : launch the built exe afterwards (pass arguments via -AppArgs)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Split-Path -Parent $root
$lib = Join-Path $root 'lib'
$build = Join-Path $root 'build'

# 1. WebView2 SDK assemblies (NuGet Microsoft.Web.WebView2 1.0.4402.50)
if (-not $NoDeps) {
    $missing = @('Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll') |
        Where-Object { -not (Test-Path (Join-Path $lib $_)) }
    if ($missing.Count -gt 0) {
        Write-Host '[deps] fetching Microsoft.Web.WebView2 1.0.4402.50'
        $nuget = Join-Path $root '.nuget'
        New-Item -ItemType Directory -Force -Path $nuget | Out-Null
        $zip = Join-Path $nuget 'wv2.zip'
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg' -OutFile $zip -UseBasicParsing
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $ex = Join-Path $nuget 'extract'
        if (Test-Path $ex) { Remove-Item $ex -Recurse -Force }
        [System.IO.Compression.ZipFile]::ExtractToDirectory($zip, $ex)
        Copy-Item (Join-Path $ex 'lib\net462\Microsoft.Web.WebView2.Core.dll') $lib -Force
        Copy-Item (Join-Path $ex 'lib\net462\Microsoft.Web.WebView2.WinForms.dll') $lib -Force
        Copy-Item (Join-Path $ex 'runtimes\win-x64\native\WebView2Loader.dll') $lib -Force
    }
}

# 2. front-end bundle
if (-not $SkipWeb) {
    Push-Location (Join-Path $repo 'client')
    try {
        npm run build
        if ($LASTEXITCODE -ne 0) { throw 'client build failed' }
    } finally { Pop-Location }
}

# 3. compile the shell with the in-box .NET Framework 4.x compiler
New-Item -ItemType Directory -Force -Path $build | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    "/win32manifest:$root\src\app.manifest" `
    "/win32icon:$repo\icons\winky-tray.ico" `
    "/out:$build\WinkyIME.exe" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
    "/r:$lib\Microsoft.Web.WebView2.Core.dll" "/r:$lib\Microsoft.Web.WebView2.WinForms.dll" `
    "$root\src\Shell.cs" "$root\src\Host.cs" "$root\src\Tray.cs"
if ($LASTEXITCODE -ne 0) { throw 'csc failed' }

# 4. stage runtime files + web assets
Copy-Item "$lib\Microsoft.Web.WebView2.Core.dll" $build -Force
Copy-Item "$lib\Microsoft.Web.WebView2.WinForms.dll" $build -Force
Copy-Item "$lib\WebView2Loader.dll" $build -Force

$web = Join-Path $build 'web'
if (Test-Path $web) { Remove-Item $web -Recurse -Force }
if (Test-Path (Join-Path $repo 'client\dist')) {
    Copy-Item (Join-Path $repo 'client\dist') $web -Recurse -Force
} else {
    Write-Warning 'client\dist not found; the shell will fail to load the UI until it is built.'
}

Write-Host "[ok] $(Join-Path $build 'WinkyIME.exe')"
if ($Run) {
    if ($AppArgs) { Start-Process (Join-Path $build 'WinkyIME.exe') -ArgumentList $AppArgs }
    else { Start-Process (Join-Path $build 'WinkyIME.exe') }
}

[CmdletBinding()]
param(
    [switch]$Integration,
    [switch]$Capture
)

$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\app\build.ps1') | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$app = Join-Path $PSScriptRoot '..\app'
$output = Join-Path $PSScriptRoot '..\build'
$sources = (Get-ChildItem -LiteralPath $app -Filter '*.cs' -File).FullName
$testExe = Join-Path $output 'Checks.exe'
& $compiler /nologo /warnaserror /langversion:5 /target:exe /main:DesktopTimeTracker.Checks "/out:$testExe" "/win32manifest:$app\app.manifest" "/win32icon:$app\desktop-time-tracker.ico" /r:System.Drawing.dll /r:System.Windows.Forms.dll $sources (Join-Path $PSScriptRoot 'Checks.cs')
if ($LASTEXITCODE -ne 0) { throw 'Could not compile validation program.' }
Copy-Item -LiteralPath (Join-Path $app 'DesktopTimeTracker.exe.config') -Destination "$testExe.config" -Force

$checks = @()
if ($Integration) {
    foreach ($name in 'ProbeA', 'ProbeB') {
        & $compiler /nologo /warnaserror /langversion:5 /target:winexe "/out:$output\$name.exe" /r:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'Probe.cs')
        if ($LASTEXITCODE -ne 0) { throw "Could not compile $name." }
    }
    $checks += '--integration'
}
if ($Capture) { $checks += '--capture' }

& $testExe @checks
if ($LASTEXITCODE -ne 0) { throw "Validation failed with exit code $LASTEXITCODE." }

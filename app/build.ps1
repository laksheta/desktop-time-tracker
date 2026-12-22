[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    throw 'The Windows .NET Framework 4.8 compiler is required.'
}

$output = Join-Path $PSScriptRoot '..\build'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$sources = (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File).FullName
$executable = Join-Path $output 'DesktopTimeTracker.exe'
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$icon = Join-Path $PSScriptRoot 'desktop-time-tracker.ico'
& $compiler /nologo /warnaserror /optimize+ /langversion:5 /target:winexe "/out:$executable" "/win32manifest:$manifest" "/win32icon:$icon" /r:System.Drawing.dll /r:System.Windows.Forms.dll $sources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DesktopTimeTracker.exe.config') -Destination $output -Force
Write-Output $executable

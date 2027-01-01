[CmdletBinding()]
param([string]$Compiler = (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'))
$ErrorActionPreference = 'Stop'
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$executable = Join-Path $projectPath 'Builds\Windows\RingToneMeNow.exe'
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) { throw 'Build the Windows player first with Tools\Build-Windows.ps1.' }
if (-not (Test-Path -LiteralPath $Compiler -PathType Leaf)) { throw "Inno Setup 6 compiler not found at $Compiler. Pass -Compiler with ISCC.exe path, or use Install-Local.ps1." }
& $Compiler /Qp (Join-Path $PSScriptRoot 'RingToneMeNow.iss')
if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed with exit code $LASTEXITCODE." }
Write-Host ('Installer: ' + (Join-Path $projectPath 'Builds\Installer\RingToneMeNowSetup.exe'))

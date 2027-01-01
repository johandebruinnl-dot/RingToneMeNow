[CmdletBinding()]
param([switch]$BuildCopy, [string]$File)
$ErrorActionPreference = 'Stop'
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$installedExecutable = Join-Path $env:LOCALAPPDATA 'Programs\RingToneMeNow\RingToneMeNow.exe'
$buildExecutable = Join-Path $projectPath 'Builds\Windows\RingToneMeNow.exe'
$executable = if (-not $BuildCopy -and (Test-Path -LiteralPath $installedExecutable -PathType Leaf)) { $installedExecutable } else { $buildExecutable }
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) { throw 'No app executable found. Run Tools\Build-Windows.ps1, then Tools\Install-Local.ps1.' }
if ($File) {
    $importPath = [IO.Path]::GetFullPath($File)
    if (-not (Test-Path -LiteralPath $importPath -PathType Leaf)) { throw "Input file not found: $importPath" }
    Start-Process -FilePath $executable -WorkingDirectory ([IO.Path]::GetDirectoryName($executable)) -ArgumentList @('--import', ('"' + $importPath + '"'))
} else { Start-Process -FilePath $executable -WorkingDirectory ([IO.Path]::GetDirectoryName($executable)) }

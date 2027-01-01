[CmdletBinding()]
param(
    [string]$Executable,
    [string]$FixtureDirectory
)
$ErrorActionPreference = 'Stop'
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $Executable) { $Executable = Join-Path $projectPath 'Builds\Windows\RingToneMeNow.exe' }
if (-not $FixtureDirectory) { $FixtureDirectory = Join-Path $PSScriptRoot 'Fixtures\generated' }
$Executable = [IO.Path]::GetFullPath($Executable)
$FixtureDirectory = [IO.Path]::GetFullPath($FixtureDirectory)
if (-not (Test-Path -LiteralPath $Executable -PathType Leaf)) { throw "Player not found: $Executable. Build first." }
if (-not (Test-Path -LiteralPath $FixtureDirectory -PathType Container)) { throw 'Generate fixtures first with Tools\Generate-Fixtures.ps1.' }
$logDirectory = Join-Path $projectPath 'TestResults'
New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
$logPath = Join-Path $logDirectory 'player-smoke.log'
$reportPath = [IO.Path]::GetFullPath((Join-Path $FixtureDirectory '..\player-smoke.json'))
if (Test-Path -LiteralPath $reportPath -PathType Leaf) { Remove-Item -LiteralPath $reportPath }
# Graphics and audio stay enabled for the real media decoder and repeated-preview
# checks. This test helper is hidden; MP4 imports at approximately playback speed.
$playerArguments = @('-screen-width', '1280', '-screen-height', '840', '--rtmn-smoke', ('"' + $FixtureDirectory + '"'), '-logFile', ('"' + $logPath + '"'))
Write-Host 'Running the actual Unity player decoders, analysis, and WAV roundtrip checks. MP4 extraction runs in real time.'
$playerProcess = Start-Process -FilePath $Executable -WorkingDirectory ([IO.Path]::GetDirectoryName($Executable)) -ArgumentList $playerArguments -WindowStyle Hidden -PassThru -Wait
if (-not (Test-Path -LiteralPath $reportPath -PathType Leaf)) { throw "Player produced no test report (exit $($playerProcess.ExitCode)). See $logPath" }
$report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
$report.checks | Select-Object file,passed,duration,channels,candidates,detail | Format-Table -Wrap
Write-Host "Report: $reportPath"
Write-Host "Log: $logPath"
if ($playerProcess.ExitCode -ne 0 -or -not $report.passed) { throw "Player checks failed (exit $($playerProcess.ExitCode)). See the report and log above." }
Write-Host 'All actual player checks passed.'

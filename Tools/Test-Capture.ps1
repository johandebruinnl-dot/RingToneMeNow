[CmdletBinding()]
param(
    [string]$Executable,
    [string]$FixtureWavePath,
    [string]$ReportPath
)
$ErrorActionPreference = 'Stop'
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $Executable) { $Executable = Join-Path $projectPath 'Builds\Windows\RingToneMeNow.exe' }
if (-not $FixtureWavePath) { $FixtureWavePath = Join-Path $PSScriptRoot 'Fixtures\generated\known-loop-120bpm.wav' }
if (-not $ReportPath) { $ReportPath = Join-Path $projectPath 'TestResults\capture-smoke.json' }
$Executable = [IO.Path]::GetFullPath($Executable)
$FixtureWavePath = [IO.Path]::GetFullPath($FixtureWavePath)
$ReportPath = [IO.Path]::GetFullPath($ReportPath)
if (-not (Test-Path -LiteralPath $Executable -PathType Leaf)) { throw 'Build the Windows player first.' }
if (-not (Test-Path -LiteralPath $FixtureWavePath -PathType Leaf)) { throw 'Generate the WAV fixture first with Tools\Generate-Fixtures.ps1.' }
$testProject = Join-Path $projectPath 'Tests\CaptureTests\CaptureTests.csproj'
if (-not (Test-Path -LiteralPath $testProject -PathType Leaf)) { throw "External playback helper project not found: $testProject" }
dotnet build $testProject -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Building the external WinMM playback helper failed.' }
$helperExecutable = Join-Path $projectPath 'Tests\CaptureTests\bin\Release\net8.0-windows\CaptureTests.exe'
if (-not (Test-Path -LiteralPath $helperExecutable -PathType Leaf)) { throw "External playback helper executable not found: $helperExecutable" }
$logDirectory = Join-Path $projectPath 'TestResults'
New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($ReportPath)) -Force | Out-Null
$logPath = Join-Path $logDirectory 'capture-smoke.log'
if (Test-Path -LiteralPath $ReportPath -PathType Leaf) { Remove-Item -LiteralPath $ReportPath }
# The Unity recorder receives system output only. The separate helper owns fixture
# playback; passing its path does not substitute file samples for captured audio.
$playerArguments = @('--rtmn-capture-smoke', ('"' + $helperExecutable + '"'), ('"' + $FixtureWavePath + '"'), ('"' + $ReportPath + '"'), '-screen-width', '1280', '-screen-height', '840', '-logFile', ('"' + $logPath + '"'))
Write-Host 'Playing generated music through the default Windows output and recording its actual WASAPI loopback. Graphics and audio remain enabled.'
$playerProcess = Start-Process -FilePath $Executable -WorkingDirectory ([IO.Path]::GetDirectoryName($Executable)) -ArgumentList $playerArguments -WindowStyle Hidden -PassThru -Wait
if (-not (Test-Path -LiteralPath $ReportPath -PathType Leaf)) { throw "Capture player produced no report (exit $($playerProcess.ExitCode)). See $logPath" }
$report = Get-Content -LiteralPath $ReportPath -Raw | ConvertFrom-Json
$report | ConvertTo-Json -Depth 6
Write-Host "Report: $ReportPath"
Write-Host "Log: $logPath"
if ($playerProcess.ExitCode -ne 0 -or -not $report.passed) { throw "Actual playback capture checks failed (exit $($playerProcess.ExitCode)). See report and log above." }
Write-Host 'Actual system playback capture checks passed.'

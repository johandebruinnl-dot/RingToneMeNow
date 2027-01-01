[CmdletBinding()]
param(
    [string]$PythonPath = 'python',
    [string]$ResultsDirectory
)
$ErrorActionPreference = 'Stop'
$taskProject = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskPlayer = Join-Path $taskProject 'Builds\Windows-v0.2.3-preview\RingToneMeNowPreview.exe'
if (-not (Test-Path -LiteralPath $taskPlayer)) { throw 'Build Preview 0.2.3 with Tools\Build-Preview.ps1 first.' }
if (-not $ResultsDirectory) { $ResultsDirectory = Join-Path $taskProject 'TestResults\AAC-v0.2.3' }
$taskResults = [IO.Path]::GetFullPath($ResultsDirectory)
New-Item -ItemType Directory -Path $taskResults -Force | Out-Null
$taskReport = Join-Path $taskResults 'aac-release-smoke.json'
$taskLog = Join-Path $taskResults 'aac-player.log'
$taskArguments = @('-batchmode', '-nographics', '--rtmn-aac-test', ('"' + $taskResults + '"'), '-logFile', ('"' + $taskLog + '"'))
Write-Host 'Encoding generated fixtures in the actual Unity player. No playback, capture or normal app state is used.'
$taskRun = Start-Process -FilePath $taskPlayer -ArgumentList $taskArguments -WorkingDirectory (Split-Path $taskPlayer) -WindowStyle Hidden -PassThru
$null = $taskRun.Handle
$taskRun.WaitForExit()
$taskRun.Refresh()
$taskNative = Get-Content -LiteralPath $taskReport -Raw | ConvertFrom-Json
if ($null -eq $taskRun.ExitCode -or $taskRun.ExitCode -ne 0 -or -not $taskNative.passed) { throw "Native AAC phase failed. See $taskLog and $taskReport." }
& $PythonPath (Join-Path $taskProject 'Tests\AacTests\VerifyPlayerExport.py') $taskReport
if ($LASTEXITCODE -ne 0) { throw "Independent AAC validation failed. See $taskResults\independent-aac-report.json." }
Write-Host ('Native AAC phase and independent validation passed. Reports: ' + $taskResults)

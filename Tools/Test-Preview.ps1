[CmdletBinding()]
param(
    [switch]$OpenFolder,
    [ValidateSet('0.2', '0.2.1', '0.2.2', '0.2.3', '0.2.4', '0.2.5')][string]$Version = '0.2.5'
)
$ErrorActionPreference = 'Stop'
$taskProject = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskPlayer = Join-Path $taskProject ("Builds\Windows-v{0}-preview\RingToneMeNowPreview.exe" -f $Version)
$taskResults = Join-Path $taskProject ("TestResults\Update-v{0}" -f $Version)
$taskLog = Join-Path $taskProject 'TestResults\update-player.log'
if (-not (Test-Path -LiteralPath $taskPlayer)) { throw "Build this preview first with Tools\Build-Preview.ps1 -Version $Version." }
$taskArguments = @('-batchmode', '-nographics', '--rtmn-update-smoke', ('"' + $taskResults + '"'), '-logFile', ('"' + $taskLog + '"'))
if ($OpenFolder) { $taskArguments += '--open-folder' }
Write-Host 'Running silent checks in the separate preview. No capture endpoint or audio playback is started.'
$taskRun = Start-Process -FilePath $taskPlayer -ArgumentList $taskArguments -WorkingDirectory (Split-Path $taskPlayer) -WindowStyle Hidden -PassThru
$null = $taskRun.Handle
$taskRun.WaitForExit()
$taskRun.Refresh()
$taskReport = Get-Content -LiteralPath (Join-Path $taskResults 'update-smoke.json') -Raw | ConvertFrom-Json
if ($null -eq $taskRun.ExitCode -or $taskRun.ExitCode -ne 0 -or -not $taskReport.passed) { throw "Preview $Version checks failed. See $taskLog and $taskResults\update-smoke.json." }
Write-Host ("Passed {0} built-player checks. The installed app was not changed." -f $taskReport.checks.Count)

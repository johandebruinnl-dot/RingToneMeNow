[CmdletBinding()]
param(
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe',
    [switch]$Installer
)
$ErrorActionPreference = 'Stop'
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not (Test-Path -LiteralPath $UnityPath -PathType Leaf)) {
    throw "Unity editor not found: $UnityPath. Pass -UnityPath with the path to Unity.exe."
}
$logDirectory = Join-Path $projectPath 'TestResults'
New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
$logPath = Join-Path $logDirectory 'build-windows.log'
$unityArguments = @('-batchmode', '-nographics', '-quit', '-job-worker-count', '2', '-projectPath', ('"' + $projectPath + '"'), '-executeMethod', 'RingToneMeNow.Editor.BuildApp.BuildWindows', '-logFile', ('"' + $logPath + '"'))
Write-Host "Building RingToneMeNow with $UnityPath"
$unityProcess = Start-Process -FilePath $UnityPath -ArgumentList $unityArguments -WindowStyle Hidden -PassThru -Wait
if ($unityProcess.ExitCode -ne 0) {
    throw "Unity build exited with $($unityProcess.ExitCode). See $logPath"
}
if (-not (Select-String -LiteralPath $logPath -Pattern 'RINGTONE_BUILD_OK' -SimpleMatch -Quiet)) {
    throw "Unity exited without confirming a successful app build. See $logPath"
}
$executable = Join-Path $projectPath 'Builds\Windows\RingToneMeNow.exe'
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) { throw "Build did not produce $executable. See $logPath" }
Write-Host "Built: $executable"
if ($Installer) { & (Join-Path $PSScriptRoot 'Package-Installer.ps1') }

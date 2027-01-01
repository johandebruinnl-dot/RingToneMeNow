[CmdletBinding()]
param(
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe',
    [ValidateSet('0.2', '0.2.1', '0.2.2', '0.2.3', '0.2.4', '0.2.5')][string]$Version = '0.2.5'
)
$ErrorActionPreference = 'Stop'
$taskProjectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskLog = Join-Path $taskProjectPath 'TestResults\build-preview.log'
New-Item -ItemType Directory -Path (Split-Path -Parent $taskLog) -Force | Out-Null
$taskBuilds = @{
    '0.2' = @{ Method = 'BuildPreview'; Marker = 'RINGTONE_PREVIEW_BUILD_OK'; Output = 'Builds\Windows-v0.2-preview\RingToneMeNowPreview.exe' }
    '0.2.1' = @{ Method = 'BuildBrowseFix'; Marker = 'RINGTONE_BROWSE_FIX_BUILD_OK'; Output = 'Builds\Windows-v0.2.1-preview\RingToneMeNowPreview.exe' }
    '0.2.2' = @{ Method = 'BuildRecordingRelease'; Marker = 'RINGTONE_RECORDING_RELEASE_BUILD_OK'; Output = 'Builds\Windows-v0.2.2-preview\RingToneMeNowPreview.exe' }
    '0.2.3' = @{ Method = 'BuildAacRelease'; Marker = 'RINGTONE_AAC_RELEASE_BUILD_OK'; Output = 'Builds\Windows-v0.2.3-preview\RingToneMeNowPreview.exe' }
    '0.2.4' = @{ Method = 'BuildWaveformRelease'; Marker = 'RINGTONE_WAVEFORM_RELEASE_BUILD_OK'; Output = 'Builds\Windows-v0.2.4-preview\RingToneMeNowPreview.exe' }
    '0.2.5' = @{ Method = 'BuildZoomRelease'; Marker = 'RINGTONE_ZOOM_RELEASE_BUILD_OK'; Output = 'Builds\Windows-v0.2.5-preview\RingToneMeNowPreview.exe' }
}
$taskBuildSpec = $taskBuilds[$Version]
$taskOutput = Join-Path $taskProjectPath $taskBuildSpec.Output
$taskArguments = @('-batchmode', '-nographics', '-quit', '-job-worker-count', '2', '-projectPath', ('"' + $taskProjectPath + '"'), '-executeMethod', ('RingToneMeNow.Editor.BuildApp.' + $taskBuildSpec.Method), '-logFile', ('"' + $taskLog + '"'))
$taskBuild = Start-Process -FilePath $UnityPath -ArgumentList $taskArguments -WindowStyle Hidden -PassThru
# Wait for Unity itself, not its long-lived licensing-service descendants.
# Retain the process handle so its exit code remains available after termination.
$null = $taskBuild.Handle
$taskBuild.WaitForExit()
$taskBuild.Refresh()
$taskBuildExitCode = $taskBuild.ExitCode
if ($null -eq $taskBuildExitCode -or $taskBuildExitCode -ne 0 -or -not (Test-Path -LiteralPath $taskOutput) -or -not (Select-String -LiteralPath $taskLog -Pattern $taskBuildSpec.Marker -SimpleMatch -Quiet)) { throw "Preview $Version build did not complete. See $taskLog" }
Write-Host ("Preview {0} built: {1}. The installed app and installer have not been replaced." -f $Version, $taskOutput)

[CmdletBinding()]
param([switch]$Launch)
$ErrorActionPreference = 'Stop'
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$buildPath = Join-Path $projectPath 'Builds\Windows'
$sourceExecutable = Join-Path $buildPath 'RingToneMeNow.exe'
if (-not (Test-Path -LiteralPath $sourceExecutable -PathType Leaf)) { throw 'Build first with Tools\Build-Windows.ps1.' }
$installPath = Join-Path $env:LOCALAPPDATA 'Programs\RingToneMeNow'
New-Item -ItemType Directory -Path $installPath -Force | Out-Null
Get-ChildItem -LiteralPath $buildPath -Force | Where-Object { $_.Name -notmatch '(\.pdb$|\.log$|BackUpThisFolder_ButDontShipIt|BurstDebugInformation_DoNotShip)' } | Copy-Item -Destination $installPath -Recurse -Force
Set-Content -LiteralPath (Join-Path $installPath '.ringtonemenow-local-install') -Value 'RingToneMeNow local user installation v1' -Encoding utf8
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Uninstall-Local.ps1') -Destination $installPath -Force
$installedExecutable = Join-Path $installPath 'RingToneMeNow.exe'
$shell = New-Object -ComObject WScript.Shell
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) 'RingToneMeNow.lnk'
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $installedExecutable
$shortcut.WorkingDirectory = $installPath
$shortcut.Description = 'Import audio, find loops, preview and export a ringtone excerpt.'
$shortcut.Save()
Write-Host "Installed: $installedExecutable"
Write-Host 'Start menu shortcut created. Uninstall with Uninstall-Local.ps1 in the installed folder.'
if ($Launch) { Start-Process -FilePath $installedExecutable -WorkingDirectory $installPath }

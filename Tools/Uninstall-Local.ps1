[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$installPath = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs\RingToneMeNow')).TrimEnd('\')
$allowedParent = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs')).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($installPath) -ne $allowedParent -or [IO.Path]::GetFileName($installPath) -ne 'RingToneMeNow') {
    throw "Unexpected installation target: $installPath"
}
$markerPath = Join-Path $installPath '.ringtonemenow-local-install'
if (-not (Test-Path -LiteralPath $markerPath -PathType Leaf)) { throw 'Local-install marker missing. Use Windows Installed apps to uninstall a setup-installed copy.' }
if ((Get-Content -LiteralPath $markerPath -Raw).Trim() -ne 'RingToneMeNow local user installation v1') { throw 'Unrecognized local-install marker; refusing deletion.' }
$running = Get-Process -Name RingToneMeNow -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $installPath 'RingToneMeNow.exe') }
if ($running) { throw 'Close RingToneMeNow before uninstalling.' }
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) 'RingToneMeNow.lnk'
if (Test-Path -LiteralPath $shortcutPath -PathType Leaf) { Remove-Item -LiteralPath $shortcutPath }
Remove-Item -LiteralPath $installPath -Recurse -Force
Write-Host 'Uninstalled RingToneMeNow. Exported audio and saved user data were preserved.'

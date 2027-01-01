[CmdletBinding()]
param([string]$AndroidPlayer = 'C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Data\PlaybackEngines\AndroidPlayer')
$ErrorActionPreference = 'Stop'
$taskTest = Join-Path $PSScriptRoot ('build\wave-test-' + [Guid]::NewGuid().ToString('N'))
$taskClasses = Join-Path $taskTest 'classes'
$taskOutput = Join-Path $taskTest 'files'
New-Item -ItemType Directory -Path $taskClasses,$taskOutput -Force | Out-Null
$taskJdk = Join-Path $AndroidPlayer 'OpenJDK\bin'
& (Join-Path $taskJdk 'javac.exe') -encoding UTF-8 -d $taskClasses (Join-Path $PSScriptRoot 'src\com\ringtonemenow\captureprobe\WaveFile.java') (Join-Path $PSScriptRoot 'tests\WaveFileSelfTest.java')
if ($LASTEXITCODE -ne 0) { throw 'WAV contract test compilation failed.' }
& (Join-Path $taskJdk 'java.exe') -cp $taskClasses com.ringtonemenow.captureprobe.WaveFileSelfTest $taskOutput
if ($LASTEXITCODE -ne 0) { throw 'WAV contract tests failed.' }
Write-Host ('Test report: ' + (Join-Path $taskOutput 'report.json'))
Write-Host ('Independent decoder fixture: ' + (Join-Path $taskOutput 'capture-tone.wav'))

[CmdletBinding()]
param(
    [string]$ProjectRoot = $PSScriptRoot,
    [string]$OutputApk,
    [string]$AndroidPlayer = 'C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Data\PlaybackEngines\AndroidPlayer'
)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath($ProjectRoot)
if (-not (Test-Path -LiteralPath (Join-Path $taskRoot 'AndroidManifest.xml'))) { throw 'ProjectRoot needs AndroidManifest.xml and a src directory.' }
if ([string]::IsNullOrWhiteSpace($OutputApk)) { $OutputApk = Join-Path $taskRoot 'out\RingToneMeNowCapture-debug.apk' }
$taskOutput = [IO.Path]::GetFullPath($OutputApk)
$taskJdk = Join-Path $AndroidPlayer 'OpenJDK\bin'
$taskSdk = Join-Path $AndroidPlayer 'SDK'
$taskBuildTools = Join-Path $taskSdk 'build-tools\36.0.0'
$taskAndroidJar = Join-Path $taskSdk 'platforms\android-36\android.jar'
$taskWork = Join-Path $taskRoot ('build\manual-' + [Guid]::NewGuid().ToString('N'))
$taskClasses = Join-Path $taskWork 'classes'
$taskDex = Join-Path $taskWork 'dex'
$taskGenerated = Join-Path $taskWork 'generated'
New-Item -ItemType Directory -Path $taskWork,$taskClasses,$taskDex,$taskGenerated,(Split-Path $taskOutput) -Force | Out-Null
function Invoke-CaptureTool([string]$Tool, [string[]]$Arguments) {
    & $Tool @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Tool failed ($LASTEXITCODE): $Tool" }
}
$taskUnsigned = Join-Path $taskWork 'base.apk'
$taskLinkArguments = @('link','-o',$taskUnsigned,'-I',$taskAndroidJar,'--manifest',(Join-Path $taskRoot 'AndroidManifest.xml'),'--min-sdk-version','29','--target-sdk-version','36','--java',$taskGenerated)
$taskResources = Join-Path $taskRoot 'res'
if (Test-Path -LiteralPath $taskResources) {
    $taskResourceZip = Join-Path $taskWork 'resources.zip'
    Invoke-CaptureTool (Join-Path $taskBuildTools 'aapt2.exe') @('compile','--dir',$taskResources,'-o',$taskResourceZip)
    $taskLinkArguments += @('-R',$taskResourceZip)
}
Invoke-CaptureTool (Join-Path $taskBuildTools 'aapt2.exe') $taskLinkArguments
$taskSources = @(Get-ChildItem -LiteralPath (Join-Path $taskRoot 'src') -Recurse -Filter '*.java' -File | ForEach-Object FullName)
$taskSources += @(Get-ChildItem -LiteralPath $taskGenerated -Recurse -Filter '*.java' -File | ForEach-Object FullName)
if ($taskSources.Count -eq 0) { throw 'No Java source files were found.' }
$taskBootClasspath = (Join-Path $taskBuildTools 'core-lambda-stubs.jar') + [IO.Path]::PathSeparator + $taskAndroidJar
Invoke-CaptureTool (Join-Path $taskJdk 'javac.exe') (@('-encoding','UTF-8','-source','8','-target','8','-bootclasspath',$taskBootClasspath,'-d',$taskClasses) + $taskSources)
$taskClassesJar = Join-Path $taskWork 'classes.jar'
Invoke-CaptureTool (Join-Path $taskJdk 'jar.exe') @('cf',$taskClassesJar,'-C',$taskClasses,'.')
Invoke-CaptureTool (Join-Path $taskJdk 'java.exe') @('-cp',(Join-Path $taskBuildTools 'lib\d8.jar'),'com.android.tools.r8.D8','--release','--min-api','29','--lib',$taskAndroidJar,'--output',$taskDex,$taskClassesJar)
Add-Type -AssemblyName System.IO.Compression.FileSystem
$taskArchive = [IO.Compression.ZipFile]::Open($taskUnsigned, [IO.Compression.ZipArchiveMode]::Update)
try {
    foreach ($taskDexFile in Get-ChildItem -LiteralPath $taskDex -Filter '*.dex' -File) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($taskArchive,$taskDexFile.FullName,$taskDexFile.Name,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
} finally { $taskArchive.Dispose() }
$taskAligned = Join-Path $taskWork 'aligned.apk'
Invoke-CaptureTool (Join-Path $taskBuildTools 'zipalign.exe') @('-f','-p','4',$taskUnsigned,$taskAligned)
$taskKey = Join-Path $taskRoot 'build\debug.keystore'
if (-not (Test-Path -LiteralPath $taskKey)) {
    Invoke-CaptureTool (Join-Path $taskJdk 'keytool.exe') @('-genkeypair','-keystore',$taskKey,'-storepass','android','-alias','androiddebugkey','-keypass','android','-dname','CN=Android Debug,O=Android,C=US','-keyalg','RSA','-keysize','2048','-validity','10000','-noprompt')
}
$taskSigner = Join-Path $taskBuildTools 'lib\apksigner.jar'
Invoke-CaptureTool (Join-Path $taskJdk 'java.exe') @('-jar',$taskSigner,'sign','--ks',$taskKey,'--ks-pass','pass:android','--key-pass','pass:android','--ks-key-alias','androiddebugkey','--out',$taskOutput,$taskAligned)
Invoke-CaptureTool (Join-Path $taskJdk 'java.exe') @('-jar',$taskSigner,'verify','--verbose','--print-certs',$taskOutput)
Invoke-CaptureTool (Join-Path $taskBuildTools 'zipalign.exe') @('-c','4',$taskOutput)
Invoke-CaptureTool (Join-Path $taskBuildTools 'aapt2.exe') @('dump','badging',$taskOutput)
$taskReport = [ordered]@{built=$true;runtimeTested=$false;captureCompatibilityTested=$false;projectRoot=$taskRoot;apk=$taskOutput;sha256=(Get-FileHash -LiteralPath $taskOutput).Hash;bytes=(Get-Item -LiteralPath $taskOutput).Length;compileSdk=36;targetSdk=36;minSdk=29;signing='Local development debug certificate';builtAt=(Get-Date).ToString('o')}
$taskReport | ConvertTo-Json | Set-Content -LiteralPath ($taskOutput + '.build.json') -Encoding UTF8
Write-Host ('Built and signature-verified DEBUG APK: ' + $taskOutput)
Write-Host 'No device installation or recording test was performed.'

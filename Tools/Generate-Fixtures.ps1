[CmdletBinding()]
param(
    [string]$FfmpegPath,
    [string]$PythonPath = 'python',
    [string]$Destination
)
$ErrorActionPreference = 'Stop'
if (-not $Destination) { $Destination = Join-Path $PSScriptRoot 'Fixtures\generated' }
$Destination = [IO.Path]::GetFullPath($Destination)
New-Item -ItemType Directory -Path $Destination -Force | Out-Null
& $PythonPath (Join-Path $PSScriptRoot 'Fixtures\generate_audio.py') $Destination
if ($LASTEXITCODE -ne 0) { throw 'WAV fixture generation failed.' }
if (-not $FfmpegPath) {
    $cachedFfmpeg = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '.cache\ffmpeg') -Recurse -Filter ffmpeg.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cachedFfmpeg) { $FfmpegPath = $cachedFfmpeg.FullName }
    else {
        $availableFfmpeg = Get-Command ffmpeg -ErrorAction SilentlyContinue
        if ($availableFfmpeg) { $FfmpegPath = $availableFfmpeg.Source }
    }
}
if (-not $FfmpegPath -or -not (Test-Path -LiteralPath $FfmpegPath -PathType Leaf)) {
    throw 'WAV fixtures generated. MP3/MP4 encoding needs FFmpeg: pass -FfmpegPath, or install a build linked at https://ffmpeg.org/download.html. FFmpeg is a development tool, not an app runtime dependency.'
}
$wav = Join-Path $Destination 'known-loop-120bpm.wav'
& $FfmpegPath -hide_banner -loglevel error -y -i $wav -codec:a libmp3lame -b:a 192k (Join-Path $Destination 'known-loop-120bpm.mp3')
if ($LASTEXITCODE -ne 0) { throw 'MP3 fixture encoding failed.' }
& $FfmpegPath -hide_banner -loglevel error -y -f lavfi -i 'color=c=0x15203a:s=320x180:r=25' -i $wav -codec:v libx264 -preset ultrafast -pix_fmt yuv420p -codec:a aac -b:a 192k -t 16 -movflags +faststart (Join-Path $Destination 'known-loop-120bpm.mp4')
if ($LASTEXITCODE -ne 0) { throw 'MP4 fixture encoding failed.' }
& $FfmpegPath -hide_banner -loglevel error -y -f lavfi -i 'color=c=0x15203a:s=320x180:r=25' -t 2 -codec:v libx264 -preset ultrafast -pix_fmt yuv420p -an -movflags +faststart (Join-Path $Destination 'no-audio.mp4')
if ($LASTEXITCODE -ne 0) { throw 'Silent-video fixture encoding failed.' }
& $FfmpegPath -hide_banner -loglevel error -y -f lavfi -i 'color=c=0x15203a:s=320x180:r=25' -i (Join-Path $Destination 'silence.wav') -codec:v libx264 -preset ultrafast -pix_fmt yuv420p -codec:a aac -t 4 -movflags +faststart (Join-Path $Destination 'silent-audio.mp4')
if ($LASTEXITCODE -ne 0) { throw 'Silent-audio MP4 fixture encoding failed.' }
Copy-Item -LiteralPath (Join-Path $Destination 'known-loop-120bpm.mp3') -Destination (Join-Path $Destination 'space and ünicode.mp3') -Force
& $FfmpegPath -version | Select-Object -First 1 | Set-Content -LiteralPath (Join-Path $Destination 'encoder-version.txt') -Encoding utf8
Get-ChildItem -LiteralPath $Destination | Select-Object Name,Length

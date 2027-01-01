The runtime MP3 encoder is the unmodified **standard API** LAME 3.100 Windows x64 library from [RareWares](https://www.rarewares.org/mp3-lame-libraries.php). The original `libmp3lame-3.100x64.zip` is retained here (SHA-256 `99d934cf99c74e8e76d8a2fdbf83b778dfdc3c4476af6f81173fe5a7e278e313`). This is separate from the `lame_enc.dll` Blade wrapper.

The app dynamically loads the replaceable library from `Assets/StreamingAssets/Encoder/libmp3lame.dll`. It calls LAME's IEEE float encoding API directly, without a shell, executable subprocess, network access or temporary WAV. Full upstream source, LGPL v2 license, upstream integration guidance and attribution are packaged beside the DLL. The runtime dependency is about 2.6 MB including complete source; FFmpeg is used only by tests as an independent decoder and is not required by the app's MP3 exporter.

The source archive was obtained from [VideoLAN's source mirror](https://download.videolan.org/pub/contrib/lame/lame-3.100.tar.gz). Its SHA-256 `ddfe36cab873794038ae2c1210557ad34857a4b6bdc515785d1da9e175b1da1e` matches the [official LAME 3.100 release](https://sourceforge.net/projects/lame/files/lame/3.100/lame-3.100.tar.gz/download). The extracted source here is for inspection; the complete compressed archive is also included in the shipped encoder directory.

Upstream primary guidance: [LAME licensing](https://lame.sourceforge.io/license.txt), [LAME downloads](https://lame.sourceforge.io/download.php). The exact 3.100 distribution's `COPYING` and `LICENSE` are the authoritative packaged terms. No upstream files or library binary were modified. App terms must continue to permit replacement and debugging of this shared LGPL component.

`Mp3Encoder.Export` writes CBR MP3 at the selected 128, 192 (default), or 320 kbps preset, using 44.1 kHz for the 44.1 kHz sample-rate family, otherwise 48 kHz. Mono/stereo are supported; LAME resamples other supported input rates. It finalizes the Info/LAME frame with encoder delay/padding metadata. The returned intended duration is the PCM duration; behavior in players that ignore this metadata can differ. Output is written to a temporary file in the selected directory and moved into place only after successful completion. Existing files are never overwritten.

`Export` accepts ringtone loops up to 29 seconds. `ExportRecording` uses the same bounded-block encoder and atomic file handling for complete source recordings up to 600 seconds. It can run after Stop while the original source WAV and session remain available; it creates no temporary WAV and does not duplicate the full PCM buffer.

Run the silent offline validation:

```powershell
dotnet run --project Tests/Mp3Tests -- D:\RingToneMeNow
```

Tests use the existing cached FFmpeg/ffprobe only to independently inspect/decode output. They generate no endpoint playback and do not interact with the running app.

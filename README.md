# RingToneMeNow

**Windows Preview 0.2.5 is installed and verified with waveform zoom and loop detection inside a manual selection.** Use the wheel or −/+ buttons to zoom, Fit selection or Show all to change the view, and Shift plus wheel or the scrollbar to pan. New range or Ctrl plus drag creates a range even when zoomed inside the old selection; Find loops in selection limits detection to that region. Logic, mouse, export, saved-session and installed-app checks passed, and the current recording and selection were preserved. Start the installed app with **RingToneMeNow Preview** on the Desktop to retain the current data directory. See [0.2.5 changes and qualification](Docs/Update-v0.2.5.md), [the 0.2.4 selection release](Docs/Update-v0.2.4.md) and [the 0.2.3 conversion release](Docs/Update-v0.2.3.md). The build is `Builds\Windows-v0.2.5-preview\RingToneMeNowPreview.exe`; its installer is `Builds\Installer\RingToneMeNowPreview025Setup.exe`.

The preview provides five-minute default / ten-minute optional capture, full-source WAV backups and recoverable loop/edit sessions, local/tentative music suggestions, a persistent export-folder chooser, MP3 quality controls, source information, and Save all ideas. The new conversion release adds real AAC-LC M4A/M4R output from imported MP3/WAV sources, alongside existing WAV/MP3 output. Choose the format, then **Convert whole file to M4A/M4R** for the complete source or **Save M4A/M4R to PC** for the selected loop. Whole M4A supports ten minutes; M4R and ringtone excerpts retain a separate 29-second limit. The separate legacy 0.1 app and existing audio files are preserved.

See [0.2.2 changes and qualification](Docs/Update-v0.2.2.md), [the original preview guide](Docs/Update-v0.2.md), and [iPhone handoff status](Docs/iPhone-Handoff.md). Surviving-export recovery notes are stored locally under `Recovery/`. The Windows exports are locally verified; a successful iPhone audio import or ringtone registration has not been verified.

Build and run the silent integration checks for the current Preview with `Tools\Build-Preview.ps1` and `Tools\Test-Preview.ps1`. Both default to 0.2.5; use `-Version 0.2`, `-Version 0.2.1`, `-Version 0.2.2`, `-Version 0.2.3` or `-Version 0.2.4` for earlier build targets. `Tools\Test-Aac-Preview.ps1` remains the dedicated 0.2.3 AAC qualification command. Close the Preview build being replaced and any Unity editor using this project before building.

The remainder of this README is the **legacy version 0.1 reference**. Its 60-second limit, demo button, and WAV-only export do not describe the preview.

A local Unity desktop app for recording Windows playback and finding short musical loops. It also imports your own audio and video files. The first increment targets Windows and can be installed for the current Windows user.

## Start the app

If a build has already been made, open `Builds\Windows\RingToneMeNow.exe`, or run:

```powershell
.\Tools\Launch.ps1
# Open a file immediately:
.\Tools\Launch.ps1 -File 'C:\Music\my song.mp3'
```

For installation, run `Builds\Installer\RingToneMeNowSetup.exe`. It installs under `%LOCALAPPDATA%\Programs\RingToneMeNow`, creates a Start menu entry, and supports uninstall through Windows Installed apps. It needs no administrator rights, and the installed app runs without the Unity editor. An alternative script install is available:

```powershell
.\Tools\Install-Local.ps1 -Launch
```

The script installation has its own `Uninstall-Local.ps1` in the installed folder. Close the app before uninstalling. Exported audio is stored separately and preserved.

## Use it

1. Select **Start recording playback**, then play music in another Windows app. The native Windows loopback recorder captures the default multimedia output device's mix; it does not record a microphone. The app shows the selected output device and level meter. Sounds from other apps on that output are included too.
2. Select **Stop & review recording**, then **Play recording** or **Find loop ideas**. Recording stops automatically after 60 seconds. Alternatively, select **Choose local MP3 / MP4 / WAV** to import a file. A full-path entry is available as a fallback. MP4 extracts the first audio track at approximately playback speed. Progress and cancellation remain available.
3. Select a ranked candidate, then play its repeated preview. The analysis estimates a beat grid, compares musical texture around boundaries, measures the sample seam, and favors complete bar lengths. Tempo and bar counts assume 4/4; they are suggestions to audition.
4. Adjust the start and end with the range controls or precise time fields. Keep the optional 12 ms seam crossfade if it improves the result. The crossfade slightly shortens the output.
5. Export the selected range as **PCM16 WAV**. Open the export folder from the app.

The default maximum selection is 29 seconds. Silence and weakly rhythmic input produce an explanatory result instead of a claim that arbitrary chunks are good loops. Detection is a heuristic: vocals, changing tempo, odd meters, and complex arrangements can need manual adjustment. Neither this crossfade nor Unity preview proves that a phone's ringtone player will repeat without a gap.

MP3/WAV import and Windows playback capture passed their current runtime checks. MP4 extracts real audio and produces loop suggestions, but its timing/pitch qualification has **not passed**: a known 16-second H.264/AAC fixture yielded approximately 16.53 seconds of non-silent PCM on this machine. Use MP3/WAV or the playback recording flow for the qualified path while the MP4 decoder issue is investigated.

Only WAV export is implemented. There is no MP3, AAC, or M4R encoder in this increment. Exporting a file does not select or install a phone ringtone. Windows system playback capture uses WASAPI loopback. Mobile system capture, phone transfer, ringtone installation, native mobile file pickers, and mobile release packaging remain later work. Processing and recording stay on this computer.

System capture listens to the output selected when recording starts. Play the music through that output, keep its device connected, and use the meter to check for signal. Changing output devices during recording requires a new capture. Idle or silent output produces a no-playback message. Surround output is downmixed to stereo.

Exports go to Unity's persistent data folder. On this Windows build the usual location is `%USERPROFILE%\AppData\LocalLow\RingToneMeNow\RingToneMeNow\Exports`. A JSON file alongside each WAV records the source range and render settings.

## Build

Open this folder with **Unity 6000.6.5f1**. Use **RingToneMeNow → Prepare app scene**, then Play. Or create the Windows player and optional installer from PowerShell:

```powershell
.\Tools\Build-Windows.ps1
.\Tools\Package-Installer.ps1
# Both steps together:
.\Tools\Build-Windows.ps1 -Installer
```

Close any other Unity editor using the project before a batch build. Override `-UnityPath` if the editor is installed elsewhere. The packaging script uses Inno Setup 6; override `-Compiler` if needed. Build logs go to `TestResults\build-windows.log`.

The current machine has Windows standalone and Android modules, including Android SDK/NDK/OpenJDK. An iOS module and a macOS/Xcode signing environment are not present. This does not constitute a tested Android or iPhone build. The sample analysis and WAV rendering live in dependency-free C# under `Assets\RingToneMeNow\Core` so they can be reused by mobile UI/import adapters.

## Validate

The core algorithm has a standalone .NET test runner:

```powershell
dotnet run --project .\Tests\CoreTests
```

Create actual compressed import fixtures with Python and an FFmpeg development executable:

```powershell
.\Tools\Generate-Fixtures.ps1 -FfmpegPath C:\path\to\ffmpeg.exe
.\Tools\Test-Player.ps1
.\Tools\Test-Capture.ps1
```

The encoder is used only to generate test files; the app does not depend on FFmpeg. The import player test keeps graphics and audio enabled and takes at least the combined video duration. Its report is `Tools\Fixtures\player-smoke.json`; its log is `TestResults\player-smoke.log`. The capture test builds a separate WinMM playback helper and plays the generated fixture through Windows output while the actual Unity player records WASAPI loopback. It writes `TestResults\capture-smoke.json` and `TestResults\capture-smoke.log`, plus `TestResults\captured-recording.wav` and `TestResults\captured-loop.wav`. See [fixture details](Docs/Fixtures.md) and [validation record](Docs/Validation.md). Generated files and local tools are ignored by version control.

## Decoder implementation

MP3/WAV use `UnityWebRequestMultimedia.GetAudioClip` with `compressed=false` and `streamAudio=false`; loading and the `GetData` return value are checked before analysis. Unity documents that streamed clips do not expose samples through [AudioClip.GetData](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/audioclip/getdata).

MP4 is a separate container route. A `VideoPlayer` uses [APIOnly audio output](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/video/videoaudiooutputmode/apionly) and consumes raw audio through an [AudioSampleProvider](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/experimental/audio/audiosampleprovider). Supported codecs depend on the operating system. Corrupt media, missing audio, timeouts, sample overflow, and unsupported codecs are surfaced as errors. This early version accepts sources up to five minutes and 64 MB, with an additional decoded-sample limit. Decoder allocations can occur before the decoded length is known; these limits are not a strict bound on peak process memory.

# RingToneMeNow

RingToneMeNow is a Windows Unity app for capturing computer playback, importing audio, finding repeatable loops, auditioning edits, and exporting short audio clips or ringtone files. Audio processing runs locally.

The current desktop version is **Windows Preview 0.2.5**. The repository also contains a portable C# audio core and experimental Android and iPhone capture projects.

## Platform status

| Component | Available now | Verification still needed |
| --- | --- | --- |
| Windows Preview 0.2.5 | Playback capture, MP3/WAV import, loop analysis, waveform editing and zoom, saved sessions, WAV/MP3/M4A/M4R export | Phone ringtone import, registration, and playback |
| Android | Native capture prototype, controlled playback fixture, debug APK build scripts, host WAV tests | Installation, UI/lifecycle behavior, and capture from media apps or browsers on real devices |
| iPhone/iPad | Experimental Swift source, Xcode project, structural checks, Mac build script | SDK compilation, Apple signing, installation, and recording on a device |
| Shared audio core | Dependency-free analysis, loop rendering, waveform helpers, and WAV writing in a .NET Standard 2.1 library | Integration into the mobile capture prototypes and full mobile editor |

Windows capture, import, editing, export, and session behavior have recorded local validation results. Android APK compilation and signature checks passed, alongside 13 host WAV checks. The iPhone project has passed structural checks and source review. Detailed results and their limits are in the [desktop release notes](Docs/Update-v0.2.5.md) and [mobile capture guide](Docs/Mobile-Capture-Prototype.md).

## Build and run the Windows preview

Use a Windows x64 computer with **Unity 6000.6.5f1** and Windows build support for the Mono scripting backend. The pinned editor version is recorded in [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt).

Download or clone this repository, open PowerShell in its root folder, and close any Unity editor or preview process using the project before building.

```powershell
.\Tools\Build-Preview.ps1
```

The script defaults to Preview 0.2.5 and the standard Unity Hub installation path. For a different editor location, replace the placeholder with the full path to `Unity.exe`.

```powershell
.\Tools\Build-Preview.ps1 -UnityPath '<full-path-to-Unity.exe>'
```

Launch the resulting application.

```powershell
& .\Builds\Windows-v0.2.5-preview\RingToneMeNowPreview.exe
```

Keep the complete `Builds/Windows-v0.2.5-preview/` folder together when moving or sharing the application. The executable needs its companion data folder, Unity runtime libraries, and other generated files. Build logs are written to `TestResults/build-preview.log`. Build output and Unity caches are generated locally and excluded from version control.

You can also open the project in Unity and choose **RingToneMeNow → Build waveform zoom and selected-region detection release**. Earlier preview targets remain available through the build script's `-Version` parameter. `Tools/Build-Windows.ps1` builds the older desktop target.

### Optional installer

After building the preview, install Inno Setup 6 and compile its installer script. This command uses Inno Setup's default per-user installation location.

```powershell
& (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe') .\Tools\RingToneMeNowPreview025.iss
```

For another Inno Setup location, invoke that installation's `ISCC.exe` with the same project-relative `.iss` file. The result is `Builds/Installer/RingToneMeNowPreview025Setup.exe`. It installs the preview for the current Windows user and creates a Start menu entry.

## Use the Windows app

1. Select **Start recording playback**, play audio through the displayed Windows output device, then select **Stop & review recording**. Capture defaults to five minutes, with one-minute and ten-minute options. WASAPI loopback captures the output mix, so other audible apps on that output are included.
2. Alternatively, choose **Open audio file... (Browse)** to import an MP3 or WAV. Imports support sources up to ten minutes, subject to file and decoded-audio limits.
3. Audition a suggested loop or draw your own range on the waveform. Drag either grip to trim the range, drag its highlight to move it, or use the time fields for precise edits. **New range** and Ctrl plus drag create a fresh selection.
4. Zoom with the mouse wheel or −/+ buttons. Use **Fit selection**, **Show all**, Shift plus wheel, or the scrollbar to navigate. Close zoom displays individual samples. **Find loops in selection** searches within a manual range of at least 4.5 seconds, and **Find loops in full recording** searches the complete source.
5. Use **Play repeating loop** to audition the result, adjust the optional 12 ms seam crossfade, choose an export format, and select **Save … to PC**. **Save all** exports the suggested ideas, and **Open exports folder** opens the selected destination.

Loop detection estimates musical repetition and tempo. Changing tempo, vocals, unusual meters, or weak rhythm can require manual selection and auditioning. A short or unsuitable selection can produce no suggestions.

### Export formats and storage

| Output | Available behavior |
| --- | --- |
| WAV | PCM16 loop exports and full-source backups |
| MP3 | Loop and full-recording saves, with 128, 192, or 320 kbps quality choices |
| M4A | AAC-LC loop exports and whole-source conversion up to ten minutes |
| M4R | AAC-LC ringtone files up to 29 seconds, including whole-source conversion when the source fits that limit |

Ringtone excerpts in every format are limited to 29 seconds. Complete WAV, MP3, and M4A saves use the separate full-recording path. MP3 encoding uses the bundled LAME library, and AAC encoding uses Windows Media Foundation. Encoder source, licenses, and attribution are included in [the encoder dependency directory](Tools/encoder-dependency/README.md).

Full-source WAV backups and recoverable edit sessions use local app data storage outside the checkout by default. The export-folder chooser remembers your selected destination. **Recent recordings / sessions**, **Open recordings folder**, and **Open exports folder** provide access from the app. Personal recordings and recovery backups are excluded from this repository.

Windows M4R encoding has been verified. Transferring an exported file to an iPhone, registering it as a system ringtone, and confirming ringtone playback still need a device test. See the [AAC/M4R release notes](Docs/Update-v0.2.3.md) for the current format behavior. The [iPhone handoff notes](Docs/iPhone-Handoff.md) contain earlier transfer investigations.

MP4 import remains experimental because timing qualification found a duration mismatch. Unity MP3 reimport also has a documented duration discrepancy, described in the [MP3 reimport investigation](Docs/MP3-Reimport-Investigation.md). M4A input/reimport remains outside the qualified input paths. Phone playback may introduce gaps even when the desktop preview repeats smoothly.

## Mobile development

### Android capture prototype

The native Java prototype records up to 30 seconds of eligible app playback into private WAV storage, with explicit capture consent, playback, sharing, and interrupted-file recovery. It targets Android 10/API 29 and later, with compile/target API 36. A separate controlled playback app provides capture-allowed and capture-blocked test cases.

On Windows, install Unity's Android build support with its SDK and OpenJDK. The scripts default to the AndroidPlayer tools bundled with Unity 6000.6.5f1 and require SDK platform 36 and build-tools 36.0.0. Pass `-AndroidPlayer` to use another compatible AndroidPlayer directory.

```powershell
.\Mobile\AndroidCapture\Build.ps1
.\Mobile\AndroidCapture\Test-WaveFile.ps1
.\Mobile\AndroidCapture\Build.ps1 -ProjectRoot .\Mobile\CaptureFixtureAndroid -OutputApk .\Mobile\CaptureFixtureAndroid\out\CaptureTestSource-debug.apk
```

The recorder APK is written to `Mobile/AndroidCapture/out/RingToneMeNowCapture-debug.apk`. The script creates a local development signing key and verifies the APK's signature and alignment. Generated APKs, keys, and build folders are ignored by Git.

The prototype still needs device testing for consent, background behavior, stopping, recovery, and media-app/browser capture. Source-app policies and protected content can prevent capture. Mobile waveform editing, loop analysis integration, conversion, and ringtone installation remain future work. See the [Android project guide](Mobile/AndroidCapture/README.md) and [controlled playback fixture](Mobile/CaptureFixtureAndroid/README.md).

### iPhone/iPad capture experiment

The Swift project contains a proposed capture flow, private WAV storage, playback, sharing, and recovery. Its source currently declares an iOS/iPadOS 27.0 deployment target, and its build script requires a macOS host with Xcode 27+ and an iOS 27 SDK. Those SDK/API assumptions still need a real Xcode build.

From a Mac checkout, run the unsigned compilation step.

```bash
cd Mobile/iOSCapture
bash Tools/build-macos.sh --compile-only
```

Device installation requires a configured Apple signing team and a provisioning profile that permits the project's requested entitlement. SDK compilation, signing, installation, and capture from media apps or browsers remain unverified. The [iPhone project guide](Mobile/iOSCapture/README.md) explains archive options and device checks.

### Shared audio core

The portable .NET Standard 2.1 library links the original C# files under `Assets/RingToneMeNow/Core`. With the .NET SDK installed, build it from the repository root.

```powershell
dotnet build .\Mobile\Shared\RingToneMeNow.Audio.csproj --configuration Release
```

It covers decoded PCM, loop detection/rendering, WAV writing, waveform selection, zoom/pan coordinates, and peak envelopes. Connecting that library to the native capture prototypes and implementing the complete mobile editor are outstanding steps. See the [mobile foundation guide](Mobile/README.md) and [port plan](Docs/Mobile-Port.md).

## Tests and source layout

The standalone C# tests use the .NET 8 SDK. From the repository root, run core checks and the built-preview integration checks.

```powershell
dotnet run --project .\Tests\CoreTests
.\Tools\Test-Preview.ps1
```

Build the preview before running its integration script. The preview checks use generated audio and run silently. Additional test projects cover sessions, range analysis, waveform editing/zoom, imports, file pickers, and encoding. Python and development FFmpeg/ffprobe are used by fixture generation and independent codec verification. Capture tests play generated audio through the Windows output device. See [fixture setup](Docs/Fixtures.md), [the validation record](Docs/Validation.md), and [Preview 0.2.5 qualification](Docs/Update-v0.2.5.md).

| Directory | Contents |
| --- | --- |
| `Assets/RingToneMeNow/` | Unity UI, audio core, Windows capture/import/export, storage, and editor build commands |
| `Assets/StreamingAssets/Encoder/` | Bundled MP3 encoder, source archive, and license notices |
| `Packages/`, `ProjectSettings/` | Unity dependencies and project configuration |
| `Mobile/` | Shared audio project and native capture experiments |
| `Tools/` | Build, installer, fixture, and validation scripts |
| `Tests/` | Standalone test projects and independent export checks |
| `Docs/` | Release notes, validation history, and platform investigations |

`Builds/`, `TestResults/`, `Recovery/`, Unity caches, and local generated mobile outputs are excluded from version control. Historical documents refer to local evidence and build artifacts that must be regenerated or retained separately.

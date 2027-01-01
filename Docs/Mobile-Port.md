# iPhone/iPad and Android port

Assessment date: 2026-11-01. User confirmed Apple means iPhone/iPad. Recording other apps is essential; the requested sources are YouTube, Spotify and browser playback.

User test device: iPhone 16e running iOS 27.1. The user has no Mac available. Android device availability has not been confirmed; adb currently lists no targets.

The Unity project can supply a shared audio engine for both mobile versions. This is a port with a new touch interface and native platform services. The installed Windows Preview 0.2.5 remains the current full editor. Capture-first Android test APKs have built and signature-verified; a native iPhone/iPad capture source project is prepared. Neither platform has a verified phone recording, and the full mobile editor is not built yet. See [capture prototype status and device checks](Mobile-Capture-Prototype.md).

## Shared foundation

Reuse the existing C# loop analyzer, selection-only analysis, PCM loop renderer, waveform viewport, peak cache and selection model. Their source lives in `Assets/RingToneMeNow/Core`. WAV writing is portable as well. The current session format can preserve full sources, edited bounds and scoped loop ideas, subject to smaller phone memory budgets and lifecycle handling.

The portability proof project is `Mobile/Shared/RingToneMeNow.Audio.csproj`. Its .NET Standard 2.1 Release build passed with zero warnings and errors, without external package dependencies. This proves the core can compile without Unity or Windows interop; it does not establish iOS/Android device correctness, touch behavior, IL2CPP compatibility or native codec integration.

## Mobile work

| Feature | iPhone/iPad | Android |
| --- | --- | --- |
| Import audio | Native document picker; copy authorized files into app storage | System document picker; resolve and copy content URIs into app storage |
| Waveform editing | Touch grips, pinch zoom, pan, phone/tablet layout and safe areas | Touch grips, pinch zoom, pan, adaptive phone/tablet layout |
| Loop detection | Shared analyzer and absolute source bounds | Shared analyzer and absolute source bounds |
| Playback | Mobile audio session and interruption handling | Audio focus, output changes and interruption handling |
| AAC/M4A export | Apple audio encoding and share sheet | Android audio encoding and system share/export |
| WAV export | Shared writer plus native save/share | Shared writer plus native save/share |
| MP3 output | Requires a mobile-compatible encoder; current Windows DLL cannot be bundled | Requires a mobile-compatible encoder; current Windows DLL cannot be bundled |
| Ringtone handoff | Follow supported iOS user-driven ringtone workflows and verify on device | Platform ringtone workflow, with any required system-settings authorization |
| Recording other apps | Requires a separate feasibility decision and device proof; no universal Windows-style loopback promise | AudioPlaybackCapture requires user consent and source-app capture permission |

The first required milestone is native capture validation on physical phones, using YouTube, Spotify and browser playback separately. File import cannot substitute for that requirement. Test each source and OS version for real app-audio samples, rather than microphone sound or silent buffers. Then connect captured files to touch waveform selection/zoom, selection-only detection, repeating preview, and WAV/AAC export/share.

Android's AudioPlaybackCapture is available from Android 10, subject to consent, source usage/capture policy and foreground-service requirements. Source apps can exclude themselves. No Android device or emulator is currently connected to adb, so none of the three requested sources has been validated.

Apple's current ScreenCaptureKit iOS sample requires iOS 27/Xcode 27 and describes full-display capture with the system picker plus background execution. For older supported iOS releases, assess ReplayKit's system broadcast-upload extension and app-audio buffers separately from the ordinary in-app recorder. API availability and protected-content behavior must be tested on the user's actual OS; the presence of these APIs is not proof that YouTube or Spotify audio will be delivered. Apple explicitly notes that some apps can prevent audio/video screen recording. Do not promise unrestricted recording of any of the three sources.

## Build evidence and remaining dependencies

Local Unity is 6000.6.5f1. Its AndroidPlayer module, SDK, NDK, OpenJDK and adb are installed. Those tools built the native capture-test APK and controlled-source APK without new dependencies. The recorder passed 13 host WAV file-contract checks plus independent generated-fixture decoding. These are build/file-format results, not Android runtime or target-source compatibility results.

The local Windows Unity installation has no iOS module or local Xcode. iOS needs a macOS/Xcode build host or a configured cloud build route; a Unity-based editor port also needs iOS Build Support. Apple signing and an appropriate device/TestFlight distribution setup are separate delivery steps. XcodeBuildMCP has no project, scheme or simulator configured, and its simulator inventory check failed with `spawn xcrun ENOENT`. A cloud Mac build/signing route remains necessary because the user has no Mac. No cloud account has been configured and no source has been uploaded.

Do not carry Windows COM pickers, WASAPI capture, Media Foundation AAC or the x64 LAME library into mobile build paths. Exclude Windows encoder binaries and their source archive from mobile assets. Apply explicit mobile import/memory limits; the current desktop maximum can allocate hundreds of megabytes before analysis and temporary copies.

## Acceptance checks

Before calling either port usable: build the actual package, import real MP3/WAV files from its native picker, test touch selection and pinch zoom, confirm detected candidates remain within the chosen region, preview without capture feedback, independently inspect exported audio, restore state after an interruption/restart, and test sharing/ringtone handoff on real devices. Store publication is outside this local preparation step.

## Primary documentation checked

- [Unity iOS environment and build requirements](https://docs.unity.com/en-us/engine/6000.0/manual/platform-specific/iphone/getting-started/ios-environment-setup)
- [Apple ReplayKit capture scope](https://developer.apple.com/documentation/replaykit)
- [Apple ScreenCaptureKit iOS sample and version requirements](https://developer.apple.com/documentation/screencapturekit/capturing-screen-content-on-ios)
- [Apple screen-recording limitations](https://support.apple.com/en-ie/102653)
- [Apple's documented custom ringtone workflow](https://support.apple.com/en-us/120692)
- [Android audio playback capture requirements and opt-outs](https://developer.android.com/media/platform/av-capture)
- [Android ringtone manager](https://developer.android.com/reference/android/media/RingtoneManager)

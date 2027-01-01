# iPhone/iPad capture prototype

Target device: the user's iPhone16e on iOS27.1. Deployment target: iOS/iPadOS27.0. Bundle identifier: `com.ringtonemenow.captureprobe`.

This is a native SwiftUI capture test project, separate from the Windows application. It is not the completed mobile waveform editor. Its purpose is to check real other-app audio before claiming that YouTube, Spotify or browser playback can feed the shared loop engine.

## Current status

The Xcode project, shared scheme, Swift sources, Info/entitlement/privacy files and build script are prepared. Structural checks and a read-only source/API review ran on Windows. **Swift has not been compiled against the iOS27 SDK, no signed IPA exists, and no iPhone recording has been tested.** The user has no Mac; the current host has no Xcode/xcrun. A Mac/Xcode27 build host or a separately configured Mac build service is still needed. No account setup, cloud upload or signing credentials have been configured.

The project includes `com.apple.developer.screen-recording`, matching Apple's iOS27 sample. A real signing profile must grant that entitlement; this has not been verified. Source-app audio eligibility is an independent device test even after signing succeeds.

## What the prototype does

- Presents Apple's full-display `SCContentSharingPicker` only after the person taps Start. The source choice is explicitly a **test label**, not an app filter; other audible apps can be included by full-display capture.
- Sets `capturesAudio=true`, `captureMicrophone=false`, `excludesCurrentProcessAudio=true`, requests48kHz/stereo and handles only `.audio` output. It never attaches `.microphone`, never requests microphone/camera access, and saves no video.
- Leaves the audio session inactive during capture, so its own playback session does not interrupt the target app. Saved-file playback is a separate, explicit action after capture stops.
- Writes bounded PCM16 WAV directly to app-private files on a serial native audio queue. Both a 30-second frame cap and a monotonic 30-second timer stop the test; neither depends on the foreground SwiftUI update loop.
- Reports received buffers, duration, nonzero PCM samples and peak. Signal presence is not proof of the selected source; the person must audition the saved file.
- Provides Stop/retry, saved-file playback, explicit WAV/details sharing and interrupted-file recovery. An uncertain OS Stop keeps a retained stream and disables new capture until iOS confirms stopping. Unfinished files are preserved; completed audio is never overwritten by recovery.

Only app-audio output is attached to the stream. This follows the audio output API but is not yet a tested iPhone runtime assumption. If the iOS SDK/device requires a screen output to sustain the stream, add a discard-only screen sink after testing; do not start saving video or microphone audio to conceal an audio-capture failure.

## Build on a Mac

Open `CaptureProbe.xcodeproj`, select scheme **CaptureProbe**, and use Xcode27+ with an iOS27 SDK. For device installation, configure an Apple team and an appropriate profile in Xcode Signing & Capabilities. The committed team is intentionally blank. The app icon is still the development default; store artwork and store validation are outside this prototype.

Unsigned generic iOS device compilation (does not install, sign, run or prove recording):

```bash
bash Tools/build-macos.sh --compile-only
```

Archive with an already configured team:

```bash
bash Tools/build-macos.sh --archive --team YOURTEAMID
```

An optional `--export-options /absolute/path/ExportOptions.plist` uses export choices supplied by the person who owns the signing account. `--allow-provisioning-updates` is separately opt-in; the default does not ask Xcode to change provisioning on Apple's servers. No password or private signing material belongs in the project.

The script writes logs/archive products under `BuildArtifacts`, or the explicit `RTMN_IOS_BUILD_DIR` directory. The script refuses to build on non-macOS or an SDK older than27.

## Physical-device acceptance sequence

1. Build/sign/install on the iPhone16e/iOS27.1. Verify the system capture consent and Stop indicator.
2. Start a controlled, known audible source before testing the three real sources. Approve full-display capture, switch apps, play audio, then return and Stop. Verify nonzero audio, expected duration, recognizable content and no microphone input.
3. Test YouTube, Spotify and browser playback separately, recording app/OS/content results. No source is marked verified in this project. Silent buffers alone cannot distinguish blocked content, playback/focus problems or a recorder fault.
4. Test the 30-second background cap, user/system Stop, picker cancellation, interruption, restart, second capture and recovery. Check WAV duration/format independently and audition after export.
5. Only after those pass, connect completed captured files to touch waveform editing, zoom, selection-only loop detection and ringtone export.

WAVs and JSON details are exposed through Files → On My iPhone/iPad → RingTone Capture → Captures. Sharing occurs only when the person invokes the standard share sheet. There is no upload or streaming implementation.

## Local checks and primary references

Run `python Tools/verify-project.py --report Verification/structural-checks.json` for plist, project-reference and source-membership checks. These are not SDK compilation or recording tests.

- [Apple's iOS27 ScreenCaptureKit sample](https://developer.apple.com/documentation/screencapturekit/capturing-screen-content-on-ios) and [published sample ZIP](https://docs-assets.developer.apple.com/published/91f0562d72a9/CapturingScreenContentInIOS.zip), including its screen-recording entitlement.
- [Capture audio configuration](https://developer.apple.com/documentation/screencapturekit/scstreamconfiguration/capturesaudio), [microphone configuration](https://developer.apple.com/documentation/screencapturekit/scstreamconfiguration/capturemicrophone), [exclude own app audio](https://developer.apple.com/documentation/screencapturekit/scstreamconfiguration/excludescurrentprocessaudio).
- [System picker observer](https://developer.apple.com/documentation/screencapturekit/sccontentsharingpickerobserver), [sample-buffer audio access](https://developer.apple.com/documentation/coremedia/cmsamplebuffer/withaudiobufferlist(blockbuffermemoryallocator:flags:body:)).
- [Apple screen-recording restrictions](https://support.apple.com/en-ie/102653) and [approved privacy API reasons](https://developer.apple.com/documentation/bundleresources/app-privacy-configuration/nsprivacyaccessedapitypes/nsprivacyaccessedapitypereasons).

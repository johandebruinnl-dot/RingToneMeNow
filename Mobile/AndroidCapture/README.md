# Android playback capture prototype

This is a native capture-first experiment for the RingToneMeNow mobile port. A debug APK is built locally with the existing Android SDK. It has not been installed or run on a phone; YouTube, Spotify and browser compatibility are unverified. It is separate from the installed Windows app and does not yet include the mobile waveform editor, shared loop analysis, AAC conversion or ringtone registration.

## Use on a test device

Minimum Android 10/API 29; compiled and targeted against API 36. Install the development APK only on a device intended for testing. No installation has been performed by the agent.

1. Open **RingToneMeNow Capture Test** and choose a **Test source label**. This labels the run and does not restrict capture to that app. Pause other playback so you can identify the intended source in the result.
2. Tap **Start 30-second app capture**. Approve Android's required audio-recording permission, then approve its system capture prompt. A fresh capture approval is requested for each recording. Despite the OS permission's microphone wording, the recorder uses `AudioPlaybackCaptureConfiguration`, not a microphone audio source. It does not save video.
3. Switch to the source app and play the chosen material. The native foreground service continues while the Activity is in the background. It stops at 30 seconds or when you tap Stop in the app, notification, or system capture controls. Optional notification permission makes the notification's Stop action visible on Android 13+; recording does not depend on granting it.
4. Return to the app. Review duration, peak/RMS, received nonzero samples and the WAV. A nonzero capture does not automatically prove which app produced it. A silent capture does not establish the reason or imply recording failed.
5. Use **Share WAV** only when you choose to send that file to another app. Completed WAVs and JSON measurements stay in this app's private `files/captures` directory otherwise. Interrupted `.recording` files are shown separately and require explicit recovery; zero-frame captures are not listed as complete recordings.

The app never uploads recordings and has no Internet permission. Its own playback UID is excluded to prevent preview feedback. Capture matches eligible media/game/unknown playback from other apps; source policies and protected content may prevent recording. No source restrictions are bypassed and microphone recording is never used as a substitute.

## Build without new dependencies

From `D:\RingToneMeNow`:

```powershell
& .\Mobile\AndroidCapture\Build.ps1
& .\Mobile\AndroidCapture\Test-WaveFile.ps1
```

The build uses the already installed Unity 6000.6.5f1 AndroidPlayer SDK and JDK: aapt2, javac, the SDK's lambda compiler stubs, D8, zipalign and apksigner. It uses no Gradle, AndroidX, downloaded library or SDK install. The script creates a local **development debug key**, enables app debugging, checks the APK signature/alignment, and dumps its manifest. The output is `out/RingToneMeNowCapture-debug.apk`, with a sibling `.build.json` file explicitly recording `runtimeTested=false` and `captureCompatibilityTested=false`.

The script also accepts a sibling native Java project with the same `AndroidManifest.xml`, `src/**/*.java`, optional `res/` layout:

```powershell
& .\Mobile\AndroidCapture\Build.ps1 -ProjectRoot 'D:\RingToneMeNow\Mobile\CaptureFixtureAndroid' -OutputApk 'D:\RingToneMeNow\Mobile\CaptureFixtureAndroid\out\fixture-debug.apk'
```

## Validation performed

- Java source compilation, DEX packaging, debug-signature verification, alignment and manifest inspection passed. A successful build is not evidence that Android's projection/capture service works on a device.
- Thirteen host-side WAV file-contract checks passed: streaming exact stereo PCM and frame counts, valid little-endian RIFF sizes/format, nonzero/peak/RMS/clipping statistics, rejecting incomplete frames, explicit interrupted-file recovery, truncation of an incomplete stereo frame, rejecting malformed/empty recovery and refusing to overwrite a completed WAV.
- The generated host fixture is a one-second 997 Hz stereo tone and can be independently inspected by ffprobe. It is generated test PCM, not a phone recording.
- No UI, consent, background capture, media sharing, Android lifecycle, source-app compatibility or real-device recording has been tested.

## Real-device gate

First capture a controlled second app with capture enabled, then the same fixture with capture denied. Compare recorded PCM with that fixture and inspect for silence. Only after that test the user's intended YouTube, Spotify and browser material separately, recording phone model/OS, source version, media type and output route. Test consent denial, both Stop controls, system revocation, lock/background/resume, rotation, interruption and a new capture session. The system may end a session when it loses permission or the device locks; uninterrupted lock-screen capture is not promised.

Completed captures can later be imported into the shared RingToneMeNow audio core. This prototype intentionally validates that essential input path before the full mobile editor is ported.

## Primary references

- [Audio playback capture requirements and source restrictions](https://developer.android.com/media/platform/av-capture)
- [Media projection foreground-service requirements](https://developer.android.com/develop/background-work/services/fgs/service-types#media-projection)
- [AudioRecord playback-capture configuration](https://developer.android.com/reference/android/media/AudioRecord.Builder#setAudioPlaybackCaptureConfig(android.media.AudioPlaybackCaptureConfiguration))
- [Projection lifecycle and recovery](https://developer.android.com/media/grow/media-projection#resource_recovery)

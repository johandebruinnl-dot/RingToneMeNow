# Android other-app audio capture feasibility

Checked 2026-11-01. Recording other apps is an essential requirement. The capture-first design below now has a standalone native prototype in `Mobile/AndroidCapture`. Its debug APK compiled, signature/alignment/manifest checks passed, and 13 host WAV file-contract tests passed. A controlled second-source APK is also built. No device recording or YouTube/Spotify/browser compatibility has been tested. See [capture prototype results and device checks](Mobile-Capture-Prototype.md).

## Supported path and limits

Android 10/API 29 introduced `AudioPlaybackCapture`. A normal app can capture eligible playback using `RECORD_AUDIO`, the user's approval of the system `MediaProjection` request, and an `AudioRecord` configured with `AudioPlaybackCaptureConfiguration`. The recorder and source must belong to the same user profile. [Android audio playback capture guide](https://developer.android.com/media/platform/av-capture).

Eligibility is controlled by the source. Only `USAGE_MEDIA`, `USAGE_GAME` and `USAGE_UNKNOWN` players qualify, and the effective policy must allow capture by other apps. Source manifest, app-wide and per-player restrictions combine using the strictest policy. Sources targeting API 28 or earlier must explicitly opt in; newer sources may explicitly opt out. We therefore cannot promise to record every music/video app, protected content, calls or all device sounds. A silent capture is not proof of a recorder defect or proof of a particular restriction. [AudioPlaybackCaptureConfiguration reference](https://developer.android.com/reference/android/media/AudioPlaybackCaptureConfiguration).

## Minimal native Unity plugin spike

The standalone native recorder implements the service/file path below. The future editor integration should keep capture ownership in a small Java/Kotlin Android library, with a Unity-facing `start`, `stop` and `getStatus` bridge; that Unity bridge is not implemented yet:

1. From the visible Unity activity, check API 29+, request `RECORD_AUDIO`, and launch `MediaProjectionManager.createScreenCaptureIntent()`. A cancellation leaves capture stopped. Do not cache consent for an automatic later restart.
2. After approval, start a non-exported `PlaybackCaptureService` with the one-session result. Its manifest declares `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_MEDIA_PROJECTION` and `android:foregroundServiceType="mediaProjection"`. Promote it using `startForeground` and that type before calling `getMediaProjection`. This ordering is required for modern target SDKs. [MediaProjectionManager reference](https://developer.android.com/reference/android/media/projection/MediaProjectionManager), [foreground service type requirements](https://developer.android.com/develop/background-work/services/fgs/service-types#media-projection).
3. Register `MediaProjection.Callback.onStop`. Build the capture configuration with matching media/game/unknown usage; exclude our own UID to avoid recording preview audio. Build `AudioRecord` with that configuration, explicit PCM16/sample-rate/channel format and a checked buffer size. Do not also set a microphone `AudioSource`: combining a source with playback capture is invalid. The audio-only spike follows the documented `AudioRecord` path without adding a video encoder or virtual display. Device support and initialization still require validation. [AudioRecord.Builder reference](https://developer.android.com/reference/android/media/AudioRecord.Builder#setAudioPlaybackCaptureConfig(android.media.AudioPlaybackCaptureConfiguration)).
4. Read PCM on a native worker thread and stream it into an app-private `.recording` file; track actual frames, peak level, errors and elapsed time. Start with a bounded 30-second experiment. Finalize a WAV and atomically mark it complete before handing its path to Unity. Avoid moving PCM through per-frame JNI messages or keeping the whole recording in RAM.
5. The foreground service continues while the user switches to the source app. Unity may pause, so capture must not depend on the Unity update loop or a live C# callback. When Unity resumes, query native status and import the finished WAV into the shared audio core. Keep an explicit Stop action in the notification and in the app; use a silent notification channel.

The projection consent comes before service startup; Android 15+ also disallows starting this service type from a boot-completed receiver. Notification permission is a separate consideration on Android 13+: an app still has to supply its foreground-service notification, even though `POST_NOTIFICATIONS` is not a prerequisite for starting the service. [Foreground service types](https://developer.android.com/develop/background-work/services/fgs/service-types#media-projection), [notification permission](https://developer.android.com/develop/ui/compose/notifications/notification-permission).

## Stop, interruption and recovery

All stop paths should converge on one idempotent cleanup operation: stop/release `AudioRecord`, end the worker, finalize any valid PCM file, release the projection, remove foreground status and stop the service. A projection's `onStop` makes it invalid and requires updating the UI; do not reuse the old token. Handle system stop, another projection, permission loss, process/service death, file-write failure and the duration cap. Modern Android can terminate projection when the device locks; test the actual audio-only behavior on the target OS rather than promising lock-screen recording. On the next app launch, recover incomplete files explicitly rather than treating them as complete recordings. [Projection callback contract](https://developer.android.com/reference/android/media/projection/MediaProjection.Callback#onStop()), [media projection lifecycle](https://developer.android.com/media/grow/media-projection#resource_recovery).

## Capture-first acceptance criteria

- Record a controlled second app that explicitly allows capture; verify a real WAV with nonzero samples, expected duration/channel format and recognizable source audio after switching apps.
- Repeat with the controlled source denying capture. Report no capturable audio accurately and retain any completed recordings.
- Test the user's actual intended source apps separately; record the app/device/OS results without inferring that all apps behave alike.
- Exercise consent denial, audio-permission denial, native notification Stop, system projection Stop, interruption, lock, app background/resume, rotation and a fresh second recording requiring fresh consent.
- Pass a completed capture to `RingToneMeNow.Audio` for waveform display and loop detection. These gates precede a full mobile interface or any claim of equivalent Windows recording behavior.

The user's intended sources are YouTube, Spotify and browser playback. Their capture compatibility has not been established. The source-specific device test matrix is:

| Source | Required device test | Present result |
| --- | --- | --- |
| Controlled second app, capture enabled | Known PCM fixture continues after switching apps; recorded samples correlate with the fixture | Not tested; no Android target |
| Controlled second app, capture disabled | No prohibited source PCM is returned; the app reports no capturable audio without inventing a cause | Not tested; no Android target |
| YouTube app | Test the intended normal video and the user's actual playback mode/content | Not tested; no Android target |
| Spotify app | Test the user's intended music/podcast content and account/playback mode | Not tested; no Android target |
| Browser playback | Test the actual browser and URLs, separating ordinary web media from protected playback and calls | Not tested; no Android target |

Record Android version, phone model, source app/browser version, content type, output route, capture format, sample count, signal level and audible comparison for each run. A successful controlled fixture establishes the recorder path, not compatibility with those three sources. No source's restrictions should be bypassed or silently replaced with microphone recording.

## Local evidence

Unity 6000.6.5f1 includes AndroidPlayer, SDK platforms 34/36/37, build tools 36.0.0, NDK 27.2.12479018 and OpenJDK 17.0.18. The local API 36 `android.jar` was inspected with `javap`; it contains the documented playback-capture builder, projection manager and callback methods. Bundled adb version 37.0.1 runs successfully.

`adb devices -l` returned an empty device list. There is no bundled SDK `emulator` directory, SDK `system-images` directory or user `.android/avd` directory. No physical Android device or emulator is presently available for the acceptance tests. Since the initial audit, local debug APK building/signing and host file tests have completed. No SDK installation, device installation or actual capture was performed.

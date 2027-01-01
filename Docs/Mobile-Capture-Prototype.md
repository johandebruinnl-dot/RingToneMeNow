# Capture-first mobile prototypes

Target confirmed 2026-11-01: iPhone 16e, iOS 27.1; no Mac available. Android phone availability is unconfirmed. Recording YouTube, Spotify and browser playback is essential. The Windows editor remains Preview 0.2.5.

These small native apps establish the recording path before the full waveform editor is adapted. They do not yet contain the mobile loop editor. A successful package build or a nonzero sample counter does not establish compatibility with a named source app.

The planned editor port keeps the C# audio engine in a Unity mobile host and adapts these native recorders into platform bridges. The standalone Swift/Java probes do not directly execute the .NET library. Native capture validation and integration with the mobile editor are distinct milestones.

## iPhone/iPad

`Mobile/iOSCapture` contains a native iOS 27 ScreenCaptureKit project. It uses the system full-display picker, app-audio output, microphone capture disabled, and a 30-second test limit. Captures stay in app-private storage and can be played or shared after recording stops. Its README and build script describe the exact project, SDK and signing requirements.

The local Apple-toolchain check failed with `spawn xcrun ENOENT`. No Mac build host or cloud build account is configured, and the user has no Mac. Consequently the iPhone source has not been compiled with the iOS SDK, installed or tested on the phone. A cloud Mac running Xcode 27 or later, plus Apple signing that permits the screen-recording entitlement, is the next external dependency. No source has been uploaded and no paid service has been created.

Apple's sample supplies the `com.apple.developer.screen-recording` entitlement and `screen-capture` background mode. They still need validation against the actual signing profile. Capture from YouTube, Spotify and the intended browser/content remains a physical-device gate. [Apple's iOS capture sample](https://developer.apple.com/documentation/screencapturekit/capturing-screen-content-on-ios), [downloadable sample project](https://docs-assets.developer.apple.com/published/91f0562d72a9/CapturingScreenContentInIOS.zip).

Before a signed prototype is available, the phone's built-in Screen Recording with its microphone off can provide a preliminary source-compatibility check. Try a short clip from each source and listen to the recording. That checks the system recorder, not this project's code, entitlement or background behavior. Apple notes that some apps disallow audio or video capture. [Apple screen-recording instructions](https://support.apple.com/en-ie/102653).

## Android

`Mobile/AndroidCapture` is a native Android 10+ recorder prototype. Its foreground service owns approved app-playback capture while the user switches apps. It streams PCM16 WAV to private storage, excludes its own UID, omits microphone input, reports levels and sample counts, and stops after 30 seconds. Recordings can be explicitly played or shared; interrupted files have a recovery action.

The source selector is a **test label**. It does not restrict capture to that app. Android's source-app policies determine eligible audio. A silent file may reflect silence, the selected content or capture restrictions; the app must not invent a cause or substitute microphone recording. [Android capture requirements](https://developer.android.com/media/platform/av-capture).

`Mobile/CaptureFixtureAndroid` is a second offline app that generates a repeating 997 Hz / silence / 1499 Hz / silence pattern. It offers separate capture-allowed and capture-blocked playback modes, with identical generated audio. Both prototypes are debug-signed development artifacts, not store releases.

### Controlled device checks

1. Install the two Android development APKs on the test phone. No device installation is performed by this workspace.
2. Stop other media for the controlled test. In the recorder, choose the fixture label, start a session, and approve the Android audio/capture prompts yourself.
3. Switch to Capture Test Source and tap **Play test — capture allowed**. Let the recorder's 30-second cap end the capture, or use its Stop action. Stop fixture playback.
4. Return to the recorder, inspect duration and levels, then play the WAV. Confirm the generated tone/silence pattern is present. A completed non-silent WAV is required; the build report alone is insufficient.
5. Start a fresh approved session and repeat using **capture blocked**. Confirm the fixture remains audible on the phone while its prohibited audio is absent from the recorded file. Do not run other sources during this comparison.
6. Test consent cancellation, permission denial, native notification Stop, system capture Stop, background/resume, interrupted-file recovery and a second recording. Fresh sessions require fresh system consent.

### Intended-source checks

Test these separately on each platform, using the user's actual account, content and output route:

| Source | iPhone 16e / iOS 27.1 | Android model / version |
| --- | --- | --- |
| YouTube | Not tested | Not tested; no connected device |
| Spotify | Not tested | Not tested; no connected device |
| Browser playback | Not tested | Not tested; no connected device |

Record source app/browser version, content type, elapsed time, actual audio frames, nonzero samples/levels, audible source comparison, stop reason and recovery result. Keep success, silence and errors distinct. Eligible app playback may still vary by content or account; one successful source does not establish the others.

## Results and delivery

Build/signature checks, host file-contract tests and source-project checks are recorded separately from device results in `TestResults/MobileCapture`. Completed delivery artifacts belong in `Builds/MobileCapture`. No actual capture result is claimed until a physical-device run is recorded above.

# Controlled Android capture source

This is a separate offline test app, not the ringtone editor. It plays a deterministic 44.1 kHz mono two-second pattern: 997 Hz tone, silence, 1499 Hz tone, silence. Both tones have 20 ms fades. Playback starts only when a person taps a Play button and stops automatically after 45 seconds.

The **capture allowed** and **capture blocked** buttons recreate the player with the corresponding `AudioAttributes` capture policy. Use the companion recording prototype to record each policy in separate, user-approved capture sessions. Compare captured samples and listen after capture stops. The fixture never requests microphone or network access.

Successful capture of this source proves the basic recorder path. It does not prove capture of YouTube, Spotify or browser playback. These remain physical-device acceptance tests. Neither this fixture nor the recorder should substitute microphone recording when app audio is blocked.

Build using the local SDK pipeline supplied with the recorder:

```powershell
& .\Mobile\AndroidCapture\Build.ps1 -ProjectRoot .\Mobile\CaptureFixtureAndroid -OutputApk .\Mobile\CaptureFixtureAndroid\out\CaptureTestSource-debug.apk
```

Build/signature results and device results are reported separately. No device result is implied by a successful build. This fixture is not automatically installed or played.

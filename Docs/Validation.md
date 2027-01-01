# Validation record

This record distinguishes available tooling from completed runtime validation. The implementation date is 28 October 2026.

## Environment inspected

- Unity editor: `C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe`.
- Unity modules: Windows standalone, Android, and WebGL. Android SDK platforms include 34, 36, and 37.0; SDK, NDK, and OpenJDK folders are installed.
- .NET SDK: 8.0.427.
- Windows installer compiler: Inno Setup 6.7.0.
- iOS module: not installed. No iPhone build or signing validation has been performed.
- Unity Personal entitlement initialized successfully and the Windows player build completed. A cached-token warning during license refresh did not prevent the valid local entitlement from working.

## Fixtures and scripts

All PowerShell tooling scripts were parsed with the PowerShell language parser without errors. Generated WAVs use standard-library Python; real MP3 and H.264/AAC MP4 files use FFmpeg 9.0.2. The compressed fixtures and corrupt-media cases are listed in [Fixtures.md](Fixtures.md).

## Completed Windows build

Unity 6000.6.5f1 produced a standalone Windows x64 player using its Mono backend. The final build logged `RINGTONE_BUILD_OK` and exited with code 0. Runtime C# compilation completed without warnings or errors. The reproducible build script uses the tested `-job-worker-count 2` setting.

The first cold build stalled in the native build backend; it was stopped and its log preserved as `TestResults\build-first-attempt.log`. A fresh batch invocation completed. No manual changes to license, authentication, or Unity installation files were needed.

The per-user Windows installer compiled successfully with Inno Setup 6.7.0 to `Builds\Installer\RingToneMeNowSetup.exe`. Installation and interactive UI checks are recorded below. The final installer refresh exited with code 0, and the installed `Assembly-CSharp.dll` SHA-256 matches the current build exactly. The app was reopened in a normal visible window.

The dependency-free analysis suite passed all 31 checks, including 90/120/137 BPM recovery, an irregular intro, stereo phase/right-channel cases, noise/silence rejection, crossfade frame counts, and PCM16 WAV layout. The import header preflight suite passed all 13 checks. These checks are separate from actual decoder and capture tests.

## Actual system playback capture

The standalone .NET native-capture runner passed all 15 checks. See `TestResults\capture-tests.json`. It verified PCM16/float32/extensible PCM24 conversion, silent-packet handling, native capture, distinct 440 Hz left / 880 Hz right markers through actual Windows output, clock alignment, silence reporting, and prompt disposal.

The final built Unity player also passed its capture integration test. It captured the **Speakers (Realtek(R) Audio)** endpoint through WASAPI loopback while a separate WinMM helper played generated markers and music. The Unity capture path did not replace the recording with the fixture file's samples. See `TestResults\capture-smoke.json` and `TestResults\capture-smoke.log`.

- Captured music: 48 kHz stereo, 16.41 seconds, nonzero energy in both channels, six detected loop candidates.
- Markers: 440 Hz on the left and 880 Hz on the right, with negligible opposite-channel marker energy.
- Idle output: correctly reported as silent; stopping completed in approximately 73 ms.
- Loop preview: `AudioSource.loop` wrapped while the actual audio DSP produced 343 non-silent blocks.
- WAV export and reimport: passed against the rendered PCM.

Artifacts: `TestResults\captured-recording.wav` contains the captured output; `TestResults\captured-loop.wav` contains the detected and rendered loop.

## Local-file decoding

The initial actual-player run verified MP3/WAV import, Unicode paths, MP4 extraction, repeated audio preview, export/reimport, cancellation, silence/noise behavior, and invalid-media rejection. Its only failed assertion was the known MP4 duration. The initial fixture also had 16.48 seconds of video around a 16-second audio source, so the generator was corrected to encode an explicit 16-second MP4 and independently checked with ffprobe. This removed a fixture ambiguity but did not resolve the decoder mismatch described below. The first report and log are preserved as `TestResults\player-smoke-first-run.json` and `TestResults\player-smoke-first-run.log`.

The corrected-fixture full player run passed the other 16 checks, but MP4 timing still failed: an independently verified 16.000-second H.264/AAC source yielded approximately 16.53 seconds of decoded audio. It contained nonzero audio, produced six loop candidates, and passed WAV export/reimport. Those successes do not establish source timing or pitch fidelity. The overall codec smoke test remains failed, and the limitation is open.

An isolated silent diagnostic run wrote the full provider PCM to `TestResults\MP4Diagnostic\decoded-known-loop-120bpm.mp4.wav`. Comparison with a canonical FFmpeg decode found active audio at the end rather than removable silent padding. Full-rate waveform correlations were low, and a first-beat frequency comparison suggested a possible timing/pitch distortion. That is an inference; its exact cause has not been established. The app does not blindly crop or rescale this data to hide the mismatch. The diagnostic report is `TestResults\MP4Diagnostic\pcm-analysis.json`.

The per-user installer was installed successfully with exit code 0. The installed native window was inspected through computer use: panels and labels were readable, Start recording selected the Realtek playback endpoint and displayed its timer/meter state, Stop remained available while import controls were disabled, and stopping without active playback returned to an enabled Start button with a clear no-playback warning. It did not hang or fabricate analysis results. No additional audible playback was used for this UI check.

The UI inspection used the first installed capture build. The latest installer was then repackaged from the current successful build; capture behavior is unchanged apart from review-clip failure cleanup and diagnostic logging. The primary workflow's capture, loop detection, repeated preview, and WAV export passed the actual built-player integration test. MP3/WAV import is also qualified by the codec checks above. The complete review/play/export sequence was not manually repeated after the automated audio tests.

## Platform limits

Windows native system playback capture and the Windows Unity player are tested. Android and iPhone builds, mobile pickers, and mobile system-audio capture are not implemented or qualified in this increment. Windows device switching is detected and terminates the recording with an actionable message; no automated device-switch or surround-hardware test was performed. Output-device and codec behavior can differ on other machines.

Only PCM16 WAV output is implemented and verified. Phone ringtone selection/installation, AAC/M4R output, and gapless playback by a phone's ringtone player have not been implemented or verified.

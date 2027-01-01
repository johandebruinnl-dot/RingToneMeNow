# Windows Preview 0.2.2

Qualified on 1 November 2026. Preview 0.2.2 is installed; its managed assembly matches the final build payload. The build is `Builds/Windows-v0.2.2-preview/RingToneMeNowPreview.exe` and the installer is `Builds/Installer/RingToneMeNowPreview022Setup.exe`. The installed app restored the 189.02-second recording, six loop ideas and saved manual selection. The original WAV hash is unchanged. The installed export-folder button and normal Desktop launch both passed their final checks. The legacy 0.1 app and existing audio files remain separate.

Use **RingToneMeNow Preview** on the Desktop to open the installed app with its configured existing data directory. This entry point was launched through Windows Explorer, outside Codex, and loaded the existing recording history.

Build the current Preview with `Tools\Build-Preview.ps1`, then run its silent integration checks with `Tools\Test-Preview.ps1`. Both default to 0.2.2 and also accept `-Version 0.2` or `-Version 0.2.1`. The build log is `TestResults/build-preview.log`; the current integration report is `TestResults/Update-v0.2.2/update-smoke.json`. These commands build and test local files; they do not install the update.

The build script was revised to wait for the actual Unity process and check its exit code, matching success marker and output file. This avoids the former process-tree wait remaining blocked by Unity's licensing service after a successful Unity exit. The revised script passed PowerShell parser validation; a complete new build through that revised wrapper has not been rerun. The final Unity build itself completed successfully before the former wrapper was interrupted after build, test and installation had finished.

## Changes

- **Open exports folder** resolves the directory's physical Windows location before passing it to Explorer, then waits for shell activation to complete before its helper thread exits. Native results and failures are logged for diagnosis.
- **Open audio file… (Browse)** uses the native Windows file dialog asynchronously. Cancelling retains the loaded recording and current loop selection.
- **Save full recording MP3** encodes the complete source, independently of the short loop renderer. Full recordings support up to ten minutes; ringtone excerpts retain the separate 29-second limit. Completed captures keep their full WAV backup and saved session.
- Full-recording format and MP3 quality controls are visible before capture. Export buttons say that they save to the PC; a phone transfer is a separate step.
- Full-recording exports are associated with their source recording, so switching sessions or closing a recording review cannot expose another recording's saved MP3.
- Normal launches accept `--data-directory` with a complete path to the existing data directory. Session history can resolve saved source paths through one explicitly configured root alias, bounded to that directory; it does not search for matching filenames or move the recording files. The Desktop shortcut uses the stable data-directory configuration and passed testing outside Codex.

## Verified behavior

An isolated build loaded the saved 189.02-second recording and produced six loop ideas. The app saved a short WAV; pressing **Open exports folder** opened File Explorer at its workspace test destination. The log recorded successful synchronous shell activation in approximately 290 ms. This test did not cover the installed AppData destination. Evidence: `TestResults/Resume-20261101/ui.log` and `ui-validation.json`.

The installed destination exposed a second, confirmed problem: Windows virtualizes AppData for processes launched by the packaged Codex host. The app could access its logical `AppData\LocalLow` path, while an external Explorer window reported that location unavailable. The files actually reside under the Codex package's `LocalCache\LocalLow` directory. The new helper uses `GetFinalPathNameByHandle` to resolve this physical path before `ShellExecuteEx`; it does not hardcode a package identity or move the files. In the final installed build, **Open exports folder** resolved the logical AppData location and opened the physical folder with seven files and no Windows error; the log recorded 137 ms. Twelve focused native checks also passed.

The app's **Save full recording MP3** button saved the entire 189.02-second source at 48 kHz, stereo, 192 kbps. Independent FFmpeg decoding returned exactly 189.02 seconds. This checks the complete saved file rather than relying on the button label or container extension. Browse cancellation returned to the same loaded recording and selected range. These checks ran in isolated app state and did not overwrite the original recording or user export preferences.

The final source, including bounded source-root aliases, passed 47 session checks, twelve native folder checks, seven preservation checks in the actual Unity player, and 25 built-player integration checks.

The Desktop shortcut was then launched by Windows Explorer outside Codex. The normal app, without an isolated-test label, loaded the original recording from Recent recordings / sessions: 189.02 seconds, six ideas, start frame 1,324,467, end frame 2,437,013, and crossfade enabled. Its session kept the same ID and now records the physical source path; the source WAV hash is unchanged. Saving the selected loop produced a 23.166042-second, 48 kHz stereo, 192 kbps MP3 of 557,568 bytes. **Open exports folder** then showed nine files. Evidence: `TestResults/Resume-20261101/installed-validation.json`.

## Remaining limits

The separate 75-second synthetic MP3 smoke fixture independently decodes to exactly 75 seconds, but Unity's own compressed-audio reimport reports 75.6 seconds. The encoder file passes its independent validation; that does not turn the Unity roundtrip failure into a pass. A maximum-length MP3 reimport may also reach the import duration guard because Unity reports a longer decoded duration. The cause of that surplus remains unresolved. Reports: `TestResults/FullRecordingRelease/full-recording-smoke.json` and `independent-mp3-report.json`.

MP4 timing remains experimental: the existing 16-second fixture produced approximately 16.53 seconds of non-silent PCM. WAV/MP3 and Windows playback capture are the qualified alternatives.

The configured Desktop shortcut is the qualified entry point for the existing recording/history directory. Unconfigured direct-executable launches are not covered by this verification. No recording files were migrated.

No successful iPhone import, ringtone registration, selection for calls, or gapless phone playback has been verified. The Windows originals remain intact; the failed phone copies need a fresh, verified transfer before GarageBand testing. See [the current iPhone handoff status](iPhone-Handoff.md).

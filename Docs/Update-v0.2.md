# Windows preview 0.2 — staged update

Historical validation record from 28 October 2026. Preview 0.2 was subsequently installed. For the current pending update and its qualification, see [Preview 0.2.2](Update-v0.2.2.md); statements below about installation and phone setup describe the earlier checkpoint.

This update is built separately as `Builds/Windows-v0.2-preview/RingToneMeNowPreview.exe`. Its product name, data folder, installer identity, executable, and install directory differ from the installed version 0.1. The old app, its running process, the old installer, and its existing exports have not been replaced.

The separate installer is `Builds/Installer/RingToneMeNowPreviewSetup.exe` (28,119,148 bytes). Inno Setup compilation completed with exit code 0; the original `RingToneMeNowSetup.exe` remains unchanged. The preview installer has not been applied. `Tools/Test-Preview.ps1` reproduces the silent built-player checks; add `-OpenFolder` only when the Explorer handoff is wanted.

## Recovery of the earlier recording

Version 0.1 kept capture PCM and loop ideas in memory. Choosing its generated demo replaced the active source without a recoverable session history. Read-only inspection of the app data, its log, and app-specific cache found no complete saved capture or six-idea session. No process-memory recovery is claimed or attempted.

Two existing exported excerpts are intact in `C:\Users\admin\AppData\LocalLow\RingToneMeNow\RingToneMeNow\Exports`. Backup copies and the original timestamp sidecars are in `Recovery/2026-10-28-surviving-exports`. They contain 8.858 and 17.729 seconds of audio respectively, not the complete earlier 60-second recording. They can be imported as ordinary WAV audio. Do not describe those excerpts as restoring the missing source or its complete six-idea session.

## Recording and session retention

- Five minutes is selected by default; one- and ten-minute options are available before Start.
- Elapsed and remaining time, the selected automatic stop time, output device, and signal level are visible. Reaching the limit stops recording and opens review; it does not close the app.
- Captured audio is the mix on the Windows playback output. Spoken chat replies and other apps can be included. This may affect analysis; it is not an established explanation for the missing first track's result.
- Completed captures and imported sources are saved as full PCM16 WAVs, separately from short ringtone exports. Sessions retain candidate ranges, confidence/method information, the chosen idea or manual range, seam setting, and source information.
- Recent recordings / sessions restores saved audio and edits. Switching sources saves the current session first. No demo button remains in the normal UI.
- Loop exports remain limited to 29 seconds. This is independent of recording duration.

## Analysis

The old global periodicity gate could reject quiet, soft-onset, or changing-tempo music before ranking any phrase. The new detector normalizes analysis features, evaluates global and local pulse hypotheses and harmonic context, and can offer explicitly tentative harmonic-texture suggestions. Musical confidence is separate from the sample seam score. It is a heuristic, not a guarantee that every source has a useful loop.

The previous failure is source-dependent: the user's second piece already produced six ideas in 0.1. The missing rejected source is unavailable for exact diagnosis. New representative quiet and drifting arrangements that failed the old detector now produce suggestions. Silence, white/colored noise, speech-like input, one-off sounds, and steady tones retain negative coverage. A manual range is clearly labeled and can be moved by clicking the waveform.

## Exports and quality

Export folder settings includes a native Browse control, a writable-folder check, and a remembered path. The destination is visible in the main window; successful saves show the complete file path. Changing the preference does not move earlier files. Open folder passes a filesystem path to the Windows shell, rather than a file URL.

Single and Save all exports share the same rendered PCM and seam setting. Save all writes separate numbered idea files and a human-readable timestamp summary. It preserves the current idea and manual edits, generates distinct filenames, reports the number actually saved, and lists partial failures.

WAV output is PCM16 with the actual sample rate/channel count. MP3 output uses the bundled, replaceable LAME 3.100 encoder at Low 128, Medium 192, or Best 320 kbps. The preference is remembered and is applied to single and batch MP3 exports. The full matching LAME source, licenses, hashes, and rebuild information are bundled in `Assets/StreamingAssets/Encoder`; no online converter or FFmpeg runtime is required.

Audio info distinguishes imported MP3 CBR/average VBR metadata, WAV PCM data rate, and unknown original encoding for Windows playback captures. The capture PCM rate does not reveal the original stream bitrate. Export bitrate controls compression, not volume, and cannot restore source detail. The optional encoded MP3 audition decodes the chosen result on this PC. Phone audibility and gapless playback are not verified.

## Safe handoff

Keep version 0.1 open until any work still needed there has been exported. The preview can be inspected separately and does not migrate unsaved memory from the old app. The preview installer uses a different identity and destination; it has not been applied automatically. Existing exported files remain at their original paths.

iPhone USB recognition and the supported Apple Devices / GarageBand route are documented separately in [iPhone-Handoff.md](iPhone-Handoff.md). No audio has been copied to the phone and no ringtone has been registered or selected.

## Focused validation

Silent .NET suites: 54 core checks, 14 configurable-capture checks, 15 import preflight checks, 34 native MP3 checks, 30 export workflow checks, 24 source metadata checks, and 33 session-history checks passed. Actual Unity preview build, native encoder/decoder, folder chooser, and Windows shell results are recorded after execution below. No new audible test or interaction with the live 0.1 app is required.

The separate Unity 6000.6.5f1 Windows/Mono preview build completed successfully. Its silent built-player test passed all 26 integration checks, including the five-/ten-minute capture configuration (without opening an endpoint), complete source/session reopening after switching to another source, native LAME 128/192/320 encoding, Unity sample-access decoding, six WAV and six MP3 batch files, timestamp summaries, and the actual chosen export folder. Report: `TestResults/Update-v0.2/update-smoke.json`.

The native Browse dialog was exercised in that preview player, selected a directory containing spaces and ünicode, checked write access, persisted the setting, and opened the same path in Explorer. The Explorer window title and the native dialog address showed the intended directory. Report: `TestResults/Update-v0.2/folder-picker.json`. The empty preview UI was also inspected: five minutes was selected, automatic stopping and the separate 29-second excerpt limit were visible, destination settings/history/format controls were present, and no generated-demo button remained. Only the empty preview window was then closed. The running 0.1 app was not selected or closed.

Independent metadata-aware MP3 decoding recovered the intended durations and channels; encoding quality tests included non-silent signal and seam bounds. Unity's own MP3 decoder exposed approximately 0.124–0.284 seconds of additional decoder duration in the built-player checks. The exported LAME metadata and independent decode remain the timing reference; the PC audition and a phone ringtone player cannot be assumed gapless. The pre-existing MP4 timing limitation is not fixed by this update.

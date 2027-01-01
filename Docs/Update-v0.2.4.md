# Windows Preview 0.2.4 — waveform selection

Preview 0.2.4 is installed and verified. It passed selection-model, general integration, recovery and actual mouse-interaction checks, and the installed app matches the tested assembly. The build is `Builds/Windows-v0.2.4-preview/RingToneMeNowPreview.exe`; its installer is `Builds/Installer/RingToneMeNowPreview024Setup.exe`.

## Selection controls

The waveform update adds visible start and end handles. Drag either edge to resize the loop while keeping its other edge fixed. Drag inside an existing selection to move the range without changing its length. Drag across empty waveform space to create a manual range; dragging from right to left is supported as well.

The selection stays within the source, with a minimum quarter second (or the whole source when shorter) and a maximum of 29 seconds. Start and End time fields follow the waveform selection. Manual edits use the existing session retention and export paths; changing the selection does not modify the original recording.

The actual app checks below cover mouse capture, scaled-window coordinates, edge clamps, time-field synchronization and session retention. The original time fields and sliders remain available for precise adjustments.

## Build and validation

`Tools\Build-Preview.ps1` and `Tools\Test-Preview.ps1` default to 0.2.4. Earlier targets remain available through `-Version 0.2`, `0.2.1`, `0.2.2` or `0.2.3`. The build method is `RingToneMeNow.Editor.BuildApp.BuildWaveformRelease`; its success marker is `RINGTONE_WAVEFORM_RELEASE_BUILD_OK`. Both PowerShell wrappers wait for the actual child process and inspect its exit code, rather than waiting for a licensing-service descendant.

The installer keeps the Preview application identity and current per-user destination. Its final package was applied successfully and the installed assembly matches the tested build. The configured Desktop shortcut and explicit data-directory arguments remain intact. The installed app restored the current recording and saved selection on launch.

The AAC encoder is unchanged. `Tools\Test-Aac-Preview.ps1` remains the dedicated 0.2.3 AAC qualification command; it is not silently redirected to a different player by this waveform update. The existing WAV, MP3, M4A and M4R export controls remain part of the app.

## Qualification

The final Unity build includes left-button gesture gating and explicit first/last-frame clamps for handles grabbed slightly off center. The selection model passed 26 checks. This payload passed 25 integration checks and seven checks exercising the actual import/save coroutines, including preservation of the original source and manual edits after a failed replacement backup. These headless checks use only their explicit test directories and do not play audio or open a capture endpoint.

Evidence: `TestResults/Update-v0.2.4/update-smoke.json`, `TestResults/WaveformRelease/preservation-final/import-preservation-smoke.json` and `TestResults/WaveformRelease/release-checks.json`. The final tested and installed managed assembly SHA256 is `9BA9F22C121BFDB220E074B91D2EE9E34FF948573E4344489309364A1BFAB471`.

Fifteen actual computer-use checks covered independent start/end grips, body movement with fixed length, forward and reverse selection, a 29-second maximum, the quarter-second minimum, overlapping grips, releasing outside the waveform, exact first and final source frames, live time fields and saved-session reopening. They ran with restored and maximized windows (1,068 × 732 and 1,707 × 1,019). The boundary fix was retested with an off-center grip and reached frame 0 and frame 2,707,200 exactly.

A WAV export contained 723,394 frames: the 723,970 selected source frames less the enabled 576-frame overlap. Its 15.070708-second duration matched that rendered selection. A later manual range from frame 2,051,366 to 2,707,200 was saved and reopened with its seam setting and all six loop ideas. The 56.4-second original source's SHA256 remained `DEDD58206337951B2954E81BDD641EB38A0DECE80A0D35DFC6873C0BCD3AEB4A`. These were isolated UI tests; the separate current user session was preserved for restoration after installation. Evidence: `TestResults/WaveformRelease/ui-checks.json`.

The installed Preview 0.2.4 was visibly verified with the current 56.4-second source, all six ideas and the new waveform grips. It restored the saved frame range 63,934–371,134 on launch. The user then began editing the range with the mouse; those later changes are their live edits. The original source hash remained unchanged. Installation and restoration evidence: `TestResults/WaveformRelease/installed-checks.json`.

The final installer is 28,138,312 bytes with SHA256 `08808EBFFEA796C01C050CCA61666C5D77526D366EB48EB9EFEF1D707C23D6E4`.

Existing codec and phone limitations are unchanged: AAC frame padding, Unity's MP3 reimport duration discrepancy, experimental MP4 timing and unverified iPhone registration remain documented in [0.2.3](Update-v0.2.3.md).

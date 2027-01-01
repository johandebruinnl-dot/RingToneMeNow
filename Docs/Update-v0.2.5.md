# Windows Preview 0.2.5 — waveform zoom and selected-region detection

Preview 0.2.5 is installed and verified. It passed focused logic, general integration, source-preservation and actual mouse checks, and its installed assembly matches the tested build. The build is `Builds/Windows-v0.2.5-preview/RingToneMeNowPreview.exe`; its installer is `Builds/Installer/RingToneMeNowPreview025Setup.exe`.

## Zoom and selection search

Use the mouse wheel over the waveform to zoom around the pointer, or the **−** and **+** buttons to zoom around the center of the view. **Fit selection** fills the view with the current range, and **Show all** returns to the full recording. Shift plus wheel and the scrollbar move the visible view. The view can reach 64 source frames (or the whole source when shorter); it renders actual signed samples at close zoom and cached exact min/max envelopes at wider views.

The existing draggable boundaries remain absolute source positions while the visible view changes. Use **New range**, then drag across the waveform to select inside a view already filled by the old range; Ctrl plus drag also creates a new range. Otherwise, drag the grips to trim or the highlight to move the existing selection. The editable time fields show six decimal places for fine adjustments.

Create or adjust a manual range, then click **Find loops in selection**. The detector analyzes only that source region and returns candidates using absolute source times, within its saved boundaries. **Find loops in full recording** remains available to search the full source again.

Zooming does not change the selected range. A search that finds no musical idea leaves the manual range available to preview and export. Canceling a search retains the previous range and ideas. The detector remains a heuristic: a short, silent or unsuitable selection may yield no suggestion. The full original recording is retained.

## Build and validation

`Tools\Build-Preview.ps1` and `Tools\Test-Preview.ps1` now default to 0.2.5. Earlier build targets remain available through `-Version 0.2`, `0.2.1`, `0.2.2`, `0.2.3` or `0.2.4`. The build method is `RingToneMeNow.Editor.BuildApp.BuildZoomRelease`; its success marker is `RINGTONE_ZOOM_RELEASE_BUILD_OK`. Both wrappers wait for the actual child process and inspect its exit code.

The installer retains the existing Preview application identity and per-user destination. The final package applied successfully with exit code 0, and its installed assembly matches the tested payload. The configured Desktop shortcut and explicit data-directory arguments remain intact. The current recording and latest live selection were captured before updating and restored in the installed app.

## Qualification

The final build passed 25 general integration checks and seven checks exercising the actual import/save coroutines. Focused tests passed 25 selected-region analysis checks, 21 viewport checks and 11 peak-envelope checks, alongside 54 core and 54 session checks. The envelope checks include 1,500 random eight-channel source ranges, exact extrema at cached-block edges and no per-query managed allocations. No headless test opens a capture endpoint or plays audio.

Evidence: `TestResults/RangeAnalysis/report.json`, `TestResults/WaveformViewport/report.json`, `TestResults/ZoomPeaks/report.json`, `TestResults/Update-v0.2.5/update-smoke.json`, `TestResults/ZoomRelease/preservation-final/import-preservation-smoke.json` and `TestResults/ZoomRelease/release-checks.json`. The tested managed assembly SHA256 is `468042C1BAB73B457C244D0F25A4B43E6AB04348C792BA39FC01EE0D5032AF99`.

Fifteen actual mouse/app checks passed on the final build. They covered Fit selection, center and pointer-anchored zoom, proportional scrollbar paging, drawing a New range inside a filled zoom view, absolute source times, scoped detection, deep zoom, precise grip and time-field edits, short-selection behavior, full-source detection, exports and saved-session reopening. A manual range from frame 1,443,959 to 2,063,709 produced three ideas, all strictly inside those bounds. The scoped ideas and chosen range survived reopening.

The deepest view displayed 64 actual source frames (1.333333 ms at 48 kHz), and a grip drag moved a boundary by nine frames. Applying six-decimal time fields preserved the exact edited source frames. A too-short search left the manual range intact and gave 4.5-second guidance; full-source detection restored all six global ideas. The detected-loop WAV exported 306,624 frames, exactly 6.388 seconds, and the original source SHA256 remained unchanged. Evidence: `TestResults/ZoomRelease/ui-checks.json`.

The final installer is 28,143,123 bytes with SHA256 `BC0D36C1BD1CB21CCB75E0591B41CF8A4C67C41E4A90603120C2F0348DD39980`.

The installed app was visually verified as Preview 0.2.5 with the current 56.4-second recording, its original range from frame 1,384,329 to 2,134,327 (28.840188–44.465146 seconds), all six original ideas, and the zoom, New range and selected-region search controls. The source hash and Desktop shortcut were unchanged. Evidence: `TestResults/ZoomRelease/installed-checks.json`.

The WAV, MP3, M4A and M4R export formats remain available. Existing codec and iPhone limitations are unchanged; see [0.2.3](Update-v0.2.3.md). The previously qualified mouse-selection behavior is documented in [0.2.4](Update-v0.2.4.md).

# Windows Preview 0.2.3 — M4A and M4R conversion

Preview 0.2.3 was installed and qualified on 1 November 2026. The installed managed assembly matches the final build payload. The configured **RingToneMeNow Preview** Desktop shortcut and the existing recording/session directory are preserved. The original 189.02-second WAV, six ideas, manual selection and source hash remain intact.

## Conversion

Import an MP3 or WAV and select **M4A** or **M4R** in the format grid. Use **Convert whole file to M4A/M4R** to convert the complete imported file; this action uses the original decoded audio, with no loop selection or seam crossfade. Whole M4A conversion supports up to ten minutes. Whole M4R conversion is available only when the source is at most 29 seconds; longer sources show **Whole M4R needs <=29s**, while the selected-loop M4R save remains available.

For a ringtone excerpt, choose or edit a loop and use **Save M4A/M4R to PC** instead. That action saves only the selected range and applies its seam setting. Both formats contain actual AAC-LC audio in an MPEG-4 audio container; changing an MP3 filename to `.m4r` is not used as conversion. M4R identifies the ringtone version of that AAC container. The output uses the built-in Windows Media Foundation encoder, with no online service or runtime FFmpeg requirement.

Selected loops and Save all ideas support WAV, MP3, M4A and M4R. AAC is encoded at 192 kbps. Existing MP3 quality choices remain separate. Complete recordings can be saved as M4A, independently of the short-loop renderer. Full M4A recordings retain the ten-minute recording limit; M4R remains limited to ringtone excerpts of up to 29 seconds. The original source and its recovery WAV/session remain intact, and new outputs do not overwrite existing files.

Saving M4R creates a ringtone file on Windows. It does not transfer that file to an iPhone, register a system ringtone or select it for calls. The direct phone handoff remains a separate qualification step described in [iPhone handoff status](iPhone-Handoff.md).

## Build and validation

Build with `Tools\Build-Preview.ps1` (default 0.2.3), then run `Tools\Test-Preview.ps1` for the existing integration checks. The new build is `Builds\Windows-v0.2.3-preview\RingToneMeNowPreview.exe`; its installer is `Builds\Installer\RingToneMeNowPreview023Setup.exe`. The installer updates the existing Preview destination and preserves the configured Desktop entry point and existing audio/data directory.

Run the standalone native AAC checks with `dotnet run --project Tests/AacTests -- D:\RingToneMeNow`. Run the actual Unity player phase plus independent validation with `Tools\Test-Aac-Preview.ps1`; pass `-PythonPath` if Python is installed at a different path. The player uses only generated WAV/MP3 fixtures in an explicitly supplied test directory and never starts audio playback or capture.

The actual-player smoke writes `TestResults/AAC-v0.2.3/aac-release-smoke.json`. It covers mono 44.1 kHz and stereo 48 kHz M4A/M4R output, a full 75-second M4A, actual WAV import, actual MP3 import followed by selection and conversion, existing-file preservation and the M4R duration guard. Its native completion report is not sufficient evidence of codec correctness. `Tests/AacTests/VerifyPlayerExport.py` uses development FFmpeg/ffprobe to independently check these exact files for AAC-LC in an MP4 container, rate/channels, finite non-silent left/right marker signals and duration surplus bounded to three AAC frames. It writes `independent-aac-report.json` and reports the measured frame surplus instead of claiming exact gapless output.

## Verified results

The native encoder passed 44 standalone checks. The export workflow passed 46 checks, including a complete 23.25-second M4R distinct from its approximately eight-second analysis idea and a complete 241-second M4A. General built-player integration passed 25 checks.

The final Unity player passed 13 native-phase checks and created nine output files. Independent validation passed 46 checks on those exact files: AAC-LC in an MP4 audio container, nominal bitrate, rate/channels, finite non-silent marker signals and duration surplus bounded to three AAC frames. Reports: `TestResults/AAC-v0.2.3/aac-release-smoke.json` and `independent-aac-report.json`. Development FFmpeg was used only for independent validation, not by the app's encoder.

The isolated app UI converted a complete 23.166-second WAV to M4A and M4R. Both containers measured 23.167979 seconds. Saving its selected shorter M4R loop produced a 4.437333-second file instead, confirming that the whole-file button does not silently export the analyzed selection. Evidence: `TestResults/AacRelease/ui-validation.json`.

The installed app converted the complete 189.02-second recording to M4A: AAC-LC, 48 kHz stereo, approximately 192 kbps, a 189.034646-second container and 4,573,467 bytes. Its selected-loop M4R measured 23.167979 seconds with AAC-LC, 48 kHz stereo, approximately 192 kbps and 561,356 bytes. Whole-file M4R was correctly disabled for the overlong source while the shorter selected-loop M4R save remained available.

The original session retains six ideas, the manual range from 27.5930625 to 50.77110417 seconds and its 12 ms seam overlap. The original WAV SHA256 remains `B6059B3CE7EE6BBA6193A792B4B36046DF47617F8EF2454CCC9B8738230207CD`. The installed managed assembly SHA256 is `9A7C041A19E34A900CA68F2E8E0DC91D050B696C5CCDDA3896B32FA9E85BFAD0`, matching the qualified build.

## Remaining limits

AAC frames can add encoder delay/padding; neither file validation nor PC preview establishes gapless playback on an iPhone. The earlier Unity MP3 reimport duration discrepancy and experimental MP4 timing are not fixed by adding AAC export. See the [0.2.2 qualification](Update-v0.2.2.md) and [MP3 reimport investigation](MP3-Reimport-Investigation.md).

MP3 and WAV are the supported input paths for this conversion feature. M4A input/reimport was not added or qualified. No phone was written to, and ringtone import, registration and selection on the iPhone remain unverified.

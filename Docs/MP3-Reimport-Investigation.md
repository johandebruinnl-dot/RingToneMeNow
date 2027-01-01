# Unity MP3 reimport timing investigation

Read-only investigation on 1 November 2026. No decoder or release behavior was changed. This remains a known limitation of Preview 0.2.2.

## Established evidence

The exact Unity-generated test file is `TestResults/FullRecordingRelease/Full 75-second capture_FullRecording_20261028_214339_ec608341.mp3` (SHA-256 `3fe9a4aefa64e2a13858f63381ba686b43719d7a052b643dd7c71b130ca7e3f9`). The source fixture is 75 seconds of stereo PCM at 16 kHz, with 440 Hz left and 880 Hz right markers. LAME resamples this export to 48 kHz, 192 kbps stereo.

| Measurement | Result |
| --- | --- |
| File bytes | 1,801,152 |
| Complete MPEG frames, including the initial Info frame | 3,127 |
| Duration represented by that entire frame chain | 75.048 seconds |
| Xing/Info audio frame count | 3,126 |
| LAME encoder delay / end padding | 576 / 576 frames |
| Intended duration from the audio frame count and LAME delay/padding | Exactly 75.000 seconds |
| Independent FFmpeg decoded PCM | Exactly 3,600,000 frames at 48 kHz, or 75.000 seconds |
| Unity reimported PCM duration | 75.600 seconds, corresponding to 3,628,800 frames |

The independent decoder also verifies both marker frequencies, channel order, finite samples, and nonzero audio. See `TestResults/FullRecordingRelease/independent-mp3-report.json`. The original failed Unity roundtrip report is preserved in `full-recording-smoke.json`; its acceptance threshold has not been weakened.

Unity's result exceeds even the duration of the **entire encoded MPEG frame chain** by 0.552 seconds. Ordinary LAME encoder delay/end padding alone therefore does not explain the observed extra 0.600 seconds relative to the source.

Unity documents that its MP3 length calculation is an estimate and may remain inexact even after extending the number of frames examined: [Wrong audioClip.length is returned when loading a clip with UnityWebRequestMultimedia.GetAudioClip](https://issuetracker.unity.com/issues/10330/wrong-audiocliplength-is-returned-when-loading-a-clip-with-unitywebrequestmultimediagetaudioclip). This is supporting background, not proof of the exact cause in Unity 6000.6.5f1.

## Inference that still needs a PCM diagnostic

Combining the independently decoded channel RMS values gives RMS 0.1371857502. If the same 75 seconds of signal occupied a 75.6-second array with the remaining samples silent, its predicted RMS would be 0.1366402779. Unity reports 0.1366224427. Multiplying RMS squared by duration yields a Unity-to-independent total signal energy ratio of 0.9997389646.

This closely supports extra silent allocation rather than stretched signal duration. It does **not** establish where the excess is located or how Unity handles initial decoder delay. No raw Unity PCM dump for this exact fixture was found. Do not subtract a fixed 0.6 seconds or trim by a silence threshold: either could remove intentional silence or valid audio in other files.

## Current code and ten-minute boundary

`LocalAudioImporter.DecodeAudio` validates `clip.samples`, allocates that entire frame count, reads it with `GetData`, and exposes all resulting samples to analysis. It does not reconcile the array with a gapless MP3 timeline. Its `ValidateFormat` rejects durations above 600.1 seconds **before** reading PCM.

`MediaPreflight.CheckMp3` walks encoded frames without LAME delay/padding correction. The existing 600-second export fixture, `TestResults/MP3Export/full-recording-600s-boundary.mp3`, has 25,002 total frames at 48 kHz: a raw frame-chain duration of 600.048 seconds, within the current preflight tolerance. Its export and independent metadata checks pass. Unity reimport of that boundary fixture has not been qualified; an overestimated clip allocation could cause a rejection at the later validation step.

`SourceAudioInfoReader` recognizes the Info/Xing marker for bitrate classification but currently reports frame-chain duration, including the metadata frame. Its `DurationSeconds` is not yet a trustworthy gapless trimming target.

## Next bounded diagnostic and implementation decision

1. Add a silent, isolated built-player diagnostic that writes untouched `GetData` PCM plus `clip.samples`, frequency, channels, load state and file identity for the existing 75-second file. Record leading/trailing block energy and align its signal against the independent FFmpeg PCM. Retain both arrays and the failed report. Do not play or capture audio.
2. Run the same diagnostic on the existing 600-second boundary file. The diagnostic may need a separately bounded allocation check to inspect an estimated clip just over the production duration limit; do not relax the production source-duration limit merely to make this check pass.
3. Use an additional asymmetric marker fixture with deliberate leading and trailing silence before selecting an alignment rule. Periodic tones alone cannot uniquely establish every possible sample offset.
4. Only after the PCM comparison establishes Unity's behavior, add a tested MP3 timeline reader that validates the full frame chain and supported Xing/LAME delay/padding metadata. Reconcile decoding with that timeline, preserve intended silence, and apply the ten-minute duration check to the validated source timeline while retaining a separate hard PCM allocation bound. Test CBR and VBR, mono/stereo, 44.1/48 kHz, absent/corrupt metadata and the 600-second boundary.

If Unity's returned data omits valid audio or has an inconsistent alignment, a metadata-only crop cannot repair it; that result would require a qualified alternate local decoder. The current release should retain this limitation until the diagnostic determines which case applies. Independent export correctness does not establish accurate Unity reimport or phone ringtone playback.

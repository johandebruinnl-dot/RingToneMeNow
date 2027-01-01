Run `dotnet run --project Tests/Mp3Tests -- D:\RingToneMeNow` with .NET 8 on Windows x64.

The tests encode actual MP3 files through the bundled LAME DLL, then use the cached FFmpeg/ffprobe as independent validators. Coverage includes all 128/192/320 kbps presets, mono 44.1 kHz, stereo 48 kHz, 96→48 kHz resampling, Unicode paths, exact decoded duration after delay/padding metadata, waveform error, seam jump, missing encoder, invalid quality, existing output and failed atomic move cleanup.

Reports and encoded/decoded fixtures are saved under `TestResults/MP3Export/`. No sound is played and no live app/audio endpoint is controlled. Gapless decoding in FFmpeg does not establish gapless behavior in every phone ringtone player.

Full-recording coverage uses the separate `ExportRecording` API: 75-second stereo at 320 kbps and 241-second mono at 128 kbps are independently decoded and checked for exact duration, finite signal and channel count. A 600-second source verifies the accepted maximum, while one extra frame is rejected. The existing short-loop `Export` API still rejects a thirty-second selection. Full recording PCM is encoded and independently inspected in bounded blocks.

For `RecordingReleaseSmoke` output produced by the actual Unity player, run the separate standard-library Python verifier against that exact generated MP3:

```powershell
python Tests/Mp3Tests/VerifyUnityExport.py "D:\path\to\Full 75-second capture.mp3" "D:\path\to\independent-mp3-report.json"
```

This verifier expects that smoke fixture's 75-second, 16 kHz stereo source with 440 Hz left / 880 Hz right markers. It independently decodes the real MP3 and checks exact frame count, duration, channels, bitrate and marker frequencies. It preserves and includes the original Unity roundtrip report. On the qualified release fixture, independent decoding returned exactly 75 seconds while Unity's compressed-audio reimport reported 75.6 seconds; validating the encoded file does not turn that separate reimport failure into a passing test.

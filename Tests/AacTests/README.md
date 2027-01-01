Run the quiet native-encoder checks on Windows x64 with:

```powershell
dotnet run --project Tests/AacTests -- D:\RingToneMeNow
```

The production encoder uses Windows Media Foundation's AAC-LC encoder and MPEG-4 sink writer. It does not bundle or launch FFmpeg, contact a service, or require Apple/iTunes software. The cached development-only FFmpeg/ffprobe independently verifies the files in this test suite. No playback or capture occurs.

Actual encodes cover M4A and M4R, all supported bitrate presets, mono 44.1 kHz and stereo 48 kHz, native 96→48 kHz and 8→48 kHz resampling, Unicode paths, channel-frequency markers and nonzero finite decoded PCM. A complete 75-second M4A and 600-second boundary recording exercise the separate full-source API. The 29-second ringtone boundary includes encoded AAC frame rounding while remaining below thirty seconds. Existing files and directories are preserved; an intentionally blocked final commit checks temporary-output cleanup. Results are saved to `TestResults/AACExport/report.json` and a unique fixture directory.

The Microsoft AAC encoder accepts 96/128/160/192 kbps; it does not implement the app's separate MP3 320 kbps setting. AAC uses complete 1024-sample frames, so independently decoded/container duration can be slightly longer than the source. This suite records that difference rather than claiming bit-exact or gapless phone playback. File conversion does not install or select an iPhone ringtone.

The public encoder returns intended `DurationSeconds` and actual encoded `SampleRate`. Source rates 44.1/88.2/176.4 kHz encode at 44.1 kHz; other supported input rates encode at 48 kHz through Windows' sink-writer resampler. `Export` limits both M4A and M4R to 29 seconds. `ExportRecording` allows M4A up to 600 seconds; M4R retains the 29-second limit.

Implementation references: [Microsoft AAC encoder](https://learn.microsoft.com/en-us/windows/win32/medfound/aac-encoder), [sink-writer workflow](https://learn.microsoft.com/en-us/windows/win32/medfound/tutorial--using-the-sink-writer-to-encode-video), and [explicit MP4 container selection](https://learn.microsoft.com/en-us/windows/win32/api/mfreadwrite/nf-mfreadwrite-mfcreatesinkwriterfromurl). Actual Unity Mono integration must also be tested with the staged player before release.

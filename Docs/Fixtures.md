Fixture audio is synthesized locally; it contains no music from the supplied YouTube link. Regenerate it with:

```powershell
.\Tools\Generate-Fixtures.ps1 -FfmpegPath C:\path\to\ffmpeg.exe
```

The WAV generator uses only the Python standard library. FFmpeg encodes the generated WAV to MP3 (LAME, 192 kbps) and MP4 (H.264 video plus AAC audio, 192 kbps). It is used only for development tests and is not included in the app or installer.

The working encoder downloaded for initial verification was FFmpeg 9.0.2 essentials from [Gyan](https://www.gyan.dev/ffmpeg/builds/), a Windows binary provider linked by the [FFmpeg project](https://ffmpeg.org/download.html). The downloaded `ffmpeg-release-essentials.7z` matched the published SHA-256 `4705843ccaaf54257c16ad90f3e952ece33c17df964ecf7bfdbb0f49c7171077`. The cached tools and generated outputs are excluded from version control.

| Fixture | Intended check |
| --- | --- |
| known-loop-120bpm.wav | Stereo, 48 kHz, 16 seconds, repeated eight-second melodic/rhythmic phrase at 120 BPM |
| known-loop-120bpm.mp3 | Real lossy MP3 decoding; encoder delay may shift boundaries |
| known-loop-120bpm.mp4 | Real H.264/AAC container demuxing and audio decoding |
| space and ünicode.mp3 | Local URI escaping and native path handling |
| silence.wav | No strong musical candidate should be presented |
| noise.wav | Deterministic unstructured stereo noise should have low confidence |
| too-short.wav | Insufficient duration should produce an actionable message |
| no-audio.mp4 | Valid video with no audio track should fail clearly |
| silent-audio.mp4 | Valid H.264/AAC video with an actual silent stereo audio track should decode, then yield no confident loops |
| malformed.mp3 / malformed.mp4 / truncated.wav | Invalid container/codec input should fail without an exception escaping the import workflow |
| corrupt.mp3 / corrupt.mp4 / empty.wav | Equivalent corrupt-container aliases and a zero-byte local file |

`encoder-version.txt` records the tool version that generated the local compressed files. Decoder verification belongs to the Unity app tests; successfully encoding a fixture alone does not demonstrate import support.

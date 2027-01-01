Run the format, duration, packet-order and memory-budget checks without opening an audio endpoint or playing any sound:

```powershell
dotnet run --project Tests/CaptureTests -- --deterministic
```

The report is written to `TestResults/capture-duration-tests.json`. The long-song check feeds 241 seconds of synthetic interleaved stereo packets through the same bounded PCM storage used by the recorder; it completes without waiting four minutes.

The default test mode additionally opens Windows WASAPI loopback and plays generated stereo markers through WinMM. Use it for actual endpoint qualification when playback is appropriate:

```powershell
dotnet run --project Tests/CaptureTests
```

Its silence assertion is inconclusive while unrelated applications are playing through the same output device. The recorder deliberately captures the complete default output mix.

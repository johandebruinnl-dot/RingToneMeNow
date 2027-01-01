# Mobile port foundation

Target: iPhone/iPad and Android. Recording YouTube, Spotify and browser playback is an essential requirement, so native capture validation on real devices is the first milestone. Source apps and protected content may block capture; importing files alone does not meet the requested scope. See [the port plan](../Docs/Mobile-Port.md) and [Android capture feasibility](../Docs/Android-Capture-Feasibility.md).

Capture prototypes are now prepared under `iOSCapture` and `AndroidCapture`, with a controlled Android source under `CaptureFixtureAndroid`. The Android debug APKs build and signature-verify. The iPhone project passed 20 structural checks and a source/API review, but has not been compiled against the iOS SDK or signed. There are no real-device recording results. Generated deliverables are stored locally under `Builds/MobileCapture`. Build instructions are in the [Android capture README](AndroidCapture/README.md), [iPhone capture README](iOSCapture/README.md), and [capture test guide](../Docs/Mobile-Capture-Prototype.md).

`Shared/RingToneMeNow.Audio.csproj` builds the existing audio core as a .NET Standard 2.1 library. It links the original files in `Assets/RingToneMeNow/Core`; there is no copied algorithm implementation, Unity dependency, Windows interop or third-party package reference.

The linked code covers decoded PCM and analysis results, full-recording and selected-region loop analysis, harmonic features, loop rendering and PCM WAV writing, waveform selection, zoom/pan coordinates, cached waveform peaks, and the deterministic demo-audio fixture.

Build the shared library from the repository root:

```powershell
dotnet build .\Mobile\Shared\RingToneMeNow.Audio.csproj --configuration Release
```

The shared library alone is a portable-core compilation proof. It does not provide the full mobile editor, native file import, AAC/MP3 encoding, ringtone installation or device validation. The native capture probes are a separate first step and do not directly execute this library. The existing Windows application is unchanged. The complete mobile front ends and platform integration still need implementation and testing; successful compilation of this library does not establish iOS or Android runtime compatibility.

# Waveform zoom envelope checks

Run `dotnet run --project Tests/ZoomPeaksTests -- D:\RingToneMeNow` from the repository. The runner checks actual source extrema across block boundaries, eight-channel random ranges, deep zoom isolation, half-open endpoints, unchanged PCM and allocation-free queries. It writes `TestResults/ZoomPeaks/report.json` without opening the app or a capture endpoint.

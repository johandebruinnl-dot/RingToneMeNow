# Waveform viewport checks

Run `dotnet run --project Tests/WaveformViewportTests -- D:\RingToneMeNow` from the project root.

The standalone checks cover anchored zoom, deep zoom to 64 source frames, source boundaries,
panning, short recordings, large frame counts, fitting a selection, scaled coordinate round trips,
and selection editing in absolute source coordinates. They do not start Unity, play audio,
modify user sessions or open a capture endpoint. Results are written to
`TestResults/WaveformViewport/report.json`.

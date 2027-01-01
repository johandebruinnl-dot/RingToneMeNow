# Selection-only loop detection checks

Run `dotnet run --project Tests/RangeAnalysisTests -- D:\RingToneMeNow` from the repository.
The runner uses original synthetic music, silent bounded regions and cancellation callbacks;
it does not use a capture device or modify user audio. Results are written to
`TestResults/RangeAnalysis/report.json`.

It checks absolute source-frame offsets, context and seam containment, exact equivalence
with an isolated PCM crop, unchanged whole-source behavior, region-only limits, silence,
short selections, option snapshots, cancellation and preservation of original PCM.

Run `dotnet run --project Tests/WorkflowTests -- D:\RingToneMeNow` with .NET 8 on Windows x64.

This suite exercises the real folder preference, full-recording archive, batch loop exporter, bundled MP3 encoder and native Windows AAC encoder. It verifies persistent Unicode paths, failed destination/settings writes, four-minute raw WAV preservation, detected musical ideas exported as WAV, MP3, M4A and M4R, independent decoding, timestamp manifests, source/selection immutability, per-idea failure, cancellation and temporary-file cleanup. M4A/M4R must contain actual AAC-LC audio and carry the expected extension; AAC uses its 192 kbps setting independently of MP3's 320 kbps test preset. Output metadata must match independent decoding. WAV/MP3 duration checks remain exact; AAC allows less than 0.11 seconds for codec frame delay/padding.

Whole-file coverage independently probes a complete 241-second M4A and a complete 23.25-second M4R. The short-source conversion retains the full source rather than its shorter analyzed loop idea. An overlong full M4R is rejected before creating output, and an invalid format cannot silently produce a WAV.

Fixtures and reports stay under `TestResults/Workflow/`. FFmpeg/ffprobe are used only as offline decoders. Native folder picker and shell code are compiled, but no chooser, Explorer window, live app, microphone or playback endpoint is opened.

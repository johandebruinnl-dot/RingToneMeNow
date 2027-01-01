Run `dotnet run --project Tests/ImportTests` from the project root with .NET 8.

These deterministic checks cover MP3/WAV header validation and allocation bounds. Synthetic MPEG frame headers are not decodable audio fixtures and are never used as evidence of codec support. The built Unity app's `--rtmn-smoke <folder>` route exercises actual local-file decoders; see the project README for that workflow.

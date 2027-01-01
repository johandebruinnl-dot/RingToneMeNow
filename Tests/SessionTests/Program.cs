using System.Globalization;
using System.Text;
using RingToneMeNow.Core;
using RingToneMeNow.Storage;

int checks = 0;
void Check(bool passed, string message)
{
    checks++;
    if (!passed) throw new Exception("FAIL: " + message);
    Console.WriteLine("PASS: " + message);
}
bool Near(double a, double b, double tolerance = 1e-8) => Math.Abs(a - b) <= tolerance;
void ThrowsUseful(Action action, string message)
{
    Exception caught = null;
    try { action(); } catch (Exception ex) { caught = ex; }
    Check(caught != null && !string.IsNullOrWhiteSpace(caught.Message) && caught.Message.Length >= 12, message);
}

string testBase = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "RingToneMeNowSessionTests"));
string directory = Path.Combine(testBase, Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    var history = new SessionHistory(directory);
    Check(history.List().Count == 0, "New history starts empty");

    // The saved source must be the complete 40-second capture, not the selected <=29s loop.
    var captured = DemoAudio.Create(16000);
    var analysis = LoopAnalyzer.Analyze(captured);
    Check(analysis.Candidates.Count == 6, "Representative captured music has six ranked loop ideas");
    analysis.Candidates[0].IsTentative = true;
    analysis.Candidates[0].Confidence = .53125;
    analysis.Candidates[0].Method = "local pulse and harmonic context: session regression";
    analysis.Candidates[0].Reason = "Tentative harmonic match — restored review note";
    analysis.Classification = "tentative";
    analysis.HasTentativeCandidates = true;
    int manualStart = (int)(2.125 * captured.SampleRate);
    int manualEnd = (int)(18.375 * captured.SampleRate);
    const string originalDetails = "Source MP3 · 192 kbps CBR · 44,100 Hz · stereo; decoded PCM 48,000 Hz stereo.";
    var first = history.Save(captured, "Captured full source ünicode", analysis, manualStart, manualEnd, -1, false,
        sourceDetails: originalDetails);
    Check(!string.IsNullOrWhiteSpace(first.Id) && File.Exists(first.SourcePath) && File.Exists(first.SessionPath), "Saving creates a source and session with a stable identity");
    Check(Near(first.SourceDuration, 40), "History entry retains complete forty-second source duration");
    var originalSourceTime = File.GetLastWriteTimeUtc(first.SourcePath);
    var sourceBytes = File.ReadAllBytes(first.SourcePath);
    Check(Encoding.ASCII.GetString(sourceBytes, 0, 4) == "RIFF" && Encoding.ASCII.GetString(sourceBytes, 8, 4) == "WAVE", "History source is actual RIFF/WAVE");
    Check(sourceBytes.Length >= 44 + captured.FrameCount * captured.Channels * 2, "Stored source includes the entire capture, beyond the ringtone limit");

    // A separate demo save represents switching away; the first item must remain loadable.
    var demo = DemoAudio.Create(22050);
    var demoAnalysis = LoopAnalyzer.Analyze(demo);
    var demoIdea = demoAnalysis.Candidates[0];
    var second = history.Save(demo, "Different generated demo", demoAnalysis, demoIdea.StartFrame, demoIdea.EndFrame, 0, true);
    Check(second.Id != first.Id && second.SourcePath != first.SourcePath, "Switching source creates a separate recoverable session");
    var entries = history.List();
    Check(entries.Count == 2 && entries[0].Id == second.Id && entries.Any(e => e.Id == first.Id), "Newest-first history preserves the previous capture after switching to demo");

    var restored = history.Load(first);
    Check(restored.Audio.SampleRate == captured.SampleRate && restored.Audio.Channels == captured.Channels && restored.Audio.FrameCount == captured.FrameCount && Near(restored.Audio.Duration, 40), "Restoring loads the full forty-second source with its original format");
    double maximumError = 0;
    for (int i = 0; i < captured.Samples.Length; i++) maximumError = Math.Max(maximumError, Math.Abs(captured.Samples[i] - restored.Audio.Samples[i]));
    Check(maximumError <= .00007, "Restored PCM agrees within sixteen-bit WAV quantization");
    Check(restored.Entry.Name == first.Name && restored.Entry.Id == first.Id, "Session name and identity survive a source switch");
    Check(restored.Entry.SourceDetails == originalDetails, "Original source codec/bitrate details survive restoration");
    Check(restored.StartFrame == manualStart && restored.EndFrame == manualEnd && restored.Selected == -1 && !restored.Crossfade, "Manual selection and disabled crossfade restore exactly");
    Check(restored.Analysis.Candidates.Count == analysis.Candidates.Count &&
        restored.Analysis.Classification == analysis.Classification &&
        restored.Analysis.HasTentativeCandidates == analysis.HasTentativeCandidates &&
        Near(restored.Analysis.Confidence, analysis.Confidence) &&
        Near(restored.Analysis.TempoBpm, analysis.TempoBpm) &&
        restored.Analysis.Summary == analysis.Summary, "Analysis classification, confidence, tempo, summary and candidate count restore");
    for (int index = 0; index < analysis.Candidates.Count; index++)
    {
        var saved = analysis.Candidates[index]; var loaded = restored.Analysis.Candidates[index];
        Check(saved.StartFrame == loaded.StartFrame && saved.EndFrame == loaded.EndFrame && saved.Beats == loaded.Beats &&
            saved.IsTentative == loaded.IsTentative && saved.Method == loaded.Method && saved.Reason == loaded.Reason &&
            Near(saved.Score, loaded.Score) && Near(saved.SeamScore, loaded.SeamScore) &&
            Near(saved.StructureScore, loaded.StructureScore) && Near(saved.RhythmScore, loaded.RhythmScore) &&
            Near(saved.Confidence, loaded.Confidence) && Near(saved.TempoBpm, loaded.TempoBpm),
            "All loop idea fields restore for candidate " + (index + 1).ToString(CultureInfo.InvariantCulture));
    }

    // Reopening history from disk proves this is persistence, rather than retained objects.
    var reopened = new SessionHistory(directory);
    var fromPath = reopened.Load(first.SessionPath);
    Check(fromPath.Audio.FrameCount == captured.FrameCount && fromPath.StartFrame == manualStart && fromPath.Analysis.Candidates[0].IsTentative, "A fresh history instance restores session files by path");
    await Task.Delay(20);
    var chosen = analysis.Candidates[2];
    var updated = reopened.Save(captured, "Captured full source (edited)", analysis, chosen.StartFrame, chosen.EndFrame, 2, true, first.SourcePath);
    Check(updated.Id == first.Id && Path.GetFullPath(updated.SourcePath) == Path.GetFullPath(first.SourcePath), "Updating an existing source reuses its session identity and WAV");
    Check(File.GetLastWriteTimeUtc(first.SourcePath) == originalSourceTime, "Updating selection leaves source WAV untouched");
    entries = reopened.List();
    Check(entries.Count == 2 && entries[0].Id == first.Id, "Updating moves the existing entry first without duplicating history");
    var updatedRestore = reopened.Load(updated);
    Check(updatedRestore.Entry.Name == "Captured full source (edited)" && updatedRestore.Selected == 2 && updatedRestore.Crossfade &&
        updatedRestore.StartFrame == chosen.StartFrame && updatedRestore.EndFrame == chosen.EndFrame,
        "Edited loop selection, candidate index and crossfade update persist");
    Check(updatedRestore.Entry.SourceDetails == originalDetails, "Updating selection with null source details preserves the original metadata");

    string damagedFolder = Path.Combine(directory, "damaged-xml"); Directory.CreateDirectory(damagedFolder);
    File.WriteAllText(Path.Combine(damagedFolder, "session.xml"), "<ringtone-session broken");
    string unsupportedFolder = Path.Combine(directory, "unsupported-version"); Directory.CreateDirectory(unsupportedFolder);
    File.WriteAllText(Path.Combine(unsupportedFolder, "session.xml"), "<ringtone-session version=\"99\" />");
    Check(reopened.List().Count == 2, "History skips damaged XML and valid XML with unsupported session version");
    string invalidSource = Path.Combine(directory, "invalid-existing-source.bin");
    File.WriteAllText(invalidSource, "This is not a PCM16 source recording.");
    var fallback = reopened.Save(captured, "Valid source despite invalid backup reference", analysis, manualStart, manualEnd, -1, false, invalidSource);
    Check(fallback.SourcePath != invalidSource && reopened.Load(fallback).Audio.FrameCount == captured.FrameCount,
        "Invalid existing source reference falls back to saving the full valid source");

    ThrowsUseful(() => reopened.Save(captured, "invalid negative", analysis, -1, manualEnd, -1, false), "Negative selection produces a useful validation error");
    ThrowsUseful(() => reopened.Save(captured, "invalid end", analysis, 0, captured.FrameCount + 1, -1, false), "Selection beyond source produces a useful validation error");
    ThrowsUseful(() => reopened.Save(captured, "invalid reversed", analysis, manualEnd, manualStart, -1, false), "Reversed selection produces a useful validation error");
    string corrupt = Path.Combine(directory, "corrupt-session.json");
    File.WriteAllText(corrupt, "{ deliberately broken session metadata");
    ThrowsUseful(() => reopened.Load(corrupt), "Corrupt session produces a useful load error");
    Check(reopened.List().Any(e => e.Id == first.Id) && reopened.List().Any(e => e.Id == second.Id), "One corrupt session does not hide intact history entries");
    FullRecordingReferenceChecks.Run(directory, Check);
    SourceRootAliasChecks.Run(directory, captured, analysis, Check);
    AnalysisScopeChecks.Run(directory, captured, Check);
    Console.WriteLine("All " + checks.ToString(CultureInfo.InvariantCulture) + " session checks passed.");
}
finally
{
    // Delete only the unique temporary subtree created above, never a computed broader path.
    string resolved = Path.GetFullPath(directory);
    if (resolved.StartsWith(testBase + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Directory.Exists(resolved))
        Directory.Delete(resolved, true);
}

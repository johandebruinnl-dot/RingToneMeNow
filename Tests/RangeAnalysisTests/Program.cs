using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RingToneMeNow.Core;

string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
string output = Path.Combine(root, "TestResults", "RangeAnalysis");
Directory.CreateDirectory(output);
var checks = new List<object>(); bool passed = true;
void Check(bool value, string name)
{
    checks.Add(new { name, passed = value }); passed &= value;
    Console.WriteLine((value ? "PASS " : "FAIL ") + name);
}
bool Throws<T>(Action action) where T : Exception
{
    try { action(); return false; } catch (T) { return true; }
}
string Hash(AudioData audio) => Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(audio.Samples.AsSpan())));
AudioData Crop(AudioData audio, int begin, int end)
{
    var samples = new float[(end - begin) * audio.Channels];
    Array.Copy(audio.Samples, begin * audio.Channels, samples, 0, samples.Length);
    return new AudioData(samples, audio.SampleRate, audio.Channels);
}
bool SameCandidates(AnalysisResult expected, AnalysisResult actual, int offset) =>
    expected.Candidates.Count == actual.Candidates.Count && expected.Candidates.Zip(actual.Candidates).All(pair =>
        pair.Second.StartFrame == pair.First.StartFrame + offset && pair.Second.EndFrame == pair.First.EndFrame + offset &&
        pair.Second.Score == pair.First.Score && pair.Second.SeamScore == pair.First.SeamScore &&
        pair.Second.Confidence == pair.First.Confidence && pair.Second.Method == pair.First.Method &&
        pair.Second.Reason == pair.First.Reason && pair.Second.Beats == pair.First.Beats);

try
{
    var source = DemoAudio.Create(16000);
    string before = Hash(source);
    var whole = LoopAnalyzer.Analyze(source);
    Check(whole.Candidates.Count >= 3 && Math.Abs(whole.TempoBpm - 120) < 2,
        "Whole-source analysis still finds the known musical phrases and tempo");
    Check(whole.RangeStartFrame == null && whole.RangeEndFrame == null,
        "Whole-source results do not imply a selection-only search scope");

    int begin = 12 * source.SampleRate + 6000, end = 32 * source.SampleRate + 6000;
    var expected = LoopAnalyzer.Analyze(Crop(source, begin, end));
    var scoped = LoopAnalyzer.AnalyzeRange(source, begin, end);
    Check(scoped.Candidates.Count >= 2, "A non-beat-aligned manual region produces useful loop ideas");
    Check(SameCandidates(expected, scoped, begin),
        "Selected analysis exactly matches isolated-region analysis with absolute source-frame offsets");
    Check(scoped.Candidates.All(c => c.StartFrame >= begin && c.EndFrame <= end && c.EndFrame > c.StartFrame),
        "Every candidate and its refined seam stay inside the manual selection");
    Check(scoped.RangeStartFrame == begin && scoped.RangeEndFrame == end && scoped.Summary.StartsWith("Within selection 12.375 to 32.375 seconds:"),
        "Results retain the exact search scope and describe it in the summary");
    Check(scoped.Candidates.All(c => c.Duration(source.SampleRate) >= 4 && c.Duration(source.SampleRate) <= 29),
        "Selection-only phrase lengths retain existing minimum and ringtone maximum limits");
    Check(scoped.Classification == expected.Classification && scoped.TempoBpm == expected.TempoBpm &&
        scoped.Confidence == expected.Confidence && scoped.HasTentativeCandidates == expected.HasTentativeCandidates,
        "Region offsets preserve musical confidence, classification and tempo");

    var fullRange = LoopAnalyzer.AnalyzeRange(source, 0, source.FrameCount);
    Check(SameCandidates(whole, fullRange, 0), "Analyzing the full frame range leaves all whole-source candidates unchanged");
    var atEnd = LoopAnalyzer.AnalyzeRange(source, source.SampleRate * 20, source.FrameCount);
    Check(atEnd.Candidates.Count > 0 && atEnd.Candidates.All(c => c.StartFrame >= source.SampleRate * 20 && c.EndFrame <= source.FrameCount),
        "A selection ending at the last source frame is valid and bounded");

    var shortResult = LoopAnalyzer.AnalyzeRange(source, 123, 123 + source.SampleRate * 2);
    Check(shortResult.Candidates.Count == 0 && shortResult.RangeStartFrame == 123 &&
        shortResult.RangeEndFrame == 123 + source.SampleRate * 2 && shortResult.Summary.Contains("Select at least 4.5 seconds"),
        "A short selection returns honest guidance and exact bounds without inventing a loop");
    var tiny = LoopAnalyzer.AnalyzeRange(source, source.FrameCount - 1, source.FrameCount);
    Check(tiny.Candidates.Count == 0 && tiny.RangeEndFrame == source.FrameCount,
        "Even a one-frame region fails gracefully rather than allocating or analyzing unrelated audio");

    int silenceFrames = 12 * source.SampleRate;
    var withSilentMiddle = new float[source.Samples.Length * 2 + silenceFrames * source.Channels];
    Array.Copy(source.Samples, withSilentMiddle, source.Samples.Length);
    Array.Copy(source.Samples, 0, withSilentMiddle, source.Samples.Length + silenceFrames * source.Channels, source.Samples.Length);
    var surrounded = new AudioData(withSilentMiddle, source.SampleRate, source.Channels);
    var silent = LoopAnalyzer.AnalyzeRange(surrounded, source.FrameCount, source.FrameCount + silenceFrames);
    Check(silent.Candidates.Count == 0 && silent.Summary.Contains("silent or extremely quiet") &&
        silent.RangeStartFrame == source.FrameCount && silent.RangeEndFrame == source.FrameCount + silenceFrames,
        "Loud music outside a silent selection cannot leak into detection or its diagnostics");

    var limited = new AnalysisOptions { MaxCandidates = 2, MaxSourceSeconds = 20 };
    var limitedResult = LoopAnalyzer.AnalyzeRange(source, begin, end, limited);
    Check(limitedResult.Candidates.Count > 0 && limitedResult.Candidates.Count <= 2,
        "Configured candidate count is honored within the selection");
    Check(Throws<ArgumentException>(() => LoopAnalyzer.Analyze(source, limited)) && limitedResult.RangeStartFrame == begin,
        "Source-size limits apply to the selected window while whole-source analysis keeps its existing guard");
    Check(limited.MinSeconds == 4 && limited.MaxSeconds == 29 && limited.MaxCandidates == 2 && limited.MaxSourceSeconds == 20,
        "The caller's analysis options are not changed");
    var changingOptions = new AnalysisOptions();
    var snapshotted = LoopAnalyzer.AnalyzeRange(source, begin, end, changingOptions, (fraction, _) =>
    {
        if (fraction >= .03f) { changingOptions.MaxCandidates = 1; changingOptions.MinSeconds = 120; }
    });
    Check(SameCandidates(expected, snapshotted, begin),
        "Changing UI options during background analysis does not change the captured region search");

    Check(Throws<ArgumentNullException>(() => LoopAnalyzer.AnalyzeRange(null, 0, 1)), "A missing source is rejected");
    Check(Throws<ArgumentOutOfRangeException>(() => LoopAnalyzer.AnalyzeRange(source, -1, 100)) &&
        Throws<ArgumentOutOfRangeException>(() => LoopAnalyzer.AnalyzeRange(source, 100, 100)) &&
        Throws<ArgumentOutOfRangeException>(() => LoopAnalyzer.AnalyzeRange(source, 100, 99)) &&
        Throws<ArgumentOutOfRangeException>(() => LoopAnalyzer.AnalyzeRange(source, 0, source.FrameCount + 1)),
        "Out-of-source, empty and reverse programmatic ranges are rejected");
    Check(Throws<ArgumentException>(() => LoopAnalyzer.AnalyzeRange(source, begin, end, new AnalysisOptions { MaxSeconds = double.NaN })) &&
        Throws<ArgumentException>(() => LoopAnalyzer.AnalyzeRange(source, begin, end, new AnalysisOptions { MaxSourceSeconds = 10 })),
        "Invalid options and an oversized selected window fail before detection");

    using (var canceled = new CancellationTokenSource())
    {
        canceled.Cancel();
        Check(Throws<OperationCanceledException>(() => LoopAnalyzer.AnalyzeRange(source, begin, end, cancellationToken: canceled.Token)),
            "Pre-canceled selected analysis stops before copying PCM");
        Check(Throws<OperationCanceledException>(() => LoopAnalyzer.AnalyzeRange(source, 0, 1, cancellationToken: canceled.Token)),
            "Cancellation also applies to the short-selection fallback");
    }
    using (var canceled = new CancellationTokenSource())
    {
        Check(Throws<OperationCanceledException>(() => LoopAnalyzer.AnalyzeRange(source, begin, end, progress: (fraction, _) =>
        {
            if (fraction >= .40f) canceled.Cancel();
        }, cancellationToken: canceled.Token)), "Cancellation during phrase analysis stops without returning partial candidates");
    }
    using (var canceled = new CancellationTokenSource())
    {
        Check(Throws<OperationCanceledException>(() => LoopAnalyzer.AnalyzeRange(source, begin, end, progress: (_, _) => canceled.Cancel(),
            cancellationToken: canceled.Token)), "Cancellation during preparation stops before detection");
    }
    Check(Hash(source) == before, "Successful, empty, invalid and canceled searches preserve every original PCM sample");
}
catch (Exception ex)
{
    passed = false; checks.Add(new { name = "Unhandled test exception", passed = false, detail = ex.ToString() });
    Console.WriteLine(ex);
}

File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { passed, checks }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"{checks.Count} selected-analysis checks; passed={passed}.");
Environment.ExitCode = passed ? 0 : 1;

using System.Security.Cryptography;
using System.Text.Json;
using RingToneMeNow.Core;
using RingToneMeNow.Storage;

string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
string results = Path.Combine(root, "TestResults", "WaveformSelection");
string run = Path.Combine(results, "run-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(run);
var checks = new List<object>(); bool passed = true;
void Check(bool value, string name)
{
    checks.Add(new { name, passed = value }); passed &= value;
    Console.WriteLine((value ? "PASS " : "FAIL ") + name);
}
bool Is(WaveformRange range, int start, int end) => range.StartFrame == start && range.EndFrame == end;
bool Throws(Action action) { try { action(); return false; } catch (ArgumentException) { return true; } }

try
{
    const int rate = 1000, total = 60000;
    var original = new WaveformRange(10000, 15000);
    Check(Is(WaveformSelection.ResizeStart(original, 2000, total, rate), 2000, 15000), "Dragging the beginning leaves the end fixed");
    Check(Is(WaveformSelection.ResizeStart(original, 17000, total, rate), 14750, 15000), "Beginning cannot cross the end and retains the quarter-second minimum");
    Check(Is(WaveformSelection.ResizeStart(original, int.MinValue, total, rate), 0, 15000), "Beginning clamps at the first source frame");
    Check(Is(WaveformSelection.ResizeStart(new WaveformRange(45000, 50000), 0, total, rate), 21000, 50000), "Beginning expansion stops at 29 seconds without moving the end");
    Check(Is(WaveformSelection.ResizeEnd(original, 17000, total, rate), 10000, 17000), "Dragging the end leaves the beginning fixed");
    Check(Is(WaveformSelection.ResizeEnd(original, 1000, total, rate), 10000, 10250), "End cannot cross the beginning and retains the minimum");
    Check(Is(WaveformSelection.ResizeEnd(original, int.MaxValue, total, rate), 10000, 39000), "End expansion stops at 29 seconds without moving the beginning");
    Check(Is(WaveformSelection.ResizeEnd(new WaveformRange(55000, 59000), int.MaxValue, total, rate), 55000, 60000), "End clamps at the source boundary");
    Check(Is(WaveformSelection.Move(original, 4000, total, rate), 14000, 19000), "Dragging the selection body preserves its length");
    Check(Is(WaveformSelection.Move(original, int.MinValue, total, rate), 0, 5000), "Body movement clamps at the beginning without shrinking");
    Check(Is(WaveformSelection.Move(original, int.MaxValue, total, rate), 55000, 60000), "Body movement clamps at the end without integer overflow");
    Check(Is(WaveformSelection.Move(original, 2000, total, rate), 12000, 17000) && Is(original, 10000, 15000), "Repeated events use the original snapshot rather than accumulating deltas");
    Check(Is(WaveformSelection.Create(10000, 20000, total, rate), 10000, 20000), "An empty-waveform drag creates a forward selection");
    Check(Is(WaveformSelection.Create(30000, 18000, total, rate), 18000, 30000), "Dragging right to left creates an ordered reverse selection");
    Check(Is(WaveformSelection.Create(10000, int.MaxValue, total, rate), 10000, 39000), "A forward drag caps length while retaining its anchor");
    Check(Is(WaveformSelection.Create(50000, int.MinValue, total, rate), 21000, 50000), "A reverse drag caps length while retaining its anchor");
    Check(Is(WaveformSelection.Create(10000, 10001, total, rate), 10000, 10250), "A tiny new selection is expanded to the minimum");
    Check(Is(WaveformSelection.Create(60000, 60000, total, rate), 59750, 60000), "A click at the final frame still creates a valid minimum selection");
    Check(Is(WaveformSelection.Create(0, -100, total, rate), 0, 250), "A click at the first frame stays inside the source");
    var tiny = new WaveformRange(0, 3);
    Check(Is(WaveformSelection.Create(1, 2, 3, 48000), 0, 3) &&
        Is(WaveformSelection.ResizeStart(tiny, 2, 3, 48000), 0, 3) &&
        Is(WaveformSelection.ResizeEnd(tiny, 1, 3, 48000), 0, 3) &&
        Is(WaveformSelection.Move(tiny, 99, 3, 48000), 0, 3), "Sources shorter than the minimum remain selectable without invalid ranges");
    Check(WaveformSelection.MinimumFrames(100000, 44101) == 11026 && WaveformSelection.MaximumFrames(100000, 44101) == 100000,
        "Fractional sample lengths round the minimum upward and cap maximum to the source");
    Check(WaveformSelection.FrameAt(350, 100, 1000, 48000) == 12000 &&
        WaveformSelection.FrameAt(175, 50, 500, 48000) == 12000,
        "Coordinate conversion gives the same source position at different waveform scales");
    Check(WaveformSelection.FrameAt(1, 0, 2, 3) == 2 && WaveformSelection.FrameAt(-5, 0, 1, 100) == 0 &&
        WaveformSelection.FrameAt(5, 0, 1, 100) == 100, "Frame mapping rounds sample ties consistently and clamps off-waveform movement");
    Check(Throws(() => WaveformSelection.FrameAt(double.NaN, 0, 1, 100)) &&
        Throws(() => WaveformSelection.FrameAt(0, 0, 0, 100)) &&
        Throws(() => WaveformSelection.Move(default, 0, 1000, 1000)), "Invalid geometry and stale ranges fail explicitly");

    const int audioRate = 8000;
    var samples = new float[audioRate * 56 + audioRate * 2 / 5];
    for (int i = 0; i < samples.Length; i++) samples[i] = (float)(.1 * Math.Sin(2 * Math.PI * 440 * i / audioRate));
    float[] before = (float[])samples.Clone();
    var audio = new AudioData(samples, audioRate, 1);
    var history = new SessionHistory(Path.Combine(run, "Sessions"));
    var analysis = new AnalysisResult { Classification = "manual", Summary = "Waveform selection regression." };
    SessionEntry first = history.Save(audio, "56.4-second source", analysis, audioRate * 3, audioRate * 8, -1, true);
    string fingerprint = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(first.SourcePath)));
    var manual = WaveformSelection.ResizeStart(new WaveformRange(audioRate * 3, audioRate * 8), audioRate * 2, audio.FrameCount, audioRate);
    SessionEntry updated = history.Save(audio, first.Name, analysis, manual.StartFrame, manual.EndFrame, -1, true, first.SourcePath);
    RestoredSession restored = history.Load(updated);
    Check(updated.Id == first.Id && history.List().Count == 1 && restored.StartFrame == audioRate * 2 && restored.EndFrame == audioRate * 8 && restored.Selected == -1 && restored.Crossfade,
        "A committed manual drag restores the same session, manual endpoints and seam setting");
    Check(samples.SequenceEqual(before) && restored.Audio.FrameCount == audio.FrameCount &&
        fingerprint == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(first.SourcePath))),
        "Selection editing and persistence preserve the full source PCM and archive bytes");
}
catch (Exception ex) { Check(false, ex.ToString()); }
File.WriteAllText(Path.Combine(results, "report.json"), JsonSerializer.Serialize(new { passed, checks }, new JsonSerializerOptions { WriteIndented = true }));
return passed ? 0 : 1;

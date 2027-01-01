using System.Text.Json;
using RingToneMeNow.Core;

string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
string results = Path.Combine(root, "TestResults", "ZoomPeaks");
Directory.CreateDirectory(results);
var checks = new List<object>(); bool passed = true;
void Check(bool value, string name)
{
    checks.Add(new { name, passed = value }); passed &= value;
    Console.WriteLine((value ? "PASS " : "FAIL ") + name);
}
bool Has(WaveformPeaks peaks, int start, int end, float expectedMin, float expectedMax)
{
    peaks.GetRange(start, end, out float minimum, out float maximum);
    return minimum == expectedMin && maximum == expectedMax;
}
bool Throws(Action action) { try { action(); return false; } catch (ArgumentException) { return true; } }

try
{
    var one = new WaveformPeaks(new AudioData(new[] { -.37f }, 8000, 1));
    Check(one.FrameCount == 1 && Has(one, 0, 1, -.37f, -.37f), "A one-frame source retains its exact signed sample");
    var positive = new WaveformPeaks(new AudioData(Enumerable.Repeat(.4f, 600).ToArray(), 48000, 1));
    var negative = new WaveformPeaks(new AudioData(Enumerable.Repeat(-.6f, 600).ToArray(), 48000, 1));
    Check(Has(positive, 0, 600, .4f, .4f) && Has(negative, 1, 599, -.6f, -.6f), "Positive and negative DC ranges do not acquire an artificial zero baseline");
    var stereoPcm = new float[1100 * 2];
    stereoPcm[700 * 2] = .8f; stereoPcm[700 * 2 + 1] = -.9f;
    stereoPcm[768 * 2] = 1.2f; stereoPcm[767 * 2 + 1] = -1.3f;
    var stereo = new WaveformPeaks(new AudioData(stereoPcm, 48000, 2));
    Check(Has(stereo, 699, 701, -.9f, .8f), "Opposite-channel transients both remain visible instead of canceling in a mono average");
    Check(Has(stereo, 768, 769, 0, 1.2f) && Has(stereo, 766, 768, -1.3f, 0), "Ranges use half-open source frame boundaries, including at a block edge");
    Check(Has(stereo, 701, 767, 0, 0), "Narrow zoom excludes peaks elsewhere in the same cached block");
    Check(Has(stereo, 1024, 1100, 0, 0), "The final partial block is queried without reading past the source");
    Check(Has(stereo, 0, 1100, -1.3f, 1.2f) && Has(stereo, 256, 1024, -1.3f, 1.2f), "Whole-source and aligned block ranges retain every extreme");

    var random = new Random(4217);
    var many = new float[2049 * 8];
    for (int i = 0; i < many.Length; i++) many[i] = (float)(random.NextDouble() * 2.6 - 1.3);
    var original = (float[])many.Clone();
    var source = new AudioData(many, 96000, 8); var peaks = new WaveformPeaks(source);
    bool exact = true;
    for (int query = 0; query < 1500; query++)
    {
        int start = random.Next(source.FrameCount), end = random.Next(start + 1, source.FrameCount + 1);
        float expectedMin = source.Samples.Skip(start * 8).Take((end - start) * 8).Min();
        float expectedMax = source.Samples.Skip(start * 8).Take((end - start) * 8).Max();
        exact &= Has(peaks, start, end, expectedMin, expectedMax);
    }
    Check(exact, "1,500 varied eight-channel zoom ranges exactly match direct source extrema");
    Check(many.SequenceEqual(original), "Cache construction and repeated zoom queries preserve all original PCM samples");
    long before = GC.GetAllocatedBytesForCurrentThread();
    for (int query = 0; query < 1000; query++) peaks.GetRange(17, 1999, out _, out _);
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Check(allocated == 0, "Envelope queries allocate no per-query managed memory");
    Check(Throws(() => new WaveformPeaks(null)) && Throws(() => peaks.GetRange(-1, 10, out _, out _)) &&
        Throws(() => peaks.GetRange(0, source.FrameCount + 1, out _, out _)) &&
        Throws(() => peaks.GetRange(5, 5, out _, out _)) && Throws(() => peaks.GetRange(6, 5, out _, out _)) &&
        Throws(() => peaks.GetRange(source.FrameCount, source.FrameCount, out _, out _)), "Null sources, empty/reversed ranges and out-of-source coordinates fail explicitly");
}
catch (Exception ex) { Check(false, ex.ToString()); }
File.WriteAllText(Path.Combine(results, "report.json"), JsonSerializer.Serialize(new { passed, checks }, new JsonSerializerOptions { WriteIndented = true }));
return passed ? 0 : 1;

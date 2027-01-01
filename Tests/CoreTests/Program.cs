using RingToneMeNow.Core;

int checks = 0;
void Check(bool passed, string message) { checks++; if (!passed) throw new Exception("FAIL: " + message); Console.WriteLine("PASS: " + message); }
void Throws(Action action, string message) { bool threw = false; try { action(); } catch (ArgumentException) { threw = true; } Check(threw, message); }

var demo = DemoAudio.Create();
if (args.Length == 2 && args[0] == "--fixtures")
{
    Directory.CreateDirectory(args[1]);
    WaveWriter.Write(Path.Combine(args[1], "demo.wav"), demo);
    WaveWriter.Write(Path.Combine(args[1], "silence.wav"), new AudioData(new float[22050 * 12], 22050, 1));
    var random = new Random(124);
    WaveWriter.Write(Path.Combine(args[1], "noise.wav"), new AudioData(Enumerable.Range(0, 22050 * 12).Select(_ => (float)(random.NextDouble() * .6 - .3)).ToArray(), 22050, 1));
    Console.WriteLine("Fixture WAV files: " + Path.GetFullPath(args[1]));
    return;
}

var analysis = LoopAnalyzer.Analyze(demo);
Console.WriteLine(analysis.Summary);
foreach (var candidate in analysis.Candidates) Console.WriteLine($"{candidate.StartFrame / (double)demo.SampleRate:F3} .. {candidate.EndFrame / (double)demo.SampleRate:F3}: {candidate.Beats} beats, score {candidate.Score:F3}, structure {candidate.StructureScore:F3}, seam {candidate.SeamScore:F3}");
Check(analysis.Candidates.Count >= 3, "Several diverse musical loop candidates");
Check(Math.Abs(analysis.TempoBpm - 120) < 2, "Known 120 BPM tempo recovered");
Check(analysis.Confidence > .6, "Repeated drum/chord phrase has useful confidence");
Check(analysis.Candidates.All(c => c.Duration(demo.SampleRate) <= 29 && c.Duration(demo.SampleRate) >= 4), "All suggested phrase lengths fit conservative duration limit");
Check(analysis.Candidates.Take(3).All(c => Math.Abs(c.Duration(demo.SampleRate) / .5 - c.Beats) < .02), "Suggestions preserve whole beats through seam refinement");
Check(analysis.Candidates[0].StructureScore > .75, "Known repeated phrase boundary textures recur");
foreach (int expectedTempo in new[] { 90, 137 })
{
    // Reinterpreting the fixture clock changes both tempo and pitch deterministically.
    var changedClock = new AudioData(demo.Samples, (int)Math.Round(demo.SampleRate * expectedTempo / 120.0), demo.Channels);
    var changedAnalysis = LoopAnalyzer.Analyze(changedClock);
    Check(changedAnalysis.Candidates.Count > 0 && Math.Abs(changedAnalysis.TempoBpm - expectedTempo) < 2, $"Non-120 tempo {expectedTempo} BPM recovered");
}

var silence = new AudioData(new float[16000 * 12], 16000, 1);
Check(LoopAnalyzer.Analyze(silence).Candidates.Count == 0, "Silence produces no automatic good-loop claim");
var rng = new Random(783);
var noise = new AudioData(Enumerable.Range(0, 16000 * 12).Select(_ => (float)(rng.NextDouble() * .8 - .4)).ToArray(), 16000, 1);
Check(LoopAnalyzer.Analyze(noise).Candidates.Count == 0, "Unstructured noise produces no automatic good-loop claim");
var coloredValues = new float[16000 * 40]; double filtered = 0;
for (int i = 0; i < coloredValues.Length; i++) { filtered = .97 * filtered + (rng.NextDouble() * 2 - 1) * .035; coloredValues[i] = (float)filtered; }
var coloredResult = LoopAnalyzer.Analyze(new AudioData(coloredValues, 16000, 1));
Console.WriteLine("COLORED NOISE: " + coloredResult.Candidates.Count + " " + coloredResult.Summary);
Check(coloredResult.Candidates.Count == 0, "Colored broadband noise cannot masquerade as pitched music");
var tone = new AudioData(Enumerable.Range(0, 16000 * 12).Select(i => (float)(.3 * Math.Sin(i * 2 * Math.PI * 440 / 16000))).ToArray(), 16000, 1);
Check(LoopAnalyzer.Analyze(tone).Candidates.Count == 0, "Steady tone is not advertised as rhythmic phrase detection");
Check(LoopAnalyzer.Analyze(new AudioData(new float[16000], 16000, 1)).Candidates.Count == 0, "Short clips fail gracefully");

float[] anti = new float[demo.Samples.Length], rightOnly = new float[demo.Samples.Length];
for (int f = 0; f < demo.FrameCount; f++) { anti[f * 2] = demo.Samples[f * 2]; anti[f * 2 + 1] = -anti[f * 2]; rightOnly[f * 2 + 1] = demo.Samples[f * 2]; }
Check(LoopAnalyzer.Analyze(new AudioData(anti, demo.SampleRate, 2)).Candidates.Count >= 3, "Opposite stereo phase retains per-channel energy");
Check(LoopAnalyzer.Analyze(new AudioData(rightOnly, demo.SampleRate, 2)).Candidates.Count >= 3, "Right-only audio is analyzed");

int introFrames = (int)(2.37 * demo.SampleRate);
float[] intro = new float[demo.Samples.Length + introFrames * 2];
var introRng = new Random(84);
for (int i = 0; i < introFrames * 2; i++) intro[i] = (float)((introRng.NextDouble() * 2 - 1) * .06 * (i / (double)(introFrames * 2)));
Array.Copy(demo.Samples, 0, intro, introFrames * 2, demo.Samples.Length);
var introAnalysis = LoopAnalyzer.Analyze(new AudioData(intro, demo.SampleRate, 2));
Check(introAnalysis.Candidates.Count >= 3 && Math.Abs(introAnalysis.TempoBpm - 120) < 2, "Irregular intro does not prevent detecting the following beat");
Check(introAnalysis.Candidates.Take(3).All(c => c.StartFrame >= introFrames - demo.SampleRate * .05), "Leading candidates avoid unrelated intro");

var quietMusic = VariedAudioFixtures.QuietSoftMusic();
var driftingMusic = VariedAudioFixtures.DriftingArrangement();
Check(LegacyLoopAnalyzer.Analyze(quietMusic).Candidates.Count == 0, "Saved original algorithm reproduces quiet soft-music rejection");
Check(LegacyLoopAnalyzer.Analyze(driftingMusic).Candidates.Count == 0, "Saved original algorithm reproduces tempo-drift rejection");
foreach (var fixture in new[] {
    (Name: "quiet soft keyboard and melody", Audio: quietMusic),
    (Name: "humanized swing and changing fills", Audio: VariedAudioFixtures.HumanizedSwing()),
    (Name: "drifting tempo and changing orchestration", Audio: driftingMusic),
    (Name: "irregular intro then humanized music", Audio: VariedAudioFixtures.IrregularIntroMusic()) })
{
    var result = LoopAnalyzer.Analyze(fixture.Audio);
    Console.WriteLine($"VARIED {fixture.Name}: {result.Candidates.Count} candidates; confidence {result.Confidence:F3}; {result.Classification}; {result.Summary}");
    Check(result.Candidates.Count >= 3, "Useful excerpts from " + fixture.Name);
    Check(result.Candidates.All(c => c.Duration(fixture.Audio.SampleRate) >= 4 && c.Duration(fixture.Audio.SampleRate) <= 29), "Varied suggestions respect source and duration bounds: " + fixture.Name);
    Check(result.Candidates.All(c => !string.IsNullOrEmpty(c.Method) && c.Confidence >= .4 && c.Confidence <= 1), "Suggestions expose musical method and confidence: " + fixture.Name);
}
foreach (var fixture in new[] {
    (Name: "irregular speech-like formant syllables", Audio: VariedAudioFixtures.SpeechLike()),
    (Name: "one isolated impact/chord", Audio: VariedAudioFixtures.OneOff()) })
{
    var result = LoopAnalyzer.Analyze(fixture.Audio);
    Console.WriteLine($"NEGATIVE {fixture.Name}: {result.Candidates.Count} candidates; {result.Summary}");
    Check(result.Candidates.Count == 0, "No musical phrase claim for " + fixture.Name);
}
var raisedQuiet = new AudioData(quietMusic.Samples.Select(x => x * 30).ToArray(), quietMusic.SampleRate, quietMusic.Channels);
var quietResult = LoopAnalyzer.Analyze(quietMusic);
var raisedResult = LoopAnalyzer.Analyze(raisedQuiet);
Check(quietResult.Candidates.Count == raisedResult.Candidates.Count && Math.Abs(quietResult.TempoBpm - raisedResult.TempoBpm) < .1,
    "Thirty-fold gain change does not change musical eligibility or tempo");
Console.WriteLine("GAIN STARTS " + string.Join(",", quietResult.Candidates.Select(c => c.StartFrame)) + " / " + string.Join(",", raisedResult.Candidates.Select(c => c.StartFrame)));
Check(quietResult.Candidates.Zip(raisedResult.Candidates).All(pair => Math.Abs(pair.First.StartFrame - pair.Second.StartFrame) < quietMusic.SampleRate * .03),
    "Gain-normalized phrase ranking remains stable");
var legatoAudio = VariedAudioFixtures.LegatoHarmonicTexture();
var legato = LoopAnalyzer.Analyze(legatoAudio);
Console.WriteLine($"LEGATO: {legato.Candidates.Count} candidates; {legato.Classification}; {legato.Summary}");
foreach (var c in legato.Candidates) Console.WriteLine($"  {c.Method} / {c.Confidence:F3} / {c.Beats}");
Check(legato.Candidates.Count >= 1, "Aperiodic sustained harmony can offer boundary-based excerpts");
Check(legato.Candidates.All(c => c.IsTentative && c.Beats == 0 && c.Method == "sustained harmonic-change boundaries"),
    "Sustained texture suggestions are tentative without invented beat counts");
Check(legato.TempoBpm == 0 && legato.Classification == "tentative", "No unsupported tempo is shown for sustained harmonic suggestions");
var performanceAudio = VariedAudioFixtures.DriftingArrangement(240);
var timer = System.Diagnostics.Stopwatch.StartNew();
var performance = LoopAnalyzer.Analyze(performanceAudio);
timer.Stop();
Console.WriteLine($"PERFORMANCE four-minute drifting arrangement: {timer.Elapsed.TotalMilliseconds:F0}ms; {performance.Candidates.Count} candidates.");
Check(performance.Candidates.Count >= 3 && timer.Elapsed.TotalSeconds < 20, "Four-minute representative music completes within bounded desktop budget");

LoopCandidate chosen = analysis.Candidates[0];
var raw = LoopRenderer.Render(demo, chosen.StartFrame, chosen.EndFrame);
Check(raw.FrameCount == chosen.EndFrame - chosen.StartFrame && raw.Samples[0] == demo.Samples[chosen.StartFrame * 2], "No-overlap render preserves exact selected PCM");
var overlap = LoopRenderer.Render(demo, chosen.StartFrame, chosen.EndFrame, .012);
Check(overlap.FrameCount == raw.FrameCount - (int)Math.Round(.012 * demo.SampleRate), "Overlap-add duration is explicit and sample-exact");
Check(overlap.Samples.All(x => Math.Abs(x) <= 1), "Convex crossfade does not create clipping in bounded PCM");
Check(Enumerable.Range(0, overlap.FrameCount * 2).Any(i => overlap.Samples[i] != raw.Samples[i]), "Crossfade actually changes rendered samples");
var hardEdge = new AudioData(Enumerable.Range(0, 16000).Select(i => i < 8000 ? .6f : -.6f).ToArray(), 16000, 1);
var softened = LoopRenderer.Render(hardEdge, 0, hardEdge.FrameCount, .02);
Check(Math.Abs(softened.Samples[0] - softened.Samples[^1]) < .01, "Overlap-add reduces a deliberately discontinuous wrap");
var overPeak = LoopRenderer.Render(new AudioData(new[] { 1.5f, -.75f, 0, 1.2f }, 8000, 1), 0, 4);
Check(overPeak.Samples[0] == 1 && Math.Abs(overPeak.Samples[1] + .5) < 1e-6, "Shared render applies global gain for over-range PCM");
using (var wav = new MemoryStream())
{
    WaveWriter.Write(wav, overlap);
    byte[] bytes = wav.ToArray();
    Check(System.Text.Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && System.Text.Encoding.ASCII.GetString(bytes, 8, 4) == "WAVE", "Export is genuine RIFF/WAVE");
    Check(BitConverter.ToInt16(bytes, 22) == 2 && BitConverter.ToInt32(bytes, 24) == demo.SampleRate && BitConverter.ToInt16(bytes, 34) == 16, "WAV exports PCM16 with correct channel count/sample rate");
    Check(BitConverter.ToInt32(bytes, 40) == overlap.Samples.Length * 2 && bytes.Length == 44 + overlap.Samples.Length * 2, "Export frame count matches preview PCM");
}
Throws(() => new AudioData(new[] { float.NaN }, 22050, 1), "Nonfinite PCM is rejected");
Throws(() => new AudioData(new float[3], 22050, 2), "Incomplete interleaved frame rejected");
Throws(() => LoopRenderer.Render(demo, -1, 200), "Out-of-range render rejected");
Throws(() => LoopRenderer.Render(demo, 0, 200, double.NaN), "Nonfinite overlap rejected");
Throws(() => LoopAnalyzer.Analyze(demo, new AnalysisOptions { MaxSeconds = double.NaN }), "Nonfinite options rejected");
using (var cancellation = new CancellationTokenSource())
{
    cancellation.Cancel(); bool cancelled = false;
    try { LoopAnalyzer.Analyze(demo, null, null, cancellation.Token); } catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled, "Analysis cancellation is honored");
}
Console.WriteLine($"All {checks} core checks passed.");

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace RingToneMeNow.Core
{
    /// <summary>
    /// Bounded, dependency-free heuristic loop finder. Uses multiband onset autocorrelation
    /// for tempo, a beat grid for whole-bar lengths, spectral/energy context recurrence for
    /// phrase boundaries, and a separate sample-level seam cost. It cannot prove musical form.
    /// </summary>
    internal static class LegacyLoopAnalyzer
    {
        private sealed class Features
        {
            public int Hop;
            public double[] Rms;
            public double[][] Bands;
            public double[] Onsets;
            public double MeanRms;
        }

        public static AnalysisResult Analyze(AudioData audio, AnalysisOptions options = null,
            Action<float, string> progress = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (audio == null) throw new ArgumentNullException(nameof(audio));
            options = options ?? new AnalysisOptions();
            if (!Finite(options.MinSeconds) || !Finite(options.MaxSeconds) || !Finite(options.MaxSourceSeconds) ||
                options.MinSeconds < 1 || options.MaxSeconds < options.MinSeconds || options.MaxSeconds > 120 ||
                options.MaxCandidates < 1 || options.MaxCandidates > 30 || options.MaxSourceSeconds <= 0)
                throw new ArgumentException("Invalid analysis duration or candidate limits.", nameof(options));
            if (audio.Duration > options.MaxSourceSeconds)
                throw new ArgumentException("This analysis accepts at most " + options.MaxSourceSeconds + " seconds of decoded audio.", nameof(audio));
            cancellationToken.ThrowIfCancellationRequested();
            if (audio.Duration < options.MinSeconds + .5)
                return Empty("The clip is too short for a complete phrase. Import at least " + (options.MinSeconds + .5).ToString("0.#", CultureInfo.InvariantCulture) + " seconds, or adjust a selection manually.");

            progress?.Invoke(.03f, "Measuring energy and multiband transients");
            Features features = Extract(audio, progress, cancellationToken);
            if (features.MeanRms < .0002)
                return Empty("No audible musical content was found. The source is silent or extremely quiet.");

            double onsetMean = Mean(features.Onsets);
            int transientCount = 0;
            for (int i = 1; i < features.Onsets.Length - 1; i++)
                if (features.Onsets[i] > Math.Max(.08, onsetMean * 1.4) && features.Onsets[i] >= features.Onsets[i - 1] && features.Onsets[i] > features.Onsets[i + 1]) transientCount++;
            if (transientCount < Math.Max(4, audio.Duration * .35))
                return Empty("A reliable beat could not be detected. This may be sustained sound, speech, or noise; choose and audition a range manually.");

            progress?.Invoke(.40f, "Estimating beat periodicity");
            double hopSeconds = (double)features.Hop / audio.SampleRate;
            double tempoStrength;
            double lag = FindBeatLag(features.Onsets, hopSeconds, out tempoStrength, cancellationToken);
            double bpm = 60 / (lag * hopSeconds);
            if (tempoStrength < .24)
                return new AnalysisResult { TempoBpm = bpm, Confidence = tempoStrength, Summary = "No stable rhythmic repetition was found. Choose a range manually; no automatic good-loop claim is made." };

            double phase = FindPhase(features.Onsets, lag);
            double beatFrames = lag * features.Hop;
            var found = new List<LoopCandidate>();
            int beatCount = Math.Max(0, (int)((audio.FrameCount - phase * features.Hop) / beatFrames));
            int[] phraseBeats = { 8, 16, 32, 64, 4 };
            for (int beat = 0; beat < beatCount; beat++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int gridStart = (int)Math.Round(phase * features.Hop + beat * beatFrames);
                foreach (int lengthBeats in phraseBeats)
                {
                    int start = gridStart;
                    int end = (int)Math.Round(phase * features.Hop + (beat + lengthBeats) * beatFrames);
                    double duration = (double)(end - start) / audio.SampleRate;
                    if (duration < options.MinSeconds || duration > options.MaxSeconds || end > audio.FrameCount || start < 0) continue;
                    int firstBin = start / features.Hop;
                    int endBin = Math.Min(end / features.Hop, features.Rms.Length - 1);
                    double activity = RegionActivity(features, firstBin, endBin);
                    if (activity < .32) continue;
                    double structure = ContextSimilarity(features, firstBin, endBin, Math.Max(8, (int)Math.Round(lag * 2)));
                    if (structure < .46) continue;
                    double seam = RefineSeam(audio, ref start, ref end);
                    double accent = BeatCoverage(features.Onsets, phase + beat * lag, lengthBeats, lag);
                    double rhythm = Clamp01(tempoStrength * .8 + accent * .2);
                    double phrasePreference = lengthBeats >= 16 ? 1 : lengthBeats == 8 ? .8 : .45;
                    double score = Clamp01(.43 * structure + .20 * rhythm + .20 * seam + .10 * Math.Min(1, activity) + .07 * phrasePreference);
                    found.Add(new LoopCandidate
                    {
                        StartFrame = start, EndFrame = end, Score = score, SeamScore = seam,
                        StructureScore = structure, RhythmScore = rhythm, Beats = lengthBeats,
                        Reason = lengthBeats + " beats / " + (lengthBeats / 4) + " bars (4/4 assumption); " +
                            (structure >= .8 ? "similar musical texture around both boundaries" : structure >= .55 ? "some boundary texture recurrence" : "weak structural match; audition carefully")
                    });
                }
                if (beat % 16 == 0) progress?.Invoke(.48f + .44f * beat / Math.Max(1, beatCount), "Ranking phrase boundaries and sample seams");
            }
            found.Sort((a, b) => b.Score.CompareTo(a.Score));
            var selected = new List<LoopCandidate>();
            foreach (LoopCandidate candidate in found)
            {
                bool duplicate = false;
                foreach (LoopCandidate existing in selected)
                {
                    double shorter = Math.Min(existing.EndFrame - existing.StartFrame, candidate.EndFrame - candidate.StartFrame);
                    double overlap = Math.Max(0, Math.Min(existing.EndFrame, candidate.EndFrame) - Math.Max(existing.StartFrame, candidate.StartFrame));
                    double lengthRatio = Math.Min(existing.EndFrame - existing.StartFrame, candidate.EndFrame - candidate.StartFrame) /
                        (double)Math.Max(existing.EndFrame - existing.StartFrame, candidate.EndFrame - candidate.StartFrame);
                    // Adjacent grid positions of the same phrase are redundant. Alternate phrase
                    // lengths remain useful, but candidates of any length cannot all share a start.
                    if ((overlap / shorter > .62 && lengthRatio > .82) || Math.Abs(existing.StartFrame - candidate.StartFrame) < beatFrames * .65)
                    { duplicate = true; break; }
                }
                if (!duplicate) selected.Add(candidate);
                if (selected.Count >= options.MaxCandidates) break;
            }
            double confidence = selected.Count == 0 ? tempoStrength * .5 : Clamp01(.6 * tempoStrength + .4 * selected[0].StructureScore);
            progress?.Invoke(1, "Analysis complete");
            return new AnalysisResult
            {
                Candidates = selected, TempoBpm = bpm, Confidence = confidence,
                Summary = selected.Count == 0 ? "A beat was detected, but no active complete phrase fits the duration limit. Adjust a range manually." :
                    "Estimated " + bpm.ToString("0.#", CultureInfo.InvariantCulture) + " BPM. " + selected.Count +
                    " whole-bar suggestions ranked by rhythm, boundary texture, and seam. " +
                    (confidence < .6 ? "Confidence is limited; listen before exporting." : "Audition several repeats and adjust the boundaries to taste.")
            };
        }

        private static AnalysisResult Empty(string message) => new AnalysisResult { Summary = message };
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static double Clamp01(double value) => Math.Max(0, Math.Min(1, value));
        private static double Mean(double[] values) { double sum = 0; foreach (double value in values) sum += value; return sum / Math.Max(1, values.Length); }

        private static Features Extract(AudioData audio, Action<float, string> progress, CancellationToken cancellation)
        {
            int hop = Math.Max(1, audio.SampleRate / 100);
            int count = (audio.FrameCount + hop - 1) / hop;
            var f = new Features { Hop = hop, Rms = new double[count], Bands = new[] { new double[count], new double[count], new double[count], new double[count] }, Onsets = new double[count] };
            int stride = Math.Max(1, audio.SampleRate / 11025);
            double rate = (double)audio.SampleRate / stride;
            double[] alpha = { 1 - Math.Exp(-2 * Math.PI * 160 / rate), 1 - Math.Exp(-2 * Math.PI * 650 / rate), 1 - Math.Exp(-2 * Math.PI * 2400 / rate) };
            var state = new double[3, audio.Channels];
            double rmsTotal = 0;
            for (int bin = 0; bin < count; bin++)
            {
                if (bin % 100 == 0) { cancellation.ThrowIfCancellationRequested(); progress?.Invoke(.03f + .33f * bin / count, "Measuring energy and multiband transients"); }
                int begin = bin * hop, end = Math.Min(audio.FrameCount, begin + hop), n = 0;
                double total = 0;
                double[] bandEnergy = new double[4];
                for (int frame = begin; frame < end; frame += stride)
                    for (int c = 0; c < audio.Channels; c++)
                    {
                        double sample = audio.Samples[frame * audio.Channels + c];
                        total += sample * sample;
                        for (int p = 0; p < 3; p++) state[p, c] += alpha[p] * (sample - state[p, c]);
                        double b0 = state[0, c], b1 = state[1, c] - state[0, c], b2 = state[2, c] - state[1, c], b3 = sample - state[2, c];
                        bandEnergy[0] += b0 * b0; bandEnergy[1] += b1 * b1; bandEnergy[2] += b2 * b2; bandEnergy[3] += b3 * b3;
                        n++;
                    }
                f.Rms[bin] = Math.Sqrt(total / Math.Max(1, n)); rmsTotal += f.Rms[bin];
                for (int b = 0; b < 4; b++) f.Bands[b][bin] = Math.Log(1 + 100 * Math.Sqrt(bandEnergy[b] / Math.Max(1, n)));
            }
            f.MeanRms = rmsTotal / count;
            // The absolute deadband prevents normalized random envelope fluctuations in steady
            // noise from masquerading as musical transients.
            for (int i = 1; i < count; i++)
            {
                double flux = 0;
                for (int b = 0; b < 4; b++) flux += Math.Max(0, f.Bands[b][i] - f.Bands[b][i - 1] - .055);
                f.Onsets[i] = flux;
            }
            // Standardize each feature for comparing context, without collapsing stereo to mono.
            for (int b = 0; b < 4; b++)
            {
                double mean = Mean(f.Bands[b]), variance = 0;
                for (int i = 0; i < count; i++) variance += (f.Bands[b][i] - mean) * (f.Bands[b][i] - mean);
                double scale = Math.Max(.15, Math.Sqrt(variance / count));
                for (int i = 0; i < count; i++) f.Bands[b][i] = (f.Bands[b][i] - mean) / scale;
            }
            return f;
        }

        private static double FindBeatLag(double[] onset, double hopSeconds, out double strength, CancellationToken cancellation)
        {
            int minLag = Math.Max(2, (int)Math.Round(60 / (190 * hopSeconds)));
            int maxLag = Math.Min(onset.Length / 4, (int)Math.Round(60 / (55 * hopSeconds)));
            double mean = Mean(onset);
            var centered = new double[onset.Length];
            for (int i = 0; i < onset.Length; i++) centered[i] = onset[i] - mean;
            var correlations = new double[maxLag * 3 + 2];
            for (int lag = minLag - 1; lag < correlations.Length; lag++)
            {
                cancellation.ThrowIfCancellationRequested();
                double product = 0, e1 = 0, e2 = 0;
                for (int i = lag; i < centered.Length; i++)
                { double a = centered[i], b = centered[i - lag]; product += a * b; e1 += a * a; e2 += b * b; }
                correlations[lag] = product / Math.Sqrt(Math.Max(1e-20, e1 * e2));
            }
            double bestScore = double.NegativeInfinity;
            int bestLag = minLag;
            for (int lag = minLag; lag <= maxLag; lag++)
            {
                double bpm = 60 / (lag * hopSeconds);
                double periodic = .7 * correlations[lag] + .2 * correlations[lag * 2] + .1 * correlations[lag * 3];
                double score = periodic * (.9 + .1 * Math.Exp(-Math.Pow((bpm - 120) / 48, 2)));
                if (score > bestScore) { bestScore = score; bestLag = lag; }
            }
            strength = Clamp01(.7 * correlations[bestLag] + .2 * correlations[bestLag * 2] + .1 * correlations[bestLag * 3]);
            // A small period error accumulates across a phrase. Refine the autocorrelation
            // peak by fitting the complete onset comb, rather than relying on one-bin curvature.
            double refined = bestLag, combScore = double.NegativeInfinity;
            for (int hundredths = -55; hundredths <= 55; hundredths++)
            {
                double period = bestLag + hundredths * .01;
                double candidatePhase = FindPhase(onset, period);
                double sum = 0; int n = 0;
                for (double t = candidatePhase; t < onset.Length - 2; t += period)
                {
                    int i = (int)Math.Round(t);
                    if (i < 1 || i >= onset.Length - 1) continue;
                    sum += onset[i] + .5 * (onset[i - 1] + onset[i + 1]); n++;
                }
                double score = sum / Math.Max(1, n) - Math.Abs(period - bestLag) * .00001;
                if (score > combScore) { combScore = score; refined = period; }
            }
            return refined;
        }

        private static double FindPhase(double[] onset, double lag)
        {
            double best = double.NegativeInfinity, phase = 0;
            for (int p = 0; p < (int)Math.Ceiling(lag); p++)
            {
                double sum = 0; int count = 0;
                for (double t = p; t < onset.Length - 2; t += lag)
                {
                    int i = (int)Math.Round(t);
                    if (i >= 1 && i < onset.Length - 1) { sum += onset[i] + .5 * (onset[i - 1] + onset[i + 1]); count++; }
                }
                double score = sum / Math.Max(1, count);
                if (score > best) { best = score; phase = p; }
            }
            return phase;
        }

        private static double RegionActivity(Features features, int first, int end)
        {
            double sum = 0; int active = 0;
            for (int i = first; i < end; i++) { sum += features.Rms[i]; if (features.Rms[i] > features.MeanRms * .18) active++; }
            int count = Math.Max(1, end - first);
            return Math.Min(1.3, sum / (count * Math.Max(.0001, features.MeanRms))) * active / count;
        }

        private static double ContextSimilarity(Features features, int start, int end, int context)
        {
            double error = 0; int count = 0;
            // Compare the material immediately before and after both proposed boundaries.
            // This is a structural-continuation test, distinct from a zero-crossing test.
            for (int t = -context / 2; t < context; t++)
            {
                int a = start + t, b = end + t;
                if (a < 0 || b < 0 || a >= features.Rms.Length || b >= features.Rms.Length) continue;
                for (int band = 0; band < 4; band++)
                { double diff = features.Bands[band][a] - features.Bands[band][b]; error += Math.Min(9, diff * diff); count++; }
            }
            if (count < context) return .25;
            return Math.Exp(-.55 * error / count);
        }

        private static double BeatCoverage(double[] onset, double start, int beats, double lag)
        {
            double globalMean = Mean(onset), sum = 0;
            for (int beat = 0; beat < beats; beat++)
            {
                int i = (int)Math.Round(start + beat * lag);
                double local = 0;
                for (int t = Math.Max(0, i - 2); t <= Math.Min(onset.Length - 1, i + 2); t++) local = Math.Max(local, onset[t]);
                sum += Clamp01(local / Math.Max(.08, globalMean * 3));
            }
            return sum / Math.Max(1, beats);
        }

        private static double RefineSeam(AudioData audio, ref int start, ref int end)
        {
            int radius = Math.Max(1, audio.SampleRate / 125); // +/- 8 ms, preserving whole-phrase duration.
            int bestOffset = 0;
            double best = double.NegativeInfinity;
            for (int offset = -radius; offset <= radius; offset++)
            {
                int a = start + offset, b = end + offset;
                if (a < 1 || b > audio.FrameCount - 1) continue;
                double jump = 0, slope = 0, energy = 0;
                for (int c = 0; c < audio.Channels; c++)
                {
                    double head = audio.Samples[a * audio.Channels + c];
                    double tail = audio.Samples[(b - 1) * audio.Channels + c];
                    double before = audio.Samples[(a - 1) * audio.Channels + c];
                    double next = audio.Samples[b * audio.Channels + c];
                    jump += Math.Abs(head - tail);
                    slope += Math.Abs((head - before) - (next - tail));
                    for (int j = 0; j < 16; j++)
                    {
                        int f1 = Math.Min(audio.FrameCount - 1, a + j), f2 = Math.Max(0, b - 1 - j);
                        double v1 = audio.Samples[f1 * audio.Channels + c], v2 = audio.Samples[f2 * audio.Channels + c];
                        energy += v1 * v1 + v2 * v2;
                    }
                }
                double scale = Math.Sqrt(energy / (32 * audio.Channels)) + .005;
                double value = Math.Exp(-(jump + .3 * slope) / (audio.Channels * scale)) - .012 * Math.Abs(offset) / radius;
                if (value > best) { best = value; bestOffset = offset; }
            }
            start += bestOffset; end += bestOffset;
            return Clamp01(best);
        }
    }
}

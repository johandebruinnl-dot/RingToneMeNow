using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace RingToneMeNow.Core
{
    /// <summary>
    /// Bounded, dependency-free heuristic loop finder. Gain-normalized onsets provide global
    /// and local pulse hypotheses, adaptive beat paths allow timing changes, and spectral/chroma
    /// recurrence checks harmonic boundaries. Sustained textures can yield explicitly tentative
    /// transition pairs without asserting a beat count. Musical confidence excludes seam cost.
    /// No heuristic here can prove musical form, classify every recording, or promise gaplessness.
    /// </summary>
    public static class LoopAnalyzer
    {
        private sealed class Features
        {
            public int Hop;
            public double[] Rms;
            public double[][] Bands;
            public double[] Onsets;
            public double MeanRms;
            public double[][] Chroma;
            public double[] Tonal;
            public double MusicEvidence;
            public double PitchChange;
            public double OnsetMean;
        }

        public static AnalysisResult Analyze(AudioData audio, AnalysisOptions options = null,
            Action<float, string> progress = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (audio == null) throw new ArgumentNullException(nameof(audio));
            options = options ?? new AnalysisOptions();
            ValidateOptions(options);
            if (audio.Duration > options.MaxSourceSeconds)
                throw new ArgumentException("This analysis accepts at most " + options.MaxSourceSeconds + " seconds of decoded audio.", nameof(audio));
            cancellationToken.ThrowIfCancellationRequested();
            if (audio.Duration < options.MinSeconds + .5)
                return Empty("The clip is too short for a complete phrase. Import at least " + (options.MinSeconds + .5).ToString("0.#", CultureInfo.InvariantCulture) + " seconds, or adjust a selection manually.");

            progress?.Invoke(.03f, "Measuring energy and multiband transients");
            Features features = Extract(audio, progress, cancellationToken);
            if (features.MeanRms < .00001)
                return Empty("No audible musical content was found. The source is silent or extremely quiet.");

            double onsetMean = Mean(features.Onsets);
            int transientCount = 0;
            for (int i = 1; i < features.Onsets.Length - 1; i++)
                if (features.Onsets[i] > onsetMean * 1.4 && features.Onsets[i] > .015 && features.Onsets[i] >= features.Onsets[i - 1] && features.Onsets[i] > features.Onsets[i + 1]) transientCount++;
            if (transientCount < 4 || features.PitchChange < .0003)
                return Empty("There is not enough changing musical material for a phrase suggestion. You can still choose and audition a range manually.");

            progress?.Invoke(.40f, "Estimating beat periodicity");
            double hopSeconds = (double)features.Hop / audio.SampleRate;
            double tempoStrength;
            double lag = FindBeatLag(features.Onsets, hopSeconds, out tempoStrength, cancellationToken);
            double bpm = 60 / (lag * hopSeconds);
            double beatFrames = lag * features.Hop;
            var found = new List<LoopCandidate>();
            // Stable global tempo is useful evidence, never a prerequisite for musical audio.
            if (tempoStrength >= .28)
            {
                double phase = FindPhase(features.Onsets, lag);
                var beats = new List<double>();
                for (double t = phase; t < features.Onsets.Length; t += lag) beats.Add(t);
                AddCandidates(audio, features, options, beats, 0, features.Onsets.Length, tempoStrength, bpm,
                    "steady beat and harmonic context", found, cancellationToken);
            }
            // Estimate independent local pulse hypotheses, then follow nearby onsets while
            // allowing the period to adapt. This handles human timing, tempo drift, and sections
            // whose arrangement makes one global autocorrelation peak weak.
            int window = Math.Min(features.Onsets.Length, Math.Max(600, (int)Math.Round(12 / hopSeconds)));
            int step = Math.Max(1, (int)Math.Round(7 / hopSeconds));
            double bestLocalStrength = tempoStrength;
            for (int begin = 0; begin < features.Onsets.Length - 300; begin += step)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int length = Math.Min(window, features.Onsets.Length - begin);
                if (length < 500) break;
                var localOnsets = new double[length]; Array.Copy(features.Onsets, begin, localOnsets, 0, length);
                double localStrength;
                double localLag = FindBeatLag(localOnsets, hopSeconds, out localStrength, cancellationToken, false);
                bestLocalStrength = Math.Max(bestLocalStrength, localStrength);
                double localTonal = RegionMean(features.Tonal, begin, begin + length);
                // Random noise has neither harmonic concentration nor a reliable pulse. Speech
                // needs stronger rhythmic evidence than continuous pitched musical texture.
                if (localStrength < .115 || (localTonal < .48 && localStrength < .43)) continue;
                double phase = FindPhase(localOnsets, localLag) + begin;
                var beats = FollowBeats(features, phase, localLag, Math.Min(features.Onsets.Length - 1,
                    begin + length + (int)(options.MaxSeconds / hopSeconds)));
                AddCandidates(audio, features, options, beats, begin, Math.Min(begin + step, features.Onsets.Length),
                    localStrength, 60 / (localLag * hopSeconds), "local pulse and harmonic context", found, cancellationToken);
                progress?.Invoke(.48f + .38f * begin / features.Onsets.Length, "Following local phrases and comparing harmonic boundaries");
            }
            // Legato music can have few clear attacks. If its pitched texture persists and
            // changes, use actual harmonic-change boundaries rather than arbitrary time chunks.
            bool onlyWeakPulse = true;
            foreach (var candidate in found) if (!candidate.IsTentative) { onlyWeakPulse = false; break; }
            if (onlyWeakPulse && features.MusicEvidence > .76 && features.PitchChange > .003 &&
                ContinuousActivity(features) > .84)
            {
                int before = found.Count;
                AddTextureCandidates(audio, features, options, found, cancellationToken);
                // Slowly changing harmony can create amplitude beating that resembles a pulse.
                // Prefer observed harmonic transitions over inventing a beat count in that case.
                if (found.Count > before) found.RemoveAll(candidate => candidate.Beats > 0);
            }

            // A smooth waveform seam alone must never promote noise, speech, or a single hit.
            if (features.MusicEvidence < .36 && bestLocalStrength < .43) found.Clear();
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
            double confidence = selected.Count == 0 ? 0 : selected[0].Confidence;
            bool tentative = selected.Count > 0 && selected[0].IsTentative;
            bool anyTentative = false; foreach (var candidate in selected) anyTentative |= candidate.IsTentative;
            bpm = selected.Count > 0 ? selected[0].TempoBpm : 0;
            progress?.Invoke(1, "Analysis complete");
            return new AnalysisResult
            {
                Candidates = selected, TempoBpm = bpm, Confidence = confidence,
                Classification = selected.Count == 0 ? "no-musical-evidence" : tentative ? "tentative" : "ranked",
                HasTentativeCandidates = anyTentative,
                Summary = selected.Count == 0 ? "No convincing musical phrase boundaries were found. Choose a range manually and audition it; weak global rhythm alone does not mean the recording failed." :
                    selected.Count + (tentative ? (selected.Count == 1 ? " tentative musical excerpt" : " tentative musical excerpts") : " musical phrase suggestions") +
                    " ranked by local timing, harmonic context, and seam. " +
                    (bpm > 0 ? "Local tempo around " + bpm.ToString("0.#", CultureInfo.InvariantCulture) + " BPM. " : "") +
                    (tentative ? "Timing or musical form is uncertain; audition and adjust before exporting." : "Audition several repeats and adjust the boundaries to taste.")
            };
        }

        /// <summary>
        /// Finds phrases using only the selected half-open source range. Feature extraction,
        /// context comparisons and seam refinement cannot read audio outside that range.
        /// Returned candidate endpoints are absolute source frames, suitable for rendering
        /// directly from the original audio. Neither its PCM nor the caller's options change.
        /// </summary>
        public static AnalysisResult AnalyzeRange(AudioData audio, int startFrame, int endFrame,
            AnalysisOptions options = null, Action<float, string> progress = null,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (audio == null) throw new ArgumentNullException(nameof(audio));
            if (startFrame < 0 || startFrame >= audio.FrameCount) throw new ArgumentOutOfRangeException(nameof(startFrame));
            if (endFrame <= startFrame || endFrame > audio.FrameCount) throw new ArgumentOutOfRangeException(nameof(endFrame));
            options = options ?? new AnalysisOptions();
            ValidateOptions(options);
            // Snapshot the options because this method normally runs on a worker while the UI
            // continues. The source-size limit concerns the selected region, not unrelated PCM.
            var boundedOptions = new AnalysisOptions
            {
                MinSeconds = options.MinSeconds, MaxSeconds = options.MaxSeconds,
                MaxCandidates = options.MaxCandidates, MaxSourceSeconds = options.MaxSourceSeconds
            };
            int length = endFrame - startFrame;
            double duration = (double)length / audio.SampleRate;
            if (duration > boundedOptions.MaxSourceSeconds)
                throw new ArgumentException("This analysis accepts at most " + boundedOptions.MaxSourceSeconds + " seconds in the selection.", nameof(endFrame));
            cancellationToken.ThrowIfCancellationRequested();
            string scope = "Within selection " + ((double)startFrame / audio.SampleRate).ToString("0.###", CultureInfo.InvariantCulture) +
                " to " + ((double)endFrame / audio.SampleRate).ToString("0.###", CultureInfo.InvariantCulture) + " seconds: ";
            if (duration < boundedOptions.MinSeconds + .5)
            {
                progress?.Invoke(1, "Selection analysis complete");
                cancellationToken.ThrowIfCancellationRequested();
                return new AnalysisResult
                {
                    RangeStartFrame = startFrame, RangeEndFrame = endFrame,
                    Summary = scope + "The selection is too short for phrase detection. Select at least " +
                        (boundedOptions.MinSeconds + .5).ToString("0.#", CultureInfo.InvariantCulture) + " seconds, or keep and audition your manual loop."
                };
            }

            progress?.Invoke(.01f, "Preparing selected audio only");
            var samples = new float[length * audio.Channels];
            const int copyBlock = 262144;
            int firstSample = startFrame * audio.Channels;
            for (int copied = 0; copied < samples.Length; copied += copyBlock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Array.Copy(audio.Samples, firstSample + copied, samples, copied, Math.Min(copyBlock, samples.Length - copied));
            }
            cancellationToken.ThrowIfCancellationRequested();
            var selectedAudio = new AudioData(samples, audio.SampleRate, audio.Channels);
            var result = Analyze(selectedAudio, boundedOptions,
                (fraction, message) => progress?.Invoke(fraction, "Selection: " + message), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var candidate in result.Candidates)
            {
                // Analyze's seam search uses selectedAudio's bounds, so adding the origin cannot
                // move a candidate outside the user's range or require destructive clamping.
                candidate.StartFrame += startFrame;
                candidate.EndFrame += startFrame;
            }
            result.RangeStartFrame = startFrame;
            result.RangeEndFrame = endFrame;
            result.Summary = scope + result.Summary;
            progress?.Invoke(1, "Selection analysis complete");
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }

        private static void ValidateOptions(AnalysisOptions options)
        {
            if (!Finite(options.MinSeconds) || !Finite(options.MaxSeconds) || !Finite(options.MaxSourceSeconds) ||
                options.MinSeconds < 1 || options.MaxSeconds < options.MinSeconds || options.MaxSeconds > 120 ||
                options.MaxCandidates < 1 || options.MaxCandidates > 30 || options.MaxSourceSeconds <= 0)
                throw new ArgumentException("Invalid analysis duration or candidate limits.", nameof(options));
        }

        private static AnalysisResult Empty(string message) => new AnalysisResult { Summary = message };
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static double Clamp01(double value) => Math.Max(0, Math.Min(1, value));
        private static double Mean(double[] values) { double sum = 0; foreach (double value in values) sum += value; return sum / Math.Max(1, values.Length); }

        private static double RegionMean(double[] values, int begin, int end)
        {
            double sum = 0; end = Math.Min(values.Length, end); begin = Math.Max(0, begin);
            for (int i = begin; i < end; i++) sum += values[i];
            return sum / Math.Max(1, end - begin);
        }

        private static double ContinuousActivity(Features features)
        {
            int active = 0;
            foreach (double value in features.Rms) if (value > features.MeanRms * .25) active++;
            return (double)active / features.Rms.Length;
        }

        private static List<double> FollowBeats(Features features, double seed, double period, int end)
        {
            var beats = new List<double>();
            double reference = period, current = seed;
            while (current < end)
            {
                beats.Add(current);
                double expected = current + period;
                if (expected >= end) break;
                int radius = Math.Max(3, (int)Math.Round(period * .17));
                double best = double.NegativeInfinity, next = expected;
                for (int bin = Math.Max((int)current + 1, (int)Math.Round(expected) - radius); bin <= Math.Min(end - 1, (int)Math.Round(expected) + radius); bin++)
                {
                    double normalized = features.Onsets[bin] / Math.Max(.002, features.OnsetMean);
                    double distance = (bin - expected) / radius;
                    double score = Math.Min(5, normalized) - .7 * distance * distance;
                    if (score > best) { best = score; next = bin; }
                }
                period = Math.Max(reference * .82, Math.Min(reference * 1.18, period * .9 + (next - current) * .1));
                current = next;
            }
            return beats;
        }

        private static void AddCandidates(AudioData audio, Features features, AnalysisOptions options, List<double> beats,
            int coreBegin, int coreEnd, double pulseStrength, double tempoBpm, string method,
            List<LoopCandidate> found, CancellationToken cancellation)
        {
            int[] phraseBeats = { 8, 16, 32, 64, 4 };
            for (int beat = 0; beat < beats.Count; beat++)
            {
                if (beats[beat] < coreBegin || beats[beat] >= coreEnd) continue;
                cancellation.ThrowIfCancellationRequested();
                foreach (int length in phraseBeats)
                {
                    if (beat + length >= beats.Count) continue;
                    int start = (int)Math.Round(beats[beat] * features.Hop), end = (int)Math.Round(beats[beat + length] * features.Hop);
                    double duration = (double)(end - start) / audio.SampleRate;
                    if (duration < options.MinSeconds || duration > options.MaxSeconds || end >= audio.FrameCount) continue;
                    int first = start / features.Hop, last = end / features.Hop;
                    double activity = RegionActivity(features, first, last);
                    if (activity < .38) continue;
                    double structure = ContextSimilarity(features, first, last, Math.Max(8, (int)((beats[beat + length] - beats[beat]) / length * 1.5)));
                    double tonal = RegionMean(features.Tonal, first, last);
                    double rhythm = Clamp01(pulseStrength);
                    double confidence = Clamp01(.40 * rhythm + .36 * structure + .24 * tonal);
                    // These gates concern musical material, not sample seam smoothness. Low local
                    // timing confidence can still produce an explicitly tentative harmonic match.
                    if (structure < .49 || confidence < .46 || (rhythm < .21 && ContinuousRegion(features, first, last) < .8)) continue;
                    double seam = RefineSeam(audio, ref start, ref end);
                    bool tentative = rhythm < .37 || structure < .68 || confidence < .66;
                    double phrasePreference = length >= 16 ? 1 : length == 8 ? .8 : .45;
                    double score = .64 * confidence + .23 * structure + .08 * seam + .05 * phrasePreference;
                    found.Add(new LoopCandidate
                    {
                        StartFrame = start, EndFrame = end, Score = score, SeamScore = seam, StructureScore = structure,
                        RhythmScore = rhythm, Beats = length, Confidence = confidence, IsTentative = tentative,
                        TempoBpm = tempoBpm, Method = method,
                        Reason = (tentative ? "Tentative: " : "") + length + " local beats / " + length / 4 +
                            " bars (4/4 hypothesis); " + (structure > .76 ? "similar harmonic and energy context at the boundaries" : "partial harmonic boundary match; adjust by ear")
                    });
                }
            }
        }

        private static double ContinuousRegion(Features features, int begin, int end)
        {
            double local = RegionMean(features.Rms, begin, end); int active = 0;
            for (int i = begin; i < end; i++) if (features.Rms[i] > local * .25) active++;
            return (double)active / Math.Max(1, end - begin);
        }

        private static void AddTextureCandidates(AudioData audio, Features features, AnalysisOptions options,
            List<LoopCandidate> found, CancellationToken cancellation)
        {
            var boundaries = new List<int>();
            int separation = Math.Max(1, audio.SampleRate / features.Hop / 3), previous = -separation;
            for (int i = 8; i < features.Onsets.Length - 8; i++)
            {
                double change = 1 - ChromaCosine(features, i - 6, i + 6);
                if (change > .025 && features.Onsets[i] > features.OnsetMean && i - previous >= separation)
                { boundaries.Add(i); previous = i; }
            }
            var pairs = new List<Tuple<int, int, double>>();
            for (int a = 0; a < boundaries.Count; a++)
            {
                cancellation.ThrowIfCancellationRequested();
                for (int b = a + 1; b < boundaries.Count; b++)
                {
                    double seconds = (boundaries[b] - boundaries[a]) * (double)features.Hop / audio.SampleRate;
                    if (seconds < options.MinSeconds) continue;
                    if (seconds > options.MaxSeconds) break;
                    double structure = ContextSimilarity(features, boundaries[a], boundaries[b], 40);
                    if (structure < .78) continue;
                    pairs.Add(Tuple.Create(boundaries[a], boundaries[b], structure));
                }
            }
            pairs.Sort((a, b) => b.Item3.CompareTo(a.Item3));
            // Seam refinement is sample-domain work; bound it independently of source length.
            for (int i = 0; i < Math.Min(128, pairs.Count); i++)
            {
                cancellation.ThrowIfCancellationRequested();
                int start = pairs[i].Item1 * features.Hop, end = pairs[i].Item2 * features.Hop;
                double structure = pairs[i].Item3, seam = RefineSeam(audio, ref start, ref end);
                double confidence = Math.Min(.57, .34 * structure + .23 * features.MusicEvidence);
                found.Add(new LoopCandidate { StartFrame = start, EndFrame = end, Score = .8 * confidence + .15 * structure + .05 * seam,
                    Confidence = confidence, IsTentative = true, StructureScore = structure, SeamScore = seam,
                    Method = "sustained harmonic-change boundaries", Reason = "Tentative harmonic transition match; no reliable beat count. Adjust and audition by ear." });
            }
        }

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
                for (int b = 0; b < 4; b++) f.Bands[b][bin] = Math.Sqrt(bandEnergy[b] / Math.Max(1, n));
            }
            f.MeanRms = rmsTotal / count;
            double floor = Math.Max(1e-9, f.MeanRms * .003);
            for (int b = 0; b < 4; b++)
                for (int i = 0; i < count; i++) f.Bands[b][i] = Math.Log(Math.Max(floor, f.Bands[b][i]));
            // Relative log energy is gain invariant. A short difference captures soft attacks;
            // harmonic evidence later keeps stationary noise out, instead of an amplitude gate.
            double[] rawOnsets = new double[count];
            for (int i = 4; i < count; i++)
            {
                double flux = 0;
                for (int b = 0; b < 4; b++)
                    flux += Math.Max(0, (f.Bands[b][i] + f.Bands[b][i - 1] - f.Bands[b][i - 3] - f.Bands[b][i - 4]) * .5 - .025);
                rawOnsets[i] = flux;
            }
            for (int i = 1; i < count - 1; i++) f.Onsets[i] = .25 * rawOnsets[i - 1] + .5 * rawOnsets[i] + .25 * rawOnsets[i + 1];
            f.OnsetMean = Mean(f.Onsets);
            // Standardize each feature for comparing context, without collapsing stereo to mono.
            for (int b = 0; b < 4; b++)
            {
                double mean = Mean(f.Bands[b]), variance = 0;
                for (int i = 0; i < count; i++) variance += (f.Bands[b][i] - mean) * (f.Bands[b][i] - mean);
                double scale = Math.Max(.08, Math.Sqrt(variance / count));
                for (int i = 0; i < count; i++) f.Bands[b][i] = (f.Bands[b][i] - mean) / scale;
            }
            progress?.Invoke(.36f, "Comparing pitched texture and harmonic context");
            HarmonicFeatures.Extract(audio, hop, count, out f.Chroma, out f.Tonal, cancellation);
            double tonalSum = 0, changeSum = 0; int activeCount = 0;
            for (int i = 25; i < count; i += 4)
            {
                if (f.Rms[i] < f.MeanRms * .2) continue;
                tonalSum += f.Tonal[i]; changeSum += 1 - ChromaCosine(f, i, i - 24); activeCount++;
            }
            f.MusicEvidence = tonalSum / Math.Max(1, activeCount);
            f.PitchChange = changeSum / Math.Max(1, activeCount);
            return f;
        }

        private static double FindBeatLag(double[] onset, double hopSeconds, out double strength, CancellationToken cancellation, bool refine = true)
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
            if (!refine) return bestLag;
            // A small period error accumulates across a phrase. Refine the autocorrelation
            // peak by fitting the complete onset comb, rather than relying on one-bin curvature.
            double refined = bestLag, combScore = double.NegativeInfinity;
            for (int hundredths = -55; hundredths <= 55; hundredths++)
            {
                cancellation.ThrowIfCancellationRequested();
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
            double error = 0, chroma = 0; int count = 0, chromaCount = 0;
            // Compare the material immediately before and after both proposed boundaries.
            // This is a structural-continuation test, distinct from a zero-crossing test.
            for (int t = -context / 2; t < context; t++)
            {
                int a = start + t, b = end + t;
                if (a < 0 || b < 0 || a >= features.Rms.Length || b >= features.Rms.Length) continue;
                for (int band = 0; band < 4; band++)
                { double diff = features.Bands[band][a] - features.Bands[band][b]; error += Math.Min(9, diff * diff); count++; }
                // A small context tolerance handles soft/humanized attacks without shifting the
                // chosen phrase endpoints to unrelated moments.
                double match = 0;
                for (int delta = -3; delta <= 3; delta++)
                    if (b + delta >= 0 && b + delta < features.Rms.Length) match = Math.Max(match, ChromaCosine(features, a, b + delta));
                chroma += match; chromaCount++;
            }
            if (count < context) return .25;
            return .45 * Math.Exp(-.55 * error / count) + .55 * chroma / Math.Max(1, chromaCount);
        }

        private static double ChromaCosine(Features features, int a, int b)
        {
            double dot = 0, energyA = 0, energyB = 0;
            for (int p = 0; p < 12; p++)
            {
                double x = features.Chroma[p][a], y = features.Chroma[p][b];
                dot += x * y; energyA += x * x; energyB += y * y;
            }
            return energyA > 1e-12 && energyB > 1e-12 ? Clamp01(dot / Math.Sqrt(energyA * energyB)) : 0;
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
                double scale = Math.Max(1e-12, Math.Sqrt(energy / (32 * audio.Channels)));
                double value = Math.Exp(-(jump + .3 * slope) / (audio.Channels * scale)) - .012 * Math.Abs(offset) / radius;
                if (value > best) { best = value; bestOffset = offset; }
            }
            start += bestOffset; end += bestOffset;
            return Clamp01(best);
        }
    }
}

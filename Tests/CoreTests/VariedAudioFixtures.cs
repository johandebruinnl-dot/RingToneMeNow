using System;
using System.Collections.Generic;
using RingToneMeNow.Core;

/// <summary>
/// Original deterministic compositions for algorithm regression. These are signal fixtures,
/// not recordings of songs, instruments, or speech, and do not establish real-world accuracy.
/// Each positive case has beat/harmony evidence without requiring exact waveform repetition.
/// </summary>
internal static class VariedAudioFixtures
{
    // Continuously voiced, aperiodic pad progression. Real harmonic changes define boundaries;
    // it has no drum beat and no fixed-duration phrase that a tempo grid can safely assert.
    public static AudioData LegatoHarmonicTexture(int sampleRate = 16000)
    {
        double[] changes = { 0, 3.7, 7.9, 11.4, 16.2, 20.8, 24.3, 29.1, 33.6, 38.4, 43 };
        int[][] chords = { new[] { 48, 55, 60, 64 }, new[] { 45, 52, 57, 60 }, new[] { 41, 48, 53, 57 }, new[] { 43, 50, 55, 59 } };
        float[] samples = new float[43 * sampleRate];
        int section = 0;
        for (int frame = 0; frame < samples.Length; frame++)
        {
            double time = (double)frame / sampleRate;
            while (section + 1 < changes.Length - 1 && time >= changes[section + 1]) section++;
            double blend = Math.Min(1, (time - changes[section]) / .55);
            blend = .5 - .5 * Math.Cos(Math.PI * blend);
            double value = 0;
            for (int note = 0; note < 4; note++)
            {
                double current = 440 * Math.Pow(2, (chords[section % 4][note] - 69) / 12.0);
                double previous = 440 * Math.Pow(2, (chords[(section + 3) % 4][note] - 69) / 12.0);
                value += Math.Sin(2 * Math.PI * current * time) * blend + Math.Sin(2 * Math.PI * previous * time) * (1 - blend);
            }
            samples[frame] = (float)(value * .045);
        }
        return new AudioData(samples, sampleRate, 1);
    }
    /// <summary>98 BPM soft keyboard chords and a changing melody, no click track or drums.
    /// Broad 85 ms attacks and low RMS expose gain-sensitive onset gates.</summary>
    internal static AudioData QuietSoftMusic(double seconds = 40, int sampleRate = 16000)
    {
        var synth = new Synth(seconds, sampleRate, 2);
        double beat = 60.0 / 98;
        int[] roots = { 48, 53, 57, 55, 50, 53, 55, 48 };
        int[] degrees = { 0, 4, 7, 11, 7, 2, 9, 4, 12, 7, 5, 2, 9, 4, 7, 0 };
        for (int index = 0; index * beat < seconds; index++)
        {
            double start = .18 + index * beat;
            int root = roots[(index / 4) % roots.Length];
            if (index % 4 == 0)
            {
                synth.Note(start, beat * 4.35, root, .15, .085, .35, -.2);
                synth.Note(start + .014, beat * 4.2, root + 4, .09, .10, .32, .25);
                synth.Note(start + .026, beat * 4.1, root + 7, .08, .11, .30, .4);
            }
            // The degree cycle and changing chord cycle have different lengths; phrases
            // are coherent without being exact copies of the same eight-second waveform.
            int degree = degrees[(index + index / 19) % degrees.Length];
            if (index % 11 != 8)
                synth.Note(start + .025, beat * .94, root + 12 + degree, .10, .075, .22, index % 2 == 0 ? -.3 : .3);
        }
        return synth.Finish(.0015);
    }

    /// <summary>108 BPM jazz-like keyboard/bass/drums. Beat jitter, swung offbeats,
    /// changing drum fills and non-repeated melody prevent exact-onset autocorrelation.</summary>
    internal static AudioData HumanizedSwing(double seconds = 40, int sampleRate = 16000)
    {
        var synth = new Synth(seconds, sampleRate, 2);
        var random = new Random(15204);
        double period = 60.0 / 108;
        int[] roots = { 45, 50, 53, 52, 48, 53, 47, 52 };
        int[] scale = { 0, 2, 3, 5, 7, 9, 10, 12 };
        for (int index = 0; index * period < seconds; index++)
        {
            double start = .20 + index * period + (random.NextDouble() - .5) * .035;
            int root = roots[(index / 4) % roots.Length];
            if (index % 4 == 0)
            {
                synth.Note(start, period * 2.7, root + 12, .12, .03, .22, -.3);
                synth.Note(start + .009, period * 2.6, root + 15, .085, .035, .20, .15);
                synth.Note(start + .018, period * 2.5, root + 19, .085, .04, .20, .4);
            }
            synth.Note(start, period * .85, root + (index % 2) * 7 - 12, .20, .015, .10, 0);
            synth.Kick(start, .22 + .025 * (index % 4 == 0 ? 1 : 0));
            if (index % 2 == 1) synth.Noise(start + .006, .12, .11, 137 * index + 48);
            synth.Noise(start, .035, .025, 1000 + index);
            synth.Noise(start + period * .64, .032, .022, 2000 + index);
            int degree = scale[(index * 3 + index / 7) % scale.Length];
            synth.Note(start + period * .08, period * .54, root + 24 + degree, .10, .018, .15, -.1);
            if (index % 3 != 1)
                synth.Note(start + period * .65, period * .30, root + 24 + scale[(index + 2) % scale.Length], .075, .02, .10, .35);
            if (index % 16 == 15) synth.Noise(start + period * .82, .08, .075, 534 + index);
        }
        return synth.Finish(.105);
    }

    /// <summary>Accelerating 100-to-114 BPM ensemble with changing harmony and arrangement.
    /// It has local beat continuity but no single global beat period or repeated melody.</summary>
    internal static AudioData DriftingArrangement(double seconds = 40, int sampleRate = 16000)
    {
        var synth = new Synth(seconds, sampleRate, 2);
        var random = new Random(49118);
        int[] roots = { 48, 53, 57, 55, 46, 51, 56, 54, 50, 55, 59, 57 };
        int[] degrees = { 0, 4, 7, 9, 12, 7, 2, 5, 11, 14, 9, 4, 7, 12, 5, 2, 16 };
        int index = 0;
        for (double nominal = .25; nominal < seconds; index++)
        {
            double bpm = 100 + 14 * nominal / seconds;
            double period = 60 / bpm;
            double start = nominal + (random.NextDouble() - .5) * .015;
            int bar = index / 4, root = roots[bar % roots.Length];
            int third = bar % 3 == 2 ? 3 : 4;
            if (index % 4 == 0)
            {
                synth.Note(start, period * 4.1, root, .12, .12, .3, -.3);
                synth.Note(start + .013, period * 4, root + third, .09, .15, .3, .25);
                synth.Note(start + .021, period * 3.9, root + 7, .08, .17, .25, .4);
            }
            synth.Note(start, period * .83, root - 12 + (index % 4 == 2 ? 7 : 0), .18, .025, .12, -.05);
            int degree = degrees[(index + index / 9) % degrees.Length];
            if (index % 13 != 7)
                synth.Note(start + period * .05, period * .78, root + 12 + degree, .12, .045, .14, .2);
            // Several bars have a softer, half-time arrangement, rather than an identical
            // persistent kick at every nominal beat.
            if (index % 2 == 0 || bar % 3 == 1) synth.Kick(start, .19);
            if (index % 4 == 1 || index % 4 == 3) synth.Noise(start + .01, .12, .095, index * 883 + 7);
            if (bar % 4 != 2) synth.Noise(start + period * .52, .045, .035, index * 433 + 4);
            nominal += period;
        }
        return synth.Finish(.11);
    }

    /// <summary>A nonperiodic 3.17-second chirp/hiss intro followed by humanized swing.</summary>
    internal static AudioData IrregularIntroMusic(double seconds = 40, int sampleRate = 16000)
    {
        const double intro = 3.17;
        if (seconds <= intro + 1) throw new ArgumentOutOfRangeException(nameof(seconds));
        var music = HumanizedSwing(seconds - intro, sampleRate);
        float[] output = new float[(int)(seconds * sampleRate) * 2];
        int introFrames = (int)(intro * sampleRate);
        var random = new Random(7341);
        for (int frame = 0; frame < introFrames; frame++)
        {
            double time = frame / (double)sampleRate;
            double envelope = .018 * Math.Sin(Math.PI * time / intro);
            double value = envelope * ((random.NextDouble() * 2 - 1) * .25 + Math.Sin(2 * Math.PI * (170 * time + 130 * time * time)));
            output[frame * 2] = (float)value;
            output[frame * 2 + 1] = (float)(value * .8);
        }
        Array.Copy(music.Samples, 0, output, introFrames * 2, Math.Min(music.Samples.Length, output.Length - introFrames * 2));
        return new AudioData(output, sampleRate, 2);
    }

    /// <summary>Irregular synthesized voiced/unvoiced syllable-like bursts with formants,
    /// changing pitch, and pauses. This is a negative signal fixture, not actual speech.</summary>
    internal static AudioData SpeechLike(double seconds = 40, int sampleRate = 16000)
    {
        float[] output = new float[(int)(seconds * sampleRate)];
        var random = new Random(831177);
        int syllable = 0;
        for (double start = .4; start < seconds; syllable++)
        {
            double duration = .11 + random.NextDouble() * .30;
            double f0 = 105 + random.NextDouble() * 115;
            double firstFormant = 360 + random.NextDouble() * 520;
            double secondFormant = 1100 + random.NextDouble() * 1150;
            double phase = 0;
            int first = (int)(start * sampleRate), count = Math.Min((int)(duration * sampleRate), output.Length - first);
            for (int index = 0; index < count; index++)
            {
                double local = index / (double)sampleRate;
                phase += 2 * Math.PI * f0 * (1 + .15 * local / duration) / sampleRate;
                double voice = 0;
                for (int harmonic = 1; harmonic <= 18; harmonic++)
                {
                    double frequency = f0 * harmonic;
                    double weight = Math.Exp(-Math.Pow((frequency - firstFormant) / 230, 2)) +
                        .65 * Math.Exp(-Math.Pow((frequency - secondFormant) / 320, 2));
                    voice += Math.Sin(phase * harmonic) * weight / Math.Sqrt(harmonic);
                }
                double envelope = Math.Pow(Math.Sin(Math.PI * local / duration), .7);
                double noise = (random.NextDouble() * 2 - 1) * (syllable % 4 == 1 ? .12 : .025);
                output[first + index] += (float)((voice * .12 + noise) * envelope);
            }
            start += duration + .035 + random.NextDouble() * .22 + (syllable % 5 == 4 ? .35 + random.NextDouble() * .45 : 0);
        }
        return new AudioData(output, sampleRate, 1);
    }

    /// <summary>A single isolated impact and decaying chord in otherwise silent material.</summary>
    internal static AudioData OneOff(double seconds = 40, int sampleRate = 16000)
    {
        var synth = new Synth(seconds, sampleRate, 1);
        double start = Math.Min(4.3, seconds * .25);
        synth.Kick(start, .4);
        synth.Noise(start, .18, .15, 5181);
        synth.Note(start, 1.1, 48, .25, .005, .1, 0);
        synth.Note(start, .95, 55, .15, .005, .1, 0);
        return synth.Finish(.035);
    }

    private sealed class Synth
    {
        private readonly float[] samples;
        private readonly int rate, channels;

        public Synth(double seconds, int sampleRate, int channelCount)
        {
            if (seconds <= 0 || seconds > 600 || sampleRate < 8000 || sampleRate > 96000) throw new ArgumentOutOfRangeException(nameof(seconds));
            rate = sampleRate; channels = channelCount;
            samples = new float[(int)(seconds * rate) * channels];
        }

        public void Note(double start, double duration, int midi, double gain, double attack, double release, double pan)
        {
            double hz = 440 * Math.Pow(2, (midi - 69) / 12.0);
            int first = Math.Max(0, (int)(start * rate)), count = Math.Min((int)(duration * rate), samples.Length / channels - first);
            for (int index = 0; index < count; index++)
            {
                double local = index / (double)rate;
                double onset = Math.Sin(Math.PI / 2 * Math.Min(1, local / Math.Max(.001, attack)));
                double ending = Math.Min(1, (duration - local) / Math.Max(.001, release));
                double decay = .55 + .45 * Math.Exp(-local * 3);
                double value = (Math.Sin(2 * Math.PI * hz * local) + .18 * Math.Sin(4 * Math.PI * hz * local) + .05 * Math.Sin(6 * Math.PI * hz * local)) * gain * onset * ending * decay;
                Add(first + index, value, pan);
            }
        }

        public void Kick(double start, double gain)
        {
            const double duration = .18;
            int first = Math.Max(0, (int)(start * rate)), count = Math.Min((int)(duration * rate), samples.Length / channels - first);
            for (int index = 0; index < count; index++)
            {
                double local = index / (double)rate;
                double phase = 2 * Math.PI * (49 * local + 2.2 * (1 - Math.Exp(-local * 25)));
                Add(first + index, Math.Sin(phase) * Math.Exp(-local * 24) * gain, 0);
            }
        }

        public void Noise(double start, double duration, double gain, int seed)
        {
            uint state = unchecked((uint)seed + 0x6d2b79f5u);
            int first = Math.Max(0, (int)(start * rate)), count = Math.Min((int)(duration * rate), samples.Length / channels - first);
            double previous = 0;
            for (int index = 0; index < count; index++)
            {
                state ^= state << 13; state ^= state >> 17; state ^= state << 5;
                double noise = state / (double)uint.MaxValue * 2 - 1;
                double high = (noise - previous) * .6; previous = noise;
                Add(first + index, high * Math.Exp(-index / (double)rate * 35) * gain, .15);
            }
        }

        private void Add(int frame, double value, double pan)
        {
            if (channels == 1) samples[frame] += (float)value;
            else
            {
                samples[frame * 2] += (float)(value * (1 - Math.Max(0, pan) * .55));
                samples[frame * 2 + 1] += (float)(value * (1 + Math.Min(0, pan) * .55));
            }
        }

        public AudioData Finish(double rms)
        {
            double energy = 0, peak = 0;
            foreach (float sample in samples) { energy += sample * sample; peak = Math.Max(peak, Math.Abs(sample)); }
            double measured = Math.Sqrt(energy / Math.Max(1, samples.Length));
            double gain = Math.Min(rms / Math.Max(1e-12, measured), .95 / Math.Max(1e-12, peak));
            for (int index = 0; index < samples.Length; index++) samples[index] = (float)(samples[index] * gain);
            return new AudioData(samples, rate, channels);
        }
    }
}

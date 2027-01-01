using System;
using System.Threading;

namespace RingToneMeNow.Core
{
    /// <summary>Short-time spectral flatness and normalized pitch-class context. Stereo energy
    /// is never summed with its opposite phase. Fixed FFT size keeps processing bounded.</summary>
    internal static class HarmonicFeatures
    {
        public static void Extract(AudioData audio, int hop, int count, out double[][] chroma,
            out double[] tonal, CancellationToken cancellation)
        {
            const int size = 2048;
            chroma = new double[12][];
            for (int b = 0; b < 12; b++) chroma[b] = new double[count];
            tonal = new double[count];
            double[] real = new double[size], imaginary = new double[size];
            double[] powers = new double[size / 2];
            int stride = Math.Max(1, audio.SampleRate / 11025);
            double rate = (double)audio.SampleRate / stride;
            int selectedChannel = 0;
            double bestEnergy = -1;
            for (int c = 0; c < audio.Channels; c++)
            {
                double energy = 0;
                for (int f = 0; f < audio.FrameCount; f += 97) { double x = audio.Samples[f * audio.Channels + c]; energy += x * x; }
                if (energy > bestEnergy) { bestEnergy = energy; selectedChannel = c; }
            }
            for (int bin = 0; bin < count; bin += 4)
            {
                if ((bin & 255) == 0) cancellation.ThrowIfCancellationRequested();
                int first = bin * hop - size * stride / 2;
                for (int i = 0; i < size; i++)
                {
                    int frame = first + i * stride;
                    double x = frame >= 0 && frame < audio.FrameCount ? audio.Samples[frame * audio.Channels + selectedChannel] : 0;
                    real[i] = x * (.5 - .5 * Math.Cos(2 * Math.PI * i / (size - 1))); imaginary[i] = 0;
                }
                Transform(real, imaginary);
                for (int k = 0; k < powers.Length; k++) powers[k] = real[k] * real[k] + imaginary[k] * imaginary[k];
                double powerSum = 0, logSum = 0;
                int spectralCount = 0;
                double[] pitch = new double[12];
                for (int k = 1; k < size / 2; k++)
                {
                    double hz = k * rate / size;
                    if (hz < 80 || hz > 4500) continue;
                    double power = powers[k];
                    powerSum += power; logSum += Math.Log(Math.Max(1e-24, power)); spectralCount++;
                    if (hz >= 125 && hz <= 2100)
                    {
                        double note = 69 + 12 * Math.Log(hz / 440, 2);
                        int semitone = (int)Math.Round(note);
                        double weight = Math.Max(0, 1 - Math.Abs(note - semitone) * 1.6);
                        pitch[(semitone % 12 + 12) % 12] += Math.Sqrt(power) * weight;
                    }
                }
                double average = powerSum / Math.Max(1, spectralCount);
                double flatness = average > 1e-20 ? Math.Exp(logSum / spectralCount) / average : 1;
                // A finite-window white-noise spectrum has flatness near .56, not one.
                double evidence = Clamp((.57 - flatness) / .48);
                // Broad spectral colour is not harmonicity: pink/filtered noise can have low
                // flatness too. Require energy concentrated in narrow local spectral peaks.
                double peakEnergy = 0;
                for (int k = 9; k < powers.Length - 9; k++)
                {
                    double hz = k * rate / size;
                    if (hz < 80 || hz > 4500 || powers[k] < powers[k - 1] || powers[k] <= powers[k + 1]) continue;
                    double neighborhood = 0;
                    for (int delta = 3; delta <= 8; delta++) neighborhood += powers[k - delta] + powers[k + delta];
                    if (powers[k] > neighborhood / 12 * 4) peakEnergy += powers[k - 1] + powers[k] + powers[k + 1];
                }
                evidence = Math.Min(evidence, .15 + .85 * Clamp((peakEnergy / Math.Max(1e-24, powerSum) - .10) / .5));
                double norm = 0; foreach (double x in pitch) norm += x * x;
                norm = Math.Sqrt(norm);
                for (int t = bin; t < Math.Min(count, bin + 4); t++)
                {
                    tonal[t] = evidence;
                    for (int b = 0; b < 12; b++) chroma[b][t] = norm > 1e-12 ? pitch[b] / norm : 0;
                }
            }
        }

        private static double Clamp(double value) => Math.Max(0, Math.Min(1, value));
        private static void Transform(double[] real, double[] imaginary)
        {
            int n = real.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double x = real[i]; real[i] = real[j]; real[j] = x; }
            }
            for (int width = 2; width <= n; width <<= 1)
            {
                double angle = -2 * Math.PI / width, wrStep = Math.Cos(angle), wiStep = Math.Sin(angle);
                for (int first = 0; first < n; first += width)
                {
                    double wr = 1, wi = 0;
                    for (int j = 0; j < width / 2; j++)
                    {
                        int even = first + j, odd = even + width / 2;
                        double tr = wr * real[odd] - wi * imaginary[odd], ti = wr * imaginary[odd] + wi * real[odd];
                        real[odd] = real[even] - tr; imaginary[odd] = imaginary[even] - ti;
                        real[even] += tr; imaginary[even] += ti;
                        double next = wr * wrStep - wi * wiStep; wi = wr * wiStep + wi * wrStep; wr = next;
                    }
                }
            }
        }
    }
}

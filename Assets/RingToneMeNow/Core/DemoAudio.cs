using System;

namespace RingToneMeNow.Core
{
    /// <summary>Original deterministic test music: five repetitions of a four-bar, 120 BPM phrase.</summary>
    public static class DemoAudio
    {
        public static AudioData Create(int sampleRate = 22050)
        {
            const double duration = 40;
            float[] pcm = new float[(int)(duration * sampleRate) * 2];
            int[] roots = { 48, 53, 55, 48 };
            int[] melody = { 72, 76, 79, 76, 77, 81, 84, 81, 79, 83, 86, 83, 79, 76, 74, 72 };
            uint rng = 823497;
            for (int frame = 0; frame < pcm.Length / 2; frame++)
            {
                double time = (double)frame / sampleRate;
                int beat = (int)(time * 2), bar = (beat / 4) % 4;
                double inBeat = time - beat * .5;
                double bassHz = 440 * Math.Pow(2, (roots[bar] - 69) / 12.0);
                double bass = .19 * Math.Sin(2 * Math.PI * bassHz * time) * Math.Exp(-inBeat * 5);
                double noteHz = 440 * Math.Pow(2, (melody[beat % 16] - 69) / 12.0);
                double pluck = .13 * (Math.Sin(2 * Math.PI * noteHz * time) + .2 * Math.Sin(4 * Math.PI * noteHz * time)) * Math.Exp(-inBeat * 8);
                double kick = .30 * Math.Sin(2 * Math.PI * (47 * inBeat + 1.9 * (1 - Math.Exp(-25 * inBeat)))) * Math.Exp(-inBeat * 22);
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                double noise = (rng / (double)uint.MaxValue * 2 - 1);
                double hatPhase = time % .25;
                double hat = noise * .035 * Math.Exp(-hatPhase * 90);
                double snare = beat % 2 == 1 ? noise * .13 * Math.Exp(-inBeat * 35) : 0;
                double sample = bass + pluck + kick + hat + snare;
                pcm[frame * 2] = (float)(sample + pluck * .12);
                pcm[frame * 2 + 1] = (float)(sample - pluck * .12);
            }
            return new AudioData(pcm, sampleRate, 2);
        }
    }
}

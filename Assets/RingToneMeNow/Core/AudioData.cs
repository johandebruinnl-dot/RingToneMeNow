using System;

namespace RingToneMeNow.Core
{
    /// <summary>Decoded, interleaved PCM. A frame contains one sample per channel.</summary>
    public sealed class AudioData
    {
        public float[] Samples { get; }
        public int SampleRate { get; }
        public int Channels { get; }
        public int FrameCount => Samples.Length / Channels;
        public double Duration => (double)FrameCount / SampleRate;

        public AudioData(float[] samples, int sampleRate, int channels)
        {
            if (samples == null) throw new ArgumentNullException(nameof(samples));
            if (sampleRate < 8000 || sampleRate > 192000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            if (channels < 1 || channels > 8) throw new ArgumentOutOfRangeException(nameof(channels));
            if (samples.Length == 0 || samples.Length % channels != 0)
                throw new ArgumentException("PCM must contain complete, nonempty interleaved frames.", nameof(samples));
            for (int i = 0; i < samples.Length; i++)
                if (float.IsNaN(samples[i]) || float.IsInfinity(samples[i]))
                    throw new ArgumentException("PCM contains non-finite samples.", nameof(samples));
            Samples = samples;
            SampleRate = sampleRate;
            Channels = channels;
        }
    }
}

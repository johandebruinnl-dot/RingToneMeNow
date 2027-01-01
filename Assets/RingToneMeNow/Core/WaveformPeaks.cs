using System;

namespace RingToneMeNow.Core
{
    /// <summary>Exact min/max envelopes over immutable source PCM. Full 256-frame blocks are
    /// cached once; partial blocks are read from the source so zooming reveals real detail.</summary>
    public sealed class WaveformPeaks
    {
        public const int FramesPerBlock = 256;
        readonly AudioData source;
        readonly float[] minima, maxima;
        public int FrameCount => source.FrameCount;

        public WaveformPeaks(AudioData source)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            int blocks = (source.FrameCount - 1) / FramesPerBlock + 1;
            minima = new float[blocks]; maxima = new float[blocks];
            for (int block = 0; block < blocks; block++)
            {
                int start = block * FramesPerBlock;
                int end = (int)Math.Min(source.FrameCount, (long)start + FramesPerBlock);
                float minimum = float.PositiveInfinity, maximum = float.NegativeInfinity;
                Scan(start, end, ref minimum, ref maximum);
                minima[block] = minimum; maxima[block] = maximum;
            }
        }

        /// <summary>Returns extrema across every channel in [startFrame,endFrame).
        /// Neither construction nor queries modify the source or allocate per-query storage.</summary>
        public void GetRange(int startFrame, int endFrame, out float minimum, out float maximum)
        {
            if (startFrame < 0 || startFrame >= source.FrameCount)
                throw new ArgumentOutOfRangeException(nameof(startFrame));
            if (endFrame <= startFrame || endFrame > source.FrameCount)
                throw new ArgumentOutOfRangeException(nameof(endFrame));
            minimum = float.PositiveInfinity; maximum = float.NegativeInfinity;

            int cursor = startFrame;
            if (cursor % FramesPerBlock != 0)
            {
                int edge = (int)Math.Min(endFrame, ((long)cursor / FramesPerBlock + 1) * FramesPerBlock);
                Scan(cursor, edge, ref minimum, ref maximum);
                cursor = edge;
            }
            while ((long)cursor + FramesPerBlock <= endFrame)
            {
                int block = cursor / FramesPerBlock;
                minimum = Math.Min(minimum, minima[block]);
                maximum = Math.Max(maximum, maxima[block]);
                cursor += FramesPerBlock;
            }
            if (cursor < endFrame) Scan(cursor, endFrame, ref minimum, ref maximum);
        }

        void Scan(int startFrame, int endFrame, ref float minimum, ref float maximum)
        {
            int first = startFrame * source.Channels, last = endFrame * source.Channels;
            var samples = source.Samples;
            for (int sample = first; sample < last; sample++)
            {
                minimum = Math.Min(minimum, samples[sample]);
                maximum = Math.Max(maximum, samples[sample]);
            }
        }
    }
}

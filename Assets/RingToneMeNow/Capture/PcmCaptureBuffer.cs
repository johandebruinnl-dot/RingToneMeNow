using System;
using System.Collections.Generic;

namespace RingToneMeNow.Capture
{
    /// <summary>Bounded packet storage shared by the native recorder and deterministic duration tests.</summary>
    internal sealed class PcmCaptureBuffer
    {
        internal const long MaximumPcmBytes = 512L * 1024 * 1024;
        private readonly List<float[]> chunks = new List<float[]>();
        private readonly int channels;
        private readonly int maximumValues;
        private int valueCount;
        private float[] completed;

        internal int FrameCount => valueCount / channels;
        internal int RemainingFrames => (maximumValues - valueCount) / channels;
        internal bool IsFull => valueCount == maximumValues;
        internal long MaximumBytes => (long)maximumValues * sizeof(float);

        internal PcmCaptureBuffer(int sampleRate, int channels, int limitSeconds)
        {
            ValidateLimit(limitSeconds);
            if (sampleRate < 8000 || sampleRate > 96000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            if (channels < 1 || channels > 2) throw new ArgumentOutOfRangeException(nameof(channels));
            long values = (long)sampleRate * channels * limitSeconds;
            if (values * sizeof(float) > MaximumPcmBytes)
                throw new InvalidOperationException("This recording format exceeds the capture memory limit. Choose a shorter recording limit or lower the Windows output sample rate.");
            this.channels = channels;
            maximumValues = checked((int)values);
        }

        internal static void ValidateLimit(int limitSeconds)
        {
            if (limitSeconds < 1 || limitSeconds > SystemPlaybackCapture.MaxSupportedSeconds)
                throw new ArgumentOutOfRangeException(nameof(limitSeconds), "Choose a recording limit from 1 second to 10 minutes.");
        }

        // Ownership of appended packet arrays moves into the buffer. A last partial packet stays frame aligned.
        internal void Append(float[] samples)
        {
            if (completed != null) throw new InvalidOperationException("This recording buffer has already been completed.");
            if (samples == null || samples.Length % channels != 0) throw new ArgumentException("Capture packets must contain complete interleaved frames.", nameof(samples));
            int take = Math.Min(samples.Length, maximumValues - valueCount);
            if (take == 0) return;
            if (take != samples.Length)
            {
                var finalPacket = new float[take];
                Array.Copy(samples, finalPacket, take);
                samples = finalPacket;
            }
            chunks.Add(samples);
            valueCount += take;
        }

        internal float[] Complete()
        {
            if (completed != null) return completed;
            completed = new float[valueCount];
            int offset = 0;
            for (int index = 0; index < chunks.Count; index++)
            {
                float[] chunk = chunks[index];
                Array.Copy(chunk, 0, completed, offset, chunk.Length);
                offset += chunk.Length;
                // Release each packet as it is copied, rather than retaining two complete recordings.
                chunks[index] = null;
            }
            chunks.Clear();
            return completed;
        }

        internal void Clear() { chunks.Clear(); completed = null; valueCount = 0; }
    }
}

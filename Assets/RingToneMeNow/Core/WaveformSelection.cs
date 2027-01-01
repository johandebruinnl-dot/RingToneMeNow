using System;

namespace RingToneMeNow.Core
{
    /// <summary>A half-open range of source PCM frames: StartFrame is included, EndFrame is excluded.</summary>
    public readonly struct WaveformRange
    {
        public readonly int StartFrame;
        public readonly int EndFrame;
        public int LengthFrames => EndFrame - StartFrame;

        public WaveformRange(int startFrame, int endFrame)
        {
            if (startFrame < 0 || endFrame <= startFrame) throw new ArgumentException("Choose a nonempty ordered frame range.");
            StartFrame = startFrame; EndFrame = endFrame;
        }
    }

    /// <summary>Sample-domain selection gestures. Pass the range captured at mouse-down to every
    /// Move call, so repeated drag events do not accumulate rounding or boundary-clamping errors.</summary>
    public static class WaveformSelection
    {
        public static int MinimumFrames(int totalFrames, int sampleRate)
        {
            ValidateSource(totalFrames, sampleRate);
            return (int)Math.Min(totalFrames, Math.Max(1L, ((long)sampleRate + 3) / 4));
        }

        public static int MaximumFrames(int totalFrames, int sampleRate)
        {
            ValidateSource(totalFrames, sampleRate);
            return (int)Math.Min(totalFrames, (long)sampleRate * 29);
        }

        public static WaveformRange ResizeStart(WaveformRange original, int pointerFrame, int totalFrames, int sampleRate)
        {
            ValidateRange(original, totalFrames, sampleRate);
            int minimum = MinimumFrames(totalFrames, sampleRate), maximum = MaximumFrames(totalFrames, sampleRate);
            return new WaveformRange(Clamp(pointerFrame, Math.Max(0, original.EndFrame - maximum), original.EndFrame - minimum), original.EndFrame);
        }

        public static WaveformRange ResizeEnd(WaveformRange original, int pointerFrame, int totalFrames, int sampleRate)
        {
            ValidateRange(original, totalFrames, sampleRate);
            int minimum = MinimumFrames(totalFrames, sampleRate), maximum = MaximumFrames(totalFrames, sampleRate);
            return new WaveformRange(original.StartFrame,
                (int)Clamp(pointerFrame, (long)original.StartFrame + minimum, Math.Min(totalFrames, (long)original.StartFrame + maximum)));
        }

        public static WaveformRange Move(WaveformRange original, int deltaFrames, int totalFrames, int sampleRate)
        {
            ValidateRange(original, totalFrames, sampleRate);
            int start = (int)Clamp((long)original.StartFrame + deltaFrames, 0, totalFrames - original.LengthFrames);
            return new WaveformRange(start, start + original.LengthFrames);
        }

        public static WaveformRange Create(int anchorFrame, int pointerFrame, int totalFrames, int sampleRate)
        {
            int minimum = MinimumFrames(totalFrames, sampleRate), maximum = MaximumFrames(totalFrames, sampleRate);
            int anchor = Clamp(anchorFrame, 0, totalFrames), pointer = Clamp(pointerFrame, 0, totalFrames);
            int length = (int)Clamp(Math.Abs((long)pointer - anchor), minimum, maximum);
            // Keep the mouse-down anchor fixed unless the minimum width cannot fit on that side
            // of the source boundary. In that case shift the minimum range just enough to fit.
            int start = pointer >= anchor ? anchor : anchor - length;
            start = Clamp(start, 0, totalFrames - length);
            return new WaveformRange(start, start + length);
        }

        /// <summary>Maps any linear waveform coordinate into [0,totalFrames]. Boundary frames are
        /// inclusive here so the right edge can represent the selection's exclusive EndFrame.</summary>
        public static int FrameAt(double pointerX, double left, double width, int totalFrames)
        {
            if (totalFrames <= 0) throw new ArgumentOutOfRangeException(nameof(totalFrames));
            if (double.IsNaN(pointerX) || double.IsInfinity(pointerX) || double.IsNaN(left) || double.IsInfinity(left) ||
                double.IsNaN(width) || double.IsInfinity(width) || width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            double fraction = Math.Max(0, Math.Min(1, (pointerX - left) / width));
            return (int)Math.Round(fraction * totalFrames, MidpointRounding.AwayFromZero);
        }

        static void ValidateSource(int totalFrames, int sampleRate)
        {
            if (totalFrames <= 0) throw new ArgumentOutOfRangeException(nameof(totalFrames));
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        static void ValidateRange(WaveformRange range, int totalFrames, int sampleRate)
        {
            int minimum = MinimumFrames(totalFrames, sampleRate), maximum = MaximumFrames(totalFrames, sampleRate);
            if (range.StartFrame < 0 || range.EndFrame > totalFrames || range.LengthFrames < minimum || range.LengthFrames > maximum)
                throw new ArgumentException("The existing selection must fit the source and its duration limits.", nameof(range));
        }

        static int Clamp(int value, int minimum, int maximum) => Math.Max(minimum, Math.Min(maximum, value));
        static long Clamp(long value, long minimum, long maximum) => Math.Max(minimum, Math.Min(maximum, value));
    }
}

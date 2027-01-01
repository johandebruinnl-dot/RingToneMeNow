using System;

namespace RingToneMeNow.Core
{
    /// <summary>A half-open source-frame interval visible in the waveform. Selection frames remain
    /// absolute source positions, independent of this view. Zoom factors greater than one zoom in.</summary>
    public readonly struct WaveformViewport
    {
        public const int MinimumVisibleFrames = 64;
        public readonly int StartFrame;
        public readonly int EndFrame;
        public int LengthFrames => EndFrame - StartFrame;

        public WaveformViewport(int startFrame, int endFrame)
        {
            if (startFrame < 0 || endFrame <= startFrame)
                throw new ArgumentException("Choose a nonempty ordered viewport.");
            StartFrame = startFrame; EndFrame = endFrame;
        }

        public static WaveformViewport Full(int totalFrames)
        {
            ValidateSource(totalFrames);
            return new WaveformViewport(0, totalFrames);
        }

        public static WaveformViewport FitSelection(int startFrame, int endFrame, int totalFrames)
        {
            ValidateSource(totalFrames);
            if (startFrame < 0 || endFrame <= startFrame || endFrame > totalFrames)
                throw new ArgumentException("The selection must fit the source.");
            int length = Math.Max(endFrame - startFrame, Math.Min(totalFrames, MinimumVisibleFrames));
            long start = Round(((double)startFrame + endFrame - length) / 2);
            start = Clamp(start, 0, totalFrames - length);
            return new WaveformViewport((int)start, (int)start + length);
        }

        public WaveformViewport Zoom(int anchorFrame, double factor, int totalFrames)
        {
            Validate(totalFrames);
            if (!Finite(factor) || factor <= 0) throw new ArgumentOutOfRangeException(nameof(factor));
            int anchor = (int)Clamp(anchorFrame, StartFrame, EndFrame);
            double fraction = (double)(anchor - StartFrame) / LengthFrames;
            int length = (int)Round(Math.Max(Math.Min(totalFrames, MinimumVisibleFrames),
                Math.Min(totalFrames, LengthFrames / factor)));
            // The point under the pointer stays at the same fraction of the view. At source
            // boundaries the view shifts only as far as required to keep all visible frames valid.
            long start = Round(anchor - fraction * length);
            start = Clamp(start, 0, totalFrames - length);
            return new WaveformViewport((int)start, (int)start + length);
        }

        public WaveformViewport Pan(long deltaFrames, int totalFrames)
        {
            Validate(totalFrames);
            // Clamp the delta before adding it so even long.MinValue/MaxValue cannot overflow.
            long delta = Clamp(deltaFrames, -(long)StartFrame, (long)totalFrames - EndFrame);
            int start = (int)(StartFrame + delta);
            return new WaveformViewport(start, start + LengthFrames);
        }

        /// <summary>Maps a position in the drawn viewport into absolute source frames, clamping to
        /// the visible edges. EndFrame is permitted to represent an exclusive selection boundary.</summary>
        public int FrameAt(double pointerX, double left, double width)
        {
            ValidateGeometry(left, width);
            ValidateNonempty();
            if (!Finite(pointerX)) throw new ArgumentOutOfRangeException(nameof(pointerX));
            double fraction = Math.Max(0, Math.Min(1, (pointerX - left) / width));
            return StartFrame + (int)Round(fraction * LengthFrames);
        }

        /// <summary>Maps an absolute source frame to a drawn coordinate. Off-view frames intentionally
        /// produce off-view coordinates so callers can clip selection fills and hide off-view grips.</summary>
        public double XAt(int frame, double left, double width)
        {
            ValidateGeometry(left, width);
            ValidateNonempty();
            return left + ((double)frame - StartFrame) / LengthFrames * width;
        }

        void Validate(int totalFrames)
        {
            ValidateSource(totalFrames);
            ValidateNonempty();
            if (EndFrame > totalFrames) throw new ArgumentException("The viewport must fit the source.");
        }

        void ValidateNonempty()
        {
            if (StartFrame < 0 || EndFrame <= StartFrame) throw new ArgumentException("Choose a nonempty ordered viewport.");
        }

        static void ValidateSource(int totalFrames)
        {
            if (totalFrames <= 0) throw new ArgumentOutOfRangeException(nameof(totalFrames));
        }

        static void ValidateGeometry(double left, double width)
        {
            if (!Finite(left) || !Finite(width) || width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        }

        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        static long Round(double value) => (long)Math.Round(value, MidpointRounding.AwayFromZero);
        static long Clamp(long value, long minimum, long maximum) => Math.Max(minimum, Math.Min(maximum, value));
    }
}

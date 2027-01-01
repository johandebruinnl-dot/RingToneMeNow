using System;
using System.IO;
using System.Text;

namespace RingToneMeNow.Core
{
    public static class LoopRenderer
    {
        /// <summary>Renders a selection. Overlap-add mixes its tail with its head and shortens it
        /// by the requested overlap. The preview and exported WAV must use this same PCM.</summary>
        public static AudioData Render(AudioData audio, int startFrame, int endFrame, double crossfadeSeconds = 0)
        {
            if (audio == null) throw new ArgumentNullException(nameof(audio));
            if (startFrame < 0 || endFrame > audio.FrameCount || endFrame <= startFrame)
                throw new ArgumentOutOfRangeException(nameof(startFrame), "Select a nonempty range within the source.");
            if (double.IsNaN(crossfadeSeconds) || double.IsInfinity(crossfadeSeconds) || crossfadeSeconds < 0 || crossfadeSeconds > .25)
                throw new ArgumentOutOfRangeException(nameof(crossfadeSeconds), "Overlap must be between 0 and 250 ms.");
            int length = endFrame - startFrame;
            int fade = Math.Min((int)Math.Round(crossfadeSeconds * audio.SampleRate), length / 4);
            int outputFrames = length - fade;
            float[] output = new float[checked(outputFrames * audio.Channels)];
            if (fade == 0)
                Array.Copy(audio.Samples, startFrame * audio.Channels, output, 0, output.Length);
            else
            {
                // The loop begins after the head used by the overlap. Its final part moves from
                // the unmodified tail to the head, meeting the first sample at the wrap.
                int bodyFrames = length - 2 * fade;
                Array.Copy(audio.Samples, (startFrame + fade) * audio.Channels, output, 0, bodyFrames * audio.Channels);
                for (int f = 0; f < fade; f++)
                {
                    double x = (f + 1.0) / (fade + 1.0);
                    double blend = .5 - .5 * Math.Cos(Math.PI * x);
                    for (int c = 0; c < audio.Channels; c++)
                    {
                        double tail = audio.Samples[(endFrame - fade + f) * audio.Channels + c];
                        double head = audio.Samples[(startFrame + f) * audio.Channels + c];
                        output[(bodyFrames + f) * audio.Channels + c] = (float)(tail * (1 - blend) + head * blend);
                    }
                }
            }
            // Limit the shared rendered buffer once, so preview cannot differ from WAV clipping.
            // A global gain retains the waveform instead of clipping individual peaks.
            double peak = 1;
            foreach (float sample in output) peak = Math.Max(peak, Math.Abs(sample));
            if (peak > 1)
                for (int i = 0; i < output.Length; i++) output[i] = (float)(output[i] / peak);
            return new AudioData(output, audio.SampleRate, audio.Channels);
        }
    }

    public static class WaveWriter
    {
        /// <summary>Writes a standard interleaved signed PCM16 RIFF/WAVE, without claiming AAC/M4R encoding.</summary>
        public static void Write(string path, AudioData audio)
        {
            if (audio == null) throw new ArgumentNullException(nameof(audio));
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Choose a WAV output path.", nameof(path));
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                Write(stream, audio);
        }

        public static void Write(Stream stream, AudioData audio)
        {
            if (audio == null) throw new ArgumentNullException(nameof(audio));
            int bytes = checked(audio.Samples.Length * 2);
            using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(checked(36 + bytes));
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
                writer.Write((ushort)1); writer.Write((ushort)audio.Channels); writer.Write(audio.SampleRate);
                writer.Write(audio.SampleRate * audio.Channels * 2); writer.Write((ushort)(audio.Channels * 2));
                writer.Write((ushort)16); writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(bytes);
                foreach (float sample in audio.Samples)
                {
                    double clamped = Math.Max(-1, Math.Min(1, sample));
                    writer.Write((short)Math.Round(clamped < 0 ? clamped * 32768 : clamped * 32767));
                }
            }
        }
    }
}

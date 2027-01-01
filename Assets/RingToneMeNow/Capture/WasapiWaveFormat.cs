using System;
using System.Runtime.InteropServices;

namespace RingToneMeNow.Capture
{
    /// <summary>Windows endpoint format parsing and bounded PCM conversion; independent of Unity.</summary>
    public sealed class WasapiWaveFormat
    {
        public int Channels { get; private set; }
        public int SampleRate { get; private set; }
        public int BitsPerSample { get; private set; }
        public int BlockAlign { get; private set; }
        public bool IsFloat { get; private set; }
        public uint ChannelMask { get; private set; }
        public int OutputChannels => Math.Min(2, Channels);
        private float[] leftWeights;
        private float[] rightWeights;

        public static WasapiWaveFormat FromPointer(IntPtr pointer)
        {
            if (pointer == IntPtr.Zero) throw new ArgumentException("The output device returned no audio format.");
            int formatTag = (ushort)Marshal.ReadInt16(pointer, 0);
            int extra = (ushort)Marshal.ReadInt16(pointer, 16);
            var format = new WasapiWaveFormat
            {
                Channels = (ushort)Marshal.ReadInt16(pointer, 2),
                SampleRate = Marshal.ReadInt32(pointer, 4),
                BlockAlign = (ushort)Marshal.ReadInt16(pointer, 12),
                BitsPerSample = (ushort)Marshal.ReadInt16(pointer, 14)
            };
            if (formatTag == 0xfffe)
            {
                if (extra < 22) throw new NotSupportedException("The output device returned an incomplete extensible audio format.");
                var subtype = (Guid)Marshal.PtrToStructure(IntPtr.Add(pointer, 24), typeof(Guid));
                if (subtype == new Guid("00000003-0000-0010-8000-00aa00389b71")) formatTag = 3;
                else if (subtype == new Guid("00000001-0000-0010-8000-00aa00389b71")) formatTag = 1;
                else throw new NotSupportedException("The output device uses an unsupported audio subtype: " + subtype);
                format.ChannelMask = unchecked((uint)Marshal.ReadInt32(pointer, 20));
            }
            format.IsFloat = formatTag == 3;
            if (format.Channels < 1 || format.Channels > 8 || format.SampleRate < 8000 || format.SampleRate > 96000 ||
                (formatTag != 1 && formatTag != 3) ||
                (format.IsFloat ? format.BitsPerSample != 32 : format.BitsPerSample != 8 && format.BitsPerSample != 16 && format.BitsPerSample != 24 && format.BitsPerSample != 32) ||
                format.BlockAlign < format.Channels * (format.BitsPerSample / 8))
                throw new NotSupportedException("Set the default Windows output to mono/stereo PCM or float at 8–96 kHz. This endpoint format is unsupported.");
            format.SetDownmixWeights();
            return format;
        }

        /// <summary>Converts one native packet. A silent packet is zero even if its pointer is null/undefined.</summary>
        public float[] ConvertPacket(IntPtr data, int frames, bool silent)
        {
            if (frames < 0 || frames > SampleRate * 2) throw new ArgumentOutOfRangeException(nameof(frames), "Invalid endpoint packet size.");
            var result = new float[checked(frames * OutputChannels)];
            if (silent || frames == 0) return result;
            if (data == IntPtr.Zero) throw new InvalidOperationException("The audio endpoint returned a missing data packet.");
            var bytes = new byte[checked(frames * BlockAlign)];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            int step = BitsPerSample / 8;
            for (int frame = 0; frame < frames; frame++)
            {
                int source = frame * BlockAlign;
                if (Channels <= 2)
                {
                    for (int channel = 0; channel < Channels; channel++)
                        result[frame * Channels + channel] = ReadSample(bytes, source + channel * step);
                }
                else
                {
                    float left = 0, right = 0;
                    for (int channel = 0; channel < Channels; channel++)
                    {
                        float value = ReadSample(bytes, source + channel * step);
                        left += value * leftWeights[channel]; right += value * rightWeights[channel];
                    }
                    result[frame * 2] = Math.Max(-1, Math.Min(1, left));
                    result[frame * 2 + 1] = Math.Max(-1, Math.Min(1, right));
                }
            }
            return result;
        }

        private float ReadSample(byte[] data, int offset)
        {
            float value;
            if (IsFloat) value = BitConverter.ToSingle(data, offset);
            else if (BitsPerSample == 8) value = (data[offset] - 128) / 128f;
            else if (BitsPerSample == 16) value = (short)(data[offset] | data[offset + 1] << 8) / 32768f;
            else if (BitsPerSample == 24)
            {
                int sample = data[offset] | data[offset + 1] << 8 | data[offset + 2] << 16;
                if ((sample & 0x800000) != 0) sample |= unchecked((int)0xff000000);
                value = sample / 8388608f;
            }
            else value = BitConverter.ToInt32(data, offset) / 2147483648f;
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidOperationException("The audio endpoint produced invalid samples.");
            return Math.Max(-1, Math.Min(1, value));
        }

        private void SetDownmixWeights()
        {
            leftWeights = new float[Channels]; rightWeights = new float[Channels];
            if (Channels <= 2) return;
            uint remaining = ChannelMask;
            for (int channel = 0; channel < Channels; channel++)
            {
                uint speaker = remaining == 0 ? 0 : remaining & unchecked(0u - remaining);
                remaining &= ~speaker;
                if (speaker == 0) speaker = channel == 0 ? 1u : channel == 1 ? 2u : channel == 2 ? 4u : channel == 3 ? 8u : (channel % 2 == 0 ? 16u : 32u);
                if (speaker == 1 || speaker == 0x40) leftWeights[channel] = 1;
                else if (speaker == 2 || speaker == 0x80) rightWeights[channel] = 1;
                else if (speaker == 0x10 || speaker == 0x200) leftWeights[channel] = .707f;
                else if (speaker == 0x20 || speaker == 0x400) rightWeights[channel] = .707f;
                else { leftWeights[channel] = rightWeights[channel] = speaker == 8 ? .5f : .707f; }
            }
            float leftTotal = 0, rightTotal = 0;
            for (int c = 0; c < Channels; c++) { leftTotal += leftWeights[c]; rightTotal += rightWeights[c]; }
            for (int c = 0; c < Channels; c++) { leftWeights[c] /= Math.Max(1, leftTotal); rightWeights[c] /= Math.Max(1, rightTotal); }
        }
    }
}

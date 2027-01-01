using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace RingToneMeNow.Import
{
    /// <summary>Source encoding metadata, separate from the decoded PCM used for analysis.
    /// A zero compressed bitrate means unknown/not applicable, never a quality estimate.</summary>
    public sealed class SourceAudioInfo
    {
        public string Container { get; internal set; } = "Unknown";
        public string Codec { get; internal set; } = "Unknown";
        public double BitRateKbps { get; internal set; }
        public double PcmDataRateKbps { get; internal set; }
        public bool IsAverageBitRate { get; internal set; }
        public string BitRateDescription { get; internal set; } = "Original compressed-audio bitrate unknown";
        public string Details { get; internal set; } = "Source encoding metadata is unavailable.";
        public int SampleRate { get; internal set; }
        public int Channels { get; internal set; }
        public int BitsPerSample { get; internal set; }
        public double DurationSeconds { get; internal set; }
    }

    /// <summary>Best-effort local metadata only. Failure never prevents actual import/decoding.
    /// MP3 rates come from complete MPEG audio frames, excluding ID3/album-art/file overhead.
    /// MP4 codec/rate are deliberately unknown until an audio-track parser is implemented.</summary>
    public static class SourceAudioInfoReader
    {
        private static readonly int[] Mpeg1Bitrates = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 };
        private static readonly int[] Mpeg2Bitrates = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0 };
        private static readonly int[] Rates = { 44100, 48000, 32000 };

        public static SourceAudioInfo Read(string path)
        {
            string extension = "";
            try
            {
                extension = Path.GetExtension(path ?? "").ToLowerInvariant();
                if (extension == ".mp4" || extension == ".m4v" || extension == ".m4a")
                    return new SourceAudioInfo { Container = extension == ".m4a" ? "M4A" : "MP4", Codec = "Audio codec unknown",
                        Details = "MP4 audio track codec and original audio bitrate are unknown. The container's total file bitrate includes video/metadata and is not an audio quality measurement." };
                using (var stream = File.OpenRead(path))
                using (var reader = new BinaryReader(stream))
                {
                    if (extension == ".mp3") return ReadMp3(reader);
                    if (extension == ".wav") return ReadWave(reader);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException || ex is OverflowException)
            {
                return Unknown(extension, "Source encoding metadata could not be read. Original bitrate is unknown; decoding can still be attempted.");
            }
            return Unknown(extension, "This source format has no metadata reader. Original audio codec and bitrate are unknown.");
        }

        public static SourceAudioInfo PlaybackCaptureInfo() => new SourceAudioInfo
        {
            Container = "Windows playback capture", Codec = "Windows WASAPI output PCM",
            Details = "Windows WASAPI output PCM; original stream encoding/bitrate unknown. The Windows output mix sample rate and PCM data rate describe the capture, not the original media's compressed quality."
        };

        private static SourceAudioInfo Unknown(string extension, string details) => new SourceAudioInfo
        { Container = string.IsNullOrEmpty(extension) ? "Unknown" : extension.TrimStart('.').ToUpperInvariant(), Details = details };

        private sealed class Frame
        {
            public int Bytes, Samples, Rate, Channels, Bitrate, Version;
            public bool Crc;
        }

        private static SourceAudioInfo ReadMp3(BinaryReader reader)
        {
            var stream = reader.BaseStream;
            if (stream.Length < 8) throw new InvalidDataException("No MPEG audio frames.");
            long start = 0, end = stream.Length;
            if (end >= 10)
            {
                byte[] tag = reader.ReadBytes(10);
                if (tag[0] == 'I' && tag[1] == 'D' && tag[2] == '3')
                {
                    if ((tag[6] | tag[7] | tag[8] | tag[9]) >= 128) throw new InvalidDataException("Invalid ID3 size.");
                    start = 10L + ((tag[6] << 21) | (tag[7] << 14) | (tag[8] << 7) | tag[9]);
                    if (tag[3] == 4 && (tag[5] & 16) != 0) start += 10;
                    if (start > end - 4) throw new InvalidDataException("ID3 tag exceeds file.");
                }
            }
            if (end >= 128)
            {
                stream.Position = end - 128;
                if (Encoding.ASCII.GetString(reader.ReadBytes(3)) == "TAG") end -= 128;
            }
            if (end >= 32)
            {
                stream.Position = end - 32;
                if (Encoding.ASCII.GetString(reader.ReadBytes(8)) == "APETAGEX")
                {
                    reader.ReadUInt32(); uint bytes = reader.ReadUInt32();
                    if (bytes >= 32 && bytes <= end - start) end -= bytes;
                }
            }
            long first = -1;
            Frame initial = null;
            for (long offset = start; offset <= Math.Min(end - 8, start + 65536); offset++)
            {
                Frame candidate = ReadFrame(reader, offset, end);
                if (candidate == null) continue;
                Frame next = ReadFrame(reader, offset + candidate.Bytes, end);
                if (next != null && next.Version == candidate.Version && next.Rate == candidate.Rate)
                { first = offset; initial = candidate; break; }
            }
            if (first < 0) throw new InvalidDataException("No adjacent MPEG Layer III frames.");
            int sideInfo = initial.Version == 3 ? (initial.Channels == 1 ? 17 : 32) : (initial.Channels == 1 ? 9 : 17);
            long xingOffset = first + 4 + (initial.Crc ? 2 : 0) + sideInfo;
            string marker = "";
            if (xingOffset + 4 <= first + initial.Bytes)
            { stream.Position = xingOffset; marker = Encoding.ASCII.GetString(reader.ReadBytes(4)); }
            bool xing = marker == "Xing", metadataFrame = xing || marker == "Info";
            long cursor = first, bytesSum = 0;
            double seconds = 0;
            int frames = 0, firstBitrate = 0, distinct = 0;
            while (cursor + 4 <= end && frames < 200000)
            {
                Frame frame = ReadFrame(reader, cursor, end);
                if (frame == null || frame.Rate != initial.Rate || frame.Version != initial.Version) break;
                bytesSum += frame.Bytes; seconds += (double)frame.Samples / frame.Rate;
                if (frames > 0 || !metadataFrame)
                {
                    if (firstBitrate == 0) firstBitrate = frame.Bitrate;
                    if (frame.Bitrate != firstBitrate) distinct++;
                }
                cursor += frame.Bytes; frames++;
            }
            if (frames < 2 || seconds <= 0 || firstBitrate == 0) throw new InvalidDataException("Too few complete audio frames.");
            // Permit only a small zero-filled encoder pad after the frame sequence. A partial
            // scan of a damaged file must not masquerade as reliable whole-stream metadata.
            if (cursor < end)
            {
                if (end - cursor > 4096) throw new InvalidDataException("The MPEG frame scan was incomplete.");
                stream.Position = cursor;
                while (stream.Position < end) if (reader.ReadByte() != 0) throw new InvalidDataException("Trailing non-audio bytes are not understood.");
            }
            bool average = xing || distinct > 0;
            double bitrate = average ? bytesSum * 8 / seconds / 1000 : firstBitrate;
            string label = average ? F(bitrate) + " kbps average VBR audio bitrate" : F(bitrate) + " kbps CBR audio bitrate";
            string version = initial.Version == 3 ? "MPEG-1" : initial.Version == 2 ? "MPEG-2" : "MPEG-2.5";
            return new SourceAudioInfo { Container = "MP3", Codec = version + " Layer III (MP3)", BitRateKbps = bitrate,
                IsAverageBitRate = average, BitRateDescription = label, SampleRate = initial.Rate, Channels = initial.Channels,
                DurationSeconds = seconds, Details = "MP3 / " + version + " Layer III; " + label + ". Measured from complete MPEG audio frames, excluding ID3 tags and album art. " +
                    "Source " + initial.Rate.ToString("N0", CultureInfo.InvariantCulture) + " Hz, " + initial.Channels + " channel(s). Compressed MP3 has no source PCM bit depth; decoded samples do not reveal its original pre-encode precision." };
        }

        private static Frame ReadFrame(BinaryReader reader, long offset, long limit)
        {
            if (offset < 0 || offset + 4 > limit) return null;
            reader.BaseStream.Position = offset;
            uint header = (uint)(reader.ReadByte() << 24 | reader.ReadByte() << 16 | reader.ReadByte() << 8 | reader.ReadByte());
            int version = (int)(header >> 19) & 3, layer = (int)(header >> 17) & 3;
            int bitrateIndex = (int)(header >> 12) & 15, rateIndex = (int)(header >> 10) & 3;
            if ((header & 0xffe00000) != 0xffe00000 || version == 1 || layer != 1 || bitrateIndex < 1 || bitrateIndex == 15 || rateIndex == 3) return null;
            int bitrate = (version == 3 ? Mpeg1Bitrates : Mpeg2Bitrates)[bitrateIndex];
            int rate = Rates[rateIndex] / (version == 3 ? 1 : version == 2 ? 2 : 4);
            int bytes = (version == 3 ? 144000 : 72000) * bitrate / rate + (int)((header >> 9) & 1);
            if (bytes < 4 || offset + bytes > limit) return null;
            return new Frame { Bytes = bytes, Samples = version == 3 ? 1152 : 576, Rate = rate, Bitrate = bitrate,
                Channels = ((header >> 6) & 3) == 3 ? 1 : 2, Version = version, Crc = ((header >> 16) & 1) == 0 };
        }

        private static SourceAudioInfo ReadWave(BinaryReader reader)
        {
            var stream = reader.BaseStream;
            if (stream.Length < 12 || reader.ReadUInt32() != 0x46464952) throw new InvalidDataException("Missing RIFF header.");
            long end = reader.ReadUInt32() + 8L;
            if (end > stream.Length || end < 12 || reader.ReadUInt32() != 0x45564157) throw new InvalidDataException("Invalid WAVE container.");
            int tag = 0, rate = 0, channels = 0, bits = 0, alignment = 0, validBits = 0;
            long dataBytes = 0;
            while (stream.Position + 8 <= end)
            {
                uint id = reader.ReadUInt32(), size = reader.ReadUInt32(); long next = stream.Position + size;
                if (next > end) throw new InvalidDataException("Truncated WAV chunk.");
                if (id == 0x20746d66 && size >= 16)
                {
                    tag = reader.ReadUInt16(); channels = reader.ReadUInt16(); rate = reader.ReadInt32(); reader.ReadUInt32();
                    alignment = reader.ReadUInt16(); bits = reader.ReadUInt16();
                    if (tag == 0xfffe && size >= 40)
                    {
                        int extra = reader.ReadUInt16(); validBits = reader.ReadUInt16(); reader.ReadUInt32();
                        var subtype = new Guid(reader.ReadBytes(16));
                        if (extra < 22) throw new InvalidDataException("Incomplete WAV extensible format.");
                        if (subtype == new Guid("00000001-0000-0010-8000-00aa00389b71")) tag = 1;
                        else if (subtype == new Guid("00000003-0000-0010-8000-00aa00389b71")) tag = 3;
                    }
                }
                else if (id == 0x61746164) dataBytes += size;
                stream.Position = next + (size & 1);
            }
            if (rate <= 0 || channels <= 0 || alignment <= 0 || bits <= 0 || dataBytes < alignment)
                throw new InvalidDataException("WAV audio format/data missing.");
            bool pcm = tag == 1 || tag == 3;
            if (!pcm) return new SourceAudioInfo { Container = "WAV", Codec = "WAV format tag " + tag + " (codec not identified)",
                SampleRate = rate, Channels = channels,
                Details = "WAV container; audio codec tag " + tag + " is not identified by this metadata reader. Original compressed-audio bitrate unknown." };
            if (alignment < channels * ((bits + 7) / 8)) throw new InvalidDataException("Invalid PCM WAV alignment.");
            string precision = tag == 3 ? bits + "-bit floating-point PCM" : (validBits > 0 && validBits != bits ? validBits + " valid bits in " + bits + "-bit PCM storage" : bits + "-bit integer PCM");
            double dataRate = rate * (double)alignment * 8 / 1000;
            string description = F(dataRate) + " kbps uncompressed PCM data rate; not a compressed-audio bitrate";
            return new SourceAudioInfo { Container = "WAV", Codec = precision, SampleRate = rate, Channels = channels,
                BitsPerSample = validBits > 0 ? validBits : bits, PcmDataRateKbps = dataRate, DurationSeconds = (double)dataBytes / alignment / rate,
                BitRateDescription = description, Details = "WAV / " + precision + "; " + rate.ToString("N0", CultureInfo.InvariantCulture) + " Hz, " + channels + " channel(s). " +
                    description + ". A higher PCM data rate is not evidence of better original compressed-source quality." };
        }

        private static string F(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
    }
}

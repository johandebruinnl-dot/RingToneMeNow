using System;
using System.IO;

namespace RingToneMeNow.Import
{
    /// <summary>
    /// Rejects common overlong inputs before Unity allocates the decompressed AudioClip.
    /// This reads metadata/frame headers only; Unity remains the actual audio decoder.
    /// Actual decoding and post-decode sample validation still run after these checks.
    /// </summary>
    internal static class MediaPreflight
    {
        private static readonly int[] Mpeg1Bitrates = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 };
        private static readonly int[] Mpeg2Bitrates = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0 };
        private static readonly int[] BaseRates = { 44100, 48000, 32000 };

        public static void CheckDecodedSize(string path, string extension)
        {
            using (var stream = File.OpenRead(path))
            using (var reader = new BinaryReader(stream))
            {
                if (extension == ".wav") CheckWave(reader);
                else if (extension == ".mp3") CheckMp3(reader);
            }
        }

        private static void CheckWave(BinaryReader reader)
        {
            var stream = reader.BaseStream;
            if (stream.Length < 12 || reader.ReadUInt32() != 0x46464952)
                throw new InvalidDataException("The WAV file has a missing or invalid RIFF header. Use a valid PCM WAV file.");
            uint declaredSize = reader.ReadUInt32();
            long riffEnd = (long)declaredSize + 8;
            if (riffEnd > stream.Length)
                throw new InvalidDataException("The WAV file is truncated: its header declares more data than the file contains.");
            if (riffEnd < 12) throw new InvalidDataException("The WAV file declares an invalid RIFF container size.");
            if (reader.ReadUInt32() != 0x45564157)
                throw new InvalidDataException("The selected WAV file does not contain WAVE audio.");
            int channels = 0, rate = 0, blockAlign = 0;
            long dataBytes = 0;
            while (stream.Position + 8 <= riffEnd)
            {
                uint id = reader.ReadUInt32();
                uint size = reader.ReadUInt32();
                long next = stream.Position + size + (size & 1);
                if (next > riffEnd + 1)
                    throw new InvalidDataException("The WAV file is truncated inside an audio or metadata chunk.");
                if (id == 0x20746d66 && size >= 16) // fmt
                {
                    reader.ReadUInt16();
                    channels = reader.ReadUInt16();
                    rate = (int)reader.ReadUInt32();
                    reader.ReadUInt32();
                    blockAlign = reader.ReadUInt16();
                }
                if (id == 0x61746164) dataBytes += size; // data
                if (channels > 0 && rate > 0 && blockAlign > 0 && dataBytes > 0)
                    CheckBounds((double)(dataBytes / blockAlign) / rate, dataBytes / blockAlign * channels);
                stream.Position = Math.Min(next, riffEnd);
            }
            if (channels < 1 || rate < 1 || blockAlign < 1 || dataBytes < blockAlign)
                throw new InvalidDataException("The WAV file has no complete audio frames or a missing audio format chunk.");
        }

        private static void CheckMp3(BinaryReader reader)
        {
            var stream = reader.BaseStream;
            long start = 0;
            if (stream.Length >= 10)
            {
                byte[] id3 = reader.ReadBytes(10);
                if (id3[0] == 'I' && id3[1] == 'D' && id3[2] == '3' &&
                    (id3[6] | id3[7] | id3[8] | id3[9]) < 128)
                {
                    start = 10L + ((id3[6] << 21) | (id3[7] << 14) | (id3[8] << 7) | id3[9]);
                    if ((id3[5] & 0x10) != 0) start += 10;
                }
            }
            long searchEnd = Math.Min(stream.Length - 4, start + 65536);
            for (long offset = start; offset <= searchEnd; offset++)
            {
                if (!TryFrame(reader, offset, out int bytes, out int samples, out int rate, out int channels)) continue;
                // Require two adjacent frames so album art/metadata cannot trigger a false limit error.
                if (!TryFrame(reader, offset + bytes, out _, out _, out _, out _)) continue;
                double seconds = 0;
                long values = 0;
                while (TryFrame(reader, offset, out bytes, out samples, out rate, out channels))
                {
                    seconds += (double)samples / rate;
                    values += samples * channels;
                    CheckBounds(seconds, values);
                    offset += bytes;
                }
                return;
            }
            throw new InvalidDataException("No complete MPEG Layer III audio frames were found. The MP3 may be damaged, truncated or use an unsupported free-format bitrate. Try a fresh MP3 or PCM WAV copy.");
        }

        private static bool TryFrame(BinaryReader reader, long offset, out int bytes, out int samples, out int rate, out int channels)
        {
            bytes = samples = rate = channels = 0;
            var stream = reader.BaseStream;
            if (offset < 0 || offset + 4 > stream.Length) return false;
            stream.Position = offset;
            uint header = (uint)(reader.ReadByte() << 24 | reader.ReadByte() << 16 | reader.ReadByte() << 8 | reader.ReadByte());
            int version = (int)(header >> 19) & 3;
            int layer = (int)(header >> 17) & 3;
            int bitrateIndex = (int)(header >> 12) & 15;
            int rateIndex = (int)(header >> 10) & 3;
            if ((header & 0xffe00000) != 0xffe00000 || version == 1 || layer != 1 ||
                bitrateIndex == 0 || bitrateIndex == 15 || rateIndex == 3) return false;
            int bitrate = (version == 3 ? Mpeg1Bitrates : Mpeg2Bitrates)[bitrateIndex];
            rate = BaseRates[rateIndex] / (version == 3 ? 1 : version == 2 ? 2 : 4);
            channels = ((header >> 6) & 3) == 3 ? 1 : 2;
            samples = version == 3 ? 1152 : 576;
            bytes = (version == 3 ? 144000 : 72000) * bitrate / rate + (int)((header >> 9) & 1);
            return bytes >= 4 && offset + bytes <= stream.Length;
        }

        private static void CheckBounds(double seconds, long sampleValues)
        {
            if (seconds > LocalAudioImporter.MaximumSeconds + .1 || sampleValues > LocalAudioImporter.MaximumSampleValues)
                throw new InvalidDataException("The audio is longer than ten minutes or exceeds this version's 440 MiB decoded-audio limit. Trim the source before importing.");
        }
    }
}

using System.Text;
using RingToneMeNow.Import;

// These tests exercise header/size validation, not audio decoding. PlayerSmoke runs Unity's actual decoders.
namespace RingToneMeNow.Import
{
    internal static class LocalAudioImporter
    {
        public const int MaximumSeconds = 600;
        public const int MaximumSampleValues = MaximumSeconds * 96000 * 2;
    }
}

internal static class Program
{
    private static int passed;

    private static int Main()
    {
        try
        {
            Check("short ordinary MP3 frame chain accepted for actual decoding", ".mp3", Mp3(100), false);
            Check("overlong MP3 rejected before PCM allocation", ".mp3", Mp3(24000), true);
            Check("truncated MP3 frame rejected", ".mp3", Mp3(1)[..300], true);
            Check("arbitrary bytes cannot impersonate MP3", ".mp3", Encoding.UTF8.GetBytes("This is not an MP3 file"), true);
            Check("metadata-only MP3 rejected", ".mp3", new byte[] { 73, 68, 51, 4, 0, 0, 0, 0, 0, 4, 0, 0, 0, 0 }, true);
            byte[] tagged = new byte[14 + 417 * 4];
            new byte[] { 73, 68, 51, 4, 0, 0, 0, 0, 0, 4 }.CopyTo(tagged, 0);
            Mp3(4).CopyTo(tagged, 14);
            Check("ID3 metadata skipped before MP3 frame scan", ".mp3", tagged, false);
            Check("valid short PCM WAV accepted for actual decoding", ".wav", Wave(1), false);
            CheckSparseWave("four-minute recording WAV can be reopened", 241, 2, 48000, false);
            CheckSparseWave("ten-minute 96 kHz recording WAV fits import bounds", 600, 2, 96000, false);
            Check("overlong PCM WAV rejected before PCM allocation", ".wav", Wave(601), true);
            CheckSparseWave("excessive decoded PCM rejected before allocation", 400, 8, 96000, true);
            Check("truncated WAV rejected instead of becoming silence", ".wav", Wave(1)[..100], true);
            Check("empty WAV data rejected", ".wav", Wave(0), true);
            Check("malformed WAV header rejected", ".wav", new byte[] { 0, 1, 2, 3 }, true);
            byte[] trailing = Wave(1).Concat(Encoding.UTF8.GetBytes("trailing metadata outside RIFF")).ToArray();
            Check("trailing bytes outside declared RIFF ignored", ".wav", trailing, false);
            Console.WriteLine($"{passed} import preflight checks passed. Actual decoder coverage is in PlayerSmoke.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void Check(string label, string extension, byte[] bytes, bool reject)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + extension);
        try
        {
            File.WriteAllBytes(path, bytes);
            bool rejected = false;
            try { MediaPreflight.CheckDecodedSize(path, extension); }
            catch (InvalidDataException) { rejected = true; }
            if (rejected != reject) throw new Exception("FAIL " + label);
            Console.WriteLine("PASS " + label);
            passed++;
        }
        finally { File.Delete(path); }
    }

    // Large logical zero-filled fixtures exercise metadata bounds without allocating full recordings in RAM.
    private static void CheckSparseWave(string label, int seconds, int channels, int rate, bool reject)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try
        {
            int dataBytes = checked(seconds * channels * rate * 2);
            byte[] header = Wave(0, channels, rate);
            BitConverter.GetBytes(dataBytes + 36).CopyTo(header, 4);
            BitConverter.GetBytes(dataBytes).CopyTo(header, 40);
            File.WriteAllBytes(path, header);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write)) stream.SetLength(44L + dataBytes);
            bool rejected = false;
            try { MediaPreflight.CheckDecodedSize(path, ".wav"); }
            catch (InvalidDataException) { rejected = true; }
            if (rejected != reject) throw new Exception("FAIL " + label);
            Console.WriteLine("PASS " + label); passed++;
        }
        finally { File.Delete(path); }
    }

    // Syntactically complete 128 kbps MPEG1 Layer III mono frame headers; payload is deliberately synthetic.
    private static byte[] Mp3(int count)
    {
        byte[] bytes = new byte[count * 417];
        for (int i = 0; i < count; i++)
        {
            int offset = i * 417;
            bytes[offset] = 255; bytes[offset + 1] = 251; bytes[offset + 2] = 144; bytes[offset + 3] = 192;
        }
        return bytes;
    }

    private static byte[] Wave(int seconds, int channels = 1, int rate = 8000)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        int dataBytes = seconds * channels * rate * 2;
        writer.Write(0x46464952); writer.Write(dataBytes + 36); writer.Write(0x45564157);
        writer.Write(0x20746d66); writer.Write(16); writer.Write((short)1); writer.Write((short)channels);
        writer.Write(rate); writer.Write(rate * channels * 2); writer.Write((short)(channels * 2)); writer.Write((short)16);
        writer.Write(0x61746164); writer.Write(dataBytes); writer.Write(new byte[dataBytes]);
        return stream.ToArray();
    }
}

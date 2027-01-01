using System.Diagnostics;
using System.Text;
using RingToneMeNow.Import;

int checks = 0;
void Check(bool passed, string message)
{
    checks++;
    if (!passed) throw new Exception("FAIL: " + message);
    Console.WriteLine("PASS: " + message);
}
bool Contains(string text, string part) => text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
string testBase = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "RingToneMeNowSourceInfoTests"));
string directory = Path.Combine(testBase, Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    string cbr = Path.Combine(directory, "constant-192.mp3");
    WriteMp3(cbr, Enumerable.Repeat(192, 96).ToArray());
    var info = SourceAudioInfoReader.Read(cbr);
    Check(Math.Abs(info.BitRateKbps - 192) < .5 && !info.IsAverageBitRate, "MPEG1 Layer III CBR reports actual 192 kbps");
    Check(info.SampleRate == 44100 && info.Channels == 2 && (Contains(info.Codec, "MP3") || Contains(info.Codec, "Layer")), "MP3 frame headers expose sample rate, channels and codec");
    Check(Contains(info.BitRateDescription, "192") && !Contains(info.BitRateDescription, "average"), "CBR description does not mislabel bitrate as average");

    string artwork = Path.Combine(directory, "constant-192-with-artwork.mp3");
    WriteMp3(artwork, Enumerable.Repeat(192, 96).ToArray(), id3Bytes: 4 * 1024 * 1024);
    var tagged = SourceAudioInfoReader.Read(artwork);
    Check(Math.Abs(tagged.BitRateKbps - 192) < .5 && !tagged.IsAverageBitRate, "Large ID3 artwork does not inflate MP3 bitrate");
    Check(Math.Abs(tagged.DurationSeconds - info.DurationSeconds) < .03 || tagged.DurationSeconds == 0,
        "MP3 duration is not inferred from album-art bytes");

    int[] variedRates = Enumerable.Range(0, 120).Select(i => new[] { 128, 192, 256 }[i % 3]).ToArray();
    string variable = Path.Combine(directory, "variable-no-xing.mp3");
    double expectedAverage = WriteMp3(variable, variedRates);
    var varied = SourceAudioInfoReader.Read(variable);
    Check(varied.IsAverageBitRate && Math.Abs(varied.BitRateKbps - expectedAverage) < 3,
        "Variable frame headers report an average bitrate without a Xing tag");
    Check(Contains(varied.BitRateDescription, "average") || Contains(varied.BitRateDescription, "VBR"), "VBR description labels its average explicitly");
    string trailingTags = Path.Combine(directory, "variable-with-trailing-tags.mp3");
    byte[] apeFooter = new byte[32], id3v1 = new byte[128];
    Encoding.ASCII.GetBytes("APETAGEX").CopyTo(apeFooter, 0);
    BitConverter.GetBytes(2000u).CopyTo(apeFooter, 8); BitConverter.GetBytes(32u).CopyTo(apeFooter, 12);
    Encoding.ASCII.GetBytes("TAG").CopyTo(id3v1, 0);
    File.WriteAllBytes(trailingTags, File.ReadAllBytes(variable).Concat(apeFooter).Concat(id3v1).ToArray());
    var footerInfo = SourceAudioInfoReader.Read(trailingTags);
    Check(footerInfo.IsAverageBitRate && Math.Abs(footerInfo.BitRateKbps - varied.BitRateKbps) < .01,
        "Trailing APEv2 and ID3v1 metadata does not alter measured VBR bitrate");
    string variableXing = Path.Combine(directory, "variable-xing-with-artwork.mp3");
    expectedAverage = WriteMp3(variableXing, variedRates, id3Bytes: 1024 * 1024, xing: true);
    var xing = SourceAudioInfoReader.Read(variableXing);
    Check(xing.IsAverageBitRate && Math.Abs(xing.BitRateKbps - expectedAverage) < 3,
        "Xing frame/byte counts give VBR average without metadata size bias");

    string infoCbr = Path.Combine(directory, "constant-info.mp3");
    WriteMp3(infoCbr, Enumerable.Repeat(192, 96).ToArray(), infoMarker: true);
    var infoHeader = SourceAudioInfoReader.Read(infoCbr);
    Check(Math.Abs(infoHeader.BitRateKbps - 192) < .5 && !infoHeader.IsAverageBitRate,
        "LAME Info marker remains CBR rather than automatically VBR");

    string mpeg2 = Path.Combine(directory, "mpeg2-mono-64.mp3");
    WriteMp3(mpeg2, Enumerable.Repeat(64, 96).ToArray(), version: 2, mono: true);
    var lowRate = SourceAudioInfoReader.Read(mpeg2);
    Check(Math.Abs(lowRate.BitRateKbps - 64) < .5 && lowRate.SampleRate == 22050 && lowRate.Channels == 1,
        "MPEG2 Layer III uses its own bitrate/sample-rate table");

    string pcm16 = Path.Combine(directory, "pcm16.wav");
    WriteWave(pcm16, 1, 16);
    var wave = SourceAudioInfoReader.Read(pcm16);
    Check(wave.SampleRate == 48000 && wave.Channels == 2 && wave.BitsPerSample == 16,
        "PCM16 WAV header preserves rate, channel count and bit depth");
    Check(Math.Abs(wave.PcmDataRateKbps - 1536) < .01 && wave.BitRateKbps == 0 && Contains(wave.BitRateDescription, "uncompressed"),
        "WAV reports 1536 kbps uncompressed PCM data rate separately from compressed bitrate");
    string float32 = Path.Combine(directory, "float32.wav");
    WriteWave(float32, 3, 32);
    var floating = SourceAudioInfoReader.Read(float32);
    Check(floating.BitsPerSample == 32 && Math.Abs(floating.PcmDataRateKbps - 3072) < .01 &&
        (Contains(floating.Codec, "float") || Contains(floating.Details, "float")),
        "IEEE float WAV reports 32-bit float and correct uncompressed data rate");
    string compressedWave = Path.Combine(directory, "compressed-tag.wav");
    WriteWave(compressedWave, 0x55, 16);
    var unknownWave = SourceAudioInfoReader.Read(compressedWave);
    Check(unknownWave.BitRateKbps == 0 && unknownWave.PcmDataRateKbps == 0 && !Contains(unknownWave.Codec, "integer PCM"),
        "Unrecognized compressed WAV tag is not mislabeled as uncompressed PCM");

    foreach (var payload in new[]
    {
        Array.Empty<byte>(), new byte[] { 255, 251, 240, 0 }, Encoding.ASCII.GetBytes("not MP3 frames"),
        new byte[] { 73, 68, 51, 3, 0, 0, 127, 127, 127, 127, 0 }
    })
    {
        string malformed = Path.Combine(directory, "malformed-" + checks + ".mp3");
        File.WriteAllBytes(malformed, payload);
        var unknown = SourceAudioInfoReader.Read(malformed);
        Check(unknown.BitRateKbps == 0 && !double.IsNaN(unknown.BitRateKbps), "Malformed/empty MP3 stays safely unknown (case " + checks + ")");
    }
    string mp4 = Path.Combine(directory, "unknown-audio.mp4");
    // Codec-name text in a container does not identify the selected audio track or bitrate.
    File.WriteAllBytes(mp4, new byte[] { 0, 0, 0, 24 }.Concat(Encoding.ASCII.GetBytes("ftypmp42....avc1....mp4a")).ToArray());
    var video = SourceAudioInfoReader.Read(mp4);
    Check(video.BitRateKbps == 0 && (Contains(video.Codec, "unknown") || Contains(video.Codec, "not inspected")) && !Contains(video.Codec, "AAC"),
        "MP4 codec and audio bitrate stay unknown instead of inferring AAC or video bitrate");
    var playback = SourceAudioInfoReader.PlaybackCaptureInfo();
    Check(playback.BitRateKbps == 0 && Contains(playback.Details, "Windows") && Contains(playback.Details, "original") && Contains(playback.Details, "unknown"),
        "WASAPI source details explicitly leave original stream codec/bitrate unknown");

    string root = FindRepositoryRoot();
    if (root != null)
    {
        string fixtures = Path.Combine(root, "Tools", "Fixtures", "generated");
        string realCbr = Path.Combine(fixtures, "known-loop-120bpm.mp3");
        if (File.Exists(realCbr))
        {
            var actualCbr = SourceAudioInfoReader.Read(realCbr);
            Check(Math.Abs(actualCbr.BitRateKbps - 192) < 1 && !actualCbr.IsAverageBitRate,
                "Actual FFmpeg/LAME 192 kbps fixture reports CBR correctly");
        }
        string encoder = FindFfmpeg(root), wav = Path.Combine(fixtures, "known-loop-120bpm.wav");
        if (encoder != null && File.Exists(wav))
        {
            string realVbr = Path.Combine(directory, "actual-lame-vbr.mp3");
            var start = new ProcessStartInfo(encoder) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (string arg in new[] { "-hide_banner", "-loglevel", "error", "-y", "-i", wav, "-codec:a", "libmp3lame", "-q:a", "4", realVbr }) start.ArgumentList.Add(arg);
            using var process = Process.Start(start);
            if (!process.WaitForExit(30000)) { process.Kill(); throw new TimeoutException("Offline VBR fixture encoding timed out."); }
            string error = process.StandardError.ReadToEnd();
            Check(process.ExitCode == 0 && File.Exists(realVbr), "Offline VBR test fixture encodes successfully without playback");
            var actualVbr = SourceAudioInfoReader.Read(realVbr);
            Check(actualVbr.IsAverageBitRate && actualVbr.BitRateKbps > 20 && actualVbr.BitRateKbps < 320 && actualVbr.DurationSeconds > 15 && actualVbr.DurationSeconds < 17,
                "Actual LAME VBR file reports a plausible labelled average and duration");
            Console.WriteLine("Actual VBR: " + actualVbr.BitRateDescription + "; " + actualVbr.Details);
        }
        else Console.WriteLine("SKIP: FFmpeg or original fixture unavailable; synthetic VBR cases still ran.");
    }
    Console.WriteLine("All " + checks + " source-info checks passed.");
}
finally
{
    string resolved = Path.GetFullPath(directory);
    if (resolved.StartsWith(testBase + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Directory.Exists(resolved)) Directory.Delete(resolved, true);
}

static double WriteMp3(string path, int[] rates, int version = 1, bool mono = false, int id3Bytes = 0, bool xing = false, bool infoMarker = false)
{
    int rate = version == 1 ? 44100 : 22050, samplesPerFrame = version == 1 ? 1152 : 576;
    int[] table = version == 1 ? new[] { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 } :
        new[] { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160 };
    var frames = new List<byte[]>();
    for (int i = 0; i < rates.Length; i++)
    {
        int padding = i % 2;
        int length = (version == 1 ? 144000 : 72000) * rates[i] / rate + padding;
        var frame = new byte[length];
        frame[0] = 255; frame[1] = version == 1 ? (byte)251 : (byte)243;
        frame[2] = (byte)((Array.IndexOf(table, rates[i]) << 4) | (padding << 1)); frame[3] = mono ? (byte)192 : (byte)0;
        frames.Add(frame);
    }
    int audioBytes = frames.Sum(frame => frame.Length);
    if (xing || infoMarker)
    {
        int offset = 4 + (version == 1 ? (mono ? 17 : 32) : (mono ? 9 : 17));
        Encoding.ASCII.GetBytes(infoMarker ? "Info" : "Xing").CopyTo(frames[0], offset);
        WriteBigEndian(frames[0], offset + 4, 3);
        WriteBigEndian(frames[0], offset + 8, rates.Length);
        WriteBigEndian(frames[0], offset + 12, audioBytes);
    }
    using var output = File.Create(path);
    if (id3Bytes > 0)
    {
        byte[] tag = new byte[10 + id3Bytes];
        Encoding.ASCII.GetBytes("ID3").CopyTo(tag, 0); tag[3] = 3;
        tag[6] = (byte)((id3Bytes >> 21) & 127); tag[7] = (byte)((id3Bytes >> 14) & 127);
        tag[8] = (byte)((id3Bytes >> 7) & 127); tag[9] = (byte)(id3Bytes & 127);
        output.Write(tag);
    }
    foreach (byte[] frame in frames) output.Write(frame);
    return audioBytes * 8.0 / (rates.Length * samplesPerFrame / (double)rate) / 1000;
}

static void WriteBigEndian(byte[] data, int offset, int value)
{
    data[offset] = (byte)(value >> 24); data[offset + 1] = (byte)(value >> 16);
    data[offset + 2] = (byte)(value >> 8); data[offset + 3] = (byte)value;
}

static void WriteWave(string path, ushort format, ushort bits)
{
    const int frames = 4800, rate = 48000, channels = 2;
    int align = channels * bits / 8, size = frames * align;
    using var writer = new BinaryWriter(File.Create(path));
    writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + size); writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
    writer.Write(16); writer.Write(format); writer.Write((ushort)channels); writer.Write(rate); writer.Write(rate * align);
    writer.Write((ushort)align); writer.Write(bits); writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(size); writer.Write(new byte[size]);
}

static string FindRepositoryRoot()
{
    DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
    while (current != null)
    {
        if (Directory.Exists(Path.Combine(current.FullName, "Assets", "RingToneMeNow"))) return current.FullName;
        current = current.Parent;
    }
    return null;
}

static string FindFfmpeg(string root)
{
    string cache = Path.Combine(root, "Tools", ".cache");
    if (Directory.Exists(cache))
    {
        string candidate = Directory.EnumerateFiles(cache, "ffmpeg.exe", SearchOption.AllDirectories).FirstOrDefault();
        if (candidate != null) return candidate;
    }
    foreach (string item in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
    {
        try { string candidate = Path.Combine(item, "ffmpeg.exe"); if (File.Exists(candidate)) return candidate; } catch (ArgumentException) { }
    }
    return null;
}

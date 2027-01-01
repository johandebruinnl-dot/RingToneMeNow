using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using RingToneMeNow.Core;
using RingToneMeNow.Export;

string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
string encoder = Path.Combine(root, "Assets", "StreamingAssets", "Encoder", "libmp3lame.dll");
string ffmpeg = Path.Combine(root, "Tools", ".cache", "ffmpeg", "ffmpeg-9.0.2-essentials_build", "bin", "ffmpeg.exe");
string ffprobe = Path.Combine(Path.GetDirectoryName(ffmpeg), "ffprobe.exe");
string output = Path.Combine(root, "TestResults", "MP3Export");
Directory.CreateDirectory(output);
var results = new List<object>();
bool passed = true;
void Check(bool ok, string name, string detail)
{
    results.Add(new { name, passed = ok, detail }); passed &= ok;
    Console.WriteLine((ok ? "PASS " : "FAIL ") + name + ": " + detail);
}
string Run(string program, params string[] arguments)
{
    var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (string argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start);
    var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
    if (!process.WaitForExit(30000)) { process.Kill(); throw new TimeoutException(program + " exceeded its test deadline."); }
    Task.WaitAll(stdout, stderr);
    if (process.ExitCode != 0) throw new Exception(program + " failed: " + stderr.Result);
    return stdout.Result;
}

try
{
    foreach (var test in new[] { (name: "stereo-48k", rate: 48000, channels: 2, seconds: 4.0, bitRate: 192),
        (name: "mono-44100", rate: 44100, channels: 1, seconds: 3.25, bitRate: 192),
        (name: "stereo-96k-resampled", rate: 96000, channels: 2, seconds: 1.25, bitRate: 192),
        (name: "low-128kbps", rate: 48000, channels: 2, seconds: 4.0, bitRate: 128),
        (name: "best-320kbps", rate: 48000, channels: 2, seconds: 4.0, bitRate: 320) })
    {
        string path = Path.Combine(output, test.name + " ünicode space.mp3");
        if (File.Exists(path)) File.Delete(path);
        var source = Tone(test.rate, test.channels, test.seconds);
        Mp3ExportResult encoded = Mp3Encoder.Export(source, path, encoder, test.bitRate);
        Check(File.Exists(path) && encoded.FileBytes > 1000 && encoded.EncoderVersion == "3.100" && encoded.BitRateKbps == test.bitRate, test.name + " native LAME export", $"{encoded.FileBytes} bytes, LAME {encoded.EncoderVersion}, {encoded.BitRateKbps} kbps, source {encoded.DurationSeconds:F5}s; delay={encoded.EncoderDelayFrames}, padding={encoded.EncoderPaddingFrames} frames.");
        using var probe = JsonDocument.Parse(Run(ffprobe, "-v", "error", "-select_streams", "a:0", "-show_streams", "-show_format", "-of", "json", path));
        var stream = probe.RootElement.GetProperty("streams")[0];
        int rate = int.Parse(stream.GetProperty("sample_rate").GetString()); int channels = stream.GetProperty("channels").GetInt32();
        double containerDuration = double.Parse(probe.RootElement.GetProperty("format").GetProperty("duration").GetString(), System.Globalization.CultureInfo.InvariantCulture);
        int bitRate = int.Parse(stream.GetProperty("bit_rate").GetString());
        Check(stream.GetProperty("codec_name").GetString() == "mp3" && channels == source.Channels && rate == encoded.SampleRate && bitRate == test.bitRate * 1000,
            test.name + " independent codec/channel validation", $"ffprobe: MP3, {rate} Hz, {channels} channels, {bitRate} bps; reported duration {containerDuration:F5}s.");
        string raw = Path.Combine(output, test.name + ".decoded.f32");
        Run(ffmpeg, "-v", "error", "-nostdin", "-y", "-i", path, "-map", "0:a:0", "-acodec", "pcm_f32le", "-f", "f32le", raw);
        byte[] bytes = File.ReadAllBytes(raw); float[] decoded = new float[bytes.Length / 4]; Buffer.BlockCopy(bytes, 0, decoded, 0, bytes.Length);
        double duration = (double)decoded.Length / channels / rate;
        Check(Math.Abs(duration - source.Duration) <= 1.0 / rate && decoded.All(float.IsFinite), test.name + " decoded duration honors LAME delay/padding metadata", $"Independent FFmpeg decode {duration:F6}s versus source {source.Duration:F6}s, all finite PCM.");
        double rms = Math.Sqrt(decoded.Sum(v => (double)v * v) / decoded.Length);
        Check(rms > .1 && rms < .3, test.name + " actual audible PCM preserved", $"Decoded RMS {rms:F5}; no endpoint audio is played by these tests.");
        if (rate == source.SampleRate)
        {
            double energy = 0, error = 0;
            for (int i = 0; i < decoded.Length; i++) { energy += source.Samples[i] * source.Samples[i]; double difference = decoded[i] - source.Samples[i]; error += difference * difference; }
            double snr = 10 * Math.Log10(energy / error);
            Check(snr > 20, test.name + " waveform survives lossy encoding", $"Source/decode SNR={snr:F2} dB after gapless metadata trimming.");
        }
        double seam = 0;
        for (int c = 0; c < channels; c++) seam = Math.Max(seam, Math.Abs(decoded[c] - decoded[decoded.Length - channels + c]));
        Check(seam < .1, test.name + " periodic fixture boundary remains bounded", $"Decoded sample jump {seam:F6}; MP3 is lossy and OS players may ignore gapless metadata.");
    }
    RecordingExportChecks.Run(Check, Run, output, encoder, ffmpeg, ffprobe);
    var shortAudio = Tone(48000, 2, .25);
    bool missingRejected = false;
    try { Mp3Encoder.Export(shortAudio, Path.Combine(output, "missing.mp3"), Path.Combine(output, "absent.dll")); }
    catch (FileNotFoundException) { missingRejected = true; }
    Check(missingRejected && !File.Exists(Path.Combine(output, "missing.mp3")), "Missing encoder is an actionable failure", "No output MP3 is reported or left behind.");
    bool unsupportedQuality = false;
    try { Mp3Encoder.Export(shortAudio, Path.Combine(output, "invalid-quality.mp3"), encoder, 256); }
    catch (ArgumentOutOfRangeException) { unsupportedQuality = true; }
    Check(unsupportedQuality && !File.Exists(Path.Combine(output, "invalid-quality.mp3")), "Unsupported quality cannot silently choose another bitrate", "Only the explicit 128/192/320 kbps presets are accepted.");
    string existing = Path.Combine(output, "existing.mp3"); File.WriteAllText(existing, "preserve-existing-output");
    bool overwriteRejected = false;
    try { Mp3Encoder.Export(shortAudio, existing, encoder); } catch (IOException) { overwriteRejected = true; }
    Check(overwriteRejected && File.ReadAllText(existing) == "preserve-existing-output", "Existing output remains intact", "An existing filename is rejected before encoding.");
    bool longRejected = false;
    try { Mp3Encoder.Export(Tone(8000, 1, 30), Path.Combine(output, "too-long.mp3"), encoder); } catch (ArgumentException) { longRejected = true; }
    Check(longRejected, "MP3 loop limit remains under thirty seconds", "A thirty-second source must be shortened before export.");
    string blocked = Path.Combine(output, "directory-conflict.mp3"); Directory.CreateDirectory(blocked);
    bool blockedRejected = false;
    try { Mp3Encoder.Export(shortAudio, blocked, encoder); } catch (IOException) { blockedRejected = true; }
    Check(blockedRejected && Directory.Exists(blocked) && Directory.GetFiles(output, ".rtmn-*").Length == 0,
        "Failed final move leaves no partial MP3", "An output-directory conflict preserves the destination and cleans the temporary encoded file.");
}
catch (Exception ex) { Check(false, "MP3 export test execution", ex.ToString()); }

File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { passed, runtime = Environment.Version.ToString(), results }, new JsonSerializerOptions { WriteIndented = true }));
return passed ? 0 : 1;

static AudioData Tone(int rate, int channels, double seconds)
{
    int frames = (int)Math.Round(rate * seconds); float[] samples = new float[frames * channels];
    for (int f = 0; f < frames; f++)
    {
        samples[f * channels] = (float)(.25 * Math.Sin(2 * Math.PI * 440 * f / rate));
        if (channels == 2) samples[f * 2 + 1] = (float)(.25 * Math.Sin(2 * Math.PI * 880 * f / rate));
    }
    return new AudioData(samples, rate, channels);
}

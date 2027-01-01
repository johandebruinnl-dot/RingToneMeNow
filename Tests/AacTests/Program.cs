using System.Diagnostics;
using System.Text.Json;
using RingToneMeNow.Core;
using RingToneMeNow.Export;

string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
string directory = Path.Combine(root, "TestResults", "AACExport", "run-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
string bin = Path.Combine(root, "Tools", ".cache", "ffmpeg", "ffmpeg-9.0.2-essentials_build", "bin");
var checks = new List<object>(); bool passed = true;
void Check(bool value, string name, object details = null)
{ checks.Add(new { name, passed = value, details }); passed &= value; Console.WriteLine((value ? "PASS " : "FAIL ") + name); }
string Run(string executable, params string[] arguments)
{
    var info = new ProcessStartInfo(Path.Combine(bin, executable)) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
    foreach (string argument in arguments) info.ArgumentList.Add(argument);
    using var process = Process.Start(info); string output = process.StandardOutput.ReadToEnd(), error = process.StandardError.ReadToEnd();
    process.WaitForExit(); if (process.ExitCode != 0) throw new Exception(executable + ": " + error); return output;
}
AudioData Fixture(int rate, int channels, double seconds)
{
    var samples = new float[(int)Math.Round(rate * seconds) * channels];
    for (int frame = 0; frame < samples.Length / channels; frame++)
        for (int channel = 0; channel < channels; channel++) samples[frame * channels + channel] = (float)(.2 * Math.Sin(2 * Math.PI * (channel == 0 ? 440 : 880) * frame / rate));
    return new AudioData(samples, rate, channels);
}
bool Throws(Action action) { try { action(); return false; } catch { return true; } }
try
{
    foreach (var test in new[] {
        (name:"stereo48-m4a192", rate:48000, channels:2, seconds:8.123, bitrate:192, extension:".m4a", full:false),
        (name:"mono44-m4r128", rate:44100, channels:1, seconds:6.25, bitrate:128, extension:".m4r", full:false),
        (name:"stereo96-resample160", rate:96000, channels:2, seconds:4.5, bitrate:160, extension:".m4a", full:false),
        (name:"mono8-resample96", rate:8000, channels:1, seconds:3.0, bitrate:96, extension:".m4r", full:false),
        (name:"full75-m4a192", rate:48000, channels:2, seconds:75.0, bitrate:192, extension:".m4a", full:true) })
    {
        var audio = Fixture(test.rate, test.channels, test.seconds);
        string path = Path.Combine(directory, "Audio ü 音楽 " + test.name + test.extension);
        AacExportResult result = test.full ? AacEncoder.ExportRecording(audio, path, test.bitrate) : AacEncoder.Export(audio, path, test.bitrate);
        using var probe = JsonDocument.Parse(Run("ffprobe.exe", "-v", "error", "-show_streams", "-show_format", "-of", "json", path));
        var stream = probe.RootElement.GetProperty("streams")[0]; var format = probe.RootElement.GetProperty("format");
        double duration = double.Parse(format.GetProperty("duration").GetString(), System.Globalization.CultureInfo.InvariantCulture);
        Check(stream.GetProperty("codec_name").GetString() == "aac" && stream.GetProperty("profile").GetString() == "LC" && format.GetProperty("format_name").GetString().Contains("m4a"), test.name + " real AAC-LC MPEG4 container");
        Check(stream.GetProperty("channels").GetInt32() == test.channels && int.Parse(stream.GetProperty("sample_rate").GetString()) == result.SampleRate, test.name + " channels and encoded rate");
        int measuredBitrate = int.Parse(stream.GetProperty("bit_rate").GetString());
        Check(Math.Abs(measuredBitrate - test.bitrate * 1000) < test.bitrate * 150, test.name + " requested AAC bitrate independently measured", new { requestedKbps = test.bitrate, measuredBitrate });
        Check(Math.Abs(duration - audio.Duration) < .10, test.name + " duration within AAC frame allowance", new { source = audio.Duration, container = duration });
        string raw = path + ".f32";
        Run("ffmpeg.exe", "-v", "error", "-nostdin", "-n", "-i", path, "-map", "0:a:0", "-acodec", "pcm_f32le", "-f", "f32le", raw);
        double[] energy = new double[test.channels]; int[] crossings = new int[test.channels]; float[] previous = new float[test.channels]; long values = 0;
        using (var input = new BinaryReader(File.OpenRead(raw)))
            while (input.BaseStream.Position < input.BaseStream.Length)
            {
                float value = input.ReadSingle(); if (!float.IsFinite(value)) throw new Exception("Non-finite decoded AAC sample.");
                int channel = (int)(values % test.channels); energy[channel] += value * value;
                if (previous[channel] < 0 && value >= 0) crossings[channel]++; previous[channel] = value; values++;
            }
        double decodedSeconds = (double)values / test.channels / result.SampleRate;
        Check(Math.Abs(decodedSeconds - audio.Duration) < .11 && energy.All(e => Math.Sqrt(e / (values / test.channels)) > .10), test.name + " independently decoded finite nonzero audio", new { decodedSeconds });
        Check(crossings.Select((count, channel) => Math.Abs(count / decodedSeconds - (channel == 0 ? 440 : 880)) < 15).All(x => x), test.name + " independent channel marker frequencies");
        byte[] original = File.ReadAllBytes(path);
        Check(Throws(() => { if (test.full) AacEncoder.ExportRecording(audio, path, test.bitrate); else AacEncoder.Export(audio, path, test.bitrate); }) && original.SequenceEqual(File.ReadAllBytes(path)), test.name + " existing output protected");
    }
    var maximumAudio = Fixture(8000, 1, 600);
    string maximumPath = Path.Combine(directory, "complete-600-second-recording.m4a");
    var maximum = AacEncoder.ExportRecording(maximumAudio, maximumPath);
    using (var maximumProbe = JsonDocument.Parse(Run("ffprobe.exe", "-v", "error", "-show_format", "-of", "json", maximumPath)))
    {
        double maximumDuration = double.Parse(maximumProbe.RootElement.GetProperty("format").GetProperty("duration").GetString(), System.Globalization.CultureInfo.InvariantCulture);
        Check(maximum.DurationSeconds == 600 && Math.Abs(maximumDuration - 600) < .1 && maximum.FileBytes > 1000, "Complete ten-minute M4A boundary is encoded", new { maximumDuration });
    }
    string ringtoneBoundary = Path.Combine(directory, "complete-29-second-ringtone.m4r");
    AacEncoder.Export(Fixture(44100, 1, 29), ringtoneBoundary);
    using (var boundaryProbe = JsonDocument.Parse(Run("ffprobe.exe", "-v", "error", "-show_format", "-of", "json", ringtoneBoundary)))
    {
        double boundaryDuration = double.Parse(boundaryProbe.RootElement.GetProperty("format").GetProperty("duration").GetString(), System.Globalization.CultureInfo.InvariantCulture);
        Check(boundaryDuration >= 29 && boundaryDuration < 30, "Maximum M4R remains below Apple's thirty-second limit including AAC frames", new { boundaryDuration });
    }
    Check(Throws(() => AacEncoder.Export(Fixture(8000, 1, 30), Path.Combine(directory, "too-long.m4r"))), "Short ringtone limit retained");
    Check(Throws(() => AacEncoder.ExportRecording(Fixture(8000, 1, 30), Path.Combine(directory, "full-is-not-ringtone.m4r"))), "Full API cannot create an overlong M4R ringtone");
    Check(Throws(() => AacEncoder.ExportRecording(Fixture(8000, 1, 600.01), Path.Combine(directory, "over600.m4a"))), "Full recording limit retained");
    Check(Throws(() => AacEncoder.Export(Fixture(8000, 1, 1), Path.Combine(directory, "unsupported.m4a"), 320)), "Unsupported AAC320 fails honestly");
    Check(Throws(() => AacEncoder.Export(Fixture(8000, 1, 1), Path.Combine(directory, "wrong.mp3"))), "Wrong extension rejected");
    string blockedOutput = Path.Combine(directory, "destination-is-a-folder.m4a"); Directory.CreateDirectory(blockedOutput);
    Check(Throws(() => AacEncoder.Export(Fixture(8000, 1, 1), blockedOutput)) && Directory.Exists(blockedOutput) && !Directory.EnumerateFileSystemEntries(blockedOutput).Any(),
        "Failed final commit preserves an existing directory and cleans the completed temporary encode");
    Check(!Directory.EnumerateFiles(directory).Any(p => Path.GetFileName(p).StartsWith(".rtmn-")), "No incomplete conversion files remain");
}
catch (Exception ex) { Check(false, "Exception", ex.ToString()); }
File.WriteAllText(Path.Combine(root, "TestResults", "AACExport", "report.json"), JsonSerializer.Serialize(new { passed, directory, checks }, new JsonSerializerOptions { WriteIndented = true }));
return passed ? 0 : 1;

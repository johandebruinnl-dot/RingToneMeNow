using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using RingToneMeNow.Core;
using RingToneMeNow.Storage;

string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
string outputRoot = Path.Combine(root, "TestResults", "Workflow");
string output = Path.Combine(outputRoot, "run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
Directory.CreateDirectory(output);
string encoder = Path.Combine(root, "Assets", "StreamingAssets", "Encoder", "libmp3lame.dll");
string ffmpeg = Path.Combine(root, "Tools", ".cache", "ffmpeg", "ffmpeg-9.0.2-essentials_build", "bin", "ffmpeg.exe");
string ffprobe = Path.Combine(Path.GetDirectoryName(ffmpeg), "ffprobe.exe");
var checks = new List<CheckResult>();
void Check(bool passed, string name, string detail)
{
    checks.Add(new CheckResult { Passed = passed, Name = name, Detail = detail });
    Console.WriteLine((passed ? "PASS " : "FAIL ") + name + ": " + detail);
}
string Run(string program, params string[] arguments)
{
    var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (string argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start);
    var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
    if (!process.WaitForExit(30000)) { process.Kill(); throw new TimeoutException("Offline decoder exceeded its deadline."); }
    Task.WaitAll(stdout, stderr);
    if (process.ExitCode != 0) throw new IOException("Offline decoder failed: " + stderr.Result);
    return stdout.Result;
}

try
{
    string settings = Path.Combine(output, "settings", "export-folder.txt");
    string firstFolder = Path.Combine(output, "First folder ünicode 音楽");
    string secondFolder = Path.Combine(output, "Second folder späce");
    var preference = new ExportFolderPreference(settings, firstFolder);
    preference.Set(firstFolder);
    Check(new ExportFolderPreference(settings, secondFolder).DirectoryPath == Path.GetFullPath(firstFolder),
        "Unicode export folder persists across a fresh preference instance", "The UTF-8 settings file restores the exact path, including spaces and non-ASCII characters.");
    File.WriteAllText(Path.Combine(firstFolder, "older-export.wav"), "existing user output");
    preference.Set(secondFolder);
    Check(File.Exists(Path.Combine(firstFolder, "older-export.wav")) && !File.Exists(Path.Combine(secondFolder, "older-export.wav")) &&
        new ExportFolderPreference(settings, firstFolder).DirectoryPath == Path.GetFullPath(secondFolder),
        "Changing the destination preserves existing exports", "The new folder becomes persistent while older files remain in their original directory.");
    string previousSetting = File.ReadAllText(settings), priorDirectory = preference.DirectoryPath;
    string blocker = Path.Combine(output, "not-a-directory"); File.WriteAllText(blocker, "keep");
    bool unavailableRejected = false;
    try { preference.Set(Path.Combine(blocker, "unwritable-child")); } catch (IOException) { unavailableRejected = true; }
    Check(unavailableRejected && preference.DirectoryPath == priorDirectory && File.ReadAllText(settings) == previousSetting,
        "Unavailable export destination retains the previous preference", "A path below a regular file cannot become a writable directory and does not replace saved settings.");
    bool relativeRejected = false;
    try { preference.Set("relative-output"); } catch (IOException) { relativeRejected = true; }
    Check(relativeRejected && preference.DirectoryPath == priorDirectory && File.ReadAllText(settings) == previousSetting,
        "Relative destination paths cannot silently change the preference", "Validation fails before persistent state changes.");
    bool settingsFailure = false;
    using (var locked = new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.Read))
        try { preference.Set(firstFolder); } catch (IOException) { settingsFailure = true; }
    Check(settingsFailure && preference.DirectoryPath == priorDirectory && File.ReadAllText(settings) == previousSetting,
        "Failed settings write is not reported as a successful destination change", "A sharing conflict leaves the previous in-memory and persisted preference intact.");
    Check(Directory.GetFiles(output, ".ringtonemenow-write-check-*", SearchOption.AllDirectories).Length == 0,
        "Writable-directory probes are cleaned", "No validation scratch files remain after successful or failed preference changes.");
    bool openMissingRejected = false;
    try { WindowsFolders.Open(Path.Combine(output, "missing-folder")); } catch (DirectoryNotFoundException) { openMissingRejected = true; }
    Check(openMissingRejected, "Open-folder rejects a missing directory before shell invocation", "No Explorer window, native dialog or live app is opened by this test suite.");

    var recording = LongRecording();
    ulong rawHash = Hash(recording.Samples);
    string archived = RecordingStore.Save(Path.Combine(output, "Raw Recordings"), "Original song ü.wav", recording);
    var archive = ReadWaveHeader(archived);
    Check(archive.Frames == recording.FrameCount && archive.Channels == 2 && archive.Rate == 8000 && archive.Bits == 16 &&
        Math.Abs(archive.Duration - 241) < .00001 && new FileInfo(archived).Length == 44L + recording.Samples.Length * 2,
        "The complete four-minute source is archived independently of a short loop", $"PCM16 WAV: {archive.Frames} frames, {archive.Channels} channels, {archive.Rate} Hz, {archive.Duration:F3}s.");
    Check(Hash(recording.Samples) == rawHash, "Raw archive preserves its input PCM", "Saving the full source does not alter the recording's sample array.");
    bool archiveFailed = false; string failedArchive = null;
    try { failedArchive = RecordingStore.Save(Path.Combine(blocker, "recordings"), "failure.wav", recording); } catch (IOException) { archiveFailed = true; }
    Check(archiveFailed && failedArchive == null && Directory.GetFiles(output, "*.saving", SearchOption.AllDirectories).Length == 0,
        "Failed source backup cannot report a saved recording", "An unavailable destination throws and leaves no partially saved WAV.");

    var music = DemoAudio.Create(48000);
    var analysis = LoopAnalyzer.Analyze(music);
    var ideas = analysis.Candidates;
    Check(ideas.Count >= 2, "Batch input contains multiple analyzed musical ideas", $"The deterministic 120 BPM fixture produces {ideas.Count} candidates.");
    if (ideas.Count < 2) throw new InvalidOperationException("The fixture needs at least two analyzed loop candidates.");
    ulong inputHash = Hash(music.Samples);
    var bounds = ideas.Select(c => (c.StartFrame, c.EndFrame)).ToArray();
    int selectedStart = ideas[0].StartFrame, selectedEnd = ideas[0].EndFrame;
    foreach (LoopFileFormat format in new[] { LoopFileFormat.Wav, LoopFileFormat.Mp3, LoopFileFormat.M4a, LoopFileFormat.M4r })
    {
        string destination = Path.Combine(output, "All ideas " + format + " ü");
        var progress = new List<float>();
        int quality = format == LoopFileFormat.Mp3 ? 320 : 192;
        var batch = LoopExportService.SaveAll(music, ideas, .012, destination, "Recorded source ü.wav", format, encoder,
            (value, text) => progress.Add(value), bitRateKbps: quality);
        Check(batch.Saved.Count == ideas.Count && batch.Requested == ideas.Count && batch.Failures.Count == 0 && !batch.Canceled,
            format + " saves every detected idea", $"{batch.Saved.Count}/{batch.Requested} outputs with no per-idea failure.");
        Check(batch.Saved.Select(s => s.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() == ideas.Count &&
            batch.Saved.Select((s, i) => Path.GetFileName(s.Path).Contains("_Idea_" + (i + 1).ToString("00") + "_")).All(v => v),
            format + " gives every idea a distinct numbered filename", "Numbers match the visible candidate order and filenames remain unique.");
        bool audioValid = true;
        foreach (var saved in batch.Saved)
        {
            using var probe = JsonDocument.Parse(Run(ffprobe, "-v", "error", "-select_streams", "a:0", "-show_streams", "-of", "json", saved.Path));
            var stream = probe.RootElement.GetProperty("streams")[0];
            int rate = int.Parse(stream.GetProperty("sample_rate").GetString()), channels = stream.GetProperty("channels").GetInt32();
            audioValid &= format == LoopFileFormat.Mp3
                ? stream.GetProperty("codec_name").GetString() == "mp3" && int.Parse(stream.GetProperty("bit_rate").GetString()) == quality * 1000
                : LoopFileFormats.IsAac(format)
                    ? stream.GetProperty("codec_name").GetString() == "aac" && stream.GetProperty("profile").GetString() == "LC"
                    : stream.GetProperty("codec_name").GetString() == "pcm_s16le";
            audioValid &= Path.GetExtension(saved.Path) == LoopFileFormats.Extension(format) && saved.OutputSampleRate == rate && saved.OutputChannels == channels;
            string raw = saved.Path + ".decoded.f32";
            Run(ffmpeg, "-v", "error", "-nostdin", "-y", "-i", saved.Path, "-map", "0:a:0", "-acodec", "pcm_f32le", "-f", "f32le", raw);
            byte[] bytes = File.ReadAllBytes(raw); float[] decoded = new float[bytes.Length / 4]; Buffer.BlockCopy(bytes, 0, decoded, 0, bytes.Length);
            double duration = (double)decoded.Length / rate / channels;
            double rms = decoded.Length == 0 ? 0 : Math.Sqrt(decoded.Sum(s => (double)s * s) / decoded.Length);
            double durationAllowance = LoopFileFormats.IsAac(format) ? .11 : 1.01 / rate;
            audioValid &= duration > 0 && duration <= 29 + durationAllowance && Math.Abs(duration - saved.DurationSeconds) <= durationAllowance && rms > .01 && channels == music.Channels && decoded.All(float.IsFinite);
        }
        Check(audioValid, format + " outputs independently decode to non-silent loops below twenty-nine seconds",
            "Offline FFmpeg verifies codec/extension, actual output metadata, finite nonzero PCM, and duration (exact for WAV/MP3; AAC frame allowance below 0.11s).");
        string summary = File.ReadAllText(batch.SummaryPath);
        bool summaryValid = batch.SummaryError == null && summary.Contains("Saved: " + ideas.Count + " / " + ideas.Count);
        foreach (var saved in batch.Saved)
            summaryValid &= summary.Contains("Idea " + saved.IdeaNumber.ToString("00") + " | " + Clock((double)saved.SourceStartFrame / music.SampleRate) +
                " to " + Clock((double)saved.SourceEndFrame / music.SampleRate) + " | loop " + saved.DurationSeconds.ToString("0.000", CultureInfo.InvariantCulture) + " s | " + Path.GetFileName(saved.Path));
        Check(summaryValid, format + " summary maps numbered files to source timestamps", "Every saved line includes its idea number, source start/end, rendered duration and exact filename.");
        Check(format == LoopFileFormat.Mp3 ? summary.Contains("MP3 bitrate: 320 kbps") : LoopFileFormats.IsAac(format)
                ? summary.Contains("AAC-LC bitrate: 192 kbps") && !summary.Contains("MP3 bitrate:")
                : !summary.Contains("MP3 bitrate:") && !summary.Contains("AAC-LC bitrate:"),
            format + " summary reports the applicable export quality", "MP3 records its own preset; AAC records 192 kbps without inheriting MP3 320; PCM WAV has no compressed bitrate.");
        Check(progress.Count == ideas.Count + 1 && progress[0] == 0 && progress[^1] == 1,
            format + " batch progress reaches completion", "Progress reflects the complete requested batch.");
    }
    Check(Hash(music.Samples) == inputHash && bounds.SequenceEqual(ideas.Select(c => (c.StartFrame, c.EndFrame))) &&
        selectedStart == ideas[0].StartFrame && selectedEnd == ideas[0].EndFrame,
        "Saving all formats leaves source PCM, candidate boundaries and selected range unchanged", "Batch export only reads the analyzed source and candidate collection.");
    var custom = LoopExportService.Save(music, selectedStart, selectedEnd, .012, Path.Combine(output, "Custom selected range"), "source.wav", 0, LoopFileFormat.Mp3, encoder, 128);
    using (var probe = JsonDocument.Parse(Run(ffprobe, "-v", "error", "-select_streams", "a:0", "-show_streams", "-of", "json", custom.Path)))
        Check(int.Parse(probe.RootElement.GetProperty("streams")[0].GetProperty("bit_rate").GetString()) == 128000 &&
            custom.SourceStartFrame == selectedStart && custom.SourceEndFrame == selectedEnd && Path.GetFileName(custom.Path).Contains("_Custom_"),
            "Selected-range export uses the chosen low-quality bitrate", "The actual MP3 is 128 kbps and its returned source bounds match the selected range.");
    bool overlongRejected = false;
    string overlongDirectory = Path.Combine(output, "Overlong WAV");
    try { LoopExportService.Save(music, 0, 30 * music.SampleRate, 0, overlongDirectory, "source.wav", 1, LoopFileFormat.Wav, encoder); }
    catch (ArgumentOutOfRangeException) { overlongRejected = true; }
    Check(overlongRejected && Directory.GetFiles(overlongDirectory).Length == 0,
        "WAV ringtone exports obey the same short-loop limit", "A thirty-second selection is rejected; full-length audio belongs in the separate source archive.");
    string invalidFormatDirectory = Path.Combine(output, "Invalid format");
    bool invalidFormatRejected = false;
    try { LoopExportService.Save(music, selectedStart, selectedEnd, .012, invalidFormatDirectory, "source.wav", 1, (LoopFileFormat)99, encoder); }
    catch (ArgumentOutOfRangeException) { invalidFormatRejected = true; }
    Check(invalidFormatRejected && !Directory.Exists(invalidFormatDirectory),
        "An unknown format cannot silently write WAV", "Format validation runs before an output directory or audio file is created.");
    bool longRingtoneRejected = false;
    string longRingtoneDirectory = Path.Combine(output, "Overlong full M4R");
    try { FullRecordingExport.Save(recording, longRingtoneDirectory, "source.wav", LoopFileFormat.M4r, encoder, 192); }
    catch (ArgumentException) { longRingtoneRejected = true; }
    Check(longRingtoneRejected && !Directory.Exists(longRingtoneDirectory),
        "Full-recording API cannot bypass the M4R ringtone limit", "A multi-minute source must be saved as M4A or another full-recording format.");
    var wholeShortSamples = new float[23 * music.SampleRate * music.Channels + music.SampleRate * music.Channels / 4];
    Array.Copy(music.Samples, wholeShortSamples, wholeShortSamples.Length);
    var wholeShort = new AudioData(wholeShortSamples, music.SampleRate, music.Channels);
    ulong wholeShortHash = Hash(wholeShort.Samples);
    var shortIdeas = LoopAnalyzer.Analyze(wholeShort).Candidates;
    string wholeM4r = FullRecordingExport.Save(wholeShort, Path.Combine(output, "Whole short M4R"), "precut.wav", LoopFileFormat.M4r, encoder, 192);
    using (var probe = JsonDocument.Parse(Run(ffprobe, "-v", "error", "-show_streams", "-show_format", "-of", "json", wholeM4r)))
    {
        var stream = probe.RootElement.GetProperty("streams")[0];
        double length = double.Parse(probe.RootElement.GetProperty("format").GetProperty("duration").GetString(), CultureInfo.InvariantCulture);
        double firstIdeaDuration = shortIdeas.Count == 0 ? 0 : (double)(shortIdeas[0].EndFrame - shortIdeas[0].StartFrame) / wholeShort.SampleRate;
        Check(Path.GetExtension(wholeM4r) == ".m4r" && stream.GetProperty("codec_name").GetString() == "aac" &&
            stream.GetProperty("profile").GetString() == "LC" && Math.Abs(length - wholeShort.Duration) < .1 &&
            Math.Abs(length - firstIdeaDuration) > 5 && Hash(wholeShort.Samples) == wholeShortHash,
            "Whole-file M4R conversion preserves the complete short source", "A 23.25-second source is converted whole despite its shorter analyzed loop idea; the source PCM is unchanged.");
    }
    string fullM4a = FullRecordingExport.Save(recording, Path.Combine(output, "Full M4A"), "source.wav", LoopFileFormat.M4a, encoder, 192);
    using (var probe = JsonDocument.Parse(Run(ffprobe, "-v", "error", "-show_streams", "-show_format", "-of", "json", fullM4a)))
    {
        var stream = probe.RootElement.GetProperty("streams")[0];
        double length = double.Parse(probe.RootElement.GetProperty("format").GetProperty("duration").GetString(), CultureInfo.InvariantCulture);
        Check(Path.GetExtension(fullM4a) == ".m4a" && stream.GetProperty("codec_name").GetString() == "aac" &&
            stream.GetProperty("profile").GetString() == "LC" && Math.Abs(length - recording.Duration) < .1,
            "Full M4A preserves a multi-minute source", "The full-recording service produces actual AAC-LC M4A of the complete 241-second source, independently probed.");
    }

    var mixedIdeas = new[] { ideas[0], new LoopCandidate { StartFrame = music.FrameCount - 50, EndFrame = music.FrameCount + 50 }, ideas[1] };
    var partial = LoopExportService.SaveAll(music, mixedIdeas, .012, Path.Combine(output, "Partial batch"), "source.wav", LoopFileFormat.Wav, encoder);
    Check(partial.Saved.Count == 2 && partial.Failures.Count == 1 && partial.Saved.Select(s => s.IdeaNumber).SequenceEqual(new[] { 1, 3 }) &&
        File.ReadAllText(partial.SummaryPath).Contains("FAILED Idea 02") && File.ReadAllText(partial.SummaryPath).Contains("Saved: 2 / 3"),
        "A failed idea does not hide successful exports or renumber them", "The invalid second range is reported while ideas 01 and 03 save with a truthful partial summary.");
    string missingEncoderFolder = Path.Combine(output, "Failed MP3 batch");
    var failed = LoopExportService.SaveAll(music, ideas, .012, missingEncoderFolder, "source.wav", LoopFileFormat.Mp3, Path.Combine(output, "missing-encoder.dll"));
    Check(failed.Saved.Count == 0 && failed.Failures.Count == ideas.Count && Directory.GetFiles(missingEncoderFolder, "*.mp3").Length == 0 &&
        Directory.GetFiles(missingEncoderFolder, ".rtmn-*").Length == 0 && File.ReadAllText(failed.SummaryPath).Contains("Saved: 0 / " + ideas.Count),
        "Failed MP3 encoding cannot report successful outputs", "All missing-encoder failures are explicit and no MP3 or temporary encoded file remains.");
    using var cancellation = new CancellationTokenSource();
    var canceled = LoopExportService.SaveAll(music, ideas, .012, Path.Combine(output, "Canceled batch"), "source.wav", LoopFileFormat.Wav, encoder,
        (value, text) => cancellation.Cancel(), cancellation.Token);
    Check(canceled.Canceled && canceled.Saved.Count == 1 && canceled.Requested == ideas.Count && File.ReadAllText(canceled.SummaryPath).Contains("(canceled)"),
        "Cancel preserves the completed idea and reports the incomplete batch", "Cancellation is checked before starting each subsequent output.");
    Check(Directory.GetFiles(output, "*.saving", SearchOption.AllDirectories).Length == 0 && Directory.GetFiles(output, ".rtmn-*", SearchOption.AllDirectories).Length == 0,
        "Workflow leaves no partially saved audio", "All temporary WAV/MP3 output is cleaned after success, partial failure and cancellation.");
}
catch (Exception ex) { Check(false, "Workflow test execution", ex.ToString()); }

bool allPassed = checks.Count >= 25 && checks.All(c => c.Passed);
string report = Path.Combine(outputRoot, "report.json");
File.WriteAllText(report, JsonSerializer.Serialize(new { passed = allPassed, runtime = Environment.Version.ToString(), output, checks }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine("Report: " + report);
return allPassed ? 0 : 1;

static string Clock(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"mm\:ss\.fff");
static ulong Hash(float[] samples)
{
    ulong hash = 1469598103934665603;
    foreach (float sample in samples) { hash ^= unchecked((uint)BitConverter.SingleToInt32Bits(sample)); hash *= 1099511628211; }
    return hash;
}
static AudioData LongRecording()
{
    const int rate = 8000, seconds = 241; float[] pcm = new float[rate * seconds * 2];
    for (int frame = 0; frame < pcm.Length / 2; frame++)
    {
        pcm[frame * 2] = (float)(.2 * Math.Sin(2 * Math.PI * 220 * frame / rate));
        pcm[frame * 2 + 1] = (float)(.2 * Math.Sin(2 * Math.PI * 330 * frame / rate));
    }
    return new AudioData(pcm, rate, 2);
}
static WaveHeader ReadWaveHeader(string path)
{
    using var reader = new BinaryReader(File.OpenRead(path));
    if (reader.ReadUInt32() != 0x46464952) throw new InvalidDataException("Missing RIFF.");
    long containerEnd = reader.ReadUInt32() + 8L;
    if (containerEnd != reader.BaseStream.Length || reader.ReadUInt32() != 0x45564157) throw new InvalidDataException("Invalid WAVE size/type.");
    if (reader.ReadUInt32() != 0x20746d66 || reader.ReadUInt32() != 16 || reader.ReadUInt16() != 1) throw new InvalidDataException("Expected canonical PCM WAV.");
    int channels = reader.ReadUInt16(), rate = reader.ReadInt32(), byteRate = reader.ReadInt32(), block = reader.ReadUInt16(), bits = reader.ReadUInt16();
    if (reader.ReadUInt32() != 0x61746164) throw new InvalidDataException("Missing WAV data.");
    int bytes = reader.ReadInt32();
    if (bytes + 44L != containerEnd || block != channels * bits / 8 || byteRate != rate * block) throw new InvalidDataException("Invalid PCM frame layout.");
    return new WaveHeader { Channels = channels, Rate = rate, Bits = bits, Frames = bytes / block };
}
sealed class WaveHeader { public int Channels, Rate, Bits, Frames; public double Duration => (double)Frames / Rate; }
sealed class CheckResult { public bool Passed { get; set; } public string Name { get; set; } public string Detail { get; set; } }

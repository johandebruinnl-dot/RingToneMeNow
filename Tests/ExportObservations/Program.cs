using System.Security.Cryptography;
using System.Text.Json;
using RingToneMeNow.Core;

if (args.Length != 3) throw new ArgumentException("Usage: ExportObservations report.json excerpt1.wav excerpt2.wav");
var observations = new List<object>();
foreach (string path in args.Skip(1))
{
    byte[] bytes = File.ReadAllBytes(path);
    string hashBefore = Convert.ToHexString(SHA256.HashData(bytes));
    DateTime modifiedBefore = File.GetLastWriteTimeUtc(path);
    var audio = ReadPcmWave(bytes);
    double energy = 0, peak = 0;
    foreach (float sample in audio.Samples) { energy += sample * sample; peak = Math.Max(peak, Math.Abs(sample)); }
    var legacy = LegacyLoopAnalyzer.Analyze(audio);
    var current = LoopAnalyzer.Analyze(audio);
    var result = new
    {
        path, fileBytes = bytes.Length, durationSeconds = audio.Duration, sampleRate = audio.SampleRate,
        channels = audio.Channels, rms = Math.Sqrt(energy / audio.Samples.Length), peak,
        legacy = View(legacy, audio, true), current = View(current, audio, false),
        originalUnchanged = hashBefore == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) && modifiedBefore == File.GetLastWriteTimeUtc(path),
        sha256 = hashBefore
    };
    observations.Add(result);
    Console.WriteLine(JsonSerializer.Serialize(result));
}
string reportPath = Path.GetFullPath(args[0]);
Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
File.WriteAllText(reportPath, JsonSerializer.Serialize(new
{
    observedUtc = DateTime.UtcNow,
    scope = "Silent read-only analysis of two surviving exported excerpts from the successful second source. These are not the missing first rejected capture, and do not validate that missing song. No playback or running-app interaction occurred.",
    observations
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine("Observation report: " + reportPath);

static object View(AnalysisResult result, AudioData audio, bool legacy) => new
{
    candidateCount = result.Candidates.Count, tempoBpm = result.TempoBpm, confidence = result.Confidence,
    classification = legacy ? "not-available-in-legacy" : result.Classification, summary = result.Summary,
    top = result.Candidates.Take(3).Select(c => new
    {
        startSeconds = (double)c.StartFrame / audio.SampleRate, endSeconds = (double)c.EndFrame / audio.SampleRate,
        durationSeconds = c.Duration(audio.SampleRate), beats = c.Beats, confidence = legacy ? (double?)null : c.Confidence,
        tentative = legacy ? (bool?)null : c.IsTentative, method = c.Method, structure = c.StructureScore, seam = c.SeamScore
    }).ToArray()
};

static AudioData ReadPcmWave(byte[] bytes)
{
    using var stream = new MemoryStream(bytes, false);
    using var reader = new BinaryReader(stream);
    if (stream.Length < 44 || reader.ReadUInt32() != 0x46464952) throw new InvalidDataException("Not a RIFF WAV.");
    long end = reader.ReadUInt32() + 8L;
    if (end > stream.Length || reader.ReadUInt32() != 0x45564157) throw new InvalidDataException("Invalid/truncated WAVE.");
    int rate = 0, channels = 0, offset = 0, size = 0;
    while (stream.Position + 8 <= end)
    {
        uint id = reader.ReadUInt32(), count = reader.ReadUInt32(); long next = stream.Position + count;
        if (next > end || count > int.MaxValue) throw new InvalidDataException("WAV chunk exceeds bounds.");
        if (id == 0x20746d66)
        {
            if (count < 16 || reader.ReadUInt16() != 1) throw new InvalidDataException("Observation supports PCM16 WAV only.");
            channels = reader.ReadUInt16(); rate = reader.ReadInt32(); reader.ReadUInt32();
            int alignment = reader.ReadUInt16(), bits = reader.ReadUInt16();
            if (bits != 16 || alignment != channels * 2) throw new InvalidDataException("Observation requires complete PCM16 frames.");
        }
        else if (id == 0x61746164) { offset = (int)stream.Position; size = (int)count; }
        stream.Position = next + (count & 1);
    }
    if (channels == 0 || size == 0 || size % (channels * 2) != 0) throw new InvalidDataException("Missing PCM samples.");
    var samples = new float[size / 2];
    for (int i = 0; i < samples.Length; i++) samples[i] = (short)(bytes[offset + i * 2] | bytes[offset + i * 2 + 1] << 8) / 32768f;
    return new AudioData(samples, rate, channels);
}

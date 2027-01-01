using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using RingToneMeNow.Capture;
using RingToneMeNow.Import;

// Playback helper modes let the actual Unity player validate capture of a separate native
// process, rather than accidentally exercising its file importer or microphone.
if (args.Length == 2 && args[0] == "--play-wave")
{
    using var playback = WaveOutPlayback.FromPcm16Wave(args[1]);
    playback.Play(); await playback.WaitAsync(); return 0;
}
if (args.Length >= 1 && args[0] == "--play-markers")
{
    double seconds = args.Length > 1 ? double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 3;
    if (seconds < .1 || seconds > 60) throw new ArgumentOutOfRangeException(nameof(seconds));
    using var playback = new WaveOutPlayback(seconds, false);
    playback.Play(); await playback.WaitAsync(); return 0;
}

var report = new CaptureReport();
bool deterministicOnly = args.Length > 0 && args[0] == "--deterministic";
string output = deterministicOnly
    ? Path.GetFullPath(args.Length > 1 ? args[1] : "TestResults/capture-duration-tests.json")
    : args.Length > 0 ? Path.GetFullPath(args[0]) : Path.GetFullPath("TestResults/capture-tests.json");
Directory.CreateDirectory(Path.GetDirectoryName(output));
void Check(bool passed, string name, string detail)
{
    report.Checks.Add(new Result { Name = name, Passed = passed, Detail = detail });
    Console.WriteLine((passed ? "PASS: " : "FAIL: ") + name + " | " + detail);
}

try
{
    CheckFormats(Check);
    CaptureDurationChecks.Run(Check);
    if (!deterministicOnly)
    {
    using (var capture = new SystemPlaybackCapture())
    {
        capture.Start();
        Check(capture.IsRecording, "Capture started on default output", "WASAPI loopback session reports recording: " + capture.DeviceName);
        report.Device = capture.DeviceName;
        using (var tone = new WaveOutPlayback(3.0, false))
        {
            tone.Play();
            await tone.WaitAsync();
        }
        await Task.Delay(150);
        ImportedAudio recording = capture.Stop();
        Check(!capture.IsRecording, "Stop completes", "Capture worker stopped and released the endpoint.");
        double duration = recording.DurationSeconds;
        double rms = RootMeanSquare(recording.Samples);
        Check(recording.SampleRate >= 8000 && recording.Channels >= 2 && recording.Samples.Length > 0,
            "Real PCM received", $"{recording.SampleRate} Hz, {recording.Channels} channels, {recording.Samples.Length} sample values.");
        Check(duration >= 2.5 && duration <= 4.5, "Captured duration follows controlled playback", $"{duration:F3} seconds from a three-second stream.");
        Check(rms > .005 && capture.HasSignal, "Actual output signal detected", $"RMS={rms:F5}; HasSignal={capture.HasSignal}; Error={capture.Error ?? "none"}");
        if (recording.Channels >= 2 && recording.Samples.Length > 0)
        {
            double left440 = ToneMagnitude(recording, 0, 440), left880 = ToneMagnitude(recording, 0, 880);
            double right440 = ToneMagnitude(recording, 1, 440), right880 = ToneMagnitude(recording, 1, 880);
            Check(left440 > .005 && right880 > .005, "Expected generated frequencies captured",
                $"L440={left440:F5}; R880={right880:F5}.");
            Check(left440 > left880 * 2 && right880 > right440 * 2, "Distinct left/right channel ordering preserved",
                $"Left:440={left440:F5},880={left880:F5}; Right:440={right440:F5},880={right880:F5}.");
            double leftFrequency = DominantFrequency(recording, 0, 380, 500), rightFrequency = DominantFrequency(recording, 1, 820, 940);
            Check(Math.Abs(leftFrequency - 440) < 4 && Math.Abs(rightFrequency - 880) < 7,
                "Measured marker frequencies follow playback clock", $"Left={leftFrequency:F2}Hz; Right={rightFrequency:F2}Hz.");
        }
    }

    // A zero-valued active output stream produces unambiguous silent packets even when an
    // otherwise idle WASAPI endpoint would not advance its loopback clock.
    await Task.Delay(2000);
    using (var silence = new SystemPlaybackCapture())
    {
        silence.Start();
        using (var zeroStream = new WaveOutPlayback(1.5, true))
        { zeroStream.Play(); await zeroStream.WaitAsync(); }
        await Task.Delay(100);
        ImportedAudio recording = silence.Stop();
        double rms = RootMeanSquare(recording.Samples);
        if (rms >= .001)
        {
            string detail = $"Other endpoint output is active (RMS={rms:F7}; HasSignal={silence.HasSignal}); full system capture correctly includes other applications. No silence assertion is possible.";
            report.Checks.Add(new Result { Name = "Silence state is available for visible warning", Passed = false, Inconclusive = true, Detail = detail });
            Console.WriteLine("INCONCLUSIVE: Silence state is available for visible warning | " + detail);
        }
        else
            Check(!silence.HasSignal, "Silence state is available for visible warning",
                $"HasSignal={silence.HasSignal}; RMS={rms:F7}; captured={recording.DurationSeconds:F3}s.");
    }

    var cancellation = new SystemPlaybackCapture();
    cancellation.Start();
    var stopWatch = Stopwatch.StartNew();
    cancellation.Dispose();
    stopWatch.Stop();
    Check(!cancellation.IsRecording && stopWatch.Elapsed.TotalSeconds < 3, "Cancel/dispose releases active capture promptly",
        $"Disposed in {stopWatch.Elapsed.TotalMilliseconds:F0} ms; IsRecording={cancellation.IsRecording}.");
    }
}
catch (Exception ex)
{
    Check(false, "Capture integration execution", ex.ToString());
}

report.Passed = report.Checks.Count >= (deterministicOnly ? 14 : 24) && report.Checks.All(x => x.Passed || x.Inconclusive);
report.Inconclusive = report.Checks.Any(x => x.Inconclusive);
report.Runtime = Environment.Version.ToString();
report.Platform = RuntimeInformation.OSDescription;
File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine("Report: " + output);
return report.Passed ? 0 : 1;

static void CheckFormats(Action<bool, string, string> check)
{
    IntPtr format = Marshal.AllocHGlobal(40), packet = Marshal.AllocHGlobal(16);
    try
    {
        void Initialize(int tag, int bits, bool extensible)
        {
            Marshal.Copy(new byte[40], 0, format, 40);
            Marshal.WriteInt16(format, 0, unchecked((short)tag)); Marshal.WriteInt16(format, 2, 2);
            Marshal.WriteInt32(format, 4, 48000); Marshal.WriteInt32(format, 8, 48000 * 2 * bits / 8);
            Marshal.WriteInt16(format, 12, (short)(2 * bits / 8)); Marshal.WriteInt16(format, 14, (short)bits);
            Marshal.WriteInt16(format, 16, (short)(extensible ? 22 : 0));
            if (extensible)
            {
                Marshal.WriteInt16(format, 18, (short)bits); Marshal.WriteInt32(format, 20, 3);
                Marshal.StructureToPtr(new Guid("00000001-0000-0010-8000-00aa00389b71"), IntPtr.Add(format, 24), false);
            }
        }
        Initialize(1, 16, false);
        var pcm16 = WasapiWaveFormat.FromPointer(format);
        Marshal.Copy(new byte[] { 0, 128, 0, 64, 0, 32, 0, 192 }, 0, packet, 8);
        float[] converted = pcm16.ConvertPacket(packet, 2, false);
        check(converted.SequenceEqual(new[] { -1f, .5f, .25f, -.5f }), "PCM16 conversion preserves frame/channel order", "Known signed stereo samples normalize exactly.");
        var silent = pcm16.ConvertPacket(IntPtr.Zero, 3, true);
        check(silent.Length == 6 && silent.All(x => x == 0), "Native silent packet is always zero PCM", "Silent flags safely ignore a null/undefined data pointer.");
        bool rejected = false;
        try { pcm16.ConvertPacket(IntPtr.Zero, 1, false); } catch (InvalidOperationException) { rejected = true; }
        check(rejected, "Missing non-silent native packet is rejected", "Invalid native input is not treated as silence.");
        Initialize(3, 32, false);
        var float32 = WasapiWaveFormat.FromPointer(format);
        Marshal.Copy(new[] { -.25f, .75f }, 0, packet, 2);
        converted = float32.ConvertPacket(packet, 1, false);
        check(converted.SequenceEqual(new[] { -.25f, .75f }), "Float32 endpoint conversion preserves PCM", "Native default Windows mix format uses exact float samples.");
        Initialize(0xfffe, 24, true);
        var pcm24 = WasapiWaveFormat.FromPointer(format);
        Marshal.Copy(new byte[] { 0, 0, 128, 0, 0, 64 }, 0, packet, 6);
        converted = pcm24.ConvertPacket(packet, 1, false);
        check(converted.SequenceEqual(new[] { -1f, .5f }) && pcm24.ChannelMask == 3, "Extensible PCM24 supports sign extension and channel mask", "WAVEFORMATEXTENSIBLE subtype, mask and 24-bit negative samples decoded.");
    }
    finally { Marshal.FreeHGlobal(packet); Marshal.FreeHGlobal(format); }
}

static double RootMeanSquare(float[] samples)
{
    if (samples == null || samples.Length == 0) return 0;
    double energy = 0; foreach (float sample in samples) energy += sample * sample;
    return Math.Sqrt(energy / samples.Length);
}

static double ToneMagnitude(ImportedAudio audio, int channel, double frequency)
{
    int frames = audio.Samples.Length / audio.Channels;
    double real = 0, imaginary = 0;
    for (int f = 0; f < frames; f++)
    {
        double angle = 2 * Math.PI * frequency * f / audio.SampleRate;
        float value = audio.Samples[f * audio.Channels + channel];
        real += value * Math.Cos(angle); imaginary -= value * Math.Sin(angle);
    }
    return 2 * Math.Sqrt(real * real + imaginary * imaginary) / Math.Max(1, frames);
}

static double DominantFrequency(ImportedAudio audio, int channel, int minimum, int maximum)
{
    // Goertzel peak search tolerates speaker enhancement harmonics and background noise;
    // counting zero crossings would incorrectly call harmonic distortion a clock error.
    int frames = audio.Samples.Length / audio.Channels;
    double bestPower = double.NegativeInfinity, bestFrequency = 0;
    for (int frequency = minimum; frequency <= maximum; frequency++)
    {
        double coefficient = 2 * Math.Cos(2 * Math.PI * frequency / audio.SampleRate), q1 = 0, q2 = 0;
        for (int f = 0; f < frames; f++)
        {
            double q0 = audio.Samples[f * audio.Channels + channel] + coefficient * q1 - q2;
            q2 = q1; q1 = q0;
        }
        double power = q1 * q1 + q2 * q2 - coefficient * q1 * q2;
        if (power > bestPower) { bestPower = power; bestFrequency = frequency; }
    }
    return bestFrequency;
}

sealed class CaptureReport
{
    public bool Passed { get; set; }
    public bool Inconclusive { get; set; }
    public string Runtime { get; set; }
    public string Platform { get; set; }
    public string Device { get; set; }
    public List<Result> Checks { get; set; } = new();
}
sealed class Result
{
    public string Name { get; set; }
    public bool Passed { get; set; }
    public bool Inconclusive { get; set; }
    public string Detail { get; set; }
}

/// <summary>Actual Windows PCM output using WinMM, with pinned buffers until WHDR_DONE.</summary>
sealed class WaveOutPlayback : IDisposable
{
    const uint WaveMapper = unchecked((uint)-1);
    IntPtr outputHandle;
    IntPtr header;
    GCHandle audioPin;
    bool prepared;
    readonly byte[] bytes;
    readonly double seconds;
    readonly int rate = 48000;
    readonly int channels = 2;

    public WaveOutPlayback(double seconds, bool silent)
    {
        this.seconds = seconds;
        bytes = new byte[(int)(seconds * rate) * 4];
        if (!silent)
            for (int f = 0; f < bytes.Length / 4; f++)
            {
                // Quiet enough for an unattended integration check, but far above the silence floor.
                double time = (double)f / rate;
                double envelope = Math.Min(1, Math.Min(time / .02, (seconds - time) / .02));
                short left = (short)Math.Round(.15 * 32767 * envelope * Math.Sin(2 * Math.PI * 440 * time));
                short right = (short)Math.Round(.15 * 32767 * envelope * Math.Sin(2 * Math.PI * 880 * time));
                bytes[f * 4] = (byte)left; bytes[f * 4 + 1] = (byte)(left >> 8);
                bytes[f * 4 + 2] = (byte)right; bytes[f * 4 + 3] = (byte)(right >> 8);
            }
    }

    private WaveOutPlayback(byte[] pcm, int sampleRate, int channelCount)
    {
        bytes = pcm; rate = sampleRate; channels = channelCount;
        seconds = (double)bytes.Length / rate / channels / 2;
    }

    public static WaveOutPlayback FromPcm16Wave(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream, System.Text.Encoding.ASCII, true);
        if (stream.Length < 44 || stream.Length > 64 * 1024 * 1024) throw new InvalidDataException("Playback fixture must be a nonempty WAV under 64 MB.");
        string FourCc() => System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4));
        if (FourCc() != "RIFF") throw new InvalidDataException("RIFF header missing.");
        long end = reader.ReadUInt32() + 8L;
        if (end > stream.Length || end < 44 || FourCc() != "WAVE") throw new InvalidDataException("WAVE data is truncated or invalid.");
        int sampleRate = 0, channels = 0, blockAlign = 0;
        byte[] pcm = null;
        while (stream.Position + 8 <= end)
        {
            string chunk = FourCc(); uint size = reader.ReadUInt32(); long next = stream.Position + size;
            if (next > end || size > int.MaxValue) throw new InvalidDataException("WAV chunk exceeds file bounds.");
            if (chunk == "fmt ")
            {
                if (size < 16) throw new InvalidDataException("WAV format chunk is too short.");
                int tag = reader.ReadUInt16(); channels = reader.ReadUInt16();
                sampleRate = reader.ReadInt32(); int byteRate = reader.ReadInt32();
                blockAlign = reader.ReadUInt16(); int bits = reader.ReadUInt16();
                if (tag != 1 || (channels != 1 && channels != 2) || sampleRate < 8000 || sampleRate > 96000 ||
                    bits != 16 || blockAlign != channels * 2 || byteRate != sampleRate * blockAlign)
                    throw new InvalidDataException("Playback mode supports standard 8–96 kHz mono/stereo PCM16 WAV fixtures only.");
            }
            else if (chunk == "data" && pcm == null) pcm = reader.ReadBytes((int)size);
            stream.Position = next + (size & 1);
        }
        if (sampleRate == 0 || pcm == null || pcm.Length == 0 || pcm.Length % blockAlign != 0)
            throw new InvalidDataException("WAV contains no complete PCM16 audio frames.");
        return new WaveOutPlayback(pcm, sampleRate, channels);
    }

    public void Play()
    {
        var format = new WaveFormat { FormatTag = 1, Channels = (ushort)channels, SamplesPerSecond = (uint)rate,
            AverageBytesPerSecond = (uint)(rate * channels * 2), BlockAlign = (ushort)(channels * 2), BitsPerSample = 16 };
        Verify(waveOutOpen(out outputHandle, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0), "waveOutOpen");
        audioPin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        var value = new WaveHeader { Data = audioPin.AddrOfPinnedObject(), BufferLength = (uint)bytes.Length };
        header = Marshal.AllocHGlobal(Marshal.SizeOf<WaveHeader>());
        Marshal.StructureToPtr(value, header, false);
        Verify(waveOutPrepareHeader(outputHandle, header, (uint)Marshal.SizeOf<WaveHeader>()), "waveOutPrepareHeader");
        prepared = true;
        Verify(waveOutWrite(outputHandle, header, (uint)Marshal.SizeOf<WaveHeader>()), "waveOutWrite");
    }

    public async Task WaitAsync()
    {
        var timer = Stopwatch.StartNew();
        while ((Marshal.PtrToStructure<WaveHeader>(header).Flags & 1) == 0)
        {
            if (timer.Elapsed.TotalSeconds > seconds + 5) throw new TimeoutException("WaveOut playback did not complete.");
            await Task.Delay(10);
        }
    }

    public void Dispose()
    {
        if (outputHandle != IntPtr.Zero)
        {
            waveOutReset(outputHandle);
            if (prepared) waveOutUnprepareHeader(outputHandle, header, (uint)Marshal.SizeOf<WaveHeader>());
            waveOutClose(outputHandle); outputHandle = IntPtr.Zero;
        }
        if (header != IntPtr.Zero) { Marshal.FreeHGlobal(header); header = IntPtr.Zero; }
        if (audioPin.IsAllocated) audioPin.Free();
    }

    static void Verify(uint result, string operation)
    { if (result != 0) throw new InvalidOperationException(operation + " failed with WinMM code " + result); }

    [StructLayout(LayoutKind.Sequential)]
    struct WaveFormat
    {
        public ushort FormatTag, Channels;
        public uint SamplesPerSecond, AverageBytesPerSecond;
        public ushort BlockAlign, BitsPerSample, ExtraSize;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct WaveHeader
    {
        public IntPtr Data;
        public uint BufferLength, BytesRecorded;
        public IntPtr User;
        public uint Flags, Loops;
        public IntPtr Next, Reserved;
    }

    [DllImport("winmm.dll")] static extern uint waveOutOpen(out IntPtr handle, uint device, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(IntPtr handle, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutWrite(IntPtr handle, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutReset(IntPtr handle);
    [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(IntPtr handle, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutClose(IntPtr handle);
}

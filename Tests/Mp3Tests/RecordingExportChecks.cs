using System.Globalization;
using System.Text.Json;
using RingToneMeNow.Core;
using RingToneMeNow.Export;

internal static class RecordingExportChecks
{
    internal static void Run(Action<bool, string, string> check, Func<string, string[], string> run,
        string output, string encoder, string ffmpeg, string ffprobe)
    {
        foreach (var test in new[] { (name: "full-recording-75s-stereo-best", seconds: 75, rate: 48000, channels: 2, quality: 320),
            (name: "full-recording-241s-mono-low", seconds: 241, rate: 8000, channels: 1, quality: 128) })
        {
            var audio = Tone(test.seconds, test.rate, test.channels);
            string path = Path.Combine(output, test.name + ".mp3");
            if (File.Exists(path)) File.Delete(path);
            var result = Mp3Encoder.ExportRecording(audio, path, encoder, test.quality);
            check(result.Path == path && File.Exists(path) && result.FileBytes > 1000 && result.DurationSeconds == test.seconds,
                test.name + " complete source export", $"The recording API returns the actual saved file and retains all {test.seconds} seconds, beyond the ringtone-only limit.");
            using var probe = JsonDocument.Parse(run(ffprobe, new[] { "-v", "error", "-select_streams", "a:0", "-show_streams", "-show_format", "-of", "json", path }));
            var stream = probe.RootElement.GetProperty("streams")[0];
            int rate = int.Parse(stream.GetProperty("sample_rate").GetString());
            int channels = stream.GetProperty("channels").GetInt32();
            check(stream.GetProperty("codec_name").GetString() == "mp3" && channels == test.channels && rate == 48000 &&
                int.Parse(stream.GetProperty("bit_rate").GetString()) == test.quality * 1000,
                test.name + " actual codec/quality/channels", $"ffprobe verifies {test.quality} kbps MP3 at {rate} Hz with {channels} channels.");
            string raw = Path.Combine(output, test.name + ".decoded.f32");
            run(ffmpeg, new[] { "-v", "error", "-nostdin", "-y", "-i", path, "-map", "0:a:0", "-acodec", "pcm_f32le", "-f", "f32le", raw });
            long values = new FileInfo(raw).Length / 4;
            double decodedDuration = (double)values / channels / rate;
            double energy = 0; bool finite = true;
            // Read independent decoder PCM in bounded blocks rather than allocate another full recording.
            using (var input = new BinaryReader(File.OpenRead(raw)))
                for (long index = 0; index < values; index++)
                {
                    float sample = input.ReadSingle(); finite &= float.IsFinite(sample); energy += (double)sample * sample;
                }
            double rms = Math.Sqrt(energy / values);
            check(Math.Abs(decodedDuration - test.seconds) <= 1.0 / rate && finite && rms > .05 && rms < .2,
                test.name + " independently decoded full duration and signal", $"FFmpeg decodes {decodedDuration:F6}s with finite PCM and RMS={rms:F5}; no endpoint playback occurs.");
        }

        string maximumPath = Path.Combine(output, "full-recording-600s-boundary.mp3");
        if (File.Exists(maximumPath)) File.Delete(maximumPath);
        var maximum = Mp3Encoder.ExportRecording(Tone(600, 8000, 1), maximumPath, encoder);
        using (var probe = JsonDocument.Parse(run(ffprobe, new[] { "-v", "error", "-show_format", "-of", "json", maximumPath })))
        {
            double duration = double.Parse(probe.RootElement.GetProperty("format").GetProperty("duration").GetString(), CultureInfo.InvariantCulture);
            check(maximum.DurationSeconds == 600 && Math.Abs(duration - 600) < .0001 && maximum.FileBytes > 1000,
                "Ten-minute recording boundary is supported", "The complete 600-second source encodes and ffprobe reads a 600-second MP3 duration.");
        }
        string tooLongPath = Path.Combine(output, "full-recording-too-long.mp3");
        bool rejected = false;
        try { Mp3Encoder.ExportRecording(new AudioData(new float[600 * 8000 + 1], 8000, 1), tooLongPath, encoder); }
        catch (ArgumentException ex) { rejected = ex.Message.Contains("ten minutes"); }
        check(rejected && !File.Exists(tooLongPath), "Recording export rejects more than ten minutes", "One frame beyond the maximum fails without producing an output file.");
    }

    private static AudioData Tone(int seconds, int rate, int channels)
    {
        var samples = new float[checked(seconds * rate * channels)];
        for (int frame = 0; frame < samples.Length / channels; frame++)
        {
            samples[frame * channels] = (float)(.15 * Math.Sin(2 * Math.PI * 240 * frame / rate));
            if (channels == 2) samples[frame * 2 + 1] = (float)(.15 * Math.Sin(2 * Math.PI * 360 * frame / rate));
        }
        return new AudioData(samples, rate, channels);
    }
}

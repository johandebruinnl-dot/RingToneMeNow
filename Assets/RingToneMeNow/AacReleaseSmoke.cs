using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using RingToneMeNow.Core;
using RingToneMeNow.Export;
using RingToneMeNow.Import;
using UnityEngine;

namespace RingToneMeNow
{
    // This explicit CLI phase encodes generated fixtures without playback, capture or normal app state.
    // Validate-Aac-Smoke.py independently checks these exact files; native completion alone is not codec qualification.
    public static class AacReleaseSmoke
    {
        [Serializable] public sealed class Output
        {
            public string name, path;
            public int sampleRate, channels, bitRateKbps;
            public long bytes;
            public double intendedSeconds, leftMarkerHz = 440, rightMarkerHz = 880;
        }
        [Serializable] public sealed class Report
        {
            public bool passed, independentValidationRequired = true;
            public string unity, error;
            public List<UpdateSmoke.Check> checks = new List<UpdateSmoke.Check>();
            public List<Output> outputs = new List<Output>();
        }

        public static IEnumerator Run(LocalAudioImporter importer, string directory)
        {
            directory = Path.GetFullPath(directory);
            Directory.CreateDirectory(directory);
            string run = Path.Combine(directory, "run-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(run);
            var report = new Report { unity = Application.unityVersion };
            var stack = new Stack<IEnumerator>(); stack.Push(Steps(importer, run, report));
            try
            {
                while (stack.Count > 0)
                {
                    bool more = false; object current = null; Exception failure = null;
                    try { more = stack.Peek().MoveNext(); if (more) current = stack.Peek().Current; }
                    catch (Exception ex) { failure = ex; }
                    if (failure != null) { report.error = failure.ToString(); break; }
                    if (!more) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                    if (current is IEnumerator child) stack.Push(child);
                    else yield return current;
                }
            }
            finally { while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose(); }
            report.passed = report.error == null && report.outputs.Count == 9 && report.checks.TrueForAll(check => check.passed);
            File.WriteAllText(Path.Combine(directory, "aac-release-smoke.json"), JsonUtility.ToJson(report, true));
            Debug.Log("RINGTONE_AAC_RELEASE_SMOKE " + JsonUtility.ToJson(report));
            Application.Quit(report.passed ? 0 : 1);
        }

        static void Check(Report report, bool value, string name, string detail)
        {
            report.checks.Add(new UpdateSmoke.Check { name = name, passed = value, detail = detail });
            if (!value) throw new InvalidOperationException(name + ": " + detail);
        }

        static AudioData Fixture(int rate, int channels, int seconds)
        {
            var samples = new float[rate * channels * seconds];
            for (int frame = 0; frame < rate * seconds; frame++)
                for (int channel = 0; channel < channels; channel++)
                    samples[frame * channels + channel] = (float)(.2 * Math.Sin(2 * Math.PI * (channel == 0 ? 440 : 880) * frame / rate));
            return new AudioData(samples, rate, channels);
        }

        static IEnumerator Encode(AudioData audio, string name, string path, bool full, Report report)
        {
            var task = Task.Run(() => full ? AacEncoder.ExportRecording(audio, path, 192) : AacEncoder.Export(audio, path, 192));
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) throw task.Exception.GetBaseException();
            var encoded = task.Result;
            Check(report, File.Exists(path) && new FileInfo(path).Length > 128, name + " native encoding completed", path);
            report.outputs.Add(new Output { name = name, path = path, sampleRate = encoded.SampleRate,
                channels = encoded.Channels, bitRateKbps = encoded.BitRateKbps, intendedSeconds = encoded.DurationSeconds,
                bytes = encoded.FileBytes });
        }

        static IEnumerator Steps(LocalAudioImporter importer, string run, Report report)
        {
            var mono = Fixture(44100, 1, 8);
            var stereo = Fixture(48000, 2, 12);
            foreach (string extension in new[] { ".m4a", ".m4r" })
            {
                yield return Encode(mono, "Mono 44.1 kHz " + extension, Path.Combine(run, "Mono 8 seconds" + extension), false, report);
                yield return Encode(stereo, "Stereo 48 kHz " + extension, Path.Combine(run, "Stereo 12 seconds" + extension), false, report);
            }
            yield return Encode(Fixture(48000, 2, 75), "Full 75-second M4A", Path.Combine(run, "Full 75 seconds.m4a"), true, report);

            string wave = Path.Combine(run, "Generated source.wav");
            WaveWriter.Write(wave, mono);
            ImportedAudio decoded = null; string failure = null;
            yield return importer.Import(wave, result => decoded = result, problem => failure = problem);
            Check(report, decoded != null && failure == null, "Actual WAV source imported", failure ?? "Generated 8-second WAV decoded without playback.");
            var fromWave = new AudioData(decoded.Samples, decoded.SampleRate, decoded.Channels);
            foreach (string extension in new[] { ".m4a", ".m4r" })
                yield return Encode(fromWave, "WAV input to " + extension, Path.Combine(run, "WAV converted" + extension), false, report);

            string mp3 = Path.Combine(run, "Generated source.mp3");
            Mp3Encoder.Export(stereo, mp3, Path.Combine(Application.streamingAssetsPath, "Encoder", "libmp3lame.dll"), 192);
            decoded = null; failure = null;
            yield return importer.Import(mp3, result => decoded = result, problem => failure = problem);
            Check(report, decoded != null && failure == null && decoded.DurationSeconds > 8,
                "Actual MP3 source imported", failure ?? "Generated MP3 decoded without playback; the selected seven-second range avoids decoder-length assumptions.");
            var fromMp3 = new AudioData(decoded.Samples, decoded.SampleRate, decoded.Channels);
            var selected = LoopRenderer.Render(fromMp3, decoded.SampleRate / 2, decoded.SampleRate * 15 / 2, 0);
            foreach (string extension in new[] { ".m4a", ".m4r" })
                yield return Encode(selected, "MP3 input selected range to " + extension, Path.Combine(run, "MP3 converted" + extension), false, report);

            string existing = report.outputs[0].path; byte[] before = File.ReadAllBytes(existing); bool refused = false;
            try { AacEncoder.Export(mono, existing, 192); } catch (IOException) { refused = true; }
            byte[] after = File.ReadAllBytes(existing);
            using (var hash = SHA256.Create())
                Check(report, refused && Convert.ToBase64String(hash.ComputeHash(before)) == Convert.ToBase64String(hash.ComputeHash(after)),
                    "Existing AAC output is preserved", "An existing output is rejected without changing its bytes.");
            string longRingtone = Path.Combine(run, "Overlong ringtone.m4r"); refused = false;
            try { AacEncoder.ExportRecording(stereo = Fixture(48000, 2, 30), longRingtone, 192); } catch (ArgumentException) { refused = true; }
            Check(report, refused && !File.Exists(longRingtone), "M4R retains the ringtone length limit", "The full-recording API cannot create a 30-second M4R.");
        }
    }
}

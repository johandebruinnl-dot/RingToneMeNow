using System;
using System.Collections;
using System.IO;
using RingToneMeNow.Core;
using RingToneMeNow.Import;
using RingToneMeNow.Storage;
using UnityEngine;

namespace RingToneMeNow
{
    public static class RecordingReleaseSmoke
    {
        [Serializable] public class Report { public bool passed; public string path, error; public int channels, sampleRate; public double sourceDuration, decodedDuration, rms; }
        public static IEnumerator Run(LocalAudioImporter importer, string directory)
        {
            Directory.CreateDirectory(directory);
            const int rate = 16000, seconds = 75;
            var samples = new float[rate * seconds * 2];
            for (int f = 0; f < rate * seconds; f++)
            { samples[f * 2] = (float)(.2 * Math.Sin(2 * Math.PI * 440 * f / rate)); samples[f * 2 + 1] = (float)(.2 * Math.Sin(2 * Math.PI * 880 * f / rate)); }
            var data = new AudioData(samples, rate, 2);
            var report = new Report { sourceDuration = data.Duration };
            try { report.path = FullRecordingExport.Save(data, directory, "Full 75-second capture", LoopFileFormat.Mp3, Path.Combine(Application.streamingAssetsPath, "Encoder", "libmp3lame.dll"), 192); }
            catch (Exception ex) { report.error = ex.ToString(); }
            ImportedAudio decoded = null;
            if (report.error == null) yield return importer.Import(report.path, a => decoded = a, e => report.error = e);
            if (decoded != null)
            {
                report.channels = decoded.Channels; report.sampleRate = decoded.SampleRate; report.decodedDuration = decoded.DurationSeconds;
                double energy = 0; foreach (float sample in decoded.Samples) energy += sample * sample;
                report.rms = Math.Sqrt(energy / decoded.Samples.Length);
            }
            report.passed = report.error == null && report.decodedDuration > 74.5 && report.decodedDuration < 75.5 && report.channels == 2 && report.rms > .05;
            File.WriteAllText(Path.Combine(directory, "full-recording-smoke.json"), JsonUtility.ToJson(report, true));
            Debug.Log("RINGTONE_FULL_RECORDING_SMOKE " + JsonUtility.ToJson(report));
            Application.Quit(report.passed ? 0 : 1);
        }

        public static IEnumerator ConvertSavedSource(LocalAudioImporter importer, string source, string directory, int rate, string reportFile)
        {
            var report = new Report(); ImportedAudio decoded = null;
            yield return importer.Import(source, a => decoded = a, e => report.error = e);
            if (decoded != null)
            {
                report.sourceDuration = decoded.DurationSeconds;
                try { report.path = FullRecordingExport.Save(new AudioData(decoded.Samples, decoded.SampleRate, decoded.Channels), directory,
                    Path.GetFileNameWithoutExtension(source), LoopFileFormat.Mp3, Path.Combine(Application.streamingAssetsPath, "Encoder", "libmp3lame.dll"), rate); report.passed = true; }
                catch (Exception ex) { report.error = ex.ToString(); }
            }
            File.WriteAllText(reportFile, JsonUtility.ToJson(report, true));
            Application.Quit(report.passed ? 0 : 1);
        }
    }
}

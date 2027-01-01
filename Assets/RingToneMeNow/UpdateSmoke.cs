using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using RingToneMeNow.Core;
using RingToneMeNow.Capture;
using RingToneMeNow.Import;
using RingToneMeNow.Storage;
using UnityEngine;

namespace RingToneMeNow
{
    // Silent integration checks in the separate preview player. Never opens an audio endpoint.
    public static class UpdateSmoke
    {
        /// <summary>Check before normal app preferences/history are initialized. CLI integration
        /// tests own their explicit output paths and must not read/write the user's UI state.</summary>
        public static bool IsCommandLineTest(string[] arguments)
        {
            if (arguments == null) return false;
            foreach (string argument in arguments)
                if (argument == "--rtmn-update-smoke" || argument == "--rtmn-folder-picker-test" ||
                    argument == "--rtmn-smoke" || argument == "--rtmn-capture-smoke" ||
                    argument == "--rtmn-import-preservation-test") return true;
            return false;
        }

        [Serializable] public class Check { public string name, detail; public bool passed; }
        [Serializable] public class Report { public string unity, error; public bool passed; public List<Check> checks = new List<Check>(); }
        static void Add(Report report, string name, bool passed, string detail)
        { report.checks.Add(new Check { name = name, passed = passed, detail = detail }); if (!passed) throw new Exception(name + ": " + detail); }

        public static IEnumerator Run(LocalAudioImporter importer, string directory, bool openFolder)
        {
            var report = new Report { unity = Application.unityVersion };
            var steps = Steps(importer, directory, openFolder, report);
            try
            {
                while (true)
                {
                    Exception failure = null; bool more = false; object current = null;
                    try { more = steps.MoveNext(); if (more) current = steps.Current; } catch (Exception ex) { failure = ex; }
                    if (failure != null) { report.error = failure.ToString(); break; }
                    if (!more) break;
                    yield return current;
                }
            }
            finally { (steps as IDisposable)?.Dispose(); }
            report.passed = report.error == null && report.checks.Count >= 12;
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "update-smoke.json"), JsonUtility.ToJson(report, true));
            Debug.Log("RINGTONE_UPDATE_SMOKE " + JsonUtility.ToJson(report));
            Application.Quit(report.passed ? 0 : 1);
        }

        static IEnumerator Steps(LocalAudioImporter importer, string directory, bool openFolder, Report report)
        {
            directory = Path.GetFullPath(directory); Directory.CreateDirectory(directory);
            var preference = new ExportFolderPreference(Path.Combine(directory, "destination-setting.txt"), Path.Combine(directory, "Default"));
            string chosen = Path.Combine(directory, "Chosen export ünicode space"); preference.Set(chosen);
            var fresh = new ExportFolderPreference(Path.Combine(directory, "destination-setting.txt"), "C:\\unused");
            Add(report, "Folder preference persists", fresh.DirectoryPath == chosen, chosen);
            using (var recorder = new SystemPlaybackCapture()) Add(report, "Five-minute default", recorder.LimitSeconds == 300, recorder.LimitSeconds + " seconds; no endpoint opened");
            using (var recorder = new SystemPlaybackCapture(600)) Add(report, "Ten-minute option", recorder.LimitSeconds == 600, recorder.LimitSeconds + " seconds; no endpoint opened");
            var audio = DemoAudio.Create(48000); var analysis = LoopAnalyzer.Analyze(audio);
            Add(report, "Musical ideas", analysis.Candidates.Count >= 3, analysis.Summary);
            string backup = RecordingStore.Save(Path.Combine(directory, "Recordings"), "Full source", audio);
            var history = new SessionHistory(Path.Combine(directory, "Sessions"));
            var first = analysis.Candidates[0];
            var entry = history.Save(audio, "Retained recording", analysis, first.StartFrame, first.EndFrame, 0, true, backup, "Test PCM source");
            history.Save(new AudioData(new float[48000 * 5], 48000, 1), "Other source", new AnalysisResult(), 0, 48000 * 4, -1, false);
            var restored = new SessionHistory(Path.Combine(directory, "Sessions")).Load(entry);
            Add(report, "Source switch and reopen", restored.Audio.FrameCount == audio.FrameCount && restored.Analysis.Candidates.Count == analysis.Candidates.Count &&
                restored.StartFrame == first.StartFrame && restored.Crossfade, "Full " + audio.Duration + " s source, all ideas, selected boundaries and crossfade restored");
            var render = LoopRenderer.Render(audio, first.StartFrame, first.EndFrame, .012);
            string encoder = Path.Combine(Application.streamingAssetsPath, "Encoder", "libmp3lame.dll");
            foreach (int rate in new[] { 128, 192, 320 })
            {
                string mp3 = Path.Combine(chosen, "Actual Unity MP3 " + rate + ".mp3");
                if (File.Exists(mp3)) mp3 = Path.Combine(chosen, "Actual Unity MP3 " + rate + " " + Guid.NewGuid().ToString("N") + ".mp3");
                var encoded = RingToneMeNow.Export.Mp3Encoder.Export(render, mp3, encoder, rate);
                var info = SourceAudioInfoReader.Read(mp3);
                Add(report, "Native MP3 " + rate, encoded.FileBytes > 512 && Math.Abs(info.BitRateKbps - rate) < 1, "Actual LAME file; " + info.Details);
                ImportedAudio decoded = null; string problem = null;
                yield return importer.Import(mp3, a => decoded = a, e => problem = e);
                Add(report, "Unity MP3 decode " + rate, decoded != null && decoded.Channels == 2 &&
                    Math.Abs(decoded.DurationSeconds - render.Duration) < .35 && Rms(decoded.Samples) > .001,
                    decoded == null ? problem : decoded.DurationSeconds.ToString("F3") + " s, " + decoded.Channels + " channels, non-silent; metadata intended " + render.Duration.ToString("F3") + " s");
            }
            foreach (var format in new[] { LoopFileFormat.Wav, LoopFileFormat.Mp3 })
            {
                var batch = LoopExportService.SaveAll(audio, analysis.Candidates, .012, chosen, "Batch music", format, encoder, null, default, 320);
                Add(report, "Batch " + format, batch.Saved.Count == analysis.Candidates.Count && batch.Failures.Count == 0 && File.Exists(batch.SummaryPath),
                    batch.Saved.Count + " distinct files plus timestamp summary in " + chosen);
                var paths = new HashSet<string>();
                foreach (var saved in batch.Saved)
                {
                    if (!paths.Add(saved.Path)) throw new Exception("Duplicate batch path");
                    ImportedAudio decoded = null; string problem = null;
                    yield return importer.Import(saved.Path, a => decoded = a, e => problem = e);
                    Add(report, format + " idea " + saved.IdeaNumber, decoded != null && Rms(decoded.Samples) > .001 &&
                        Math.Abs(decoded.DurationSeconds - saved.DurationSeconds) < (format == LoopFileFormat.Wav ? .0001 : .35),
                        decoded == null ? problem : saved.Path + " | " + decoded.DurationSeconds.ToString("F3") + " s");
                }
            }
            if (openFolder) { WindowsFolders.Open(chosen); Add(report, "Open actual chosen folder", true, chosen); }
        }

        static double Rms(float[] values) { double sum = 0; foreach (float value in values) sum += value * value; return Math.Sqrt(sum / Math.Max(1, values.Length)); }

        public static void ChooseFolderTest(string initial, string reportPath)
        {
            bool chosen = NativeFolderPicker.TryChoose(initial, out string selected, out string error);
            try
            {
                if (chosen) { var prefs = new ExportFolderPreference(reportPath + ".setting", initial); prefs.Set(selected); WindowsFolders.Open(prefs.DirectoryPath); }
            }
            catch (Exception ex) { error = ex.Message; chosen = false; }
            File.WriteAllText(reportPath, JsonUtility.ToJson(new Check { name = "Native Browse + writable setting + Explorer", passed = chosen, detail = selected + " | " + error }, true));
            Application.Quit(chosen ? 0 : 1);
        }
    }
}

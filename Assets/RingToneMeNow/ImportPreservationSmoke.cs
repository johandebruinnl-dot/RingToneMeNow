using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using RingToneMeNow.Core;
using RingToneMeNow.Storage;
using UnityEngine;

namespace RingToneMeNow
{
    // Exercises the real app coroutines in explicitly isolated state, without playback or capture.
    public static class ImportPreservationSmoke
    {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
        static object Get(RingToneApp app, string name) => typeof(RingToneApp).GetField(name, Fields).GetValue(app);
        static void Set(RingToneApp app, string name, object value) => typeof(RingToneApp).GetField(name, Fields).SetValue(app, value);
        static IEnumerator Invoke(RingToneApp app, string name, params object[] arguments)
            => (IEnumerator)typeof(RingToneApp).GetMethod(name, Fields).Invoke(app, arguments);
        static string Fingerprint(string path)
        { using (var hash = SHA256.Create()) using (var stream = File.OpenRead(path)) return Convert.ToBase64String(hash.ComputeHash(stream)); }
        static void Check(UpdateSmoke.Report report, bool passed, string name, string detail)
        {
            report.checks.Add(new UpdateSmoke.Check { name = name, passed = passed, detail = detail });
            if (!passed) throw new InvalidOperationException(name + ": " + detail);
        }

        public static IEnumerator Run(RingToneApp app, string directory)
        {
            var report = new UpdateSmoke.Report { unity = Application.unityVersion };
            var stack = new Stack<IEnumerator>(); stack.Push(Steps(app, report));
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
            report.passed = report.error == null && report.checks.Count > 0 && report.checks.TrueForAll(check => check.passed);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "import-preservation-smoke.json"), JsonUtility.ToJson(report, true));
            Debug.Log("RINGTONE_IMPORT_PRESERVATION_SMOKE " + JsonUtility.ToJson(report));
            Application.Quit(report.passed ? 0 : 1);
        }

        static IEnumerator Steps(RingToneApp app, UpdateSmoke.Report report)
        {
            string state = (string)Get(app, "isolatedUiDirectory");
            string firstFile = Path.Combine(state, "first-source.wav"), secondFile = Path.Combine(state, "new-source.wav");
            WaveWriter.Write(firstFile, DemoAudio.Create(8000));
            WaveWriter.Write(secondFile, new AudioData(new float[16000], 8000, 1));
            yield return Invoke(app, "Import", firstFile);
            object firstAudio = Get(app, "audio");
            string firstArchive = (string)Get(app, "loadedArchivePath");
            var history = (SessionHistory)Get(app, "history");
            Check(report, firstAudio != null && File.Exists(firstArchive) && history.List().Count == 1,
                "Initial source is loaded and recoverable", "Real import and backup completed in the isolated test state.");
            Set(app, "startFrame", 8000); Set(app, "endFrame", 32000); Set(app, "selected", -1); Set(app, "crossfade", false);
            typeof(RingToneApp).GetMethod("UpdateSelection", Fields).Invoke(app, null);
            string originalHash = Fingerprint(firstArchive);
            string blockedState = Path.Combine(state, "blocked-state"); Directory.CreateDirectory(blockedState);
            File.WriteAllText(Path.Combine(blockedState, "Recordings"), "Regular-file blocker owned by this test.");
            try
            {
                Set(app, "isolatedUiDirectory", blockedState);
                yield return Invoke(app, "Import", secondFile);
            }
            finally { Set(app, "isolatedUiDirectory", state); }
            Check(report, ReferenceEquals(firstAudio, Get(app, "audio")) && (string)Get(app, "loadedArchivePath") == firstArchive &&
                (int)Get(app, "startFrame") == 8000 && (int)Get(app, "endFrame") == 32000 && (int)Get(app, "selected") == -1 && !(bool)Get(app, "crossfade"),
                "Failed backup preserves the previous source and manual edits", "The attempted second import does not install new PCM or borrow the previous archive path.");
            Check(report, File.Exists(firstArchive) && Fingerprint(firstArchive) == originalHash && history.List().Count == 1 &&
                history.Load(history.List()[0]).StartFrame == 8000,
                "Failed backup preserves original audio and history", "Original WAV bytes and saved manual selection remain recoverable; no false second session is created.");
            Check(report, !(bool)Get(app, "busy") && !(bool)Get(app, "savingSource") &&
                ((string)Get(app, "error")).Contains("Full source could not be saved") && ((string)Get(app, "status")).Contains("Import stopped"),
                "Failed backup returns an actionable stopped import", "Progress flags are released and the backup failure remains visible.");

            var pending = new AudioData(new float[16000], 8000, 1);
            Set(app, "pendingRecording", pending); Set(app, "fullSourcePath", "");
            var save = Invoke(app, "SaveFullSource", pending, "Save-chain fixture", null);
            bool sawFullExport = false;
            try
            {
                while (save.MoveNext())
                {
                    if (save.Current is IEnumerator)
                    {
                        sawFullExport = true;
                        Check(report, (bool)Get(app, "busy") && (bool)Get(app, "savingSource"),
                            "WAV to MP3 transition remains guarded", "Closing cannot slip between the source backup and full recording export.");
                    }
                    yield return save.Current;
                }
                string pendingExport = (string)typeof(RingToneApp).GetProperty("fullRecordingPath", Fields).GetValue(app);
                Check(report, sawFullExport && File.Exists(pendingExport) && new FileInfo(pendingExport).Length > 128 &&
                    !(bool)Get(app, "busy") && !(bool)Get(app, "savingSource"),
                    "Full save chain completes with its own MP3", "The actual offline native encoder completes without playback and only then releases progress guards.");
                Set(app, "pendingRecording", null);
                Check(report, (string)typeof(RingToneApp).GetProperty("fullRecordingPath", Fields).GetValue(app) == "",
                    "Returning to the editor hides the other recording's export", "The previous source does not display the newly saved pending recording's MP3.");
            }
            finally { (save as IDisposable)?.Dispose(); Set(app, "pendingRecording", null); }
        }
    }
}

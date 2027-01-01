using System;
using System.Collections;
using System.IO;
using System.Reflection;
using RingToneMeNow.Import;
using UnityEngine;

namespace RingToneMeNow
{
    public static class FilePickerSmoke
    {
        [Serializable] public sealed class Report
        {
            public bool passed, canceled, directoryRejected, selectedFileExists;
            public string selected, error, initialDirectory, unity;
            public int channels, sampleRate;
            public double duration;
        }
        public static IEnumerator Run(LocalAudioImporter importer, string initial, string reportPath)
        {
            var report = new Report { initialDirectory = initial, unity = Application.unityVersion };
            try { AudioFilePathInput.Resolve(initial); }
            catch (Exception ex) { report.directoryRejected = ex.Message.Contains("folder") && ex.Message.Contains("Browse"); }
            bool selected = NativeFilePicker.TryOpen(initial, out string path, out string error);
            report.selected = path; report.error = error;
            report.canceled = !selected && string.IsNullOrEmpty(error);
            if (selected)
            {
                report.selectedFileExists = File.Exists(path);
                ImportedAudio audio = null;
                yield return importer.Import(path, a => audio = a, e => report.error = e);
                if (audio != null)
                { report.channels = audio.Channels; report.sampleRate = audio.SampleRate; report.duration = audio.DurationSeconds; }
                report.passed = audio != null && report.selectedFileExists && report.directoryRejected;
            }
            else report.passed = report.canceled && report.directoryRejected;
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            Application.Quit(report.passed ? 0 : 1);
        }

        public static void ProbeInstalledPicker(string assemblyPath, string reportPath)
        {
            var report = new Report { unity = Application.unityVersion };
            try
            {
                var assembly = Assembly.Load(File.ReadAllBytes(assemblyPath));
                var type = assembly.GetType("RingToneMeNow.Import.NativeFilePicker", true);
                var method = type.GetMethod("TryOpen", new[] { typeof(string).MakeByRefType(), typeof(string).MakeByRefType() });
                object[] values = { null, null };
                bool opened = (bool)method.Invoke(null, values);
                report.selected = values[0] as string; report.error = values[1] as string;
                report.passed = opened; report.canceled = !opened && string.IsNullOrEmpty(report.error);
                report.initialDirectory = "Isolated invocation of installed assembly MVID " + assembly.ManifestModule.ModuleVersionId;
            }
            catch (Exception ex) { report.error = ex.ToString(); }
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            Application.Quit(0); // This diagnostic records failure without changing the installed process.
        }
    }
}

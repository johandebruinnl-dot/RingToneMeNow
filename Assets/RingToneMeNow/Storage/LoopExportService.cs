using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using RingToneMeNow.Core;
using RingToneMeNow.Export;

namespace RingToneMeNow.Storage
{
    public enum LoopFileFormat { Wav, Mp3, M4a, M4r }
    public static class LoopFileFormats
    {
        public static string Extension(LoopFileFormat format)
        {
            switch (format)
            {
                case LoopFileFormat.Wav: return ".wav";
                case LoopFileFormat.Mp3: return ".mp3";
                case LoopFileFormat.M4a: return ".m4a";
                case LoopFileFormat.M4r: return ".m4r";
                default: throw new ArgumentOutOfRangeException(nameof(format), "Choose WAV, MP3, M4A or M4R.");
            }
        }
        public static bool IsAac(LoopFileFormat format) => format == LoopFileFormat.M4a || format == LoopFileFormat.M4r;
    }
    public sealed class SavedLoop
    {
        public string Path;
        public int IdeaNumber, SourceStartFrame, SourceEndFrame, OutputFrames, OutputSampleRate, OutputChannels;
        public double DurationSeconds;
    }
    public sealed class BatchLoopExport
    {
        public readonly List<SavedLoop> Saved = new List<SavedLoop>();
        public readonly List<string> Failures = new List<string>();
        public string SummaryPath, SummaryError, Directory;
        public int Requested;
        public bool Canceled;
    }

    public static class LoopExportService
    {
        public static SavedLoop Save(AudioData audio, int startFrame, int endFrame, double crossfadeSeconds,
            string directory, string sourceName, int ideaNumber, LoopFileFormat format, string encoder, int bitRateKbps = 192)
        {
            string extension = LoopFileFormats.Extension(format);
            directory = ExportFolderPreference.ValidateWritable(directory);
            var rendered = LoopRenderer.Render(audio, startFrame, endFrame, crossfadeSeconds);
            if (rendered.Duration > 29.000001) throw new ArgumentOutOfRangeException(nameof(endFrame), "Ringtone loop exports are limited to 29 seconds. Save full source WAV for the complete recording.");
            string stem = Path.GetFileNameWithoutExtension(sourceName ?? "Recording");
            foreach (char invalid in Path.GetInvalidFileNameChars()) stem = stem.Replace(invalid, '_');
            if (string.IsNullOrWhiteSpace(stem)) stem = "Recording";
            if (stem.Length > 54) stem = stem.Substring(0, 54);
            string name = stem + (ideaNumber > 0 ? "_Idea_" + ideaNumber.ToString("00") : "_Custom") + "_" +
                DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) +
                extension;
            string path = Path.Combine(directory, name);
            int outputRate = rendered.SampleRate, outputChannels = rendered.Channels;
            if (format == LoopFileFormat.Mp3)
            {
                var encoded = Mp3Encoder.Export(rendered, path, encoder, bitRateKbps);
                outputRate = encoded.SampleRate; outputChannels = encoded.Channels;
            }
            else if (LoopFileFormats.IsAac(format))
            {
                var encoded = AacEncoder.Export(rendered, path, bitRateKbps);
                outputRate = encoded.SampleRate; outputChannels = encoded.Channels;
            }
            else if (format == LoopFileFormat.Wav)
            {
                string partial = path + ".saving";
                try { WaveWriter.Write(partial, rendered); File.Move(partial, path); }
                finally { if (File.Exists(partial)) File.Delete(partial); }
            }
            return new SavedLoop { Path = path, IdeaNumber = ideaNumber, SourceStartFrame = startFrame,
                SourceEndFrame = endFrame, OutputFrames = (int)Math.Round(rendered.Duration * outputRate),
                OutputSampleRate = outputRate, OutputChannels = outputChannels, DurationSeconds = rendered.Duration };
        }

        public static BatchLoopExport SaveAll(AudioData audio, IReadOnlyList<LoopCandidate> ideas, double crossfadeSeconds,
            string directory, string sourceName, LoopFileFormat format, string encoder,
            Action<float, string> progress = null, CancellationToken cancellation = default(CancellationToken), int bitRateKbps = 192)
        {
            LoopFileFormats.Extension(format);
            directory = ExportFolderPreference.ValidateWritable(directory);
            var result = new BatchLoopExport { Directory = directory, Requested = ideas.Count };
            for (int i = 0; i < ideas.Count; i++)
            {
                if (cancellation.IsCancellationRequested) { result.Canceled = true; break; }
                progress?.Invoke((float)i / Math.Max(1, ideas.Count), "Saving idea " + (i + 1) + " of " + ideas.Count + " as " + format.ToString().ToUpperInvariant());
                var idea = ideas[i];
                try { result.Saved.Add(Save(audio, idea.StartFrame, idea.EndFrame, crossfadeSeconds, directory, sourceName, i + 1, format, encoder, bitRateKbps)); }
                catch (Exception ex) { result.Failures.Add("Idea " + (i + 1).ToString("00") + ": " + ex.Message); }
            }
            try
            {
                var text = new StringBuilder("RingToneMeNow — loop ideas\r\n");
                text.AppendLine("Source: " + sourceName).AppendLine("Format: " + format.ToString().ToUpperInvariant());
                if (format == LoopFileFormat.Mp3) text.AppendLine("MP3 bitrate: " + bitRateKbps + " kbps");
                else if (LoopFileFormats.IsAac(format)) text.AppendLine("AAC-LC bitrate: " + bitRateKbps + " kbps");
                text.AppendLine("Overlap: " + (crossfadeSeconds * 1000).ToString("0.#", CultureInfo.InvariantCulture) + " ms (slightly shortens the repeat)");
                text.AppendLine("Saved: " + result.Saved.Count + " / " + result.Requested + (result.Canceled ? " (canceled)" : ""));
                foreach (var saved in result.Saved)
                    text.AppendLine("Idea " + saved.IdeaNumber.ToString("00") + " | " + Clock((double)saved.SourceStartFrame / audio.SampleRate) +
                        " to " + Clock((double)saved.SourceEndFrame / audio.SampleRate) + " | loop " + saved.DurationSeconds.ToString("0.000", CultureInfo.InvariantCulture) +
                        " s | " + Path.GetFileName(saved.Path));
                foreach (string failure in result.Failures) text.AppendLine("FAILED " + failure);
                result.SummaryPath = Path.Combine(directory, "Loop_ideas_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
                using (var file = new FileStream(result.SummaryPath, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(file, new UTF8Encoding(false))) writer.Write(text.ToString());
            }
            catch (Exception ex) { result.SummaryError = ex.Message; }
            progress?.Invoke(1, "Saved " + result.Saved.Count + " of " + result.Requested + " ideas to " + directory);
            return result;
        }
        static string Clock(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"mm\:ss\.fff");
    }
}

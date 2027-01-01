using System;
using System.IO;
using RingToneMeNow.Core;
using RingToneMeNow.Export;

namespace RingToneMeNow.Storage
{
    public static class FullRecordingExport
    {
        // Deliberately independent of the 29-second ringtone renderer/exporter.
        public static string Save(AudioData audio, string directory, string name, LoopFileFormat format, string encoder, int bitRateKbps)
        {
            if (audio == null) throw new ArgumentNullException(nameof(audio));
            string extension = LoopFileFormats.Extension(format);
            if (audio.Duration > 600.000001) throw new ArgumentException("Full recording saves support up to ten minutes.");
            if (format == LoopFileFormat.M4r && audio.Duration > 29.000001)
                throw new ArgumentException("M4R ringtone files are limited to 29 seconds. Select a short loop, or save the full recording as M4A.", nameof(audio));
            directory = ExportFolderPreference.ValidateWritable(directory);
            string stem = Path.GetFileNameWithoutExtension(name ?? "Recording");
            foreach (char invalid in Path.GetInvalidFileNameChars()) stem = stem.Replace(invalid, '_');
            if (stem.Length > 54) stem = stem.Substring(0, 54);
            if (string.IsNullOrWhiteSpace(stem)) stem = "Recording";
            string path = Path.Combine(directory, stem + "_FullRecording_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + extension);
            if (format == LoopFileFormat.Mp3) Mp3Encoder.ExportRecording(audio, path, encoder, bitRateKbps);
            else if (format == LoopFileFormat.M4a) AacEncoder.ExportRecording(audio, path, bitRateKbps);
            else if (format == LoopFileFormat.M4r) AacEncoder.Export(audio, path, bitRateKbps);
            else if (format == LoopFileFormat.Wav)
            {
                string temporary = path + ".saving";
                try { WaveWriter.Write(temporary, audio); File.Move(temporary, path); }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            }
            return path;
        }
    }
}

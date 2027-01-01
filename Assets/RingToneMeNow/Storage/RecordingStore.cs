using System;
using System.IO;
using RingToneMeNow.Core;

namespace RingToneMeNow.Storage
{
    /// <summary>Preserves the complete source, independently of the short ringtone selection.</summary>
    public static class RecordingStore
    {
        public static string Save(string directory, string name, AudioData audio)
        {
            if (audio == null) throw new ArgumentNullException(nameof(audio));
            Directory.CreateDirectory(directory);
            string stem = Path.GetFileNameWithoutExtension(name ?? "Recording");
            foreach (char invalid in Path.GetInvalidFileNameChars()) stem = stem.Replace(invalid, '_');
            if (string.IsNullOrWhiteSpace(stem)) stem = "Recording";
            if (stem.Length > 64) stem = stem.Substring(0, 64);
            string target = Path.Combine(directory, stem + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".wav");
            string temporary = target + ".saving";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536))
                {
                    WaveWriter.Write(stream, audio);
                    stream.Flush(true);
                }
                File.Move(temporary, target);
                return target;
            }
            catch
            {
                if (File.Exists(temporary)) File.Delete(temporary);
                throw;
            }
        }
    }
}

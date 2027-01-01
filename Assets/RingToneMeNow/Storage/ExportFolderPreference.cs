using System;
using System.IO;

namespace RingToneMeNow.Storage
{
    public sealed class ExportFolderPreference
    {
        readonly string settingsFile;
        public string DirectoryPath { get; private set; }
        public ExportFolderPreference(string settingsFile, string defaultDirectory)
        {
            this.settingsFile = settingsFile;
            DirectoryPath = Path.GetFullPath(defaultDirectory);
            if (File.Exists(settingsFile))
            {
                string saved = File.ReadAllText(settingsFile).Trim();
                if (Path.IsPathRooted(saved)) DirectoryPath = Path.GetFullPath(saved);
            }
        }
        public void Set(string directory)
        {
            string full = ValidateWritable(directory);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(settingsFile)));
            // The previous folder's audio stays exactly where it was.
            File.WriteAllText(settingsFile, full);
            DirectoryPath = full;
        }
        public static string ValidateWritable(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathRooted(directory))
                throw new IOException("Choose an absolute export folder, such as C:\\Users\\your-name\\Music\\Ringtones.");
            string full = Path.GetFullPath(directory);
            Directory.CreateDirectory(full);
            string probe = Path.Combine(full, ".ringtonemenow-write-check-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var file = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { file.WriteByte(1); file.Flush(true); }
            }
            finally { if (File.Exists(probe)) File.Delete(probe); }
            return full;
        }
    }
}

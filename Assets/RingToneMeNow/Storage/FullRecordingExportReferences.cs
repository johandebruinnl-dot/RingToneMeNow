using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;

namespace RingToneMeNow.Storage
{
    /// <summary>Associates full exports with their source, rather than whichever song is currently visible.</summary>
    public sealed class FullRecordingExportReferences
    {
        sealed class SavedExport { public string Path; }
        readonly ConditionalWeakTable<object, SavedExport> inMemory = new ConditionalWeakTable<object, SavedExport>();
        readonly Dictionary<string, string> archived = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public void Remember(object source, string archivePath, string exportPath)
        {
            string full = Path.GetFullPath(exportPath);
            if (source != null)
            {
                inMemory.Remove(source);
                inMemory.Add(source, new SavedExport { Path = full });
            }
            if (!string.IsNullOrEmpty(archivePath)) archived[Path.GetFullPath(archivePath)] = full;
        }

        public string ForSource(object source, string archivePath)
        {
            if (source != null && inMemory.TryGetValue(source, out SavedExport saved))
                return File.Exists(saved.Path) ? saved.Path : "";
            if (!string.IsNullOrEmpty(archivePath) && archived.TryGetValue(Path.GetFullPath(archivePath), out string path))
                return File.Exists(path) ? path : "";
            return "";
        }
    }
}

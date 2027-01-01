using System.Security.Cryptography;
using RingToneMeNow.Import;

internal static class PathInputChecks
{
    internal static void Run(string fixtureDirectory, Action<bool, string> check)
    {
        var before = Directory.GetFiles(fixtureDirectory).ToDictionary(path => path, Fingerprint);
        string folder = Path.Combine(fixtureDirectory, "Export folder ü.mp3");
        string problem = null;
        try { AudioFilePathInput.Resolve(folder); }
        catch (IOException ex) { problem = ex.Message; }
        check(problem != null && problem.Contains("folder", StringComparison.OrdinalIgnoreCase) && problem.Contains("Browse"),
            "Pasted export-folder paths explain the mistake and direct the user to Browse");

        problem = null;
        try { AudioFilePathInput.Resolve(Path.Combine(fixtureDirectory, "missing.wav")); }
        catch (FileNotFoundException ex) { problem = ex.Message; }
        check(problem != null && problem.Contains("not found") && problem.Contains("Browse") && problem.Contains("existing file"),
            "Missing full filenames produce an actionable existing-file message");

        problem = null;
        try { AudioFilePathInput.Resolve("  "); }
        catch (IOException ex) { problem = ex.Message; }
        check(problem != null && problem.Contains("Browse") && problem.Contains("complete filename"),
            "Empty path entry explains both Browse and complete-filename options");

        foreach (string extension in new[] { ".MP3", ".wav", ".mp4", ".m4v" })
        {
            string file = Path.Combine(fixtureDirectory, "Audio file ünicode 音楽" + extension);
            check(AudioFilePathInput.Resolve("  \"" + file + "\"  ") == file,
                "Quoted full filenames preserve Unicode, spaces and supported extension: " + extension);
        }

        bool unsupportedRejected = false;
        try { AudioFilePathInput.Resolve(Path.Combine(fixtureDirectory, "notes.txt")); }
        catch (InvalidDataException ex) { unsupportedRejected = ex.Message.Contains("WAV") && ex.Message.Contains("MP3"); }
        check(unsupportedRejected, "Unsupported path-entry file types identify the supported audio choices");

        string missingParent = Path.Combine(fixtureDirectory, "must-not-create-directory");
        bool missingRejected = false;
        try { AudioFilePathInput.Resolve(Path.Combine(missingParent, "new.wav")); }
        catch (FileNotFoundException) { missingRejected = true; }
        check(missingRejected && !Directory.Exists(missingParent), "Resolving a missing source cannot create a folder or output file");

        var after = Directory.GetFiles(fixtureDirectory).ToDictionary(path => path, Fingerprint);
        check(before.Count == after.Count && before.All(pair => after.TryGetValue(pair.Key, out string value) && value == pair.Value),
            "Resolving files and failing inputs never overwrites or changes existing fixture bytes/timestamps");
    }

    private static string Fingerprint(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) + ":" + File.GetLastWriteTimeUtc(path).Ticks;
}

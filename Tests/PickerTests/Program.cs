using System.Runtime.InteropServices;
using System.Text.Json;
using RingToneMeNow.Import;

// No native dialog is opened by the default run. Interactive mode is deliberately opt-in.
if (args.Length > 0 && args[0] == "--interactive")
{
    bool chosen = NativeFilePicker.TryOpen(args.Length > 1 ? args[1] : null, out string path, out string error);
    Console.WriteLine(JsonSerializer.Serialize(new { chosen, path, error }));
    return chosen ? 0 : error == null ? 2 : 1;
}

string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
string output = Path.Combine(root, "TestResults", "PickerValidation", "run-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(output);
var checks = new List<object>(); bool passed = true;
void Check(bool value, string name)
{
    checks.Add(new { name, passed = value }); passed &= value;
    Console.WriteLine((value ? "PASS " : "FAIL ") + name);
}
try
{
    Check(NativeFilePicker.Supported == (Environment.OSVersion.Platform == PlatformID.Win32NT), "Availability follows the actual host rather than missing Unity compile symbols");
    string chosen, error;
    string folder = Path.Combine(output, "Export folder ü.mp3"); Directory.CreateDirectory(folder);
    Check(!NativeFilePicker.ValidateSelection(folder, out chosen, out error) && chosen == null && error.Contains("folder"),
        "An existing directory is rejected even when its name ends in .mp3");
    foreach (string extension in new[] { ".MP3", ".wav", ".mp4", ".m4v" })
    {
        string file = Path.Combine(output, "Audio file ünicode 音楽" + extension); File.WriteAllBytes(file, new byte[] { 1 });
        Check(NativeFilePicker.ValidateSelection(file, out chosen, out error) && chosen == Path.GetFullPath(file) && error == null,
            "Existing Unicode file selection preserves its exact path: " + extension);
        Check(NativeFilePicker.InitialDirectory(file) == output,
            "An explicit file starts browsing in its containing directory: " + extension);
    }
    string text = Path.Combine(output, "notes.txt"); File.WriteAllText(text, "not audio");
    Check(!NativeFilePicker.ValidateSelection(text, out chosen, out error) && chosen == null && error.Contains("supported"), "Unsupported file extensions fail with an audio-specific message");
    Check(!NativeFilePicker.ValidateSelection(Path.Combine(output, "missing.wav"), out chosen, out error) && chosen == null && error.Contains("no longer exists"),
        "A missing file cannot be returned as a successful selection");
    Check(!NativeFilePicker.ValidateSelection("", out chosen, out error) && chosen == null && error.Contains("Choose"), "An empty selection asks for an audio file");
    Check(NativeFilePicker.InitialDirectory(folder) == folder, "An explicit browsing directory is accepted only as the initial location");
    string expected = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.UserProfile }
        .Select(Environment.GetFolderPath).FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(p));
    Check(NativeFilePicker.InitialDirectory(null) == expected && NativeFilePicker.InitialDirectory(Path.Combine(output, "nonexistent")) == expected,
        "Default or invalid starting locations use Desktop before Music or user profile, never a prior test/export directory");
    string valid = Path.Combine(output, "Audio file ünicode 音楽.wav");
    Check(NativeFilePicker.ValidateSelection("\"" + valid + "\"", out chosen, out error) && chosen == valid,
        "Quoted paths remain usable without including quote characters in the selected filename");
    Check(Directory.GetFiles(output).Length == 5 && Directory.GetDirectories(output).Length == 1, "Validation never moves or deletes the selected files");
    PathInputChecks.Run(output, Check);
}
catch (Exception ex) { Check(false, ex.ToString()); }
File.WriteAllText(Path.Combine(root, "TestResults", "PickerValidation", "report.json"), JsonSerializer.Serialize(new { passed, checks }, new JsonSerializerOptions { WriteIndented = true }));
return passed ? 0 : 1;

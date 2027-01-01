using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RingToneMeNow.Storage;

var checks = new List<object>(); bool allPassed = true;
void Check(bool passed, string name, object detail)
{
    allPassed &= passed;
    checks.Add(new { passed, name, detail });
    Console.WriteLine((passed ? "PASS " : "FAIL ") + name + " " + JsonSerializer.Serialize(detail));
}
string missing = Path.Combine(Path.GetTempPath(), "RingToneMeNow-nonexistent-" + Guid.NewGuid().ToString("N"), "ü folder");
try
{
    bool rejected = false;
    try { WindowsFolders.Open(missing); } catch (DirectoryNotFoundException) { rejected = true; }
    Check(rejected, "Missing folder fails before shell activation", missing);
    rejected = false;
    try { WindowsFolders.Open(" "); } catch (ArgumentException) { rejected = true; }
    Check(rejected, "Empty path fails clearly", "No shell request issued");

    var request = WindowsFolders.CreateRequest(missing);
    Check(request.Size == (IntPtr.Size == 8 ? 112 : 60), "SHELLEXECUTEINFOW matches native ABI", new { request.Size, pointerBytes = IntPtr.Size });
    Check((request.Mask & 0x100) != 0 && (request.Mask & 0x400) != 0 && (request.Mask & 0x100000) == 0,
        "Temporary STA activation requests synchronous completion without error UI", "NOASYNC + NO_UI; ASYNCOK absent");
    IntPtr memory = Marshal.AllocHGlobal(request.Size);
    try
    {
        Marshal.StructureToPtr(request, memory, false);
        int offset = Marshal.OffsetOf<WindowsFolders.ShellExecuteInfo>(nameof(WindowsFolders.ShellExecuteInfo.File)).ToInt32();
        string restored = Marshal.PtrToStringUni(Marshal.ReadIntPtr(memory, offset));
        Check(restored == missing, "Unicode path marshals without command-line quoting", restored);
        Marshal.DestroyStructure<WindowsFolders.ShellExecuteInfo>(memory);
    }
    finally { Marshal.FreeHGlobal(memory); }

    // Actual Windows ABI/error handling, with a missing target and NO_UI: this does not open
    // Explorer, display a dialog, touch user data, or launch the app under investigation.
    Exception nativeFailure = null; bool nativeResult = true; int nativeError = 0; long shellCode = 0; int comResult = 0;
    var worker = new Thread(() =>
    {
        comResult = CoInitializeEx(IntPtr.Zero, 6);
        try
        {
            if (comResult < 0) Marshal.ThrowExceptionForHR(comResult);
            var native = WindowsFolders.CreateRequest(missing);
            nativeResult = WindowsFolders.ShellExecuteEx(ref native);
            nativeError = Marshal.GetLastWin32Error(); shellCode = native.Instance.ToInt64();
        }
        catch (Exception ex) { nativeFailure = ex; }
        finally { if (comResult >= 0) CoUninitialize(); }
    }) { IsBackground = true };
    worker.SetApartmentState(ApartmentState.STA); worker.Start();
    bool joined = worker.Join(5000);
    Check(joined && nativeFailure == null && !nativeResult && nativeError != 0,
        "Real ShellExecuteExW returns a bounded explicit native failure", new { joined, comResult, nativeResult, nativeError, shellCode, error = nativeFailure?.Message });

    Check(WindowsFolders.NormalizeShellPath(@"\\?\C:\folder space\ü") == @"C:\folder space\ü" &&
        WindowsFolders.NormalizeShellPath(@"\\?\C:\") == @"C:\",
        "Explorer normalization preserves DOS paths and drive roots", "Only the native extended-path prefix is removed.");
    Check(WindowsFolders.NormalizeShellPath(@"\\?\UNC\server\share\folder space\音楽") == @"\\server\share\folder space\音楽",
        "Explorer normalization preserves UNC share identity", "The extended UNC prefix becomes a normal double-backslash network path.");
    rejected = false;
    try { WindowsFolders.NormalizeShellPath(@"\\?\Volume{unsupported}\folder"); } catch (IOException) { rejected = true; }
    Check(rejected, "Unsupported shell path namespaces fail clearly", "No guessed path or shell activation is attempted.");
    string spacedDirectory = Path.GetFullPath("TestResults/ShellNamespaceProbe/space ü 音楽"); Directory.CreateDirectory(spacedDirectory);
    string resolvedDirectory = WindowsFolders.ResolveShellDirectory(spacedDirectory);
    Check(resolvedDirectory == spacedDirectory && Directory.Exists(resolvedDirectory),
        "Native directory-handle resolution preserves spaces and Unicode", new { requested = spacedDirectory, shellPath = resolvedDirectory });
    int folderArgument = Array.IndexOf(args, "--folder");
    if (folderArgument >= 0 && folderArgument + 1 < args.Length)
    {
        string logical = Path.GetFullPath(args[folderArgument + 1]);
        string physical = WindowsFolders.ResolveShellDirectory(logical);
        string[] logicalNames = Directory.GetFiles(logical).Select(Path.GetFileName).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
        string[] physicalNames = Directory.GetFiles(physical).Select(Path.GetFileName).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
        Check(Directory.Exists(physical) && !physical.StartsWith(@"\\?\") && logicalNames.SequenceEqual(physicalNames),
            "Actual AppData export folder resolves to its physical directory", new { logical, physical, files = logicalNames.Length });
        if (logicalNames.Length > 0)
        {
            string smallest = logicalNames.OrderBy(name => new FileInfo(Path.Combine(logical, name)).Length).First();
            using var firstStream = File.OpenRead(Path.Combine(logical, smallest));
            using var secondStream = File.OpenRead(Path.Combine(physical, smallest));
            Check(SHA256.HashData(firstStream).SequenceEqual(SHA256.HashData(secondStream)),
                "Resolved physical folder exposes identical existing file bytes", new { name = smallest, length = firstStream.Length });
        }
    }
}
catch (Exception ex) { Check(false, "Harness execution", ex.ToString()); }

object installed = null;
if (args.Length > 0 && File.Exists(args[0]))
{
    byte[] image = File.ReadAllBytes(args[0]);
    using var pe = new PEReader(new MemoryStream(image, false));
    MetadataReader metadata = pe.GetMetadataReader();
    var imports = new List<object>();
    foreach (var handle in metadata.TypeDefinitions)
    {
        var type = metadata.GetTypeDefinition(handle);
        if (metadata.GetString(type.Name) != "WindowsFolders") continue;
        foreach (var methodHandle in type.GetMethods())
        {
            var method = metadata.GetMethodDefinition(methodHandle);
            if ((method.Attributes & System.Reflection.MethodAttributes.PinvokeImpl) == 0) continue;
            var import = method.GetImport();
            imports.Add(new { method = metadata.GetString(method.Name), entryPoint = metadata.GetString(import.Name),
                dll = metadata.GetString(metadata.GetModuleReference(import.Module).Name) });
        }
    }
    installed = new { path = args[0], fileBytes = image.Length, sha256 = Convert.ToHexString(SHA256.HashData(image)), imports };
    Console.WriteLine("READ_ONLY_INSTALLED " + JsonSerializer.Serialize(installed));
}
string report = Path.GetFullPath("TestResults/windows-folders-tests.json");
Directory.CreateDirectory(Path.GetDirectoryName(report));
File.WriteAllText(report, JsonSerializer.Serialize(new { passed = allPassed, checks, installed,
    limitation = "Successful Explorer activation is intentionally not exercised here. Root GUI validation remains required after rebuilding the preview player." }, new JsonSerializerOptions { WriteIndented = true }));
return allPassed ? 0 : 1;

[DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint flags);
[DllImport("ole32.dll")] static extern void CoUninitialize();

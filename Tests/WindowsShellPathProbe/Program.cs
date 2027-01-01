using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

string output = Path.GetFullPath("TestResults/ShellNamespaceProbe"); Directory.CreateDirectory(output);
string ownFolder = Path.Combine(output, "space ü 音楽"); Directory.CreateDirectory(ownFolder);
var paths = new List<string>(args); paths.Add(ownFolder);
var results = new List<object>(); Exception failure = null; int initialized = -1;
var thread = new Thread(() =>
{
    initialized = CoInitializeEx(IntPtr.Zero, 6);
    try
    {
        if (initialized < 0) Marshal.ThrowExceptionForHR(initialized);
        foreach (string candidate in paths)
        {
            string full = Path.GetFullPath(candidate); IntPtr pidl = IntPtr.Zero, parsingName = IntPtr.Zero;
            int result = SHParseDisplayName(full, IntPtr.Zero, out pidl, 0x60000000, out uint attributes);
            bool extracted = false; string extractedPath = null, desktopName = null;
            int nameResult = 0;
            try
            {
                if (result >= 0 && pidl != IntPtr.Zero)
                {
                    var buffer = new StringBuilder(32768);
                    extracted = SHGetPathFromIDListEx(pidl, buffer, (uint)buffer.Capacity, 0);
                    if (extracted) extractedPath = buffer.ToString();
                    nameResult = SHGetNameFromIDList(pidl, 0x80028000, out parsingName);
                    if (nameResult >= 0 && parsingName != IntPtr.Zero) desktopName = Marshal.PtrToStringUni(parsingName);
                }
                string finalPath = null; int openError = 0, finalError = 0;
                using (var directory = CreateFile(full, 0x80, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
                {
                    if (directory.IsInvalid) openError = Marshal.GetLastWin32Error();
                    else
                    {
                        var final = new StringBuilder(32768);
                        uint count = GetFinalPathNameByHandle(directory, final, (uint)final.Capacity, 0);
                        if (count == 0 || count >= final.Capacity) finalError = Marshal.GetLastWin32Error();
                        else finalPath = final.ToString();
                    }
                }
                results.Add(new { full, directoryExists = Directory.Exists(full), finalPath, openError, finalError, parseHResult = "0x" + unchecked((uint)result).ToString("X8"),
                    folder = (attributes & 0x20000000) != 0, fileSystem = (attributes & 0x40000000) != 0, extracted, extractedPath,
                    pathMatches = string.Equals(full.TrimEnd('\\'), extractedPath?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase),
                    nameHResult = "0x" + unchecked((uint)nameResult).ToString("X8"), desktopName });
            }
            finally { if (parsingName != IntPtr.Zero) Marshal.FreeCoTaskMem(parsingName); if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl); }
        }
    }
    catch (Exception ex) { failure = ex; }
    finally { if (initialized >= 0) CoUninitialize(); }
}) { IsBackground = true };
thread.SetApartmentState(ApartmentState.STA); thread.Start(); bool joined = thread.Join(10000);
string report = JsonSerializer.Serialize(new { joined, comResult = initialized, session = Process.GetCurrentProcess().SessionId,
    computer = Environment.MachineName, processProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    processLocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), results, error = failure?.ToString(),
    limitation = "Read-only Shell PIDL parsing. No folder activation, Explorer window or UI action was performed." }, new JsonSerializerOptions { WriteIndented = true });
File.WriteAllText(Path.Combine(output, "shell-path-probe.json"), report); Console.WriteLine(report);
return joined && failure == null ? 0 : 1;

[DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)] static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr pidl, uint requestedAttributes, out uint attributes);
[DllImport("shell32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool SHGetPathFromIDListEx(IntPtr pidl, StringBuilder path, uint characters, uint flags);
[DllImport("shell32.dll", PreserveSig = true)] static extern int SHGetNameFromIDList(IntPtr pidl, uint nameType, out IntPtr name);
[DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint flags);
[DllImport("ole32.dll")] static extern void CoUninitialize();
[DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
[DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint characters, uint flags);

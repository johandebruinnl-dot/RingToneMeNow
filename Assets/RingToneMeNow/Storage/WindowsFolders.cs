using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RingToneMeNow.Storage
{
    public static class WindowsFolders
    {
        public sealed class OpenResult
        {
            public string Path { get; internal set; }
            public string ShellPath { get; internal set; }
            public long ShellResult { get; internal set; }
            public uint Flags { get; internal set; }
            public double Milliseconds { get; internal set; }
            public override string ToString() => "ShellExecuteEx completed; folder=" + Path + "; shellFolder=" + ShellPath + "; mask=0x" + Flags.ToString("X") +
                "; shell=" + ShellResult + "; elapsed=" + Milliseconds.ToString("0") + " ms";
        }

        // Pass a filesystem path directly to the Windows shell. file:// URLs are not used.
        public static void Open(string directory) { OpenWithResult(directory); }

        public static OpenResult OpenWithResult(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Choose a folder to open.", nameof(directory));
            string full = Path.GetFullPath(directory);
            if (!Directory.Exists(full)) throw new DirectoryNotFoundException("The folder does not exist: " + full);
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new PlatformNotSupportedException("Open folder is currently supported on Windows.");
            Exception failure = null;
            OpenResult completed = null;
            var thread = new Thread(() => {
                int initialized = -1;
                try
                {
                    initialized = CoInitializeEx(IntPtr.Zero, 6); // STA + disable legacy OLE1 DDE.
                    if (initialized < 0) Marshal.ThrowExceptionForHR(initialized);
                    var timer = Stopwatch.StartNew();
                    string shellPath = ResolveShellDirectory(full);
                    var request = CreateRequest(shellPath);
                    // This worker has no message loop and terminates after the call. NOASYNC is
                    // therefore required so shell/DDE activation completes before COM teardown.
                    // https://learn.microsoft.com/windows/win32/api/shellapi/ns-shellapi-shellexecuteinfow
                    if (!ShellExecuteEx(ref request))
                    {
                        int error = Marshal.GetLastWin32Error();
                        throw new IOException("Windows could not open " + full + " (Explorer location " + shellPath + "; Win32 " + error + ", shell " +
                            request.Instance.ToInt64() + ": " + new Win32Exception(error).Message + "). Copy the path into File Explorer.");
                    }
                    timer.Stop();
                    completed = new OpenResult { Path = full, ShellPath = shellPath, ShellResult = request.Instance.ToInt64(), Flags = request.Mask, Milliseconds = timer.Elapsed.TotalMilliseconds };
                }
                catch (Exception ex) { failure = ex; }
                finally { if (initialized >= 0) CoUninitialize(); }
            }) { IsBackground = true, Name = "RingToneMeNow folder activation" };
            thread.SetApartmentState(ApartmentState.STA); thread.Start();
            if (!thread.Join(15000)) throw new TimeoutException("Windows has not confirmed opening the folder within 15 seconds. Copy this path into File Explorer: " + full);
            if (failure != null) throw failure;
            return completed;
        }

        // Packaged desktop hosts can virtualize AppData for their child processes. Explorer
        // lives outside that namespace, so give it the directory's actual handle-resolved path.
        internal static string ResolveShellDirectory(string directory)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new PlatformNotSupportedException("Open folder is currently supported on Windows.");
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Choose a folder to open.", nameof(directory));
            string full = Path.GetFullPath(directory);
            if (!Directory.Exists(full)) throw new DirectoryNotFoundException("The folder does not exist: " + full);
            IntPtr handle = CreateFile(full, 0x80, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero); // Attributes; share read/write/delete; open directory.
            if (handle == new IntPtr(-1)) throw PathResolutionError(full);
            try
            {
                var path = new StringBuilder(512);
                uint count = GetFinalPathNameByHandle(handle, path, (uint)path.Capacity, 0);
                if (count >= path.Capacity)
                {
                    if (count > 32767) throw new PathTooLongException("The Explorer folder path is too long: " + full);
                    path = new StringBuilder(checked((int)count + 1));
                    count = GetFinalPathNameByHandle(handle, path, (uint)path.Capacity, 0);
                }
                if (count == 0 || count >= path.Capacity) throw PathResolutionError(full);
                return NormalizeShellPath(path.ToString());
            }
            finally { CloseHandle(handle); }
        }

        internal static string NormalizeShellPath(string path)
        {
            if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return @"\\" + path.Substring(8);
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal) && path.Length >= 7 && path[5] == ':' && path[6] == '\\') return path.Substring(4);
            if (!Path.IsPathRooted(path) || path.StartsWith(@"\\?\", StringComparison.Ordinal))
                throw new IOException("Windows returned an unsupported Explorer folder location: " + path);
            return path;
        }

        static IOException PathResolutionError(string path)
        {
            int error = Marshal.GetLastWin32Error();
            return new IOException("Windows could not resolve the Explorer folder location for " + path + " (Win32 " + error + ": " + new Win32Exception(error).Message + ").");
        }

        internal static ShellExecuteInfo CreateRequest(string full) => new ShellExecuteInfo
        {
            Size = Marshal.SizeOf(typeof(ShellExecuteInfo)),
            Mask = 0x00000100 | 0x00000400 | 0x00004000, // NOASYNC | FLAG_NO_UI | UNICODE.
            Verb = "open", File = full, Show = 1
        };

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct ShellExecuteInfo
        {
            public int Size;
            public uint Mask;
            public IntPtr Owner;
            [MarshalAs(UnmanagedType.LPWStr)] public string Verb;
            [MarshalAs(UnmanagedType.LPWStr)] public string File;
            [MarshalAs(UnmanagedType.LPWStr)] public string Parameters;
            [MarshalAs(UnmanagedType.LPWStr)] public string Directory;
            public int Show;
            public IntPtr Instance, IdList;
            [MarshalAs(UnmanagedType.LPWStr)] public string Class;
            public IntPtr ClassKey;
            public uint HotKey;
            public IntPtr IconOrMonitor, Process;
        }

        [DllImport("shell32.dll", EntryPoint = "ShellExecuteExW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ShellExecuteEx(ref ShellExecuteInfo information);
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint flags);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFile(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandle(IntPtr file, StringBuilder path, uint characters, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool CloseHandle(IntPtr handle);
    }
}

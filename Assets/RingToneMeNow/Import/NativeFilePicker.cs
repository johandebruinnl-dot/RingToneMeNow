using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace RingToneMeNow.Import
{
    public sealed class FilePickerResult
    {
        public string Path;
        public string Error;
        public bool Canceled;
        public bool Success => !string.IsNullOrEmpty(Path) && Error == null;
    }

    /// <summary>Windows Common Item dialog; COM and its modal loop run on a dedicated STA.</summary>
    public static class NativeFilePicker
    {
        public static bool Supported => Environment.OSVersion.Platform == PlatformID.Win32NT;

        /// <summary>Starts on Desktop. Returns false with no error when the user cancels.</summary>
        public static bool TryOpen(out string path, out string error) => TryOpen(null, out path, out error);

        /// <summary>An explicit existing file or directory selects the initial location.</summary>
        public static bool TryOpen(string initialPath, out string path, out string error)
        {
            var result = OpenAsync(initialPath).GetAwaiter().GetResult();
            path = result.Path; error = result.Error;
            return result.Success;
        }

        /// <summary>Production UI should await/poll this task so Unity keeps rendering during the chooser.</summary>
        public static Task<FilePickerResult> OpenAsync(string initialPath = null)
        {
            if (!Supported) return Task.FromResult(new FilePickerResult { Error = "Open audio browsing is currently available in the Windows app." });
            var completion = new TaskCompletionSource<FilePickerResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                string selected = null, problem = null;
                bool canceled = false;
                IFileDialog dialog = null;
                IShellItem initial = null, item = null;
                int initialized = CoInitializeEx(IntPtr.Zero, 2);
                try
                {
                    Marshal.ThrowExceptionForHR(initialized);
                    dialog = (IFileDialog)new FileOpenDialog();
                    Marshal.ThrowExceptionForHR(dialog.GetOptions(out uint options));
                    options &= ~(0x20u | 0x200u); // One file result; never select a folder.
                    options |= 0x40u | 0x800u | 0x1000u | 0x8u | 0x02000000u;
                    Marshal.ThrowExceptionForHR(dialog.SetOptions(options));
                    var filters = new[]
                    {
                        new FilterSpec("Supported audio and video", "*.mp3;*.wav;*.mp4;*.m4v"),
                        new FilterSpec("MP3 audio (*.mp3)", "*.mp3"),
                        new FilterSpec("WAV audio (*.wav)", "*.wav"),
                        new FilterSpec("MP4 video (*.mp4;*.m4v)", "*.mp4;*.m4v")
                    };
                    ApplyFilters(dialog, filters);
                    Marshal.ThrowExceptionForHR(dialog.SetFileTypeIndex(1));
                    Marshal.ThrowExceptionForHR(dialog.SetTitle("Open an audio file"));
                    Marshal.ThrowExceptionForHR(dialog.SetOkButtonLabel("Open audio"));
                    Marshal.ThrowExceptionForHR(dialog.SetFileNameLabel("Audio file:"));
                    string initialDirectory = InitialDirectory(initialPath);
                    if (!string.IsNullOrEmpty(initialDirectory))
                    {
                        Guid shellItemId = typeof(IShellItem).GUID;
                        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(initialDirectory, IntPtr.Zero, ref shellItemId, out initial));
                        // Deliberately override remembered test/export locations for this app.
                        Marshal.ThrowExceptionForHR(dialog.SetFolder(initial));
                    }
                    // An HWND owned by Unity's different thread can synchronously message that
                    // thread. This worker's native modal loop is deliberately unowned.
                    int shown = dialog.Show(IntPtr.Zero);
                    if (shown == unchecked((int)0x800704c7)) { canceled = true; return; }
                    Marshal.ThrowExceptionForHR(shown);
                    Marshal.ThrowExceptionForHR(dialog.GetResult(out item));
                    Marshal.ThrowExceptionForHR(item.GetDisplayName(0x80058000, out IntPtr nativePath));
                    string candidate;
                    try { candidate = Marshal.PtrToStringUni(nativePath); }
                    finally { Marshal.FreeCoTaskMem(nativePath); }
                    if (!ValidateSelection(candidate, out selected, out problem)) selected = null;
                }
                catch (Exception ex) { problem = "Could not open the audio file chooser: " + ex.Message + ". Close this message and choose Browse again."; }
                finally
                {
                    Release(item); Release(initial); Release(dialog);
                    if (initialized >= 0) CoUninitialize();
                    completion.TrySetResult(new FilePickerResult { Path = selected, Error = problem, Canceled = canceled });
                }
            }) { IsBackground = true, Name = "RingToneMeNow open audio chooser" };
            try { thread.SetApartmentState(ApartmentState.STA); thread.Start(); }
            catch (Exception ex) { completion.TrySetResult(new FilePickerResult { Error = "Could not start the audio file chooser: " + ex.Message + ". Close this message and choose Browse again." }); }
            return completion.Task;
        }

        internal static string InitialDirectory(string initialPath)
        {
            if (!string.IsNullOrWhiteSpace(initialPath))
            {
                try
                {
                    string full = Path.GetFullPath(initialPath.Trim().Trim('"'));
                    if (Directory.Exists(full)) return full;
                    if (File.Exists(full)) return Path.GetDirectoryName(full);
                }
                catch (ArgumentException) { }
                catch (NotSupportedException) { }
                catch (IOException) { }
            }
            foreach (var folder in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.UserProfile })
            {
                string candidate = Environment.GetFolderPath(folder);
                if (!string.IsNullOrEmpty(candidate) && Directory.Exists(candidate)) return candidate;
            }
            return null;
        }

        internal static bool ValidateSelection(string selection, out string path, out string error)
        {
            path = null; error = null;
            if (string.IsNullOrWhiteSpace(selection)) { error = "Choose an MP3, WAV or MP4 audio file."; return false; }
            try
            {
                string full = Path.GetFullPath(selection.Trim().Trim('"'));
                if (Directory.Exists(full)) { error = "That is a folder. Open it and choose an MP3, WAV or MP4 file inside it."; return false; }
                if (!File.Exists(full)) { error = "The selected audio file no longer exists. Choose another file."; return false; }
                string extension = Path.GetExtension(full).ToLowerInvariant();
                if (extension != ".mp3" && extension != ".wav" && extension != ".mp4" && extension != ".m4v")
                { error = "Choose a supported MP3, WAV or MP4 file."; return false; }
                path = full; return true;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is IOException)
            { error = "The selected file path is invalid. Choose an audio file again."; return false; }
        }

        private static void Release(object value)
        {
            if (value == null || !Marshal.IsComObject(value)) return;
            try { Marshal.ReleaseComObject(value); } catch { }
        }

        private static void ApplyFilters(IFileDialog dialog, FilterSpec[] filters)
        {
            // Use the ABI's two-pointer COMDLG_FILTERSPEC layout directly. This avoids
            // COM array-of-strings marshalling differences between Unity Mono and .NET.
            IntPtr native = Marshal.AllocCoTaskMem(filters.Length * 2 * IntPtr.Size);
            var strings = new IntPtr[filters.Length * 2];
            try
            {
                for (int index = 0; index < filters.Length; index++)
                {
                    strings[index * 2] = Marshal.StringToCoTaskMemUni(filters[index].Name);
                    strings[index * 2 + 1] = Marshal.StringToCoTaskMemUni(filters[index].Pattern);
                    Marshal.WriteIntPtr(native, index * 2 * IntPtr.Size, strings[index * 2]);
                    Marshal.WriteIntPtr(native, (index * 2 + 1) * IntPtr.Size, strings[index * 2 + 1]);
                }
                Marshal.ThrowExceptionForHR(dialog.SetFileTypes((uint)filters.Length, native));
            }
            finally
            {
                foreach (IntPtr value in strings) if (value != IntPtr.Zero) Marshal.FreeCoTaskMem(value);
                Marshal.FreeCoTaskMem(native);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FilterSpec
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string Name;
            [MarshalAs(UnmanagedType.LPWStr)] public string Pattern;
            public FilterSpec(string name, string pattern) { Name = name; Pattern = pattern; }
        }
        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint flags);
        [DllImport("ole32.dll")] private static extern void CoUninitialize();
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid id, out IShellItem item);
        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] private class FileOpenDialog { }
        [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            [PreserveSig] int SetFileTypes(uint count, IntPtr filters);
            [PreserveSig] int SetFileTypeIndex(uint index);
            [PreserveSig] int GetFileTypeIndex(out uint index);
            [PreserveSig] int Advise(IntPtr events, out uint cookie);
            [PreserveSig] int Unadvise(uint cookie);
            [PreserveSig] int SetOptions(uint options);
            [PreserveSig] int GetOptions(out uint options);
            [PreserveSig] int SetDefaultFolder(IShellItem item);
            [PreserveSig] int SetFolder(IShellItem item);
            [PreserveSig] int GetFolder(out IShellItem item);
            [PreserveSig] int GetCurrentSelection(out IShellItem item);
            [PreserveSig] int SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            [PreserveSig] int GetFileName(out IntPtr name);
            [PreserveSig] int SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            [PreserveSig] int SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            [PreserveSig] int SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            [PreserveSig] int GetResult(out IShellItem item);
            [PreserveSig] int AddPlace(IShellItem item, int placement);
            [PreserveSig] int SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            [PreserveSig] int Close(int result);
            [PreserveSig] int SetClientGuid(ref Guid id);
            [PreserveSig] int ClearClientData();
            [PreserveSig] int SetFilter(IntPtr filter);
        }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr bind, ref Guid handler, ref Guid id, out IntPtr result);
            [PreserveSig] int GetParent(out IShellItem parent);
            [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
            [PreserveSig] int GetAttributes(uint mask, out uint attributes);
            [PreserveSig] int Compare(IShellItem other, uint hint, out int order);
        }
    }
}


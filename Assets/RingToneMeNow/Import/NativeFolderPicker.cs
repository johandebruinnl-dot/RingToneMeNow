using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace RingToneMeNow.Import
{
    public sealed class FolderPickerResult
    {
        public string Path;
        public string Error;
        public bool Canceled;
        public bool Success => !string.IsNullOrEmpty(Path) && Error == null;
    }

    public static class NativeFolderPicker
    {
        public static bool TryChoose(string initialFolder, out string selected, out string error)
        {
            var result = OpenAsync(initialFolder).GetAwaiter().GetResult();
            selected = result.Path; error = result.Error;
            return result.Success;
        }

        /// <summary>Await/poll from production UI to keep Unity responsive during the native dialog.</summary>
        public static Task<FolderPickerResult> OpenAsync(string initialFolder = null)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                return Task.FromResult(new FolderPickerResult { Error = "The native folder chooser is currently available on Windows. Enter a full path instead." });
            var completion = new TaskCompletionSource<FolderPickerResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() => {
                string result = null, problem = null;
                bool canceled = false;
                IFileDialog dialog = null; IShellItem initial = null, item = null;
                int initialized = CoInitializeEx(IntPtr.Zero, 2);
                try
                {
                    Marshal.ThrowExceptionForHR(initialized);
                    dialog = (IFileDialog)new FileOpenDialog();
                    Marshal.ThrowExceptionForHR(dialog.SetOptions(0x20 | 0x40 | 0x800 | 0x02000000)); // folders, filesystem, existing, no recent entry
                    dialog.SetTitle("Choose the folder for WAV and MP3 exports");
                    dialog.SetOkButtonLabel("Use this export folder");
                    if (Directory.Exists(initialFolder))
                    {
                        Guid id = typeof(IShellItem).GUID;
                        if (SHCreateItemFromParsingName(initialFolder, IntPtr.Zero, ref id, out initial) >= 0) dialog.SetFolder(initial);
                    }
                    int shown = dialog.Show(IntPtr.Zero);
                    if (shown == unchecked((int)0x800704c7)) { canceled = true; return; }
                    Marshal.ThrowExceptionForHR(shown);
                    Marshal.ThrowExceptionForHR(dialog.GetResult(out item));
                    Marshal.ThrowExceptionForHR(item.GetDisplayName(0x80058000, out IntPtr name));
                    try { result = Marshal.PtrToStringUni(name); } finally { Marshal.FreeCoTaskMem(name); }
                }
                catch (Exception ex) { problem = "Could not choose an export folder: " + ex.Message + ". You can enter the full path instead."; }
                finally
                {
                    Release(item); Release(initial); Release(dialog);
                    if (initialized >= 0) CoUninitialize();
                    completion.TrySetResult(new FolderPickerResult { Path = result, Error = problem, Canceled = canceled });
                }
            }) { IsBackground = true, Name = "RingToneMeNow export folder chooser" };
            try { thread.SetApartmentState(ApartmentState.STA); thread.Start(); }
            catch (Exception ex) { completion.TrySetResult(new FolderPickerResult { Error = "Could not start the export folder chooser: " + ex.Message }); }
            return completion.Task;
        }
        static void Release(object value)
        {
            if (value == null || !Marshal.IsComObject(value)) return;
            try { Marshal.ReleaseComObject(value); } catch { }
        }
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint flags);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid id, out IShellItem item);
        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class FileOpenDialog { }
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            [PreserveSig] int SetFileTypes(uint count, IntPtr types);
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
        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr bind, ref Guid handler, ref Guid id, out IntPtr result);
            [PreserveSig] int GetParent(out IShellItem parent);
            [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
            [PreserveSig] int GetAttributes(uint mask, out uint attributes);
            [PreserveSig] int Compare(IShellItem other, uint hint, out int order);
        }
    }
}

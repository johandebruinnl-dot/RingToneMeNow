Run the noninteractive checks with:

```powershell
dotnet run --project Tests/PickerTests -- D:\RingToneMeNow
```

The default suite validates host availability, Desktop starting-folder policy, Unicode paths, folder/file distinction, missing files and supported extensions. It also tests the app's `AudioFilePathInput.Resolve` helper: pasted export folders explain the mistake and point to Browse, full quoted filenames resolve correctly, unavailable/unsupported sources give useful errors, and validation preserves existing file bytes/timestamps without creating an output. Its one-byte fixtures establish chooser/path handling, not decoding support. No dialog, live app or audio endpoint is opened. Results are written to `TestResults/PickerValidation/report.json`.

The explicit `--interactive` mode opens a separate native Windows file chooser and prints its selected path or cancellation/error result:

```powershell
dotnet run --project Tests/PickerTests -- --interactive C:\Users\admin\Desktop
```

Exit 0 means a supported existing file was selected; 2 means cancellation without error; 1 means a failure. Actual Unity Mono chooser integration should also be qualified in the separately staged test build. The installed user app is not used by this runner.

The implementation uses Microsoft's [Common Item Dialog](https://learn.microsoft.com/en-us/windows/win32/shell/common-file-dialog), [file-type filters](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifiledialog-setfiletypes), and explicit [SetFolder](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifiledialog-setfolder) to avoid reopening a stale test/export location. The native modal loop runs on its own STA thread after COM initialization with an unowned window (`Show(IntPtr.Zero)`). Production UI polls/awaits `OpenAsync`; it must not block Unity's main thread while a worker-owned dialog synchronously messages that thread's HWND. File filters use the native two-pointer layout directly to avoid runtime-specific COM array/string marshalling. The synchronous compatibility wrapper is intended for isolated test/legacy callers.

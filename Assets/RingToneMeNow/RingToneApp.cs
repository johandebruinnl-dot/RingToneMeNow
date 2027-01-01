using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using RingToneMeNow.Core;
using RingToneMeNow.Import;
using RingToneMeNow.Capture;
using RingToneMeNow.Storage;
using UnityEngine;

namespace RingToneMeNow
{
    // The UI is deliberately separate from the sample-domain analysis and rendering code.
    public sealed class RingToneApp : MonoBehaviour
    {
        static readonly Color Background = new Color32(10, 15, 25, 255);
        static readonly Color Panel = new Color32(20, 29, 44, 255);
        static readonly Color Muted = new Color32(151, 169, 190, 255);
        static readonly Color Accent = new Color32(112, 236, 197, 255);
        static readonly Color Ink = new Color32(231, 239, 249, 255);
        LocalAudioImporter importer;
        AudioSource source;
        AudioData audio;
        AnalysisResult analysis;
        AudioClip preview;
        AudioClip recordingReviewClip;
        AudioClip encodedPreview;
        SystemPlaybackCapture capture;
        AudioData pendingRecording;
        string captureDevice = "Default Windows playback output", recordingName;
        bool recordingActive;
        readonly int[] captureLimits = { 60, 300, 600 };
        readonly string[] captureLimitNames = { "1 min", "5 min", "10 min" };
        int captureLimitIndex = 1;
        string recordingStopMessage = "", fullSourcePath = "";
        ExportFolderPreference exportFolder;
        bool showExportSettings;
        string exportFolderInput = "";
        int exportFormatIndex;
        int recordingFormatIndex = 1;
        bool showRecordingSettings;
        readonly FullRecordingExportReferences fullRecordingExports = new FullRecordingExportReferences();
        string fullRecordingPath => fullRecordingExports.ForSource(pendingRecording ?? audio,
            pendingRecording != null ? fullSourcePath : loadedArchivePath);
        readonly string[] exportFormatNames = { "WAV", "MP3", "M4A", "M4R" };
        readonly string[] recordingFormatNames = { "WAV", "MP3", "M4A" };
        const int AacBitRateKbps = 192;
        bool savingSource;
        bool commandLineTest;
        string audioBrowseDirectory, pathInputProblem = "";
        bool choosingFile, choosingFolder;
        string isolatedUiDirectory, dataDirectory;
        string StateDirectory => isolatedUiDirectory ?? dataDirectory ?? Application.persistentDataPath;
        SessionHistory history;
        IReadOnlyList<SessionEntry> recentSessions;
        bool showHistory, showAudioInfo, quitAfterSave;
        Vector2 historyScroll;
        string loadedArchivePath = "", sourceDetails = "Windows playback capture: original stream bitrate is unknown.";
        float sessionSaveAt = -1;
        int mp3QualityIndex = 1;
        readonly int[] mp3Rates = { 128, 192, 320 };
        readonly string[] mp3QualityNames = { "Low / 128", "Medium / 192", "Best / 320" };
        Texture2D waveform;
        WaveformPeaks waveformPeaks;
        WaveformViewport waveformView;
        GUIStyle title, heading, body, small, button, field, number;
        int selected = -1, startFrame, endFrame;
        string fileName = "No file selected", status = "Ready to import a local file.", error = "", path = "";
        string startText = "0.000", endText = "0.000", lastExport = "";
        volatile string workMessage;
        volatile float workProgress;
        bool busy, crossfade = true, showPathInput, paused;
        CancellationTokenSource cancellation;
        Vector2 candidatesScroll;
        float volume = .8f;
        const double MaxSeconds = 29;
        enum WaveformDrag { None, Start, End, Move, NewRange }
        WaveformDrag waveformDrag;
        WaveformRange waveformDragOriginal;
        AudioData waveformDragAudio;
        int waveformDragControl, waveformDragPointer;
        bool waveformDragChanged, waveformResumeAfterDrag, waveformFinishRequested;
        bool waveformNewRange;

        void Start()
        {
            Application.targetFrameRate = 60;
            importer = gameObject.AddComponent<LocalAudioImporter>();
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            var args = Environment.GetCommandLineArgs();
            commandLineTest = UpdateSmoke.IsCommandLineTest(args) || Array.IndexOf(args, "--rtmn-file-picker-test") >= 0 || Array.IndexOf(args, "--rtmn-installed-picker-probe") >= 0 || Array.IndexOf(args, "--rtmn-full-recording-test") >= 0 || Array.IndexOf(args, "--rtmn-save-full-source") >= 0 || Array.IndexOf(args, "--rtmn-aac-test") >= 0;
            int aacTest = Array.IndexOf(args, "--rtmn-aac-test");
            if (aacTest >= 0 && aacTest + 1 < args.Length)
            { StartCoroutine(AacReleaseSmoke.Run(importer, args[aacTest + 1])); return; }
            int preservationTest = Array.IndexOf(args, "--rtmn-import-preservation-test");
            if (preservationTest >= 0 && preservationTest + 1 < args.Length)
            {
                string directory = Path.GetFullPath(args[preservationTest + 1]);
                isolatedUiDirectory = Path.Combine(directory, "state-" + Guid.NewGuid().ToString("N"));
                history = new SessionHistory(Path.Combine(StateDirectory, "Sessions"));
                exportFolder = new ExportFolderPreference(Path.Combine(StateDirectory, "export-folder.txt"), Path.Combine(StateDirectory, "Exports"));
                StartCoroutine(ImportPreservationSmoke.Run(this, directory)); return;
            }
            int recordingTest = Array.IndexOf(args, "--rtmn-full-recording-test");
            if (recordingTest >= 0 && recordingTest + 1 < args.Length)
            { StartCoroutine(RecordingReleaseSmoke.Run(importer, args[recordingTest + 1])); return; }
            int convertSource = Array.IndexOf(args, "--rtmn-save-full-source");
            if (convertSource >= 0 && convertSource + 4 < args.Length)
            { StartCoroutine(RecordingReleaseSmoke.ConvertSavedSource(importer, args[convertSource + 1], args[convertSource + 2], int.Parse(args[convertSource + 3]), args[convertSource + 4])); return; }
            int installedPickerProbe = Array.IndexOf(args, "--rtmn-installed-picker-probe");
            if (installedPickerProbe >= 0 && installedPickerProbe + 2 < args.Length)
            { FilePickerSmoke.ProbeInstalledPicker(args[installedPickerProbe + 1], args[installedPickerProbe + 2]); return; }
            int filePickerSmoke = Array.IndexOf(args, "--rtmn-file-picker-test");
            if (filePickerSmoke >= 0 && filePickerSmoke + 2 < args.Length)
            { StartCoroutine(FilePickerSmoke.Run(importer, args[filePickerSmoke + 1], args[filePickerSmoke + 2])); return; }
            int updateSmoke = Array.IndexOf(args, "--rtmn-update-smoke");
            if (updateSmoke >= 0 && updateSmoke + 1 < args.Length)
            { StartCoroutine(UpdateSmoke.Run(importer, args[updateSmoke + 1], Array.IndexOf(args, "--open-folder") >= 0)); return; }
            int folderSmoke = Array.IndexOf(args, "--rtmn-folder-picker-test");
            if (folderSmoke >= 0 && folderSmoke + 2 < args.Length)
            { UpdateSmoke.ChooseFolderTest(args[folderSmoke + 1], args[folderSmoke + 2]); return; }
            int smoke = Array.IndexOf(args, "--rtmn-smoke");
            if (smoke >= 0 && smoke + 1 < args.Length)
            {
                StartCoroutine(PlayerSmoke.Run(importer, args[smoke + 1]));
                return;
            }
            int captureSmoke = Array.IndexOf(args, "--rtmn-capture-smoke");
            if (captureSmoke >= 0 && captureSmoke + 3 < args.Length)
            {
                StartCoroutine(CaptureSmoke.Run(importer, args[captureSmoke + 1], args[captureSmoke + 2], args[captureSmoke + 3]));
                return;
            }
            int uiTest = Array.IndexOf(args, "--rtmn-ui-test-state");
            if (uiTest >= 0 && uiTest + 1 < args.Length) isolatedUiDirectory = Path.GetFullPath(args[uiTest + 1]);
            int dataLocation = Array.IndexOf(args, "--data-directory");
            if (dataLocation >= 0)
            {
                try
                {
                    if (dataLocation + 1 >= args.Length || !Path.IsPathFullyQualified(args[dataLocation + 1]))
                        throw new ArgumentException("The data directory must be a complete folder path.");
                    dataDirectory = Path.GetFullPath(args[dataLocation + 1]);
                }
                catch (Exception ex) { error = "Could not use the requested data directory: " + ex.Message; }
            }
            history = dataDirectory != null && isolatedUiDirectory == null
                ? new SessionHistory(Path.Combine(StateDirectory, "Sessions"), Application.persistentDataPath, dataDirectory)
                : new SessionHistory(Path.Combine(StateDirectory, "Sessions"));
            mp3QualityIndex = isolatedUiDirectory == null ? Mathf.Clamp(PlayerPrefs.GetInt("Mp3Quality", 1), 0, 2) : 1;
            recordingFormatIndex = isolatedUiDirectory == null ? Mathf.Clamp(PlayerPrefs.GetInt("FullRecordingFormat", 1), 0, recordingFormatNames.Length - 1) : 1;
            Application.wantsToQuit += CanQuit;
            audioBrowseDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            try { exportFolder = new ExportFolderPreference(Path.Combine(StateDirectory, "export-folder.txt"), Path.Combine(StateDirectory, "Exports")); }
            catch (Exception ex) { error = "Could not read export-folder settings: " + ex.Message; }
            int savedFullRecording = Array.IndexOf(args, "--full-recording-path");
            string requestedFullRecording = savedFullRecording >= 0 && savedFullRecording + 1 < args.Length && File.Exists(args[savedFullRecording + 1])
                ? Path.GetFullPath(args[savedFullRecording + 1]) : null;
            int restoreSession = Array.IndexOf(args, "--restore-session");
            if (restoreSession >= 0 && restoreSession + 1 < args.Length)
            {
                foreach (var saved in history.List())
                    if (string.Equals(Path.GetFullPath(saved.SessionPath), Path.GetFullPath(args[restoreSession + 1]), StringComparison.OrdinalIgnoreCase))
                    {
                        if (requestedFullRecording != null) fullRecordingExports.Remember(null, saved.SourcePath, requestedFullRecording);
                        StartCoroutine(RestoreSession(saved)); return;
                    }
                error = "The requested saved session was not found. Open Recent recordings / sessions to choose its saved source.";
            }
            int open = Array.IndexOf(args, "--import");
            if (open >= 0 && open + 1 < args.Length) StartCoroutine(Import(args[open + 1]));
        }

        void Update()
        {
            if (commandLineTest) return;
            if (recordingActive && (capture.ElapsedSeconds >= capture.LimitSeconds || !capture.IsRecording)) FinishRecording();
            if (sessionSaveAt >= 0 && Time.realtimeSinceStartup >= sessionSaveAt && !Blocked && waveformDrag == WaveformDrag.None) { sessionSaveAt = -1; PersistCurrentSession(); }
            if (quitAfterSave && !busy && !recordingActive) { quitAfterSave = false; Application.Quit(); }
            if (Input.GetKeyDown(KeyCode.Space) && !Blocked && waveformDrag == WaveformDrag.None && GUIUtility.keyboardControl == 0) TogglePlayback();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && waveformDrag != WaveformDrag.None)
            { waveformFinishRequested = true; waveformResumeAfterDrag = false; }
        }

        void OnDestroy()
        {
            cancellation?.Cancel();
            cancellation?.Dispose();
            Application.wantsToQuit -= CanQuit;
            capture?.Dispose();
            if (preview != null) Destroy(preview);
            if (recordingReviewClip != null) Destroy(recordingReviewClip);
            if (encodedPreview != null) Destroy(encodedPreview);
            if (waveform != null) Destroy(waveform);
        }

        void StopPreview() { source.Stop(); paused = false; }
        bool Blocked => busy || choosingFile || choosingFolder || showPathInput || showExportSettings || showHistory || showAudioInfo || showRecordingSettings || recordingActive || pendingRecording != null;

        bool CanQuit()
        {
            if (recordingActive) FinishRecording();
            if (savingSource) { quitAfterSave = true; status = "Finishing the full recording backup before closing."; return false; }
            PersistCurrentSession(); return true;
        }

        void PersistCurrentSession()
        {
            if (audio == null || analysis == null || string.IsNullOrEmpty(loadedArchivePath)) return;
            try { history.Save(audio, fileName, analysis, startFrame, endFrame, selected, crossfade, loadedArchivePath, sourceDetails); }
            catch (Exception ex) { error = "The full WAV remains saved, but session edits could not be saved: " + ex.Message; }
        }

        IEnumerator PreserveThenRecord()
        {
            yield return SaveFullSource(audio, fileName);
            if (!string.IsNullOrEmpty(loadedArchivePath)) BeginRecording();
        }

        void BeginRecording()
        {
            if (audio != null && string.IsNullOrEmpty(loadedArchivePath)) { StartCoroutine(PreserveThenRecord()); return; }
            PersistCurrentSession();
            StopPreview(); error = "";
            try
            {
                capture?.Dispose(); capture = new SystemPlaybackCapture(captureLimits[captureLimitIndex]); capture.Start();
                captureDevice = capture.DeviceName; recordingActive = true;
                status = "Recording all sound on the selected Windows output. It stops automatically at " + Clock(capture.LimitSeconds) + "; ringtone excerpts stay under 30 seconds.";
            }
            catch (Exception ex) { capture?.Dispose(); capture = null; error = ex.Message; }
        }

        void FinishRecording()
        {
            recordingActive = false;
            try
            {
                var recorded = capture.Stop();
                recordingStopMessage = capture.ReachedLimit ? "Recording stopped automatically at your selected " + Clock(capture.LimitSeconds) + " limit." : "Recording stopped. Your full source is separate from the ringtone excerpt.";
                if (!capture.HasSignal || recorded.Samples == null || recorded.Samples.Length == 0)
                {
                    error = "No playback was detected. Play audio through " + captureDevice + " and record again.";
                    status = "Recording stopped. No loop analysis was started.";
                    return;
                }
                pendingRecording = new AudioData(recorded.Samples, recorded.SampleRate, recorded.Channels);
                recordingName = "Playback " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
                recordingReviewClip = AudioClip.Create("Recorded computer playback", pendingRecording.FrameCount, pendingRecording.Channels, pendingRecording.SampleRate, false);
                if (!recordingReviewClip.SetData(pendingRecording.Samples, 0)) throw new InvalidOperationException("Could not prepare the recording for review.");
                status = recorded.Note;
                fullSourcePath = "";
                StartCoroutine(SaveFullSource(pendingRecording, recordingName));
            }
            catch (Exception ex)
            {
                error = "Playback recording failed: " + ex.Message; pendingRecording = null;
                if (recordingReviewClip != null) Destroy(recordingReviewClip); recordingReviewClip = null;
            }
            finally { capture?.Dispose(); capture = null; }
        }

        void CloseRecordingReview(bool analyze)
        {
            var recording = pendingRecording; string saved = fullSourcePath; pendingRecording = null; StopPreview();
            source.clip = preview; source.loop = true;
            if (recordingReviewClip != null) Destroy(recordingReviewClip); recordingReviewClip = null;
            if (analyze) StartCoroutine(Analyze(recording, recordingName, saved, "Windows WASAPI output mix · decoded PCM. Original stream codec and bitrate are unknown."));
            else { fullSourcePath = loadedArchivePath; status = "Review closed. The completed recording remains in Recent recordings / sessions."; }
        }

        IEnumerator Import(string chosenPath)
        {
            try { chosenPath = AudioFilePathInput.Resolve(chosenPath); }
            catch (Exception ex) { error = ex.Message; yield break; }
            if (audio != null && string.IsNullOrEmpty(loadedArchivePath))
            { yield return SaveFullSource(audio, fileName); if (string.IsNullOrEmpty(loadedArchivePath)) yield break; }
            PersistCurrentSession();
            busy = true; error = ""; StopPreview(); workProgress = 0; workMessage = "Opening file...";
            ImportedAudio decoded = null;
            string problem = null;
            yield return importer.Import(chosenPath, value => decoded = value, value => problem = value,
                progress => { workProgress = progress.Fraction * .7f; workMessage = progress.Message; });
            if (decoded == null)
            {
                busy = false; error = problem ?? "Import did not produce readable audio.";
                status = "Import stopped. Your previous selection is still available.";
                yield break;
            }
            var imported = new AudioData(decoded.Samples, decoded.SampleRate, decoded.Channels);
            string archived = null;
            yield return SaveFullSource(imported, decoded.Name, saved => archived = saved);
            if (archived == null)
            {
                status = "Import stopped because its full source could not be preserved. Your previous source and selection are still available.";
                yield break;
            }
            yield return Analyze(imported, decoded.Name, archived, SourceAudioInfoReader.Read(chosenPath).Details);
        }

        IEnumerator Analyze(AudioData nextAudio, string name, string archivePath = null, string details = null)
        {
            busy = true; error = ""; StopPreview();
            cancellation?.Dispose();
            cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            var task = Task.Run(() => LoopAnalyzer.Analyze(nextAudio, null,
                (fraction, message) => { workProgress = .7f + .3f * fraction; workMessage = message; }, token), token);
            while (!task.IsCompleted) yield return null;
            busy = false;
            if (task.IsCanceled) { fullSourcePath = loadedArchivePath; status = "Analysis canceled. Saved recordings remain in Recent recordings / sessions."; yield break; }
            if (task.IsFaulted) { fullSourcePath = loadedArchivePath; error = task.Exception.GetBaseException().Message; yield break; }
            audio = nextAudio; fileName = name; analysis = task.Result; selected = -1;
            loadedArchivePath = archivePath; fullSourcePath = archivePath;
            sourceDetails = details ?? "Decoded audio · original compressed-stream bitrate unknown.";
            CreateWaveform();
            if (analysis.Candidates.Count > 0) Select(0);
            else
            {
                // An editable range is a manual fallback, never an automatically ranked idea.
                startFrame = 0; endFrame = Math.Min(audio.FrameCount, (int)(8 * audio.SampleRate));
                UpdateSelection();
            }
            status = "Audio loaded successfully. " + analysis.Summary;
            PersistCurrentSession();
            Debug.Log("RINGTONE_ANALYSIS " + name + " | " + analysis.Summary);
        }

        IEnumerator AnalyzeSelection()
        {
            if (audio == null || endFrame <= startFrame || Blocked) yield break;
            PersistCurrentSession();
            var analyzedAudio = audio;
            int first = startFrame, last = endFrame;
            busy = true; error = ""; StopPreview(); workProgress = 0;
            workMessage = "Finding loops only inside " + Seconds(first).ToString("F3") + "–" + Seconds(last).ToString("F3") + " seconds...";
            cancellation?.Dispose(); cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            var task = Task.Run(() => LoopAnalyzer.AnalyzeRange(analyzedAudio, first, last, null,
                (fraction, message) => { workProgress = fraction; workMessage = message; }, token), token);
            while (!task.IsCompleted) yield return null;
            busy = false;
            if (task.IsCanceled) { status = "Selection search canceled. Your range and previous ideas are still available."; yield break; }
            if (task.IsFaulted) { error = "Could not search this selection: " + task.Exception.GetBaseException().Message; yield break; }
            if (!ReferenceEquals(audio, analyzedAudio)) yield break;
            analysis = task.Result; selected = -1; candidatesScroll = Vector2.zero;
            if (analysis.Candidates.Count > 0) { Select(0); SetWaveformView(WaveformViewport.FitSelection(first, last, audio.FrameCount)); }
            // An unsuccessful search must leave the manually chosen range available to audition.
            status = analysis.Summary;
            PersistCurrentSession();
            Debug.Log("RINGTONE_RANGE_ANALYSIS " + first + " " + last + " | " + analysis.Candidates.Count + " | " + analysis.Summary);
        }

        void Select(int index)
        {
            selected = index;
            var candidate = analysis.Candidates[index];
            startFrame = candidate.StartFrame; endFrame = candidate.EndFrame;
            UpdateSelection();
            if (waveformView.LengthFrames > 0 && (startFrame < waveformView.StartFrame || endFrame > waveformView.EndFrame))
                SetWaveformView(WaveformViewport.FitSelection(startFrame, endFrame, audio.FrameCount));
        }

        void UpdateSelection()
        {
            if (audio == null || endFrame <= startFrame) return;
            bool resume = source.isPlaying;
            source.Stop();
            paused = false;
            if (encodedPreview != null) { Destroy(encodedPreview); encodedPreview = null; }
            if (preview != null) Destroy(preview);
            var rendered = LoopRenderer.Render(audio, startFrame, endFrame, crossfade ? .012 : 0);
            preview = AudioClip.Create("Loop preview", rendered.FrameCount, rendered.Channels, rendered.SampleRate, false);
            if (!preview.SetData(rendered.Samples, 0)) { error = "Could not create preview audio."; return; }
            source.clip = preview;
            source.volume = volume;
            source.loop = true;
            if (resume) source.Play();
            startText = Seconds(startFrame).ToString("F6", CultureInfo.InvariantCulture);
            endText = Seconds(endFrame).ToString("F6", CultureInfo.InvariantCulture);
            sessionSaveAt = Time.realtimeSinceStartup + .5f;
        }

        double Seconds(int frame) => audio == null ? 0 : (double)frame / audio.SampleRate;

        double SelectionOutputSeconds
        {
            get
            {
                if (audio == null || endFrame <= startFrame) return 0;
                int length = endFrame - startFrame;
                int overlap = crossfade ? Math.Min((int)Math.Round(.012 * audio.SampleRate), length / 4) : 0;
                return (double)(length - overlap) / audio.SampleRate;
            }
        }

        void ApplyWaveformRange(WaveformRange range)
        {
            if (range.StartFrame == startFrame && range.EndFrame == endFrame) return;
            startFrame = range.StartFrame; endFrame = range.EndFrame; selected = -1;
            waveformDragChanged = true;
            startText = Seconds(startFrame).ToString("F6", CultureInfo.InvariantCulture);
            endText = Seconds(endFrame).ToString("F6", CultureInfo.InvariantCulture);
            status = "Manual range: " + startText + " to " + endText + " seconds. Release to use this loop.";
        }

        void FinishWaveformDrag(bool allowResume)
        {
            if (waveformDrag == WaveformDrag.None) return;
            bool sameSource = ReferenceEquals(audio, waveformDragAudio);
            bool changed = waveformDragChanged && sameSource;
            bool resume = allowResume && waveformResumeAfterDrag && sameSource && !Blocked && Application.isFocused;
            if (GUIUtility.hotControl == waveformDragControl) GUIUtility.hotControl = 0;
            waveformDrag = WaveformDrag.None; waveformDragAudio = null;
            waveformDragControl = 0; waveformDragChanged = false;
            waveformResumeAfterDrag = false; waveformFinishRequested = false;
            // Rendering can allocate several megabytes. Rebuild once on release, not on every mouse pixel.
            if (changed)
            {
                UpdateSelection();
                status = "Manual range selected: " + startText + " to " + endText + " seconds. Drag either edge to trim, or the highlight to move it.";
                Debug.Log("RINGTONE_WAVEFORM_SELECTION " + startFrame + " " + endFrame);
            }
            if (resume && preview != null) source.Play();
        }

        void HandleWaveformInput(Rect wave)
        {
            int control = GUIUtility.GetControlID(0x524D4E57, FocusType.Passive, wave);
            var input = Event.current;
            if (waveformDrag != WaveformDrag.None && (waveformFinishRequested || Blocked ||
                !ReferenceEquals(audio, waveformDragAudio) || GUIUtility.hotControl != waveformDragControl))
                FinishWaveformDrag(false);
            if (audio == null || waveform == null || Blocked) return;

            EventType kind = input.GetTypeForControl(control);
            if (kind == EventType.ScrollWheel && waveformDrag == WaveformDrag.None && wave.Contains(input.mousePosition))
            {
                if (input.shift)
                    SetWaveformView(waveformView.Pan((long)Math.Round(input.delta.y * waveformView.LengthFrames * .08), audio.FrameCount));
                else
                    SetWaveformView(waveformView.Zoom(waveformView.FrameAt(input.mousePosition.x, wave.x, wave.width),
                        Math.Pow(1.35, -input.delta.y), audio.FrameCount));
                input.Use(); return;
            }
            if (kind == EventType.MouseDown && input.button == 0)
            {
                var mouse = input.mousePosition;
                float left = (float)waveformView.XAt(startFrame, wave.x, wave.width);
                float right = (float)waveformView.XAt(endFrame, wave.x, wave.width);
                // Keep the grip target usable in both the small and maximized window.
                float radius = 10 / Mathf.Max(.01f, Mathf.Abs(GUI.matrix.m00));
                bool verticalHit = mouse.y >= wave.yMin && mouse.y <= wave.yMax;
                bool nearStart = verticalHit && startFrame >= waveformView.StartFrame && startFrame <= waveformView.EndFrame && Mathf.Abs(mouse.x - left) <= radius;
                bool nearEnd = verticalHit && endFrame >= waveformView.StartFrame && endFrame <= waveformView.EndFrame && Mathf.Abs(mouse.x - right) <= radius;
                if (!wave.Contains(mouse) && !nearStart && !nearEnd) return;
                if (waveformNewRange || input.control)
                { waveformDrag = WaveformDrag.NewRange; waveformNewRange = false; }
                else if (nearStart && nearEnd)
                {
                    // Tiny ranges may have overlapping grips: the upper grip is Start, the lower is End.
                    if (mouse.y < wave.center.y - wave.height * .15f) waveformDrag = WaveformDrag.Start;
                    else if (mouse.y > wave.center.y + wave.height * .15f) waveformDrag = WaveformDrag.End;
                    else waveformDrag = Mathf.Abs(mouse.x - left) <= Mathf.Abs(mouse.x - right) ? WaveformDrag.Start : WaveformDrag.End;
                }
                else if (nearStart) waveformDrag = WaveformDrag.Start;
                else if (nearEnd) waveformDrag = WaveformDrag.End;
                else waveformDrag = mouse.x > left && mouse.x < right ? WaveformDrag.Move : WaveformDrag.NewRange;

                waveformDragOriginal = new WaveformRange(startFrame, endFrame);
                waveformDragPointer = waveformView.FrameAt(mouse.x, wave.x, wave.width);
                waveformDragAudio = audio; waveformDragControl = control;
                waveformDragChanged = false; waveformFinishRequested = false;
                waveformResumeAfterDrag = source.isPlaying;
                source.Stop(); paused = false; error = "";
                GUIUtility.keyboardControl = 0; GUI.FocusControl(null);
                GUIUtility.hotControl = control;
                if (waveformDrag == WaveformDrag.NewRange)
                    ApplyWaveformRange(WaveformSelection.Create(waveformDragPointer, waveformDragPointer, audio.FrameCount, audio.SampleRate));
                input.Use();
            }
            else if (waveformDrag != WaveformDrag.None && input.button == 0 && GUIUtility.hotControl == waveformDragControl &&
                (kind == EventType.MouseDrag || kind == EventType.MouseUp || input.rawType == EventType.MouseUp))
            {
                int pointer = waveformView.FrameAt(input.mousePosition.x, wave.x, wave.width);
                int delta = pointer - waveformDragPointer;
                WaveformRange range;
                switch (waveformDrag)
                {
                    case WaveformDrag.Start:
                        range = WaveformSelection.ResizeStart(waveformDragOriginal,
                            input.mousePosition.x <= wave.xMin ? waveformView.StartFrame : waveformDragOriginal.StartFrame + delta,
                            audio.FrameCount, audio.SampleRate); break;
                    case WaveformDrag.End:
                        range = WaveformSelection.ResizeEnd(waveformDragOriginal,
                            input.mousePosition.x >= wave.xMax ? waveformView.EndFrame : waveformDragOriginal.EndFrame + delta,
                            audio.FrameCount, audio.SampleRate); break;
                    case WaveformDrag.Move:
                        range = WaveformSelection.Move(waveformDragOriginal, delta, audio.FrameCount, audio.SampleRate); break;
                    default:
                        range = WaveformSelection.Create(waveformDragPointer, pointer, audio.FrameCount, audio.SampleRate); break;
                }
                ApplyWaveformRange(range);
                bool released = kind == EventType.MouseUp || input.rawType == EventType.MouseUp;
                if (released) FinishWaveformDrag(true);
                if (input.type != EventType.Used) input.Use();
            }
        }

        void DrawWaveformHandle(Rect wave, float x, bool start)
        {
            bool active = waveformDrag == (start ? WaveformDrag.Start : WaveformDrag.End);
            Color color = active ? Color.white : Accent;
            Box(new Rect(Mathf.Clamp(x - 1.5f, wave.xMin, wave.xMax - 3), wave.y, 3, wave.height), color);
            float capX = Mathf.Clamp(x - 7, wave.xMin, wave.xMax - 14);
            float capY = start ? wave.yMin : wave.yMax - 20;
            Box(new Rect(capX, capY, 14, 20), color);
            Box(new Rect(capX + 5, capY + 5, 1, 10), Background);
            Box(new Rect(capX + 8, capY + 5, 1, 10), Background);
        }

        void Adjust(double start, double end)
        {
            if (audio == null) return;
            double minimum = Math.Min(.25, audio.Duration);
            start = Math.Max(0, Math.Min(audio.Duration - minimum, start));
            end = Math.Max(start + minimum, Math.Min(Math.Min(audio.Duration, start + MaxSeconds), end));
            startFrame = (int)Math.Round(start * audio.SampleRate);
            endFrame = Math.Min(audio.FrameCount, (int)Math.Round(end * audio.SampleRate));
            selected = -1;
            UpdateSelection();
        }

        void TogglePlayback()
        {
            if (preview == null) return;
            if (source.isPlaying) { source.Pause(); paused = true; }
            else if (paused) { source.UnPause(); paused = false; }
            else source.Play();
        }

        void ChooseFile()
        {
            if (!choosingFile) StartCoroutine(BrowseAudio());
        }

        IEnumerator BrowseAudio()
        {
            string initial = audioBrowseDirectory;
            if (showPathInput && Directory.Exists(path.Trim().Trim('"'))) initial = path.Trim().Trim('"');
            choosingFile = true;
            var task = NativeFilePicker.OpenAsync(initial);
            while (!task.IsCompleted) yield return null;
            choosingFile = false;
            if (task.IsFaulted)
            { error = pathInputProblem = "Could not open Browse: " + task.Exception.GetBaseException().Message; showPathInput = true; yield break; }
            var result = task.Result;
            string chosen = result.Path, problem = result.Error;
            if (!string.IsNullOrEmpty(chosen))
            {
                path = chosen; audioBrowseDirectory = Path.GetDirectoryName(chosen);
                pathInputProblem = ""; error = ""; showPathInput = false;
                StartCoroutine(Import(chosen));
            }
            else if (!string.IsNullOrEmpty(problem))
            { error = problem; pathInputProblem = problem; showPathInput = true; }
            else status = "Open audio canceled. Your current recording and selected loop are unchanged.";
        }

        string ExportDirectory => exportFolder?.DirectoryPath ?? Path.Combine(StateDirectory, "Exports");
        string EncoderPath => Path.Combine(Application.streamingAssetsPath, "Encoder", "libmp3lame.dll");
        string RecordingDirectory => Path.Combine(StateDirectory, "Recordings");
        static string Clock(double seconds) => TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"mm\:ss");
        static string ConfidenceLabel(double value) => value >= .75 ? "high" : value >= .5 ? "moderate" : "low";

        IEnumerator SaveFullSource(AudioData data, string name, Action<string> saved = null)
        {
            busy = true; savingSource = true; error = "";
            workMessage = "Saving the complete recording as a WAV, before loop analysis. Keep the app open until this finishes.";
            workProgress = .1f;
            string directory = RecordingDirectory;
            var task = Task.Run(() => RecordingStore.Save(directory, name, data));
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted)
            {
                busy = false; savingSource = false;
                quitAfterSave = false;
                error = "Full source could not be saved: " + task.Exception.GetBaseException().Message + ". The audio remains in memory; use Save full source WAV to retry.";
                yield break;
            }
            fullSourcePath = task.Result;
            saved?.Invoke(fullSourcePath);
            if (ReferenceEquals(data, audio)) { loadedArchivePath = fullSourcePath; PersistCurrentSession(); }
            else
            {
                try { history.Save(data, name, new AnalysisResult { Summary = "Full source saved. Use Find loop ideas to analyze it.", Classification = "pending-analysis" },
                    0, Math.Min(data.FrameCount, data.SampleRate * 8), -1, crossfade, fullSourcePath,
                    ReferenceEquals(data, pendingRecording) ? "Windows WASAPI output PCM · original stream bitrate unknown." : "Imported audio · source details available after analysis."); }
                catch (Exception ex) { error = "Full WAV saved, but history could not be written: " + ex.Message; }
            }
            status = "Full source saved: " + fullSourcePath;
            Debug.Log("RINGTONE_SOURCE_SAVED " + fullSourcePath);
            if (ReferenceEquals(data, pendingRecording)) yield return SaveFullRecording(data, name);
            else { busy = false; savingSource = false; }
        }

        IEnumerator SaveFullRecording(AudioData data, string name, LoopFileFormat? formatOverride = null)
        {
            busy = true; savingSource = true; error = "";
            string directory = ExportDirectory, encoder = EncoderPath;
            string archivePath = ReferenceEquals(data, pendingRecording) ? fullSourcePath : loadedArchivePath;
            var format = formatOverride ?? (LoopFileFormat)recordingFormatIndex;
            int rate = format == LoopFileFormat.Mp3 ? mp3Rates[mp3QualityIndex] : AacBitRateKbps;
            workMessage = (formatOverride.HasValue ? "Converting the WHOLE " : "Saving the FULL ") + Clock(data.Duration) +
                (formatOverride.HasValue ? " file as " : " recording as ") + format.ToString().ToUpperInvariant() +
                (format == LoopFileFormat.Wav ? "" : " at " + rate + " kbps") +
                (format == LoopFileFormat.M4r ? ". The complete source must be at most 29 seconds; no loop crossfade is applied." : ". The ringtone's 29-second limit does not apply.");
            workProgress = .25f;
            var task = Task.Run(() => FullRecordingExport.Save(data, directory, name, format, encoder, rate));
            while (!task.IsCompleted) yield return null;
            busy = false; savingSource = false;
            if (task.IsFaulted)
            { quitAfterSave = false; error = "Full recording could not be saved to " + directory + ": " + task.Exception.GetBaseException().Message + ". The recovery WAV remains at " + fullSourcePath; yield break; }
            fullRecordingExports.Remember(data, archivePath, task.Result); lastExport = task.Result;
            status = "Saved " + (formatOverride.HasValue ? "WHOLE " : "FULL ") + format.ToString().ToUpperInvariant() +
                (formatOverride.HasValue ? " file: " : " recording: ") + task.Result;
            Debug.Log("RINGTONE_FULL_RECORDING_EXPORTED " + task.Result);
        }

        IEnumerator Export(bool allIdeas = false)
        {
            busy = true; savingSource = false; error = "";
            cancellation?.Dispose(); cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            string directory = ExportDirectory, encoder = EncoderPath, name = fileName;
            var format = (LoopFileFormat)exportFormatIndex;
            double fade = crossfade ? .012 : 0;
            int bitRate = format == LoopFileFormat.Mp3 ? mp3Rates[mp3QualityIndex] : AacBitRateKbps;
            int first = startFrame, last = endFrame, ideaNumber = selected + 1;
            var data = audio;
            workProgress = 0; workMessage = allIdeas ? "Preparing all loop ideas..." : "Saving " + format.ToString().ToUpperInvariant() + " to " + directory;
            if (allIdeas)
            {
                var ideas = analysis.Candidates;
                var task = Task.Run(() => LoopExportService.SaveAll(data, ideas, fade, directory, name, format, encoder,
                    (fraction, message) => { workProgress = fraction; workMessage = message; }, token, bitRate));
                while (!task.IsCompleted) yield return null;
                busy = false;
                if (task.IsFaulted) { error = "Could not export to " + directory + ": " + task.Exception.GetBaseException().Message + ". Choose a writable folder."; yield break; }
                var result = task.Result;
                status = "Saved " + result.Saved.Count + " of " + result.Requested + " " + format.ToString().ToUpperInvariant() + " ideas to " + result.Directory +
                    (result.SummaryPath != null ? " | Summary: " + result.SummaryPath : "") + (result.Canceled ? " (canceled; completed files remain saved)" : "");
                if (result.Failures.Count > 0 || result.SummaryError != null)
                    error = status + " | " + string.Join("; ", result.Failures) + (result.SummaryError == null ? "" : " | Summary failed: " + result.SummaryError);
                if (result.Saved.Count > 0) lastExport = result.Saved[result.Saved.Count - 1].Path;
            }
            else
            {
                var task = Task.Run(() => LoopExportService.Save(data, first, last, fade, directory, name, ideaNumber, format, encoder, bitRate));
                while (!task.IsCompleted) yield return null;
                busy = false;
                if (task.IsFaulted) { error = "Export failed in " + directory + ": " + task.Exception.GetBaseException().Message + ". Choose a writable folder and retry."; yield break; }
                var output = task.Result; lastExport = output.Path;
                status = "Saved " + format.ToString().ToUpperInvariant() + ": " + output.Path;
                try
                {
                    File.WriteAllText(Path.ChangeExtension(output.Path, ".json"), JsonUtility.ToJson(new ExportInfo {
                        source = name, sourceStartSeconds = Seconds(first), sourceEndSeconds = Seconds(last),
                        outputSeconds = output.DurationSeconds, sampleRate = output.OutputSampleRate, channels = output.OutputChannels,
                        crossfadeMilliseconds = crossfade ? 12 : 0, format = format.ToString().ToUpperInvariant(), version = "0.2.5"
                    }, true));
                }
                catch (Exception ex) { error = status + " | Audio is saved; edit notes could not be written: " + ex.Message; }
                Debug.Log("RINGTONE_EXPORTED " + output.Path);
            }
        }

        void OpenFolder(string directory)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var opened = WindowsFolders.OpenWithResult(directory);
                Debug.Log("RINGTONE_FOLDER_OPEN " + opened);
            }
            catch (Exception ex)
            {
                error = "Could not open folder: " + ex.Message + (string.IsNullOrEmpty(lastExport) ? "" : " | Last saved file: " + lastExport);
                Debug.LogWarning("RINGTONE_FOLDER_OPEN_FAILED " + ex);
            }
        }

        [Serializable] sealed class ExportInfo
        {
            public string source, format, version;
            public double sourceStartSeconds, sourceEndSeconds, outputSeconds;
            public int sampleRate, channels, crossfadeMilliseconds;
        }

        void CreateWaveform()
        {
            waveformPeaks = new WaveformPeaks(audio);
            waveformView = WaveformViewport.Full(audio.FrameCount);
            waveformNewRange = false;
            RebuildWaveform();
        }

        void SetWaveformView(WaveformViewport view)
        {
            if (view.StartFrame == waveformView.StartFrame && view.EndFrame == waveformView.EndFrame) return;
            waveformView = view;
            RebuildWaveform();
            Debug.Log("RINGTONE_WAVEFORM_VIEW " + view.StartFrame + " " + view.EndFrame);
        }

        void RebuildWaveform()
        {
            if (audio == null || waveformPeaks == null) return;
            const int width = 1000, height = 120;
            var pixels = new Color32[width * height];
            var color = new Color32(92, 163, 159, 255);
            if (waveformView.LengthFrames <= width)
            {
                // At maximum detail, connect the actual samples of every channel. Enlarging
                // the overview texture would hide the detail needed for a precise boundary.
                for (int ch = 0; ch < audio.Channels; ch++)
                {
                    int previousY = height / 2;
                    for (int x = 0; x < width; x++)
                    {
                        double frame = waveformView.StartFrame + (double)x * (waveformView.LengthFrames - 1) / (width - 1);
                        int first = (int)frame, next = Math.Min(waveformView.EndFrame - 1, first + 1);
                        float value = Mathf.Lerp(audio.Samples[first * audio.Channels + ch], audio.Samples[next * audio.Channels + ch], (float)(frame - first));
                        int y = Mathf.Clamp((int)Math.Round(height / 2.0 + value * 56), 2, height - 3);
                        int low = x == 0 ? y : Math.Min(y, previousY), high = x == 0 ? y : Math.Max(y, previousY);
                        for (int row = low; row <= high; row++) pixels[row * width + x] = color;
                        previousY = y;
                    }
                }
            }
            else for (int x = 0; x < width; x++)
            {
                int first = waveformView.StartFrame + (int)((long)x * waveformView.LengthFrames / width);
                int last = waveformView.StartFrame + (int)((long)(x + 1) * waveformView.LengthFrames / width);
                waveformPeaks.GetRange(first, Math.Max(first + 1, last), out float minimum, out float maximum);
                int low = Mathf.Clamp((int)Math.Floor(height / 2.0 + minimum * 56), 2, height - 3);
                int high = Mathf.Clamp((int)Math.Ceiling(height / 2.0 + maximum * 56), 2, height - 3);
                for (int y = low; y <= high; y++) pixels[y * width + x] = color;
            }
            if (waveform == null) waveform = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            waveform.SetPixels32(pixels); waveform.Apply();
        }

        void Styles()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { fontSize = 29, fontStyle = FontStyle.Bold, normal = { textColor = Ink } };
            heading = new GUIStyle(title) { fontSize = 19 };
            body = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, normal = { textColor = Ink } };
            small = new GUIStyle(body) { fontSize = 12, normal = { textColor = Muted } };
            number = new GUIStyle(body) { fontSize = 22, fontStyle = FontStyle.Bold };
            button = new GUIStyle(GUI.skin.button) { fontSize = 14, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(8, 8, 6, 6) };
            field = new GUIStyle(GUI.skin.textField) { fontSize = 14, padding = new RectOffset(9, 9, 8, 8) };
        }

        void Box(Rect rect, Color color)
        {
            var before = GUI.color; GUI.color = color; GUI.DrawTexture(rect, Texture2D.whiteTexture); GUI.color = before;
        }

        bool Button(Rect rect, string text, bool primary = false)
        {
            var before = GUI.backgroundColor; GUI.backgroundColor = primary ? Accent : new Color(.24f, .32f, .41f);
            bool result = GUI.Button(rect, text, button); GUI.backgroundColor = before; return result;
        }

        void Label(float x, float y, float w, float h, string text, GUIStyle style = null)
            => GUI.Label(new Rect(x, y, w, h), text, style ?? body);

        void OnGUI()
        {
            if (commandLineTest) return;
            Styles();
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 840f);
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1280 * scale) / 2, (Screen.height - 840 * scale) / 2), Quaternion.identity, new Vector3(scale, scale, 1));
            Box(new Rect(0, 0, 1280, 840), Background);
            Label(32, 24, 600, 42, "RingToneMeNow", title);
            Label(34, 68, 700, 24, "Find the phrase. Make it yours.", small);
            Label(970, 38, 278, 28, isolatedUiDirectory == null ? "LOCAL AUDIO  /  PREVIEW 0.2.5" : "PREVIEW 0.2.5 / ISOLATED TEST", small);
            Label(342, 66, 676, 38, "Exports: " + ExportDirectory, small);
            GUI.enabled = !Blocked;
            if (Button(new Rect(1032, 65, 216, 30), "Export folder settings")) { exportFolderInput = ExportDirectory; showExportSettings = true; }
            GUI.enabled = true;
            DrawImport(); DrawCandidates(); DrawWaveform(); DrawEditor();
            var color = string.IsNullOrEmpty(error) ? Muted : new Color(1, .58f, .5f);
            var before = GUI.color; GUI.color = color;
            Label(34, 800, 1212, 34, string.IsNullOrEmpty(error) ? status : error, small); GUI.color = before;
            if (busy) DrawProgress();
            else if (choosingFile || choosingFolder)
            {
                Box(new Rect(0, 0, 1280, 840), new Color(0, 0, 0, .65f));
                Box(new Rect(330, 300, 620, 150), Panel);
                Label(358, 328, 564, 80, choosingFile ? "Choose an audio FILE in the Windows Browse dialog, then click Open audio. Cancel there to keep your current recording." : "Choose the destination FOLDER in the Windows dialog. New WAV, MP3, M4A and M4R exports will be saved there.", body);
            }
            else if (showPathInput) DrawPathInput();
            else if (showExportSettings) DrawExportSettings();
            else if (showHistory) DrawHistory();
            else if (showAudioInfo) DrawAudioInfo();
            else if (showRecordingSettings) DrawRecordingSettings();
            else if (pendingRecording != null) DrawRecordingReview();
        }

        void DrawImport()
        {
            Box(new Rect(32, 112, 294, 406), Panel);
            Label(50, 130, 254, 25, "01   COMPUTER AUDIO", heading);
            Label(50, 162, 254, 20, "Windows playback output", body);
            Label(50, 188, 254, 21, captureDevice, small);
            GUI.enabled = !Blocked;
            if (Button(new Rect(50, 212, 254, 25), "Full recording: " + recordingFormatNames[recordingFormatIndex] + (recordingFormatIndex == 0 ? "" : " / " + (recordingFormatIndex == 1 ? mp3Rates[mp3QualityIndex] : AacBitRateKbps) + " kbps") + "...")) showRecordingSettings = true;
            Label(50, 239, 254, 20, "RECORDING LIMIT  /  AUTO-STOP", small);
            GUI.enabled = !Blocked;
            captureLimitIndex = GUI.SelectionGrid(new Rect(50, 263, 254, 29), captureLimitIndex, captureLimitNames, 3, button);
            GUI.enabled = recordingActive || !Blocked;
            if (Button(new Rect(50, 302, 254, 40), recordingActive ? "Stop & review recording" : "Start recording playback", true))
            { if (recordingActive) FinishRecording(); else BeginRecording(); }
            string recordingStatus = recordingActive ? (capture.HasSignal ? "Recording " : "Waiting for playback ") + Clock(capture.ElapsedSeconds) +
                "\n" + Clock(capture.LimitSeconds - capture.ElapsedSeconds) + " remaining · stops at " + Clock(capture.LimitSeconds) :
                "Stops after " + Clock(captureLimits[captureLimitIndex]) + ". Excerpts: max 29s.";
            Label(50, 351, 254, 40, recordingStatus, small);
            Box(new Rect(50, 398, 254, 4), new Color(.11f, .18f, .25f));
            if (recordingActive) Box(new Rect(50, 398, 254 * Mathf.Clamp01((float)capture.PeakLevel), 4), Accent);
            GUI.enabled = !Blocked;
            if (Button(new Rect(50, 415, 254, 36), "Open audio file... (Browse)")) ChooseFile();
            if (GUI.Button(new Rect(50, 458, 254, 20), "Enter a file path (optional)...", small)) { pathInputProblem = ""; showPathInput = true; }
            if (Button(new Rect(50, 482, 254, 27), "Recent recordings / sessions"))
            { PersistCurrentSession(); recentSessions = history.List(); showHistory = true; }
            GUI.enabled = true;
        }

        void DrawCandidates()
        {
            Box(new Rect(32, 534, 294, 248), Panel);
            Label(50, 552, 176, 27, "02   LOOP IDEAS", heading);
            int count = analysis == null ? 0 : analysis.Candidates.Count;
            GUI.enabled = !Blocked && count > 0;
            if (Button(new Rect(226, 552, 82, 28), "Save all")) StartCoroutine(Export(true));
            GUI.enabled = true;
            string scope = analysis?.RangeStartFrame.HasValue == true ? "Selection " + Seconds(analysis.RangeStartFrame.Value).ToString("F2") + "–" + Seconds(analysis.RangeEndFrame.Value).ToString("F2") + "s" : "Full recording";
            Label(50, 585, 252, 31, audio == null ? "Record or import music to begin." : scope + " · " + count + " ideas", small);
            if (count == 0)
                Label(50, 629, 250, 133, audio == null ? "For a clean music recording, pause spoken replies and other app sounds on this output." : analysis?.RangeStartFrame.HasValue == true ? analysis.Summary : "Drag on the waveform to select a range. Drag its handles to trim it, then play the loop to listen.", body);
            else
            {
                GUI.enabled = !Blocked;
                candidatesScroll = GUI.BeginScrollView(new Rect(44, 620, 270, 141), candidatesScroll, new Rect(0, 0, 248, count * 76));
                for (int i = 0; i < count; i++)
                {
                    var c = analysis.Candidates[i];
                    if (selected == i) Box(new Rect(0, i * 76, 246, 69), new Color(.12f, .29f, .29f));
                    string text = (c.IsTentative ? "TENTATIVE " : "IDEA ") + (i + 1).ToString("00") + "   " + c.Duration(audio.SampleRate).ToString("F1") + "s\n" +
                        Seconds(c.StartFrame).ToString("F1") + " – " + Seconds(c.EndFrame).ToString("F1") + "s  ·  " + (c.Beats > 0 ? c.Beats + " beats" : "texture") +
                        "\nMusical confidence: " + ConfidenceLabel(c.Confidence);
                    if (GUI.Button(new Rect(0, i * 76, 246, 69), text, button)) Select(i);
                }
                GUI.EndScrollView(); GUI.enabled = true;
            }
        }

        void DrawWaveform()
        {
            Box(new Rect(342, 112, 906, 254), Panel);
            Label(364, 130, 700, 25, fileName, heading);
            GUI.enabled = !Blocked && audio != null;
            if (Button(new Rect(1054, 130, 170, 27), "Audio info / quality")) showAudioInfo = true;
            GUI.enabled = true;
            Label(364, 163, 850, 22, audio == null ? "Your audio stays on this device." :
                audio.Duration.ToString("F1") + " seconds  ·  " + audio.SampleRate.ToString("N0") + " Hz  ·  " + audio.Channels + " channel(s)" +
                (analysis.TempoBpm > 0 ? "  ·  estimated " + analysis.TempoBpm.ToString("F1") + " BPM" : ""), small);
            var wave = new Rect(366, 199, 858, 94);
            Box(wave, new Color(.04f, .075f, .11f));
            HandleWaveformInput(wave);
            if (waveform == null) { Label(390, 237, 800, 30, "A small piece of your music. Ready to repeat.", small); return; }
            if (endFrame > startFrame)
            {
                float left = Mathf.Clamp((float)waveformView.XAt(startFrame, wave.x, wave.width), wave.xMin, wave.xMax);
                float right = Mathf.Clamp((float)waveformView.XAt(endFrame, wave.x, wave.width), wave.xMin, wave.xMax);
                if (right > left) Box(new Rect(left, wave.y, right - left, wave.height), new Color(.12f, .3f, .27f));
            }
            GUI.DrawTexture(wave, waveform);
            if (startFrame >= waveformView.StartFrame && startFrame <= waveformView.EndFrame)
                DrawWaveformHandle(wave, (float)waveformView.XAt(startFrame, wave.x, wave.width), true);
            if (endFrame >= waveformView.StartFrame && endFrame <= waveformView.EndFrame)
                DrawWaveformHandle(wave, (float)waveformView.XAt(endFrame, wave.x, wave.width), false);
            if (preview != null && source.isPlaying)
            {
                float current = startFrame + (endFrame - startFrame - preview.samples) + source.timeSamples;
                if (current >= waveformView.StartFrame && current < waveformView.EndFrame)
                    Box(new Rect((float)waveformView.XAt((int)current, wave.x, wave.width), wave.y, 2, wave.height), Accent);
            }
            string precision = waveformView.LengthFrames < audio.SampleRate / 10 ? "F6" : "F3";
            Label(366, 295, 160, 20, Seconds(waveformView.StartFrame).ToString(precision) + "s", small);
            Label(552, 295, 480, 20, "View " + (1000.0 * waveformView.LengthFrames / audio.SampleRate).ToString("0.###") + " ms  ·  " + ((double)audio.FrameCount / waveformView.LengthFrames).ToString("0.#") + "× zoom", small);
            Label(1100, 295, 130, 20, Seconds(waveformView.EndFrame).ToString(precision) + "s", small);
            GUI.enabled = !Blocked && waveformDrag == WaveformDrag.None;
            int anchor = waveformView.StartFrame + waveformView.LengthFrames / 2;
            if (Button(new Rect(366, 319, 44, 28), "−")) SetWaveformView(waveformView.Zoom(anchor, .5, audio.FrameCount));
            if (Button(new Rect(416, 319, 44, 28), "+")) SetWaveformView(waveformView.Zoom(anchor, 2, audio.FrameCount));
            if (Button(new Rect(470, 319, 126, 28), "Fit selection")) SetWaveformView(WaveformViewport.FitSelection(startFrame, endFrame, audio.FrameCount));
            if (Button(new Rect(606, 319, 88, 28), "Show all")) SetWaveformView(WaveformViewport.Full(audio.FrameCount));
            if (Button(new Rect(704, 319, 116, 28), waveformNewRange ? "Drag to select" : "New range", waveformNewRange)) waveformNewRange = !waveformNewRange;
            GUI.enabled = !Blocked && waveformDrag == WaveformDrag.None && waveformView.LengthFrames < audio.FrameCount;
            // Unity's scrollbar arrows step by ten units. A visible page of 100 makes
            // each arrow move 10% of the current view, including at sample-level zoom.
            double unitsPerFrame = 100.0 / waveformView.LengthFrames;
            float extent = (float)(audio.FrameCount * unitsPerFrame);
            float position = Mathf.Clamp((float)(waveformView.StartFrame * unitsPerFrame), 0, Math.Max(0, extent - 100));
            float pan = GUI.HorizontalScrollbar(new Rect(838, 323, 386, 20), position, 100, 0, extent);
            if (GUI.enabled && pan != position)
                SetWaveformView(waveformView.Pan((long)Math.Round((pan - (double)position) / unitsPerFrame), audio.FrameCount));
            GUI.enabled = true;
            Label(366, 347, 858, 19, waveformNewRange ? "Drag anywhere on the waveform to draw a new range." : "Wheel: zoom  ·  Shift + wheel / scrollbar: pan  ·  New range / Ctrl + drag: select  ·  Drag grips: trim", small);
        }

        void DrawEditor()
        {
            Box(new Rect(342, 382, 906, 400), Panel);
            Label(364, 398, 560, 29, "03   SHAPE YOUR LOOP", heading);
            GUI.enabled = audio != null && preview != null && !Blocked && waveformDrag == WaveformDrag.None;
            if (Button(new Rect(950, 398, 274, 29), "Find loops in selection", true)) StartCoroutine(AnalyzeSelection());
            GUI.enabled = true;
            string evidence = selected >= 0 ? (analysis.Candidates[selected].IsTentative ? "Tentative · " : "") +
                "Musical confidence " + ConfidenceLabel(analysis.Candidates[selected].Confidence) + " · seam " +
                (analysis.Candidates[selected].SeamScore >= .75 ? "smooth" : "may need smoothing") + ". " + analysis.Candidates[selected].Reason :
                preview != null ? "MANUAL RANGE · Drag either waveform edge to trim, the highlight to move, or empty space to select a new loop." : "Choose a loop idea to audition and fine-tune it.";
            Label(364, 432, 850, 28, evidence, small);
            bool ready = audio != null && preview != null && !Blocked && waveformDrag == WaveformDrag.None;
            GUI.enabled = ready;
            Label(364, 462, 145, 20, "START / SECONDS", small);
            Label(788, 462, 145, 20, "END / SECONDS", small);
            startText = GUI.TextField(new Rect(364, 484, 140, 37), startText, field);
            endText = GUI.TextField(new Rect(788, 484, 140, 37), endText, field);
            if (Button(new Rect(514, 484, 54, 37), "- .01")) Adjust(Seconds(startFrame) - .01, Seconds(endFrame));
            if (Button(new Rect(576, 484, 54, 37), "+ .01")) Adjust(Seconds(startFrame) + .01, Seconds(endFrame));
            if (Button(new Rect(938, 484, 54, 37), "- .01")) Adjust(Seconds(startFrame), Seconds(endFrame) - .01);
            if (Button(new Rect(1000, 484, 54, 37), "+ .01")) Adjust(Seconds(startFrame), Seconds(endFrame) + .01);
            if (Button(new Rect(1070, 484, 154, 37), "Apply times"))
            {
                if (double.TryParse(startText, NumberStyles.Float, CultureInfo.InvariantCulture, out double s) &&
                    double.TryParse(endText, NumberStyles.Float, CultureInfo.InvariantCulture, out double e) &&
                    !double.IsNaN(s) && !double.IsInfinity(s) && !double.IsNaN(e) && !double.IsInfinity(e) && e > s)
                    Adjust(s, e);
                else error = "Enter valid start and end seconds, with end after start (decimal point).";
            }
            if (audio != null && preview != null)
            {
                int minFrames = Math.Min(audio.FrameCount, audio.SampleRate / 4);
                float s = GUI.HorizontalSlider(new Rect(364, 534, 388, 22), startFrame, 0, Math.Max(0, audio.FrameCount - minFrames));
                float e = GUI.HorizontalSlider(new Rect(788, 534, 436, 22), endFrame, startFrame + minFrames, Math.Min(audio.FrameCount, startFrame + (int)(MaxSeconds * audio.SampleRate)));
                if (Math.Abs(s - startFrame) > 1) Adjust(s / audio.SampleRate, Seconds(endFrame));
                else if (Math.Abs(e - endFrame) > 1) Adjust(Seconds(startFrame), e / audio.SampleRate);
            }
            bool fade = GUI.Toggle(new Rect(364, 558, 280, 28), crossfade, " 12 ms seam crossfade (overlap)", body);
            if (fade != crossfade) { crossfade = fade; if (ready) UpdateSelection(); }
            exportFormatIndex = GUI.SelectionGrid(new Rect(654, 552, 118, 48), exportFormatIndex, exportFormatNames, 2, button);
            double outputSeconds = SelectionOutputSeconds;
            Label(788, 556, 435, 34, preview == null ? "" : "OUTPUT  " + outputSeconds.ToString("F3") + "s  /  max 29s", number);
            if (preview != null && exportFormatIndex == 1)
                Label(788, 587, 435, 16, mp3QualityNames[mp3QualityIndex] + " kbps · approx " + (outputSeconds * mp3Rates[mp3QualityIndex] * 1000 / 8 / 1024).ToString("F0") + " KB · Audio info to change", small);
            else if (preview != null && exportFormatIndex >= 2)
                Label(788, 587, 435, 16, "AAC-LC / " + AacBitRateKbps + " kbps · " + (exportFormatIndex == 3 ? "M4R ringtone file" : "M4A audio file"), small);
            if (Button(new Rect(364, 604, 245, 46), source.isPlaying ? "Pause loop" : "Play repeating loop", true)) TogglePlayback();
            if (Button(new Rect(621, 604, 108, 46), "Restart")) { source.Stop(); paused = false; source.Play(); }
            if (Button(new Rect(788, 604, 214, 46), "Save " + exportFormatNames[exportFormatIndex] + " to PC", true)) StartCoroutine(Export());
            GUI.enabled = !Blocked;
            if (Button(new Rect(1014, 604, 210, 46), "Open exports folder"))
                OpenFolder(ExportDirectory);
            Label(364, 670, 70, 22, "Volume", small);
            volume = GUI.HorizontalSlider(new Rect(437, 677, 190, 22), volume, 0, 1); source.volume = volume;
            Label(664, 670, 560, 25, "Space: play / pause     ·     Preview repeats until paused", small);
            bool convertWholeAac = exportFormatIndex >= 2;
            bool wholeM4rTooLong = exportFormatIndex == 3 && audio != null && audio.Duration > MaxSeconds + .000001;
            GUI.enabled = ready && !wholeM4rTooLong;
            string wholeFileLabel = wholeM4rTooLong ? "Whole M4R needs <=29s" : convertWholeAac ? "Convert whole file to " + exportFormatNames[exportFormatIndex] : "Save full recording " + recordingFormatNames[recordingFormatIndex];
            if (Button(new Rect(364, 710, 246, 32), wholeFileLabel))
                StartCoroutine(SaveFullRecording(audio, fileName, convertWholeAac ? (LoopFileFormat?)((LoopFileFormat)exportFormatIndex) : null));
            GUI.enabled = !Blocked;
            if (Button(new Rect(622, 710, 246, 32), "Open recordings folder"))
                OpenFolder(RecordingDirectory);
            GUI.enabled = ready;
            if (Button(new Rect(884, 710, 340, 32), "Find loops in full recording"))
            { PersistCurrentSession(); StartCoroutine(Analyze(audio, fileName, loadedArchivePath, sourceDetails)); }
            Label(364, 750, 850, 26, exportFormatIndex == 3 ? "M4R saves a ringtone file on this PC. Import or register it on your iPhone to use it as a ringtone." : string.IsNullOrEmpty(fullRecordingPath) ? "MP3 and WAV sources can be saved as M4A or M4R. iPhone transfer is a separate step." : "Full recording saved: " + fullRecordingPath, small);
            GUI.enabled = true;
        }

        void DrawProgress()
        {
            Box(new Rect(0, 0, 1280, 840), new Color(0, 0, 0, .74f));
            Box(new Rect(340, 290, 600, 240), Panel);
            Label(370, 316, 540, 34, savingSource ? "Preserving the full recording" : "Finding loop ideas", heading);
            Label(370, 362, 540, 60, workMessage ?? "Working...", body);
            Box(new Rect(370, 432, 540, 5), new Color(.15f, .22f, .3f));
            Box(new Rect(370, 432, 540 * Mathf.Clamp01(workProgress), 5), Accent);
            if (!savingSource && Button(new Rect(780, 462, 130, 38), "Cancel"))
            { importer.Cancel(); cancellation?.Cancel(); workMessage = "Canceling..."; }
        }

        void DrawPathInput()
        {
            Box(new Rect(0, 0, 1280, 840), new Color(0, 0, 0, .74f));
            Box(new Rect(190, 254, 900, 324), Panel);
            Label(220, 278, 840, 34, "Open an audio file", heading);
            Label(220, 319, 840, 36, "Browse to a WAV or MP3 file. This opens existing audio; Export folder settings chooses where new exports are saved.", body);
            path = GUI.TextField(new Rect(220, 371, 650, 39), path, field);
            if (Button(new Rect(884, 371, 176, 39), "Browse files...", true)) ChooseFile();
            Label(220, 428, 840, 70, string.IsNullOrEmpty(pathInputProblem) ? "Optional: enter a complete filename such as C:\\Users\\admin\\Desktop\\RingToneMeNow - Short Loop.wav, not just a folder." : pathInputProblem, small);
            if (Button(new Rect(742, 516, 138, 38), "Cancel")) showPathInput = false;
            if (Button(new Rect(894, 516, 166, 38), "Open this file"))
            {
                try { string chosen = AudioFilePathInput.Resolve(path); showPathInput = false; pathInputProblem = ""; StartCoroutine(Import(chosen)); }
                catch (Exception ex) { pathInputProblem = ex.Message; error = ex.Message; }
            }
        }

        void DrawRecordingReview()
        {
            Box(new Rect(0, 0, 1280, 840), new Color(0, 0, 0, .8f));
            Box(new Rect(250, 224, 780, 440), Panel);
            Label(280, 248, 710, 34, "Review your recording", title);
            Label(280, 294, 710, 40, recordingStopMessage, body);
            Label(280, 343, 710, 26, captureDevice + " · " + pendingRecording.Duration.ToString("F1") + " seconds", small);
            if (Button(new Rect(280, 388, 260, 42), source.isPlaying ? "Replay recording" : "Play recording", true))
            { source.Stop(); source.clip = recordingReviewClip; source.loop = false; source.Play(); }
            if (Button(new Rect(552, 388, 120, 42), "Stop")) source.Stop();
            Label(700, 397, 290, 30, source.clip == recordingReviewClip ? Clock(source.time) + " / " + Clock(pendingRecording.Duration) : "Ready to listen", small);
            Label(280, 453, 710, 36, string.IsNullOrEmpty(fullSourcePath) ? "The original is still in memory. Save it before closing this review." : "Recovery WAV preserved: " + Path.GetFileName(fullSourcePath), small);
            Label(280, 496, 710, 64, string.IsNullOrEmpty(fullRecordingPath) ? "Full-recording " + recordingFormatNames[recordingFormatIndex] + " save has not completed. The recovery source is separate from short ringtone loops." : "FULL RECORDING SAVED:\n" + fullRecordingPath, body);
            if (Button(new Rect(280, 586, 244, 40), string.IsNullOrEmpty(fullSourcePath) ? "Retry recovery backup" : string.IsNullOrEmpty(fullRecordingPath) ? "Retry full recording save" : "Open full recording folder"))
            {
                if (string.IsNullOrEmpty(fullSourcePath)) StartCoroutine(SaveFullSource(pendingRecording, recordingName));
                else if (string.IsNullOrEmpty(fullRecordingPath)) StartCoroutine(SaveFullRecording(pendingRecording, recordingName));
                else OpenFolder(Path.GetDirectoryName(fullRecordingPath));
            }
            GUI.enabled = !string.IsNullOrEmpty(fullSourcePath);
            if (Button(new Rect(538, 586, 188, 40), "Close review")) CloseRecordingReview(false);
            GUI.enabled = true;
            if (Button(new Rect(742, 586, 258, 40), "Find loop ideas", true)) CloseRecordingReview(true);
        }

        void DrawExportSettings()
        {
            Box(new Rect(0, 0, 1280, 840), new Color(0, 0, 0, .8f));
            Box(new Rect(190, 258, 900, 330), Panel);
            Label(220, 282, 840, 34, "Export folder", title);
            Label(220, 333, 840, 43, "WAV, MP3, M4A, M4R and Save all ideas use this folder. Changing the remembered choice leaves existing files in their original location.", body);
            exportFolderInput = GUI.TextField(new Rect(220, 390, 660, 40), exportFolderInput, field);
            if (Button(new Rect(894, 390, 166, 40), "Browse..."))
                StartCoroutine(BrowseExportFolder());
            Label(220, 451, 840, 30, "The folder is checked for write access before this setting is saved.", small);
            if (Button(new Rect(704, 514, 160, 42), "Cancel")) showExportSettings = false;
            if (Button(new Rect(880, 514, 180, 42), "Use this folder", true))
            {
                try
                {
                    if (exportFolder == null) exportFolder = new ExportFolderPreference(Path.Combine(StateDirectory, "export-folder.txt"), ExportDirectory);
                    exportFolder.Set(exportFolderInput); showExportSettings = false; error = "";
                    status = "Export folder saved: " + ExportDirectory + ". Earlier files have not been moved.";
                }
                catch (Exception ex) { error = "Export folder was not changed: " + ex.Message + ". Choose a writable folder."; }
            }
        }

        IEnumerator BrowseExportFolder()
        {
            choosingFolder = true;
            var task = NativeFolderPicker.OpenAsync(exportFolderInput);
            while (!task.IsCompleted) yield return null;
            choosingFolder = false;
            if (task.IsFaulted) { error = "Could not choose export folder: " + task.Exception.GetBaseException().Message; yield break; }
            if (!string.IsNullOrEmpty(task.Result.Path)) exportFolderInput = task.Result.Path;
            else if (!string.IsNullOrEmpty(task.Result.Error)) error = task.Result.Error;
        }

        IEnumerator RestoreSession(SessionEntry entry)
        {
            showHistory = false;
            if (audio != null && string.IsNullOrEmpty(loadedArchivePath))
            { yield return SaveFullSource(audio, fileName); if (string.IsNullOrEmpty(loadedArchivePath)) yield break; }
            PersistCurrentSession(); StopPreview(); busy = true; savingSource = true;
            workMessage = "Reopening the full saved recording, loop ideas, and manual edits..."; workProgress = .2f;
            var task = Task.Run(() => history.Load(entry));
            while (!task.IsCompleted) yield return null;
            busy = false; savingSource = false;
            if (task.IsFaulted) { error = "Could not reopen session: " + task.Exception.GetBaseException().Message; yield break; }
            var saved = task.Result;
            audio = saved.Audio; analysis = saved.Analysis; fileName = saved.Entry.Name;
            loadedArchivePath = saved.Entry.SourcePath; fullSourcePath = loadedArchivePath; sourceDetails = saved.Entry.SourceDetails;
            startFrame = saved.StartFrame; endFrame = saved.EndFrame; selected = saved.Selected; crossfade = saved.Crossfade;
            CreateWaveform(); UpdateSelection(); error = "";
            status = "Reopened full source, " + analysis.Candidates.Count + " ideas, and saved edits: " + fileName;
        }

        void DrawHistory()
        {
            Box(new Rect(0, 0, 1280, 840), new Color(0, 0, 0, .8f));
            Box(new Rect(220, 184, 840, 472), Panel);
            Label(250, 208, 780, 37, "Recent recordings / sessions", title);
            Label(250, 258, 780, 45, "Reopen a full saved source with its loop ideas, selected range, and seam setting. Existing recordings stay saved when you switch sources.", body);
            int count = recentSessions == null ? 0 : recentSessions.Count;
            if (count == 0) Label(250, 337, 780, 90, "No sessions saved in this preview yet. New completed recordings and imports are saved automatically. The old version's unsaved memory cannot be recovered from here.", body);
            historyScroll = GUI.BeginScrollView(new Rect(248, 320, 784, 250), historyScroll, new Rect(0, 0, 760, count * 62));
            for (int i = 0; i < count; i++)
            {
                var entry = recentSessions[i];
                if (Button(new Rect(0, i * 62, 758, 54), entry.Name + "  ·  " + Clock(entry.SourceDuration) + "  ·  " + entry.UpdatedUtc.ToLocalTime().ToString("g")))
                    StartCoroutine(RestoreSession(entry));
            }
            GUI.EndScrollView();
            if (Button(new Rect(822, 596, 210, 38), "Close")) showHistory = false;
        }

        void DrawAudioInfo()
        {
            Box(new Rect(0, 0, 1280, 840), new Color(0, 0, 0, .8f));
            Box(new Rect(200, 170, 880, 520), Panel);
            Label(230, 194, 820, 37, "Source information & export quality", title);
            Label(230, 244, 820, 100, "SOURCE\n" + sourceDetails + "\nDecoded audio: " + audio.Duration.ToString("F2") + " seconds · " + audio.SampleRate.ToString("N0") + " Hz · " + audio.Channels + " channels", body);
            Label(230, 355, 820, 27, "MP3 EXPORT QUALITY", heading);
            int quality = GUI.SelectionGrid(new Rect(230, 392, 820, 38), mp3QualityIndex, mp3QualityNames, 3, button);
            if (quality != mp3QualityIndex)
            { mp3QualityIndex = quality; if (isolatedUiDirectory == null) { PlayerPrefs.SetInt("Mp3Quality", quality); PlayerPrefs.Save(); } }
            Label(230, 448, 820, 64, "MP3: " + mp3Rates[mp3QualityIndex] + " kbps CBR · estimated " +
                (preview == null ? "0" : (preview.length * mp3Rates[mp3QualityIndex] * 1000 / 8 / 1024).ToString("F0")) + " KB for this loop, plus a small header.\nWAV: 16-bit PCM · " + audio.SampleRate.ToString("N0") + " Hz · " + audio.Channels + " channels · " + (audio.SampleRate * audio.Channels * 16 / 1000).ToString("N0") + " kbps uncompressed data rate.", body);
            Label(230, 518, 820, 30, "M4A / M4R: AAC-LC at " + AacBitRateKbps + " kbps. The MP3 presets above do not change AAC output.", body);
            Label(230, 556, 820, 47, "Bitrate changes compression, not volume. Preview is PCM unless you audition MP3. M4R saves a ringtone file; iPhone registration and gapless phone playback remain unverified.", small);
            GUI.enabled = preview != null;
            if (Button(new Rect(230, 615, 350, 42), "Audition chosen MP3 encoding")) StartCoroutine(AuditionMp3());
            GUI.enabled = true;
            if (Button(new Rect(866, 615, 184, 42), "Close")) showAudioInfo = false;
        }

        void DrawRecordingSettings()
        {
            Box(new Rect(0, 0, 1280, 840), new Color(0, 0, 0, .8f));
            Box(new Rect(210, 210, 860, 430), Panel);
            Label(240, 236, 800, 36, "Full-recording save format", title);
            Label(240, 285, 800, 42, "Save the complete capture after Stop. This is separate from exporting a selected ringtone loop and has no 29-second limit.", body);
            int format = GUI.SelectionGrid(new Rect(240, 338, 800, 36), recordingFormatIndex, recordingFormatNames, 3, button);
            GUI.enabled = format == 1;
            int quality = GUI.SelectionGrid(new Rect(240, 390, 800, 36), mp3QualityIndex, mp3QualityNames, 3, button);
            GUI.enabled = true;
            if (format != recordingFormatIndex || quality != mp3QualityIndex)
            {
                recordingFormatIndex = format; mp3QualityIndex = quality;
                if (isolatedUiDirectory == null)
                { PlayerPrefs.SetInt("FullRecordingFormat", format); PlayerPrefs.SetInt("Mp3Quality", quality); PlayerPrefs.Save(); }
            }
            Label(240, 442, 800, 72, (recordingFormatIndex == 1 ? "MP3 is encoded after Stop at " + mp3Rates[mp3QualityIndex] + " kbps. " : recordingFormatIndex == 2 ? "M4A is encoded as AAC-LC at " + AacBitRateKbps + " kbps. The MP3 presets do not change it. " : "WAV keeps 16-bit PCM samples. MP3 quality presets do not affect WAV. ") +
                "The full recoverable WAV and session are retained automatically.\nDestination: " + ExportDirectory, body);
            Label(240, 526, 800, 40, "Full recordings support up to ten minutes. For M4R, choose a ringtone loop of at most 29 seconds in the editor.", small);
            if (Button(new Rect(240, 578, 260, 38), "Change save destination...")) { exportFolderInput = ExportDirectory; showExportSettings = true; }
            if (Button(new Rect(844, 578, 196, 38), "Done", true)) showRecordingSettings = false;
        }

        IEnumerator AuditionMp3()
        {
            showAudioInfo = false; busy = true; savingSource = true; StopPreview(); error = "";
            workMessage = "Encoding the selected MP3 quality for a local audition..."; workProgress = .2f;
            string temporary = Path.Combine(Application.temporaryCachePath, "Mp3-audition-" + Guid.NewGuid().ToString("N") + ".mp3");
            string encoder = EncoderPath; int rate = mp3Rates[mp3QualityIndex];
            var rendered = LoopRenderer.Render(audio, startFrame, endFrame, crossfade ? .012 : 0);
            var task = Task.Run(() => RingToneMeNow.Export.Mp3Encoder.Export(rendered, temporary, encoder, rate));
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) { busy = false; savingSource = false; error = "MP3 audition failed: " + task.Exception.GetBaseException().Message; yield break; }
            ImportedAudio decoded = null; string problem = null;
            yield return importer.Import(temporary, a => decoded = a, e => problem = e);
            try { File.Delete(temporary); } catch { }
            busy = false; savingSource = false;
            if (decoded == null) { error = "Could not decode the MP3 audition: " + problem; yield break; }
            if (encodedPreview != null) Destroy(encodedPreview);
            encodedPreview = AudioClip.Create("Encoded MP3 audition", decoded.Samples.Length / decoded.Channels, decoded.Channels, decoded.SampleRate, false);
            if (!encodedPreview.SetData(decoded.Samples, 0)) { error = "Could not prepare the MP3 audition."; yield break; }
            source.clip = encodedPreview; source.loop = true; source.Play();
            status = "Auditioning actual " + rate + " kbps MP3 decoded by this PC. Adjusting the range restores PCM preview; phone playback may differ.";
        }
    }
}


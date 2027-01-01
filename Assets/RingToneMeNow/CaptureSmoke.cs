using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using RingToneMeNow.Capture;
using RingToneMeNow.Core;
using RingToneMeNow.Import;
using UnityEngine;

namespace RingToneMeNow
{
    // The Unity process never reads the input fixture. A separate WinMM program plays it.
    public static class CaptureSmoke
    {
        [Serializable] public sealed class Report
        {
            public bool passed, idleStopPassed, idleWasSilent, markersPassed, musicPassed, roundtripPassed, playbackRepeated;
            public string device, error, unity, source = "Windows default output WASAPI loopback; external WinMM playback";
            public int sampleRate, channels, frames, candidates, nonSilentDspBlocks;
            public double duration, rmsLeft, rmsRight, left440, left880, right440, right880, idleRms, stopMilliseconds;
        }

        public static IEnumerator Run(LocalAudioImporter importer, string helper, string fixture, string reportPath)
        {
            var report = new Report { unity = Application.unityVersion };
            IEnumerator steps = Steps(importer, helper, fixture, reportPath, report);
            try
            {
                while (true)
                {
                    bool more = false; object current = null; Exception error = null;
                    try { more = steps.MoveNext(); if (more) current = steps.Current; }
                    catch (Exception ex) { error = ex; }
                    if (error != null) { report.error = error.ToString(); break; }
                    if (!more) break;
                    yield return current;
                }
            }
            finally { (steps as IDisposable)?.Dispose(); }
            report.passed = report.error == null && report.idleStopPassed && report.markersPassed && report.musicPassed && report.roundtripPassed && report.playbackRepeated;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            UnityEngine.Debug.Log("RINGTONE_CAPTURE_SMOKE " + JsonUtility.ToJson(report));
            Application.Quit(report.passed ? 0 : 1);
        }

        static IEnumerator Steps(LocalAudioImporter importer, string helper, string fixture, string reportPath, Report report)
        {
            if (!File.Exists(helper) || !File.Exists(fixture)) throw new FileNotFoundException("The external playback helper or test fixture is missing.");
            // Let any earlier playback/APO tail settle, then verify Stop never waits for packets.
            float settle = Time.realtimeSinceStartup + 2;
            while (Time.realtimeSinceStartup < settle) yield return null;
            using (var idle = new SystemPlaybackCapture())
            {
                idle.Start(); report.device = idle.DeviceName;
                float end = Time.realtimeSinceStartup + 1;
                while (Time.realtimeSinceStartup < end) yield return null;
                var timer = Stopwatch.StartNew(); var recording = idle.Stop(); timer.Stop();
                report.stopMilliseconds = timer.Elapsed.TotalMilliseconds;
                report.idleRms = Rms(recording.Samples, recording.Channels, 0);
                report.idleStopPassed = timer.Elapsed.TotalSeconds < 2;
                report.idleWasSilent = !idle.HasSignal && report.idleRms < .001;
            }
            UnityEngine.Debug.Log("RINGTONE_CAPTURE_IDLE " + report.idleStopPassed + " silent=" + report.idleWasSilent);

            using (var capture = new SystemPlaybackCapture())
            {
                capture.Start();
                using (var player = Play(helper, "--play-markers 3"))
                {
                    float deadline = Time.realtimeSinceStartup + 12;
                    while (!player.HasExited && Time.realtimeSinceStartup < deadline) yield return null;
                    if (!player.HasExited) { player.Kill(); throw new TimeoutException("External marker playback timed out."); }
                    if (player.ExitCode != 0) throw new InvalidOperationException("External marker playback failed.");
                    float tail = Time.realtimeSinceStartup + .15f;
                    while (Time.realtimeSinceStartup < tail) yield return null;
                }
                var audio = capture.Stop();
                report.left440 = Projection(audio, 0, 440); report.left880 = Projection(audio, 0, 880);
                if (audio.Channels == 2) { report.right440 = Projection(audio, 1, 440); report.right880 = Projection(audio, 1, 880); }
                report.markersPassed = capture.HasSignal && audio.Channels == 2 &&
                    report.left440 > report.left880 * 4 && report.right880 > report.right440 * 4 && report.left440 > .005 && report.right880 > .005;
                if (!report.markersPassed) throw new InvalidOperationException("Captured stereo markers do not match external playback/channel order.");
            }
            UnityEngine.Debug.Log("RINGTONE_CAPTURE_MARKERS " + report.markersPassed);

            ImportedAudio music;
            using (var capture = new SystemPlaybackCapture())
            {
                capture.Start(); report.device = capture.DeviceName;
                using (var player = Play(helper, "--play-wave \"" + fixture.Replace("\"", "") + "\""))
                {
                    float deadline = Time.realtimeSinceStartup + 35;
                    while (!player.HasExited && Time.realtimeSinceStartup < deadline) yield return null;
                    if (!player.HasExited) { player.Kill(); throw new TimeoutException("External musical playback timed out."); }
                    if (player.ExitCode != 0) throw new InvalidOperationException("External musical playback failed.");
                    float tail = Time.realtimeSinceStartup + .15f;
                    while (Time.realtimeSinceStartup < tail) yield return null;
                }
                music = capture.Stop();
                if (!capture.HasSignal) throw new InvalidOperationException("The playback endpoint returned no audible music.");
            }
            report.sampleRate = music.SampleRate; report.channels = music.Channels;
            report.frames = music.Samples.Length / music.Channels; report.duration = music.DurationSeconds;
            report.rmsLeft = Rms(music.Samples, music.Channels, 0);
            report.rmsRight = music.Channels > 1 ? Rms(music.Samples, music.Channels, 1) : 0;
            var recordingData = new AudioData(music.Samples, music.SampleRate, music.Channels);
            var analysis = LoopAnalyzer.Analyze(recordingData);
            report.candidates = analysis.Candidates.Count;
            report.musicPassed = report.rmsLeft > .001 && report.rmsRight > .001 && report.candidates > 0 && report.duration >= 15 && report.duration < 20;
            if (!report.musicPassed) throw new InvalidOperationException("Captured music did not produce the expected duration, energy, and loop suggestions: " + analysis.Summary);
            string directory = Path.GetDirectoryName(Path.GetFullPath(reportPath));
            Directory.CreateDirectory(directory);
            WaveWriter.Write(Path.Combine(directory, "captured-recording.wav"), recordingData);
            var candidate = analysis.Candidates[0];
            var rendered = LoopRenderer.Render(recordingData, candidate.StartFrame, candidate.EndFrame, .012);
            string output = Path.Combine(directory, "captured-loop.wav"); WaveWriter.Write(output, rendered);
            ImportedAudio decoded = null; string problem = null;
            yield return importer.Import(output, a => decoded = a, e => problem = e);
            // Unity drives the nested importer coroutine before resuming this test.
            report.roundtripPassed = decoded != null && decoded.Samples.Length == rendered.Samples.Length && decoded.Channels == rendered.Channels && decoded.SampleRate == rendered.SampleRate;
            if (report.roundtripPassed)
                for (int i = 0; i < rendered.Samples.Length; i++)
                    if (Math.Abs(rendered.Samples[i] - decoded.Samples[i]) > .00005) { report.roundtripPassed = false; break; }
            if (!report.roundtripPassed) throw new InvalidOperationException("Captured loop WAV roundtrip failed: " + problem);

            var node = new GameObject("Captured loop playback test");
            var source = node.AddComponent<AudioSource>(); var probe = node.AddComponent<PlaybackProbe>();
            var clip = AudioClip.Create("Captured musical loop", rendered.FrameCount, rendered.Channels, rendered.SampleRate, false);
            try
            {
                if (!clip.SetData(rendered.Samples, 0)) throw new InvalidOperationException("Captured loop could not become an AudioClip.");
                source.clip = clip; source.loop = true; source.volume = .25f; source.Play();
                float deadline = Time.realtimeSinceStartup + clip.length + 3; int previous = 0;
                while (Time.realtimeSinceStartup < deadline && !report.playbackRepeated)
                {
                    int current = source.timeSamples;
                    if (current < previous) report.playbackRepeated = true;
                    previous = current; yield return null;
                }
                report.nonSilentDspBlocks = System.Threading.Volatile.Read(ref probe.NonSilentBlocks);
                report.playbackRepeated &= source.isPlaying && report.nonSilentDspBlocks > 0;
            }
            finally { source.Stop(); UnityEngine.Object.Destroy(clip); UnityEngine.Object.Destroy(node); }
        }

        static Process Play(string helper, string arguments) => Process.Start(new ProcessStartInfo {
            FileName = helper, Arguments = arguments, UseShellExecute = false, CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(helper)
        });

        static double Rms(float[] samples, int channels, int channel)
        {
            if (samples == null || samples.Length == 0 || channels <= channel) return 0;
            double sum = 0; int count = samples.Length / channels;
            for (int i = 0; i < count; i++) { double v = samples[i * channels + channel]; sum += v * v; }
            return Math.Sqrt(sum / count);
        }

        static double Projection(ImportedAudio audio, int channel, double frequency)
        {
            double real = 0, imaginary = 0; int frames = audio.Samples.Length / audio.Channels;
            for (int i = 0; i < frames; i++)
            { double phase = 2 * Math.PI * frequency * i / audio.SampleRate; double value = audio.Samples[i * audio.Channels + channel]; real += value * Math.Cos(phase); imaginary += value * Math.Sin(phase); }
            return 2 * Math.Sqrt(real * real + imaginary * imaginary) / Math.Max(1, frames);
        }
    }
}

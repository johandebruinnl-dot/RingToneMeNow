using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using RingToneMeNow.Core;
using RingToneMeNow.Import;
using UnityEngine;

namespace RingToneMeNow
{
    // Runs in the actual built player with its real Unity/native decoders.
    public static class PlayerSmoke
    {
        [Serializable] public class Report { public string unity; public string platform; public List<Check> checks = new List<Check>(); public bool passed; }
        [Serializable] public class Check { public string file, detail; public bool passed; public int sampleRate, channels, frames, candidates; public double duration, rmsLeft, rmsRight; }

        public static IEnumerator Run(LocalAudioImporter importer, string directory)
        {
            var report = new Report { unity = Application.unityVersion, platform = Application.platform.ToString(), passed = true };
            var files = Directory.GetFiles(directory);
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string file in files)
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".wav" && ext != ".mp3" && ext != ".mp4") continue;
                string name = Path.GetFileName(file);
                bool expectFailure = name.Contains("malformed") || name.Contains("corrupt") || name.Contains("truncated") || name.Contains("no-audio") || name.Contains("empty") || name.Contains("over-limit");
                if (name == "known-loop-120bpm.mp4")
                {
                    ImportedAudio canceledAudio = null; string canceledError = null;
                    yield return importer.Import(file, a => canceledAudio = a, e => canceledError = e,
                        p => { if (p.Fraction > .1f) importer.Cancel(); });
                    bool canceled = canceledAudio == null && canceledError != null && canceledError.Contains("cancel");
                    report.checks.Add(new Check { file = "__cancel-mp4__", passed = canceled, detail = canceledError });
                    report.passed &= canceled;
                    yield return null;
                }
                ImportedAudio decoded = null; string problem = null;
                yield return importer.Import(file, a => decoded = a, e => problem = e);
                var check = new Check { file = name };
                report.checks.Add(check);
                if (decoded == null)
                {
                    check.passed = expectFailure;
                    check.detail = "Decoder rejected: " + problem;
                }
                else
                {
                    check.sampleRate = decoded.SampleRate; check.channels = decoded.Channels;
                    check.frames = decoded.Samples.Length / decoded.Channels; check.duration = decoded.DurationSeconds;
                    double left = 0, right = 0;
                    for (int i = 0; i < check.frames; i++)
                    {
                        left += decoded.Samples[i * decoded.Channels] * decoded.Samples[i * decoded.Channels];
                        if (decoded.Channels == 2) right += decoded.Samples[i * 2 + 1] * decoded.Samples[i * 2 + 1];
                    }
                    check.rmsLeft = Math.Sqrt(left / check.frames); check.rmsRight = Math.Sqrt(right / check.frames);
                    bool nonSilentExpected = name.Contains("known-loop") || name.Contains("space and");
                    var audio = new AudioData(decoded.Samples, decoded.SampleRate, decoded.Channels);
                    AnalysisResult analysis = null;
                    try { analysis = LoopAnalyzer.Analyze(audio); check.candidates = analysis.Candidates.Count; }
                    catch (Exception ex) { problem = ex.Message; }
                    check.passed = !expectFailure && analysis != null && check.frames > 0;
                    if (nonSilentExpected)
                    {
                        WaveWriter.Write(Path.Combine(directory, "..", "decoded-" + name + ".wav"), audio);
                        check.passed &= check.rmsLeft > .01 && (check.channels != 2 || check.rmsRight > .01) && check.candidates > 0;
                        check.passed &= Math.Abs(check.duration - 16) < .2;
                        if (analysis != null && analysis.Candidates.Count > 0)
                        {
                            var c = analysis.Candidates[0];
                            var output = LoopRenderer.Render(audio, c.StartFrame, c.EndFrame, .012);
                            var outputFile = Path.Combine(directory, "..", "smoke-export.wav");
                            WaveWriter.Write(outputFile, output);
                            ImportedAudio roundtrip = null; string roundtripError = null;
                            yield return importer.Import(outputFile, a => roundtrip = a, e => roundtripError = e);
                            bool identical = roundtrip != null && roundtrip.SampleRate == output.SampleRate &&
                                roundtrip.Channels == output.Channels && roundtrip.Samples.Length == output.Samples.Length;
                            if (identical)
                                for (int i = 0; i < output.Samples.Length; i++)
                                    if (Math.Abs(output.Samples[i] - roundtrip.Samples[i]) > .00005) { identical = false; break; }
                            check.passed &= identical && output.Duration <= 29;
                            check.detail = "Actual PCM extracted; detected phrase; WAV export/reimport " + (identical ? "matches within PCM16 quantization" : "FAILED " + roundtripError);
                            if (ext == ".wav")
                            {
                                var node = new GameObject("Loop playback validation");
                                var playback = node.AddComponent<AudioSource>();
                                var probe = node.AddComponent<PlaybackProbe>();
                                var clip = AudioClip.Create("Detected loop smoke", output.FrameCount, output.Channels, output.SampleRate, false);
                                bool stored = clip.SetData(output.Samples, 0);
                                playback.clip = clip; playback.loop = true; playback.volume = .3f; playback.Play();
                                float deadline = Time.realtimeSinceStartup + clip.length + 3;
                                int previous = 0; bool wrapped = false;
                                while (Time.realtimeSinceStartup < deadline && !wrapped)
                                {
                                    int current = playback.timeSamples;
                                    if (current < previous) wrapped = true;
                                    previous = current; yield return null;
                                }
                                bool passed = stored && playback.isPlaying && wrapped && System.Threading.Volatile.Read(ref probe.NonSilentBlocks) > 0;
                                report.checks.Add(new Check { file = "__repeated-preview__", passed = passed,
                                    duration = clip.length, detail = "Detected phrase AudioSource.loop wrapped: " + wrapped + "; audio DSP non-silent blocks: " + probe.NonSilentBlocks });
                                report.passed &= passed;
                                playback.Stop(); UnityEngine.Object.Destroy(clip); UnityEngine.Object.Destroy(node);
                            }
                        }
                    }
                    else
                    {
                        if (name.Contains("silence") || name.Contains("silent-audio") || name.Contains("noise") || name.Contains("too-short")) check.passed &= check.candidates == 0;
                        check.detail = analysis == null ? problem : analysis.Summary;
                    }
                }
                report.passed &= check.passed;
                Debug.Log("RINGTONE_SMOKE " + JsonUtility.ToJson(check));
                yield return null;
            }
            report.passed &= report.checks.Count >= 5;
            string reportPath = Path.GetFullPath(Path.Combine(directory, "..", "player-smoke.json"));
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            Debug.Log("RINGTONE_SMOKE_FINISHED " + report.passed + " " + reportPath);
            Application.Quit(report.passed ? 0 : 1);
        }
    }

    public sealed class PlaybackProbe : MonoBehaviour
    {
        public int NonSilentBlocks;
        void OnAudioFilterRead(float[] samples, int channels)
        {
            for (int i = 0; i < samples.Length; i++)
                if (Math.Abs(samples[i]) > .001) { System.Threading.Interlocked.Increment(ref NonSilentBlocks); break; }
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Audio;
using UnityEngine.Experimental.Video;
using UnityEngine.Networking;
using UnityEngine.Video;

namespace RingToneMeNow.Import
{
    public sealed class ImportedAudio
    {
        public float[] Samples;
        public int Channels;
        public int SampleRate;
        public string Name;
        public string Note;
        public double DurationSeconds => Samples == null ? 0 : (double)Samples.Length / Channels / SampleRate;
    }

    public readonly struct ImportProgress
    {
        public readonly float Fraction;
        public readonly string Message;
        public ImportProgress(float fraction, string message) { Fraction = fraction; Message = message; }
    }

    /// <summary>Imports local media into accessible interleaved PCM. No network URLs are accepted.</summary>
    public sealed class LocalAudioImporter : MonoBehaviour
    {
        public const int MaximumSeconds = 600;
        public const long MaximumFileBytes = 256L * 1024 * 1024;
        public const int MaximumSampleValues = MaximumSeconds * 96000 * 2;
        private bool cancelled;
        private bool busy;

        public bool IsBusy => busy;
        public void Cancel() { cancelled = true; }

        /// <summary>Start with StartCoroutine. Error callback also receives cancellation and validation errors.</summary>
        public IEnumerator Import(string path, Action<ImportedAudio> success, Action<string> failure,
            Action<ImportProgress> progress = null)
        {
            if (busy) { failure?.Invoke("An import is already running. Cancel it before starting another."); yield break; }
            busy = true;
            cancelled = false;
            IEnumerator operation = ImportInternal(path, success, progress);
            try
            {
                while (true)
                {
                    object current = null;
                    Exception error = null;
                    bool more = false;
                    try { more = operation.MoveNext(); if (more) current = operation.Current; }
                    catch (Exception ex) { error = ex; }
                    if (error != null) { failure?.Invoke(error.Message); break; }
                    if (!more) break;
                    yield return current;
                }
            }
            finally
            {
                (operation as IDisposable)?.Dispose();
                busy = false;
            }
        }

        // Flatten child iterators so any decoder exception reaches the public failure callback.
        private IEnumerator ImportInternal(string path, Action<ImportedAudio> success, Action<ImportProgress> progress)
        {
            path = AudioFilePathInput.Resolve(path);
            var info = new FileInfo(path);
            if (info.Length == 0) throw new InvalidDataException("The selected file is empty.");
            if (info.Length > MaximumFileBytes) throw new InvalidDataException("This version accepts files up to 256 MiB and ten minutes. Trim the source first.");
            string extension = info.Extension.ToLowerInvariant();
            if (extension != ".mp3" && extension != ".wav" && extension != ".mp4" && extension != ".m4v")
                throw new InvalidDataException("Unsupported format. Choose MP3, MP4, M4V or WAV.");
            progress?.Invoke(new ImportProgress(0, "Opening " + info.Name + "…"));
            ImportedAudio result = null;
            IEnumerator decoder = extension == ".mp4" || extension == ".m4v"
                ? DecodeVideo(path, audio => result = audio, progress)
                : DecodeAudio(path, extension, audio => result = audio, progress);
            try { while (decoder.MoveNext()) yield return decoder.Current; }
            finally { (decoder as IDisposable)?.Dispose(); }
            CheckCancelled();
            if (result == null || result.Samples == null || result.Samples.Length == 0)
                throw new InvalidDataException("The decoder returned no audio samples.");
            for (int i = 0; i < result.Samples.Length; i++)
            {
                if (float.IsNaN(result.Samples[i]) || float.IsInfinity(result.Samples[i]))
                    throw new InvalidDataException("The file decoded to invalid audio samples. Try exporting a fresh copy.");
                if ((i & 1048575) == 0) { CheckCancelled(); yield return null; }
            }
            progress?.Invoke(new ImportProgress(1, "Audio decoded. Finding musical repeats…"));
            success?.Invoke(result);
        }

        private IEnumerator DecodeAudio(string path, string extension, Action<ImportedAudio> success,
            Action<ImportProgress> progress)
        {
            MediaPreflight.CheckDecodedSize(path, extension);
            AudioClip clip = null;
            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri,
                extension == ".mp3" ? AudioType.MPEG : AudioType.WAV))
            {
                request.timeout = 60;
                var handler = (DownloadHandlerAudioClip)request.downloadHandler;
                // A streamed or compressed-in-memory AudioClip cannot expose PCM through GetData.
                handler.compressed = false;
                handler.streamAudio = false;
                try
                {
                    var pending = request.SendWebRequest();
                    while (!pending.isDone)
                    {
                        if (cancelled) { request.Abort(); CheckCancelled(); }
                        progress?.Invoke(new ImportProgress(Mathf.Clamp01(request.downloadProgress) * .8f, "Decoding audio…"));
                        yield return null;
                    }
                    CheckCancelled();
                    if (request.result != UnityWebRequest.Result.Success)
                        throw new InvalidDataException("Audio decode failed: " + request.error + ". Check that the file contains valid " + extension.ToUpperInvariant().TrimStart('.') + " audio.");
                    clip = DownloadHandlerAudioClip.GetContent(request);
                    if (clip == null) throw new InvalidDataException("Unity could not decode this audio file.");
                    float deadline = Time.realtimeSinceStartup + 30;
                    while (clip.loadState == AudioDataLoadState.Loading)
                    {
                        CheckCancelled();
                        if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Audio sample loading timed out.");
                        yield return null;
                    }
                    if (clip.loadState != AudioDataLoadState.Loaded)
                        throw new InvalidDataException("Audio decoded, but its samples could not be loaded for analysis.");
                    ValidateFormat(clip.channels, clip.frequency, clip.samples);
                    var samples = new float[checked(clip.samples * clip.channels)];
                    progress?.Invoke(new ImportProgress(.9f, "Reading decoded audio samples…"));
                    yield return null;
                    if (!clip.GetData(samples, 0))
                        throw new InvalidDataException("Unity cannot expose decoded samples for this file. Try a PCM WAV copy.");
                    success(new ImportedAudio { Samples = samples, Channels = clip.channels, SampleRate = clip.frequency,
                        Name = Path.GetFileName(path), Note = "Decoded locally; no upload." });
                }
                finally { if (clip != null) Destroy(clip); }
            }
        }

        private IEnumerator DecodeVideo(string path, Action<ImportedAudio> success, Action<ImportProgress> progress)
        {
            var decoderObject = new GameObject("Local MP4 audio decoder");
            var player = decoderObject.AddComponent<VideoPlayer>();
            AudioSampleProvider provider = null;
            NativeArray<float> buffer = default;
            int overflowFrames = 0;
            int totalValues = 0;
            int loopEndValues = -1;
            string videoError = null;
            bool finished = false;
            AudioSampleProvider.SampleFramesHandler overflow = (source, count) => Interlocked.Add(ref overflowFrames, (int)count);
            player.errorReceived += (source, message) => videoError = message;
            player.loopPointReached += source => { loopEndValues = totalValues; finished = true; };
            try
            {
                player.playOnAwake = false;
                player.isLooping = false;
                player.source = VideoSource.Url;
                player.url = new Uri(path).AbsoluteUri;
                player.renderMode = VideoRenderMode.APIOnly;
                player.audioOutputMode = VideoAudioOutputMode.APIOnly;
                player.controlledAudioTrackCount = 1;
                player.EnableAudioTrack(0, true);
                player.waitForFirstFrame = true;
                player.skipOnDrop = false;
                player.playbackSpeed = 1;
                progress?.Invoke(new ImportProgress(.02f, "Preparing MP4 with the device's media decoder…"));
                player.Prepare();
                float deadline = Time.realtimeSinceStartup + 30;
                while (!player.isPrepared)
                {
                    CheckCancelled();
                    if (videoError != null) throw VideoDecodeError(videoError);
                    if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("MP4 preparation timed out. The file may use an unsupported video/audio codec.");
                    yield return null;
                }
                if (player.audioTrackCount == 0) throw new InvalidDataException("This MP4 contains no audio track.");
                if (!double.IsNaN(player.length) && !double.IsInfinity(player.length) && player.length > MaximumSeconds + .1)
                    throw new InvalidDataException("This version accepts up to ten minutes of media. Trim the MP4 first.");
                provider = player.GetAudioSampleProvider(0);
                if (provider == null || !provider.valid) throw new InvalidDataException("The device's MP4 decoder did not expose audio samples.");
                int channels = provider.channelCount;
                int sampleRate = checked((int)provider.sampleRate);
                ValidateFormat(channels, sampleRate, 1);
                provider.enableSilencePadding = false;
                provider.enableSampleFramesAvailableEvents = false;
                provider.sampleFramesOverflow += overflow;
                Debug.Log("RINGTONE_MP4_PREPARED length=" + player.length.ToString("R") +
                    " sampleRate=" + sampleRate + " trackRate=" + player.GetAudioSampleRate(0) +
                    " channels=" + channels + " queuedFrames=" + provider.availableSampleFrameCount);
                buffer = new NativeArray<float>(8192 * channels, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                var chunks = new List<float[]>();
                float started = Time.realtimeSinceStartup;
                float lastData = started;
                float endedAt = -1;
                player.Play();
                while (true)
                {
                    CheckCancelled();
                    if (videoError != null) throw VideoDecodeError(videoError);
                    if (Volatile.Read(ref overflowFrames) > 0)
                        throw new InvalidDataException("The MP4 decoder dropped audio samples while importing. Close other applications and try again, or use a WAV/MP3 copy.");
                    if (!provider.valid) throw new InvalidDataException("The MP4 audio decoder stopped unexpectedly.");
                    while (provider.availableSampleFrameCount > 0)
                    {
                        uint frames = provider.ConsumeSampleFrames(buffer);
                        if (frames == 0) break;
                        int values = checked((int)frames * channels);
                        totalValues = checked(totalValues + values);
                        if (totalValues > MaximumSampleValues || (double)totalValues / channels / sampleRate > MaximumSeconds + .1)
                            throw new InvalidDataException("The decoded audio exceeds this version's ten-minute / 440 MiB PCM limit. Trim the source first.");
                        var chunk = new float[values];
                        NativeArray<float>.Copy(buffer, chunk, values);
                        chunks.Add(chunk);
                        lastData = Time.realtimeSinceStartup;
                    }
                    float now = Time.realtimeSinceStartup;
                    double decodedSeconds = (double)totalValues / channels / sampleRate;
                    float fraction = player.length > 0 ? (float)(decodedSeconds / player.length) : 0;
                    progress?.Invoke(new ImportProgress(.05f + .9f * Mathf.Clamp01(fraction),
                        "Extracting MP4 audio in real time: " + decodedSeconds.ToString("0.0") + " s. Keep the app open…"));
                    if (finished)
                    {
                        if (endedAt < 0) endedAt = now;
                        if (now - endedAt > .3f && now - lastData > .2f) break;
                    }
                    if (now - started > MaximumSeconds + 45 || (!finished && now - lastData > 20))
                        throw new TimeoutException("The MP4 decoder stopped delivering audio. Try a local H.264/AAC MP4 or an MP3/WAV copy.");
                    yield return null;
                }
                if (totalValues < sampleRate * channels / 2)
                    throw new InvalidDataException("The MP4 audio track is empty or shorter than half a second.");
                var samples = new float[totalValues];
                int offset = 0;
                foreach (var chunk in chunks) { Array.Copy(chunk, 0, samples, offset, chunk.Length); offset += chunk.Length; }
                int firstActive = -1, lastActive = -1;
                for (int i = 0; i < samples.Length; i++)
                    if (Math.Abs(samples[i]) > .0001f) { if (firstActive < 0) firstActive = i / channels; lastActive = i / channels; }
                Debug.Log("RINGTONE_MP4_DECODED frames=" + samples.Length / channels +
                    " loopEndFrames=" + loopEndValues / channels + " firstActiveFrame=" + firstActive +
                    " lastActiveFrame=" + lastActive + " elapsed=" + (Time.realtimeSinceStartup - started).ToString("R"));
                success(new ImportedAudio { Samples = samples, Channels = channels, SampleRate = sampleRate,
                    Name = Path.GetFileName(path), Note = "First MP4 audio track, decoded locally by this device. Codec support varies by device." });
            }
            finally
            {
                if (provider != null && provider.valid) provider.sampleFramesOverflow -= overflow;
                if (buffer.IsCreated) buffer.Dispose();
                player.Stop();
                Destroy(decoderObject);
            }
        }

        private static Exception VideoDecodeError(string detail) => new InvalidDataException(
            "MP4 audio decode failed on this device: " + detail + ". H.264 video with AAC audio is the preferred MP4 combination; a container extension alone does not guarantee codec support.");

        private static void ValidateFormat(int channels, int rate, int frames)
        {
            if (channels < 1 || channels > 2) throw new InvalidDataException("This version accepts mono or stereo audio. Convert surround audio to stereo first.");
            if (rate < 8000 || rate > 96000 || frames <= 0) throw new InvalidDataException("Unsupported or empty audio sample format (8–96 kHz mono/stereo required).");
            if ((double)frames / rate > MaximumSeconds + .1 || (long)frames * channels > MaximumSampleValues)
                throw new InvalidDataException("The decoded file exceeds this version's ten-minute / 440 MiB PCM limit. Trim it first.");
        }

        private void CheckCancelled() { if (cancelled) throw new OperationCanceledException("Import cancelled."); }
    }
}

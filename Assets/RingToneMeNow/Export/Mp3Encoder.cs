using System;
using System.IO;
using System.Runtime.InteropServices;
using RingToneMeNow.Core;

namespace RingToneMeNow.Export
{
    public sealed class Mp3ExportResult
    {
        public string Path { get; internal set; }
        public int BitRateKbps { get; internal set; }
        public int SampleRate { get; internal set; }
        public int Channels { get; internal set; }
        /// <summary>Intended decoded duration; an MP3 container also contains encoder delay/padding.</summary>
        public double DurationSeconds { get; internal set; }
        public long FileBytes { get; internal set; }
        public string EncoderVersion { get; internal set; }
        public int EncoderDelayFrames { get; internal set; }
        public int EncoderPaddingFrames { get; internal set; }
    }

    /// <summary>Offline Windows x64 MP3 encoding through the separately replaceable LGPL LAME library.</summary>
    public static class Mp3Encoder
    {
        public const int BitRateKbps = 192;
        public static bool Supported => Environment.OSVersion.Platform == PlatformID.Win32NT && IntPtr.Size == 8;

        /// <summary>Writes a new MP3 atomically. Existing files are never overwritten. Call on a worker thread.</summary>
        public static Mp3ExportResult Export(AudioData audio, string path, string encoderPath, int bitRateKbps = BitRateKbps)
            => Encode(audio, path, encoderPath, bitRateKbps, 29, false);

        /// <summary>Archives the complete recording as MP3, up to ten minutes. The short-loop limit is separate.</summary>
        public static Mp3ExportResult ExportRecording(AudioData audio, string path, string encoderPath, int bitRateKbps = BitRateKbps)
            => Encode(audio, path, encoderPath, bitRateKbps, 600, true);

        private static Mp3ExportResult Encode(AudioData audio, string path, string encoderPath, int bitRateKbps, int maximumSeconds, bool recording)
        {
            if (!Supported) throw new PlatformNotSupportedException("MP3 export is available in the Windows x64 app.");
            if (bitRateKbps != 128 && bitRateKbps != 192 && bitRateKbps != 320)
                throw new ArgumentOutOfRangeException(nameof(bitRateKbps), "Choose MP3 quality 128, 192 or 320 kbps.");
            if (audio == null) throw new ArgumentNullException(nameof(audio));
            if (audio.Channels < 1 || audio.Channels > 2) throw new ArgumentException("MP3 export requires mono or stereo audio.", nameof(audio));
            if (audio.Duration > maximumSeconds)
                throw new ArgumentException(recording ? "MP3 recording exports support up to ten minutes of audio." : "Choose a loop of up to 29 seconds before exporting MP3.", nameof(audio));
            if (string.IsNullOrWhiteSpace(path) || !string.Equals(System.IO.Path.GetExtension(path), ".mp3", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose an output filename ending in .mp3.", nameof(path));
            path = System.IO.Path.GetFullPath(path);
            string directory = System.IO.Path.GetDirectoryName(path);
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("The selected export folder is unavailable. Choose an existing folder.");
            if (File.Exists(path)) throw new IOException("That MP3 filename already exists. Choose a new filename.");
            if (string.IsNullOrWhiteSpace(encoderPath) || !System.IO.Path.IsPathRooted(encoderPath) || !File.Exists(encoderPath))
                throw new FileNotFoundException("The bundled MP3 encoder is missing. Restore Encoder/libmp3lame.dll from the app package.", encoderPath);

            string temporary = System.IO.Path.Combine(directory, ".rtmn-" + Guid.NewGuid().ToString("N") + ".mp3.tmp");
            try
            {
                using (var library = new LameLibrary(System.IO.Path.GetFullPath(encoderPath)))
                {
                    IntPtr context = library.Initialize();
                    if (context == IntPtr.Zero) throw new InvalidOperationException("The MP3 encoder could not allocate its recording context.");
                    try
                    {
                        int rate = audio.SampleRate == 44100 || audio.SampleRate == 88200 || audio.SampleRate == 176400 ? 44100 : 48000;
                        Check(library.SetChannels(context, audio.Channels), "set channel count");
                        Check(library.SetInputRate(context, audio.SampleRate), "set source sample rate");
                        Check(library.SetOutputRate(context, rate), "set output sample rate");
                        Check(library.SetBitRate(context, bitRateKbps), "set MP3 bitrate");
                        Check(library.SetQuality(context, 2), "set encoding quality");
                        Check(library.SetMode(context, audio.Channels == 1 ? 3 : 1), "set stereo mode");
                        Check(library.SetWriteTag(context, 1), "enable encoder delay metadata");
                        Check(library.SetSampleCount(context, (uint)audio.FrameCount), "set source sample count");
                        Check(library.InitializeParameters(context), "initialize MP3 encoding");
                        var encoded = new byte[32768];
                        const int blockFrames = 8192;
                        var pcm = new float[blockFrames * audio.Channels];
                        using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                        {
                            for (int offset = 0; offset < audio.FrameCount; offset += blockFrames)
                            {
                                int frames = Math.Min(blockFrames, audio.FrameCount - offset);
                                Array.Copy(audio.Samples, offset * audio.Channels, pcm, 0, frames * audio.Channels);
                                int bytes = audio.Channels == 2
                                    ? library.EncodeStereo(context, pcm, frames, encoded, encoded.Length)
                                    : library.EncodeMono(context, pcm, pcm, frames, encoded, encoded.Length);
                                Check(bytes, "encode PCM samples");
                                stream.Write(encoded, 0, bytes);
                            }
                            int tail = library.Flush(context, encoded, encoded.Length);
                            Check(tail, "finish the MP3 stream");
                            stream.Write(encoded, 0, tail);
                            // Replace LAME's reserved first frame with its final Info/LAME frame. This stores
                            // exact source length and encoder delay/padding for players that honor gapless tags.
                            ulong tagBytes = library.GetTag(context, encoded, (UIntPtr)(uint)encoded.Length).ToUInt64();
                            if (tagBytes == 0 || tagBytes > (ulong)encoded.Length || tagBytes > (ulong)stream.Length)
                                throw new InvalidDataException("The MP3 encoder could not finalize its duration metadata.");
                            stream.Position = 0;
                            stream.Write(encoded, 0, (int)tagBytes);
                            stream.Flush(true);
                            if (stream.Length < 128) throw new InvalidDataException("The MP3 encoder produced an incomplete output file.");
                        }
                        var result = new Mp3ExportResult
                        {
                            Path = path, BitRateKbps = bitRateKbps, SampleRate = rate, Channels = audio.Channels,
                            DurationSeconds = audio.Duration, FileBytes = new FileInfo(temporary).Length,
                            EncoderVersion = library.Version,
                            EncoderDelayFrames = library.GetDelay(context), EncoderPaddingFrames = library.GetPadding(context)
                        };
                        File.Move(temporary, path);
                        return result;
                    }
                    finally { library.Close(context); }
                }
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static void Check(int result, string action)
        {
            if (result < 0) throw new InvalidOperationException("MP3 export could not " + action + " (LAME error " + result + ").");
        }

        private sealed class LameLibrary : IDisposable
        {
            private IntPtr module;
            internal readonly InitializeFunction Initialize;
            internal readonly SetIntFunction SetChannels, SetInputRate, SetOutputRate, SetBitRate, SetQuality, SetMode, SetWriteTag;
            internal readonly SetCountFunction SetSampleCount;
            internal readonly ContextFunction InitializeParameters, Close, GetDelay, GetPadding;
            internal readonly StereoFunction EncodeStereo;
            internal readonly MonoFunction EncodeMono;
            internal readonly FlushFunction Flush;
            internal readonly TagFunction GetTag;
            internal readonly string Version;

            internal LameLibrary(string path)
            {
                module = LoadLibraryEx(path, IntPtr.Zero, 0x00000100 | 0x00001000);
                if (module == IntPtr.Zero) throw new InvalidOperationException("Windows could not load the MP3 encoder (error " + Marshal.GetLastWin32Error() + "). Use the Windows x64 encoder supplied with the app.");
                try
                {
                    Initialize = Load<InitializeFunction>("lame_init");
                    SetChannels = Load<SetIntFunction>("lame_set_num_channels"); SetInputRate = Load<SetIntFunction>("lame_set_in_samplerate");
                    SetOutputRate = Load<SetIntFunction>("lame_set_out_samplerate"); SetBitRate = Load<SetIntFunction>("lame_set_brate");
                    SetQuality = Load<SetIntFunction>("lame_set_quality"); SetMode = Load<SetIntFunction>("lame_set_mode");
                    SetWriteTag = Load<SetIntFunction>("lame_set_bWriteVbrTag"); SetSampleCount = Load<SetCountFunction>("lame_set_num_samples");
                    InitializeParameters = Load<ContextFunction>("lame_init_params"); Close = Load<ContextFunction>("lame_close");
                    GetDelay = Load<ContextFunction>("lame_get_encoder_delay"); GetPadding = Load<ContextFunction>("lame_get_encoder_padding");
                    EncodeStereo = Load<StereoFunction>("lame_encode_buffer_interleaved_ieee_float");
                    EncodeMono = Load<MonoFunction>("lame_encode_buffer_ieee_float"); Flush = Load<FlushFunction>("lame_encode_flush");
                    GetTag = Load<TagFunction>("lame_get_lametag_frame");
                    var version = Load<VersionFunction>("get_lame_version"); Version = Marshal.PtrToStringAnsi(version()) ?? "LAME";
                }
                catch { Dispose(); throw; }
            }

            private T Load<T>(string name) where T : Delegate
            {
                IntPtr pointer = GetProcAddress(module, name);
                if (pointer == IntPtr.Zero) throw new InvalidOperationException("The supplied MP3 encoder does not expose " + name + ". Restore the bundled LAME library.");
                return Marshal.GetDelegateForFunctionPointer<T>(pointer);
            }
            public void Dispose() { if (module != IntPtr.Zero) { FreeLibrary(module); module = IntPtr.Zero; } }

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate IntPtr InitializeFunction();
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate IntPtr VersionFunction();
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int SetIntFunction(IntPtr context, int value);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int SetCountFunction(IntPtr context, uint value);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int ContextFunction(IntPtr context);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int StereoFunction(IntPtr context, [In] float[] pcm, int frames, [Out] byte[] output, int size);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int MonoFunction(IntPtr context, [In] float[] left, [In] float[] right, int frames, [Out] byte[] output, int size);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int FlushFunction(IntPtr context, [Out] byte[] output, int size);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate UIntPtr TagFunction(IntPtr context, [Out] byte[] output, UIntPtr size);
            [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
            [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)] private static extern IntPtr GetProcAddress(IntPtr module, string name);
            [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool FreeLibrary(IntPtr module);
        }
    }
}

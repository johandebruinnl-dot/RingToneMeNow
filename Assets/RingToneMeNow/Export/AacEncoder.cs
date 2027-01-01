using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using RingToneMeNow.Core;

namespace RingToneMeNow.Export
{
    public sealed class AacExportResult
    {
        public string Path { get; internal set; }
        public int BitRateKbps { get; internal set; }
        public int SampleRate { get; internal set; }
        public int Channels { get; internal set; }
        public double DurationSeconds { get; internal set; }
        public long FileBytes { get; internal set; }
        public string EncoderName { get; internal set; }
    }

    /// <summary>Offline AAC-LC in an MPEG-4 audio container, using the Windows Media Foundation encoder.
    /// M4R uses the same encoded container as M4A; its extension identifies the ringtone file.
    /// Synchronous: call on a worker thread. No external encoder or online service is used.</summary>
    public static class AacEncoder
    {
        public const int DefaultBitRateKbps = 192;
        public static bool Supported => Environment.OSVersion.Platform == PlatformID.Win32NT && IntPtr.Size == 8;

        public static AacExportResult Export(AudioData audio, string path, int bitRateKbps = DefaultBitRateKbps)
            => Encode(audio, path, bitRateKbps, 29);

        public static AacExportResult ExportRecording(AudioData audio, string path, int bitRateKbps = DefaultBitRateKbps)
            => Encode(audio, path, bitRateKbps, 600);

        static AacExportResult Encode(AudioData audio, string path, int bitRateKbps, int maximumSeconds)
        {
            if (!Supported) throw new PlatformNotSupportedException("M4A/M4R conversion requires the Windows x64 app and Windows Media Foundation.");
            if (audio == null) throw new ArgumentNullException(nameof(audio));
            if (audio.Channels < 1 || audio.Channels > 2) throw new ArgumentException("M4A/M4R conversion supports mono or stereo audio.", nameof(audio));
            if (bitRateKbps != 96 && bitRateKbps != 128 && bitRateKbps != 160 && bitRateKbps != 192)
                throw new ArgumentOutOfRangeException(nameof(bitRateKbps), "Choose AAC quality 96, 128, 160 or 192 kbps. The Windows AAC-LC encoder does not support 320 kbps.");
            string extension = System.IO.Path.GetExtension(path ?? "");
            bool ringtone = string.Equals(extension, ".m4r", StringComparison.OrdinalIgnoreCase);
            if (!ringtone && !string.Equals(extension, ".m4a", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a filename ending in .m4a or .m4r.", nameof(path));
            int limit = ringtone ? 29 : maximumSeconds;
            if (audio.Duration > limit + .000001)
                throw new ArgumentException(ringtone ? "M4R ringtone files are limited to 29 seconds. Choose a shorter loop or save the full source as M4A."
                    : maximumSeconds == 29 ? "Choose a loop of up to 29 seconds before exporting M4A." : "Full M4A recordings support up to ten minutes.", nameof(audio));
            path = System.IO.Path.GetFullPath(path);
            string directory = System.IO.Path.GetDirectoryName(path);
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("The selected export folder is unavailable. Choose an existing folder.");
            if (File.Exists(path)) throw new IOException("That audio filename already exists. Choose a new filename.");
            string temporary = System.IO.Path.Combine(directory, ".rtmn-" + Guid.NewGuid().ToString("N") + ".m4a");
            AacExportResult result = null; Exception failure = null;
            var worker = new Thread(() =>
            {
                try { result = EncodeNative(audio, temporary, bitRateKbps); }
                catch (Exception ex) { failure = ex; }
            }) { IsBackground = true, Name = "RingToneMeNow AAC conversion" };
            worker.SetApartmentState(ApartmentState.MTA);
            try
            {
                worker.Start(); worker.Join();
                if (failure != null) throw new IOException("AAC conversion failed: " + failure.Message, failure);
                if (result == null || !File.Exists(temporary) || new FileInfo(temporary).Length < 128)
                    throw new IOException("The Windows AAC encoder did not produce a complete audio file.");
                // File.Move is intentionally non-overwriting, including a destination created during encoding.
                File.Move(temporary, path); result.Path = path; result.FileBytes = new FileInfo(path).Length;
                return result;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        static AacExportResult EncodeNative(AudioData audio, string path, int bitRateKbps)
        {
            IntPtr attributes = IntPtr.Zero, outputType = IntPtr.Zero, inputType = IntPtr.Zero, writer = IntPtr.Zero;
            bool com = false, media = false;
            try
            {
                Check(CoInitializeEx(IntPtr.Zero, 0), "initialize the AAC worker"); com = true;
                Check(MFStartup(0x00020070, 0), "start Windows Media Foundation"); media = true;
                Check(MFCreateAttributes(out attributes, 1), "create container settings");
                SetGuid(attributes, ContainerType, Mpeg4Container);
                Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, attributes, out writer), "create the M4A container");
                int rate = audio.SampleRate == 44100 || audio.SampleRate == 88200 || audio.SampleRate == 176400 ? 44100 : 48000;
                Check(MFCreateMediaType(out outputType), "create AAC output format");
                SetGuid(outputType, MajorType, AudioType); SetGuid(outputType, Subtype, AacType);
                SetInt(outputType, Channels, audio.Channels); SetInt(outputType, SampleRate, rate);
                SetInt(outputType, BitsPerSample, 16); SetInt(outputType, AverageBytes, bitRateKbps * 1000 / 8);
                SetInt(outputType, AacPayload, 0); SetInt(outputType, AacProfile, 0x29);
                Check(Method<AddStream>(writer, 3)(writer, outputType, out int stream), "select AAC-LC encoding");
                Check(MFCreateMediaType(out inputType), "create PCM input format");
                SetGuid(inputType, MajorType, AudioType); SetGuid(inputType, Subtype, PcmType);
                SetInt(inputType, Channels, audio.Channels); SetInt(inputType, SampleRate, audio.SampleRate);
                SetInt(inputType, BitsPerSample, 16); SetInt(inputType, BlockAlignment, audio.Channels * 2);
                SetInt(inputType, AverageBytes, audio.SampleRate * audio.Channels * 2);
                // The sink writer inserts Windows' audio resampler when input and output rates differ.
                Check(Method<SetInputType>(writer, 4)(writer, stream, inputType, IntPtr.Zero), "accept the source PCM format");
                Check(Method<NoArguments>(writer, 5)(writer), "begin AAC encoding");
                const int blockFrames = 8192;
                var pcm = new short[blockFrames * audio.Channels];
                for (int first = 0; first < audio.FrameCount; first += blockFrames)
                {
                    int frames = Math.Min(blockFrames, audio.FrameCount - first), count = frames * audio.Channels;
                    for (int i = 0; i < count; i++)
                    {
                        float value = Math.Max(-1, Math.Min(1, audio.Samples[first * audio.Channels + i]));
                        pcm[i] = value <= -1 ? short.MinValue : (short)Math.Round(value * short.MaxValue);
                    }
                    WriteBlock(writer, stream, pcm, count, first, frames, audio.SampleRate);
                }
                Check(Method<StreamOnly>(writer, 9)(writer, stream), "finish the audio stream");
                Check(Method<NoArguments>(writer, 11)(writer), "finalize the AAC container");
                return new AacExportResult { BitRateKbps = bitRateKbps, SampleRate = rate, Channels = audio.Channels,
                    DurationSeconds = audio.Duration, EncoderName = "Windows Media Foundation AAC-LC" };
            }
            catch (DllNotFoundException ex)
            { throw new PlatformNotSupportedException("Windows Media Foundation is unavailable. Windows N editions need the Media Feature Pack for AAC conversion.", ex); }
            finally
            {
                Release(ref writer); Release(ref inputType); Release(ref outputType); Release(ref attributes);
                if (media) MFShutdown(); if (com) CoUninitialize();
            }
        }

        static void WriteBlock(IntPtr writer, int stream, short[] pcm, int count, int first, int frames, int rate)
        {
            IntPtr buffer = IntPtr.Zero, sample = IntPtr.Zero; bool locked = false;
            try
            {
                Check(MFCreateMemoryBuffer(count * 2, out buffer), "allocate PCM buffer");
                Check(Method<LockBuffer>(buffer, 3)(buffer, out IntPtr bytes, out int maximum, out int current), "lock PCM buffer"); locked = true;
                Marshal.Copy(pcm, 0, bytes, count);
                Check(Method<NoArguments>(buffer, 4)(buffer), "unlock PCM buffer"); locked = false;
                Check(Method<SetInteger>(buffer, 6)(buffer, count * 2), "set PCM buffer length");
                Check(MFCreateSample(out sample), "create audio sample");
                Check(Method<SetPointer>(sample, 42)(sample, buffer), "attach PCM buffer");
                long start = (long)first * 10000000 / rate, end = (long)(first + frames) * 10000000 / rate;
                Check(Method<SetLong>(sample, 36)(sample, start), "timestamp PCM sample");
                Check(Method<SetLong>(sample, 38)(sample, end - start), "set PCM sample duration");
                Check(Method<WriteSample>(writer, 6)(writer, stream, sample), "encode PCM sample");
            }
            finally
            {
                if (locked) Method<NoArguments>(buffer, 4)(buffer);
                Release(ref sample); Release(ref buffer);
            }
        }

        static void SetGuid(IntPtr value, Guid key, Guid data) => Check(Method<SetGuidValue>(value, 24)(value, ref key, ref data), "set audio format");
        static void SetInt(IntPtr value, Guid key, int data) => Check(Method<SetIntValue>(value, 21)(value, ref key, data), "set audio format");
        static void Check(int result, string operation)
        { if (result < 0) throw new COMException("Windows could not " + operation + " (0x" + result.ToString("X8") + ").", result); }
        static T Method<T>(IntPtr value, int slot) where T : Delegate
            => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(value), slot * IntPtr.Size));
        static void Release(ref IntPtr value)
        { if (value != IntPtr.Zero) { Method<ReleasePointer>(value, 2)(value); value = IntPtr.Zero; } }

        static readonly Guid MajorType = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
            AudioType = new Guid("73647561-0000-0010-8000-00aa00389b71"), AacType = new Guid("00001610-0000-0010-8000-00aa00389b71"), PcmType = new Guid("00000001-0000-0010-8000-00aa00389b71"),
            Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), SampleRate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"),
            AverageBytes = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731"), BlockAlignment = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d"), BitsPerSample = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"),
            AacPayload = new Guid("bfbabe79-7434-4d1c-94f0-72a3b9e17188"), AacProfile = new Guid("7632f0e6-9538-4d61-acda-ea29c8c14456"),
            ContainerType = new Guid("150ff23f-4abc-478b-ac4f-e1916fba1cca"), Mpeg4Container = new Guid("dc6cd05d-b9d0-40ef-bd35-fa622c1ab28a");

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetGuidValue(IntPtr value, ref Guid key, ref Guid data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetIntValue(IntPtr value, ref Guid key, int data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int AddStream(IntPtr value, IntPtr mediaType, out int stream);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetInputType(IntPtr value, int stream, IntPtr mediaType, IntPtr attributes);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int NoArguments(IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int StreamOnly(IntPtr value, int stream);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int WriteSample(IntPtr value, int stream, IntPtr sample);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int LockBuffer(IntPtr value, out IntPtr data, out int maximum, out int length);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetInteger(IntPtr value, int data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetPointer(IntPtr value, IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetLong(IntPtr value, long data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint ReleasePointer(IntPtr value);
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint flags);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("mfplat.dll", ExactSpelling = true)] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll", ExactSpelling = true)] static extern int MFShutdown();
        [DllImport("mfplat.dll", ExactSpelling = true)] static extern int MFCreateAttributes(out IntPtr attributes, int initialSize);
        [DllImport("mfplat.dll", ExactSpelling = true)] static extern int MFCreateMediaType(out IntPtr mediaType);
        [DllImport("mfplat.dll", ExactSpelling = true)] static extern int MFCreateMemoryBuffer(int maximum, out IntPtr buffer);
        [DllImport("mfplat.dll", ExactSpelling = true)] static extern int MFCreateSample(out IntPtr sample);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int MFCreateSinkWriterFromURL(string url, IntPtr stream, IntPtr attributes, out IntPtr writer);
    }
}

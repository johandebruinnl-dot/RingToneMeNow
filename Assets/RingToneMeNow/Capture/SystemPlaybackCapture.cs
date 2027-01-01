using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using RingToneMeNow.Import;

namespace RingToneMeNow.Capture
{
    /// <summary>
    /// Captures the default Windows multimedia RENDER endpoint with WASAPI shared-mode loopback.
    /// No microphone/capture endpoint is opened. All COM work and packet processing live on one worker.
    /// </summary>
    public sealed class SystemPlaybackCapture : IDisposable
    {
        public const int MaxSupportedSeconds = 600;
        public const int MaximumSeconds = MaxSupportedSeconds;
        private readonly object gate = new object();
        private readonly ManualResetEventSlim ready = new ManualResetEventSlim(false);
        private readonly ManualResetEventSlim stop = new ManualResetEventSlim(false);
        private readonly Stopwatch clock = new Stopwatch();
        private PcmCaptureBuffer buffer;
        private ImportedAudio completedAudio;
        private Thread worker;
        private volatile bool recording;
        private volatile bool hasSignal;
        private string error;
        private string deviceName = "Default Windows playback device";
        private double lastSignal;
        private float peak;
        private long peakTick;
        private int channels, sampleRate;
        private volatile bool reachedLimit;
        private bool downmixed, disposed;

        public static bool Supported => Environment.OSVersion.Platform == PlatformID.Win32NT;
        public int LimitSeconds { get; }
        public bool ReachedLimit => reachedLimit;
        public bool IsRecording => recording;
        public bool HasSignal => hasSignal;
        public double ElapsedSeconds => Math.Min(LimitSeconds, clock.Elapsed.TotalSeconds);
        public double LastSignalSeconds { get { lock (gate) return lastSignal; } }
        public string Error { get { lock (gate) return error; } }
        public string DeviceName { get { lock (gate) return deviceName; } }
        public float PeakLevel
        {
            get
            {
                lock (gate)
                {
                    double age = (Stopwatch.GetTimestamp() - peakTick) / (double)Stopwatch.Frequency;
                    return peak * (float)Math.Exp(-Math.Max(0, age) * 4);
                }
            }
        }

        public SystemPlaybackCapture(int limitSeconds = 300)
        {
            PcmCaptureBuffer.ValidateLimit(limitSeconds);
            LimitSeconds = limitSeconds;
        }

        public void Start()
        {
            if (disposed) throw new ObjectDisposedException(nameof(SystemPlaybackCapture));
            if (!Supported) throw new PlatformNotSupportedException("System playback recording is available in the Windows app.");
            if (worker != null && worker.IsAlive) throw new InvalidOperationException("System playback recording is already running.");
            lock (gate)
            {
                buffer = null; completedAudio = null; channels = sampleRate = 0; error = null;
                hasSignal = false; downmixed = false; peak = 0; peakTick = 0; lastSignal = 0; reachedLimit = false;
            }
            ready.Reset(); stop.Reset(); clock.Reset();
            worker = new Thread(CaptureWorker) { IsBackground = true, Name = "RingToneMeNow WASAPI system playback" };
            worker.SetApartmentState(ApartmentState.STA);
            recording = true;
            worker.Start();
            if (!ready.Wait(5000))
            {
                stop.Set();
                throw new TimeoutException("Windows did not open the default playback device within five seconds.");
            }
            if (Error != null)
            {
                worker.Join(3000);
                throw new InvalidOperationException(Error);
            }
        }

        /// <summary>Stops promptly even when no playback packets arrive. Silence/no playback returns zero/empty PCM.</summary>
        public ImportedAudio Stop()
        {
            if (worker == null) throw new InvalidOperationException("Start system playback recording first.");
            stop.Set();
            if (worker.IsAlive && !worker.Join(5000))
                throw new TimeoutException("Windows is taking too long to close the playback device. Try restarting the app.");
            if (Error != null) throw new InvalidOperationException(Error);
            lock (gate)
            {
                if (completedAudio != null) return completedAudio;
                var samples = buffer == null ? Array.Empty<float>() : buffer.Complete();
                completedAudio = new ImportedAudio { Samples = samples, SampleRate = sampleRate, Channels = channels,
                    Name = "System playback " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"),
                    Note = !hasSignal ? "No audible system playback detected. Play audio through " + deviceName + " and record again."
                        : "Windows system playback from " + deviceName + (downmixed ? "; multichannel output downmixed to stereo." : "; captured locally.") };
                return completedAudio;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            stop.Set();
            bool joined = worker == null || !worker.IsAlive || worker.Join(5000);
            if (joined)
            {
                lock (gate) { buffer?.Clear(); buffer = null; completedAudio = null; }
                ready.Dispose(); stop.Dispose();
            }
        }

        private void CaptureWorker()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioClient client = null;
            IAudioCaptureClient capture = null;
            IntPtr formatPointer = IntPtr.Zero;
            bool comInitialized = false, started = false;
            try
            {
                int initialize = CoInitializeEx(IntPtr.Zero, 2); // Apartment threaded, wholly owned by this worker.
                Check(initialize, "initialize Windows audio COM");
                comInitialized = true;
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                Check(enumerator.GetDefaultAudioEndpoint(0, 1, out device), "find the default Windows playback device"); // eRender, eMultimedia
                Check(device.GetId(out string endpointId), "identify the Windows playback device");
                lock (gate) deviceName = ReadDeviceName(device);
                Guid audioClientId = typeof(IAudioClient).GUID;
                Check(device.Activate(ref audioClientId, 23, IntPtr.Zero, out object clientObject), "open the Windows playback device");
                client = (IAudioClient)clientObject;
                Check(client.GetMixFormat(out formatPointer), "read the Windows playback format");
                var format = WasapiWaveFormat.FromPointer(formatPointer);
                channels = format.OutputChannels; sampleRate = format.SampleRate; downmixed = format.Channels > 2;
                buffer = new PcmCaptureBuffer(sampleRate, channels, LimitSeconds);
                Guid session = Guid.Empty;
                Check(client.Initialize(0, 0x00020000, 10000000, 0, formatPointer, ref session), "start WASAPI loopback");
                Guid captureId = typeof(IAudioCaptureClient).GUID;
                Check(client.GetService(ref captureId, out object captureObject), "read the system playback stream");
                capture = (IAudioCaptureClient)captureObject;
                Check(client.Start(), "start system playback recording");
                started = true; clock.Start(); ready.Set();
                bool firstPacket = true;
                ulong expectedPosition = 0;
                double nextEndpointCheck = 1;
                while (!stop.IsSet && clock.Elapsed.TotalSeconds < LimitSeconds)
                {
                    ReadPackets(capture, format, ref firstPacket, ref expectedPosition);
                    if (buffer.IsFull) break;
                    if (clock.Elapsed.TotalSeconds >= nextEndpointCheck)
                    {
                        CheckDefaultEndpoint(enumerator, endpointId);
                        nextEndpointCheck = clock.Elapsed.TotalSeconds + 1;
                    }
                    stop.Wait(5);
                }
                // Consume already-delivered packets before stopping, but never wait for playback to resume.
                ReadPackets(capture, format, ref firstPacket, ref expectedPosition);
                reachedLimit = clock.Elapsed.TotalSeconds >= LimitSeconds || buffer.IsFull;
            }
            catch (Exception ex)
            {
                lock (gate) error = "System playback recording stopped: " + ex.Message + " Check the default Windows output device and try again.";
            }
            finally
            {
                clock.Stop(); recording = false;
                if (started && client != null) { try { client.Stop(); } catch { } }
                Release(capture); Release(client); Release(device); Release(enumerator);
                if (formatPointer != IntPtr.Zero) Marshal.FreeCoTaskMem(formatPointer);
                if (comInitialized) CoUninitialize();
                ready.Set();
            }
        }

        private void ReadPackets(IAudioCaptureClient capture, WasapiWaveFormat format, ref bool firstPacket, ref ulong expectedPosition)
        {
            Check(capture.GetNextPacketSize(out uint packetFrames), "query system playback packets");
            while (packetFrames > 0)
            {
                int result = capture.GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong position, out ulong timestamp);
                Check(result, "read a system playback packet");
                if (frames == 0) break;
                try
                {
                    // The first packet can carry DATA_DISCONTINUITY as part of starting the stream.
                    if (!firstPacket && (flags & 1) != 0)
                        throw new InvalidOperationException("Windows dropped playback samples. Close heavy applications and record again.");
                    if (!firstPacket && (flags & 4) == 0 && position > expectedPosition)
                    {
                        ulong gap = position - expectedPosition;
                        int available = buffer.RemainingFrames;
                        int padding = (int)Math.Min((ulong)Math.Max(0, available), gap);
                        Append(new float[padding * channels]);
                    }
                    int remaining = buffer.RemainingFrames;
                    int take = (int)Math.Min(frames, (uint)Math.Max(0, remaining));
                    if (take > 0) Append(format.ConvertPacket(data, take, (flags & 2) != 0));
                    expectedPosition = position + frames; firstPacket = false;
                }
                finally { Check(capture.ReleaseBuffer(frames), "release a system playback packet"); }
                if (buffer.IsFull) break;
                Check(capture.GetNextPacketSize(out packetFrames), "query system playback packets");
            }
        }

        private void Append(float[] samples)
        {
            if (samples.Length == 0) return;
            float maximum = 0;
            for (int i = 0; i < samples.Length; i++) maximum = Math.Max(maximum, Math.Abs(samples[i]));
            lock (gate)
            {
                buffer.Append(samples);
                peak = maximum; peakTick = Stopwatch.GetTimestamp();
                if (maximum > .0005f) { hasSignal = true; lastSignal = clock.Elapsed.TotalSeconds; }
            }
        }

        private static string ReadDeviceName(IMMDevice device)
        {
            IPropertyStore store = null;
            try
            {
                if (device.OpenPropertyStore(0, out store) < 0) return "Default Windows playback device";
                var key = new PropertyKey { formatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), propertyId = 14 };
                if (store.GetValue(ref key, out PropVariant value) < 0) return "Default Windows playback device";
                try { return value.type == 31 ? Marshal.PtrToStringUni(value.pointer) ?? "Default Windows playback device" : "Default Windows playback device"; }
                finally { PropVariantClear(ref value); }
            }
            catch { return "Default Windows playback device"; }
            finally { Release(store); }
        }

        private static void CheckDefaultEndpoint(IMMDeviceEnumerator enumerator, string selectedId)
        {
            IMMDevice current = null;
            try
            {
                Check(enumerator.GetDefaultAudioEndpoint(0, 1, out current), "find the active Windows playback device");
                Check(current.GetId(out string currentId), "identify the active Windows playback device");
                if (!string.Equals(currentId, selectedId, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The default Windows playback device changed during recording. Start a new recording on the new output device.");
            }
            finally { Release(current); }
        }

        private static void Check(int result, string operation)
        {
            if (result < 0) throw new COMException("Could not " + operation + " (0x" + result.ToString("X8") + ").", result);
        }
        private static void Release(object instance) { if (instance != null && Marshal.IsComObject(instance)) Marshal.ReleaseComObject(instance); }

        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint apartment);
        [DllImport("ole32.dll")] private static extern void CoUninitialize();
        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
        [StructLayout(LayoutKind.Sequential)] private struct PropertyKey { public Guid formatId; public uint propertyId; }
        [StructLayout(LayoutKind.Explicit, Size = 24)] private struct PropVariant { [FieldOffset(0)] public ushort type; [FieldOffset(8)] public IntPtr pointer; }
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumeratorComObject { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, uint states, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr callback);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr callback);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr activation, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
            [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out uint state);
        }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
            [PreserveSig] int Commit();
        }
        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            [PreserveSig] int Initialize(int mode, uint flags, long duration, long periodicity, IntPtr format, ref Guid session);
            [PreserveSig] int GetBufferSize(out uint frames);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint frames);
            [PreserveSig] int IsFormatSupported(int mode, IntPtr format, out IntPtr closest);
            [PreserveSig] int GetMixFormat(out IntPtr format);
            [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr handle);
            [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }
        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong performancePosition);
            [PreserveSig] int ReleaseBuffer(uint frames);
            [PreserveSig] int GetNextPacketSize(out uint frames);
        }
    }
}

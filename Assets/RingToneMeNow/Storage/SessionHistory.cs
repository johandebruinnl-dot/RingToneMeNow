using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using RingToneMeNow.Core;

namespace RingToneMeNow.Storage
{
    public sealed class SessionEntry
    {
        public string Id { get; internal set; }
        public string Name { get; internal set; }
        public string SourcePath { get; internal set; }
        public string SessionPath { get; internal set; }
        public DateTime CreatedUtc { get; internal set; }
        public DateTime UpdatedUtc { get; internal set; }
        public double SourceDuration { get; internal set; }
        public string SourceDetails { get; internal set; }
    }

    public sealed class RestoredSession
    {
        public SessionEntry Entry { get; internal set; }
        public AudioData Audio { get; internal set; }
        public AnalysisResult Analysis { get; internal set; }
        public int StartFrame { get; internal set; }
        public int EndFrame { get; internal set; }
        public int Selected { get; internal set; }
        public bool Crossfade { get; internal set; }
    }

    /// <summary>Local full-source history. PCM16 WAV is written once; changing a selection updates
    /// only atomic XML metadata. A trusted pre-existing PCM16 source backup can be referenced.
    /// Neither a short export nor a generated demo overwrites an earlier source/session.</summary>
    public sealed class SessionHistory
    {
        private const int MaximumValues = 600 * 96000 * 2;
        private readonly string root;
        private readonly string sourceRootAlias, sourceRootDirectory;
        public string RootDirectory => root;
        public SessionHistory(string rootDirectory, string sourceRootAlias = null, string sourceRootDirectory = null)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory)) throw new ArgumentException("Choose a session history folder.", nameof(rootDirectory));
            root = Path.GetFullPath(rootDirectory);
            if ((sourceRootAlias == null) != (sourceRootDirectory == null))
                throw new ArgumentException("A source root alias needs both the recorded root and its actual data directory.");
            if (sourceRootAlias != null)
            {
                this.sourceRootAlias = DirectoryPrefix(sourceRootAlias);
                this.sourceRootDirectory = DirectoryPrefix(sourceRootDirectory);
            }
            Directory.CreateDirectory(root);
        }

        static string DirectoryPrefix(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        string ResolveSourcePath(string path)
        {
            string full = Path.GetFullPath(path);
            // Only an explicitly configured root alias is translated. Never search by filename.
            if (sourceRootAlias != null && full.StartsWith(sourceRootAlias, StringComparison.OrdinalIgnoreCase))
            {
                string candidate = Path.GetFullPath(Path.Combine(sourceRootDirectory, full.Substring(sourceRootAlias.Length)));
                if (candidate.StartsWith(sourceRootDirectory, StringComparison.OrdinalIgnoreCase) && File.Exists(candidate)) return candidate;
            }
            return full;
        }

        public IReadOnlyList<SessionEntry> List()
        {
            var entries = new List<SessionEntry>();
            if (!Directory.Exists(root)) return entries;
            foreach (string directory in Directory.GetDirectories(root))
            {
                string path = Path.Combine(directory, "session.xml");
                if (!File.Exists(path)) continue;
                try { entries.Add(ReadEntry(ReadDocument(path).Root, path)); }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is XmlException || ex is ArgumentException || ex is FormatException || ex is OverflowException)
                { /* One damaged history item does not hide the other recoverable sessions. */ }
            }
            entries.Sort((a, b) => b.UpdatedUtc.CompareTo(a.UpdatedUtc));
            return entries;
        }

        public SessionEntry Save(AudioData source, string name, AnalysisResult analysis, int startFrame,
            int endFrame, int selected, bool crossfade, string existingSourcePath = null, string sourceDetails = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.Duration > 600.1 || source.Samples.Length > MaximumValues)
                throw new ArgumentException("Session history accepts complete sources up to ten minutes within the PCM memory limit.", nameof(source));
            analysis = analysis ?? new AnalysisResult { Summary = "Saved source; loop analysis has not run.", Classification = "pending" };
            ValidateRange(startFrame, endFrame, source.FrameCount);
            if (selected < -1 || selected >= analysis.Candidates.Count) throw new ArgumentOutOfRangeException(nameof(selected));
            ValidateAnalysisScope(analysis, source.FrameCount);
            foreach (LoopCandidate candidate in analysis.Candidates) ValidateRange(candidate.StartFrame, candidate.EndFrame, source.FrameCount);

            string sourcePath = null;
            if (!string.IsNullOrWhiteSpace(existingSourcePath))
            {
                string possible = ResolveSourcePath(existingSourcePath);
                if (File.Exists(possible))
                {
                    try
                    {
                        var header = ReadWaveHeader(possible);
                        if (header.Rate == source.SampleRate && header.Channels == source.Channels && header.Frames == source.FrameCount)
                            sourcePath = possible;
                    }
                    catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is OverflowException) { }
                }
            }
            SessionEntry entry = null;
            if (sourcePath != null)
                foreach (SessionEntry saved in List())
                    if (string.Equals(saved.SourcePath, sourcePath, StringComparison.OrdinalIgnoreCase)) { entry = saved; break; }
            DateTime now = DateTime.UtcNow;
            if (entry == null)
            {
                string id = Guid.NewGuid().ToString("N"), folder = Path.Combine(root, id);
                Directory.CreateDirectory(folder);
                entry = new SessionEntry { Id = id, SessionPath = Path.Combine(folder, "session.xml"), CreatedUtc = now };
                if (sourcePath == null)
                {
                    sourcePath = Path.Combine(folder, "source.wav");
                    AtomicWrite(sourcePath, stream => WaveWriter.Write(stream, source));
                }
            }
            entry.Name = string.IsNullOrWhiteSpace(name) ? "Untitled audio" : name;
            entry.SourceDetails = sourceDetails ?? entry.SourceDetails ?? "Source encoding metadata unavailable.";
            entry.SourcePath = sourcePath; entry.UpdatedUtc = now; entry.SourceDuration = source.Duration;
            string storedPath = string.Equals(Path.GetDirectoryName(sourcePath), Path.GetDirectoryName(entry.SessionPath), StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileName(sourcePath) : sourcePath;
            var document = new XDocument(new XElement("ringtone-session", new XAttribute("version", 1),
                new XAttribute("id", entry.Id), new XAttribute("name", entry.Name),
                new XAttribute("createdUtc", entry.CreatedUtc.ToString("O", CultureInfo.InvariantCulture)),
                new XAttribute("updatedUtc", now.ToString("O", CultureInfo.InvariantCulture)),
                new XElement("sourceDetails", entry.SourceDetails),
                new XElement("source", new XAttribute("path", storedPath), new XAttribute("format", "PCM16 WAV"),
                    new XAttribute("sampleRate", source.SampleRate), new XAttribute("channels", source.Channels),
                    new XAttribute("frames", source.FrameCount), new XAttribute("seconds", D(source.Duration))),
                new XElement("selection", new XAttribute("startFrame", startFrame), new XAttribute("endFrame", endFrame),
                    new XAttribute("selected", selected), new XAttribute("crossfade", crossfade)),
                new XElement("analysis", new XAttribute("tempoBpm", D(analysis.TempoBpm)),
                    new XAttribute("confidence", D(analysis.Confidence)), new XAttribute("classification", analysis.Classification ?? ""),
                    analysis.RangeStartFrame.HasValue ? new XAttribute("rangeStartFrame", analysis.RangeStartFrame.Value) : null,
                    analysis.RangeEndFrame.HasValue ? new XAttribute("rangeEndFrame", analysis.RangeEndFrame.Value) : null,
                    new XAttribute("hasTentativeCandidates", analysis.HasTentativeCandidates), new XElement("summary", analysis.Summary ?? ""),
                    new XElement("candidates", analysis.Candidates.Select(c => new XElement("candidate",
                        new XAttribute("startFrame", c.StartFrame), new XAttribute("endFrame", c.EndFrame),
                        new XAttribute("score", D(c.Score)), new XAttribute("seamScore", D(c.SeamScore)),
                        new XAttribute("structureScore", D(c.StructureScore)), new XAttribute("rhythmScore", D(c.RhythmScore)),
                        new XAttribute("beats", c.Beats), new XAttribute("confidence", D(c.Confidence)),
                        new XAttribute("isTentative", c.IsTentative), new XAttribute("tempoBpm", D(c.TempoBpm)),
                        new XElement("method", c.Method ?? ""), new XElement("reason", c.Reason ?? "")))))));
            AtomicWrite(entry.SessionPath, stream => document.Save(stream));
            return entry;
        }

        public RestoredSession Load(SessionEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            return Load(entry.SessionPath);
        }

        public RestoredSession Load(string sessionPath)
        {
            if (string.IsNullOrWhiteSpace(sessionPath)) throw new ArgumentException("Choose a saved session.", nameof(sessionPath));
            sessionPath = Path.GetFullPath(sessionPath);
            XElement document = ReadDocument(sessionPath).Root;
            SessionEntry entry = ReadEntry(document, sessionPath);
            if (!File.Exists(entry.SourcePath)) throw new FileNotFoundException("The complete source recording for this session is missing.", entry.SourcePath);
            AudioData audio = ReadWave(entry.SourcePath);
            XElement source = Required(document, "source"), selection = Required(document, "selection"), info = Required(document, "analysis");
            if (I(source, "frames") != audio.FrameCount || I(source, "sampleRate") != audio.SampleRate || I(source, "channels") != audio.Channels)
                throw new InvalidDataException("The saved source WAV no longer matches its session metadata.");
            int start = I(selection, "startFrame"), end = I(selection, "endFrame"), selected = I(selection, "selected");
            ValidateRange(start, end, audio.FrameCount);
            var candidates = new List<LoopCandidate>();
            foreach (XElement candidate in Required(info, "candidates").Elements("candidate"))
            {
                if (candidates.Count >= 100) throw new InvalidDataException("The session has too many loop candidates.");
                int first = I(candidate, "startFrame"), last = I(candidate, "endFrame"); ValidateRange(first, last, audio.FrameCount);
                candidates.Add(new LoopCandidate { StartFrame = first, EndFrame = last, Score = N(candidate, "score"),
                    SeamScore = N(candidate, "seamScore"), StructureScore = N(candidate, "structureScore"), RhythmScore = N(candidate, "rhythmScore"),
                    Beats = I(candidate, "beats"), Confidence = N(candidate, "confidence"), IsTentative = B(candidate, "isTentative"),
                    TempoBpm = N(candidate, "tempoBpm"), Method = Required(candidate, "method").Value, Reason = Required(candidate, "reason").Value });
            }
            if (selected < -1 || selected >= candidates.Count) throw new InvalidDataException("The saved candidate selection is invalid.");
            int? rangeStart = info.Attribute("rangeStartFrame") == null ? (int?)null : I(info, "rangeStartFrame");
            int? rangeEnd = info.Attribute("rangeEndFrame") == null ? (int?)null : I(info, "rangeEndFrame");
            var restoredAnalysis = new AnalysisResult { Candidates = candidates,
                TempoBpm = N(info, "tempoBpm"), Confidence = N(info, "confidence"), Classification = A(info, "classification"),
                RangeStartFrame = rangeStart, RangeEndFrame = rangeEnd,
                HasTentativeCandidates = B(info, "hasTentativeCandidates"), Summary = Required(info, "summary").Value };
            try { ValidateAnalysisScope(restoredAnalysis, audio.FrameCount); }
            catch (ArgumentException ex) { throw new InvalidDataException("The saved analysis range is invalid.", ex); }
            return new RestoredSession { Entry = entry, Audio = audio, StartFrame = start, EndFrame = end, Selected = selected,
                Crossfade = B(selection, "crossfade"), Analysis = restoredAnalysis };
        }

        static void ValidateAnalysisScope(AnalysisResult analysis, int totalFrames)
        {
            if (analysis.RangeStartFrame.HasValue != analysis.RangeEndFrame.HasValue)
                throw new ArgumentException("A bounded analysis needs both source endpoints.");
            if (!analysis.RangeStartFrame.HasValue) return;
            int first = analysis.RangeStartFrame.Value, last = analysis.RangeEndFrame.Value;
            ValidateRange(first, last, totalFrames);
            foreach (var candidate in analysis.Candidates)
                if (candidate.StartFrame < first || candidate.EndFrame > last)
                    throw new ArgumentException("A loop idea lies outside its analyzed selection.");
        }

        private static XDocument ReadDocument(string path)
        {
            if (new FileInfo(path).Length > 4 * 1024 * 1024) throw new InvalidDataException("The session metadata is unexpectedly large.");
            using (var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                return XDocument.Load(reader);
        }

        private SessionEntry ReadEntry(XElement document, string path)
        {
            if (document == null || document.Name != "ringtone-session" || A(document, "version") != "1")
                throw new InvalidDataException("This session format is not supported.");
            string stored = A(Required(document, "source"), "path");
            return new SessionEntry { Id = A(document, "id"), Name = A(document, "name"), SessionPath = Path.GetFullPath(path),
                SourcePath = ResolveSourcePath(Path.IsPathRooted(stored) ? stored : Path.Combine(Path.GetDirectoryName(path), stored)),
                CreatedUtc = DateTime.Parse(A(document, "createdUtc"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                UpdatedUtc = DateTime.Parse(A(document, "updatedUtc"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                SourceDuration = N(Required(document, "source"), "seconds"),
                SourceDetails = document.Element("sourceDetails")?.Value ?? "Source encoding metadata unavailable." };
        }

        private sealed class WaveHeader { public int Channels, Rate, Frames, DataBytes; public long DataOffset; }
        private static WaveHeader ReadWaveHeader(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var reader = new BinaryReader(stream))
            {
                if (stream.Length < 44 || stream.Length > (long)MaximumValues * 2 + 4096) throw new InvalidDataException("The saved source WAV size is invalid.");
                if (reader.ReadUInt32() != 0x46464952) throw new InvalidDataException("The saved source is not a RIFF WAV.");
                long limit = reader.ReadUInt32() + 8L;
                if (limit > stream.Length || reader.ReadUInt32() != 0x45564157) throw new InvalidDataException("The saved source WAV is truncated.");
                int channels = 0, rate = 0; long offset = 0; int bytes = 0;
                while (stream.Position + 8 <= limit)
                {
                    uint chunk = reader.ReadUInt32(), size = reader.ReadUInt32(); long next = stream.Position + size;
                    if (next > limit || size > int.MaxValue) throw new InvalidDataException("The saved WAV contains a truncated chunk.");
                    if (chunk == 0x20746d66)
                    {
                        if (size < 16) throw new InvalidDataException("The saved WAV format is invalid.");
                        int tag = reader.ReadUInt16(); channels = reader.ReadUInt16(); rate = reader.ReadInt32();
                        int byteRate = reader.ReadInt32(), alignment = reader.ReadUInt16(), bits = reader.ReadUInt16();
                        if (tag != 1 || bits != 16 || channels < 1 || channels > 8 || rate < 8000 || rate > 192000 ||
                            alignment != channels * 2 || byteRate != rate * alignment)
                            throw new InvalidDataException("Session history requires an uncompressed PCM16 source WAV.");
                    }
                    else if (chunk == 0x61746164 && offset == 0) { offset = stream.Position; bytes = (int)size; }
                    stream.Position = next + (size & 1);
                }
                if (channels == 0 || offset == 0 || bytes == 0 || bytes % (channels * 2) != 0 || bytes / 2 > MaximumValues)
                    throw new InvalidDataException("The saved WAV contains no complete PCM16 frames.");
                int frames = bytes / channels / 2;
                if ((double)frames / rate > 600.1) throw new InvalidDataException("The saved source exceeds the ten-minute session limit.");
                return new WaveHeader { Channels = channels, Rate = rate, Frames = frames, DataOffset = offset, DataBytes = bytes };
            }
        }

        private static AudioData ReadWave(string path)
        {
            WaveHeader header = ReadWaveHeader(path);
            float[] samples = new float[header.DataBytes / 2];
            using (var stream = File.OpenRead(path))
            {
                stream.Position = header.DataOffset;
                byte[] buffer = new byte[65536]; int written = 0;
                while (written < samples.Length)
                {
                    int wanted = Math.Min(buffer.Length, (samples.Length - written) * 2), got = 0;
                    while (got < wanted) { int count = stream.Read(buffer, got, wanted - got); if (count == 0) throw new EndOfStreamException("The saved source audio is truncated."); got += count; }
                    for (int b = 0; b < wanted; b += 2) samples[written++] = (short)(buffer[b] | buffer[b + 1] << 8) / 32768f;
                }
            }
            return new AudioData(samples, header.Rate, header.Channels);
        }

        private static void AtomicWrite(string target, Action<Stream> write)
        {
            string temporary = target + ".saving-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536)) { write(stream); stream.Flush(true); }
                if (File.Exists(target)) File.Replace(temporary, target, null); else File.Move(temporary, target);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        private static string D(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentException("Session numbers must be finite.");
            return value.ToString("R", CultureInfo.InvariantCulture);
        }
        private static string A(XElement element, string name) => (string)element.Attribute(name) ?? throw new InvalidDataException("Session metadata is missing " + name + ".");
        private static XElement Required(XElement element, string name) => element.Element(name) ?? throw new InvalidDataException("Session metadata is missing " + name + ".");
        private static int I(XElement element, string name) => int.Parse(A(element, name), NumberStyles.Integer, CultureInfo.InvariantCulture);
        private static bool B(XElement element, string name) => bool.Parse(A(element, name));
        private static double N(XElement element, string name)
        {
            double value = double.Parse(A(element, name), NumberStyles.Float, CultureInfo.InvariantCulture);
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new InvalidDataException("Session metadata contains a non-finite number.");
            return value;
        }
        private static void ValidateRange(int start, int end, int frames)
        {
            if (start < 0 || end <= start || end > frames) throw new ArgumentOutOfRangeException(nameof(start), "The saved selection must remain inside its complete source audio.");
        }
    }
}

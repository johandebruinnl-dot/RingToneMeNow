using System.Security.Cryptography;
using System.Xml.Linq;
using RingToneMeNow.Core;
using RingToneMeNow.Storage;

internal static class AnalysisScopeChecks
{
    internal static void Run(string directory, AudioData audio, Action<bool, string> check)
    {
        var history = new SessionHistory(Path.Combine(directory, "analysis-scope"));
        int first = audio.SampleRate * 5, last = audio.SampleRate * 28;
        var result = LoopAnalyzer.AnalyzeRange(audio, first, last);
        check(result.Candidates.Count > 0, "Bounded music search produces session-test ideas");
        var entry = history.Save(audio, "Selection search", result, first, last, -1, true);
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(entry.SourcePath)));
        var reopened = new SessionHistory(history.RootDirectory).Load(entry.SessionPath);
        check(reopened.Analysis.RangeStartFrame == first && reopened.Analysis.RangeEndFrame == last &&
            reopened.Analysis.Candidates.All(c => c.StartFrame >= first && c.EndFrame <= last),
            "Selection search scope and absolute bounded candidates survive reopening");
        var changed = history.Save(audio, "Selection search", result, 0, audio.SampleRate, -1, false, entry.SourcePath);
        var edited = history.Load(changed);
        check(edited.StartFrame == 0 && edited.EndFrame == audio.SampleRate &&
            edited.Analysis.RangeStartFrame == first && edited.Analysis.RangeEndFrame == last,
            "Later manual edits stay independent of the saved search scope");
        check(changed.Id == entry.Id && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(entry.SourcePath))) == hash,
            "Scoped search and manual edits keep the source archive and session identity");
        var doc = XDocument.Load(entry.SessionPath);
        doc.Root.Element("analysis").Attribute("rangeStartFrame").Remove();
        doc.Root.Element("analysis").Attribute("rangeEndFrame").Remove();
        doc.Save(entry.SessionPath);
        var legacy = history.Load(entry.SessionPath);
        check(!legacy.Analysis.RangeStartFrame.HasValue && !legacy.Analysis.RangeEndFrame.HasValue,
            "Older sessions without scope attributes remain compatible");
        doc.Root.Element("analysis").SetAttributeValue("rangeStartFrame", first);
        doc.Save(entry.SessionPath);
        bool rejected = false;
        try { history.Load(entry.SessionPath); } catch (InvalidDataException) { rejected = true; }
        check(rejected, "A partially stored search scope is rejected without inventing a bound");
        var empty = LoopAnalyzer.AnalyzeRange(audio, first, first + audio.SampleRate);
        var emptyEntry = history.Save(audio, "Short selected region", empty, first, first + audio.SampleRate, -1, true, entry.SourcePath);
        var emptyRestored = history.Load(emptyEntry);
        check(emptyRestored.Analysis.Candidates.Count == 0 && emptyRestored.Analysis.RangeStartFrame == first &&
            emptyRestored.Analysis.RangeEndFrame == first + audio.SampleRate,
            "An empty scoped search retains its manual range and scope on disk");
    }
}

using System.Xml.Linq;
using RingToneMeNow.Core;
using RingToneMeNow.Storage;

internal static class SourceRootAliasChecks
{
    internal static void Run(string directory, AudioData audio, AnalysisResult analysis, Action<bool, string> check)
    {
        string test = Path.Combine(directory, "root-alias");
        string logical = Path.Combine(test, "logical-data"), physical = Path.Combine(test, "physical-data");
        string sessions = Path.Combine(physical, "Sessions"), recordings = Path.Combine(physical, "Recordings");
        Directory.CreateDirectory(recordings);
        string actualSource = Path.Combine(recordings, "same-name.wav");
        WaveWriter.Write(actualSource, audio);
        var original = new SessionHistory(sessions);
        var saved = original.Save(audio, "Existing root-alias session", analysis, 8000, 32000, -1, false, actualSource);
        string sourceHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(actualSource)));
        var document = XDocument.Load(saved.SessionPath);
        string recordedAlias = Path.Combine(logical, "Recordings", "same-name.wav");
        document.Root.Element("source").SetAttributeValue("path", recordedAlias); document.Save(saved.SessionPath);

        var aliased = new SessionHistory(sessions, logical, physical);
        var listed = aliased.List().Single();
        check(listed.Id == saved.Id && listed.SourcePath == actualSource && listed.SessionPath == saved.SessionPath,
            "An explicit data-root alias lists the existing physical source with the original session identity");
        var restored = aliased.Load(listed);
        check(restored.Audio.FrameCount == audio.FrameCount && restored.StartFrame == 8000 && restored.EndFrame == 32000 &&
            restored.Selected == -1 && !restored.Crossfade,
            "Loading aliased session metadata preserves full audio and manual selection");
        var updated = aliased.Save(restored.Audio, saved.Name, restored.Analysis, 9000, 33000, -1, true, recordedAlias);
        check(updated.Id == saved.Id && updated.SessionPath == saved.SessionPath && aliased.List().Count == 1 &&
            updated.SourcePath == actualSource && aliased.Load(updated).StartFrame == 9000,
            "Saving through the recorded root alias updates the same session instead of creating a duplicate");
        check(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(actualSource))) == sourceHash &&
            XDocument.Load(saved.SessionPath).Root.Element("source").Attribute("path").Value == actualSource,
            "Root alias updates preserve original source bytes and record the resolved source path");

        string externalDirectory = logical + "-outside"; Directory.CreateDirectory(Path.Combine(externalDirectory, "Recordings"));
        string externalSource = Path.Combine(externalDirectory, "Recordings", "same-name.wav");
        WaveWriter.Write(externalSource, audio);
        var external = aliased.Save(audio, "External same-name source", analysis, 8000, 32000, -1, false, externalSource);
        check(external.Id != saved.Id && aliased.Load(external).Entry.SourcePath == externalSource,
            "A same-named external source and root-prefix sibling are never remapped");
        var externalDocument = XDocument.Load(external.SessionPath);
        externalDocument.Root.Element("source").SetAttributeValue("path", Path.Combine(logical, "..", "logical-data-outside", "Recordings", "same-name.wav"));
        externalDocument.Save(external.SessionPath);
        check(aliased.Load(external).Entry.SourcePath == externalSource,
            "Traversal is normalized before root-boundary matching and cannot select an unrelated physical source");

        string wrongFolder = Path.Combine(physical, "other-recordings"); Directory.CreateDirectory(wrongFolder);
        WaveWriter.Write(Path.Combine(wrongFolder, "missing.wav"), audio);
        string missingSession = Path.Combine(sessions, "missing-relative-source"); Directory.CreateDirectory(missingSession);
        var missingDocument = XDocument.Load(saved.SessionPath);
        missingDocument.Root.SetAttributeValue("id", Guid.NewGuid().ToString("N"));
        string missingAlias = Path.Combine(logical, "Recordings", "missing.wav");
        missingDocument.Root.Element("source").SetAttributeValue("path", missingAlias);
        string missingPath = Path.Combine(missingSession, "session.xml"); missingDocument.Save(missingPath);
        var missingEntry = aliased.List().Single(entry => entry.SessionPath == missingPath);
        bool rejected = false;
        try { aliased.Load(missingEntry); } catch (FileNotFoundException) { rejected = true; }
        check(missingEntry.SourcePath == missingAlias && rejected,
            "A missing aliased relative target fails instead of falling back to another file with the same basename");
        bool incompleteRejected = false;
        try { new SessionHistory(Path.Combine(test, "incomplete"), logical, null); } catch (ArgumentException) { incompleteRejected = true; }
        check(incompleteRejected, "An incomplete source-root alias is rejected before history initialization");
    }
}

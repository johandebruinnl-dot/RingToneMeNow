using RingToneMeNow.Storage;

internal static class FullRecordingReferenceChecks
{
    internal static void Run(string directory, Action<bool, string> check)
    {
        string firstSource = Path.Combine(directory, "first", "source.wav");
        string secondSource = Path.Combine(directory, "second", "source.wav");
        string firstExport = Path.Combine(directory, "first-full.mp3");
        string secondExport = Path.Combine(directory, "second-full.mp3");
        File.WriteAllText(firstExport, "Reference fixture; no encoder is exercised.");
        File.WriteAllText(secondExport, "Reference fixture; no encoder is exercised.");
        object firstAudio = new object(), pendingAudio = new object();
        var references = new FullRecordingExportReferences();
        references.Remember(firstAudio, firstSource, firstExport);
        references.Remember(pendingAudio, secondSource, secondExport);
        check(references.ForSource(pendingAudio, secondSource) == secondExport &&
            references.ForSource(firstAudio, firstSource) == firstExport,
            "A pending recording's full export does not replace the previous editor source's export");
        check(references.ForSource(new object(), firstSource) == firstExport &&
            references.ForSource(new object(), secondSource) == secondExport,
            "Restoring either saved source resolves its own full export despite identical WAV filenames");
        check(references.ForSource(new object(), Path.Combine(directory, "other", "source.wav")) == "",
            "An unrelated history session never inherits the last full recording export");
        var startup = new FullRecordingExportReferences();
        startup.Remember(null, firstSource, firstExport);
        check(startup.ForSource(new object(), firstSource) == firstExport && startup.ForSource(new object(), secondSource) == "",
            "An explicit startup export belongs only to the requested restored source");
        object unarchivedAudio = new object();
        references.Remember(unarchivedAudio, null, firstExport);
        check(references.ForSource(unarchivedAudio, null) == firstExport && references.ForSource(new object(), null) == "",
            "An in-memory source retains its own successful export without lending it to other recordings");
        File.Delete(secondExport);
        check(references.ForSource(pendingAudio, secondSource) == "" && references.ForSource(new object(), secondSource) == "" &&
            references.ForSource(firstAudio, firstSource) == firstExport,
            "A removed export is no longer presented as saved and does not affect another source");
    }
}

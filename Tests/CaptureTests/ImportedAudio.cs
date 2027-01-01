// DTO only. The production importer itself depends on Unity, while capture is portable C#.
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
}

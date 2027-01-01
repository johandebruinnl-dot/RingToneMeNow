using System;
using System.IO;

namespace RingToneMeNow.Import
{
    public static class AudioFilePathInput
    {
        public static string Resolve(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) throw new IOException("Click Browse and select an audio file, or enter its complete filename, including .wav or .mp3.");
            string path = Path.GetFullPath(input.Trim().Trim('"'));
            if (Directory.Exists(path))
                throw new IOException("This is a folder, not an audio file. Click Browse, open this folder, and select a WAV or MP3 file inside it. Export folder settings chooses where new files are saved.");
            if (!File.Exists(path))
                throw new FileNotFoundException("That audio file was not found. Click Browse to select an existing file; a folder path alone is not enough.");
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension != ".wav" && extension != ".mp3" && extension != ".mp4" && extension != ".m4v")
                throw new InvalidDataException("Choose a WAV or MP3 audio file. MP4/M4V import is experimental.");
            return path;
        }
    }
}

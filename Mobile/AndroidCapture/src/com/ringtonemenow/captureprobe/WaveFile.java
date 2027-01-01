package com.ringtonemenow.captureprobe;

import java.io.File;
import java.io.IOException;
import java.io.RandomAccessFile;

/** Small, streaming PCM16 WAV writer; no Android dependency, so its file contract is host-tested. */
public final class WaveFile {
    public static final int RATE = 48000;
    public static final int CHANNELS = 2;
    public static final int HEADER_BYTES = 44;

    public static final class Stats {
        public long samples, nonzeroSamples, signalSamples, clippedSamples;
        public int peak;
        private double squares;
        void add(short sample) {
            int magnitude = Math.abs((int) sample);
            samples++;
            if (magnitude != 0) nonzeroSamples++;
            if (magnitude > 16) signalSamples++;
            if (magnitude >= 32767) clippedSamples++;
            peak = Math.max(peak, magnitude);
            squares += (double) sample * sample;
        }
        public long frames() { return samples / CHANNELS; }
        public double seconds() { return (double) frames() / RATE; }
        public double peakLinear() { return peak / 32768.0; }
        public double rmsLinear() { return samples == 0 ? 0 : Math.sqrt(squares / samples) / 32768.0; }
    }

    public static final class Writer {
        private final File partial;
        private RandomAccessFile output;
        private final byte[] bytes = new byte[16384];
        public final Stats stats = new Stats();

        public Writer(File path) throws IOException {
            if (!path.getName().endsWith(".recording") || !path.createNewFile())
                throw new IOException("Choose a new recording file.");
            partial = path;
            output = new RandomAccessFile(path, "rw");
            header(output, 0);
        }

        public void write(short[] samples, int count) throws IOException {
            if (output == null) throw new IOException("Recording file is closed.");
            if (count < 0 || count > samples.length || count % CHANNELS != 0)
                throw new IOException("PCM must contain complete stereo frames.");
            int cursor = 0;
            while (cursor < count) {
                int length = Math.min(count - cursor, bytes.length / 2);
                for (int i = 0; i < length; i++) {
                    short value = samples[cursor + i];
                    bytes[i * 2] = (byte) value;
                    bytes[i * 2 + 1] = (byte) (value >> 8);
                }
                output.write(bytes, 0, length * 2);
                for (int i = 0; i < length; i++) stats.add(samples[cursor + i]);
                cursor += length;
            }
        }

        public File finish() throws IOException {
            if (output == null) throw new IOException("Recording file is already closed.");
            if (stats.samples == 0) { closePartial(); throw new IOException("No complete audio frames were received. The incomplete file was retained."); }
            try { output.setLength(HEADER_BYTES + stats.samples * 2); header(output, stats.samples * 2); output.getFD().sync(); }
            finally { closePartial(); }
            return commit(partial);
        }

        public void closePartial() throws IOException {
            if (output != null) { RandomAccessFile closing = output; output = null; closing.close(); }
        }
    }

    /** Recovery is explicit, and uses only our fixed-format app-private partial files. */
    public static Stats recover(File partial) throws IOException {
        if (!partial.getName().endsWith(".recording")) throw new IOException("This is not an interrupted capture.");
        Stats stats = new Stats();
        try (RandomAccessFile data = new RandomAccessFile(partial, "rw")) {
            if (data.length() < HEADER_BYTES + 4) throw new IOException("No complete audio frames can be recovered.");
            byte[] originalHeader = new byte[HEADER_BYTES]; data.readFully(originalHeader);
            if (!ascii(originalHeader, 0, "RIFF") || !ascii(originalHeader, 8, "WAVEfmt ") || !ascii(originalHeader, 36, "data") ||
                read32(originalHeader, 16) != 16 || read16(originalHeader, 20) != 1 || read16(originalHeader, 22) != CHANNELS ||
                read32(originalHeader, 24) != RATE || read32(originalHeader, 28) != RATE * CHANNELS * 2 ||
                read16(originalHeader, 32) != CHANNELS * 2 || read16(originalHeader, 34) != 16)
                throw new IOException("The interrupted file does not match this recorder's PCM format.");
            long bytes = (data.length() - HEADER_BYTES) / 4 * 4;
            if (bytes > RATE * CHANNELS * 2L * 31) throw new IOException("Interrupted file exceeds the prototype capture limit.");
            data.setLength(HEADER_BYTES + bytes);
            data.seek(HEADER_BYTES);
            byte[] block = new byte[16384];
            for (long remaining = bytes; remaining > 0;) {
                int length = (int) Math.min(block.length, remaining);
                data.readFully(block, 0, length);
                for (int offset = 0; offset < length; offset += 2)
                    stats.add((short) ((block[offset] & 255) | (block[offset + 1] << 8)));
                remaining -= length;
            }
            header(data, bytes); data.getFD().sync();
        }
        commit(partial);
        return stats;
    }

    public static File completedFile(File partial) {
        return new File(partial.getParentFile(), partial.getName().replaceFirst("\\.recording$", ".wav"));
    }

    private static File commit(File partial) throws IOException {
        File completed = completedFile(partial);
        if (completed.exists() || !partial.renameTo(completed))
            throw new IOException("Could not finalize recording; the recoverable file remains available.");
        return completed;
    }

    private static boolean ascii(byte[] bytes, int offset, String expected) {
        for (int i = 0; i < expected.length(); i++) if (bytes[offset + i] != expected.charAt(i)) return false;
        return true;
    }
    private static int read16(byte[] bytes, int offset) { return (bytes[offset] & 255) | ((bytes[offset + 1] & 255) << 8); }
    private static long read32(byte[] bytes, int offset) { return read16(bytes, offset) | ((long) read16(bytes, offset + 2) << 16); }

    private static void header(RandomAccessFile out, long bytes) throws IOException {
        out.seek(0); out.writeBytes("RIFF"); little32(out, 36 + bytes); out.writeBytes("WAVEfmt ");
        little32(out, 16); little16(out, 1); little16(out, CHANNELS); little32(out, RATE);
        little32(out, RATE * CHANNELS * 2); little16(out, CHANNELS * 2); little16(out, 16);
        out.writeBytes("data"); little32(out, bytes); out.seek(HEADER_BYTES + bytes);
    }
    private static void little16(RandomAccessFile out, int value) throws IOException { out.write(value); out.write(value >> 8); }
    private static void little32(RandomAccessFile out, long value) throws IOException {
        out.write((int) value); out.write((int) (value >> 8)); out.write((int) (value >> 16)); out.write((int) (value >> 24));
    }
}

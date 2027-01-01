package com.ringtonemenow.captureprobe;

import java.io.*;
import java.nio.file.*;
import java.util.*;

public final class WaveFileSelfTest {
    private static int checks;
    private static final List<String> names = new ArrayList<>();
    private static void check(boolean passed, String name) {
        checks++; if (!passed) throw new AssertionError(name); names.add(name); System.out.println("PASS " + name);
    }
    private static long u32(byte[] bytes, int at) { return (bytes[at] & 255L) | ((bytes[at + 1] & 255L) << 8) | ((bytes[at + 2] & 255L) << 16) | ((bytes[at + 3] & 255L) << 24); }
    private static boolean rejected(Throwing action) { try { action.run(); return false; } catch (IOException expected) { return true; } }
    private interface Throwing { void run() throws IOException; }
    public static void main(String[] arguments) throws Exception {
        File root = new File(arguments[0]); if (!root.isDirectory() && !root.mkdirs()) throw new IOException("No test directory.");
        short[] tone = new short[WaveFile.RATE * WaveFile.CHANNELS];
        for (int frame = 0; frame < WaveFile.RATE; frame++) {
            short value = (short) Math.round(Math.sin(frame * Math.PI * 2 * 997 / WaveFile.RATE) * 10000);
            tone[frame * 2] = value; tone[frame * 2 + 1] = (short) -value;
        }
        File partial = new File(root, "capture-tone.recording");
        WaveFile.Writer writer = new WaveFile.Writer(partial);
        byte[] initial = Files.readAllBytes(partial.toPath());
        check(initial.length == 44 && u32(initial, 40) == 0 && u32(initial, 24) == 48000, "New partial has a valid fixed-format empty header");
        for (int cursor = 0; cursor < tone.length; cursor += 126) writer.write(Arrays.copyOfRange(tone, cursor, Math.min(tone.length, cursor + 126)), Math.min(126, tone.length - cursor));
        check(writer.stats.frames() == 48000 && writer.stats.seconds() == 1 && writer.stats.nonzeroSamples > 95000, "Streaming statistics count exact PCM frames and received signal");
        File completed = writer.finish(); byte[] wav = Files.readAllBytes(completed.toPath());
        check(!partial.exists() && completed.getName().endsWith(".wav") && wav.length == 44 + tone.length * 2, "Finish atomically commits complete WAV without a partial file");
        check(u32(wav, 4) == wav.length - 8 && u32(wav, 40) == tone.length * 2 && u32(wav, 28) == 192000 && wav[22] == 2 && wav[34] == 16, "RIFF sizes, rate, channel count and bit depth match payload");
        boolean exact = true; for (int sample = 0; sample < tone.length; sample++) {
            short actual = (short) ((wav[44 + sample * 2] & 255) | (wav[45 + sample * 2] << 8));
            if (actual != tone[sample]) { exact = false; break; }
        }
        check(exact, "Every stereo PCM sample survives little-endian serialization");
        check(rejected(() -> writer.finish()), "A completed writer cannot finalize twice");
        WaveFile.Writer odd = new WaveFile.Writer(new File(root, "capture-odd.recording"));
        check(rejected(() -> odd.write(new short[] { 1, 2, 3 }, 3)) && odd.stats.samples == 0, "Odd-channel partial frames are rejected without counting them");
        odd.write(new short[] { -32768, 0, 32767, 16, -17, 1 }, 6);
        check(odd.stats.peak == 32768 && odd.stats.clippedSamples == 2 && odd.stats.nonzeroSamples == 5 && odd.stats.signalSamples == 3 && Double.isFinite(odd.stats.rmsLinear()), "Signed extrema, silence, clipping and low-level signal statistics are correct");
        odd.finish();
        File interrupted = new File(root, "capture-interrupted.recording");
        WaveFile.Writer interruptedWriter = new WaveFile.Writer(interrupted); interruptedWriter.write(tone, 9600); interruptedWriter.closePartial();
        try (FileOutputStream extra = new FileOutputStream(interrupted, true)) { extra.write(new byte[] { 1, 2, 3 }); }
        WaveFile.Stats recovered = WaveFile.recover(interrupted);
        byte[] recoveredBytes = Files.readAllBytes(WaveFile.completedFile(interrupted).toPath());
        check(recovered.frames() == 4800 && recoveredBytes.length == 44 + 9600 * 2 && u32(recoveredBytes, 40) == 9600 * 2, "Explicit recovery trims an incomplete stereo frame and rebuilds exact WAV lengths");
        File empty = new File(root, "capture-empty.recording"); WaveFile.Writer emptyWriter = new WaveFile.Writer(empty);
        check(rejected(() -> emptyWriter.finish()) && empty.exists() && !WaveFile.completedFile(empty).exists(), "No-frame recording is retained as interrupted, never advertised as a completed WAV");
        check(rejected(() -> WaveFile.recover(empty)), "Recovery refuses an empty PCM payload");
        File malformed = new File(root, "capture-malformed.recording");
        WaveFile.Writer malformedWriter = new WaveFile.Writer(malformed); malformedWriter.write(new short[] { 1, 2 }, 2); malformedWriter.closePartial();
        try (RandomAccessFile corrupt = new RandomAccessFile(malformed, "rw")) { corrupt.seek(26); corrupt.write(1); }
        check(rejected(() -> WaveFile.recover(malformed)) && malformed.exists(), "Recovery rejects mismatched sample-format headers without committing them");
        File conflict = new File(root, "capture-conflict.recording"); WaveFile.Writer conflictingWriter = new WaveFile.Writer(conflict);
        conflictingWriter.write(new short[] { 1, 2 }, 2); File existing = WaveFile.completedFile(conflict); Files.write(existing.toPath(), new byte[] { 99 });
        check(rejected(() -> conflictingWriter.finish()) && conflict.exists() && Files.readAllBytes(existing.toPath())[0] == 99, "Finalization never overwrites an existing completed capture");
        StringBuilder json = new StringBuilder("{\"passed\":true,\"checks\":").append(checks).append(",\"runtimeCaptureTested\":false,\"names\":[");
        for (int i = 0; i < names.size(); i++) { if (i > 0) json.append(','); json.append('"').append(names.get(i)).append('"'); }
        json.append("]}"); Files.write(new File(root, "report.json").toPath(), json.toString().getBytes(java.nio.charset.StandardCharsets.UTF_8));
        System.out.println("Passed " + checks + " WAV file contract checks. No phone capture was run.");
    }
}

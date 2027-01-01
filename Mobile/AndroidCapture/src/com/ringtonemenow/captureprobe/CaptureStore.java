package com.ringtonemenow.captureprobe;

import android.content.Context;
import android.content.SharedPreferences;
import android.os.Build;
import android.util.AtomicFile;
import org.json.JSONObject;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import java.util.Comparator;

public final class CaptureStore {
    private CaptureStore() {}
    public static File directory(Context context) throws IOException {
        File dir = new File(context.getFilesDir(), "captures");
        if (!dir.isDirectory() && !dir.mkdirs()) throw new IOException("Could not create private capture storage.");
        return dir;
    }
    public static SharedPreferences state(Context context) { return context.getSharedPreferences("capture", Context.MODE_PRIVATE); }
    public static void status(Context context, String value, boolean running) {
        state(context).edit().putString("status", value).putBoolean("running", running).apply();
    }
    public static File[] files(Context context) throws IOException {
        File[] files = directory(context).listFiles(file -> file.isFile() && (file.getName().endsWith(".wav") || file.getName().endsWith(".recording")));
        if (files == null) return new File[0];
        Arrays.sort(files, Comparator.comparingLong(File::lastModified).reversed());
        return files;
    }
    public static void metadata(File audio, String source, WaveFile.Stats stats, String result, boolean recovered) throws Exception {
        JSONObject json = new JSONObject();
        json.put("prototype", "RingToneMeNow Android Capture Test 0.1.0");
        json.put("sourceLabel", source); json.put("filename", audio.getName());
        json.put("sourceSelectionFiltersCapture", false);
        json.put("device", Build.MANUFACTURER + " " + Build.MODEL); json.put("androidVersion", Build.VERSION.RELEASE);
        json.put("sdk", Build.VERSION.SDK_INT); json.put("result", result); json.put("recovered", recovered);
        json.put("sampleRate", WaveFile.RATE); json.put("channels", WaveFile.CHANNELS); json.put("pcmBits", 16);
        json.put("frames", stats.frames()); json.put("seconds", stats.seconds());
        json.put("nonzeroSamples", stats.nonzeroSamples); json.put("signalSamplesAbove16", stats.signalSamples);
        json.put("peakLinear", stats.peakLinear()); json.put("rmsLinear", stats.rmsLinear()); json.put("clippedSamples", stats.clippedSamples);
        json.put("microphoneIncluded", false); json.put("ownUidExcluded", true);
        AtomicFile atomic = new AtomicFile(new File(audio.getParentFile(), audio.getName() + ".json"));
        FileOutputStream stream = null;
        try {
            stream = atomic.startWrite(); stream.write(json.toString(2).getBytes(StandardCharsets.UTF_8));
            atomic.finishWrite(stream);
        } catch (Exception error) { if (stream != null) atomic.failWrite(stream); throw error; }
    }
}

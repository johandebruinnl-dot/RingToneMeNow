package com.ringtonemenow.captureprobe;

import android.app.*;
import android.content.*;
import android.content.pm.ServiceInfo;
import android.media.*;
import android.media.projection.*;
import android.os.*;
import android.util.Log;
import java.io.File;
import java.io.IOException;
import java.text.SimpleDateFormat;
import java.util.*;

/** Native service owns capture while the Activity is backgrounded. No microphone source is used. */
public final class PlaybackCaptureService extends Service {
    public static final String START = "com.ringtonemenow.captureprobe.START";
    public static final String STOP = "com.ringtonemenow.captureprobe.STOP";
    private static final String CHANNEL = "playback-capture";
    private static final int NOTIFICATION = 41;
    public static volatile boolean active;
    private final Handler main = new Handler(Looper.getMainLooper());
    private volatile boolean stopRequested, closing;
    private volatile String stopReason = "Stopped";
    private volatile AudioRecord recorder;
    private MediaProjection projection;
    private Thread worker;
    private String sourceLabel = "Other";
    private final Runnable deadline = () -> requestStop("30-second limit reached");
    private final MediaProjection.Callback projectionCallback = new MediaProjection.Callback() {
        @Override public void onStop() { if (!closing) requestStop("System ended playback capture"); }
    };

    @Override public void onCreate() { super.onCreate(); active = true; }
    @Override public IBinder onBind(Intent intent) { return null; }

    @Override public int onStartCommand(Intent intent, int flags, int startId) {
        if (intent == null || STOP.equals(intent.getAction())) {
            requestStop("Stopped by user");
            if (worker == null) stopSelf();
            return START_NOT_STICKY;
        }
        if (!START.equals(intent.getAction()) || worker != null) return START_NOT_STICKY;
        try {
            startForeground(NOTIFICATION, notification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION);
            if (checkSelfPermission(android.Manifest.permission.RECORD_AUDIO) != android.content.pm.PackageManager.PERMISSION_GRANTED)
                throw new SecurityException("Audio recording permission is required.");
            Intent consent = intent.getParcelableExtra("consent");
            if (intent.getIntExtra("resultCode", Activity.RESULT_CANCELED) != Activity.RESULT_OK || consent == null)
                throw new SecurityException("A fresh system capture approval is required.");
            sourceLabel = intent.getStringExtra("source");
            if (sourceLabel == null) sourceLabel = "Other";
            MediaProjectionManager manager = getSystemService(MediaProjectionManager.class);
            projection = manager.getMediaProjection(Activity.RESULT_OK, consent);
            if (projection == null) throw new IOException("The system did not provide a capture session.");
            projection.registerCallback(projectionCallback, main);
            CaptureStore.status(this, "Preparing app-audio capture…", true);
            worker = new Thread(this::capture, "PlaybackCapturePCM"); worker.start();
        } catch (Exception error) {
            CaptureStore.status(this, "Capture could not start: " + useful(error), false);
            closing = true;
            if (projection != null) { projection.unregisterCallback(projectionCallback); projection.stop(); projection = null; }
            stopForeground(STOP_FOREGROUND_REMOVE); stopSelf();
        }
        return START_NOT_STICKY;
    }

    private Notification notification() {
        NotificationManager manager = getSystemService(NotificationManager.class);
        NotificationChannel channel = new NotificationChannel(CHANNEL, "Playback recording", NotificationManager.IMPORTANCE_LOW);
        channel.setSound(null, null); channel.enableVibration(false); manager.createNotificationChannel(channel);
        int flags = PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE;
        PendingIntent open = PendingIntent.getActivity(this, 1, new Intent(this, MainActivity.class), flags);
        PendingIntent stop = PendingIntent.getService(this, 2, new Intent(this, PlaybackCaptureService.class).setAction(STOP), flags);
        return new Notification.Builder(this, CHANNEL).setSmallIcon(android.R.drawable.ic_menu_save)
            .setContentTitle("Recording app playback").setContentText("App audio only. Stops after 30 seconds.")
            .setContentIntent(open).setOngoing(true).setOnlyAlertOnce(true)
            .addAction(new Notification.Action.Builder(null, "Stop", stop).build()).build();
    }

    private void capture() {
        AudioRecord local = null;
        WaveFile.Writer file = null;
        String failure = null;
        File completed = null;
        try {
            android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_AUDIO);
            AudioPlaybackCaptureConfiguration configuration = new AudioPlaybackCaptureConfiguration.Builder(projection)
                .addMatchingUsage(AudioAttributes.USAGE_MEDIA).addMatchingUsage(AudioAttributes.USAGE_GAME)
                .addMatchingUsage(AudioAttributes.USAGE_UNKNOWN).excludeUid(android.os.Process.myUid()).build();
            AudioFormat format = new AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                .setSampleRate(WaveFile.RATE).setChannelMask(AudioFormat.CHANNEL_IN_STEREO).build();
            int minimum = AudioRecord.getMinBufferSize(WaveFile.RATE, AudioFormat.CHANNEL_IN_STEREO, AudioFormat.ENCODING_PCM_16BIT);
            if (minimum <= 0) throw new IOException("This device does not support the prototype PCM format.");
            local = new AudioRecord.Builder().setAudioFormat(format).setBufferSizeInBytes(Math.max(minimum * 2, 32768))
                .setAudioPlaybackCaptureConfig(configuration).build();
            recorder = local;
            if (local.getState() != AudioRecord.STATE_INITIALIZED) throw new IOException("The device could not initialize playback capture.");
            if (stopRequested) return;
            SimpleDateFormat date = new SimpleDateFormat("yyyyMMdd-HHmmss", Locale.US); date.setTimeZone(TimeZone.getTimeZone("UTC"));
            File partial = new File(CaptureStore.directory(this), "capture-" + date.format(new Date()) + "-" + UUID.randomUUID().toString().substring(0, 8) + ".recording");
            file = new WaveFile.Writer(partial);
            local.startRecording();
            if (local.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING) throw new IOException("The device did not start audio capture.");
            main.postDelayed(deadline, 30000);
            short[] input = new short[8192];
            long maxSamples = WaveFile.RATE * WaveFile.CHANNELS * 30L, lastUpdate = 0;
            int carry = 0;
            while (!stopRequested && file.stats.samples < maxSamples) {
                int count = local.read(input, carry, input.length - carry, AudioRecord.READ_BLOCKING);
                if (count < 0) { if (stopRequested) break; throw new IOException("Audio capture read failed (" + count + ")."); }
                if (count == 0) { Thread.sleep(5); continue; }
                int available = carry + count, aligned = available - available % WaveFile.CHANNELS;
                int write = (int) Math.min(aligned, maxSamples - file.stats.samples);
                file.write(input, write);
                carry = available - aligned;
                if (carry != 0) input[0] = input[aligned];
                long now = SystemClock.elapsedRealtime();
                if (now - lastUpdate >= 750) {
                    CaptureStore.status(this, String.format(Locale.US, "Recording %s · %.1f / 30 s · peak %.5f\nSwitch to the source app and play audio. Microphone is off.", sourceLabel, file.stats.seconds(), file.stats.peakLinear()), true);
                    lastUpdate = now;
                }
            }
            if (!stopRequested) stopReason = "30-second sample limit reached";
        } catch (Exception error) {
            failure = useful(error); Log.e("RingToneCapture", "Capture stopped: " + failure);
        } finally {
            closing = true; stopRequested = true; main.removeCallbacks(deadline);
            if (local != null) {
                try { if (local.getRecordingState() == AudioRecord.RECORDSTATE_RECORDING) local.stop(); } catch (RuntimeException ignored) { }
                local.release();
            }
            recorder = null;
            if (file != null) {
                try {
                    completed = file.finish();
                    CaptureStore.metadata(completed, sourceLabel, file.stats, failure == null ? stopReason : failure, false);
                } catch (Exception error) {
                    if (failure == null) failure = useful(error);
                    try { file.closePartial(); } catch (IOException ignored) { }
                }
            }
            if (projection != null) {
                projection.unregisterCallback(projectionCallback);
                try { projection.stop(); } catch (RuntimeException ignored) { }
                projection = null;
            }
            String result;
            if (completed != null && file != null) {
                result = String.format(Locale.US, "Saved %s · %.3f s · peak %.6f · RMS %.6f\n%s", completed.getName(), file.stats.seconds(), file.stats.peakLinear(), file.stats.rmsLinear(),
                    file.stats.signalSamples == 0 ? "No measurable app-audio signal. Check playback and source compatibility." : "Signal was received. Play the WAV to verify the intended source.");
                if (failure != null) result += "\nCapture ended with: " + failure;
            } else result = "Capture ended without a completed WAV: " + (failure == null ? stopReason : failure);
            CaptureStore.status(this, result, false);
            main.post(() -> { stopForeground(STOP_FOREGROUND_REMOVE); stopSelf(); });
        }
    }

    private void requestStop(String reason) {
        if (closing || stopRequested) return;
        stopReason = reason; stopRequested = true;
        AudioRecord current = recorder;
        if (current != null) try { if (current.getRecordingState() == AudioRecord.RECORDSTATE_RECORDING) current.stop(); } catch (RuntimeException ignored) { }
    }
    private static String useful(Exception error) { return error.getMessage() == null ? error.getClass().getSimpleName() : error.getMessage(); }
    @Override public void onDestroy() { requestStop("Capture service ended"); active = false; super.onDestroy(); }
}

package com.ringtonemenow.captureprobe;

import android.Manifest;
import android.app.*;
import android.content.*;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.media.*;
import android.media.projection.*;
import android.net.Uri;
import android.os.*;
import android.view.*;
import android.widget.*;
import java.io.File;
import java.util.Locale;

/** Capture validation UI, deliberately separate from the full loop editor. */
public final class MainActivity extends Activity {
    private static final int AUDIO_PERMISSION = 11, PROJECTION = 12, NOTIFICATION_PERMISSION = 13;
    private final Handler main = new Handler(Looper.getMainLooper());
    private LinearLayout recordings;
    private TextView status;
    private Spinner source;
    private Button start, stop, notifications;
    private MediaPlayer player;
    private AudioFocusRequest focus;
    private String fileFingerprint = "<unobserved>";
    private boolean requesting, resumed;
    private long launchRequestedAt;
    private final Runnable refresh = new Runnable() {
        @Override public void run() { update(); if (resumed) main.postDelayed(this, 500); }
    };

    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        LinearLayout column = new LinearLayout(this); column.setOrientation(LinearLayout.VERTICAL);
        column.setPadding(dp(20), dp(20), dp(20), dp(24));
        ScrollView scroll = new ScrollView(this); scroll.addView(column);
        scroll.setOnApplyWindowInsetsListener((view, insets) -> {
            if (Build.VERSION.SDK_INT >= 30) {
                android.graphics.Insets bars = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
                view.setPadding(bars.left, bars.top, bars.right, bars.bottom);
            } else view.setPadding(insets.getSystemWindowInsetLeft(), insets.getSystemWindowInsetTop(), insets.getSystemWindowInsetRight(), insets.getSystemWindowInsetBottom());
            return insets;
        });
        setContentView(scroll);
        text(column, "RingToneMeNow", 25, true);
        text(column, "Other-app audio capture test", 19, true);
        text(column, "Choose a source, approve Android’s capture prompt, then switch to that app and play audio. Capture stops after 30 seconds. Your microphone is not included.", 16, false);
        text(column, "The source choice labels this test; it does not isolate that app. Pause other playback so you can identify the recorded audio. This prototype saves audio only, not screen video.", 14, false);
        text(column, "YouTube, Spotify and browser capture are unverified. Source apps can block capture. This prototype tests capture before the mobile editor is built.", 14, false);
        text(column, "Test source label", 15, true);
        source = new Spinner(this);
        ArrayAdapter<String> choices = new ArrayAdapter<>(this, android.R.layout.simple_spinner_dropdown_item,
            new String[] { "YouTube", "Spotify", "Browser", "Controlled fixture", "Other" });
        source.setAdapter(choices); column.addView(source);
        source.setSelection(Math.max(0, Math.min(4, CaptureStore.state(this).getInt("sourceIndex", 0))));
        start = button(column, "Start 30-second app capture", () -> begin());
        stop = button(column, "Stop capture", () -> {
            if (PlaybackCaptureService.active) startService(new Intent(this, PlaybackCaptureService.class).setAction(PlaybackCaptureService.STOP));
        });
        notifications = button(column, "Enable notification Stop button", () -> {
            if (Build.VERSION.SDK_INT >= 33) requestPermissions(new String[] { Manifest.permission.POST_NOTIFICATIONS }, NOTIFICATION_PERMISSION);
        });
        text(column, "Android requires its audio-recording permission for playback capture. The recorder does not use a microphone audio source. The optional notification permission makes the Stop action visible outside this app.", 13, false);
        status = text(column, "Ready", 16, false);
        button(column, "Stop preview", this::stopPreview);
        text(column, "Saved recordings", 19, true);
        recordings = new LinearLayout(this); recordings.setOrientation(LinearLayout.VERTICAL); column.addView(recordings);
        text(column, "Files stay in this app’s private storage. Share a WAV only when you choose a destination. Interrupted captures require an explicit recovery action.", 13, false);
        update();
    }

    private void begin() {
        if (PlaybackCaptureService.active || requesting) return;
        stopPreview();
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(new String[] { Manifest.permission.RECORD_AUDIO }, AUDIO_PERMISSION); return;
        }
        requesting = true; update();
        CaptureStore.state(this).edit().putInt("sourceIndex", source.getSelectedItemPosition()).apply();
        try {
            MediaProjectionManager manager = getSystemService(MediaProjectionManager.class);
            Intent prompt = Build.VERSION.SDK_INT >= 34
                ? manager.createScreenCaptureIntent(MediaProjectionConfig.createConfigForDefaultDisplay())
                : manager.createScreenCaptureIntent();
            startActivityForResult(prompt, PROJECTION);
        } catch (Exception error) { requesting = false; problem("Could not request system capture: " + error.getMessage()); }
    }

    @Override public void onRequestPermissionsResult(int requestCode, String[] permissions, int[] grants) {
        super.onRequestPermissionsResult(requestCode, permissions, grants);
        if (requestCode == AUDIO_PERMISSION) {
            if (grants.length > 0 && grants[0] == PackageManager.PERMISSION_GRANTED) begin();
            else problem("Audio permission was not granted. No capture was started.");
        }
        update();
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != PROJECTION) return;
        requesting = false;
        if (resultCode != RESULT_OK || data == null) { problem("System capture was canceled. No recording was started."); return; }
        try {
            Intent capture = new Intent(this, PlaybackCaptureService.class).setAction(PlaybackCaptureService.START)
                .putExtra("resultCode", resultCode).putExtra("consent", data).putExtra("source", String.valueOf(source.getSelectedItem()));
            CaptureStore.status(this, "Starting approved app-audio capture…", true);
            launchRequestedAt = SystemClock.elapsedRealtime();
            startForegroundService(capture);
            Toast.makeText(this, "Switch to the source app and start playback. Capture stops after 30 seconds.", Toast.LENGTH_LONG).show();
        } catch (Exception error) { problem("Capture could not start: " + error.getMessage()); }
        update();
    }

    private void update() {
        if (status == null) return;
        boolean running = PlaybackCaptureService.active;
        boolean pendingLaunch = !running && launchRequestedAt != 0 &&
            SystemClock.elapsedRealtime() - launchRequestedAt < 5000 && CaptureStore.state(this).getBoolean("running", false);
        if (running || !CaptureStore.state(this).getBoolean("running", false)) launchRequestedAt = 0;
        String value = CaptureStore.state(this).getString("status", "Ready to test app-audio capture.");
        if (!running && !pendingLaunch && CaptureStore.state(this).getBoolean("running", false))
            value = "The previous recording process ended. Recover any interrupted file below before treating it as complete.";
        status.setText(value);
        start.setEnabled(!running && !requesting && !pendingLaunch); stop.setEnabled(running); source.setEnabled(!running && !requesting && !pendingLaunch);
        notifications.setVisibility(Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED ? View.VISIBLE : View.GONE);
        try {
            File[] files = CaptureStore.files(this);
            StringBuilder fingerprint = new StringBuilder();
            for (File file : files) fingerprint.append(file.getName()).append(':').append(file.length()).append(';');
            String next = running ? "active" : fingerprint.toString();
            if (!next.equals(fileFingerprint)) {
                fileFingerprint = next; recordings.removeAllViews();
                if (running) text(recordings, "A capture is in progress. Completed files will appear after Stop.", 15, false);
                else if (files.length == 0) text(recordings, "No recordings saved yet.", 15, false);
                else for (File file : files) addRecording(file);
            }
        } catch (Exception error) { status.append("\nStorage error: " + error.getMessage()); }
    }

    private void addRecording(File file) {
        text(recordings, file.getName(), 14, true);
        if (file.getName().endsWith(".recording")) {
            text(recordings, "Interrupted capture · not a completed WAV", 14, false);
            button(recordings, "Recover this interrupted capture", () -> {
                if (PlaybackCaptureService.active) return;
                try {
                    WaveFile.Stats stats = WaveFile.recover(file);
                    File completed = WaveFile.completedFile(file);
                    CaptureStore.metadata(completed, "Interrupted session (source label unavailable)", stats, "Explicitly recovered after interruption", true);
                    CaptureStore.status(this, "Recovered " + completed.getName() + " · " + String.format(Locale.US, "%.3f s", stats.seconds()), false);
                    fileFingerprint = ""; update();
                } catch (Exception error) { problem("Could not recover capture: " + error.getMessage()); }
            });
            return;
        }
        double seconds = Math.max(0, file.length() - WaveFile.HEADER_BYTES) / (WaveFile.RATE * WaveFile.CHANNELS * 2.0);
        text(recordings, String.format(Locale.US, "%.3f seconds · PCM16 WAV · 48 kHz stereo", seconds), 14, false);
        button(recordings, "Play WAV", () -> play(file));
        button(recordings, "Share WAV…", () -> share(file));
        button(recordings, "View capture measurements", () -> {
            try {
                File report = new File(file.getParentFile(), file.getName() + ".json");
                String content = new String(java.nio.file.Files.readAllBytes(report.toPath()), java.nio.charset.StandardCharsets.UTF_8);
                new AlertDialog.Builder(this).setTitle("Capture measurements").setMessage(content).setPositiveButton("Close", null).show();
            } catch (Exception error) { problem("Measurements unavailable: " + error.getMessage()); }
        });
    }

    private void play(File file) {
        if (PlaybackCaptureService.active) return;
        stopPreview();
        try {
            AudioManager manager = getSystemService(AudioManager.class);
            AudioAttributes attributes = new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build();
            focus = new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT).setAudioAttributes(attributes)
                .setOnAudioFocusChangeListener(change -> { if (change < 0) stopPreview(); }).build();
            if (manager.requestAudioFocus(focus) != AudioManager.AUDIOFOCUS_REQUEST_GRANTED) throw new IllegalStateException("Audio focus was not granted.");
            player = new MediaPlayer(); player.setAudioAttributes(attributes); player.setDataSource(file.getAbsolutePath());
            player.setOnCompletionListener(ignored -> stopPreview());
            player.setOnErrorListener((ignored, what, extra) -> { stopPreview(); problem("Playback failed (" + what + ", " + extra + ")."); return true; });
            player.prepare(); player.start();
        } catch (Exception error) { stopPreview(); problem("Could not play WAV: " + error.getMessage()); }
    }
    private void stopPreview() {
        if (player != null) { MediaPlayer old = player; player = null; old.release(); }
        if (focus != null) { getSystemService(AudioManager.class).abandonAudioFocusRequest(focus); focus = null; }
    }
    private void share(File file) {
        stopPreview();
        Uri uri = CaptureProvider.uri(file);
        Intent send = new Intent(Intent.ACTION_SEND).setType("audio/wav").putExtra(Intent.EXTRA_STREAM, uri)
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        send.setClipData(ClipData.newRawUri("Recorded WAV", uri));
        try { startActivity(Intent.createChooser(send, "Share captured WAV")); }
        catch (ActivityNotFoundException error) { problem("No app is available to receive the WAV."); }
    }
    private void problem(String message) { CaptureStore.status(this, message, false); update(); }
    private TextView text(LinearLayout column, String value, int size, boolean bold) {
        TextView view = new TextView(this); view.setText(value); view.setTextSize(size); view.setTextColor(Color.rgb(24, 34, 46));
        if (bold) view.setTypeface(null, android.graphics.Typeface.BOLD);
        view.setPadding(0, dp(7), 0, dp(7)); column.addView(view); return view;
    }
    private Button button(LinearLayout column, String title, Runnable action) {
        Button button = new Button(this); button.setText(title); button.setAllCaps(false); button.setMinHeight(dp(48));
        column.addView(button, new LinearLayout.LayoutParams(-1, -2)); button.setOnClickListener(view -> action.run()); return button;
    }
    private int dp(int value) { return Math.round(value * getResources().getDisplayMetrics().density); }
    @Override protected void onResume() { super.onResume(); resumed = true; main.removeCallbacks(refresh); main.post(refresh); }
    @Override protected void onPause() { resumed = false; main.removeCallbacks(refresh); stopPreview(); super.onPause(); }
    @Override protected void onDestroy() { stopPreview(); main.removeCallbacks(refresh); super.onDestroy(); }
}

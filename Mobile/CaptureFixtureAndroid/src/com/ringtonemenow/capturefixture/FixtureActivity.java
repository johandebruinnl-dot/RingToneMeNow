package com.ringtonemenow.capturefixture;

import android.app.Activity;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.media.AudioAttributes;
import android.media.AudioFocusRequest;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioTrack;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

/** A controlled, offline second app for checking allowed and denied playback capture. */
public final class FixtureActivity extends Activity {
    private static final int RATE = 44100;
    private final Handler handler = new Handler(Looper.getMainLooper());
    private AudioTrack track;
    private AudioFocusRequest focus;
    private AudioManager manager;
    private TextView status;
    private final Runnable automaticStop = this::stopPlayback;

    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        manager = (AudioManager)getSystemService(AUDIO_SERVICE);
        LinearLayout layout = new LinearLayout(this);
        layout.setOrientation(LinearLayout.VERTICAL);
        layout.setPadding(dp(20), dp(32), dp(20), dp(24));
        layout.setOnApplyWindowInsetsListener((view, insets) -> {
            view.setPadding(dp(20) + insets.getSystemWindowInsetLeft(), dp(20) + insets.getSystemWindowInsetTop(),
                    dp(20) + insets.getSystemWindowInsetRight(), dp(20) + insets.getSystemWindowInsetBottom());
            return insets;
        });
        TextView title = new TextView(this);
        title.setText("Controlled capture test source"); title.setTextSize(23);
        layout.addView(title);
        TextView help = new TextView(this);
        help.setText("Start the recorder first, then return here and play a test.\n\nThe same generated tones can permit or deny playback capture. This test verifies the recorder path; YouTube, Spotify and browsers need separate tests. Playback stops after 45 seconds.");
        help.setTextSize(16); help.setPadding(0, dp(20), 0, dp(20)); layout.addView(help);
        button(layout, "Play test — capture allowed", () -> play(true));
        button(layout, "Play test — capture blocked", () -> play(false));
        button(layout, "Stop test sound", this::stopPlayback);
        status = new TextView(this); status.setTextSize(16); status.setPadding(0, dp(20), 0, 0);
        status.setText("Stopped. This app uses generated tones and does not access the microphone or network."); layout.addView(status);
        setContentView(layout);
    }

    private void button(LinearLayout layout, String title, Runnable action) {
        Button button = new Button(this); button.setText(title);
        button.setOnClickListener(view -> action.run()); layout.addView(button);
    }

    private void play(boolean capturable) {
        stopPlayback();
        AudioAttributes attributes = new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA)
                .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                .setAllowedCapturePolicy(capturable ? AudioAttributes.ALLOW_CAPTURE_BY_ALL : AudioAttributes.ALLOW_CAPTURE_BY_NONE).build();
        focus = new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN).setAudioAttributes(attributes)
                .setOnAudioFocusChangeListener(change -> { if (change < 0) handler.post(this::stopPlayback); }, handler).build();
        if (manager.requestAudioFocus(focus) != AudioManager.AUDIOFOCUS_REQUEST_GRANTED) {
            manager.abandonAudioFocusRequest(focus); focus = null;
            status.setText("Could not obtain audio focus. Stop other playback and try again."); return;
        }
        try {
            short[] samples = createPattern();
            track = new AudioTrack.Builder().setAudioAttributes(attributes)
                    .setAudioFormat(new AudioFormat.Builder().setSampleRate(RATE).setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                            .setChannelMask(AudioFormat.CHANNEL_OUT_MONO).build())
                    .setTransferMode(AudioTrack.MODE_STATIC).setBufferSizeInBytes(samples.length * 2).build();
            if (track.getState() != AudioTrack.STATE_INITIALIZED || track.write(samples, 0, samples.length) != samples.length)
                throw new IllegalStateException("Test playback could not initialize its PCM buffer.");
            if (track.setLoopPoints(0, samples.length, -1) != AudioTrack.SUCCESS)
                throw new IllegalStateException("Test playback could not repeat its PCM pattern.");
            track.play();
            handler.postDelayed(automaticStop, 45000);
            status.setText(capturable ? "Playing: capture ALLOWED. Repeating 997 Hz / silence / 1499 Hz pattern at 44.1 kHz." :
                    "Playing: capture BLOCKED. The recorder should not receive this source audio. This is the same test pattern.");
        } catch (Exception error) {
            stopPlayback(); status.setText("Could not play the controlled test: " + error.getMessage());
        }
    }

    static short[] createPattern() {
        short[] samples = new short[RATE * 2];
        for (int i = 0; i < samples.length; i++) {
            double t = i / (double)RATE;
            double start = t < .8 ? 0 : 1.2, end = t < .8 ? .8 : 1.8;
            if (t >= end || t < start) continue;
            double envelope = Math.min(1, Math.min((t - start) / .02, (end - t) / .02));
            double frequency = start == 0 ? 997 : 1499;
            samples[i] = (short)Math.round(7000 * envelope * Math.sin(2 * Math.PI * frequency * t));
        }
        return samples;
    }

    private void stopPlayback() {
        handler.removeCallbacks(automaticStop);
        AudioTrack previous = track; track = null;
        if (previous != null) { try { previous.stop(); } catch (IllegalStateException ignored) {} previous.release(); }
        if (focus != null) { manager.abandonAudioFocusRequest(focus); focus = null; }
        if (status != null) status.setText("Stopped. Choose a capture policy and play the test.");
    }

    @Override protected void onDestroy() { stopPlayback(); super.onDestroy(); }
    private int dp(int value) { return (int)(value * getResources().getDisplayMetrics().density + .5f); }
}

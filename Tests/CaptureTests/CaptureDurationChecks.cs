using RingToneMeNow.Capture;

internal static class CaptureDurationChecks
{
    internal static void Run(Action<bool, string, string> check)
    {
        using (var capture = new SystemPlaybackCapture())
            check(capture.LimitSeconds == 300 && !capture.ReachedLimit,
                "Default recording limit is five minutes", "Construction requires no native endpoint and starts with an unset limit reason.");
        bool presets = true;
        foreach (int seconds in new[] { 60, 300, 600 })
        {
            using var capture = new SystemPlaybackCapture(seconds);
            presets &= capture.LimitSeconds == seconds;
        }
        check(presets, "Short, five-minute and ten-minute limits are retained", "60/300/600-second choices are independent of the exported loop duration.");
        bool rejectedZero = false, rejectedTooLong = false;
        try { using var invalid = new SystemPlaybackCapture(0); } catch (ArgumentOutOfRangeException) { rejectedZero = true; }
        try { using var invalid = new SystemPlaybackCapture(601); } catch (ArgumentOutOfRangeException) { rejectedTooLong = true; }
        check(rejectedZero && rejectedTooLong, "Recording limit bounds are explicit", "Zero and more than ten minutes fail at construction, before opening an endpoint.");

        var buffer = new PcmCaptureBuffer(8000, 2, 300);
        for (int second = 0; second < 241; second++)
        {
            var packet = new float[8000 * 2];
            packet[0] = second / 300f; packet[1] = -packet[0];
            packet[packet.Length - 2] = packet[0]; packet[packet.Length - 1] = packet[1];
            buffer.Append(packet);
        }
        float[] audio = buffer.Complete();
        check(audio.Length == 241 * 8000 * 2 && buffer.FrameCount == 241 * 8000,
            "Four-minute song PCM survives beyond the former minute cap", "241 seconds of deterministic stereo packets remain complete at an 8 kHz test rate; no native recording or playback occurs.");
        bool preserved = true;
        foreach (int second in new[] { 0, 59, 60, 180, 240 })
        {
            int offset = second * 8000 * 2;
            preserved &= audio[offset] == second / 300f && audio[offset + 1] == -second / 300f;
        }
        check(preserved, "Long-recording packet order and stereo channels survive completion", "Markers before and after 60 seconds and at four minutes preserve their original positions.");
        check(ReferenceEquals(audio, buffer.Complete()), "Stop completion reuses the assembled recording", "A second completion returns the same PCM array instead of allocating another full song.");
        bool completedRejectsWrites = false;
        try { buffer.Append(new float[2]); } catch (InvalidOperationException) { completedRejectsWrites = true; }
        check(completedRejectsWrites, "Completed recording cannot receive more packets", "The stored recording remains stable after the worker stops.");

        var capped = new PcmCaptureBuffer(8000, 1, 1);
        capped.Append(new float[7999]); capped.Append(new[] { .75f, -.25f });
        float[] oneSecond = capped.Complete();
        check(capped.IsFull && capped.RemainingFrames == 0 && oneSecond.Length == 8000 && oneSecond[7999] == .75f,
            "Final packet obeys the selected duration exactly", "An overhanging packet is truncated at a complete frame, without losing the final allowed sample.");
        var largest = new PcmCaptureBuffer(96000, 2, 600);
        check(largest.MaximumBytes == 460800000 && largest.MaximumBytes <= PcmCaptureBuffer.MaximumPcmBytes,
            "Longest supported endpoint format stays within the PCM budget", "Ten minutes of 96 kHz stereo float PCM reserves at most 460,800,000 bytes; construction allocates no sample array.");
    }
}

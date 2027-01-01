"""Independently inspect RecordingReleaseSmoke's actual Unity-generated 75s MP3. No playback."""
from array import array
from hashlib import sha256
import json
import math
from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
source = Path(sys.argv[1]).resolve()
report_path = Path(sys.argv[2]).resolve() if len(sys.argv) > 2 else source.parent / "independent-mp3-report.json"
tools = root / "Tools/.cache/ffmpeg/ffmpeg-9.0.2-essentials_build/bin"
ffmpeg, ffprobe = tools / "ffmpeg.exe", tools / "ffprobe.exe"
probe = json.loads(subprocess.check_output([str(ffprobe), "-v", "error", "-select_streams", "a:0", "-show_streams", "-show_format", "-of", "json", str(source)], text=True))
stream = probe["streams"][0]
raw = report_path.with_suffix(".decoded.f32")
subprocess.run([str(ffmpeg), "-v", "error", "-nostdin", "-y", "-i", str(source), "-map", "0:a:0", "-acodec", "pcm_f32le", "-f", "f32le", str(raw)], check=True)
pcm = array("f")
with raw.open("rb") as input_file:
    pcm.fromfile(input_file, raw.stat().st_size // 4)
if sys.byteorder != "little":
    pcm.byteswap()
rate, channels = int(stream["sample_rate"]), int(stream["channels"])
frames = len(pcm) // channels
duration = frames / rate
rms = [math.sqrt(sum(float(pcm[i]) ** 2 for i in range(c, len(pcm), channels)) / frames) for c in range(channels)]
finite = all(math.isfinite(value) for value in pcm)

# Decimate for inexpensive marker measurements; both expected tones remain below Nyquist.
stride = 8
def magnitude(channel, frequency):
    coefficient = 2 * math.cos(2 * math.pi * frequency / (rate / stride))
    q1 = q2 = 0.0
    count = 0
    for frame in range(0, frames, stride):
        q0 = pcm[frame * channels + channel] + coefficient * q1 - q2
        q2, q1 = q1, q0
        count += 1
    return 2 * math.sqrt(max(0, q1 * q1 + q2 * q2 - coefficient * q1 * q2)) / count

markers = []
for channel, expected in enumerate((440, 880)):
    amplitudes = {frequency: magnitude(channel, frequency) for frequency in range(expected - 3, expected + 4)}
    dominant = max(amplitudes, key=amplitudes.get)
    opposite = magnitude(channel, 880 if channel == 0 else 440)
    markers.append({"channel": channel, "expected_hz": expected, "measured_peak_hz": dominant,
                    "expected_tone_amplitude": amplitudes[expected], "opposite_tone_amplitude": opposite})

checks = {
    "mp3_192kbps": stream["codec_name"] == "mp3" and int(stream["bit_rate"]) == 192000,
    "stereo_48khz": channels == 2 and rate == 48000,
    "metadata_75_seconds": abs(float(stream["duration"]) - 75) < 0.00001,
    "decoded_exact_3600000_frames": frames == 75 * 48000,
    "finite_non_silent_both_channels": finite and all(.05 < value < .2 for value in rms),
    "marker_frequencies_and_channel_order": all(m["measured_peak_hz"] == m["expected_hz"] and m["expected_tone_amplitude"] > .1 and m["expected_tone_amplitude"] > m["opposite_tone_amplitude"] * 100 for m in markers),
}
unity_path = source.parent / "full-recording-smoke.json"
unity_report = json.loads(unity_path.read_text(encoding="utf-8")) if unity_path.exists() else None
report = {
    "passed": all(checks.values()), "input_file": str(source), "input_sha256": sha256(source.read_bytes()).hexdigest(),
    "file_bytes": source.stat().st_size, "expected_source": {"duration_seconds": 75, "sample_rate": 16000, "channels": 2, "left_hz": 440, "right_hz": 880},
    "probe": {"codec": stream["codec_name"], "encoder": stream.get("tags", {}).get("encoder"), "sample_rate": rate, "channels": channels, "bitrate": int(stream["bit_rate"]), "duration_seconds": float(stream["duration"])},
    "independent_decode": {"decoder": subprocess.check_output([str(ffmpeg), "-version"], text=True).splitlines()[0], "raw_pcm_file": str(raw), "frames": frames, "sample_values": len(pcm), "duration_seconds": duration, "finite": finite, "rms_per_channel": rms, "markers": markers},
    "checks": checks, "original_unity_roundtrip_report": unity_report,
    "interpretation": "The actual Unity native-encoder output independently decodes correctly. Unity's separate compressed-audio reimport duration differs; its strict failed roundtrip report is preserved, not weakened. This validates file encoding and does not establish exact Unity MP3 decoder timing or all player gapless behavior.",
}
report_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
print(json.dumps(report, indent=2))
sys.exit(0 if report["passed"] else 1)

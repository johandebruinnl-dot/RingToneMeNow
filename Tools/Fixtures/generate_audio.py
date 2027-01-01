"""Deterministic, wholly generated audio. No downloaded music or Python dependencies."""
import argparse
import math
import random
import struct
import wave
from pathlib import Path


def write_wave(path, seconds, sample):
    rate = 48000
    with wave.open(str(path), "wb") as output:
        output.setnchannels(2)
        output.setsampwidth(2)
        output.setframerate(rate)
        block = bytearray()
        for frame in range(int(seconds * rate)):
            left, right = sample(frame / rate)
            block.extend(struct.pack("<hh", *(round(max(-1, min(1, value)) * 32767) for value in (left, right))))
            if len(block) >= 65536:
                output.writeframesraw(block)
                block.clear()
        output.writeframes(block)


def rhythmic_sample(time):
    # 16 beats at 120 BPM = eight seconds. The two phrases repeat exactly.
    position = time % 8
    beat = int(position * 2)
    local = position % .5
    notes = [220, 220, 330, 293.6648, 261.6256, 261.6256, 330, 392,
             220, 220, 330, 440, 392, 330, 293.6648, 220]
    envelope = math.sin(math.pi * min(1, local / .45)) ** 2 if local < .45 else 0
    tone = .30 * envelope * math.sin(2 * math.pi * notes[beat] * local)
    bass = .22 * math.exp(-local * 23) * math.sin(2 * math.pi * (48 * local + 30 * local * math.exp(-local * 18)))
    tick = .09 * math.exp(-local * 100) * math.sin(2 * math.pi * 3800 * local)
    right = tone * .92 + bass + tick
    return tone + bass + tick, right


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    args.destination.mkdir(parents=True, exist_ok=True)
    write_wave(args.destination / "known-loop-120bpm.wav", 16, rhythmic_sample)
    write_wave(args.destination / "silence.wav", 4, lambda _: (0, 0))
    generator = random.Random(4213)
    write_wave(args.destination / "noise.wav", 6, lambda _: (generator.uniform(-.2, .2), generator.uniform(-.2, .2)))
    write_wave(args.destination / "too-short.wav", .1, rhythmic_sample)
    (args.destination / "malformed.mp3").write_bytes(b"This is deliberately not MP3 audio.\x00\xff")
    (args.destination / "malformed.mp4").write_bytes(b"This is deliberately not an MP4 container.\x00")
    (args.destination / "truncated.wav").write_bytes(b"RIFF\xff\xff\xff\xffWAVEfmt ")
    (args.destination / "corrupt.mp3").write_bytes((args.destination / "malformed.mp3").read_bytes())
    (args.destination / "corrupt.mp4").write_bytes((args.destination / "malformed.mp4").read_bytes())
    (args.destination / "empty.wav").write_bytes(b"")
    print(args.destination.resolve())


if __name__ == "__main__":
    main()

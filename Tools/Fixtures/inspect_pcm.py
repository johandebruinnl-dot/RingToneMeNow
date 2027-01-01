"""Compare diagnostic decoder PCM against a canonical decode (requires NumPy)."""
import argparse
import json
import wave
from pathlib import Path
import numpy as np


def load(path):
    with wave.open(str(path), "rb") as stream:
        if stream.getsampwidth() != 2:
            raise ValueError("Diagnostic input must be PCM16 WAV")
        rate, channels = stream.getframerate(), stream.getnchannels()
        samples = np.frombuffer(stream.readframes(stream.getnframes()), dtype="<i2").astype(np.float64).reshape(-1, channels) / 32768
        return rate, samples


def activity(rate, samples):
    mono_power = np.mean(samples * samples, axis=1)
    hop = max(1, rate // 100)
    frames = len(samples) // hop
    envelope = np.sqrt(mono_power[:frames * hop].reshape(frames, hop).mean(axis=1))
    audible = np.flatnonzero(envelope > max(.0001, float(envelope.max()) * .001))
    return {
        "seconds": len(samples) / rate,
        "rms": np.sqrt(np.mean(samples * samples, axis=0)).tolist(),
        "firstActiveSeconds": None if not len(audible) else int(audible[0]) / 100,
        "lastActiveSeconds": None if not len(audible) else (int(audible[-1]) + 1) / 100,
        "firstHalfSecondRms": float(np.sqrt(mono_power[:rate // 2].mean())),
        "lastHalfSecondRms": float(np.sqrt(mono_power[-rate // 2:].mean()))
    }


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("reference", type=Path)
    parser.add_argument("decoded", type=Path)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    rate, reference = load(args.reference)
    decoded_rate, decoded = load(args.decoded)
    if rate != decoded_rate or reference.shape[1] != decoded.shape[1]:
        raise ValueError("Sample rates and channel counts must match")
    # FFT correlation at full sample resolution. Restrict each search to +/- one
    # second around its expected position to avoid equivalent repeated phrases.
    target = decoded[:, 0]
    energy = np.concatenate(([0], np.cumsum(target * target)))
    shifts = []
    for start_seconds in (.5, 4, 8, 12):
        first = round(start_seconds * rate)
        template = reference[first:first + 2 * rate, 0]
        if len(template) < 2 * rate:
            continue
        size = 1 << (len(target) + len(template) - 1).bit_length()
        correlation = np.fft.irfft(np.fft.rfft(target, size) * np.conj(np.fft.rfft(template, size)), size)
        begin, end = max(0, first - rate), min(len(target) - len(template), first + rate)
        offsets = np.arange(begin, end + 1)
        denominator = np.sqrt((energy[offsets + len(template)] - energy[offsets]) * np.sum(template * template))
        score = correlation[offsets] / np.maximum(denominator, 1e-20)
        best = int(np.argmax(score))
        shifts.append({"referenceStartSeconds": start_seconds, "decodedStartSeconds": int(offsets[best]) / rate,
                       "shiftSamples": int(offsets[best]) - first, "shiftSeconds": (int(offsets[best]) - first) / rate,
                       "correlation": float(score[best])})
    result = {"sampleRate": rate, "channels": reference.shape[1], "reference": activity(rate, reference),
              "decoded": activity(rate, decoded), "windowAlignment": shifts}
    rendered = json.dumps(result, indent=2)
    print(rendered)
    if args.output:
        args.output.write_text(rendered, encoding="utf-8")


if __name__ == "__main__":
    main()

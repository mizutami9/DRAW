"""Replace the end-card sound with three dry 'katan' toy/paper clacks.

The existing video stream is copied unchanged. The sound is synthesized here,
so it contains no third-party recording or heavy low-frequency impact sample.
"""

from __future__ import annotations

from pathlib import Path
import subprocess
import wave

import numpy as np


ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "Builds/Trailer"
SOURCE_VIDEO = OUT / "NICO_DRAW_end_card_8s_toys.mp4"
WAV = OUT / "NICO_DRAW_end_card_katan_sfx.wav"
VIDEO = OUT / "NICO_DRAW_end_card_8s_toys_katan.mp4"
FFMPEG = ROOT / "Tools/TrailerVideoVendor/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe"
RATE = 48000
DURATION = 8.0


def highpass(values: np.ndarray, taps: int) -> np.ndarray:
    return values-np.convolve(values, np.ones(taps)/taps, mode="same")


def main() -> None:
    rng = np.random.default_rng(5090120)
    mix = np.zeros((round(DURATION*RATE), 2), dtype=np.float64)

    def place(sound: np.ndarray, onset: float, pan: float = 0.0) -> None:
        start = round(onset*RATE)
        length = min(len(sound), len(mix)-start)
        if length <= 0:
            return
        mix[start:start+length, 0] += sound[:length]*(1-pan)*0.76
        mix[start:start+length, 1] += sound[:length]*(1+pan)*0.76

    # A small, airy paper rush during the fall; no bass rumble.
    length = round(0.39*RATE)
    t = np.arange(length)/RATE
    air = highpass(rng.standard_normal(length), 42)
    place(air*np.sin(np.pi*t/0.39)**1.7*0.009, 0.65)

    def katan(onset: float, strength: float, pan: float) -> None:
        # 'Ka': hard, short edge of a lightweight toy touching paper.
        length = round(0.024*RATE)
        t = np.arange(length)/RATE
        snap = highpass(rng.standard_normal(length), 20)
        snap *= np.exp(-t*180)*0.155*strength
        place(snap, onset, pan)

        # 'Tan': a small hollow resonance, not a deep thud or explosion.
        length = round(0.11*RATE)
        t = np.arange(length)/RATE
        grain = highpass(rng.standard_normal(length), 58)
        grain = np.convolve(grain, np.ones(4)/4, mode="same")
        ring = np.sin(2*np.pi*840*t)*np.exp(-t*46)
        ring += 0.42*np.sin(2*np.pi*1230*t)*np.exp(-t*67)
        tail = (grain*0.21+ring*0.47)*np.exp(-t*38)*0.23*strength
        place(tail, onset+0.053, pan)

    katan(1.05, 1.0, 0.0)
    katan(1.33, 0.82, -0.23)
    katan(1.54, 0.92, 0.24)
    peak = float(np.max(np.abs(mix)))
    if peak > 0.82:
        mix *= 0.82/peak
    pcm = np.clip(mix*32767, -32768, 32767).astype("<i2")
    with wave.open(str(WAV), "wb") as output:
        output.setnchannels(2)
        output.setsampwidth(2)
        output.setframerate(RATE)
        output.writeframes(pcm.tobytes())

    subprocess.run([
        str(FFMPEG), "-hide_banner", "-loglevel", "error", "-y",
        "-i", str(SOURCE_VIDEO), "-i", str(WAV),
        "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy",
        "-c:a", "aac", "-b:a", "192k", "-t", str(DURATION),
        "-movflags", "+faststart", str(VIDEO),
    ], check=True)
    print(f"Wrote {WAV} and {VIDEO}; peak={float(np.max(np.abs(mix))):.3f}")


if __name__ == "__main__":
    main()

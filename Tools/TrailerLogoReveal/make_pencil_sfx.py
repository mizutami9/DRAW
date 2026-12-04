"""Generate original, deterministic pencil-on-paper strokes for the logo reveal.

This is synthesized from filtered noise, not a third-party recording.
"""

from __future__ import annotations

from pathlib import Path
import wave

import numpy as np


OUT = Path(__file__).resolve().parents[2] / "Builds/Trailer/NICO_DRAW_pencil_kakikaki_5s.wav"
RATE = 48000
DURATION = 5.0
START = 0.10
BEAT = 0.65


def lowpass(source: np.ndarray, width: int) -> np.ndarray:
    return np.convolve(source, np.ones(width, dtype=np.float64)/width, mode="same")


def main() -> None:
    rng = np.random.default_rng(5090120)
    count = round(DURATION*RATE)
    audio = np.zeros((count, 2), dtype=np.float64)
    for beat in range(6):
        for stroke in range(2):
            onset = START + beat*BEAT + (0.045 if stroke == 0 else 0.315)
            length = 0.19 if stroke == 0 else 0.205
            samples = round(length*RATE)
            raw = rng.standard_normal(samples)
            # Keep the bright graphite/paper friction; remove the low, cloth-like
            # scrape that made the previous take feel heavy.
            grain = lowpass(raw, 3) - lowpass(raw, 32)
            whisper = lowpass(raw, 8) - lowpass(raw, 55)
            scratch = grain*0.89 + whisper*0.28
            phase = np.linspace(0, 1, samples, endpoint=False)
            envelope = np.sin(np.pi*phase)**1.12
            envelope *= 0.80 + 0.13*np.sin(phase*2*np.pi*(25+stroke*4))
            scratch *= envelope*(0.17 if stroke == 0 else 0.14)
            index = round(onset*RATE)
            pan = -0.25 + beat*0.10
            audio[index:index+samples, 0] += scratch*(1-pan)*0.72
            audio[index:index+samples, 1] += scratch*(1+pan)*0.72
    peak = float(np.max(np.abs(audio)))
    if peak > 0.85:
        audio *= 0.85/peak
    pcm = np.clip(audio*32767, -32768, 32767).astype("<i2")
    OUT.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(OUT), "wb") as wav:
        wav.setnchannels(2)
        wav.setsampwidth(2)
        wav.setframerate(RATE)
        wav.writeframes(pcm.tobytes())
    print(f"Wrote {OUT} (peak={float(np.max(np.abs(audio))):.3f})")


if __name__ == "__main__":
    main()

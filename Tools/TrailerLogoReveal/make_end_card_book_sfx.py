"""Remux the end card with the selected unmodified CC0 book-place samples.

Only the source recordings are mixed; there is no synthesized noise or impact.
"""

from __future__ import annotations

from pathlib import Path
import subprocess
import wave

import numpy as np


ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "Builds/Trailer"
SAMPLES = OUT / "SE_candidates"
VIDEO_SOURCE = OUT / "NICO_DRAW_end_card_8s_toys.mp4"
WAV = OUT / "NICO_DRAW_end_card_book_07_08_sfx.wav"
VIDEO = OUT / "NICO_DRAW_end_card_8s_toys_book_07_08.mp4"
FFMPEG = ROOT / "Tools/TrailerVideoVendor/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe"
RATE = 48000
DURATION = 8.0


def read_wav(path: Path) -> np.ndarray:
    with wave.open(str(path), "rb") as source:
        if (source.getframerate(), source.getnchannels(), source.getsampwidth()) != (RATE, 2, 2):
            raise ValueError(f"Expected 48 kHz stereo PCM16: {path}")
        samples = np.frombuffer(source.readframes(source.getnframes()), dtype="<i2")
    audio = samples.reshape(-1, 2).astype(np.float64) / 32768.0
    # Trim digital silence so the onset lands on the picture's contact frame.
    active = np.flatnonzero(np.max(np.abs(audio), axis=1) > 0.004)
    if not len(active):
        raise ValueError(f"Silent source: {path}")
    audio = audio[max(0, int(active[0])-48):int(active[-1])+1].copy()
    # Short release prevents a hard digital edge after the original recording.
    tail = min(480, len(audio))
    audio[-tail:] *= np.linspace(1.0, 0.0, tail)[:, None]
    return audio


def main() -> None:
    book_07 = read_wav(SAMPLES / "endcard_07_bookPlace1.wav")
    book_08 = read_wav(SAMPLES / "endcard_08_bookPlace2.wav")
    mix = np.zeros((round(DURATION * RATE), 2), dtype=np.float64)

    def place(clip: np.ndarray, onset: float, gain: float, pan: float = 0.0) -> None:
        start = round(onset * RATE)
        end = min(start + len(clip), len(mix))
        stereo_gain = np.array([1.0-pan, 1.0+pan]) * gain
        mix[start:end] += clip[:end-start] * stereo_gain

    # Logo, then two toy landings: "katan, katan-katan".
    place(book_08, 1.05, 0.52)
    place(book_07, 1.34, 0.32, 0.22)
    place(book_08, 1.58, 0.29, -0.22)

    peak = float(np.max(np.abs(mix)))
    if peak > 0.90:
        mix *= 0.90 / peak
    pcm = np.clip(mix * 32767, -32768, 32767).astype("<i2")
    with wave.open(str(WAV), "wb") as output:
        output.setnchannels(2)
        output.setsampwidth(2)
        output.setframerate(RATE)
        output.writeframes(pcm.tobytes())

    subprocess.run([
        str(FFMPEG), "-hide_banner", "-loglevel", "error", "-y",
        "-i", str(VIDEO_SOURCE), "-i", str(WAV),
        "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy",
        "-c:a", "aac", "-b:a", "192k", "-t", str(DURATION),
        "-movflags", "+faststart", str(VIDEO),
    ], check=True)
    print(f"Wrote {VIDEO} and {WAV}; peak={float(np.max(np.abs(mix))):.3f}")


if __name__ == "__main__":
    main()

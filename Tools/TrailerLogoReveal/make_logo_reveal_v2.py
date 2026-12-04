"""Six-pose, beat-synchronized logo reveal for the trailer.

The approved logo pixels remain untouched: only their alpha reveal changes.
Six transparent pose cels supply repeatable, deliberately varied silhouettes.
"""

from __future__ import annotations

import math
from pathlib import Path
import sys

from PIL import Image, ImageDraw

from make_logo_reveal import (
    DEFAULT_LOGO, DEFAULT_PAPER, PREVIEW_SIZE, ROOT, SIZE,
    load_logo, load_paper, smoothstep,
)
from make_pose_assets import POSES, OUT as POSE_DIR, render_pose


FPS = 60
DURATION = 5.0
OUT = ROOT / "Builds/Trailer"
MP4 = OUT / "NICO_DRAW_logo_reveal_5s_kakikaki.mp4"
GIF = OUT / "NICO_DRAW_logo_reveal_5s_afterimages.gif"
PENCIL_WAV = OUT / "NICO_DRAW_pencil_kakikaki_5s.wav"
START = 0.10
BEAT = 0.65
POSE_START = 0.08
POSE_STEP = 0.62
POSE_DURATION = 0.88


def region_mask(size: tuple[int, int], beat: int, progress: float) -> Image.Image:
    width, height = size
    # Regions deliberately do not overlap: the sixth pose writes the strokes,
    # accent marks, white outline remainder, and star that connect the letters.
    areas = [
        (0.00, 0.31, 0.00, 0.49),
        (0.31, 0.64, 0.00, 0.49),
        (0.64, 1.00, 0.00, 0.49),
        (0.00, 0.47, 0.49, 0.90),
        (0.47, 1.00, 0.49, 0.90),
    ]
    image = Image.new("L", size)
    draw = ImageDraw.Draw(image)

    def brush_wipe(x0: int, x1: int, y0: int, y1: int, amount: float, seed: int) -> None:
        if amount >= 1:
            draw.rectangle((x0, y0, x1, y1), fill=255)
            return
        base = x0+(x1-x0)*amount
        amplitude = 16*math.sin(math.pi*amount)
        contour = []
        for row in range(y0, y1+13, 12):
            yy = min(y1, row)
            wiggle = math.sin(yy*0.031+seed*2.3)*amplitude
            wiggle += math.sin(yy*0.117+seed)*amplitude*0.28
            contour.append((max(x0, min(x1, round(base+wiggle))), yy))
        draw.polygon([(x0, y0), *contour, (x0, y1)], fill=255)

    for index, (x0, x1, y0, y1) in enumerate(areas):
        amount = 1.0 if index < beat else progress if index == beat else 0.0
        if amount <= 0:
            continue
        brush_wipe(int(x0*width), int(x1*width), int(y0*height), int(y1*height), amount, index)
    if beat >= 5:
        # Last flourish reveals the untouched pixels; previous letters remain.
        extent = int(width * progress)
        if extent > 0:
            brush_wipe(0, width, 0, height, progress, 5)
    return image


def pulse_sprite(sprite: Image.Image, pose: dict, target: tuple[float, float],
                 beat_progress: float) -> tuple[Image.Image, tuple[int, int], tuple[float, float]]:
    enter = smoothstep(beat_progress / 0.18)
    leave = 1 - smoothstep((beat_progress-0.78) / 0.22)
    opacity = min(enter, leave)
    if opacity <= 0:
        return sprite, (0, 0), (0, 0)
    # Fast bounce on arrival; a small squash/drop as the pose disappears.
    bounce = math.sin(min(1.0, beat_progress / 0.26) * math.pi) * 0.14
    scale = 0.73 + 0.18*enter + bounce - 0.14*(1-leave)
    size = max(1, round(390 * scale))
    cel = sprite.resize((size, size), Image.Resampling.LANCZOS)
    alpha = cel.getchannel("A").point(lambda value: round(value*opacity))
    cel.putalpha(alpha)
    tip_x = pose["tip"][0] / 512 * size
    tip_y = pose["tip"][1] / 512 * size
    x = round(target[0] - tip_x)
    y = round(target[1] - tip_y + (1-leave)*34)
    return cel, (x, y), (x+tip_x, y+tip_y)


def active_brush_point(index: int, fraction: float, origin: tuple[int, int],
                       logo_size: tuple[int, int]) -> tuple[float, float]:
    x, y = origin
    w, h = logo_size
    sweeps = [
        (0.00, 0.31, 0.26),
        (0.31, 0.64, 0.22),
        (0.64, 1.00, 0.25),
        (0.00, 0.47, 0.69),
        (0.47, 1.00, 0.69),
        (0.02, 0.98, 0.92),
    ]
    x0, x1, y_mid = sweeps[index]
    px = x + w * (x0 + (x1-x0)*fraction)
    arc = math.sin(math.pi*fraction) * (26 if index % 2 == 0 else -24)
    return px, y + h*y_mid + arc


def draw_swoosh(canvas: Image.Image, point: tuple[float, float],
                fraction: float, hue: tuple[int, int, int], opacity: float) -> None:
    if opacity <= 0:
        return
    layer = Image.new("RGBA", SIZE)
    draw = ImageDraw.Draw(layer, "RGBA")
    x, y = point
    strength = round(135*opacity)
    for shift in (0, 13, -13):
        draw.arc((x-93, y-28+shift, x+11, y+31+shift),
                 205, 328, fill=(*hue, max(0, strength-abs(shift)*3)), width=4)
    for dx, dy in [(-10, -31), (18, -17), (-24, 12)]:
        draw.ellipse((x+dx-4, y+dy-4, x+dx+4, y+dy+4),
                     fill=(*hue, round(165*opacity)))
    canvas.alpha_composite(layer)


def blended_pose(first: dict, second: dict, progress: float) -> dict:
    def blend_value(a: int | tuple, b: int | tuple) -> int | tuple:
        if isinstance(a, tuple):
            return tuple(blend_value(x, y) for x, y in zip(a, b))
        return round(a+(b-a)*progress)

    return {key: first[key] if key == "name" else blend_value(first[key], second[key])
            for key in first}


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    missing = [p for p in POSE_DIR.glob("pose_*.png")]
    if len(missing) < 6:
        raise RuntimeError("Run make_pose_assets.py to create six transparent pose PNGs first")
    paper = load_paper(DEFAULT_PAPER).convert("RGBA")
    logo = load_logo(DEFAULT_LOGO)
    origin = ((SIZE[0]-logo.width)//2-140, (SIZE[1]-logo.height)//2-5)
    cels = [Image.open(sorted(POSE_DIR.glob("pose_*.png"))[i]).convert("RGBA") for i in range(6)]
    proud_cel = Image.open(POSE_DIR / "pose_07_proud.png").convert("RGBA")
    if not PENCIL_WAV.is_file():
        raise RuntimeError("Run make_pencil_sfx.py before rendering the video")
    sys.path.insert(0, str(ROOT / "Tools/TrailerVideoVendor"))
    import imageio_ffmpeg

    writer = imageio_ffmpeg.write_frames(
        str(MP4), SIZE, fps=FPS, codec="libx264", quality=8,
        macro_block_size=2, output_params=["-movflags", "+faststart"],
        audio_path=str(PENCIL_WAV), audio_codec="aac",
    )
    writer.send(None)
    previews: list[Image.Image] = []
    hues = [(239, 51, 51), (247, 179, 30), (29, 109, 239),
            (72, 96, 220), (33, 172, 81), (241, 178, 37)]
    for frame in range(round(DURATION*FPS)):
        time = frame/FPS
        phase = (time-START)/BEAT
        if phase < 0:
            beat, fraction = 0, 0.0
        elif phase >= 6:
            beat, fraction = 5, 1.0
        else:
            beat = int(phase)
            fraction = phase-beat
        # The ink finishes at the instant each pose vanishes, before the next pose appears.
        reveal = smoothstep(max(0.0, (fraction-0.12)/0.76))
        if phase >= 6:
            reveal = 1.0
        mask = region_mask(logo.size, beat, reveal)
        partial = logo.copy()
        partial.putalpha(Image.composite(logo.getchannel("A"), Image.new("L", logo.size), mask))
        canvas = paper.copy()
        canvas.alpha_composite(partial, origin)
        # Each pose has its own brush swing. The outgoing cel fades while the
        # next is already arriving, leaving only a restrained afterimage.
        sweeps = [
            (65, 225, 200), (330, 540, 175), (720, 930, 190),
            (80, 260, 520), (540, 750, 520), (850, 1030, 510),
        ]
        for index, (from_x, to_x, y_offset) in enumerate(sweeps):
            age = time-(POSE_START+index*POSE_STEP)
            if age < 0 or age >= POSE_DURATION:
                continue
            progress = smoothstep(age/POSE_DURATION)
            fade_in = smoothstep(age/0.16)
            fade_out = 1-smoothstep((age-0.58)/0.30)
            opacity = min(fade_in, fade_out)
            if opacity <= 0:
                continue
            size = 465
            tip = POSES[index]["tip"]
            target_x = origin[0]+from_x+(to_x-from_x)*progress
            target_y = origin[1]+y_offset+16*math.sin(math.pi*progress)
            px = round(target_x-tip[0]*size/512)
            py = round(target_y-tip[1]*size/512)
            angle = (1 if index % 2 else -1)*(6-11*progress)
            cel = cels[index].rotate(angle, Image.Resampling.BICUBIC, expand=False)
            cel = cel.resize((size, size), Image.Resampling.LANCZOS)
            trail = cel.copy()
            trail.putalpha(trail.getchannel("A").point(lambda value: round(value*opacity*0.13)))
            canvas.alpha_composite(trail, (px-31, py+13))
            cel.putalpha(cel.getchannel("A").point(lambda value: round(value*opacity)))
            canvas.alpha_composite(cel, (px, py))
            draw_swoosh(canvas, (target_x, target_y), progress, hues[index], opacity*0.75)
        if time >= 3.90:
            arrive = smoothstep((time-3.90)/0.20)
            proud = proud_cel.resize((520, 520), Image.Resampling.LANCZOS)
            proud.putalpha(proud.getchannel("A").point(lambda value: round(value*arrive)))
            bounce = math.sin(min(1.0, (time-3.90)/0.27)*math.pi)*19
            px = round(1360 + (1-arrive)*70)
            py = round(350 - bounce)
            canvas.alpha_composite(proud, (px, py))
            if time >= 4.12:
                rays = Image.new("RGBA", SIZE)
                d = ImageDraw.Draw(rays, "RGBA")
                glint = smoothstep((time-4.12)/0.14)
                for dx, dy in [(-52, -52), (72, -53), (86, 9)]:
                    cx, cy = px+158+dx, py+112+dy
                    d.line((cx, cy, cx+dx*0.18, cy+dy*0.18),
                           fill=(247, 180, 34, round(150*glint)), width=5)
                canvas.alpha_composite(rays)
        rgb = canvas.convert("RGB")
        writer.send(rgb.tobytes())
        if frame % 2 == 0:
            previews.append(rgb.resize(PREVIEW_SIZE, Image.Resampling.LANCZOS).quantize(
                colors=180, method=Image.Quantize.FASTOCTREE))
    writer.close()
    previews[0].save(GIF, save_all=True, append_images=previews[1:],
                     duration=round(2000/FPS), loop=0, optimize=False, disposal=2)
    print(f"Wrote {MP4} and {GIF}")


if __name__ == "__main__":
    main()

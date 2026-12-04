"""Create a short, editable NICO DRAW logo-reveal animatic.

The default art is a placeholder from the game. Pass --logo and --background
with the approved PNG sources to make a version using the trailer artwork.
"""

from __future__ import annotations

import argparse
import math
from pathlib import Path
import sys

from PIL import Image, ImageDraw, ImageFilter


ROOT = Path(__file__).resolve().parents[2]
SUPPLIED_LOGO = ROOT / "image/ライブラリのロゴ.png"
SUPPLIED_PAPER = ROOT / "image/haikei.png"
DEFAULT_LOGO = SUPPLIED_LOGO if SUPPLIED_LOGO.exists() else ROOT / "Assets/Art/UI/NICO_DROW.png"
DEFAULT_PAPER = SUPPLIED_PAPER if SUPPLIED_PAPER.exists() else None
DEFAULT_OUT = ROOT / "Builds/Trailer/NICO_DRAW_logo_reveal.gif"
DEFAULT_MP4 = ROOT / "Builds/Trailer/NICO_DRAW_logo_reveal.mp4"
PREVIEW_SIZE = (960, 540)
SIZE = (1920, 1080)
FPS = 24
DURATION = 7.5


def make_paper() -> Image.Image:
    image = Image.new("RGB", SIZE, (247, 244, 233))
    draw = ImageDraw.Draw(image, "RGBA")
    for y in range(34, SIZE[1], 34):
        draw.line([(0, y), (SIZE[0], y - 9)], fill=(90, 176, 214, 54), width=2)
    draw.line([(100, 0), (119, SIZE[1])], fill=(231, 88, 112, 85), width=2)
    for x, y, r in [(24, 37, 7), (25, 134, 8), (22, 231, 7), (27, 330, 9), (24, 427, 7)]:
        draw.ellipse((x-r, y-r, x+r, y+r), fill=(222, 214, 190, 170))
        draw.ellipse((x-r+2, y-r+2, x+r-2, y+r-2), fill=(247, 244, 233, 255))
    for x, y, color in [(850, 65, (71, 157, 208, 100)), (820, 462, (93, 167, 128, 110))]:
        points = []
        for i in range(11):
            angle = -math.pi / 2 + i * 4 * math.pi / 10
            radius = 17 if i % 2 == 0 else 7
            points.append((x + math.cos(angle) * radius, y + math.sin(angle) * radius))
        draw.line(points + [points[0]], fill=color, width=3, joint="curve")
    return image


def load_paper(path: Path | None) -> Image.Image:
    if path is None:
        return make_paper()
    source = Image.open(path).convert("RGB")
    # Crop only at the edges so the art fills a trailer canvas without distortion.
    target_ratio = SIZE[0] / SIZE[1]
    ratio = source.width / source.height
    if ratio > target_ratio:
        width = round(source.height * target_ratio)
        x = (source.width - width) // 2
        source = source.crop((x, 0, x + width, source.height))
    else:
        height = round(source.width / target_ratio)
        y = (source.height - height) // 2
        source = source.crop((0, y, source.width, y + height))
    return source.resize(SIZE, Image.Resampling.LANCZOS)


def load_logo(path: Path) -> Image.Image:
    image = Image.open(path).convert("RGBA")
    alpha = image.getchannel("A")
    bounds = alpha.point(lambda value: 255 if value > 28 else 0).getbbox()
    if bounds is None:
        raise ValueError(f"Logo has no visible pixels: {path}")
    image = image.crop(bounds)
    scale = min(1380 / image.width, 700 / image.height)
    return image.resize((round(image.width * scale), round(image.height * scale)), Image.Resampling.LANCZOS)


def smoothstep(value: float) -> float:
    t = max(0.0, min(1.0, value))
    return t * t * (3.0 - 2.0 * t)


def draw_character(canvas: Image.Image, tip: tuple[float, float], time: float, fade: float) -> None:
    if fade <= 0:
        return
    tip = (tip[0] / 2, tip[1] / 2)
    x, y = tip
    # The little doodle hovers beside its crayon as it traces the two logo rows.
    bob = math.sin(time * 8.0) * 2.4
    x -= 53
    y += 62 + bob
    layer = Image.new("RGBA", PREVIEW_SIZE)
    d = ImageDraw.Draw(layer, "RGBA")
    ink = (32, 112, 229, round(235 * fade))
    shadow = (20, 79, 158, round(85 * fade))
    d.ellipse((x-18, y-19, x+17, y+16), outline=ink, width=5)
    d.ellipse((x-8, y-7, x-5, y-4), fill=ink)
    d.ellipse((x+5, y-7, x+8, y-4), fill=ink)
    d.arc((x-8, y-2, x+8, y+9), 5, 165, fill=ink, width=2)
    d.line((x, y+16, x+1, y+66), fill=ink, width=6)
    d.line((x, y+31, x-20, y+50), fill=ink, width=5)
    d.line((x, y+31, tip[0]-13, tip[1]+12), fill=ink, width=5)
    d.line((x+1, y+65, x-17, y+91), fill=ink, width=6)
    d.line((x+1, y+65, x+20, y+89), fill=ink, width=6)
    d.line((tip[0]-13, tip[1]+12, tip[0]-1, tip[1]+1), fill=(248, 179, 35, round(255*fade)), width=10)
    d.polygon([(tip[0]-1, tip[1]+1), (tip[0]+4, tip[1]-3), (tip[0]+3, tip[1]+5)], fill=(92, 65, 45, round(255*fade)))
    d.ellipse((tip[0]-3, tip[1]-3, tip[0]+3, tip[1]+3), fill=(255, 222, 77, round(255*fade)))
    d.ellipse((x-15, y+91, x+18, y+98), fill=shadow)
    canvas.alpha_composite(layer.resize(SIZE, Image.Resampling.LANCZOS))


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--logo", type=Path, default=DEFAULT_LOGO)
    parser.add_argument("--background", type=Path, default=DEFAULT_PAPER)
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    parser.add_argument("--mp4-out", type=Path, default=DEFAULT_MP4)
    args = parser.parse_args()
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.mp4_out.parent.mkdir(parents=True, exist_ok=True)
    background = load_paper(args.background).convert("RGBA")
    logo = load_logo(args.logo)
    left = (SIZE[0] - logo.width) // 2
    top = (SIZE[1] - logo.height) // 2 - 5
    split = round(logo.height * (0.49 if args.logo == SUPPLIED_LOGO else 0.43))
    sys.path.insert(0, str(ROOT / "Tools/TrailerVideoVendor"))
    import imageio_ffmpeg  # Local, workspace-only copy of the MP4 encoder.

    writer = imageio_ffmpeg.write_frames(
        str(args.mp4_out), SIZE, fps=FPS, codec="libx264", quality=8,
        macro_block_size=2,
        output_params=["-movflags", "+faststart"],
    )
    writer.send(None)
    frames: list[Image.Image] = []
    for index in range(round(DURATION * FPS)):
        t = index / FPS
        top_progress = smoothstep((t - 0.55) / 2.85)
        lower_progress = smoothstep((t - 3.35) / 2.7)
        canvas = background.copy()
        reveal = Image.new("L", logo.size, 0)
        mask_draw = ImageDraw.Draw(reveal)
        if top_progress > 0:
            mask_draw.rectangle((0, 0, int(top_progress * logo.width), split), fill=255)
        if lower_progress > 0:
            mask_draw.rectangle((0, split, int(lower_progress * logo.width), logo.height), fill=255)
        # Keep the exact source pixels; only the reveal mask is animated.
        a = Image.composite(logo.getchannel("A"), Image.new("L", logo.size), reveal)
        partial = logo.copy()
        partial.putalpha(a)
        canvas.alpha_composite(partial, (left, top))
        if 0.45 < t < 6.35:
            if t < 3.4:
                tip = (left + top_progress * logo.width, top + split * 0.6)
            else:
                tip = (left + lower_progress * logo.width, top + split + (logo.height-split)*0.6)
            fade = min(1.0, (t-0.45)*6, (6.35-t)*5)
            draw_character(canvas, tip, t, fade)
        if t > 6.25:
            # A restrained finishing glint, not a white flash over the artwork.
            glint = smoothstep((t-6.25)/0.4) * (1-smoothstep((t-6.7)/0.45))
            if glint:
                fx = Image.new("RGBA", SIZE)
                d = ImageDraw.Draw(fx, "RGBA")
                cx, cy = left + logo.width - 13, top + logo.height - 17
                for ang in range(0, 360, 45):
                    a0 = math.radians(ang)
                    d.line((cx + math.cos(a0)*20, cy + math.sin(a0)*20,
                            cx + math.cos(a0)*48, cy + math.sin(a0)*48),
                           fill=(247, 179, 40, round(180*glint)), width=6)
                canvas.alpha_composite(fx.filter(ImageFilter.GaussianBlur(0.25)))
        rgb = canvas.convert("RGB")
        writer.send(rgb.tobytes())
        if index % 2 == 0:
            frames.append(rgb.resize(PREVIEW_SIZE, Image.Resampling.LANCZOS).quantize(
                colors=180, method=Image.Quantize.FASTOCTREE))
    writer.close()
    frames[0].save(args.out, save_all=True, append_images=frames[1:],
                   duration=round(2000/FPS), loop=0, optimize=False, disposal=2)
    print(f"Wrote {args.mp4_out} ({round(DURATION*FPS)} frames, {FPS} fps)")
    print(f"Wrote {args.out} ({len(frames)} frames, {FPS//2} fps preview)")


if __name__ == "__main__":
    main()

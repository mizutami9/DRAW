"""Render an eight-second NICO DRAW trailer end card from approved local art."""

from __future__ import annotations

import math
import argparse
from pathlib import Path
import sys
import wave

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

from make_logo_reveal import ROOT, SIZE, PREVIEW_SIZE, SUPPLIED_LOGO, SUPPLIED_PAPER, load_logo, load_paper, smoothstep


FPS = 30
DURATION = 8.0
OUT = ROOT / "Builds/Trailer"
MP4 = OUT / "NICO_DRAW_end_card_8s_toys.mp4"
GIF = OUT / "NICO_DRAW_end_card_8s_toys_preview.gif"
AUDIO = OUT / "NICO_DRAW_end_card_8s_toys_sfx.wav"
FONT = ROOT / "Assets/Art/Fonts/Yomogi-Regular.ttf"
FFMPEG = ROOT / "Tools/TrailerVideoVendor/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe"
DECOR = ROOT / "Assets/Resources/StageDecorations/CrayonSet"


def smooth_bounce(time: float) -> tuple[float, float, float]:
    """Logo top, x-scale, angle in degrees."""
    target = 74.0
    if time < 0.12:
        return -610.0, 1.0, -7.0
    if time < 1.05:
        u = (time-0.12)/0.93
        return -610+(target+610)*u*u, 1.0, -7*(1-u)
    if time < 1.18:
        u = (time-1.05)/0.13
        return target+24*math.sin(math.pi*u), 1+0.075*math.sin(math.pi*u), -2.4*math.sin(math.pi*u)
    if time < 1.47:
        u = (time-1.18)/0.29
        return target-42*math.sin(math.pi*u), 1-0.018*math.sin(math.pi*u), 1.3*math.sin(math.pi*u)
    if time < 1.66:
        u = (time-1.47)/0.19
        return target+11*math.sin(math.pi*u), 1+0.017*math.sin(math.pi*u), -0.7*math.sin(math.pi*u)
    return target, 1.0, 0.0


def text_layer(text: str, size: int, color: tuple[int, int, int],
               stroke: tuple[int, int, int]) -> Image.Image:
    image = Image.new("RGBA", (SIZE[0], 150))
    draw = ImageDraw.Draw(image)
    font = ImageFont.truetype(str(FONT), size)
    draw.text((SIZE[0]//2, 77), text, anchor="mm", font=font,
              fill=(*color, 255), stroke_width=2, stroke_fill=(*stroke, 255))
    return image


def reveal_text(canvas: Image.Image, art: Image.Image, time: float,
                start: float, top: int, travel: int) -> None:
    if time <= start:
        return
    progress = smoothstep((time-start)/0.38)
    alpha = art.getchannel("A").point(lambda value: round(value*progress))
    item = art.copy()
    item.putalpha(alpha)
    canvas.alpha_composite(item, (0, round(top+(1-progress)*travel)))


def draw_crayon_star(draw: ImageDraw.ImageDraw, x: int, y: int,
                     radius: float, color: tuple[int, int, int], alpha: int) -> None:
    points = []
    for i in range(11):
        angle = -math.pi/2 + i*4*math.pi/10
        r = radius if i % 2 == 0 else radius*0.42
        points.append((x+math.cos(angle)*r, y+math.sin(angle)*r))
    draw.line(points+[points[0]], fill=(*color, alpha), width=5, joint="curve")


def make_audio() -> None:
    rate = 48000
    mix = np.zeros((round(DURATION*rate), 2), dtype=np.float64)
    def plink(onset: float, pitch: float, volume: float, length: float = 0.34,
              pan: float = 0.0) -> None:
        samples = round(length*rate)
        seconds = np.arange(samples)/rate
        # Soft toy/wooden-marimba transients; bright but no heavy thud.
        chirp = pitch*(1+0.12*np.exp(-seconds*48))
        phase = 2*np.pi*np.cumsum(chirp)/rate
        envelope = (1-np.exp(-seconds*280))*np.exp(-seconds*14)
        tone = (np.sin(phase)+0.31*np.sin(phase*2.01)+0.14*np.sin(phase*3.03))
        clip = tone*envelope*volume
        start = round(onset*rate)
        finish = min(len(mix), start+samples)
        mix[start:finish, 0] += clip[:finish-start]*(1-pan)*0.78
        mix[start:finish, 1] += clip[:finish-start]*(1+pan)*0.78

    rng = np.random.default_rng(5090120)
    whoosh_start, whoosh_length = 0.58, 0.47
    samples = round(whoosh_length*rate)
    seconds = np.arange(samples)/rate
    raw = rng.standard_normal(samples)
    air = raw-np.convolve(raw, np.ones(31)/31, mode="same")
    envelope = np.sin(np.pi*seconds/whoosh_length)**1.6
    start = round(whoosh_start*rate)
    mix[start:start+samples] += (air*envelope*0.017)[:, None]
    plink(1.03, 590, 0.31, 0.46)
    plink(1.14, 950, 0.075, 0.21, -0.25)
    plink(1.25, 770, 0.060, 0.20, 0.28)
    for onset, pitch, pan in [(1.26, 870, -0.46), (1.40, 1060, 0.45),
                               (1.52, 730, -0.38), (1.63, 950, 0.42)]:
        plink(onset, pitch, 0.070, 0.26, pan)
    plink(1.91, 1110, 0.085, 0.25)
    plink(2.70, 1320, 0.10, 0.30)
    plink(2.82, 1760, 0.06, 0.22)
    peak = float(np.max(np.abs(mix)))
    if peak > 0.84:
        mix *= 0.84/peak
    pcm = np.clip(mix*32767, -32768, 32767).astype("<i2")
    with wave.open(str(AUDIO), "wb") as wav:
        wav.setnchannels(2)
        wav.setsampwidth(2)
        wav.setframerate(rate)
        wav.writeframes(pcm.tobytes())


def load_prop(name: str, width: int) -> Image.Image:
    image = Image.open(DECOR / name).convert("RGBA")
    bounds = image.getchannel("A").point(lambda value: 255 if value > 22 else 0).getbbox()
    if bounds is None:
        raise ValueError(f"Decoration is empty: {name}")
    image = image.crop(bounds)
    return image.resize((width, round(width*image.height/image.width)), Image.Resampling.LANCZOS)


def prop_state(prop: dict, time: float) -> tuple[Image.Image, int, int, int] | None:
    if time < prop["start"]:
        return None
    sprite = prop["image"]
    enter = prop["start"]
    landing = prop["landing"]
    if time < landing:
        progress = (time-enter)/(landing-enter)
        y = -sprite.height-120 + (prop["top"]+sprite.height+120)*progress*progress
        sway = 20*math.sin(progress*math.pi*1.7)
        angle = -11*(1-progress) if prop["center"] < SIZE[0]/2 else 11*(1-progress)
    else:
        elapsed = time-landing
        y = prop["top"] + 20*math.exp(-elapsed*4.1)*math.sin(elapsed*17)
        sway = 6*math.sin(elapsed*2.4)*math.exp(-elapsed*0.22)
        angle = 5*math.sin(elapsed*3.5)*math.exp(-elapsed*0.7)
    rotated = sprite.rotate(angle, Image.Resampling.BICUBIC, expand=True)
    center = round(prop["center"]+sway)
    return rotated, round(center-rotated.width/2), round(y), center


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--no-wishlist", action="store_true",
                        help="Remove the wishlist text and its panel, preserving the katan audio.")
    args = parser.parse_args()
    mp4 = OUT / "NICO_DRAW_end_card_8s_toys_katan_no_wishlist.mp4" if args.no_wishlist else MP4
    gif = OUT / "NICO_DRAW_end_card_8s_toys_katan_no_wishlist_preview.gif" if args.no_wishlist else GIF
    audio = OUT / "NICO_DRAW_end_card_8s_toys_katan.mp4" if args.no_wishlist else AUDIO
    if args.no_wishlist and not audio.is_file():
        raise FileNotFoundError(f"Original katan video required: {audio}")
    OUT.mkdir(parents=True, exist_ok=True)
    background = load_paper(SUPPLIED_PAPER).convert("RGBA")
    logo = load_logo(SUPPLIED_LOGO)
    logo = logo.resize((round(logo.width*0.79), round(logo.height*0.79)), Image.Resampling.LANCZOS)
    logo_x = (SIZE[0]-logo.width)//2
    props = [
        dict(image=load_prop("airplane.png", 292), center=311, top=191, start=0.13, landing=1.22),
        dict(image=load_prop("dice.png", 170), center=1600, top=169, start=0.20, landing=1.34),
        dict(image=load_prop("crayon.png", 137), center=206, top=414, start=0.30, landing=1.47),
        dict(image=load_prop("gift-box.png", 166), center=1721, top=411, start=0.38, landing=1.58),
    ]
    date_art = text_layer("OUT DECEMBER 10!", 103, (27, 72, 136), (13, 49, 98))
    wish_art = text_layer("Wishlist Now on Steam", 82, (23, 84, 155), (14, 59, 115))
    sys.path.insert(0, str(ROOT / "Tools/TrailerVideoVendor"))
    import imageio_ffmpeg

    if not args.no_wishlist:
        make_audio()
    writer = imageio_ffmpeg.write_frames(
        str(mp4), SIZE, fps=FPS, codec="libx264", quality=8,
        macro_block_size=2, output_params=["-movflags", "+faststart"],
        audio_path=str(audio), audio_codec="copy" if args.no_wishlist else "aac",
    )
    writer.send(None)
    previews: list[Image.Image] = []
    for frame in range(round(DURATION*FPS)):
        time = frame/FPS
        canvas = background.copy()
        prop_frames = [state for prop in props if (state := prop_state(prop, time)) is not None]
        ropes = ImageDraw.Draw(canvas, "RGBA")
        for sprite, x_prop, y_prop, center in prop_frames:
            ropes.line((center, -4, center, y_prop+19), fill=(105, 111, 122, 172), width=3)
            ropes.ellipse((center-6, max(0, y_prop+9), center+6, max(0, y_prop+21)),
                          outline=(101, 107, 118, 160), width=2)
        top, x_scale, angle = smooth_bounce(time)
        if time >= 0.12:
            wobble = 1.0-0.07*(x_scale-1.0)/0.075 if x_scale > 1 else 1.0
            sprite = logo.resize((round(logo.width*x_scale), round(logo.height*wobble)), Image.Resampling.LANCZOS)
            sprite = sprite.rotate(angle, Image.Resampling.BICUBIC, expand=True)
            x = round(SIZE[0]/2-sprite.width/2)
            y = round(top-(sprite.height-logo.height)/2)
            shade = Image.new("RGBA", sprite.size, (57, 46, 32, 0))
            shade.putalpha(sprite.getchannel("A").point(lambda value: round(value*0.21)).filter(
                ImageFilter.GaussianBlur(10)))
            canvas.alpha_composite(shade, (x+12, y+14))
            canvas.alpha_composite(sprite, (x, y))
        for sprite, x_prop, y_prop, center in prop_frames:
            canvas.alpha_composite(sprite, (x_prop, y_prop))
        draw = ImageDraw.Draw(canvas, "RGBA")
        if 1.05 <= time < 2.05:
            impact = 1-smoothstep((time-1.05)/0.9)
            cx, cy = SIZE[0]//2, 586
            for index in range(10):
                angle0 = math.pi*index/9
                dx = math.cos(angle0)*(310+80*(1-impact))
                dy = math.sin(angle0)*(35+38*(1-impact))
                color = ((240, 171, 35) if index % 2 else (52, 143, 217))
                draw.line((cx+dx*0.85, cy+dy*0.85, cx+dx, cy+dy),
                          fill=(*color, round(130*impact)), width=5)
        if time >= 1.64:
            show = smoothstep((time-1.64)/0.40)
            highlight = Image.new("RGBA", SIZE)
            hd = ImageDraw.Draw(highlight, "RGBA")
            left = round(438+(1-show)*500)
            hd.rounded_rectangle((left, 681, 1485, 752), radius=22,
                                 fill=(255, 221, 104, round(104*show)))
            canvas.alpha_composite(highlight)
        reveal_text(canvas, date_art, time, 1.80, 610, 48)
        if not args.no_wishlist and time >= 2.56:
            show = smoothstep((time-2.56)/0.43)
            card = Image.new("RGBA", SIZE)
            cd = ImageDraw.Draw(card, "RGBA")
            drop = round((1-show)*44)
            cd.rounded_rectangle((402, 815+drop, 1518, 939+drop), radius=21,
                                 fill=(255, 252, 232, round(237*show)),
                                 outline=(62, 143, 208, round(205*show)), width=5)
            canvas.alpha_composite(card)
        if not args.no_wishlist:
            reveal_text(canvas, wish_art, time, 2.68, 798, 44)
        if time >= 3.2:
            sparkle = (math.sin(time*3.4)+1)/2
            fx = Image.new("RGBA", SIZE)
            fd = ImageDraw.Draw(fx, "RGBA")
            draw_crayon_star(fd, 1550, 690, 20+sparkle*5, (236, 171, 36), round(58+58*sparkle))
            draw_crayon_star(fd, 389, 790, 13+sparkle*3, (60, 150, 208), round(45+45*(1-sparkle)))
            canvas.alpha_composite(fx)
        rgb = canvas.convert("RGB")
        writer.send(rgb.tobytes())
        if frame % 3 == 0:
            previews.append(rgb.resize(PREVIEW_SIZE, Image.Resampling.LANCZOS).quantize(
                colors=180, method=Image.Quantize.FASTOCTREE))
    writer.close()
    previews[0].save(gif, save_all=True, append_images=previews[1:],
                     duration=round(3000/FPS), loop=0, optimize=False, disposal=2)
    print(f"Wrote {mp4}, {gif}; audio source: {audio}")


if __name__ == "__main__":
    main()

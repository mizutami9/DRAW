"""Draw six consistent transparent stick-figure brush-swing cels."""

from __future__ import annotations

import json
from pathlib import Path

from PIL import Image, ImageDraw


OUT = Path(__file__).resolve().parent / "poses"
BLUE = (14, 70, 151, 255)
BLUE_LIGHT = (79, 157, 232, 210)
PAPER_EDGE = (255, 253, 241, 235)

# Head, hip, elbow/hand pairs, knee/foot pairs, and the tip of the crayon.
# Six genuinely different silhouette poses, all drawn with the same face and
# line weight so the trailer character does not morph between shots.
POSES = [
    dict(name="leap", head=(188, 128), hip=(186, 300),
         left=((135, 220), (112, 180)), right=((240, 180), (278, 116)),
         legs=(((135, 350), (100, 310)), ((232, 347), (273, 321))), tip=(320, 70)),
    dict(name="side_sweep", head=(169, 142), hip=(175, 308),
         left=((113, 230), (73, 275)), right=((257, 234), (316, 228)),
         legs=(((129, 373), (94, 403)), ((225, 357), (278, 369))), tip=(365, 225)),
    dict(name="overhead", head=(184, 139), hip=(185, 305),
         left=((118, 188), (94, 131)), right=((236, 181), (253, 89)),
         legs=(((148, 371), (117, 408)), ((219, 367), (246, 406))), tip=(253, 34)),
    dict(name="low_arc", head=(181, 194), hip=(180, 329),
         left=((113, 265), (81, 339)), right=((243, 274), (305, 314)),
         legs=(((128, 368), (73, 391)), ((245, 372), (315, 382))), tip=(348, 346)),
    dict(name="reverse_flick", head=(203, 134), hip=(197, 300),
         left=((145, 191), (106, 131)), right=((263, 214), (297, 168)),
         legs=(((154, 367), (119, 406)), ((245, 340), (283, 299))), tip=(340, 124)),
    dict(name="final_twirl", head=(181, 153), hip=(183, 306),
         left=((115, 193), (79, 126)), right=((242, 171), (281, 96)),
         legs=(((129, 352), (97, 405)), ((240, 339), (291, 378))), tip=(317, 54)),
]

PROUD_POSE = dict(name="proud", head=(184, 143), hip=(188, 307),
                  left=((128, 224), (155, 292)), right=((248, 205), (282, 132)),
                  legs=(((142, 371), (108, 414)), ((235, 366), (273, 410))), tip=(321, 90))


def line(draw: ImageDraw.ImageDraw, points: list[tuple[int, int]], width: int = 17) -> None:
    draw.line(points, fill=PAPER_EDGE, width=width+9, joint="curve")
    draw.line(points, fill=BLUE_LIGHT, width=width+4, joint="curve")
    draw.line(points, fill=BLUE, width=width, joint="curve")
    for x, y in points:
        draw.ellipse((x-width/2, y-width/2, x+width/2, y+width/2), fill=BLUE)


def render_pose(pose: dict) -> Image.Image:
    image = Image.new("RGBA", (512, 512))
    draw = ImageDraw.Draw(image, "RGBA")
    hx, hy = pose["head"]
    hip = pose["hip"]
    shoulder = (hx, hy+64)
    line(draw, [shoulder, (hx+3, hy+115), hip], 19)
    for elbow, hand in (pose["left"], pose["right"]):
        line(draw, [shoulder, elbow, hand], 17)
    for knee, foot in pose["legs"]:
        line(draw, [hip, knee, foot], 18)
    draw.ellipse((hx-45, hy-48, hx+45, hy+42), outline=PAPER_EDGE, width=20)
    draw.ellipse((hx-45, hy-48, hx+45, hy+42), outline=BLUE, width=12)
    draw.ellipse((hx-19, hy-6, hx-12, hy+1), fill=BLUE)
    draw.ellipse((hx+14, hy-6, hx+21, hy+1), fill=BLUE)
    draw.arc((hx-16, hy+1, hx+17, hy+25), 5, 170, fill=BLUE, width=5)
    hand = pose["right"][1]
    tip = pose["tip"]
    draw.line([hand, tip], fill=PAPER_EDGE, width=25)
    draw.line([hand, tip], fill=(247, 170, 18, 255), width=17)
    draw.ellipse((hand[0]-10, hand[1]-10, hand[0]+10, hand[1]+10), fill=BLUE)
    draw.ellipse((tip[0]-5, tip[1]-5, tip[0]+5, tip[1]+5), fill=(89, 59, 36, 255))
    return image


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    for index, pose in enumerate(POSES, 1):
        image = render_pose(pose)
        target = OUT / f"pose_{index:02d}_{pose['name']}.png"
        image.save(target)
        print(target)
    proud_target = OUT / "pose_07_proud.png"
    render_pose(PROUD_POSE).save(proud_target)
    print(proud_target)
    (OUT / "pose_anchors.json").write_text(
        json.dumps([{"name": p["name"], "tip": p["tip"]} for p in [*POSES, PROUD_POSE]], indent=2),
        encoding="utf-8",
    )


if __name__ == "__main__":
    main()

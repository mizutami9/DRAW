"""Create readable contact sheets and a source manifest from editor captures."""
import argparse
import hashlib
import json
from pathlib import Path
import re
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=Path(r"D:\04_tiktok_game\NICODROW\CAMERA_REVIEW"))
    args = parser.parse_args()
    output = args.output
    font = ImageFont.truetype("C:/Windows/Fonts/meiryo.ttc", 23)
    pattern = re.compile(r"^(\d+-\d+) (close|far) dedicated=(True|False) group=(True|False) center=\(([^)]+)\) size=([\d.]+) visible=(\d)/4")
    frames = []
    for line in (output / "camera-review.txt").read_text(encoding="utf-8-sig").splitlines():
        match = pattern.match(line)
        if not match:
            continue
        stage, state, dedicated, group, center, size, visible = match.groups()
        image = output / f"{stage}-{state}.png"
        with Image.open(image) as picture:
            if picture.size != (1600, 900):
                raise ValueError(f"Unexpected capture resolution: {image}")
        frames.append({"stage": stage, "placement": state, "dedicated": dedicated == "True",
                       "group": group == "True", "center": center, "size": float(size),
                       "visible": int(visible), "image": image.name})
    if len(frames) != 90 or len({(r['stage'], r['placement']) for r in frames}) != 90:
        raise ValueError("Expected 45 stages x two placements.")

    for first, last in [(1, 5), (6, 10), (11, 15)]:
        sheet = Image.new("RGB", (1280, 15 * 212), "#f3eedc")
        draw = ImageDraw.Draw(sheet)
        for index, (world, number) in enumerate((w, n) for w in range(first, last + 1) for n in range(1, 4)):
            for column, state in enumerate(["close", "far"]):
                with Image.open(output / f"{world}-{number}-{state}.png") as image:
                    image.thumbnail((640, 180))
                    x, y = column * 640, index * 212
                    sheet.paste(image, (x + (640 - image.width) // 2, y + 32))
                    draw.text((x + 10, y + 2), f"{world}-{number}　{'近い配置' if state == 'close' else '離れた配置'}", fill="#24353d", font=font)
        sheet.save(output / f"overview-{first}-{last}.jpg", quality=91)

    comparison = Image.new("RGB", (1600, 980), "#f3eedc")
    draw = ImageDraw.Draw(comparison)
    pairs = [("close-before", "調整前：4人が近い"), ("close", "調整後：4人が近い"),
             ("far-before", "調整前：4人が離れている"), ("far", "調整後：4人が離れている")]
    for index, (name, label) in enumerate(pairs):
        with Image.open(output / f"2-2-{name}.png") as image:
            image.thumbnail((800, 450))
            x, y = index % 2 * 800, index // 2 * 490
            comparison.paste(image, (x, y + 40))
            draw.text((x + 14, y + 7), label, fill="#24353d", font=font)
    comparison.save(output / "2-2-comparison.jpg", quality=95)

    sources = {}
    for relative in ["Assets/Scripts/CameraFollow2D.cs", "Assets/Scripts/StageCameraBottomLimit.cs",
                     "Assets/Scripts/PlayerController2D.cs", "Assets/Scripts/BodyBuilder.cs",
                     "Assets/Scripts/StageLoader.cs", "Assets/Resources/StageCameraFraming.json"]:
        sources[relative] = hashlib.sha256((ROOT / relative).read_bytes()).hexdigest()
    unexpected = [r for r in frames if r['group'] and not r['dedicated'] and r['visible'] != 4]
    manifest = {"scope": "Editor composition review; four posed avatars, no clear or live network test",
                "resolution": [1600, 900], "frames": frames, "sourceSHA256": sources,
                "groupFramesWithClipping": unexpected}
    (output / "review-manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    html = (output / "index.html").read_text(encoding="utf-8-sig")
    navigation = ("<nav><p><a href='2-2-comparison.jpg'>2-2 調整前／調整後の比較</a>　"
                  "<a href='overview-1-5.jpg'>1～5 一覧</a>　<a href='overview-6-10.jpg'>6～10 一覧</a>　"
                  "<a href='overview-11-15.jpg'>11～15 一覧</a></p></nav>"
                  "<p>個別追従の10-1は各自の画面を使う方式を維持しています。離れた味方が同じ画面に全員映る設定ではありません。</p>")
    html = html.replace("<h1>4人カメラ比較</h1>", "<h1>4人カメラ比較</h1>" + navigation)
    (output / "index.html").write_text(html, encoding="utf-8")
    (output / "README.txt").write_text(
        "index.html を開くと全45ステージの近い配置／離れた配置を比較できます。\n"
        "2-2-comparison.jpg は2-2の調整前後です。各PNGは1600×900です。\n"
        "実際の生成ステージとキャラを構図確認用に配置した画像です。攻略・実機マルチ同期試験ではありません。\n"
        "固定・アンカー・個別追従のカメラ方式は維持しています。10-1の遠い配置は操作キャラの個別画面です。\n"
        "座標・倍率・表示内の人数は camera-review.txt、構図情報とソース照合はreview-manifest.jsonにあります。\n",
        encoding="utf-8")
    print(f"Created gallery: {len(frames)} frames; unexpected group clipping: {len(unexpected)}")
    for row in unexpected:
        print(row['stage'], row['placement'], row['visible'])


if __name__ == "__main__":
    main()

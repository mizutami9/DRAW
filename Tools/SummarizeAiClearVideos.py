"""Build an audit and a contact sheet from the published clear recordings."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import textwrap

from PIL import Image, ImageDraw, ImageFont

from RecordAiClearVideos import STAGES


def ffmpeg_details(ffmpeg, video):
    result = subprocess.run(
        [str(ffmpeg), "-hide_banner", "-i", str(video)],
        capture_output=True, encoding="utf-8", errors="replace",
    )
    duration = re.search(r"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)", result.stderr)
    stream = next((line for line in result.stderr.splitlines() if "Video:" in line), "")
    size = re.search(r"\b(\d{2,5})x(\d{2,5})\b", stream)
    fps = re.search(r"([\d.]+) fps\b", stream)
    if not all((duration, size, fps)):
        raise ValueError("FFmpeg could not read the duration, resolution or frame rate.")
    hours, minutes, seconds = duration.groups()
    with video.open("rb") as source:
        digest = hashlib.file_digest(source, "sha256").hexdigest()
    return {
        "file": video.name,
        "width": int(size[1]),
        "height": int(size[2]),
        "fps": float(fps[1]),
        "durationSeconds": round(int(hours) * 3600 + int(minutes) * 60 + float(seconds), 3),
        "sha256": digest,
    }


def build_overview(output, previews, recorded, previewed):
    columns = 4
    tile_width = 320
    image_height = 180
    gap = 14
    tile_height = image_height + 29
    rows = (len(STAGES) + columns - 1) // columns
    canvas = Image.new(
        "RGB", (gap + columns * (tile_width + gap), gap + rows * (tile_height + gap)),
        "#f5eee2",
    )
    draw = ImageDraw.Draw(canvas)
    try:
        font = ImageFont.truetype("arial.ttf", 17)
    except OSError:
        font = ImageFont.load_default()

    for index, stage in enumerate(STAGES):
        row, column = divmod(index, columns)
        left = gap + column * (tile_width + gap)
        top = gap + row * (tile_height + gap)
        draw.rectangle((left, top, left + tile_width - 1, top + tile_height - 1), fill="#fffaf2")
        if stage in previewed:
            try:
                with Image.open(previews / f"{stage}.jpg") as preview:
                    preview.thumbnail((tile_width, image_height), Image.Resampling.LANCZOS)
                    canvas.paste(preview, (
                        left + (tile_width - preview.width) // 2,
                        top + (image_height - preview.height) // 2,
                    ))
            except OSError:
                draw.text((left + 12, top + 12), "Preview unavailable", font=font, fill="#45392d")
        elif stage in recorded:
            draw.text((left + 12, top + 12), "Preview unavailable", font=font, fill="#45392d")
        else:
            draw.text((left + 12, top + 12), "Not recorded", font=font, fill="#45392d")
        draw.text((left + 12, top + image_height + 5), stage, font=font, fill="#45392d")
    canvas.save(output / "CLEAR_OVERVIEW.jpg", quality=94)


def write_readme(output, results, recorded):
    completed = [stage for stage in STAGES if stage in recorded]
    pending = [stage for stage in STAGES if stage not in recorded]
    lines = textwrap.dedent("""\
        # NICO DRAW AIクリア動画

        全45ステージのうち、過去のAI試験でクリアした19ステージが今回の録画対象です。
        4つの個別プロファイルを使い、ローカルDirect TCPで4クライアントを接続しました。
        動画は実時間30 FPSのH.264 MP4で、BGMはOFF、ホスト1画面分のSEだけを収録しています。
        各公開動画は4クライアントすべてのクリアログと照合済みです。
        全体試験の判定には同期差分なども含まれます。ステージをクリアしていても、不具合ゼロや4人全員の生存は保証されません。
        表の死亡数はリスポーン検出数です。脱落方式のステージの脱落人数は含まれません。
        14-2の過去の確認ではスライム1人が生存してクリアしました。今回の生存状況は各試行ログを参照してください。
        """).splitlines()
    lines.extend([
        "",
        f"録画済み（{len(completed)}/{len(STAGES)}）　{'、'.join(completed) or 'なし'}",
        f"未収録（{len(pending)}）　{'、'.join(pending) or 'なし'}",
        "",
        "| ステージ | クリア動画 | 全体試験 | 同期差分 | 死亡 | リトライ | 例外 |",
        "| --- | --- | --- | --- | --- | --- | --- |",
    ])
    for stage in STAGES:
        result = results.get(stage, {})
        video = f"[MP4]({recorded[stage]['file']})" if stage in recorded else "未収録"
        columns = [
            result[key] if result.get(key) is not None else "—"
            for key in ("testResult", "networkDesync", "deaths", "retries", "exceptions")
        ]
        lines.append("| " + " | ".join(map(str, [stage, video, *columns])) + " |")
    lines.extend([
        "",
        "- [全ステージの末尾画面一覧](CLEAR_OVERVIEW.jpg)",
        "- [録画ファイルの仕様とSHA-256](audit.json)",
        "- [試行結果とログの参照先](index.json)",
    ])
    (output / "README_JA.md").write_text("\n".join(lines) + "\n", encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=Path(r"D:\04_tiktok_game\NICODROW\AI_CLEAR"))
    parser.add_argument("--ffmpeg", type=Path, default=Path("ffmpeg"))
    args = parser.parse_args()

    results = json.loads((args.output / "index.json").read_text(encoding="utf-8-sig"))["results"]
    previews = args.output / "previews"
    previews.mkdir(exist_ok=True)
    recorded = {}
    previewed = set()
    errors = {}
    for stage in STAGES:
        result = results.get(stage, {})
        if not (result.get("cleared") and result.get("videoValid") and result.get("video")
                and result.get("audioPolicy") == "host-se-only" and result.get("audioValid")):
            continue
        video = args.output / result["video"]
        try:
            recorded[stage] = ffmpeg_details(args.ffmpeg, video)
            subprocess.run([
                str(args.ffmpeg), "-hide_banner", "-v", "error", "-y", "-sseof", "-1",
                "-i", str(video), "-vf", "scale=640:-2", "-frames:v", "1",
                str(previews / f"{stage}.jpg"),
            ], check=True, capture_output=True, encoding="utf-8", errors="replace")
            previewed.add(stage)
        except (ValueError, OSError, subprocess.CalledProcessError) as error:
            errors[stage] = getattr(error, "stderr", None) or str(error)
            print(f"{stage}: {errors[stage]}")

    audit = {"targetCount": len(STAGES), "recorded": recorded, "errors": errors}
    (args.output / "audit.json").write_text(
        json.dumps(audit, ensure_ascii=False, indent=2) + "\n", encoding="utf-8",
    )
    build_overview(args.output, previews, recorded, previewed)
    write_readme(args.output, results, recorded)
    print(f"Audited {len(recorded)}/{len(STAGES)} recordings.")
    return int(bool(errors))


if __name__ == "__main__":
    raise SystemExit(main())

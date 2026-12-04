"""Build a gallery from actual Unity monitor/camera composition captures."""
import argparse
import hashlib
import html
import json
from pathlib import Path
import re


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    output = parser.parse_args().output
    pattern = re.compile(r"^(\d+-\d+) (close|far|separated) dedicated=(True|False) group=(True|False) center=\(([^)]+)\) size=([\d.]+) visible=(\d)/4.*localContext=(True|False)")
    frames = []
    for line in (output / "camera-review.txt").read_text(encoding="utf-8-sig").splitlines():
        match = pattern.match(line)
        if not match:
            continue
        stage, placement, dedicated, group, center, size, visible, local = match.groups()
        frame = dict(stage=stage, placement=placement, dedicated=dedicated == "True", group=group == "True",
                     center=center, size=float(size), visible=int(visible), local_context=local == "True",
                     image=f"{stage}-{placement}.png")
        if not (output / frame["image"]).exists():
            raise ValueError(f"Missing capture: {frame['image']}")
        if not frame["dedicated"] and frame["size"] > 12.01:
            raise ValueError(f"Follow zoom exceeded cap: {frame}")
        if frame["group"] and not frame["dedicated"] and not frame["local_context"] and frame["visible"] < 4:
            raise ValueError(f"Unexpected clipping in group view: {frame}")
        frames.append(frame)
    standard = [r for r in frames if r["placement"] != "separated"]
    if len(standard) != 90 or len({(r['stage'], r['placement']) for r in standard}) != 90:
        raise ValueError("Expected 45 stages x close/far placements")
    root = Path(__file__).resolve().parents[1]
    sources = ["Assets/Scripts/CameraFollow2D.cs", "Assets/Resources/StageCameraFraming.json",
               "Assets/Scripts/DoodleMonitorVisuals.cs", "Assets/Scripts/DoodleMonitorGlyphs.cs",
               "Assets/Scripts/StageObjectFactory.cs", "Assets/Scripts/StageManager.cs",
               "Assets/Editor/CameraFramingReviewExporter.cs", "Assets/Editor/MonitorDesignReviewExporter.cs",
               "Assets/Editor/MonitorAndCoinRegression.cs"]
    manifest = dict(frames=frames, source_sha256={name: hashlib.sha256((root / name).read_bytes()).hexdigest() for name in sources},
                    note="Unity editor composition captures; posed avatars. Not a clear test or a real-network multiplayer test.")
    (output / "review-manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    page = ["""<!doctype html><html lang="ja"><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>NICO DRAW — A案モニターとカメラ確認</title><style>
body{margin:28px auto;padding:0 20px;max-width:1500px;background:#f2eedc;color:#233c4b;font:17px/1.7 system-ui}
h1,h2{line-height:1.4}section{border-top:1px solid #aab9bc;padding:18px 0}.pair{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px}
figure{margin:0}img{width:100%;display:block;border:1px solid #95a8ae}a{color:#176b8a}figcaption{padding:7px 0}small{display:block}
table{border-collapse:collapse;margin:16px 0}td,th{padding:7px 20px;border:1px solid #aab9bc}.note{background:#e0e8e4;padding:16px}
@media(max-width:760px){.pair{grid-template-columns:1fr}body{margin:16px auto}}
</style><h1>A案モニター・人数別コイン・追従カメラ</h1>
<p>A案の実装と、全45ステージの近距離／遠距離配置を確認できます。各画像をクリックすると原寸表示します。</p>
<p class="note">構図を確認するため、実際のステージにキャラを配置したUnity Editor画像です。攻略・実機マルチの同期試験ではありません。
味方が大きく離れた場合は自分中心へ戻るため、画面内が1〜3人になることがあります。固定カメラと既存の個別表示は維持しています。</p>
<p><a href="#monitor">モニター見本</a> ／ <a href="#coins">人数別コイン</a> ／ <a href="#cameras">全ステージのカメラ</a></p>
<section id="monitor"><h2>モニターA案：ゲームと同じコードによる描画</h2>
<a href="monitor-A-runtime.png"><img src="monitor-A-runtime.png"></a>
<p>暗い画面、紺の枠、色鉛筆のハッチ、英数字のLEDドット。日本語などは既存フォントを維持します。</p></section>
<section id="coins"><h2>コイン目標</h2><p>赤・虹のコインは複数点です。表は共有得点の目標です。</p>
<table><tr><th>人数</th><th>12-2：目標／時間</th><th>12-3：目標／時間</th></tr>"""]
    for count, goal2, seconds2, goal3, seconds3 in [(1, 650, 120, 120, 90), (2, 800, 120, 160, 75), (3, 950, 90, 200, 60), (4, 1100, 60, 240, 50)]:
        page.append(f"<tr><td>{count}人</td><td>{goal2}点／{seconds2}秒</td><td>{goal3}点／{seconds3}秒</td></tr>")
    page.append("</table><p>人数別の設定値は自動テストで確認済みです。新しい目標でのクリア試験は行っていません。</p></section><section id='cameras'><h2>カメラ</h2><p>追従は半高12まで。全員を収められない場合は自分の周辺を通常倍率で表示し、半高11以内に再集合したらグループ表示へ戻ります。</p></section>")

    def figure(name, label, detail=""):
        return f"<figure><figcaption>{html.escape(label)}<small>{html.escape(detail)}</small></figcaption><a href='{name}'><img loading='lazy' src='{name}'></a></figure>"

    for world in range(1, 16):
        for number in range(1, 4):
            stage = f"{world}-{number}"
            page.append(f"<section><h2>{stage}</h2><div class='pair'>")
            for row in [r for r in frames if r["stage"] == stage]:
                mode = "固定／専用カメラ" if row["dedicated"] else "自分中心" if row["local_context"] else "グループ追従" if row["group"] else "個別追従"
                placement = {"close": "4人が近い", "far": "4人が離れた", "separated": "極端に離れた"}[row["placement"]]
                page.append(figure(row["image"], f"{placement}：{mode}", f"画面内 {row['visible']}/4人 ／ 半高 {row['size']:g} ／ 中心 {row['center']}"))
            if stage == "4-3":
                for state, label in [("close", "近距離"), ("far", "遠距離")]:
                    page.append(figure(f"4-3-boss-{state}.png", f"入室後のボス部屋：固定／{label}"))
            page.append("</div></section>")
    page.append("<p>座標と表示人数：camera-review.txt ／ ソース照合：review-manifest.json</p></html>")
    (output / "index.html").write_text("\n".join(page), encoding="utf-8")
    print(f"Created gallery: {len(frames)} frames + boss room + runtime monitor preview; follow cap and group visibility passed.")


if __name__ == "__main__":
    main()

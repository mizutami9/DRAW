"""Create the focused review page with UTF-8 labels and original captures."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont


def main():
    output = Path(r"D:\04_tiktok_game\NICODROW\CAMERA_REVIEW_20261202_FIX")
    old = output.parent / "CAMERA_REVIEW"
    font = ImageFont.truetype("C:/Windows/Fonts/meiryo.ttc", 22)

    def compare(filename, pairs):
        sheet = Image.new("RGB", (1600, 490), "#f4efdd")
        draw = ImageDraw.Draw(sheet)
        for index, (path, label) in enumerate(pairs):
            with Image.open(path) as image:
                image.thumbnail((800, 450))
                sheet.paste(image, (index * 800, 40))
            draw.text((index * 800 + 15, 8), label, fill="#253944", font=font)
        sheet.save(output / filename, quality=94)

    for stage in ["10-2", "10-3", "11-3", "9-3"]:
        compare(stage + "-comparison.jpg", [
            (old / (stage + "-close.png"), stage + " 調整前"),
            (output / (stage + "-close.png"), stage + " 調整後")])
    compare("4-3-transition.jpg", [
        (output / "4-3-close.png", "4-3 入室前：通常の追従"),
        (output / "4-3-boss-close.png", "4-3 ボス戦：部屋だけ固定")])

    html = """<!doctype html><meta charset="utf-8"><title>カメラ修正とモニター案</title>
<style>body{background:#f5efdc;color:#263b48;font:17px system-ui;max-width:1500px;margin:30px auto;padding:0 20px}img{width:100%;height:auto}.pair{display:flex;gap:15px}.pair figure{width:50%;margin:0}section{border-top:1px solid #bab7a7;padding:25px 0}a{color:#276a94}</style>
<h1>今回の修正画像</h1>
<p>実際のステージ・カメラで構図確認用に配置したEditor画像です。攻略試験・実機マルチ通信の確認ではありません。</p>
<p><a href="../MONITOR_DESIGNS/index.html">電子掲示板風モニター3案（まだゲームへ一括適用していません）</a> ／ <a href="all-stages.html">全45ステージの近い・遠い配置</a></p>
<section><h2>4-3：入室前とボス戦</h2>
<p>入口では通常追従。ボス戦開始で、屋根・突進の端・HPを含む部屋の固定カメラへ切り替え。</p>
<a href="4-3-transition.jpg"><img src="4-3-transition.jpg"></a>
<p><a href="4-3/index.html">近い配置・離れた配置の両方を見る</a></p></section>
"""
    notes = {
        "10-2": "床下を抑え、護衛対象へフォーカスしても操作キャラとNPCを同じ構図に入れる。",
        "10-3": "専用カメラを押し上げていた共通補正を外し、下側の余白を戻した。弾道は別途、銃口と静止した味方2人の反射を数値比較。",
        "11-3": "移動BOXを基準に床下を減らし、上昇後の最終通路では横方向のBOX制限を解除。",
        "9-3": "左右モニターを内側へ。最上段は背景歯車との重なりも回避。"}
    for stage, note in notes.items():
        html += f'<section><h2>{stage}</h2><p>{note}</p><a href="{stage}-comparison.jpg"><img loading="lazy" src="{stage}-comparison.jpg"></a><p><a href="{stage}-far.png">離れた配置も見る</a></p></section>'
    html += """<section><h2>9-2：制限時間なし</h2>
<p>モニターの時間見出し・時間数字を非表示。開始前のカウントと全員脱落後のリトライは維持しています。</p>
<a href="9-2-close.png"><img loading="lazy" src="9-2-close.png"></a></section>
<section><h2>4人のコイン集め：調整案（未適用）</h2>
<p>赤・虹を含む共有ポイントです。コインの目標を上げるなら、12-2は1100点／60秒、12-3は240点／50秒からを提案します。12-2を1000点のままにして時間だけ調整するなら50秒が候補です。現行の目標・制限時間は変更していません。</p></section>
"""
    (output / "index.html").write_text(html, encoding="utf-8")
    if "????" in html:
        raise ValueError("Invalid review labels")
    print("Focused camera review generated with UTF-8 labels.")


if __name__ == "__main__":
    main()

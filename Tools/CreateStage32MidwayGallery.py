from pathlib import Path
import html
import json

out=Path(__file__).resolve().parents[1]/'Artifacts/TitleRenewal20261205/stage32-midway-final'
report=json.loads((out/'review.json').read_text(encoding='utf-8'))
labels={
 'stage32-before':'3-2：変更前',
 'stage32-midway-context':'3-2：最初の風船の左上に足場と書き直しゾーンを追加',
 'stage32-midway-detail':'3-2：追加地点の拡大',
 'option-small-reset':'OPTION：小さくしたクリアデータリセットボタン',
}
tiles=''.join(f'<a href="{html.escape(s["image"])}"><img src="{html.escape(s["image"])}" loading="lazy"><p>{labels.get(s["state"],s["state"])}（{s["language"]}）</p></a>' for s in report['shots'])
page=f'''<!doctype html><html lang="ja"><meta charset="utf-8"><title>NICO DRAW 3-2中間地点・OPTION</title>
<style>body{{max-width:1840px;margin:30px auto;padding:20px;background:#f5efdf;color:#304235;font:17px sans-serif}}.grid{{display:grid;grid-template-columns:1fr 1fr;gap:24px}}a{{background:#fffdf5;padding:12px;color:inherit;text-decoration:none;border:1px solid #d4d6c4}}img{{width:100%;display:block}}p{{line-height:1.7}}</style>
<h1>3-2の中間地点・OPTIONボタン縮小</h1><p>銃がある左壁の上に横長の足場と書き直しゾーンを追加。到達したキャラは落下後にこの地点へ復帰できることをUnityで確認しました。既存の銃・風船・リンクは維持しています。</p>
<p>OPTIONのリセットボタンは面積を約半分に縮小。31言語の文字収まりと、確認画面を開いてキャンセルできることを確認。検証{len(report['checks'])}項目、問題{len(report['issues'])}件。画像はすべてUnity実行画面の1920×1080です。</p><div class="grid">{tiles}</div></html>'''
(out/'index.html').write_text(page,encoding='utf-8')
print(out/'index.html')

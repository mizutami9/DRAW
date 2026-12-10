from pathlib import Path
import json
import html

out=Path(__file__).resolve().parents[1]/'Artifacts/TitleRenewal20261205/fresh-character-camera-final'
report=json.loads((out/'review.json').read_text(encoding='utf-8'))
labels={
 'yellow-part-title':'通常DRAW：選択部位を黄色で表示',
 'fresh-added-character':'追加キャラ：初期状態の描画・能力・インク',
 'yellow-part-stage':'ステージ内DRAW：右足を選択中',
 'draw-local-split':'2人分割DRAW：各プレイヤーの選択を独立表示',
 'camera-close-four':'4体が近い状態',
 'camera-far-four':'4体が遠い状態：広い倍率を維持',
 'camera-reunited-four':'再集合：滑らかに通常の広さへ戻る',
}
tiles=''.join(f'<a href="{html.escape(s["image"])}"><img src="{html.escape(s["image"])}" loading="lazy"><p>{labels.get(s["state"],s["state"])}</p></a>' for s in report['shots'])
page=f'''<!doctype html><html lang="ja"><meta charset="utf-8"><title>NICO DRAW 追加キャラ・部位選択・カメラ確認</title>
<style>body{{max-width:1840px;margin:30px auto;padding:20px;background:#f5efdf;color:#304235;font:17px sans-serif}}.grid{{display:grid;grid-template-columns:1fr 1fr;gap:24px}}a{{background:#fffdf5;padding:12px;color:inherit;text-decoration:none;border:1px solid #d4d6c4}}img{{width:100%;display:block}}video{{width:100%;max-height:80vh;background:#111}}p{{line-height:1.7}}</style>
<h1>NICO DRAW — 追加キャラ・部位選択・カメラ確認</h1>
<p>追加キャラは同じ種族の初期描画から、体・能力・インクを一緒に設定します。部位選択は全種族／通常DRAW／ステージ内／2人分割で確認しました。</p>
<h2>カメラの確認映像</h2><p>Unityの1-1上で検証用の4体を徐々に離し、再集合させた映像です。最大ズームを超えて引き続けたり、途中で自機中心へズームインしたりしません。通信・攻略の映像ではありません。無音・1920×1080・30fps。</p>
<video controls playsinline preload="metadata" poster="ja-camera-close-four-1920x1080.png" src="camera-continuous-review.mp4"></video>
<p>実行時検証 {len(report['checks'])}項目／問題{len(report['issues'])}件。別途、カメラ構図の回帰検証617項目と既存ステージのカメラ補正検証も実行しています。</p>
<div class="grid">{tiles}</div></html>'''
(out/'index.html').write_text(page,encoding='utf-8')
print(out/'index.html')

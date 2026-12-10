from pathlib import Path
import json

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'Artifacts/TitleRenewal20261205/ui-interaction-final'
report=json.loads((OUT/'review.json').read_text(encoding='utf-8'))
shots=[('ja-stage-stable-page-1920x1080.png','ページ切替直後の色を検証'),
       ('ja-reset-confirmation-1920x1080.png','親画面を残したリセット確認'),
       ('ja-multi-entry-hover-fixed-1920x1080.png','マルチ：ホバーで位置が変わらないことを検証'),
       ('ja-draw-selection-EraserToolButton-1920x1080.png','消しゴム：黄色・チェックなし'),
       ('ja-draw-selection-PenToolButton-1920x1080.png','ペン：黄色・チェックなし'),
       ('ja-draw-selection-BrushPreset10-1920x1080.png','太さ10：黄色・チェックなし'),
       ('ja-draw-local-split-1920x1080.png','2人分割：ペン／消しゴムを別々に選択')]
tiles=''.join(f'<a href="{path}"><img src="{path}" loading="lazy"><p>{label}</p></a>' for path,label in shots)
html=f'''<!doctype html><html lang="ja"><meta charset="utf-8"><title>NICO DRAW 操作修正</title>
<style>body{{max-width:1860px;margin:30px auto;padding:20px;background:#f4efdf;color:#304235;font:17px sans-serif}}.grid{{display:grid;grid-template-columns:1fr 1fr;gap:24px}}a{{background:#fffdf5;padding:12px;color:inherit;text-decoration:none;border:1px solid #d4d6c4}}img{{display:block;width:100%}}p{{line-height:1.8}}.note{{padding:20px;background:#e4eed9}}</style>
<h1>NICO DRAW — UI操作の不具合修正</h1><p class="note">{len(report['checks'])}項目の操作検証、issues {len(report['issues'])}件。実際のRaycast・PointerClick・Drag・キー入力を含む確認です。画像をクリックすると原寸表示できます。マルチはオフラインでの表示・操作確認です。</p><div class="grid">{tiles}</div></html>'''
(OUT/'index.html').write_text(html,encoding='utf-8')
print(OUT/'index.html')

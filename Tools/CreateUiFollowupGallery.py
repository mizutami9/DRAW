from pathlib import Path
import json
import html

root=Path(__file__).resolve().parents[1]
out=root/'Artifacts/TitleRenewal20261205/ui-followup-final'
report=json.loads((out/'review.json').read_text(encoding='utf-8'))
labels={
 'title-no-tagline':'タイトル：キャッチコピーを削除',
 'stage-compact-roster':'ステージ選択：参加案内とページ送り',
 'lobby-restored-0':'ロビー復帰：ホスト側の戻る処理',
 'lobby-restored-1':'ロビー復帰：参加側の待機解除処理',
 'added-character-animated':'追加キャラ：歩行と手足の動作確認',
 'clear-shared-buttons':'クリア画面：共通ボタン',
 'option-paper-knobs':'OPTION：新しい音量つまみ',
}
tiles=[]
for shot in report['shots']:
 state=shot['state']
 if state not in labels:continue
 name=shot['image']
 tiles.append(f'<a href="{html.escape(name)}"><img src="{html.escape(name)}" loading="lazy"><p>{labels[state]} — {shot["width"]}×{shot["height"]}</p></a>')
page=f'''<!doctype html><html lang="ja"><meta charset="utf-8"><title>NICO DRAW UI修正確認</title>
<style>body{{max-width:1840px;margin:30px auto;padding:20px;background:#f5efdf;color:#304235;font:17px sans-serif}}.grid{{display:grid;grid-template-columns:1fr 1fr;gap:24px}}a{{background:#fffdf5;padding:12px;color:inherit;text-decoration:none;border:1px solid #d4d6c4}}img{{width:100%;display:block}}p{{line-height:1.7}}</style>
<h1>NICO DRAW — UI・キャラクター・ロビー復帰の修正</h1><p>Unity実行画面。{len(report['checks'])}項目確認／問題{len(report['issues'])}件。ロビーはホスト・参加側の画面遷移をローカル検証したもので、Steam/EOS実回線の接続試験は含みません。</p><div class="grid">{''.join(tiles)}</div></html>'''
(out/'index.html').write_text(page,encoding='utf-8')
print(out/'index.html')

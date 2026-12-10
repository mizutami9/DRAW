from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'Artifacts/TitleRenewal20261205/menu-ambient-release'
NAMES=['紙飛行機の編隊','蝶の群れ','風船の上昇','気球の上昇','羽が舞い落ちる']

def card(path,label):
    return f'<a href="{path}"><img src="{path}" loading="lazy"><p>{label}</p></a>'

rows=''.join(f'<h2>{name}</h2><div class="grid">'+card(f'ja-stage-event-{i}-1920x1080.png','ステージ選択')+card(f'ja-multi-event-{i}-1920x1080.png','マルチ')+'</div>' for i,name in enumerate(NAMES))
html='''<!doctype html><html lang="ja"><meta charset="utf-8"><title>NICO DRAW メニュー演出の反映</title>
<style>body{max-width:1860px;margin:30px auto;padding:20px;background:#f4efdf;color:#304235;font:17px sans-serif}.grid{display:grid;grid-template-columns:1fr 1fr;gap:24px}img{width:100%;display:block}a{display:block;background:#fffdf5;color:inherit;text-decoration:none;padding:12px;border:1px solid #d4d6c4}h2{margin-top:35px}.note{background:#e4eed9;padding:20px;line-height:1.8}</style>
<h1>NICO DRAW — 通常起動への反映・5種類のランダム演出</h1><p class="note">新UIを通常のゲーム起動・ビルドでも有効にしました。画像はUnityでの実表示です。マルチはオフラインでの表示確認。右上のクリア表示は数字とゲージだけに変更し、ROOMの背景装飾を操作領域から外しました。</p><div class="grid">'''+card('ja-stage-progress-1920x1080.png','クリア表示の修正')+card('ja-multi-room-1920x1080.png','ROOM：背景の重なり解消')+'</div>'+rows+'<h2>その他のマルチ画面</h2><div class="grid">'+''.join(card(f'ja-multi-{state}-1920x1080.png',label) for state,label in [('entry','マルチ入口'),('create','作成'),('join','参加'),('lobby-offline','ロビー')])+'</div><p>47項目の確認でissues 0。48個の再利用プールで動作し、メニューを閉じると停止します。Windows確認版はビルド成功・ヘッドレス起動を確認済みです。</p></html>'
(OUT/'index.html').write_text(html,encoding='utf-8')
print(OUT/'index.html')

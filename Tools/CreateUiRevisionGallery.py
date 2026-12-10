"""Review board made from actual Unity screenshots. No game assets are edited."""
from pathlib import Path
import asyncio
import json
import shutil
from playwright.async_api import async_playwright

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'Artifacts/TitleRenewal20261205/sketchbook-revision-final-check'
LANG=ROOT/'Artifacts/TitleRenewal20261205/sketchbook-revision-review'
OTHER=ROOT/'Artifacts/TitleRenewal20261205/sketchbook-other-languages'

def card(path,label):
    return f'<a href="{path}"><img src="{path}" loading="lazy"><span>{label}</span></a>'

async def main():
    for file in LANG.glob('*-draw-language-1920x1080.png'):
        if not (OUT/file.name).exists():shutil.copy2(file,OUT/file.name)
    shutil.copy2(LANG/'review.json',OUT/'all-languages-review.json')
    for file in OTHER.glob('*-language-1920x1080.png'):shutil.copy2(file,OUT/file.name)
    shutil.copy2(OTHER/'review.json',OUT/'other-languages-review.json')
    report=json.loads((OUT/'review.json').read_text(encoding='utf-8'))
    langs=sorted(p.name.split('-draw-language-')[0] for p in OUT.glob('*-draw-language-1920x1080.png'))
    picks=[('ja-stage-page-1-1920x1080.png','ステージ選択：各ステージの色を維持'),
           ('ja-draw-Human-1920x1080.png','DRAW：道具を一つのトレイに整理'),
           ('ja-in-stage-draw-1920x1080.png','ステージ内：従来のライブ描画と紙・色合いの統一'),
           ('ja-draw-local-split-1920x1080.png','ローカル2人：専用の分割レイアウト'),
           ('ja-multi-entry-1920x1080.png','マルチ入口：背景のプレイエリアを維持'),
           ('ja-options-1920x1080.png','OPTION：ノートと役割別の配色')]
    others=[('ja-stage-page-2-1920x1080.png','WORLD 6〜10'),('ja-stage-page-3-1920x1080.png','WORLD 11〜15'),
            ('ja-multi-room-1920x1080.png','ルーム'),('ja-multi-create-1920x1080.png','ルーム作成'),
            ('ja-multi-join-1920x1080.png','ルーム参加'),('ja-multi-lobby-offline-1920x1080.png','ロビー：オフラインの表示確認'),
            ('ja-draw-Cat-1920x1080.png','猫'),('ja-draw-Bird-1920x1080.png','鳥'),
            ('ja-draw-Turtle-1920x1080.png','カメ'),('ja-draw-Slime-1920x1080.png','スライム')]
    sizes=''.join(card(p.name,p.name.replace('ja-','').replace('.png','')) for p in OUT.glob('ja-*-resolution-*.png'))
    splits=''.join(card(p.name,p.name.replace('ja-draw-local-split-','').replace('.png','')) for p in OUT.glob('ja-draw-local-split-*.png'))
    options=''.join(f'<option {"selected" if l=="ja" else ""}>{l}</option>' for l in langs)
    html=f'''<!doctype html><html lang="ja"><meta charset="utf-8"><title>NICO DRAW UI 修正版</title>
<style>body{{margin:30px auto;max-width:1880px;padding:20px;background:#f4efdf;color:#304339;font:17px sans-serif}}h1{{font-size:30px}}h2{{margin-top:40px}}p{{line-height:1.8}}.grid{{display:grid;grid-template-columns:1fr 1fr;gap:24px}}a{{display:block;background:#fffdf5;padding:10px;border:1px solid #d9d6c8;border-radius:8px;color:inherit;text-decoration:none}}img{{display:block;width:100%}}span{{display:block;margin:12px 5px}}.note{{background:#e5efdc;padding:18px}}select{{padding:10px;font:inherit}}.single{{margin-top:20px}}</style>
<h1>NICO DRAW — UI 修正版</h1>
<p class="note">Unityで実際に表示した画面です。画像をクリックすると原寸で確認できます。Editor上の試験実装で、配布版への反映はまだ行っていません。マルチ関連はオフラインの表示確認です。</p>
<div class="grid">{''.join(card(p,l) for p,l in picks)}</div>
<h2>前回との比較</h2><div class="grid">
{card('../sketchbook-pilot/ja-draw-human-1920x1080.png','前回のDRAW')}{card('ja-draw-Human-1920x1080.png','修正後のDRAW')}
{card('../sketchbook-pilot/ja-draw-local-split-1920x1080.png','前回の2人分割')}{card('ja-draw-local-split-1920x1080.png','修正後の2人分割')}
</div><h2>ルームと他の状態</h2><div class="grid">{''.join(card(p,l) for p,l in others)}</div>
<h2>描画・OPTION：全{len(langs)}言語</h2><p>既存の翻訳を使用。文字の欠けとOPTION見出しの重複を自動確認しています。</p><select id="lang">{options}</select><div class="grid"><a class="single" id="lang-link"><img id="lang-image"><span>DRAW</span></a><a class="single" id="option-lang-link"><img id="option-lang-image"><span>OPTION</span></a></div>
<h2>描画画面・解像度別</h2><div class="grid">{sizes}</div>
<h2>2人分割・解像度別</h2><div class="grid">{splits}</div>
<h2>検証</h2><p>最終確認：{len(report['checks'])}項目、エラー{len(report['issues'])}件。2人目のゲームパッド描画を実際の入力経路で確認。Steam/EOSでの実接続、実機コントローラー操作とGPU負荷計測は未実施です。</p>
<script>function lang(){{let code=document.getElementById('lang').value;let p=code+'-draw-language-1920x1080.png';document.getElementById('lang-image').src=p;document.getElementById('lang-link').href=p;let o=code+'-options-language-1920x1080.png';document.getElementById('option-lang-image').src=o;document.getElementById('option-lang-link').href=o;}}document.getElementById('lang').onchange=lang;lang();</script></html>'''
    (OUT/'index.html').write_text(html,encoding='utf-8')
    async with async_playwright() as p:
        browser=await p.chromium.launch(headless=True)
        page=await browser.new_page(viewport={'width':1920,'height':1840},device_scale_factor=1)
        await page.goto((OUT/'index.html').as_uri())
        tiles=''.join(f'<div><img src="{(OUT/path).as_uri()}"><p>{label}</p></div>' for path,label in picks)
        await page.set_content(f'<html><meta charset="utf-8"><style>body{{margin:0;padding:24px;background:#eee8d7;color:#304339;font:21px sans-serif}}main{{display:grid;grid-template-columns:1fr 1fr;gap:24px}}img{{display:block;width:100%}}p{{margin:14px}}div{{background:#fffdf5}}</style><main>{tiles}</main></html>')
        await page.wait_for_function('Array.from(document.images).every(i=>i.complete&&i.naturalWidth>0)')
        await page.screenshot(path=str(OUT/'overview.png'),full_page=True)
        await browser.close()
    print(OUT/'index.html')

if __name__=='__main__':asyncio.run(main())

"""Build a review page from native Unity screenshots, without modifying game art."""
from pathlib import Path
import asyncio
import json
import shutil
from playwright.async_api import async_playwright

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'Artifacts/TitleRenewal20261205/colorful-ui-final'
OTHER=ROOT/'Artifacts/TitleRenewal20261205/colorful-ui-languages'
STAGE=ROOT/'Artifacts/TitleRenewal20261205/colorful-stage-final'
BEFORE='../sketchbook-revision-final-check/'

def card(path,label):
    return f'<a href="{path}"><img src="{path}" loading="lazy"><span>{label}</span></a>'

async def main():
    report=json.loads((OUT/'review.json').read_text(encoding='utf-8'))
    for file in OTHER.glob('*-language-*.png'):shutil.copy2(file,OUT/file.name)
    shutil.copy2(OTHER/'review.json',OUT/'other-languages-review.json')
    for file in STAGE.glob('*.png'):shutil.copy2(file,OUT/file.name)
    shutil.copy2(STAGE/'review.json',OUT/'stage-final-review.json')
    languages=sorted(p.name.split('-draw-language-')[0] for p in OUT.glob('*-draw-language-1920x1080.png'))
    picks=[('ja-stage-page-2-1920x1080.png','ステージ選択：WORLD別の色とクレヨンの背景'),
           ('ja-draw-Human-1920x1080.png','DRAW：背景装飾・プリセットの位置'),
           ('ja-multi-room-1920x1080.png','マルチ：左メニュー＋右のプレイエリア'),
           ('ja-options-1920x1080.png','OPTION：背景の色・枠内配置・ロゴの余白'),
           ('ja-live-preview-after-1920x1080.png','ステージ内DRAW：確定前のライブプレビュー'),
           ('ja-draw-local-split-1920x1080.png','ローカル2人の描画')]
    extras=[('ja-stage-page-1-1920x1080.png','WORLD 1〜5'),('ja-stage-page-3-1920x1080.png','WORLD 11〜15'),
            ('ja-multi-entry-1920x1080.png','マルチ入口'),('ja-multi-create-1920x1080.png','ルーム作成'),
            ('ja-multi-join-1920x1080.png','ルーム参加'),('ja-multi-lobby-offline-1920x1080.png','ロビー（オフライン表示）')]
    before_after=''.join(card(BEFORE+old,'変更前')+card(new,label) for old,new,label in [
        ('ja-stage-page-2-1920x1080.png',picks[0][0],'ステージ選択・変更後'),
        ('ja-draw-Human-1920x1080.png',picks[1][0],'DRAW・変更後'),
        ('ja-multi-room-1920x1080.png',picks[2][0],'マルチ・変更後'),
        ('ja-options-1920x1080.png',picks[3][0],'OPTION・変更後')])
    choices=''.join(f'<option {"selected" if code=="ja" else ""}>{code}</option>' for code in languages)
    resolutions=''.join(card(p.name,p.stem.replace('ja-','')) for p in sorted(OUT.glob('ja-draw-resolution-*.png')))
    split=''.join(card(p.name,p.stem.replace('ja-','')) for p in sorted(OUT.glob('ja-draw-local-split-*.png')))
    html=f'''<!doctype html><html lang="ja"><meta charset="utf-8"><title>NICO DRAW カラーUI確認</title>
<style>body{{max-width:1860px;margin:30px auto;padding:20px;color:#304235;background:#f4efdf;font:17px sans-serif}}h1{{font-size:30px}}h2{{margin-top:38px}}p{{line-height:1.8}}.grid{{display:grid;grid-template-columns:1fr 1fr;gap:24px}}a{{display:block;background:#fffdf5;border:1px solid #d4d6c4;border-radius:8px;padding:10px;color:inherit;text-decoration:none}}img{{width:100%;display:block}}span{{display:block;margin:12px 5px}}.note{{padding:18px;background:#e4eed9}}select{{padding:10px;font:inherit}}</style>
<h1>NICO DRAW — 色と背景・左メニューの修正版</h1><p class="note">すべてUnity上の実画面です。クリックで原寸表示できます。Editorでの試験実装で、配布版へは未反映です。マルチ関連はオフラインでの表示確認です。</p>
<div class="grid">{''.join(card(path,label) for path,label in picks)}</div>
<h2>ライブプレビューの更新</h2><p>実際のゲームパッド入力で線を追加し、完成を押す前にゲーム内キャラクターへ反映されることを検証しています。</p><div class="grid">{card('ja-live-preview-before-1920x1080.png','描く前')}{card('ja-live-preview-after-1920x1080.png','描いた後・未確定')}</div>
<h2>その他の画面</h2><div class="grid">{''.join(card(path,label) for path,label in extras)}</div>
<h2>変更前との比較</h2><div class="grid">{before_after}</div>
<h2>全{len(languages)}言語の表示</h2><select id="language">{choices}</select><div class="grid" id="languages"></div>
<h2>描画画面：解像度別</h2><div class="grid">{resolutions}</div><h2>2人分割：解像度別</h2><div class="grid">{split}</div>
<h2>検証記録</h2><p>実装確認 {len(report['checks'])}項目、issues {len(report['issues'])}件。C#コンパイル、文字収まり、プリセットとツール枠の分離、OPTIONの枠内配置、実際のライブプレビュー更新を確認。Steam/EOS実接続、実機コントローラー操作、GPU負荷計測は今回未実施です。</p>
<script>function update(){{let code=document.getElementById('language').value;let states=[['stage-language','ステージ選択'],['draw-language','DRAW'],['options-language','OPTION'],['multi-create-language','ルーム作成'],['multi-join-language','ルーム参加']];document.getElementById('languages').innerHTML=states.map(([state,label])=>{{let path=code+'-'+state+'-1920x1080.png';return '<a href="'+path+'"><img src="'+path+'"><span>'+label+'</span></a>';}}).join('');}}document.getElementById('language').onchange=update;update();</script></html>'''
    (OUT/'index.html').write_text(html,encoding='utf-8')
    async with async_playwright() as p:
        browser=await p.chromium.launch(headless=True)
        page=await browser.new_page(viewport={'width':1920,'height':1840},device_scale_factor=1)
        await page.goto((OUT/'index.html').as_uri())
        tiles=''.join(f'<div><img src="{(OUT/path).as_uri()}"><p>{label}</p></div>' for path,label in picks)
        await page.set_content(f'<html><meta charset="utf-8"><style>body{{margin:0;padding:24px;background:#eee8d7;color:#304235;font:21px sans-serif}}main{{display:grid;grid-template-columns:1fr 1fr;gap:24px}}img{{display:block;width:100%}}p{{margin:14px}}div{{background:#fffdf5}}</style><main>{tiles}</main></html>')
        await page.wait_for_function('Array.from(document.images).every(i=>i.complete&&i.naturalWidth>0)')
        await page.screenshot(path=str(OUT/'overview.png'),full_page=True)
        await browser.close()
    print(OUT/'index.html')

if __name__=='__main__':asyncio.run(main())

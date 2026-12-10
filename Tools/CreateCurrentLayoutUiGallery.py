"""Publish Unity-captured appearance proposals without changing game UI layout."""
from pathlib import Path
import asyncio
from playwright.async_api import async_playwright

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'Artifacts/TitleRenewal20261205/current-layout-v2'
SCREENS=[('01-stage-select','ステージ選択'),('02-options','OPTION'),('03-online','マルチ入口'),('04-room','ルーム'),('05-create-room','ルーム作成'),('06-join-room','ルーム参加'),('07-lobby','ロビー'),('08-draw','キャラクター描画'),('09-confirm','確認画面')]

async def main():
    cards=[]
    for key,label in SCREENS:
        before=f'ja-{key}-before-1920x1080.png';after=f'ja-{key}-proposal-1920x1080.png'
        assert (OUT/before).exists() and (OUT/after).exists(),key
        cards.append(f'<section><h2>{label}</h2><div class="pair"><a href="{before}"><img src="{before}"><p>現在の画面</p></a><a href="{after}"><img src="{after}"><p>外観変更案</p></a></div></section>')
    html='''<!DOCTYPE html><html lang="ja"><meta charset="UTF-8"><title>NICO DRAW UI案・構成維持版</title><style>
    body{margin:40px auto;padding:0 30px;max-width:1800px;background:#f6f1e4;color:#344239;font:18px sans-serif}h1{font-size:32px}p{line-height:1.8}section{margin:42px 0}h2{font-size:23px}.pair{display:grid;grid-template-columns:1fr 1fr;gap:24px}img{width:100%;display:block}a{display:block;text-decoration:none;color:inherit;background:#fffdf5;padding:10px;border:1px solid #d0d3c1;border-radius:9px}a p{margin:10px 4px}.note{padding:20px;background:#e3ebd4}
    </style><h1>NICO DRAW UI案 ─ 現在の構成を維持</h1><p class="note">実際のUnity画面で、配置・サイズ・操作項目を保ったまま素材と配色を変えた案です。追加のキャッチコピーはありません。正式適用はまだ行っていません。</p><p>ステージ選択は5ワールド横並び、OPTIONは設定項目の縦並び、マルチは既存の下部パネル、描画は現在の各パネル配置を維持しています。クリックすると1920×1080で確認できます。ロビーは実接続を行わないオフライン表示です。</p>'''+''.join(cards)+'''<section><h2>タイトル：全言語で英語メニュー</h2><a href="ja-title-english-1920x1080.png"><img src="ja-title-english-1920x1080.png"></a></section></html>'''
    (OUT/'index.html').write_text(html,encoding='utf-8')
    selected=[SCREENS[0],SCREENS[1],SCREENS[2],SCREENS[7]]
    thumbs=''.join(f'<div><img src="{(OUT/("ja-"+key+"-proposal-1920x1080.png")).as_uri()}"><p>{label}</p></div>' for key,label in selected)
    async with async_playwright() as p:
        browser=await p.chromium.launch(headless=True)
        page=await browser.new_page(viewport={'width':1920,'height':1220},device_scale_factor=1)
        await page.goto((OUT/'index.html').as_uri())
        await page.set_content(f'<html><meta charset="UTF-8"><style>body{{margin:0;padding:28px;background:#ede8d8;color:#37463b;font:22px sans-serif}}main{{display:grid;grid-template-columns:1fr 1fr;gap:24px}}img{{width:100%;display:block}}p{{margin:12px}}div{{background:#fffdf3;border-radius:8px;overflow:hidden}}</style><main>{thumbs}</main></html>')
        await page.wait_for_function('Array.from(document.images).every(i=>i.complete&&i.naturalWidth>0)')
        await page.screenshot(path=str(OUT/'preview.png'))
        await browser.close()
    print(OUT/'index.html')

if __name__=='__main__':asyncio.run(main())

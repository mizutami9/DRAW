"""Compose a review gallery from actual Unity screenshots; no game art is edited."""
from pathlib import Path
import json,asyncio
from playwright.async_api import async_playwright
ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'Artifacts/TitleRenewal20261205/sketchbook-pilot'
OLD='../current-layout-v2/'
def image(path,label):return f'<a href="{path}"><img src="{path}" loading="lazy"><span>{label}</span></a>'
async def main():
    report=json.loads((OUT/'review.json').read_text(encoding='utf-8'))
    stages=[('ja-stage-page-1-1920x1080.png','WORLD 1–5'),('ja-stage-page-2-1920x1080.png','WORLD 6–10'),('ja-stage-page-3-1920x1080.png','WORLD 11–15')]
    stagebefore=OLD+'ja-01-stage-select-before-1920x1080.png';stageprior=OLD+'ja-01-stage-select-proposal-1920x1080.png'
    drawbefore=OLD+'ja-08-draw-before-1920x1080.png';drawprior=OLD+'ja-08-draw-proposal-1920x1080.png'
    comparisons=f'<h2>ステージ選択</h2><div class="three">{image(stagebefore,"変更前")}{image(stageprior,"前回の外観変更案")}{image(stages[0][0],"今回のUnity試験実装")}</div><h2>描画</h2><div class="three">{image(drawbefore,"変更前")}{image(drawprior,"前回の外観変更案")}{image("ja-draw-human-1920x1080.png","今回のUnity試験実装")}</div>'
    langs=sorted({s['language'] for s in report['shots'] if s['state']=='draw-language'})
    options=''.join(f'<option value="{l}" {"selected" if l=="ja" else ""}>{l}</option>' for l in langs)
    other=''.join(image(path,label) for path,label in stages+[("ja-stage-lock-requirements-1920x1080.png","2条件のロック表示"),("ja-stage-focus-1920x1080.png","選択中の枠"),("ja-draw-species-Cat-1920x1080.png","猫の部位切り替え"),("ja-draw-species-Bird-1920x1080.png","鳥"),("ja-draw-species-Turtle-1920x1080.png","カメ"),("ja-draw-species-Slime-1920x1080.png","スライム"),("ja-draw-presets-1920x1080.png","既存プリセット"),("ja-draw-controller-stroke-1920x1080.png","コントローラーで実際に描画"),("ja-draw-local-split-1920x1080.png","ローカル2人：既存の分割配置")])
    sizes=['1920x1080','2560x1440','1280x720','1920x1200','2560x1080']
    size_links=''.join(f'<p>{size}：<a class="inline" href="ja-stage-resolution-{size}.png">ステージ選択</a> / <a class="inline" href="ja-draw-resolution-{size}.png">描画</a></p>' for size in sizes)
    html=f'''<!DOCTYPE html><html lang="ja"><meta charset="UTF-8"><title>NICO DRAW UI試験実装</title><style>
    body{{background:#f5f0e3;color:#334239;font:17px sans-serif;max-width:1860px;margin:35px auto;padding:20px}}h1{{font-size:32px}}h2{{margin-top:45px}}p{{line-height:1.9}}.note{{padding:20px;background:#e4edd7;border-radius:8px}}.three{{display:grid;grid-template-columns:repeat(3,1fr);gap:20px}}.two,.grid{{display:grid;grid-template-columns:repeat(2,1fr);gap:24px}}a{{display:block;color:inherit;background:#fffdf5;padding:10px;text-decoration:none;border:1px solid #d2d4c5;border-radius:9px}}a.inline{{display:inline;padding:0;border:0;background:none;text-decoration:underline}}img{{width:100%;display:block}}span{{display:block;margin:13px 5px}}select{{font:inherit;padding:12px;margin-bottom:20px}}
    </style><h1>NICO DRAW ─ 2画面のUI試験実装</h1><p class="note">承認前の試験対象はステージ選択と描画の2画面です。他画面へは正式展開していません。すべてUnityで実際に表示した画像です。クリックで原寸表示できます。</p><p>ステージ選択は実ステージのテーマを小さなイラストで整理。描画は左右のページを結び、キャンバス、プレビュー・能力、インク、完成を一冊にまとめました。既存の操作項目・コールバックを再利用し、追加のキャッチコピーは使用していません。</p><h2>基準のタイトル</h2>{image("ja-reference-title-1920x1080.png","現在のタイトル / 1920×1080")}{comparisons}<h2>全{len(langs)}言語の表示</h2><select id="lang">{options}</select><div class="two"><a id="stage-link"><img id="stage-language"><span>ステージ選択</span></a><a id="draw-link"><img id="draw-language"><span>描画</span></a></div><h2>5解像度</h2>{size_links}<h2>操作・状態・種族</h2><div class="grid">{other}</div><h2>検証結果</h2><p>{len(report['checks'])}チェック / {len(report['shots'])}枚 / issues：{len(report['issues'])}。保存・読込は専用QA保存先で検証し、元の内容を復元。Steam/EOS実接続は今回未実施。ローカル分割とステージ内描き直しは既存配置を維持しています。</p><script>function change(){{let l=document.getElementById('lang').value;for(let s of ['stage','draw']){{let path=l+'-'+s+'-language-1920x1080.png';document.getElementById(s+'-language').src=path;document.getElementById(s+'-link').href=path;}}}}document.getElementById('lang').onchange=change;change();</script></html>'''
    (OUT/'index.html').write_text(html,encoding='utf-8')
    views=[(stageprior,'前回案：ステージ選択'),(stages[0][0],'今回実装：ステージ選択'),(drawprior,'前回案：描画'),('ja-draw-human-1920x1080.png','今回実装：描画')]
    thumbs=''.join(f'<div><img src="{(OUT/path).resolve().as_uri()}"><p>{label}</p></div>' for path,label in views)
    async with async_playwright() as p:
        browser=await p.chromium.launch(headless=True)
        page=await browser.new_page(viewport={'width':1920,'height':1220},device_scale_factor=1)
        await page.goto((OUT/'index.html').as_uri())
        await page.set_content(f'<html><meta charset="UTF-8"><style>body{{margin:0;padding:28px;background:#ede8d8;color:#37463b;font:22px sans-serif}}main{{display:grid;grid-template-columns:1fr 1fr;gap:24px}}img{{width:100%;display:block}}p{{margin:12px}}div{{background:#fffdf3;border-radius:8px;overflow:hidden}}</style><main>{thumbs}</main></html>')
        await page.wait_for_function('Array.from(document.images).every(i=>i.complete&&i.naturalWidth>0)')
        await page.screenshot(path=str(OUT/'comparison.png'))
        await browser.close()
    print(OUT/'index.html')
if __name__=='__main__':asyncio.run(main())

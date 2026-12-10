"""Package actual Unity installation screenshots for offline review."""
import argparse, html, json, shutil
from pathlib import Path
from PIL import Image, ImageDraw

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--source',type=Path,required=True)
    parser.add_argument('--output',type=Path,required=True)
    args=parser.parse_args()
    report=json.loads((args.source/'verification.json').read_text(encoding='utf-8-sig'))
    files=sorted(args.source.glob('language-*.png'))
    assert len(files)==31 and len(report['checks'])>=120
    args.output.mkdir(parents=True,exist_ok=True)
    for file in args.source.glob('*.png'):shutil.copyfile(file,args.output/file.name)
    shutil.copyfile(args.source/'verification.json',args.output/'verification.json')
    sheet=Image.new('RGB',(1680,((len(files)+3)//4)*135),(248,246,235))
    pen=ImageDraw.Draw(sheet)
    for i,file in enumerate(files):
        x=(i%4)*420;y=(i//4)*135
        with Image.open(file)as im:sheet.paste(im.crop((480,260,920,375)).resize((418,109)),(x,y+23))
        pen.text((x+10,y+5),file.stem.removeprefix('language-'),fill=(35,45,40))
    sheet.save(args.output/'language-contact.jpg',quality=95)
    def card(file,title):
        return f'<figure><a href="{file}"><img loading="lazy" src="{file}" alt="{html.escape(title)}"></a><figcaption>{html.escape(title)}</figcaption></figure>'
    mainshots=''.join(card(name,title)for name,title in [
        ('01-stage-start-ja.png','1-1開始地点：最初の橋の上方に貼った映写スクリーン'),
        ('02-xbox-drawer-open.png','Xbox：LB＋VIEWで開いた実際のキャラ操作パネル'),
        ('03-xbox-after-landing.png','Xbox：青の着地後にYで切り替え')])
    languages=''.join(card(file.name,file.stem.removeprefix('language-'))for file in files)
    controllers=''.join(card(file.name,file.stem.removeprefix('controller-language-'))for file in sorted(args.source.glob('controller-language-*.png')))
    page='''<!doctype html><html lang="ja"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>NICO DRAW 1-1 映像配置確認</title>
<style>body{margin:0;background:#f8f6e9;color:#263e3c;font:16px/1.65 system-ui}main{max-width:1600px;margin:32px auto;padding:0 24px}h1{font-size:28px}h2{font-size:22px;margin-top:38px}.grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:20px}figure{margin:0;background:#fffdf5;border:1px solid #c5cbb6;padding:12px;border-radius:8px}img{width:100%;display:block}figcaption{padding-top:8px}.note{background:#e8efd9;padding:16px 20px;border-radius:8px}a{color:#28618b}@media(max-width:900px){.grid{grid-template-columns:1fr}}</style>
<main><h1>1-1 チュートリアル映像：ゲーム内への配置</h1>
<p class="note">文字を焼き込まない無音ループ映像＋ゲーム側の翻訳・操作表示。言語・機器・シングル／協力プレイはローカルで選択します。オンラインの相手の言語や機器を上書きしません。</p>
<p>Xbox：LB＋VIEWでキャラ操作パネル → スティックで移動、Aでキャラ追加 → VIEWで描き直し → Xで掴む／投げる → シングルではYで切り替え。Bでパネルを閉じられます。</p>
<div class="grid">MAINSHOTS</div>
<h2>全31言語：キャラ追加の表示</h2><p>画像を押すと原寸表示します。実際のUnity上の映写スクリーンです。</p><a href="language-contact.jpg"><img src="language-contact.jpg" alt="31言語の操作表示一覧"></a>
<details><summary>各言語のゲーム内スクリーンショット</summary><div class="grid">LANGUAGES</div></details>
<h2>コントローラーのA表記と翻訳の組み合わせ</h2><div class="grid">CONTROLLERS</div>
<p class="note">CHECKS項目の自動確認を実施。ゲームパッドはUnity Input Systemの仮想デバイスで操作しています。物理Xboxコントローラーおよび別PC同士でのオンライン表示比較は未実施です。</p>
<p><a href="verification.json">検証記録</a> ／ <a href="../TUTORIAL_BRIDGE_1-1_SIMPLE/controller/index.html">更新したXbox向け映像2本</a></p></main></html>'''
    page=page.replace('MAINSHOTS',mainshots).replace('LANGUAGES',languages).replace('CONTROLLERS',controllers).replace('CHECKS',str(len(report['checks'])))
    (args.output/'index.html').write_text(page,encoding='utf-8')
    print(json.dumps({'checks':len(report['checks']),'languages':len(files),'review':str(args.output/'index.html')},ensure_ascii=False))

if __name__=='__main__':main()

"""Code-drawn scoreboard concepts; previews only, not a gameplay replacement."""
from pathlib import Path
import argparse
import math
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageColor

ROOT = Path(__file__).resolve().parents[1]
ROWS = {
    '0':'01110/10001/10011/10101/11001/10001/01110', '1':'00100/01100/00100/00100/00100/00100/01110',
    '2':'01110/10001/00001/00010/00100/01000/11111', '3':'11110/00001/00001/01110/00001/00001/11110',
    '4':'00010/00110/01010/10010/11111/00010/00010', '5':'11111/10000/10000/11110/00001/00001/11110',
    '6':'01110/10000/10000/11110/10001/10001/01110', '7':'11111/00001/00010/00100/01000/01000/01000',
    '8':'01110/10001/10001/01110/10001/10001/01110', '9':'01110/10001/10001/01111/00001/00001/01110',
    'A':'01110/10001/10001/11111/10001/10001/10001', 'B':'11110/10001/10001/11110/10001/10001/11110',
    'C':'01111/10000/10000/10000/10000/10000/01111', 'D':'11110/10001/10001/10001/10001/10001/11110',
    'E':'11111/10000/10000/11110/10000/10000/11111', 'F':'11111/10000/10000/11110/10000/10000/10000',
    'G':'01111/10000/10000/10111/10001/10001/01111', 'H':'10001/10001/10001/11111/10001/10001/10001',
    'I':'01110/00100/00100/00100/00100/00100/01110', 'J':'00001/00001/00001/00001/10001/10001/01110',
    'K':'10001/10010/10100/11000/10100/10010/10001', 'L':'10000/10000/10000/10000/10000/10000/11111',
    'M':'10001/11011/10101/10101/10001/10001/10001', 'N':'10001/11001/10101/10011/10001/10001/10001',
    'O':'01110/10001/10001/10001/10001/10001/01110', 'P':'11110/10001/10001/11110/10000/10000/10000',
    'Q':'01110/10001/10001/10001/10101/10010/01101', 'R':'11110/10001/10001/11110/10100/10010/10001',
    'S':'01111/10000/10000/01110/00001/00001/11110', 'T':'11111/00100/00100/00100/00100/00100/00100',
    'U':'10001/10001/10001/10001/10001/10001/01110', 'V':'10001/10001/10001/10001/10001/01010/00100',
    'W':'10001/10001/10001/10101/10101/10101/01010', 'X':'10001/10001/01010/00100/01010/10001/10001',
    'Y':'10001/10001/01010/00100/00100/00100/00100', 'Z':'11111/00001/00010/00100/01000/10000/11111',
    ':':'00000/00100/00100/00000/00100/00100/00000', '.':'00000/00000/00000/00000/00000/00100/00100',
    '/':'00001/00010/00010/00100/01000/01000/10000', '-':'00000/00000/00000/11111/00000/00000/00000',
    '!':'00100/00100/00100/00100/00100/00000/00100', ' ':'000/000/000/000/000/000/000'
}
SCHEMES = [
    ('A', 'ブルーペンシル × シアンLED', '#203748', '#78a9bd', '#091b28', '#6ff2fa', '#ffe39a', '#a9bfbd'),
    ('B', 'ノートの黒板 × グリーンLED', '#e6d7b8', '#557b69', '#101e1b', '#a2f4a4', '#ffce72', '#6b8172'),
    ('C', 'クリーム紙の枠 × アンバーLED', '#eee2bd', '#748cac', '#20252d', '#ffd57d', '#b4eced', '#a29478'),
]


def led(image, text, at, pitch, color):
    layer = Image.new('RGBA', image.size)
    draw = ImageDraw.Draw(layer)
    x, y = at
    for letter in text:
        glyph = ROWS.get(letter, ROWS[' ']).split('/')
        for row, cells in enumerate(glyph):
            for column, on in enumerate(cells):
                if on == '1':
                    px, py = x + column * pitch, y + row * pitch
                    draw.ellipse((px, py, px + pitch * .72, py + pitch * .72), fill=color)
        x += (len(glyph[0]) + 1) * pitch
    glow = layer.filter(ImageFilter.GaussianBlur(pitch * .55))
    image.alpha_composite(glow)
    image.alpha_composite(layer)


def case(image, box, scheme, compact=False):
    _, _, paper, pencil, glass, bright, accent, graphite = scheme
    draw = ImageDraw.Draw(image)
    x0, y0, x1, y1 = box
    draw.rounded_rectangle((x0 + 8, y0 + 10, x1 + 8, y1 + 10), radius=8, fill='#c1bda944')
    draw.rounded_rectangle(box, radius=7, fill=paper, outline=graphite, width=3)
    draw.rectangle((x0 + 7, y0 + 7, x1 - 7, y1 - 7), outline=pencil, width=5)
    # Pencil hatching stays inside a straight, aligned bezel.
    for x in range(x0 + 18, x1 - 18, 15):
        draw.line((x, y0 + 8, x + 8, y0 + 20), fill=pencil, width=1)
        draw.line((x, y1 - 20, x + 8, y1 - 8), fill=pencil, width=1)
    inner = (x0 + 28, y0 + 28, x1 - 28, y1 - 28)
    draw.rectangle(inner, fill=glass, outline=graphite, width=2)
    glass_rgb = ImageColor.getrgb(glass)
    dormant = tuple(int(c * .9 + v * .1) for c, v in zip(glass_rgb, (80, 130, 125)))
    for y in range(y0 + 36, y1 - 30, 8):
        for x in range(x0 + 36, x1 - 30, 8):
            draw.ellipse((x, y, x + 1, y + 1), fill=dormant)
    if scheme[0] == 'A':
        for x, y in [(x0+16,y0+16),(x1-16,y0+16),(x0+16,y1-16),(x1-16,y1-16)]:
            draw.ellipse((x-4,y-4,x+4,y+4), outline=graphite, width=2)
            draw.line((x-2,y+2,x+2,y-2), fill=graphite, width=1)
    elif scheme[0] == 'B':
        for x, y in [(x0+9,y0+8),(x1-68,y0+8),(x0+9,y1-27),(x1-68,y1-27)]:
            draw.polygon([(x,y+8),(x+55,y),(x+60,y+16),(x+5,y+24)],fill='#dfd9b4',outline='#aca984')
            for k in range(5,50,9):draw.line((x+k,y+8,x+k+6,y+16),fill='#cbc59e',width=1)
    else:
        for y in range(y0+46,y1-25,43):
            draw.ellipse((x0+9,y-4,x0+17,y+4),fill='#576f86')
            draw.arc((x0-7,y-9,x0+16,y+9),70,280,fill='#7f8f9f',width=2)
        draw.polygon([(x1-34,y0),(x1,y0+34),(x1-34,y0+34)],fill='#d5c99f',outline='#9ba6a1')
        draw.line((x1-34,y0,x1-34,y0+34,x1,y0+34),fill=pencil,width=2)
    # A tiny pencil lightning mark / star is the doodle accent, not a warped UI.
    draw.line((x1-66,y0-5,x1-55,y0-20,x1-60,y0-20,x1-49,y0-34), fill=pencil, width=3)
    return inner


def prototype(output, scheme):
    code, title, _, _, _, bright, accent, _ = scheme
    image = Image.new('RGBA', (1600, 1040), '#f6f0dc')
    draw = ImageDraw.Draw(image)
    for y in range(24, 1040, 32): draw.line((0,y,1600,y), fill='#cadbd588')
    jp = ImageFont.truetype(str(ROOT/'Assets/Art/Fonts/Yomogi-Regular.ttf'), 31)
    small = ImageFont.truetype(str(ROOT/'Assets/Art/Fonts/Yomogi-Regular.ttf'), 26)
    draw.text((60,24), f'{code}  {title}', font=jp, fill='#304557')
    draw.text((62,78), '電子掲示板の読みやすさ ＋ 色鉛筆の枠・小さな落書き', font=small, fill='#5d6b68')
    case(image, (60,142,1540,380), scheme)
    led(image, 'ROUND 2/3', (112,187), 4, bright)
    led(image, 'TIME', (500,187), 4, bright)
    led(image, '00:35.4', (500,250), 8, accent)
    led(image, 'COIN', (1085,187), 4, bright)
    led(image, '541/1000', (1085,250), 7, accent)
    led(image, 'READY!', (112,259), 6, bright)
    case(image, (60,440,1540,620), scheme)
    led(image, 'CRAYON KING', (112,479), 5, bright)
    led(image, 'HP 60/100', (1080,479), 5, accent)
    draw = ImageDraw.Draw(image)
    draw.rectangle((114,554,1484,578), fill='#071611', outline='#527763', width=2)
    for x in range(120, 120+810, 15): draw.rectangle((x,559,x+10,573), fill=bright)
    case(image, (60,680,760,980), scheme, True)
    led(image, 'TIME', (120,724), 5, bright)
    led(image, '00:35.4', (120,796), 11, accent)
    led(image, 'ROUND 2/3', (120,908), 4, bright)
    case(image, (820,680,1540,980), scheme, True)
    led(image, 'COIN', (880,724), 5, bright)
    led(image, '541/1000', (880,796), 11, accent)
    led(image, 'TEAM 4/4', (880,908), 4, bright)
    image.convert('RGB').save(output / f'monitor-{code}.png')
    return image


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=Path(r'D:\04_tiktok_game\NICODROW\MONITOR_DESIGNS'))
    args = parser.parse_args(); args.output.mkdir(parents=True, exist_ok=True)
    sheet = Image.new('RGB', (1600, 3 * 1040), '#f6f0dc')
    comparison = Image.new('RGB', (1600, 3 * 410), '#f6f0dc')
    for index, scheme in enumerate(SCHEMES):
        image = prototype(args.output, scheme)
        sheet.paste(image.convert('RGB'), (0,index*1040))
        comparison.paste(image.convert('RGB').crop((0,0,1600,410)), (0,index*410))
    sheet.save(args.output/'all-designs.jpg', quality=94)
    comparison.save(args.output/'comparison.jpg', quality=95)
    html = "<!doctype html><meta charset='utf-8'><title>モニター試作</title><style>body{background:#f5f0dc;color:#304557;font:18px system-ui;max-width:1300px;margin:30px auto}img{width:100%}section{margin:32px 0}</style><h1>電子掲示板風モニター：試作3案</h1><p>デザイン比較用の画像です。ゲームへの一括置き換えはまだ行っていません。同じ内容で色・枠・発光の見え方を比較できます。数字と英字は自作5×7ドット。多言語の見出しは既存のローカライズを使う想定です。</p>"
    for scheme in SCHEMES:
        html += f"<section><h2>{scheme[0]}　{scheme[1]}</h2><a href='monitor-{scheme[0]}.png'><img src='monitor-{scheme[0]}.png'></a></section>"
    (args.output/'index.html').write_text(html,encoding='utf-8')
    print('Created A/B/C monitor design prototypes:',args.output)


if __name__ == '__main__': main()

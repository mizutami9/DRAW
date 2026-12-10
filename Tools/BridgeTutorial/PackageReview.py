"""Decode and validate the two real-game recordings; publish an offline review folder."""
import argparse,hashlib,json,math,re,shutil,subprocess
from pathlib import Path
import numpy as np
from PIL import Image

ROOT=Path(__file__).resolve().parents[2]
FFMPEG=ROOT/'Tools/TrailerVideoVendor/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe'
def run(args):
    result=subprocess.run([str(FFMPEG),*args],capture_output=True,creationflags=0x08000000)
    assert result.returncode==0,result.stderr.decode('utf-8',errors='replace')
    return result
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def still(path,seconds,destination):
    run(['-v','error','-y','-ss',str(seconds),'-i',str(path),'-frames:v','1','-q:v','2',str(destination)])
def main():
    parser=argparse.ArgumentParser();parser.add_argument('--source',type=Path,required=True)
    parser.add_argument('--output',type=Path,required=True);parser.add_argument('--simple',action='store_true')
    parser.add_argument('--controller',action='store_true');args=parser.parse_args()
    args.output.mkdir(parents=True,exist_ok=True)
    results={};stills={}
    for mode in ('single','multi'):
        proof=read(args.source/(mode+'-result.json'));video=args.source/('bridge-'+mode+'.mp4')
        assert all(proof[k]for k in ('pickedUp','thrown','buttonActivated','bothCrossed'))
        assert mode!='single'or proof['switched']
        assert proof['armInk']>proof['initialArmInk']+10
        assert proof['clippedAvatarFrames']==0,(mode,'Actor framing needs review',proof['clippedAvatarFrames'])
        info=subprocess.run([str(FFMPEG),'-hide_banner','-i',str(video)],capture_output=True,creationflags=0x08000000).stderr.decode('utf-8',errors='replace')
        assert '1920x1080'in info and '30 fps'in info and 'Video: h264'in info and 'Audio:'not in info,info
        decoded=run(['-v','error','-i',str(video),'-map','0:v:0','-an','-f','framemd5','-'])
        assert not decoded.stderr.strip(),decoded.stderr
        frames=[line for line in decoded.stdout.decode().splitlines()if line and not line.startswith('#')]
        count=len(frames);assert abs(count/30-proof['duration'])<.07
        unique=len({line.rsplit(',',1)[1].strip()for line in frames});assert unique>count*(.35 if args.simple else .7)
        boundary=run(['-v','error','-i',str(video),'-vf',f'select=eq(n\\,0)+eq(n\\,{count-1}),scale=160:90',
                      '-fps_mode','passthrough','-f','rawvideo','-pix_fmt','rgb24','-']).stdout
        assert len(boundary)==2*160*90*3
        pixels=np.frombuffer(boundary,dtype=np.uint8).reshape(2,90,160,3).astype(np.int16)
        difference=np.abs(pixels[0]-pixels[1]);mae=float(difference.mean());maximum=int(difference.max())
        assert mae<1.0 and maximum<=4,(mode,'Loop boundary mismatch',mae,maximum)
        destination=args.output/f'1-1_BRIDGE_{"SIMPLE_"if args.simple else ""}{mode.upper()}.mp4';shutil.copyfile(video,destination)
        shutil.copyfile(args.source/(mode+'-result.json'),args.output/(mode+'-capture-proof.json'))
        events=proof['events']
        def event(prefix):return next(e['time']for e in events if e['name'].startswith(prefix))
        motion_checks={}
        if args.simple:
            landed=event('concept: blue landed')
            if mode=='single':
                assert event('concept: switch to blue')-landed>=1.5, 'Switch must follow landing with a readable pause'
            motion=read(args.source/(mode+'-motion.json'))['frames']
            assert len(motion)==count
            # Authored travel must never jump backwards or integrate an extra
            # physics step. Check roots captured immediately before rendering.
            carry_motion=[f for f in motion if f['name']=='carrying']
            dx=np.diff([f['p1']['x']for f in carry_motion])
            assert dx.min()>=-1e-5 and dx.max()<.11,(mode,'Carry root discontinuity',dx.min(),dx.max())
            motion_checks['carryMaximumStep']=float(dx.max())
            walk_motion=[f for f in motion if landed+.1<f['time']<event('concept: button')]
            dx=np.diff([f['p2']['x']for f in walk_motion])
            assert dx.min()>=-1e-5 and dx.max()<.05,(mode,'Blue walk discontinuity',dx.min(),dx.max())
            motion_checks.update(blueWalkMaximumStep=float(dx.max()),backwardSteps=0,
                switchAfterLandingSeconds=round(event('concept: switch to blue')-landed,3)if mode=='single'else None)
            shutil.copyfile(args.source/(mode+'-motion.json'),args.output/(mode+'-motion.json'))
        throw_prefix='concept: throw'if args.simple else 'F2 actual physics throw'
        draw_prefix='concept: draw'if args.simple else 'DRAW opened'
        button_prefix='concept: button'if args.simple else 'button physically pressed'
        poster_time=event(throw_prefix)-.35
        still(destination,poster_time,args.output/(mode+'-poster.jpg'))
        chosen=[event(draw_prefix)+2.4,event(throw_prefix)+.9,event(button_prefix)+1]
        stills[mode]=[]
        for index,t in enumerate(chosen):
            path=args.output/f'{mode}-detail-{index+1}.jpg';still(destination,t,path);stills[mode].append(path)
        results[mode]={'file':destination.name,'seconds':round(count/30,3),'frames':count,'uniqueFrames':unique,
            'resolution':'1920x1080','fps':30,'codec':'H.264','audio':'none','decodeErrors':0,
            'loopBoundaryMeanDifference':mae,'loopBoundaryMaximumDifference':maximum,
            'gameplayFrames':proof['gameplayFrames'],'clippedAvatarFrames':proof['clippedAvatarFrames'],
            'armInkBefore':proof['initialArmInk'],'armInkAfter':proof['armInk'],
            'sha256':hashlib.sha256(destination.read_bytes()).hexdigest(),'events':events}
        if args.simple:results[mode]['motionChecks']=motion_checks
    contact=Image.new('RGB',(1600,1350),(248,246,235))
    for column,mode in enumerate(('single','multi')):
        for row,path in enumerate(stills[mode]):
            with Image.open(path)as frame:contact.paste(frame.resize((800,450),Image.Resampling.LANCZOS),(column*800,row*450))
    contact.save(args.output/'comparison.jpg',quality=94,subsampling=0)
    report={'scope':'1-1 first-bridge tutorial video previews. Stage installation is a later step.',
        'capture':'Actual stage assets, production DRAW/Add/Carry/Throw/Switch/Link code with choreographed actors in isolated Unity Editor.',
        'slowMotion':'Throw segments are deliberately slowed and labelled for legible input guidance.',
        'multiplayer':'Two-actor action demonstration; recording does not constitute an online-network test.',
        'videos':results}
    if args.simple:
        report.update(capture='A separate minimal two-bank miniature, with game character/terrain assets. Choreographed instructional animation, not gameplay footage.',
            slowMotion='No slow-motion label or explanatory captions. A short, controlled illustrative throw arc is used.',
            visibleText='TAB / + character-add button / F / Q only; pencil icon and control-selection triangle.',
            multiplayer='Two-actor concept animation; no network test is implied.')
        report['input']='Xbox layout: LB + VIEW opens character drawer; A adds, VIEW redraws, X grabs/throws, Y switches offline shared characters.' if args.controller else 'Keyboard and mouse: TAB / F / Q.'
    (args.output/'verification.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
    labels={e['key']:e['ja']for e in read(ROOT/'Tools/BridgeTutorial/labels.json')['entries']}
    cards=[]
    for mode,title in [('single','シングルプレイ'),('multi','マルチプレイ')]:
        buttons=[];used=set()
        for event in results[mode]['events']:
            if args.simple:
                names={'concept: key TAB':'TAB','concept: second character appears':'キャラ追加',
                    'concept: draw':'描く','concept: grab':'つかむ','concept: throw':'投げる',
                    'concept: button':'ボタン','concept: crossed':'渡る'}
                label=names.get(event['name'])
                if label and label not in used:
                    used.add(label);buttons.append(f'<button data-video="{mode}" data-time="{event["time"]:.3f}">{label}</button>')
                continue
            if not event['name'].startswith('caption: '):continue
            key=event['name'].split(': ',1)[1]
            if key in used or key in ('carry','bridge','finish','right','button_single','button_multi'):continue
            used.add(key)
            buttons.append(f'<button data-video="{mode}" data-time="{event["time"]:.3f}">{labels[key]}</button>')
        cards.append(f'''<section><h2>{title}</h2><p>{results[mode]['seconds']:.1f}秒 ／ 1920×1080・30fps・無音ループ</p>
<video id="{mode}" controls muted loop playsinline preload="metadata" poster="{mode}-poster.jpg"><source src="{results[mode]['file']}" type="video/mp4"></video>
<nav>{''.join(buttons)}</nav><p><a href="{results[mode]['file']}">MP4を開く</a></p></section>''')
    page='''<!doctype html><html lang="ja"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>NICO DRAW 1-1 橋の操作ガイド</title>
<style>*{box-sizing:border-box}body{margin:0;background:repeating-linear-gradient(#f8f6e9 0 31px,#dce6dd 31px 32px);color:#253f49;font:16px/1.6 system-ui}main{max-width:1800px;margin:35px auto;padding:0 26px}h1{font-size:30px;margin-bottom:10px}h2{margin:0;font-size:24px}p{margin:8px 0 18px}.grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:24px}section{background:#fffdf4;border:1px solid #acbca5;border-radius:12px;padding:20px;box-shadow:0 5px 16px #26453915}section:first-child{border-top:7px solid #9fc670}section:last-child{border-top:7px solid #80bddb}video{width:100%;display:block;border-radius:6px;background:#f8f6e9}nav{display:flex;gap:8px;flex-wrap:wrap;margin-top:16px}button{font:inherit;font-size:14px;background:#eaf0dc;color:#25433b;border:1px solid #a6ba98;border-radius:6px;padding:7px 12px;cursor:pointer}a{color:#235e88}.note{background:#fffc;padding:12px 18px;border-radius:8px}img{width:100%;display:block;max-width:1200px;margin-top:30px}@media(max-width:1150px){.grid{grid-template-columns:1fr}}</style>
<main><h1>1-1 最初の橋：操作ガイド映像</h1><p class="note">再生ボタンで開始します。各動画はループします。操作名のボタンで見たい場面へ移動できます。全画面表示でも確認できます。<br>実際のゲームの描画・物理・ギミックを使った説明用収録です。投げた直後は「スロー再生」と表示して操作を見やすくしています。ステージ内への配置はまだ行っていません。</p>
<div class="grid">CARDS</div><p><a href="verification.json">動画仕様・動作確認結果</a></p><details><summary>描画・投擲・橋の比較画像</summary><img src="comparison.jpg" alt="シングルとマルチの主要場面"></details></main>
<script>document.querySelectorAll('button[data-video]').forEach(b=>b.onclick=()=>{const v=document.getElementById(b.dataset.video);v.currentTime=Number(b.dataset.time);v.play()});</script></html>'''
    if args.simple:
        page=page.replace('1-1 最初の橋：操作ガイド映像','1-1 橋の操作ガイド：シンプル版')
        page=page.replace('実際のゲームの描画・物理・ギミックを使った説明用収録です。投げた直後は「スロー再生」と表示して操作を見やすくしています。',
            '簡易ステージで、操作ボタンが一つずつ現れて消える説明用アニメーションです。説明文や実際のメニュー画面は入れていません。')
        input_note='コントローラー版（Xbox配列）：LB＋VIEW＝キャラ操作パネル、A＝キャラ追加、VIEW＝描き直し、X＝掴む・投げる、Y＝切り替え。マルチではVIEWから描き直します。' if args.controller else 'キーボード・マウス版。<a href="controller/index.html">コントローラー版（Xbox配列）を見る</a>'
        page=page.replace('<div class="grid">CARDS</div>',f'<p class="note">{input_note}</p><div class="grid">CARDS</div>')
    (args.output/'index.html').write_text(page.replace('CARDS',''.join(cards)),encoding='utf-8')
    print(json.dumps({m:{k:v for k,v in r.items()if k!='events'}for m,r in results.items()},ensure_ascii=False,indent=2))
    print('Review:',args.output/'index.html')
if __name__=='__main__':main()

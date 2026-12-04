"""Build offline browser for real Unity UI captures (no server required)."""
import argparse,csv,json,hashlib
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--output',required=True,type=Path);out=p.parse_args().output
data=json.loads((out/'ui-review.json').read_text(encoding='utf-8-sig'))
issues=[]
for s in data['shots']:
 assert (out/s['image']).is_file(),s['image']
 for l in s['labels']:
  if l.get('issues'):issues.append(dict(language=s['language'],screen=s['screen'],image=s['image'],**l))
with (out/'issues.csv').open('w',encoding='utf-8-sig',newline='') as f:
 fields=['language','screen','image','path','text','font','issues'];w=csv.DictWriter(f,fields,extrasaction='ignore');w.writeheader();w.writerows(issues)
summary={'screenshots':len(data['shots']),'languages':len(set(s['language'] for s in data['shots'])),'issues':len(issues),'scope':'Actual Unity UI initial/dialog states; fake lobby for rendering checks only. Not a real multiplayer or native linguistic certification.'}
(out/'review-summary.json').write_text(json.dumps(summary,indent=2),encoding='utf-8')
page='''<!doctype html><meta charset="utf-8"><title>NICO DRAW UI review</title><style>body{background:#eee9d6;color:#233b4b;font:16px system-ui;margin:25px}nav{position:sticky;top:0;background:#dce5df;padding:15px}select{font:inherit;padding:8px}img{width:100%;max-width:1600px}figure{margin:20px 0}pre{white-space:pre-wrap}summary{cursor:pointer}</style><h1>NICO DRAW / UI / 31 languages</h1><p>Actual Unity screenshots. Initial states and dialogs. Lobby names are test fixtures; networking is not tested here.</p><p><a href="issues.csv">Layout audit CSV</a> / <a href="review-summary.json">Summary</a></p><nav>Language <select id="lang"></select> Screen <select id="screen"></select></nav><div id="result"></div><script>const data=DATA;const a=document.querySelector('#lang'),b=document.querySelector('#screen');for(const [el,key] of [[a,'language'],[b,'screen']])for(const v of [...new Set(data.shots.map(s=>s[key]))])el.add(new Option(v,v));function draw(){const s=data.shots.find(s=>s.language===a.value&&s.screen===b.value);const r=document.querySelector('#result');r.replaceChildren();if(!s)return;const img=document.createElement('img');img.src=s.image;r.append(img);const d=document.createElement('details'),h=document.createElement('summary'),p=document.createElement('pre');h.textContent='Displayed text / font / audit';p.textContent=s.labels.map(l=>`${l.path}\n${l.text}\n${l.font} ${l.issues}`).join('\n\n');d.append(h,p);r.append(d)}a.onchange=b.onchange=draw;draw()</script>'''
(out/'index.html').write_text(page.replace('DATA',json.dumps(data,ensure_ascii=False).replace('</','<\\/')),encoding='utf-8')
print(summary)

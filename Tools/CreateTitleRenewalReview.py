import argparse
import json
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description="Create an offline title review gallery")
    parser.add_argument("--output", required=True, type=Path, help="Review artifact directory")
    out = parser.parse_args().output
    data = json.loads((out / "review.json").read_text(encoding="utf-8"))
    shots = []
    for shot in data.get("shots", []):
        image = Path(shot["image"])
        image_path = image if image.is_absolute() else out / image
        if not image_path.is_file():
            raise FileNotFoundError(image_path)
        item = dict(shot)
        if image.is_absolute():
            item["image"] = image.resolve().as_uri()
        shots.append(item)
    payload = json.dumps({"shots": shots, "checks": data.get("checks", []), "issues": data.get("issues", [])}, ensure_ascii=False)
    payload = payload.replace("</", "<\\/")
    page = """<!doctype html><html lang="ja"><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>Title Renewal Review</title><style>
body{font:16px system-ui,sans-serif;margin:1.5rem;background:#f7f4ed;color:#252525}select{margin:0 .5rem .8rem 0;padding:.4rem}.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(320px,1fr));gap:1rem}.card{background:white;padding:.7rem;border:1px solid #ccc;border-radius:8px}.card img{width:100%;height:auto;display:block}.meta{font-size:.9rem;color:#444}section{margin:1.5rem 0}li{margin:.3rem 0}.issue{color:#a21b16}
</style><h1>Title Renewal Review</h1><p><a href="review.json">review.json</a></p>
<label>Language <select id="lang"><option value="">All</option></select></label><label>State <select id="state"><option value="">All</option></select></label><label>Resolution <select id="size"><option value="">All</option></select></label>
<p id="count"></p><div class="grid" id="shots"></div><section><h2>Checks</h2><ul id="checks"></ul></section><section><h2>Unresolved issues</h2><ul id="issues" class="issue"></ul></section>
<script>const data=@@DATA@@;const fields={lang:s=>s.language,state:s=>s.state,size:s=>s.width+'x'+s.height};
for(const [id,key] of Object.entries(fields)){const sel=document.getElementById(id);[...new Set(data.shots.map(key))].sort().forEach(v=>{const o=document.createElement('option');o.value=o.textContent=v;sel.append(o)});sel.onchange=render}
function render(){const list=data.shots.filter(s=>Object.entries(fields).every(([id,key])=>!document.getElementById(id).value||document.getElementById(id).value===key(s)));document.getElementById('count').textContent=list.length+' / '+data.shots.length+' screenshots';document.getElementById('shots').innerHTML=list.map(s=>'<article class="card"><img loading="lazy" src="'+s.image+'" alt="'+s.state+'"><div class="meta">'+s.language+' · '+s.state+' · '+s.width+'x'+s.height+'</div></article>').join('')}
for(const [id,key] of [['checks','checks'],['issues','issues']]){const ul=document.getElementById(id);(data[key]||[]).forEach(v=>{const li=document.createElement('li');li.textContent=v;ul.append(li)})}render();</script></html>""".replace("@@DATA@@", payload)
    (out / "index.html").write_text(page, encoding="utf-8")


if __name__ == "__main__":
    main()

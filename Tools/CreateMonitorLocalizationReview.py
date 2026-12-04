"""Create an offline screenshot browser and audit CSV for all monitor languages."""
import argparse
import collections
import csv
import hashlib
import json
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    output = parser.parse_args().output
    data = json.loads((output / "monitor-review.json").read_text(encoding="utf-8-sig"))
    captures = data["captures"]
    contexts = data.get("contexts", [])
    coverage = collections.defaultdict(set)
    issues = []
    for capture in captures:
        path = output / capture["image"]
        if not path.exists():
            raise ValueError(f"Missing screenshot: {path}")
        coverage[(capture["stage"], capture["phase"], capture["monitor"])].add(capture["language"])
        for label in capture["labels"]:
            if label["issues"]:
                issues.append({**{k: capture[k] for k in ["stage", "phase", "language", "image", "monitor"]}, **label})
    incomplete = {str(key): sorted(set(data["languages"]) - languages)
                  for key, languages in coverage.items() if set(languages) != set(data["languages"])}
    # Variant counts may differ when localized text makes identical boards deduplicate.
    phase_coverage = collections.defaultdict(set)
    for capture in captures:
        phase_coverage[(capture["stage"], capture["phase"])].add(capture["language"])
    for key, languages in phase_coverage.items():
        if set(languages) != set(data["languages"]):
            raise ValueError(f"Incomplete phase coverage: {key}")
    with (output / "issues.csv").open("w", encoding="utf-8-sig", newline="") as handle:
        fields = ["stage", "phase", "language", "image", "monitor", "name", "issues", "text", "renderedText", "font", "detailPixels", "characterSize"]
        writer = csv.DictWriter(handle, fieldnames=fields, extrasaction="ignore")
        writer.writeheader(); writer.writerows(issues)
    with (output / "all-texts.csv").open("w", encoding="utf-8-sig", newline="") as handle:
        writer = csv.writer(handle)
        writer.writerow(["stage", "phase", "language", "monitor", "label", "logical text", "rendered text", "font", "issues", "screenshot"])
        for capture in captures:
            for label in capture["labels"]:
                writer.writerow([capture["stage"], capture["phase"], capture["language"], capture["monitor"], label["name"],
                                 label["text"], label.get("renderedText", label["text"]), label["font"], label["issues"], capture["image"]])
    root = Path(__file__).resolve().parents[1]
    language_info = json.loads((root / "Assets/Resources/Localization/languages.json").read_text(encoding="utf-8-sig"))["entries"]
    data["languageNames"] = {row["code"].lower(): row["nativeName"] for row in language_info}
    data["issueCount"] = len(issues)
    data["stageCount"] = len({r["stage"] for r in captures})
    data["scope"] = "Actual Unity-created monitors: ready-room and initial in-stage display, frozen for repeatable capture. Identical boards are deduplicated. Not a playthrough or real-network test."
    sources = ["Assets/Scripts/CameraFollow2D.cs", "Assets/Scripts/DoodleMonitorVisuals.cs", "Assets/Scripts/DoodleMonitorTextLayout.cs",
               "Assets/Editor/MonitorLocalizationReviewExporter.cs", "Assets/ThirdParty/ArabicSupport/ArabicSupport.cs"]
    data["sourceSha256"] = {name: hashlib.sha256((root / name).read_bytes()).hexdigest() for name in sources}
    (output / "review-summary.json").write_text(json.dumps({k: v for k, v in data.items() if k not in ["captures", "contexts"]}, ensure_ascii=False, indent=2), encoding="utf-8")
    page = """<!doctype html><html lang="ja"><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>NICO DRAW モニター全言語確認</title><style>
*{box-sizing:border-box}body{max-width:1560px;margin:24px auto;padding:0 20px;background:#f1eddc;color:#233c4b;font:16px/1.65 system-ui}
h1{line-height:1.4}nav{position:sticky;top:0;z-index:2;background:#e2e8e2;padding:14px;border:1px solid #9cafa9;display:flex;gap:14px;flex-wrap:wrap;align-items:center}
select,input{font:inherit;padding:7px;max-width:100%}.grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:20px}figure{margin:0;padding:14px;background:#fffdf4;border:1px solid #bec8c2}
img{width:100%;display:block}a{color:#17678b}pre{white-space:pre-wrap;overflow-wrap:anywhere;font:14px/1.6 system-ui;margin:8px 0}small{color:#536a70}.bad{color:#b13225;font-weight:bold}details{margin-top:10px}.note{padding:14px;background:#e4e9dd}section{margin:24px 0}
@media(max-width:800px){.grid{grid-template-columns:1fr}nav{position:static}}
</style><h1>モニター：全31言語のスクリーンショット</h1>
<p id="summary"></p><p class="note">ゲームが実際に生成したモニターを撮影しています。準備部屋と本番の初期表示を固定した確認画像です。
同じ表示・サイズのモニターはまとめ、各画像に設置数を記録しています。ボタン操作やクリア後など、全状態の撮影ではありません。
枠内の表示・欠字を機械検査していますが、全言語の訳の意味や自然さを保証するものではありません。</p>
<p>4-3の説明、12-2／12-3のコイン説明、推奨キャラ見出しの明らかな誤訳を31言語で修正しました。その他の説明には従来の機械翻訳が残るため、訳文は画像下のテキスト一覧でも確認できます。</p>
<p><a href="issues.csv">自動検出した要確認箇所</a> ／ <a href="all-texts.csv">全表示文言と使用フォント</a> ／ <a href="monitor-review.json">撮影記録</a></p>
<nav><label>言語 <select id="language"></select></label><label>ステージ <select id="stage"></select></label>
<label>表示 <select id="phase"><option value="">準備＋本番</option><option value="ready">準備部屋</option><option value="stage">本番</option></select></label>
<label><input type="checkbox" id="issues">要確認のみ</label><span id="count"></span></nav>
<section id="contexts"></section><section><h2>モニター拡大</h2><div class="grid" id="cards"></div></section>
<script id="data" type="application/json">__DATA__</script><script>
const data=JSON.parse(document.querySelector('#data').textContent),langs=document.querySelector('#language'),stages=document.querySelector('#stage');
const escape=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
for(const lang of data.languages){const option=document.createElement('option');option.value=lang;option.textContent=`${data.languageNames[lang]||lang} (${lang})`;langs.append(option)}
const stageIds=[...new Set(data.captures.map(r=>r.stage))].sort((a,b)=>{const x=a.split('-').map(Number),y=b.split('-').map(Number);return x[0]-y[0]||x[1]-y[1]});
for(const stage of stageIds){const option=document.createElement('option');option.value=stage;option.textContent=stage;stages.append(option)}
document.querySelector('#summary').textContent=`${data.languages.length}言語・${data.stageCount}ステージ ／ モニター拡大 ${data.captures.length}枚 ＋ 周辺画面 ${data.contexts.length}枚 ／ 自動検出 ${data.issueCount}項目`;
function render(){
 const language=langs.value,stage=stages.value,phase=document.querySelector('#phase').value,issues=document.querySelector('#issues').checked;
 const rows=data.captures.filter(r=>r.language===language&&r.stage===stage&&(!phase||r.phase===phase)&&(!issues||r.labels.some(t=>t.issues)));
 document.querySelector('#count').textContent=`モニター ${rows.length}種類`;
 document.querySelector('#contexts').innerHTML='<h2>周辺を含む画面</h2><div class="grid">'+data.contexts.filter(r=>r.language===language&&r.stage===stage&&(!phase||r.phase===phase)).map(r=>`<figure><figcaption>${r.phase==='ready'?'準備部屋':'本番の初期表示'}</figcaption><a href="${escape(r.image)}"><img loading="lazy" src="${escape(r.image)}"></a></figure>`).join('')+'</div>';
 document.querySelector('#cards').innerHTML=rows.map(r=>`<figure><figcaption><b>${r.phase==='ready'?'準備部屋':'本番'}：${escape(r.monitor)}</b><small> 同表示 ${r.duplicateCount}台</small></figcaption><a href="${escape(r.image)}"><img loading="lazy" src="${escape(r.image)}"></a><details open><summary>表示文言・フォント・検出結果</summary>${r.labels.map(t=>`<pre dir="auto">${escape(t.text)}</pre><small>${escape(t.name)} ／ ${escape(t.font)} ／ 拡大画像の1行高 約${Math.round(t.detailPixels)}px</small>${t.issues?`<p class="bad">要確認：${escape(t.issues)}</p>`:''}`).join('')}</details></figure>`).join('');
 history.replaceState(null,'',`#${language}/${stage}/${phase}`);
}
const initial=location.hash.slice(1).split('/');if(data.languages.includes(initial[0]))langs.value=initial[0];if(stageIds.includes(initial[1]))stages.value=initial[1];if(['ready','stage'].includes(initial[2]))document.querySelector('#phase').value=initial[2];
for(const control of document.querySelectorAll('select,input'))control.addEventListener('change',render);render();
</script></html>"""
    (output / "index.html").write_text(page.replace("__DATA__", json.dumps(data, ensure_ascii=False).replace("</", "<\\/")), encoding="utf-8")
    print(f"Gallery: {len(data['languages'])} languages / {data['stageCount']} stages / {len(captures)} monitor images / {len(contexts)} contexts / {len(issues)} findings")
    if incomplete:
        print(f"Note: {len(incomplete)} board names differ by locale; all stage/phase language coverage passed.")


if __name__ == "__main__":
    main()

"""Create a local, filterable before/after audit with reasons and preserved candidates."""
import collections,csv,html,json,shutil
from pathlib import Path
from AuditLocalizationMeaning import ROOT

WORK=ROOT/'.tmp/locale-conservative-20261210'
OUT=ROOT/'Reviews/localization-conservative-20261210'
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def main():
    decisions=read(WORK/'adjudication.json')
    verification=read(WORK/'conservative-verification.json')
    native=read(WORK/'runtime-native.json')
    assert not native['errors']
    OUT.mkdir(parents=True,exist_ok=True)
    for name in ('adjudication.json','preserve-controls.json','application-verification.json',
                 'conservative-verification.json','runtime-native.json','resolution-contrast.json'):
        shutil.copyfile(WORK/name,OUT/name)
    counts=collections.Counter(r['language']for r in decisions['approved'])
    usage_path=OUT/'held-usage-classification.json'
    usage_report=read(usage_path)if usage_path.exists()else None
    usage=usage_report['keys']if usage_report else {}
    rows=[]
    for category in ('approved','unchanged'):
        for row in decisions[category]:
            rows.append({'decision':category,'language':row['language'],'key':row['key'],
                'before':row['before'],'after':row.get('after',row['before']),
                'proposal':row.get('proposed',row.get('after','')),'reason':row['reason'],
                'evidence':row.get('evidence',{}),'reviewers':row.get('reviewers',[])})
            if category=='unchanged'and row['key']in usage:
                state=usage[row['key']]
                rows[-1]['usageCategory']=state['category']
                rows[-1]['releaseReviewEligible']=state['releaseReviewEligible']
                rows[-1]['reason']='【'+state['category']+'】'+state['detail']+'\n\n元の保留理由: '+row['reason']
    with (OUT/'changes.csv').open('w',encoding='utf-8-sig',newline='')as stream:
        writer=csv.DictWriter(stream,fieldnames=['decision','language','key','before','after','proposal','usageCategory','releaseReviewEligible','reason'],extrasaction='ignore')
        writer.writeheader();writer.writerows(rows)
    summary={**{k:v for k,v in verification.items()if k!='sourceSha256'},
        'firstPassReviewedRows':decisions['firstPassRows'],
        'priorSafeFloorRegressionRepairs':62,'otherVerifiedCorrections':323,
        'perLanguageChanges':dict(sorted(counts.items())),
        'native':{k:native[k]for k in ('corpusSha256','languages','loadedValues','formattedValues','speciesCases','bodyPartCases','errors')},
        'extraCrossReviewCompleted':decisions['additionalAgentChallengeCompleted'],
        'extraCrossReviewIncomplete':decisions['additionalAgentChallengesIncomplete'],
        'limitations':['No native-speaker certification or guarantee of zero remaining mistranslations.',
            'Additional agent review stopped at usage quota; uncompleted reviews are not counted.',
            'Layout captures cover initial/dialog fixtures, not every gameplay branch or a real online session.',
            'No Steam deployment performed in this task.']}
    if usage_report:
        summary['retainedCandidatesUsage']=usage_report['countsByTranslation']
        summary['retainedCandidatesUsageScope']=usage_report['scope']
    # Optional rendering runs are recorded only when their completed metadata exists.
    for key,path in [('ui','D:/CodexBuildWorkspace/PICO/Reviews/localization-conservative-20261210/review-summary.json'),
                     ('monitors','D:/CodexBuildWorkspace/PICO/Reviews/monitor-conservative-20261210/review-summary.json')]:
        if Path(path).is_file():summary[key]=read(Path(path))
    (OUT/'summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding='utf-8')
    page='''<!doctype html><html lang="ja"><meta charset="utf-8"><title>NICO DRAW 翻訳再検証 2026-12-10</title>
<style>body{font:16px/1.6 system-ui;background:#f7f4e8;color:#243745;margin:24px}h1{font-size:26px}nav{position:sticky;top:0;background:#e5eddf;padding:12px;display:flex;gap:12px;flex-wrap:wrap}select,input{font:inherit;padding:6px}table{border-collapse:collapse;width:100%;background:#fffdf5}th,td{padding:12px;border-bottom:1px solid #cbd3c6;text-align:left;vertical-align:top}th{background:#e5eddf}td:nth-child(1){width:17%}td:nth-child(2),td:nth-child(3){width:23%}pre{white-space:pre-wrap;font-size:13px}.muted{color:#647279}code{overflow-wrap:anywhere}.pill{display:inline-block;padding:4px 12px;background:#dceccb;border-radius:8px}details{font-size:13px}a{color:#225fa1}</style>
<h1>NICO DRAW 全31言語・誤検知を抑えた再検証</h1>
<p><b>385件を修正（うち62件は前回レビューで生じた安全な床の案内の逆転を修復）。辞書上の保留候補101件は元の訳を維持。</b></p>
<p><b>使用状況の全件確認により集計を訂正：現行の再確認候補29件、対象外72件（未使用35件・旧表示や非表示35件・エディタ専用2件）。</b>101件を現行画面の未確定誤訳件数として報告したのは不適切でした。29件も誤訳確定ではなく、表示経路が存在する候補です。接続エラーなど未再現の条件分岐を含みます。<a href="../../Research/Localization_Review/NICO_DRAW_Localization_Usage_Checked_2026-12-10.xlsx">使用状況確認済みのExcel</a> ／ <a href="held-usage-classification.json">全42 IDの分類根拠</a></p>
<p>逆翻訳・類似度は調査候補を選ぶ用途に限定。英語・日本語・実装の用途と照合し、根拠を確認できた変更だけを適用しました。全31言語の候補と重要UI文言10,666件を分担して一次レビューし、提案422件を再評価しました。追加の独立レビューは174件を完了（有効な多義語12例を含む）。残り2組は追加AIの利用上限で未完了のため、完了扱いにしていません。</p>
<p>辞書上の検査対象713 ID × 31言語＝22,103値を検査。この713 IDには未使用・旧表示も含まれ、現行画面で使う文言の数ではありません。別途除外していたエディタ・デバッグ用15,810値は変更なし。保留101件も未修正の誤訳数ではありません。</p>
<p>さらに手動の追跡調査で解像度ラベルの誤訳2件を確認。<a href="https://support.microsoft.com/ko-kr/windows/hardware/display-graphics/change-your-screen-resolution-and-layout-in-windows">Microsoft韓国語版</a>と<a href="https://support.microsoft.com/ar-sa/windows/hardware/display-graphics/change-your-screen-resolution-and-layout-in-windows">アラビア語版</a>の公式用語を照合しました。類似度モデルの結果は改善しても決め手に欠けたため、<a href="resolution-contrast.json">診断結果</a>だけを修正根拠にはしていません。</p>
<p><a href="summary.json">検証結果</a> ／ <a href="final-verification.json">ソース・撮影の最終照合</a> ／ <a href="changes.csv">変更・保留一覧CSV</a> ／ <a href="adjudication.json">判断根拠JSON</a> ／ <a href="preserve-controls.json">保持した多義語12例</a></p>
<p><a href="file:///D:/CodexBuildWorkspace/PICO/Reviews/localization-conservative-20261210/index.html">Unity UI画像</a> ／ <a href="file:///D:/CodexBuildWorkspace/PICO/Reviews/monitor-conservative-20261210/index.html">Unityモニター画像</a></p>
<details><summary>検証結果と限界</summary><pre id="summary"></pre></details>
<p class="muted">ネイティブによる認証や誤訳ゼロの保証ではありません。根拠が足りない訳は書き換えず、元の訳を保持しています。Steamへのアップロードは行っていません。</p>
<nav>判定 <select id="decision"><option value="approved">修正</option><option value="unchanged">変更せず保持</option><option value="">すべて</option></select> 言語 <select id="language"><option value="">すべて</option></select><input id="query" placeholder="ID・文言・理由で検索"><span id="count"></span></nav>
<table><thead><tr><th>言語 / ID</th><th>変更前</th><th>変更後（保留は現状維持）</th><th>根拠</th></tr></thead><tbody id="rows"></tbody></table>
<script>const rows=ROWS,summary=SUMMARY;document.querySelector('#summary').textContent=JSON.stringify(summary,null,2);const lang=document.querySelector('#language'),decision=document.querySelector('#decision'),query=document.querySelector('#query');[...new Set(rows.map(r=>r.language))].sort().forEach(l=>lang.add(new Option(l,l)));function render(){const list=rows.filter(r=>(!lang.value||r.language===lang.value)&&(!decision.value||r.decision===decision.value)&&(!query.value||JSON.stringify(r).toLowerCase().includes(query.value.toLowerCase())));document.querySelector('#count').textContent=list.length+'件';const body=document.querySelector('#rows');body.replaceChildren();for(const r of list){const tr=document.createElement('tr');for(const v of [r.language+' / '+r.key,r.before,r.after,r.reason]){const td=document.createElement('td');td.textContent=v;tr.append(td)}if(r.decision==='unchanged'){const d=document.createElement('details'),s=document.createElement('summary'),p=document.createElement('pre');s.textContent='採用しなかった提案';p.textContent=r.proposal;d.append(s,p);tr.lastChild.append(d)}if(r.evidence&&Object.keys(r.evidence).length){const d=document.createElement('details'),s=document.createElement('summary'),p=document.createElement('pre');s.textContent='コード参照・レビュー詳細';p.textContent=JSON.stringify(r.evidence,null,2);d.append(s,p);tr.lastChild.append(d)}body.append(tr)}}for(const el of [lang,decision,query])el.oninput=render;render();</script></html>'''
    def safe(value):return json.dumps(value,ensure_ascii=False).replace('</','<\\/')
    (OUT/'index.html').write_text(page.replace('ROWS',safe(rows)).replace('SUMMARY',safe(summary)),encoding='utf-8')
    print(f'Report: {OUT}; approved={len(decisions["approved"])}, unchanged={len(decisions["unchanged"])}')
if __name__=='__main__':main()

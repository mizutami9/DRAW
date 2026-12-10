"""Compare two manually identified display-resolution errors with wrong-sense controls."""
import json
from AuditLocalizationMeaning import inventory,cached_embeddings,ROOT
WORK=ROOT/'.tmp/locale-conservative-20261210'
tables=json.loads((WORK/'before.json').read_text(encoding='utf-8'))['tables']
proposals={'ar':'الدقة: {0}x{1}','ko':'해상도: {0}x{1}'}
positive='Screen resolution: 1920x1080 pixels'
negative=['A solution to a problem: 1920x1080','A decision or judgment: 1920x1080']
rows=[];texts=[positive,*negative]
for code,value in proposals.items():
    for version,text in [('before',tables[code]['option_resolution_format']),('after',value)]:
        rendered=text.replace('{0}','1920').replace('{1}','1080')
        rows.append({'language':code,'version':version,'text':text,'rendered':rendered});texts.append(rendered)
unique=list(dict.fromkeys(texts));vectors=dict(zip(unique,cached_embeddings(unique)))
for row in rows:
    v=vectors[row['rendered']]
    row['correctContextScore']=float(v@vectors[positive])
    row['wrongContextScore']=max(float(v@vectors[t])for t in negative)
    row['contextMargin']=row['correctContextScore']-row['wrongContextScore']
report={'comparisons':rows,'modelAloneIsNotAVerdict':True,
    'source':'OptionSettingsController.cs:807 formats pixel dimensions from DisplaySettings.',
    'manualMeaningCheck':'Korean 해결책 is a solution; Arabic القرار is a decision. 해상도 and دقة are display-resolution terms.'}
(WORK/'resolution-contrast.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps(report,ensure_ascii=False,indent=2))

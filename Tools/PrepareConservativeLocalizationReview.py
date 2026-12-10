"""Freeze current text and prepare blind reviewer packets, without changing it."""
import collections,hashlib,json,re,zipfile
from pathlib import Path
from AuditLocalizationMeaning import ROOT,inventory
from ReviewLocalizationRelease import ART_ENGLISH

WORK=ROOT/'.tmp/locale-conservative-20261210'
keys,en,ja,tables=inventory();WORK.mkdir(parents=True,exist_ok=True)
files=[*sorted((ROOT/'Assets/Resources/Localization').glob('*.json')),
       *sorted((ROOT/'Tools/LocalizationReview').glob('*')),
       ROOT/'Assets/Scripts/LocalizationManager.cs']
hashes={str(p.relative_to(ROOT)).replace('\\','/'):hashlib.sha256(p.read_bytes()).hexdigest()for p in files if p.is_file()}
if not (WORK/'before.json').exists():
 (WORK/'before.json').write_text(json.dumps({'keys':keys,'tables':tables,'sourceSha256':hashes},ensure_ascii=False,indent=2),encoding='utf-8')
 with zipfile.ZipFile(WORK/'before-files.zip','w',compression=zipfile.ZIP_DEFLATED)as archive:
  for p in files:
   if p.is_file():archive.write(p,str(p.relative_to(ROOT)))
else:
 previous=json.loads((WORK/'before.json').read_text(encoding='utf-8'))
 assert previous['sourceSha256']==hashes,'Do not overwrite review packets after changing the baseline'
audit=json.loads((ROOT/'.tmp/locale-roundtrip-20261209/audit.json').read_text(encoding='utf-8'))
assert len(audit)==22103
flags={(r['language'],r['key'])for r in audit if r['signals']}
usage=collections.defaultdict(list)
for path in (ROOT/'Assets/Scripts').glob('*.cs'):
 if path.name=='LocalizationManager.cs' or path.name.startswith(('Ai','RuntimeStageEditor','StageEditor')):continue
 for line,text in enumerate(path.read_text(encoding='utf-8-sig').splitlines(),1):
  for key in re.findall(r'"([a-z][a-z0-9_]+)"',text):
   if key in en and len(usage[key])<3:usage[key].append(f'{path.name}:{line} '+text.strip()[:160])
critical=re.compile(r'confirm|restriction|unavailable|failed|ink_over|goal|description|instruction|hint|control|ready_room_game|locked|reset')
packets=[[],[],[]];group_codes=[[],[],[]]
for code,table in tables.items():
 records=[{'language':code,'key':key,'english':en[key],'japanese':ja[key],'text':table[key],
   'usage':usage[key], 'intentionalEnglishArt':key in ART_ENGLISH}
   for key in keys if (code,key)in flags or critical.search(key)]
 target=min(range(3),key=lambda i:len(packets[i]));packets[target].extend(records);group_codes[target].append(code)
for name,records,codes in zip('abc',packets,group_codes):
 (WORK/f'review-{name}.json').write_text(json.dumps(records,ensure_ascii=False,indent=2),encoding='utf-8')
 print(name,len(records),','.join(codes))
(WORK/'packet-summary.json').write_text(json.dumps({'sourcePairs':22103,'automaticFlags':len(flags),'reviewRows':sum(map(len,packets)),
 'groups':{n:{'languages':c,'rows':len(r)}for n,c,r in zip('abc',group_codes,packets)},'blindReview':True},indent=2),encoding='utf-8')

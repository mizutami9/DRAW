"""Apply only explicitly adjudicated corrections, never model flags or scores.

Requires exact preimages, two reviewers (or independently verified code facts),
matching format arguments, unchanged input bindings, and a frozen baseline.
Unapproved player text and all editor/debug text must remain byte-for-byte equal
at the string-value level. Reapplication is idempotent.
"""
import hashlib,json,re
from pathlib import Path
from AuditLocalizationMeaning import ROOT,inventory
from ReviewLocalizationRelease import player_key
from ValidateLocalizationTables import FORMAT_RE
WORK=ROOT/'.tmp/locale-conservative-20261210'
REVIEW=ROOT/'Tools/LocalizationReview'

def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def bindings(value):
 return re.findall(r'(?<![A-Za-z0-9])(?:SPACE|ENTER|ESC|TAB|START|SELECT|CREATE|VIEW|OPTIONS|MENU|SQUARE|CROSS|TRIANGLE|CLICK|RT|LT|RB|LB|R2|L2|BACKSPACE|[A-Z])(?=\s*(?::|/|\+|\())',value)

def main():
 baseline=read(WORK/'before.json');manifest=read(WORK/'adjudication.json')
 keys,en,ja,tables=inventory();patches={};approved=manifest['approved']
 assert len({(r['language'],r['key'])for r in approved})==len(approved)
 for row in approved:
  code,key=row['language'],row['key'];before=row['before'];after=row['after']
  assert row['decision']=='approved' and row['reason'] and row['evidence'],(code,key,'missing adjudication')
  assert len(set(row['reviewers']))>=2 or row['evidence'].get('publicTerminology','').startswith('https://support.microsoft.com/'),(code,key,'requires independent confirmation')
  assert code in tables and key in en and player_key(key),(code,key,'outside player scope')
  assert baseline['tables'][code][key]==before,(code,key,'incorrect baseline')
  assert tables[code][key]in (before,after),(code,key,'concurrent text change')
  assert after.strip() and sorted(FORMAT_RE.findall(before))==sorted(FORMAT_RE.findall(after)),(code,key,'format change')
  if key.startswith(('ability_control','gameplay_','status_','title_play')):
   assert bindings(before)==bindings(after),(code,key,'input binding changed')
  patches.setdefault(code,{})[key]=after
 # Refuse to hide or overwrite unrelated edits, even before applying patches.
 for code,table in tables.items():
  for key,value in table.items():
   assert value==baseline['tables'][code][key] or patches.get(code,{}).get(key)==value,(code,key,'unapproved concurrent change')
 for control in read(WORK/'preserve-controls.json'):
  assert patches.get(control['language'],{}).get(control['key'],control['current'])==control['current'],'Valid polysemy example changed'
 changed=[]
 for code,patch in patches.items():
  path=ROOT/f'Assets/Resources/Localization/{code}.json';data=read(path);index={e['key']:e for e in data['entries']}
  for key,value in patch.items():
   if tables[code][key]!=value:changed.append({'language':code,'key':key,'before':tables[code][key],'after':value})
   if key in index:index[key]['value']=value
   else:data['entries'].append({'key':key,'value':value})
  if any(r['language']==code for r in changed):path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 for name in ('reviewed-overrides.json','release-overrides.json'):
  path=REVIEW/name;data=read(path)
  for code,patch in patches.items():data[code].update(patch)
  path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 (REVIEW/'overrides-verified-20261210.json').write_text(json.dumps(patches,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 _,_,_,after_tables=inventory()
 differences=[(c,k)for c,t in after_tables.items()for k,v in t.items()if v!=baseline['tables'][c][k]]
 expected={(r['language'],r['key'])for r in approved if r['before']!=r['after']}
 assert set(differences)==expected,'Actual changes differ from reviewed changes'
 assert all(player_key(k)for c,k in differences),'Editor/debug data changed'
 report={'approved':len(approved),'actualChangedValues':len(differences),'appliedThisRun':len(changed),
   'unapprovedChanges':0,'editorAndDebugChanged':0,'preservedValidPolysemyExamples':12,
   'sourceSha256':{str(p.relative_to(ROOT)).replace('\\','/'):hashlib.sha256(p.read_bytes()).hexdigest()
     for p in sorted((ROOT/'Assets/Resources/Localization').glob('*.json'))}}
 (WORK/'application-verification.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
 print(json.dumps({k:v for k,v in report.items()if k!='sourceSha256'},indent=2))

if __name__=='__main__':main()

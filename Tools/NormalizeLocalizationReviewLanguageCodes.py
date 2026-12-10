"""Canonicalize capture metadata; does not change any screenshot pixels.

Unity language codes are normalized to lower case. CLI subsets used to retain
the caller's case, making pt-BR and pt-br appear as separate review languages.
"""
import argparse,json
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('report',type=Path);args=p.parse_args()
data=json.loads(args.report.read_text(encoding='utf-8-sig'));changed=0
for collection in ('shots','captures','contexts'):
 for record in data.get(collection,[]):
  old=record['language'];canonical=old.strip().lower()
  if old!=canonical:
   changed+=1;record['language']=canonical
   if record.get('image'):record['image']=record['image'].replace(old,canonical)
  assert (args.report.parent/record['image']).is_file(),record['image']
if 'languages'in data:data['languages']=list(dict.fromkeys(c.strip().lower()for c in data['languages']))
for collection in ('shots','captures','contexts'):
 records=data.get(collection,[])
 if not records:continue
 assert len({r['image'].lower()for r in records})==len(records),'Duplicate capture after canonicalizing codes'
args.report.write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf-8')
print('Canonicalized capture records:',changed)

"""Challenge independent findings with a second reader and valid-text controls."""
import json
from AuditLocalizationMeaning import ROOT,inventory
WORK=ROOT/'.tmp/locale-conservative-20261210'
keys,en,ja,tables=inventory()
valid=[('fr','species_cat'),('ro','option_keys'),('es','tail'),('sv','torso'),('fi','undo'),
       ('nl','eraser'),('tr','left_arm'),('da','draw_preset_saved'),('no','undo'),
       ('ru','ability_bird_gauge'),('ar','draw_preset_register'),('ms','multi_private')]
controls=[{'language':c,'key':k,'current':tables[c][k],'english':en[k],'japanese':ja[k],
    'proposed':None,'evidence':'Check the actual game/UI sense; this word may be polysemous.'}for c,k in valid]
(WORK/'preserve-controls.json').write_text(json.dumps(controls,ensure_ascii=False,indent=2),encoding='utf-8')
for reader,author in [('a','b'),('b','c'),('c','a')]:
 path=WORK/f'reviewer-{author}.json'
 if not path.exists():print('Waiting for reviewer',author);continue
 report=json.loads(path.read_text(encoding='utf-8'))
 rows=[*report['findings'],*controls]
 assert len({(r['language'],r['key'])for r in rows})==len(rows),'Duplicate finding/control'
 for row in rows:row['id']=row['language']+'/'+row['key']
 (WORK/f'cross-{reader}.json').write_text(json.dumps(rows,ensure_ascii=False,indent=2),encoding='utf-8')
 print('Cross reader',reader,'author',author,'rows',len(rows))

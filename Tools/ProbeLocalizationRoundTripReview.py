"""Adversarial meaning comparisons using actual pre-review mistranslations.

Contrast scores are diagnostics, never a native-language correctness guarantee.
"""
import json
from AuditLocalizationMeaning import inventory,cached_embeddings,ROOT
WORK=ROOT/'.tmp/locale-roundtrip-20261209'
CASES=[
 ('id','boss_charge','The boss rushes toward you. Get out of the way!',['Pay a fee.','Charge the battery.']),
 ('ko','pose_rooms_turtle_hint','Carry the turtle through a room of mechanical springs.',['Carry the turtle through a room full of springtime.']),
 ('cs','pose_rooms_turtle_hint','Carry the turtle through a room full of spring pads.',['Carry the turtle through a room full of water springs.']),
 ('ms','mirror_brawl_ready_hint','Defeat a computer team that looks just like you.',['Use the correct application forms.']),
 ('ru','grain_rain_result','Grains remaining on the players heads.',['Grains on cats.']),
 ('el','flying_boss_target_warning','You are targeted by an attack. Move away from your teammates.',['Leave the online team and quit the game.'])]
keys,en,ja,tables=inventory()
old=json.loads((WORK/'before-snapshot.json').read_text(encoding='utf-8'))['tables']
texts=[];rows=[]
for code,key,positive,negative in CASES:
 for version,value in [('before',old[code][key]),('after',tables[code][key])]:
  rows.append({'language':code,'key':key,'version':version,'text':value,'positive':positive,'negative':negative})
  texts.extend([value,positive,*negative])
unique=list(dict.fromkeys(texts));lookup=dict(zip(unique,cached_embeddings(unique)))
for row in rows:
 v=lookup[row['text']]
 row['correctContextScore']=round(float(v@lookup[row['positive']]),4)
 row['wrongContextScore']=round(max(float(v@lookup[n])for n in row['negative']),4)
 row['contextMargin']=round(row['correctContextScore']-row['wrongContextScore'],4)
summary=[]
for code,key,_,_ in CASES:
 before=next(r for r in rows if r['language']==code and r['key']==key and r['version']=='before')
 after=next(r for r in rows if r['language']==code and r['key']==key and r['version']=='after')
 summary.append({'language':code,'key':key,'marginImprovement':round(after['contextMargin']-before['contextMargin'],4),
    'afterPrefersCorrectContext':after['contextMargin']>0})
report={'comparisons':rows,'probes':summary,'modelAloneIsNotAVerdict':True}
(WORK/'contrast-probes.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps(summary,ensure_ascii=False,indent=2))
assert all(p['afterPrefersCorrectContext'] and p['marginImprovement']>.02 for p in summary), 'Recheck semantic contrast probes'

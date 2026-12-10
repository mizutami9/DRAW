"""Contrast ambiguous UI words against their actual game operation locally."""
import json
from AuditLocalizationMeaning import inventory,embeddings,WORK

CASES={
 'msg_part_required':('Draw the torso on the canvas.',['Enter a lottery draw to win a prize.','The match ended in a draw.']),
 'draw_preset_register':('Save the drawing to a file.',['Rescue someone from danger.']),
 'cancel':('Cancel this operation.',['Belgium, a European country.']),
 'multi_private':('A private game room for invited friends.',['A privately owned business.']),
 'online_left_lobby':('I left the game room.',['The room on the left side.']),
 'stage_clear_body_generic':('Successfully completed the stage.',['Erase the drawing.']),
 'ricochet_breaker_title':('Reflect the ball to break blocks.',['A lottery draw.'])
}

def main():
 keys,en,ja,tables=inventory();rows=[];texts=[]
 baseline={(r['language'],r['key']):r['translation']for r in json.loads((WORK/'before-direct-audit.json').read_text(encoding='utf-8'))}
 for code,table in tables.items():
  for key,(positive,negative)in CASES.items():
   for version,value in [('before',baseline[code,key]),('after',table[key])]:
    value=value.replace('{0}',table['torso'])
    rows.append({'language':code,'key':key,'version':version,'text':value,'positive':positive,'negative':negative})
    texts.extend([value,positive,*negative])
 unique=list(dict.fromkeys(texts));v=embeddings(unique);lookup=dict(zip(unique,v))
 for row in rows:
  vector=lookup[row['text']];row['positiveSimilarity']=float(vector@lookup[row['positive']]);row['negativeSimilarity']=max(float(vector@lookup[n])for n in row['negative'])
  row['signal']=row['negativeSimilarity']>row['positiveSimilarity']+.08
 (WORK/'context-audit.json').write_text(json.dumps(rows,ensure_ascii=False,indent=2),encoding='utf-8')
 print('Context-sensitive comparisons:',len(rows),'/',sum(r['signal']for r in rows if r['version']=='after'),'after-review triage candidates')
 for row in rows:
  if row['version']=='after'and row['signal']:print(row['language'],row['key'],row['text'])

if __name__=='__main__':main()

"""Show that semantic triage detects observed mistranslations, without mutating text."""
import json
from AuditLocalizationMeaning import inventory,embeddings,WORK

def main():
 keys,en,ja,tables=inventory()
 before=json.loads((WORK/'before-direct-audit.json').read_text(encoding='utf-8'))
 old={(r['language'],r['key']):r['translation']for r in before}
 cases=[('it','ready_room_game_11_3'),('th','ready_room_game_9_2'),('ar','ready_room_game_14_3'),('vi','ready_room_game_10_3'),('fi','ready_room_game_14_3')]
 texts=[v for code,key in cases for v in [en[key],ja[key],old[code,key],tables[code][key]]]
 vectors=embeddings(texts);result=[]
 for i,(code,key) in enumerate(cases):
  source,japanese,bad,good=vectors[i*4:(i+1)*4]
  a=float(max(source@bad,japanese@bad));b=float(max(source@good,japanese@good))
  assert b>a+.20,(code,key,a,b)
  result.append({'language':code,'key':key,'before':old[code,key],'after':tables[code][key],'beforeSimilarity':a,'afterSimilarity':b,'detected':True})
 (WORK/'probe-results.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
 print('Independent semantic probes passed:',len(result))

if __name__=='__main__':main()

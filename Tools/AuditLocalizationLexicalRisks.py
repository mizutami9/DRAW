"""Context-aware ambiguity checks independent of the frozen translation tables."""
import json,re
from AuditLocalizationMeaning import inventory,WORK

DRAW_RISKS={
 'fr':r'\btirage\b|\bloterie\b','it':r'\bestrazione\b','de':r'verlosung|lotterie',
 'es':r'\bsorteo\b','es-419':r'\bsorteo\b','pt-BR':r'\bsorteio\b','pt-PT':r'\bsorteio\b',
 'ru':r'розыгрыш|ничья','zh-CN':r'抽签|抽奖|平局','zh-TW':r'抽籤|抽獎|平局','ko':r'무승부|추첨',
 'uk':r'розіграш|нічию','el':r'κλήρωση','sv':r'titeldragning|lottning','th':r'จับสลาก|จับฉลาก',
 'da':r'titeltrækning|lodtrækning','tr':r'çekiliş','no':r'titteltrekking','hu':r'sorsolás',
 'fi':r'\barvo\b|tilinpäätös','vi':r'\bhòa\b','ms':r'\bcabutan\b'
}
SUCCESS_KEYS={'stage_clear_body_generic','stage_clear_title','stage_clear_body','stage_clear_all_done',
 'stage_clear','campaign_cleared','tower_defense_clear','value_coin_clear','grain_rain_clear','linked_shield_clear','status_clear'}
ERASE_RISKS={'fr':r'effac','it':r'cancellat','de':r'gelöscht','nl':r'gewist','ms':r'bersih','hu':r'törölve','fi':r'tyhjennet','tr':r'temizlen'}

def inspect(tables,en):
 issues=[]
 for code,table in tables.items():
  for key,value in table.items():
   if key not in en:continue
   if re.search(r'\bdraw\b',en[key],re.I)and code in DRAW_RISKS and re.search(DRAW_RISKS[code],value,re.I):issues.append((code,key,'drawing confused with lottery/tie'))
   if key in SUCCESS_KEYS and code in ERASE_RISKS and re.search(ERASE_RISKS[code],value,re.I):issues.append((code,key,'completion confused with erasing/cleaning'))
  if table['draw_finish']not in table['draw_save_failed']:issues.append((code,'draw_save_failed','named button differs from actual Done label'))
 return issues

def main():
 keys,en,ja,tables=inventory();scope={c:{k:t[k]for k in keys}for c,t in tables.items()}
 before=json.loads((WORK/'before-direct-audit.json').read_text(encoding='utf-8'));old={c:{}for c in tables}
 for r in before:old[r['language']][r['key']]=r['translation']
 prior=inspect(old,en);current=inspect(scope,en)
 assert len(prior)>=10,'Guards must detect observed pre-review mistranslations'
 result={'baselineDetected':len(prior),'baselineIssues':prior,'currentIssues':current,'editorTranslationsExcluded':True}
 (WORK/'lexical-audit.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
 assert not current,current
 print('CONTEXTUAL LEXICAL AUDIT PASSED:',len(prior),'observed earlier failures detected; 0 current findings')

if __name__=='__main__':main()

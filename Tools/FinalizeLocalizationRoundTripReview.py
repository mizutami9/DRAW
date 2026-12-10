"""Freeze evidence only after all native and text checks refer to current text."""
import hashlib,json
from pathlib import Path
from AuditLocalizationMeaning import inventory,ROOT
WORK=ROOT/'.tmp/locale-roundtrip-20261209'
UI=Path('D:/CodexBuildWorkspace/PICO/Reviews/localization-roundtrip-20261209')
MON=Path('D:/CodexBuildWorkspace/PICO/Reviews/monitor-roundtrip-20261209')
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
keys,en,ja,tables=inventory()
audit=read(WORK/'audit.json');contracts=read(WORK/'runtime-contracts.json');native=read(WORK/'runtime-native.json')
corpus=read(WORK/'runtime-corpus.json')
assert len(audit)==22103 and len(tables)==31
assert len({(r['language'],r['key'])for r in audit})==22103
for r in audit:assert r['text']==tables[r['language']][r['key']],(r['language'],r['key'],'stale semantic audit')
for language in corpus['languages']:
 assert {r['key']:r['value']for r in language['entries']}=={k:tables[language['code']][k]for k in keys},'Stale runtime corpus'
assert native['languages']==31 and native['loadedValues']==22103 and not native['errors']
assert native['corpusSha256']==hashlib.sha256((WORK/'runtime-corpus.json').read_bytes()).hexdigest(),'Stale native verification'
assert native['formattedValues']==13578 and native['speciesCases']==775 and native['bodyPartCases']==310
assert not contracts['currentFindings'] and contracts['baselineDetected']>=191
for name,digest in contracts['sourceSha256'].items():assert hashlib.sha256((ROOT/name).read_bytes()).hexdigest()==digest,'Stale contracts: '+name
ui=read(UI/'ui-review.json');monitor=read(MON/'monitor-review.json')
assert len(ui['shots'])==1178 and len({(s['language'],s['screen'])for s in ui['shots']})==1178
assert len({s['language']for s in ui['shots']})==31
assert len(monitor['captures'])==2356 and len({s['image']for s in monitor['captures']})==2356
assert len({s['language']for s in monitor['captures']})==31
for root,shots in [(UI,ui['shots']),(MON,monitor['captures'])]:
 for shot in shots:
  assert (root/shot['image']).is_file(),shot['image']
  for label in shot['labels']:assert not label.get('issues'),(shot['image'],label)
probes=read(WORK/'contrast-probes.json')['probes']
assert len(probes)==6 and all(p['afterPrefersCorrectContext'] and p['marginImprovement']>.02 for p in probes)
changes=read(WORK/'changes.json')
assert len(changes)>=1450
record={'languages':31,'playerIdsPerLanguage':713,'textPairs':22103,'correctedOrClarifiedValues':len(changes),
    'nativeLoadedValues':native['loadedValues'],'nativeFormattedCases':native['formattedValues'],
    'nativeSpeciesCases':native['speciesCases'],'nativeBodyPartCases':native['bodyPartCases'],
    'contractsBaselineDetected':contracts['baselineDetected'],'currentContractFindings':0,
    'contrastProbes':6,'uiScreenshots':len(ui['shots']),'uiIssues':0,
    'monitorScreenshots':len(monitor['captures']),'monitorContexts':len(monitor['contexts']),'monitorIssues':0,
    'semanticModelCandidatesNotConfirmedErrors':sum(bool(r['signals'])for r in audit),
    'nativeProofreadingPerformed':False,'zeroLinguisticErrorGuarantee':False,'steamUpdated':False,
    'sourceSha256':contracts['sourceSha256'],
    'runtimeCorpusSha256':hashlib.sha256((WORK/'runtime-corpus.json').read_bytes()).hexdigest()}
(WORK/'final-verification.json').write_text(json.dumps(record,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps({k:v for k,v in record.items()if k not in ('sourceSha256',)},ensure_ascii=False,indent=2))

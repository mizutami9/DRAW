"""Export player-only expected text for the independent native Unity load test."""
import argparse,hashlib,json
from AuditLocalizationMeaning import inventory,ROOT
keys,en,ja,tables=inventory()
parser=argparse.ArgumentParser()
parser.add_argument('--output',default='.tmp/locale-roundtrip-20261209')
args=parser.parse_args()
work=ROOT/args.output;work.mkdir(parents=True,exist_ok=True)
data={'languages':[{'code':code,'entries':[{'key':key,'value':table[key]}for key in keys]}for code,table in tables.items()]}
path=work/'runtime-corpus.json'
path.write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf-8')
print(len(tables),'languages;',len(keys)*len(tables),'runtime values;',hashlib.sha256(path.read_bytes()).hexdigest())

"""Exhaustive local English round-trip, separate from the Japanese triage pass.

Never downloads models, sends text externally, or treats model output as a fix.
Every player ID receives an entry, including unchanged labels. Cached model
outputs are keyed by source language, text, target language and decoding settings.
"""
from __future__ import annotations
import argparse, collections, hashlib, json, re, time
from pathlib import Path
from AuditLocalizationMeaning import inventory, cached_embeddings

ROOT = Path(__file__).resolve().parents[1]
WORK = ROOT / '.tmp/locale-roundtrip-20261209'

def save(name, value):
    WORK.mkdir(parents=True, exist_ok=True)
    (WORK/name).write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')

def reverse():
    import ctranslate2
    import sentencepiece as spm
    from CompleteLocalizationTables import MODEL_DIR, TARGETS
    keys,en,ja,tables = inventory()
    save('snapshot.json', {'keys':keys, 'tables':tables})
    tokenizer = spm.SentencePieceProcessor(model_file=str(MODEL_DIR/'sentencepiece.bpe.model'))
    model = ctranslate2.Translator(str(MODEL_DIR), device='cpu', compute_type='int8', intra_threads=6)
    codes = {**TARGETS, 'ja':'jpn_Jpan', 'en':'eng_Latn'}
    started = time.monotonic()
    for code,table in tables.items():
        target = 'jpn_Jpan' if code=='en' else 'eng_Latn'
        cache = WORK/'cache'/code
        cache.mkdir(parents=True,exist_ok=True)
        values = list(dict.fromkeys(table[k] for k in keys))
        mapping = {}; pending = []
        for text in values:
            digest = hashlib.sha256((target+'|beam1|max256|'+text).encode()).hexdigest()
            path = cache/(digest+'.json')
            if path.exists(): mapping[text]=json.loads(path.read_text(encoding='utf-8'))
            else: pending.append((text,path))
        for offset in range(0,len(pending),32):
            batch=pending[offset:offset+32]
            tokens=[[codes[code]]+tokenizer.encode_as_pieces(text)+['</s>'] for text,_ in batch]
            results=model.translate_batch(tokens,target_prefix=[[target]]*len(batch),beam_size=1,max_decoding_length=256,max_batch_size=32)
            for (text,path),result in zip(batch,results):
                output=tokenizer.decode_pieces([p for p in result.hypotheses[0] if p not in (target,'</s>')])
                mapping[text]=output
                path.write_text(json.dumps(output,ensure_ascii=False),encoding='utf-8')
            print(f'{code}: {min(offset+32,len(pending))}/{len(pending)} new unique strings; elapsed {time.monotonic()-started:.0f}s',flush=True)
        save('back-'+code+'.json', {k:{'text':table[k],'back':mapping[table[k]]} for k in keys})
        print(f'{code}: COMPLETE {len(keys)} IDs / {len(values)} unique strings',flush=True)

def analyze(partial=False,baseline=False):
    import numpy as np
    keys,en,ja,tables=inventory(); records=[];texts=[]
    if baseline:
        snapshot=json.loads((WORK/'before-snapshot.json').read_text(encoding='utf-8'))
        tables=snapshot['tables'];en=tables['en'];ja=tables['ja']
    for code,table in tables.items():
        if partial and not (WORK/('back-'+code+'.json')).exists():continue
        back=json.loads((WORK/('back-'+code+'.json')).read_text(encoding='utf-8'))
        assert set(back)==set(keys),code
        for key in keys:
            assert back[key]['text']==table[key],(code,key,'stale')
            record={'language':code,'key':key,'english':en[key],'japanese':ja[key], 'text':table[key],'back':back[key]['back']}
            records.append(record);texts.extend((record['back'],row_text:=table[key],ja[key],en[key]))
    unique=list(dict.fromkeys(texts));vectors=cached_embeddings(unique);lookup=dict(zip(unique,vectors))
    for row in records:
        reference=row['japanese'] if row['language']=='en' else row['english']
        row['roundTripSimilarity']=round(float(lookup[row['back']]@lookup[reference]),4)
        row['directSimilarity']=round(max(float(lookup[row['text']]@lookup[row['english']]),
            float(lookup[row['text']]@lookup[row['japanese']])),4)
        row['signals']=[]
        if row['roundTripSimilarity']<.60:row['signals'].append('round_trip_drift')
        # A factual-number signal only; words such as "five" require human review.
        def numbers(text):return sorted(re.findall(r'\d+',re.sub(r'\{[^{}]+\}','',text)))
        if numbers(row['text'])!=numbers(reference):row['signals'].append('literal_numbers')
    suffix='-before' if baseline else ''
    save('audit'+suffix+'.json',records)
    summary={c:{'ids':sum(r['language']==c for r in records),'candidates':sum(r['language']==c and bool(r['signals']) for r in records)}for c in tables}
    save('coverage'+suffix+'.json',summary)
    print(json.dumps(summary,indent=2))

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('command',choices=['reverse','analyze','partial','baseline']);args=parser.parse_args()
    {'reverse':reverse,'analyze':analyze,'partial':lambda:analyze(True),'baseline':lambda:analyze(True,True)}[args.command]()

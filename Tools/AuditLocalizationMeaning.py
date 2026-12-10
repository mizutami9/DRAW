"""Independent semantic audit of shipped player text; never rewrites locales.

Uses multilingual sentence embeddings (not the translation generator), plus
cached back-translations. Scores are triage signals, not linguistic verdicts.
Editor/debug-only strings are excluded with the explicit runtime scope helper.
Game text is never sent to an external service. Both models run locally.
"""
from __future__ import annotations
import argparse, csv, hashlib, json, re
from pathlib import Path
import numpy as np
from ReviewLocalizationRelease import tables, player_key, load_table

ROOT=Path(__file__).resolve().parents[1]
WORK=ROOT/'.tmp/locale-independent-20261209'
MODEL=WORK/'model'
MODEL_REPO='sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2'

def inventory():
    en,ja,definitions=tables()
    keys=[k for k in en if player_key(k)]
    result={d['code']:(ja if d['code']=='ja' else en if d['code']=='en' else load_table(d['resourcePaths'])[0]) for d in definitions}
    return keys,en,ja,result

def reverse():
    import ctranslate2
    import sentencepiece as spm
    from CompleteLocalizationTables import MODEL_DIR, TARGETS
    keys,en,ja,all_tables=inventory()
    tokenizer=spm.SentencePieceProcessor(model_file=str(MODEL_DIR/'sentencepiece.bpe.model'))
    print('Loading local back-translation model (CPU, six threads)',flush=True)
    translator=ctranslate2.Translator(str(MODEL_DIR),device='cpu',compute_type='int8',intra_threads=6)
    languages={**TARGETS,'ja':'jpn_Jpan','en':'eng_Latn'}
    candidates=json.loads((WORK/'direct-audit.json').read_text(encoding='utf-8'))
    changes=json.loads((WORK/'changes.json').read_text(encoding='utf-8')) if (WORK/'changes.json').exists() else []
    critical={'cancel','draw_preset_register','draw_preset_apply','draw_reset_all','option_reset_progress',
        'title_draw_unavailable_local_coop','character_change_ready_room_only','character_switch_redraw_zone_only',
        'draw_gamepad_pointer_hint','multi_private','multi_public','stage_select','draw_cancel_confirm_yes'}
    for code,table in all_tables.items():
        selected=set(r['key']for r in candidates if r['language']==code and r['signals'])|critical|{k for k in keys if k.startswith('ready_room_game_')}
        selected.update(r['key']for r in changes if r['language']==code)
        review_keys=[k for k in keys if k in selected]
        values=list(dict.fromkeys(table[k] for k in review_keys));mapping={}
        cache=WORK/'local-back-cache'/code;cache.mkdir(parents=True,exist_ok=True)
        pending=[]
        for value in values:
            path=cache/(hashlib.sha256(value.encode()).hexdigest()+'.json')
            if path.exists():mapping[value]=json.loads(path.read_text(encoding='utf-8'))
            else:pending.append(value)
        target='eng_Latn' if code=='ja' else 'jpn_Jpan'
        for offset in range(0,len(pending),32):
            batch=pending[offset:offset+32]
            tokens=[[languages[code]]+tokenizer.encode_as_pieces(v)+['</s>'] for v in batch]
            results=translator.translate_batch(tokens,target_prefix=[[target]]*len(batch),beam_size=2,max_decoding_length=256,max_batch_size=32)
            for value,result in zip(batch,results):
                pieces=[v for v in result.hypotheses[0] if v not in (target,'</s>')]
                mapping[value]=tokenizer.decode_pieces(pieces)
                (cache/(hashlib.sha256(value.encode()).hexdigest()+'.json')).write_text(json.dumps(mapping[value],ensure_ascii=False),encoding='utf-8')
            print(f'{code}: local back translation {min(offset+32,len(pending))}/{len(pending)}',flush=True)
        data={k:{'translation':table[k],'back':mapping[table[k]]} for k in review_keys}
        (WORK/f'back-{code}.json').write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf-8')
        print(f'{code}: {len(review_keys)} flagged/critical player IDs back-translated locally',flush=True)

def download():
    import requests
    for name in ('onnx/model_quint8_avx2.onnx','tokenizer.json','tokenizer_config.json'):
        path=MODEL/name
        if path.exists():continue
        path.parent.mkdir(parents=True,exist_ok=True)
        temporary=path.with_suffix(path.suffix+'.partial')
        with requests.get(f'https://huggingface.co/{MODEL_REPO}/resolve/main/{name}',stream=True,timeout=60) as response:
            response.raise_for_status()
            with temporary.open('wb') as stream:
                for chunk in response.iter_content(1024*1024):stream.write(chunk)
        temporary.replace(path)
    print('Independent multilingual embedding model ready',flush=True)

def clean(text):
    text=re.sub(r'</?(?:color|size|b|i)[^>]*>','',text)
    return re.sub(r'\s+',' ',re.sub(r'\{[^{}]+\}','X',text)).strip().lower()

def embeddings(texts):
    import onnxruntime as ort
    from tokenizers import Tokenizer
    session=ort.InferenceSession(str(MODEL/'onnx/model_quint8_avx2.onnx'),providers=['CPUExecutionProvider'],sess_options=options())
    tokenizer=Tokenizer.from_file(str(MODEL/'tokenizer.json'))
    tokenizer.enable_truncation(max_length=192);tokenizer.enable_padding()
    names={v.name for v in session.get_inputs()};result=[]
    for offset in range(0,len(texts),64):
        encoded=tokenizer.encode_batch([clean(t) for t in texts[offset:offset+64]])
        feed={'input_ids':np.array([t.ids for t in encoded],dtype=np.int64),
              'attention_mask':np.array([t.attention_mask for t in encoded],dtype=np.int64)}
        if 'token_type_ids'in names:feed['token_type_ids']=np.array([t.type_ids for t in encoded],dtype=np.int64)
        output=session.run(None,feed)[0]
        if output.ndim==3:
            mask=feed['attention_mask'][...,None];output=(output*mask).sum(1)/np.maximum(mask.sum(1),1)
        output=output/np.maximum(np.linalg.norm(output,axis=1,keepdims=True),1e-9)
        result.extend(output.astype(np.float32))
    return np.array(result)

def options():
    import onnxruntime as ort
    value=ort.SessionOptions();value.intra_op_num_threads=6;value.inter_op_num_threads=1
    return value

def cached_embeddings(texts):
    """Reuse per-text vectors so changing a few strings does not re-encode all locales."""
    index=WORK/'embedding-store-texts.json';matrix=WORK/'embedding-store.npz'
    known=json.loads(index.read_text(encoding='utf-8')) if index.exists() else []
    vectors=np.load(matrix)['vectors'] if matrix.exists() else np.empty((0,384),dtype=np.float32)
    assert len(known)==len(vectors)
    lookup={t:i for i,t in enumerate(known)};normalized=[clean(t)for t in texts]
    missing=list(dict.fromkeys(t for t in normalized if t not in lookup))
    if missing:
        fresh=embeddings(missing);vectors=np.concatenate([vectors,fresh])
        for text in missing:lookup[text]=len(known);known.append(text)
        np.savez_compressed(matrix,vectors=vectors)
        index.write_text(json.dumps(known,ensure_ascii=False),encoding='utf-8')
    return vectors[[lookup[t]for t in normalized]]

def audit(direct_only=False):
    keys,en,ja,all_tables=inventory();texts=list(dict.fromkeys([en[k] for k in keys]+[ja[k] for k in keys]+[t[k]for t in all_tables.values() for k in keys]))
    backs={}
    for code in all_tables:
        p=WORK/f'back-{code}.json'
        if direct_only:
            backs[code]={k:{'translation':all_tables[code][k],'back':all_tables[code][k]}for k in keys}
        elif not p.exists():raise RuntimeError('Missing back translation: '+code)
        else:backs[code]=json.loads(p.read_text(encoding='utf-8'))
        assert all(v['translation']==all_tables[code][k] for k,v in backs[code].items()),'Stale back translation '+code
        texts.extend(v['back']for v in backs[code].values())
    texts=list(dict.fromkeys(texts));digest=hashlib.sha256(json.dumps(texts,ensure_ascii=False).encode()).hexdigest()
    cache=WORK/f'embeddings-lower-v2-{digest}.npz'
    if cache.exists():vectors=np.load(cache)['vectors']
    else:
        vectors=cached_embeddings(texts);np.savez_compressed(cache,vectors=vectors)
    lookup={t:vectors[i]for i,t in enumerate(texts)}
    source=np.array([lookup[en[k]]for k in keys]);japanese=np.array([lookup[ja[k]]for k in keys]);records=[]
    for code,table in all_tables.items():
        translated=np.array([lookup[table[k]]for k in keys]);back=np.array([lookup[backs[code][k]['back']]if k in backs[code] else lookup[table[k]]for k in keys])
        similarities=translated@source.T
        japanese_similarities=translated@japanese.T
        nearest_scores=similarities.copy()
        for i,key in enumerate(keys):
            if len(clean(en[key]))<8:nearest_scores[:,i]=-1
        for i,key in enumerate(keys):
            direct=float(max(similarities[i,i],japanese_similarities[i,i]));back_score=float(back[i]@(source[i] if code=='ja' else japanese[i]));best=int(nearest_scores[i].argmax());margin=float(nearest_scores[i,best]-direct)
            reasons=[]
            if direct<.50:reasons.append('low_cross_language_similarity')
            checked=not direct_only and key in backs[code]
            if checked and back_score<.60:reasons.append('back_translation_drift')
            if best!=i and margin>.18:reasons.append('closer_to_other_UI_meaning')
            if sorted(re.findall(r'\d+',re.sub(r'\{[^{}]+\}','',table[key])))!=sorted(re.findall(r'\d+',re.sub(r'\{[^{}]+\}','',en[key]))):reasons.append('literal_number_difference')
            records.append({'language':code,'key':key,'english':en[key],'japanese':ja[key],'translation':table[key],'back':backs[code][key]['back'] if checked else '',
                'similarity':round(direct,4),'backSimilarity':round(back_score,4) if checked else None,'nearestId':keys[best],'nearestEnglish':en[keys[best]],'margin':round(margin,4),'signals':reasons})
        print(code+': semantic comparison complete',flush=True)
    name='direct-audit' if direct_only else 'audit'
    (WORK/(name+'.json')).write_text(json.dumps(records,ensure_ascii=False,indent=2),encoding='utf-8')
    with (WORK/(name+'.csv')).open('w',encoding='utf-8-sig',newline='')as stream:
        writer=csv.DictWriter(stream,fieldnames=list(records[0]));writer.writeheader();writer.writerows(records)
    print(f'{len(records)} comparisons / {sum(bool(r["signals"])for r in records)} triage candidates (not confirmed errors)',flush=True)

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('command',choices=['download','reverse','audit','direct']);args=p.parse_args()
    WORK.mkdir(parents=True,exist_ok=True)
    {'download':download,'reverse':reverse,'audit':audit,'direct':lambda:audit(True)}[args.command]()

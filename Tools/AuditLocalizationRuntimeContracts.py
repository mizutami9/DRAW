"""Check meaning-related UI contracts without trusting frozen expected strings.

This catches known bad meanings/assembly mistakes; it is not native proofreading.
The pre-correction snapshot proves the new guards catch real observed failures.
"""
import collections,hashlib,json,re,sys
from AuditLocalizationMeaning import inventory,ROOT
from ReviewLocalizationRelease import player_key
from ValidateLocalizationTables import FORMAT_RE

WORK=ROOT/'.tmp/locale-roundtrip-20261209'

SCRIPTS={'kana':r'[\u3040-\u30ff]','han':r'[\u3400-\u9fff]','hangul':r'[\uac00-\ud7af]',
    'cyrillic':r'[\u0400-\u052f]','greek':r'[\u0370-\u03ff]','arabic':r'[\u0600-\u06ff]'}

def traditional_variant(text):
    if sys.platform!='win32':return None
    import ctypes
    mapper=ctypes.windll.kernel32.LCMapStringEx
    mapper.argtypes=[ctypes.c_wchar_p,ctypes.c_ulong,ctypes.c_wchar_p,ctypes.c_int,ctypes.c_wchar_p,
        ctypes.c_int,ctypes.c_void_p,ctypes.c_void_p,ctypes.c_longlong]
    buffer=ctypes.create_unicode_buffer(len(text)*3+10)
    assert mapper('zh-TW',0x04000000,text,len(text),buffer,len(buffer),None,None,0),'Traditional script check failed'
    return buffer.value

def inspect(tables,english,keys):
    issues=[]
    def issue(code,key,kind):issues.append({'language':code,'key':key,'reason':kind})
    for code,table in tables.items():
        for key in keys:
            text=table.get(key,'')
            if not text.strip():issue(code,key,'missing_or_blank')
            if sorted(FORMAT_RE.findall(text))!=sorted(FORMAT_RE.findall(english[key])):issue(code,key,'format_argument_changed')
            if '\n' in text and '\n' not in english[key]:issue(code,key,'unexpected_extra_line')
            if re.search(r'\{(?:done|stage|ready)\}',text):issue(code,key,'unresolved_review_marker')
            if re.search(r'[【⟦]\s*\d{4,5}\s*[】⟧]',text):issue(code,key,'translation_batch_marker')
            if '\ufffd' in text or (text==key and '_' in key):issue(code,key,'corrupt_text_or_raw_id')
            if code not in ('en','ja') and re.search(r'Stage Select|COMPLETE|\bDROP IN\b|\bDODGE\b|CATCH A GRAINS',text):issue(code,key,'untranslated_UI_reference')
            if key in ('boss_name','flying_boss_hp','side_boss_hp') and re.search(r'\bCAYON\b|MALZEME\s+KRAL',text,re.I):issue(code,key,'known_boss_name_mistranslation')
            if not key.startswith('lang_'):
                allowed= {'kana','han'} if code=='ja' else {'hangul','han'} if code=='ko' else {'han'} if code.startswith('zh-') else {'arabic'} if code=='ar' else {'cyrillic'} if code in ('ru','uk','bg') else {'greek'} if code=='el' else set()
                for script,pattern in SCRIPTS.items():
                    if script not in allowed and re.search(pattern,text):issue(code,key,'unexpected_script:'+script)
            if code=='zh-TW':
                mapped=traditional_variant(text)
                # 台/臺 are both valid in these game/platform/device words.
                if mapped is not None and mapped.replace('臺','台')!=text.replace('臺','台'):issue(code,key,'simplified_characters_in_traditional_text')
        for key,label in [('draw_save_failed','draw_finish'),('draw_species_swap_hint','draw_finish'),
            ('menu_stage_select_confirm_message','stage_select'),('multi_all_ready_required','stage_select'),
            ('multi_all_ready_required','multi_ready')]:
            if table[label] not in table[key]:issue(code,key,'actual_label_not_named:'+label)
    return issues

def main():
    keys,en,ja,tables=inventory()
    old=json.loads((WORK/'before-snapshot.json').read_text(encoding='utf-8'))['tables']
    baseline=inspect(old,{k:old['en'][k]for k in keys},keys)
    current=inspect(tables,en,keys)
    excluded=[(code,key)for code,table in tables.items()for key in table if not player_key(key)]
    changed_excluded=[(c,k)for c,k in excluded if old[c].get(k)!=tables[c][k]]
    assert len(baseline)>=50,'Regression guards must catch the observed historical problems'
    assert not changed_excluded,changed_excluded
    report={'languages':len(tables),'idsPerLanguage':len(keys),'totalComparisons':len(keys)*len(tables),
        'baselineDetected':len(baseline),'baselineFindings':baseline,'currentFindings':current,
        'editorAndDebugExcludedValuesUnchanged':len(excluded),
        'sourceSha256':{str(p.relative_to(ROOT)).replace('\\','/'):hashlib.sha256(p.read_bytes()).hexdigest()
            for p in sorted((ROOT/'Assets/Resources/Localization').glob('*.json'))},
        'notNativeProofreading':True}
    WORK.mkdir(exist_ok=True)
    (WORK/'runtime-contracts.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
    print(f'{len(tables)} languages / {len(keys)*len(tables)} strings; baseline findings {len(baseline)}; current {len(current)}')
    assert not current,current

if __name__=='__main__':main()

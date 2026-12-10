"""Adjudicate the returned 29-row form without changing the reviewer's file.

Prepare/reverse/apply are separate. Reverse translation is supporting evidence,
never an automatic approval signal. Only these reviewed current-use rows may
change; all other strings, including editor/legacy strings, are frozen.
"""
import argparse, hashlib, json, re
from pathlib import Path
from openpyxl import load_workbook, Workbook
from openpyxl.styles import Font, Alignment, PatternFill
from AuditLocalizationMeaning import inventory, ROOT
from AuditLocalizationRuntimeContracts import inspect
from ValidateLocalizationTables import FORMAT_RE

WORK=ROOT/'.tmp/locale-workbook-20261210'
FORM=ROOT/'Research/Localization_Review/c/NICO_DRAW_Localization_Review_Form_2026-12-10.xlsx'
OUTPUT=ROOT/'Research/Localization_Review/NICO_DRAW_Localization_Review_Result_2026-12-10.xlsx'
REVIEW=ROOT/'Tools/LocalizationReview'
REASONS={
    6:'セッション切断とルームへの再入室を表す文として自然。接続語の重複と「再登録」に読める表現を解消。',
    7:'実際は得点ではなく到達地点のゴール看板。「終点」の用法があるΤΕΡΜΑを採用。',
    8:'英語のINK CANTIDADを残さず、インク量を表すスペイン語の語順・用語に修正。',
    9:'進行データ消去の確認なので「復元」より「ゼロに戻す」が明確。既存のNOLLAA EDISTYMINENと整合。',
    10:'EOSのゲームロビー作成エラーの文脈に一致し、{0}のエラー内容挿入も保持。',
    11:'READYの状態変化を主語と述語のある文で明示。元の不自然な短文より意味が明確。',
    12:'インクの物理的な使用量を表すtinta mennyiségeを使用し、磁力との関係を自然に説明。',
    13:'爆弾を投げるLEMPARと、破壊対象のBALOK NICO DRAWを明示。命令文の語順も自然。',
    14:'収集失敗時の「あと少し」という励ましに一致。「近すぎる」という物理的な意味を解消。',
    15:'4人満員による追加参加の取消を明示。「隔離された」という別の意味に読める語を置換。',
    16:'ゲーム内ステージの用語を、既存のステージ選択に使うtahapへ統一。',
    17:'進行データをリセットする操作として、既存のVOORTGANG RESETTENと用語を統一。',
    18:'重複コードが既に存在するという原因を明示。物理的な衝突を連想する表現を解消。',
    19:'到達地点のゴール看板にはFINIȘが適切。得点・空を連想させるGOLから変更。',
    20:'FLY FRÅNで逃走対象を示し、巨大な猫を表す複合語JÄTTEKATTENへ修正。2-3も保持。',
    22:'ゲームのステージ進捗に使うด่านへ統一。{0}/{1}の置換引数を保持。',
    23:'同じ端末のローカルプレイヤーをในเครื่องで明示し、ステージもด่านへ統一。',
    24:'観客という名詞ではなく、現在の観戦対象を表す動作に修正。{0}と切り替えキーも保持。',
    25:'ゲーム内のステージ用語を既存のBölüm seçimiへ統一。{0}/{1}も保持。',
    26:'ゲーム開始前の参加・退出制限という意味を維持し、ステージの用語だけBÖLÜMへ統一。',
    27:'サーバーではなくルームのホストをOda sahibiで明示。ステージも既存のbölümへ統一。',
    28:'到達地点のゴール看板に合うBİTİŞを採用。ゲームの得点を指すGOLとの混同を解消。',
}

def read(p): return json.loads(p.read_text(encoding='utf-8-sig'))
def write(p,v): p.write_text(json.dumps(v,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()

def prepare():
    WORK.mkdir(parents=True,exist_ok=True)
    assert not (WORK/'before.json').exists(),'Preserve the frozen pre-application snapshot'
    keys,en,ja,tables=inventory();usage=read(ROOT/'Reviews/localization-conservative-20261210/held-usage-classification.json')['keys']
    book=load_workbook(FORM,read_only=True,data_only=True); rows=[]
    for r in book.active.iter_rows(min_row=5,values_only=True):
        number,language,meaning,before,context,answer,proposal,note,key,code=r
        assert tables[code][key]==before,(code,key,'Translation changed after form creation')
        assert usage[key]['releaseReviewEligible'],(code,key,'Not a current release display')
        assert answer in ('そのままでOK','修正が必要'),(number,'Missing review answer')
        assert answer!='修正が必要' or proposal and proposal.strip(),number
        after=proposal if answer=='修正が必要' else before
        reason='表示用途・日本語の意味・既存用語と整合するため、入力された修正案を採用。' if proposal else '文脈上の意味が通るため、不要な言い換えをせず現行を維持。'
        if code=='zh-TW' and key=='laser_relay_hint':
            after='雷射的反射方向會隨身體輪廓的角度改變。'
            reason='入力はOKですが「就是」は輪郭角と反射角が等しいとの誤解を招きます。現行の日本語・英語、およびVector2.Reflectによる実装に合わせ、輪郭角によって反射方向が変わる説明へ修正。'
        assert sorted(FORMAT_RE.findall(before))==sorted(FORMAT_RE.findall(after)),(code,key,'Format arguments')
        assert before.count('\n')==after.count('\n'),(code,key,'Unexpected line-count change')
        rows.append(dict(number=number,language=language,code=code,key=key,japanese=ja[key],formMeaning=meaning,
            before=before,userAnswer=answer,userProposal=proposal,userNote=note,after=after,reason=reason,
            changed=after!=before,context=context,evidence=usage[key]['sourceReferences']))
    book.close()
    assert len(rows)==29 and len({(r['code'],r['key'])for r in rows})==29
    assert sum(r['changed']for r in rows)==23
    write(WORK/'before.json',{'formSha256':digest(FORM),'tables':tables})
    write(WORK/'decisions.json',rows)
    print('Prepared 29 decisions: 22 supplied corrections, 1 additional clarification, 6 unchanged.')

def reverse():
    import ctranslate2
    import sentencepiece as spm
    from CompleteLocalizationTables import MODEL_DIR,TARGETS
    rows=read(WORK/'decisions.json')
    tokenizer=spm.SentencePieceProcessor(model_file=str(MODEL_DIR/'sentencepiece.bpe.model'))
    translator=ctranslate2.Translator(str(MODEL_DIR),device='cpu',compute_type='int8',intra_threads=6)
    inputs=list(dict.fromkeys((r['code'],r[field])for r in rows for field in ('before','after')))
    tokens=[[TARGETS[code]]+tokenizer.encode_as_pieces(value)+['</s>']for code,value in inputs]
    translated=translator.translate_batch(tokens,target_prefix=[['eng_Latn']for _ in inputs],beam_size=3,max_decoding_length=180,max_batch_size=16)
    evidence=[]
    for (code,value),result in zip(inputs,translated):
        evidence.append({'code':code,'text':value,'backEnglish':tokenizer.decode_pieces([p for p in result.hypotheses[0]if p not in ('eng_Latn','</s>')])})
    write(WORK/'independent-back-translation.json',evidence)
    for row in rows:
        print(json.dumps({'no':row['number'],'code':row['code'],'key':row['key'],
            'beforeBack':next(e['backEnglish']for e in evidence if e['code']==row['code']and e['text']==row['before']),
            'afterBack':next(e['backEnglish']for e in evidence if e['code']==row['code']and e['text']==row['after'])},ensure_ascii=False))

def apply():
    before=read(WORK/'before.json'); rows=read(WORK/'decisions.json')
    for row in rows:
        if row['number'] in REASONS:row['reason']=REASONS[row['number']]
    assert digest(FORM)==before['formSha256'],'Input workbook changed during review'
    assert (WORK/'independent-back-translation.json').exists(),'Inspect supporting independent evidence before applying'
    keys,en,ja,current=inventory()
    expected={(r['code'],r['key']):r['after']for r in rows if r['changed']}
    for code,table in current.items():
        for key,value in table.items():
            assert value in (before['tables'][code][key],expected.get((code,key),before['tables'][code][key])),(code,key,'Concurrent unrelated change')
    patches={}
    for row in rows:
        if row['changed']:patches.setdefault(row['code'],{})[row['key']]=row['after']
    for code,patch in patches.items():
        path=ROOT/f'Assets/Resources/Localization/{code}.json'; data=read(path)
        entries={e['key']:e for e in data['entries']}
        for key,value in patch.items():entries[key]['value']=value
        write(path,data)
    for name in ('reviewed-overrides.json','release-overrides.json'):
        path=REVIEW/name; data=read(path)
        for code,patch in patches.items():data[code].update(patch)
        write(path,data)
    write(REVIEW/'overrides-workbook-20261210.json',patches)
    _,_,_,after=inventory()
    differences={(c,k)for c,table in after.items()for k,v in table.items()if v!=before['tables'][c][k]}
    assert differences==set(expected),('Unexpected changes',differences^set(expected))
    issues=inspect(after,en,keys);assert not issues,issues
    assert digest(FORM)==before['formSha256']
    report={'form':str(FORM.relative_to(ROOT)),'formSha256':before['formSha256'],'inputWorkbookUnchanged':True,
        'reviewedRows':29,'appliedUserProposals':22,'additionalCorrections':1,'unchangedRows':6,'changedValues':23,
        'unrelatedValuesChanged':0,'editorOrUnusedValuesChanged':0,'formatOrRuntimeContractIssues':issues,
        'independentMethod':'Local NLLB back-translation attempted as supporting evidence. Several short/uppercase labels produced unusable or hallucinated output; these outputs are not accepted as semantic verification. Decisions use context, terminology, grammar, implementation and dictionary checks.',
        'dictionaryChecks':{
            'el/stage_goal_label':'https://www.greek-language.gr/greekLang/modern_greek/tools/lexica/search.html?lq=%CF%84%CE%AD%CF%81%CE%BC%CE%B1',
            'fi/option_reset_confirm':'https://fi.wiktionary.org/wiki/nollata',
            'tr/stage_goal_label':'https://tureng.com/en/turkish-english/biti%C5%9F'},
        'rows':rows}
    write(WORK/'verification.json',report)
    # Keep one readable result sheet. Original reviewer answers remain untouched.
    book=Workbook();ws=book.active;ws.title='確認結果_29件'
    ws.append(['翻訳回答の確認結果：23件修正／6件維持'])
    ws.append(['入力済みExcelは変更していません。F列＝採用訳、G〜H列＝確認結果。No.29は入力のOK判定から変更しました。'])
    ws.append(['逆翻訳の短文誤出力は採否の根拠にせず、表示用途・既存用語・実装を優先。ネイティブ校閲の保証ではありません。'])
    ws.append(['No.','言語','日本語（現行の意味）','確認前の訳','入力された修正案','採用訳','結果','確認理由','文言ID','言語コード'])
    for row in rows:
        result='現行維持'if not row['changed']else '追加修正（OK判定を調整）'if row['userAnswer']=='そのままでOK'else '修正案を採用'
        ws.append([row['number'],row['language'],row['japanese'],row['before'],row['userProposal'],row['after'],result,row['reason'],row['key'],row['code']])
    for i,width in enumerate([6,20,44,48,48,48,26,70,38,15],1):ws.column_dimensions[chr(64+i)].width=width
    ws.column_dimensions['I'].hidden=True;ws.column_dimensions['J'].hidden=True
    for row in ws:
        for cell in row:
            cell.font=Font(name='Yu Gothic UI',size=11,color='243745');cell.alignment=Alignment(wrap_text=True,vertical='top')
            if isinstance(cell.value,str):cell.data_type='s'
    for i in range(1,4):ws.merge_cells(start_row=i,start_column=1,end_row=i,end_column=8);ws.row_dimensions[i].height=34
    ws['A1'].font=Font(name='Yu Gothic UI',size=16,bold=True,color='243745')
    for cell in ws[4]:cell.fill=PatternFill('solid',fgColor='254D61');cell.font=Font(name='Yu Gothic UI',bold=True,color='FFFFFF')
    for i,row in enumerate(rows,5):
        ws.row_dimensions[i].height=120
        for cell in ws[i][5:8]:cell.fill=PatternFill('solid',fgColor='FFF2B2'if row['number']==29 else 'EAF2DD'if row['changed']else 'F1F4F5')
    ws.freeze_panes='F5';ws.auto_filter.ref='A4:H33';ws.sheet_view.zoomScale=70
    book.save(OUTPUT)
    print(json.dumps({k:v for k,v in report.items()if k!='rows'},ensure_ascii=False,indent=2))
    print(OUTPUT)

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('mode',choices=['prepare','reverse','apply']);args=parser.parse_args()
    globals()[args.mode]()

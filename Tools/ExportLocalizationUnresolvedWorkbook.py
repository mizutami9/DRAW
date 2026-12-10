"""Export retained candidates and separately unfinished additional AI reviews."""
import collections,json,math
from pathlib import Path
from openpyxl import Workbook,load_workbook
from openpyxl.styles import Alignment,Font,PatternFill
from openpyxl.worksheet.table import Table,TableStyleInfo
from openpyxl.utils import get_column_letter

ROOT=Path(__file__).resolve().parents[1]
REPORT=ROOT/'Reviews/localization-conservative-20261210'
WORK=ROOT/'.tmp/locale-conservative-20261210'
OUTPUT=ROOT/'Research/Localization_Review/NICO_DRAW_Localization_Usage_Checked_2026-12-10.xlsx'
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))

def reason_ja(row):
    text=row['reason']
    if text.startswith('Independent challenge'):
        return '追加の独立再審査で修正案が却下、または誤訳と確定できなかったため、現状を保持。'
    if text.startswith('Greek hovering'):
        return 'ギリシャ語の浮遊・飛行・滑空の語義に重なりがあり、意味の逆転と断定できないため保持。'
    if text.startswith('Moving/relocating'):
        return '移動中の短い状態表示として成立する可能性があり、好みの言い換えだけでは修正しない。'
    if text.startswith('Current wording'):
        return '現状の訳にも文脈上成立する解釈があり、修正必須の誤訳と確定できないため保持。'
    return 'エディタ専用の可能性、妥当な技術用語・ジャンル表現、または根拠不足のため保持。個別根拠を併記。'

def main():
    decisions=read(REPORT/'adjudication.json');baseline=read(WORK/'before.json')['tables']
    held=decisions['unchanged'];approved=decisions['approved']
    usage_report=read(REPORT/'held-usage-classification.json');usage=usage_report['keys']
    usage_counts=usage_report['countsByTranslation']
    assert len(held)==101 and len(approved)==385
    reports={a:read(WORK/f'reviewer-{a}.json')for a in 'abc'}
    findings={(r['language'],r['key']):(a,r)for a,report in reports.items()for r in report['findings']}
    cross={r['id']:r for r in read(WORK/'cross-result-a.json')['decisions']}
    pending=[(a,r)for a in 'ac'for r in reports[a]['findings']]
    held_ids={(r['language'],r['key'])for r in held}
    approved_by_id={(r['language'],r['key']):r for r in approved}
    assert len(pending)==260 and sum((r['language'],r['key'])in held_ids for _,r in pending)==68
    languages=read(ROOT/'Assets/Resources/Localization/languages.json')['entries']
    language_names={r['code']:r['nativeName']for r in languages}
    wb=Workbook();overview=wb.active;overview.title='概要'
    def sheet(name,headers,rows,widths,table_name):
        ws=wb.create_sheet(name);ws.append(headers)
        for row in rows:ws.append(row)
        ws.freeze_panes='D2';ws.sheet_view.zoomScale=85
        for col,width in enumerate(widths,1):ws.column_dimensions[get_column_letter(col)].width=width
        for row in ws:
            for cell in row:
                cell.font=Font(name='Yu Gothic UI',size=11,color='233745')
                cell.alignment=Alignment(vertical='top',wrap_text=True)
                if isinstance(cell.value,str):cell.data_type='s'
        for cell in ws[1]:
            cell.fill=PatternFill('solid',fgColor='254D61');cell.font=Font(name='Yu Gothic UI',size=11,color='FFFFFF',bold=True)
        ws.row_dimensions[1].height=34
        for i in range(2,ws.max_row+1):
            lines=max(len(str(ws.cell(i,c).value or ''))/max(10,widths[c-1]) for c in range(1,len(headers)+1))
            ws.row_dimensions[i].height=min(160,max(56,20*math.ceil(lines)))
        if rows:
            table=Table(displayName=table_name,ref=f'A1:{get_column_letter(len(headers))}{ws.max_row}')
            table.tableStyleInfo=TableStyleInfo(name='TableStyleMedium2',showRowStripes=True)
            ws.add_table(table)
        ws.print_options.horizontalCentered=True
        ws.sheet_properties.pageSetUpPr.fitToPage=True
        ws.page_setup.orientation='landscape';ws.page_setup.paperSize=ws.PAPERSIZE_A3
        ws.page_setup.fitToWidth=1;ws.page_setup.fitToHeight=0;ws.print_title_rows='1:1'
        return ws
    rows=[]
    for number,row in enumerate(sorted(held,key=lambda r:(r['language'],r['key'])),1):
        code,key=row['language'],row['key'];author,finding=findings[code,key]
        secondary=cross.get(code+'/'+key)if author=='b'else None
        references=finding.get('usage',[])
        if isinstance(references,str):references=[references]
        if finding.get('reference'):references=[*references,finding['reference']]
        current_usage=usage[key]
        references.extend(f"{r['file']}:{r['line']}"for r in current_usage['sourceReferences'])
        references.extend(current_usage['additionalReferences'])
        rows.append([number,code,language_names[code],key,baseline['ja'][key],baseline['en'][key],
            row['before'],row['proposed'],reason_ja(row),row['reason'],finding.get('evidence',''),
            '\n'.join(references),secondary['verdict']if secondary else '追加AI相互レビュー未実施',
            secondary['reason']if secondary else '一次AIレビューと主担当の確認は実施済み。追加AI同士の相互レビューは利用上限で未完了。',
            current_usage['category'],current_usage['detail']])
    headers=['No.','言語コード','言語名','文言ID','日本語原文','英語原文','現在の訳（保持）',
        '採用していない修正候補','保留理由（日本語要約）','保留理由（原文）','一次指摘の根拠','使用箇所・参照',
        '追加AI再審査の判定','追加AI再審査の理由・状況','現行使用状況の分類','現行の表示・利用確認']
    widths=[8,13,21,36,48,48,57,57,58,65,65,60,28,65,32,75]
    active_rows=[r for r in rows if usage[r[3]]['releaseReviewEligible']]
    excluded_rows=[r for r in rows if not usage[r[3]]['releaseReviewEligible']]
    sheet('現行再確認候補_29件',headers,active_rows,widths,'ActiveReviewCandidates')
    sheet('対象外_72件',headers,excluded_rows,widths,'ExcludedFromReleaseReview')
    sheet('候補原簿_101件',headers,rows,widths,'RetainedCandidates')
    pending_rows=[]
    for number,(author,row)in enumerate(sorted(pending,key=lambda p:(p[1]['language'],p[1]['key'])),1):
        code,key=row['language'],row['key'];applied=approved_by_id.get((code,key))
        current=applied['after']if applied else row['current']
        pending_rows.append([number,code,language_names[code],key,baseline['ja'][key],baseline['en'][key],
            row['current'],current,row['proposed'],'修正済み（一次AI＋主担当で確認）'if applied else '変更保留・現状維持',
            'あり'if(code,key)in held_ids else 'なし','locale_blind_'+author,
            '追加のAI相互レビューのみ未実施。翻訳が未確認・誤訳確定という意味ではない。',row.get('evidence',''),
            (usage[key]['category']+'：'+usage[key]['detail'])if key in usage else '保留101件以外のID。今回の現行使用状況の再分類対象外。'])
    sheet('追加AI未完了_260件',['No.','言語コード','言語名','文言ID','日本語原文','英語原文','修正前の訳',
        '現在の訳','一次AIの修正候補','現時点の判断','保留101件との重複','一次レビュー担当','未完了の範囲','一次指摘の根拠','現行の表示・利用確認'],
        pending_rows,[8,13,21,36,48,48,57,57,57,44,23,25,65,65,75],'AdditionalReviewPending')
    held_counts=collections.Counter(r['language']for r in held)
    pending_counts=collections.Counter(r['language']for _,r in pending)
    overlap_counts=collections.Counter(r['language']for _,r in pending if(r['language'],r['key'])in held_ids)
    active_counts=collections.Counter(r[1]for r in active_rows)
    excluded_counts=collections.Counter(r[1]for r in excluded_rows)
    summary_rows=[[r['code'],r['nativeName'],held_counts[r['code']],active_counts[r['code']],excluded_counts[r['code']],pending_counts[r['code']],overlap_counts[r['code']]]for r in languages]
    sheet('言語別集計',['言語コード','言語名','辞書上の候補原簿','現行再確認候補','未使用等の対象外','追加AI相互レビュー未完了','原簿との重複'],summary_rows,
        [18,28,24,24,24,35,25],'LanguageCounts')
    controls=read(REPORT/'preserve-controls.json')
    sheet('保持確認_12例',['言語コード','言語名','文言ID','保持した正しい訳','日本語原文','英語原文','状態'],
        [[r['language'],language_names[r['language']],r['key'],r['current'],r['japanese'],r['english'],'誤検知を確認・変更せず保持']for r in controls],
        [16,24,36,55,45,45,45],'ValidPolysemyControls')
    overview_rows=[['項目','内容'],['基準日','2026-12-10'],['現行の再確認候補',len(active_rows)],
        ['候補の意味','現行の画面に表示するコード経路がある29件。誤訳確定ではない。接続エラー・観戦・途中状態など、今回の画像では未再現の条件分岐を含む。'],
        ['未使用',usage_counts['未使用']],['旧表示・非表示',usage_counts['旧表示・非表示']],
        ['エディタ専用',usage_counts['エディタ専用']],['今回の対象外合計',len(excluded_rows)],
        ['前回の辞書上の候補原簿',101],
        ['前回報告の訂正','101件のうち72件は現行画面の翻訳確認対象外だった。辞書上の候補を、使用状況を確認せず未確定の件数として報告した点を訂正。'],
        ['残っていた理由','UIの廃止・置換時に翻訳辞書と旧表示コードを整理しなかったため。従来の監査もID名中心の判定で、未使用を除外できていなかった。'],
        ['柱サバイバルの履歴','2026-08-28のcommit 46a6cddaでモニターの見出し表示を削除。辞書は2026-08-17のcommit 1d401aedから残っていた。'],
        ['調査範囲','前回の保留101件（42 ID）を全件分類。全翻訳辞書に残る未使用IDの総数ではない。'],
        ['判定方法','コード・シーン・Prefab・ステージデータ・日本語撮影画像を照合。動的ID組立を確認し、単純な検索漏れや未撮影だけで未使用と判定しない。'],
        ['修正済み',385],['追加AI相互レビュー未完了',260],
        ['未完了260件の内訳','修正済み192件＋変更保留68件。一次AIレビューと主担当の確認は実施済みで、追加AI同士の再確認のみ利用上限で未実施。'],
        ['集計上の注意','保留101件と追加AI未完了260件は68件重複するため、単純に合算しない。未完了260件を未確定の誤訳件数と解釈しない。'],
        ['正しい多義語の保持確認',12],['ゲームエディタ系','翻訳修正の対象外。保留一覧に残る対象外候補も新たに修正していない。'],
        ['候補の扱い','「採用していない修正候補」は提案であり、正解と確定した訳ではない。そのまま貼り付けない。'],
        ['確認済み範囲','31言語・22,103文言の読み込み、UI 1,178枚、モニター2,356枚。誤訳ゼロの保証ではない。'],
        ['ゲームへの変更','このExcel作成ではゲームの文言やコードを変更していない。'],
        ['元の判定記録',str(REPORT/'adjudication.json')],['レビュー一覧',str(REPORT/'index.html')]]
    for row in overview_rows:overview.append(row)
    overview.column_dimensions['A'].width=36;overview.column_dimensions['B'].width=115
    overview.freeze_panes='B2';overview.sheet_view.zoomScale=90
    for row in overview:
        for cell in row:
            cell.font=Font(name='Yu Gothic UI',size=12,color='233745');cell.alignment=Alignment(wrap_text=True,vertical='top')
            if isinstance(cell.value,str):cell.data_type='s'
        overview.row_dimensions[row[0].row].height=62 if len(str(row[1].value))>75 else 34
    for cell in overview[1]:cell.fill=PatternFill('solid',fgColor='254D61');cell.font=Font(name='Yu Gothic UI',color='FFFFFF',bold=True,size=12)
    OUTPUT.parent.mkdir(parents=True,exist_ok=True);wb.save(OUTPUT)
    check=load_workbook(OUTPUT,read_only=True,data_only=False)
    assert check['現行再確認候補_29件'].max_row==30
    assert check['対象外_72件'].max_row==73
    assert check['候補原簿_101件'].max_row==102
    assert check['追加AI未完了_260件'].max_row==261
    assert check['保持確認_12例'].max_row==13
    assert sum(r[2]for r in check['言語別集計'].iter_rows(min_row=2,values_only=True))==101
    assert sum(r[3]for r in check['言語別集計'].iter_rows(min_row=2,values_only=True))==29
    assert sum(r[4]for r in check['言語別集計'].iter_rows(min_row=2,values_only=True))==72
    assert all(cell.data_type!='f'for ws in check for row in ws for cell in row)
    assert len({(r[1],r[3])for r in check['候補原簿_101件'].iter_rows(min_row=2,values_only=True)})==101
    assert all(usage[r[3]]['releaseReviewEligible']for r in check['現行再確認候補_29件'].iter_rows(min_row=2,values_only=True))
    assert all(not usage[r[3]]['releaseReviewEligible']for r in check['対象外_72件'].iter_rows(min_row=2,values_only=True))
    check.close();print(OUTPUT);print('Verified: 29 current review candidates; 72 excluded; 101 archived candidates; 260 additional reviews pending.')
if __name__=='__main__':main()

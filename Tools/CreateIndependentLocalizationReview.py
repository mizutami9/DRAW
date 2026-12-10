"""Create the auditable language-by-language record for the independent review."""
import collections,csv,json
from pathlib import Path
from openpyxl import Workbook
from openpyxl.styles import Font,PatternFill,Alignment
from AuditLocalizationMeaning import ROOT,WORK,inventory

def note(key,signals):
 if key.startswith('ready_room_game_'):return '開始前説明を実際の攻略・クリア条件と照合'
 if 'save'in key or 'preset'in key:return '保存・適用・上書きの役割と実際のボタン名を照合'
 if key.startswith('option_reset_progress'):return 'クリア記録のみリセットし、設定・描画を保持する意味を確認'
 if key in ('multi_private','multi_room_button'):return '招待用の非公開ルーム。民営企業の意味ではない'
 if 'clear'in key:return 'ゲーム達成と、描画の消去を区別して確認'
 if key.startswith(('ability_','species_'))or key.endswith(('_leg','_arm','_wing')):return '種族・部位・能力の用途を確認'
 if 'literal_number_difference'in signals:return '数字と自然言語表記、入力キー、埋め込み値を確認'
 if signals:return 'UIの用途と原文を照合。低スコア・逆翻訳だけでは誤訳と判定しない'
 return '独立した意味比較・構造検査の対象'

def main():
 keys,en,ja,tables=inventory();audit=json.loads((WORK/'audit.json').read_text(encoding='utf-8'))
 records={(r['language'],r['key']):r for r in audit}
 before={(r['language'],r['key']):r['translation']for r in json.loads((WORK/'before-direct-audit.json').read_text(encoding='utf-8'))}
 changes=json.loads((WORK/'changes.json').read_text(encoding='utf-8'));lexical=json.loads((WORK/'lexical-audit.json').read_text(encoding='utf-8'))
 assert len(records)==len(keys)*len(tables)
 workbook=Workbook();summary=workbook.active;summary.title='概要'
 for row in [
  ['検査','全言語の独立した意味点検'],['対応言語',len(tables)],['対象ID',len(keys)],['全件意味比較',len(records)],
  ['修正・表記整理',len(changes)],['修正前データで検出できた既知の問題',lexical['baselineDetected']],
  ['修正後の既知誤訳・ボタン不一致',len(lexical['currentIssues'])],
  ['注意','自動検出候補は誤訳確定ではない。全言語の母語話者による校閲ではない。'],
  ['対象外','ゲームエディタ・デバッグ専用文言'],['検査環境','別モデルの意味比較と逆翻訳はローカル実行'],
  ['言語','ID数','修正・整理数','モデルの検出候補数（誤訳数ではない）']]:summary.append(row)
 decisions=[]
 for code,table in tables.items():
  sheet=workbook.create_sheet(code);sheet.append(['ID','日本語原文','英語原文','変更前','現在','ローカル逆翻訳','意味比較','逆翻訳比較','モデル候補','確認記録','備考'])
  changed=flagged=0
  for key in keys:
   r=records[code,key];assert r['translation']==table[key],('Stale semantic audit',code,key)
   assert r['english']==en[key]and r['japanese']==ja[key],('Stale source',code,key)
   edited=before[code,key]!=table[key];signals=r['signals'];changed+=edited;flagged+=bool(signals)
   status='修正・再点検'if edited else '文脈照合・変更不要'if signals else '検査対象・候補なし'
   reason=note(key,signals)
   sheet.append([key,ja[key],en[key],before[code,key],table[key],r['back'],r['similarity'],r['backSimilarity'],' / '.join(signals),status,reason])
   if edited:
    for cell in sheet[sheet.max_row]:cell.fill=PatternFill('solid',fgColor='E7F1DA')
   elif signals:
    for cell in sheet[sheet.max_row]:cell.fill=PatternFill('solid',fgColor='FFF1CD')
   decisions.append({'language':code,'key':key,'status':status,'note':reason,'signals':signals})
  summary.append([code,len(keys),changed,flagged]);sheet.freeze_panes='E2';sheet.auto_filter.ref=sheet.dimensions
  for col,width in zip('ABCDEFGHIJK',[44,55,65,65,65,65,14,14,38,25,65]):sheet.column_dimensions[col].width=width
  for row in sheet.iter_rows():
   for cell in row:cell.alignment=Alignment(vertical='top',wrap_text=True)
  for cell in sheet[1]:cell.font=Font(bold=True,color='FFFFFF');cell.fill=PatternFill('solid',fgColor='467547')
 summary.column_dimensions['A'].width=52;summary.column_dimensions['B'].width=100;summary.column_dimensions['C'].width=20;summary.column_dimensions['D'].width=48
 output=ROOT/'Research/Localization_Review/NICO_DRAW_Independent_Localization_Audit_2026-12-09.xlsx';output.parent.mkdir(exist_ok=True,parents=True);workbook.save(output)
 (WORK/'review-decisions.json').write_text(json.dumps(decisions,ensure_ascii=False,indent=2),encoding='utf-8')
 print('Review workbook:',output)

if __name__=='__main__':main()

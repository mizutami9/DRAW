"""Inspectable per-language workbook; model candidates stay visibly unresolved."""
import collections,json
from pathlib import Path
from openpyxl import Workbook
from openpyxl.styles import Font,PatternFill,Alignment
from AuditLocalizationMeaning import ROOT

WORK=ROOT/'.tmp/locale-roundtrip-20261209'
records=json.loads((WORK/'audit.json').read_text(encoding='utf-8'))
before=json.loads((WORK/'before-snapshot.json').read_text(encoding='utf-8'))['tables']
changes={(r['language'],r['key']):r for r in json.loads((WORK/'changes.json').read_text(encoding='utf-8'))}
assert len(records)==22103 and len({r['language']for r in records})==31
wb=Workbook();summary=wb.active;summary.title='Summary'
summary.append(['Language','Player IDs','Changed or clarified','Model candidates (not confirmed NG)','Native proofreading'])
for code in dict.fromkeys(r['language']for r in records):
 rows=[r for r in records if r['language']==code]
 summary.append([code,len(rows),sum((code,r['key'])in changes for r in rows),sum(bool(r['signals'])for r in rows),'Not performed'])
 sheet=wb.create_sheet(code)
 sheet.append(['ID','English reference','Japanese reference','Before this review','Current text','English round-trip (Japanese for en)',
    'Direct semantic score','Round-trip score','Automatic signals (not verdicts)','Action / limitation'])
 for r in rows:
  status='Context checked; corrected/clarified' if (code,r['key'])in changes else 'Automatic checks completed; not native certified'
  if r['signals']:status+='; model candidate retained for review'
  sheet.append([r['key'],r['english'],r['japanese'],before[code][r['key']],r['text'],r['back'],r['directSimilarity'],r['roundTripSimilarity'],', '.join(r['signals']),status])
  if (code,r['key'])in changes:
   for cell in sheet[sheet.max_row]:cell.fill=PatternFill('solid',fgColor='E2EFDA')
  elif r['signals']:
   for cell in sheet[sheet.max_row]:cell.fill=PatternFill('solid',fgColor='FFF2CC')
 sheet.freeze_panes='B2';sheet.auto_filter.ref=sheet.dimensions
 for col,width in zip('ABCDEFGHIJ',[44,65,52,65,65,65,14,14,40,70]):sheet.column_dimensions[col].width=width
 for row in sheet:
  for cell in row:cell.alignment=Alignment(vertical='top',wrap_text=True)
 for cell in sheet[1]:cell.font=Font(bold=True,color='FFFFFF');cell.fill=PatternFill('solid',fgColor='365F70')
summary.append([])
summary.append(['Scope','Game editor and debug-only IDs excluded. English intentional art labels retained.'])
summary.append(['Methods','All-ID local round-trip, independent multilingual similarity, runtime load/format contracts, contextual review, Unity capture.'])
summary.append(['Limits','No guarantee of zero linguistic errors. Native proofreading of all 31 languages has not been performed.'])
summary.freeze_panes='A2'
for col,width in zip('ABCDE',[24,75,30,48,30]):summary.column_dimensions[col].width=width
for cell in summary[1]:cell.font=Font(bold=True)
output=ROOT/'Research/Localization_Review/NICO_DRAW_Localization_Recheck_2026-12-09.xlsx'
output.parent.mkdir(parents=True,exist_ok=True);wb.save(output)
print(output)

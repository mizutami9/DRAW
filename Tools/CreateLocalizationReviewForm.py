"""Create a separate one-sheet input form; never overwrite existing reviewer input."""
from pathlib import Path
from openpyxl import Workbook,load_workbook
from openpyxl.styles import Alignment,Font,PatternFill
from openpyxl.worksheet.datavalidation import DataValidation
from openpyxl.worksheet.table import Table,TableStyleInfo

ROOT=Path(__file__).resolve().parents[1]
DIRECTORY=ROOT/'Research/Localization_Review'
SOURCE=DIRECTORY/'NICO_DRAW_Localization_Usage_Checked_2026-12-10.xlsx'
DESTINATION=DIRECTORY/'NICO_DRAW_Localization_Review_Form_2026-12-10.xlsx'
def main():
    if DESTINATION.exists():raise FileExistsError('Review form already exists; preserve reviewer input: '+str(DESTINATION))
    original=load_workbook(SOURCE,read_only=True,data_only=False)
    source=list(original['現行再確認候補_29件'].iter_rows(min_row=2,values_only=True))
    assert len(source)==29
    wb=Workbook();ws=wb.active;ws.title='ここだけ確認_29件'
    ws.merge_cells('A1:H1');ws['A1']='翻訳の確認：黄色いF〜H列だけ入力してください（29件）'
    ws.merge_cells('A2:H2');ws['A2']='C＝日本語の意味、D＝現在の訳、E＝表示箇所。Fで判定し、「修正が必要」のときだけGに正しい訳を入力。'
    ws.merge_cells('A3:H3');ws['A3']='分からないものはFで「判断できない」を選ぶだけで大丈夫です。候補であり、誤訳が確定している29件ではありません。'
    headers=['No.','言語','日本語（意味の基準）','現在の訳','出る画面・条件','判定【入力】','修正案【修正時だけ入力】','補足【任意】','文言ID','言語コード']
    ws.append(headers)
    for number,row in enumerate(source,1):
        ws.append([number,row[2],row[4],row[6],row[15],None,None,None,row[3],row[1]])
    widths=[7,20,43,48,58,23,48,42,38,15]
    for index,width in enumerate(widths,1):ws.column_dimensions[chr(64+index)].width=width
    ws.column_dimensions['I'].hidden=True;ws.column_dimensions['J'].hidden=True
    for row in ws:
        for cell in row:
            cell.font=Font(name='Yu Gothic UI',size=11,color='243745')
            cell.alignment=Alignment(wrap_text=True,vertical='top')
            if isinstance(cell.value,str):cell.data_type='s'
    for cell in ws[4]:
        cell.fill=PatternFill('solid',fgColor='254D61');cell.font=Font(name='Yu Gothic UI',bold=True,color='FFFFFF',size=11)
    for row in ws.iter_rows(min_row=5):
        ws.row_dimensions[row[0].row].height=108
        for cell in row[:5]:cell.fill=PatternFill('solid',fgColor='F1F4F5')
        for cell in row[5:8]:cell.fill=PatternFill('solid',fgColor='FFF2B2')
    ws['A1'].font=Font(name='Yu Gothic UI',bold=True,size=16,color='243745')
    ws.row_dimensions[1].height=34;ws.row_dimensions[2].height=32
    ws.row_dimensions[3].height=32;ws.row_dimensions[4].height=34
    validation=DataValidation(type='list',formula1='"そのままでOK,修正が必要,判断できない"',allow_blank=True)
    validation.showDropDown=False;validation.showErrorMessage=True
    validation.errorTitle='一覧から選んでください';validation.error='そのままでOK／修正が必要／判断できない、のいずれかを選びます。'
    validation.showInputMessage=True;validation.promptTitle='ここに判定を入力'
    validation.prompt='修正が必要な場合のみ、右のG列に正しい訳を入力してください。'
    ws.add_data_validation(validation);validation.add('F5:F33')
    ws.auto_filter.ref='A4:H33';ws.freeze_panes='F5';ws.sheet_view.zoomScale=75
    ws.print_title_rows='1:4';ws.sheet_properties.pageSetUpPr.fitToPage=True
    ws.page_setup.orientation='landscape';ws.page_setup.paperSize=ws.PAPERSIZE_A3
    ws.page_setup.fitToWidth=1;ws.page_setup.fitToHeight=0
    wb.save(DESTINATION);original.close()
    check=load_workbook(DESTINATION)
    assert len(check.sheetnames)==1 and check.active.max_row==33
    assert check.active['F5'].value is None and check.active['G5'].value is None
    assert len(check.active.data_validations.dataValidation)==1
    assert len({(r[9],r[8])for r in check.active.iter_rows(min_row=5,values_only=True)})==29
    check.close();print(DESTINATION)
if __name__=='__main__':main()

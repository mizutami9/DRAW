"""Semantic-role regression guards, in addition to structural locale checks.

This is not native linguistic certification. It protects corrected UI meanings,
consistent terminology, input bindings and the observed mistranslation cases.
"""
import json
from pathlib import Path
from ValidateLocalizationTables import load_table, load_effective_english, load_effective_japanese, LOCALIZATION_DIR
from ReviewLocalizationRelease import player_key

root=Path(__file__).resolve().parents[1]
expected=json.loads((root/'Tools/LocalizationReview/reviewed-overrides.json').read_text(encoding='utf-8'))
release=json.loads((root/'Tools/LocalizationReview/release-overrides.json').read_text(encoding='utf-8'))
definitions=json.loads((LOCALIZATION_DIR/'languages.json').read_text(encoding='utf-8'))['entries']
bad=[];count=0
for definition in definitions:
    code=definition['code']
    table=load_effective_japanese() if code=='ja' else {e['key']:e['value'] for e in load_effective_english()} if code=='en' else load_table(definition['resourcePaths'])[0]
    for key,value in expected[code].items():
        count+=1
        if table.get(key)!=value:bad.append(f'{code}/{key}: corrected translation changed')
    for key,value in release[code].items():
        if table.get(key)!=value:bad.append(f'{code}/{key}: release translation changed without review')
    for keys in [('stage_select','menu_stage_select','menu_stage_select_confirm_yes','stage_clear_back','multi_stage_select'),
        ('cancel','draw_reset_confirm_no','option_reset_cancel','multi_leave_no'),
        ('multi_private','multi_room_button'),('draw_preset_register','option_register')]:
        if len({table[k] for k in keys})!=1:bad.append(f'{code}: inconsistent UI role {keys}')
    for key,value in table.items():
        if not player_key(key):continue
        if any(term in value for term in ['比利时','比利時','禁止酷刑公约','禁止酷刑公約','科宁语Name','科寧語Name']):bad.append(f'{code}/{key}: known mistranslation')
        if key.startswith(('ability_control_','gameplay_control_')) and '?' in value:bad.append(f'{code}/{key}: corrupted input label')
    if not table['gameplay_control_keyboard_switch'].startswith('Q:'):bad.append(f'{code}: Q binding translated')
    if code!='en' and table['title_menu_local']=='Local Play':bad.append(f'{code}: untranslated title')
    print(f'{code}: {len(expected[code])} corrected meanings, role consistency and controls checked')
assert not bad,'\n'.join(bad)
print(f'PLAYER LOCALIZATION PASSED: {count} corrected strings across {len(definitions)} languages')

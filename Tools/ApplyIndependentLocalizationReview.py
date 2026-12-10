"""Apply explicitly reviewed, context-aware player text from the second audit."""
import csv,json,re,zipfile
from pathlib import Path
from AuditLocalizationMeaning import inventory,WORK,ROOT
from ReviewLocalizationRelease import read_terms,player_key
from ValidateLocalizationTables import FORMAT_RE

REVIEW=ROOT/'Tools/LocalizationReview'
OBJECTIVES=dict(zip([
 'default','2_3','2_2','4_3','6_2','6_3','7_1','8_1','8_2','8_3','9_1','9_2','9_3','10_1','10_3','11_1','11_2','11_3','12_1','12_2','13_1','13_2','14_2','14_3','15_1','15_2','15_3'],
 ['prepare','run','fish','king','hurdles','aquarium','shape','pillars','blocks','magnets','missiles','falling_coins','grains','time_attack','bullets','goal','survive','bombs','boxes_coins','timed_coins','escort','ball_enemies','umbrella','laser','devil','stalker','dodge']))
OBJECTIVES['12_3']='timed_coins';OBJECTIVES['14_1']='survive'

def rows(name):
 with (REVIEW/name).open(encoding='utf-8',newline='')as stream:return {r['code']:r for r in csv.DictReader(stream,delimiter='|')}

def main():
 keys,en,ja,tables=inventory();objectives=rows('objectives-independent.tsv');context=rows('context-independent.tsv');paths=rows('paths-independent.tsv');devices=rows('device-independent.tsv');states=rows('states-independent.tsv');network_states=rows('network-states-independent.tsv')
 required=rows('required-parts-independent.tsv')
 clear_context=rows('clear-context-independent.tsv')
 for code in ('ja','en','zh-CN','zh-TW'):
  if code not in objectives:
   objectives[code]={'code':code,**{column:tables[code]['ready_room_game_'+key]for key,column in OBJECTIVES.items()}}
 # Keep a full, static review table: do not silently bless the live dictionary.
 columns=list(next(iter(objectives.values())))
 with (REVIEW/'objectives-independent.tsv').open('w',encoding='utf-8',newline='')as stream:
  writer=csv.DictWriter(stream,fieldnames=columns,delimiter='|',lineterminator='\n');writer.writeheader();writer.writerows(objectives[c]for c in tables)
 assert set(context)==set(tables)==set(objectives)==set(paths)==set(devices)==set(states)==set(network_states)==set(required)==set(clear_context)
 terms=read_terms('ui-terms.tsv');controls=read_terms('controls.tsv');network=read_terms('network.tsv');progress=read_terms('progress.tsv');rules=read_terms('rules.tsv')
 extra=json.loads((REVIEW/'independent-extra.json').read_text(encoding='utf-8')) if (REVIEW/'independent-extra.json').exists() else {}
 output={};changes=[]
 crate_words=dict(zip(tables,['箱','Crates','Caisses','Casse','Kisten','Cajas','Cajas','Caixas','Caixas','Ящики','箱子','箱子','상자','الصناديق','Peti','Ящики','Kisten','Κιβώτια','Lådor','ลัง','Bedny','Kasser','Kasalar','Kasser','Ládák','Laatikot','Сандъци','Thùng','Skrzynie','Lăzi','Peti']))
 for code,table in tables.items():
  c=context[code];p=progress[code];v={'ready_room_game_'+k:objectives[code][col]for k,col in OBJECTIVES.items()}
  v.update({k:c[col]for k,col in {
   'title_draw_unavailable_local_coop':'title_notice','character_switch_redraw_zone_only':'redraw_only',
   'character_change_ready_room_only':'ready_only','online_left_lobby':'left_room','local_player_left':'player_left',
   'multi_default_room_name':'room_name','ice_race_failed':'team_time_over','block_breaker_blocks':'blocks_left',
   'survival_watch_floor':'safe_floor','grain_rain_retry':'grain_retry','escort_respawn_sub':'respawn',
   'ability_turtle_badge':'shell_ready','challenge_time_up':'time_up','mirror_brawl_failed':'time_up',
   'mirror_brawl_time_up':'time_up','pose_rooms_timeout':'time_up','ricochet_instruction':'ricochet_hint'}.items()})
  v['online_eos_left_lobby']='EOS · '+c['left_room']
  v['local_keyboard_released']=devices[code]['keyboard_released']
  v['msg_part_required']=required[code]['required']
  for key,column in {'clear':'erase','campaign_cleared':'completed_stages','title_menu_tagline':'tagline'}.items():v[key]=clear_context[code][column]
  for key,column in {'linked_shield_failed':'team_defeat','flying_boss_failed':'platforms_lost','side_boss_failed':'caught','jump_rope_clear_sub':'survivor'}.items():v[key]=states[code][column]
  v['drawn_escort_plan']=paths[code]['body'];v['escort_instruction']=paths[code]['boxes'];v['drawn_escort_final_plan']=paths[code]['snack']
  v['multi_matching']=network[code]['searching']+'…'
  if code=='en':v['draw_save_failed']='Could not save. Please press “'+terms[code]['done']+'” again.'
  elif code=='ms':v['draw_save_failed']='Gagal menyimpan. Sila tekan “'+terms[code]['done']+'” sekali lagi.'
  else:
   v['draw_save_failed'],count=re.subn(r'([«「“„‘”])[^«»「」“”„‘’]+([»」“”’])',lambda m:m[1]+terms[code]['done']+m[2],table['draw_save_failed'])
   assert count==1,(code,'Expected one quoted Done label')
  v['draw_gamepad_pointer_hint']=f"L: {controls[code]['move']}   RT / A / B: {terms[code]['pen']} / {controls[code]['select']}   LT: {terms[code]['eraser']}"
  v['value_coin_time_up']=c['time_up']+' · '+p['retry_in'].replace('{0}','5')
  v['slime_crate_progress']=p['round']+' {0}/3 · '+crate_words[code]+' {1}/{2} · '+p['remaining']+' {3}s'
  for key in ('jump_rope_clear_title','pillar_survival_clear','survival_clear_sub'):v[key]=rules[code]['all_clear']
  if code=='ja':
   v['slime_missile_title']='9-3 スライム・ミサイルケイブ';v['survival_floor_dropped']='安全な床に残ろう！'
   v['stage_clear_body']='ステージ {0} クリア！'
  v.update(extra.get(code,{}))
  for key,column in {'online_stage_select_opened':'opened','online_stage_select_closed':'closed','multi_host_only_start':'host_only','campaign_waiting_progress':'sync','ricochet_breaker_title':'reflect_title'}.items():v[key]=network_states[code][column]
  if code=='ms':
   for key in ('stage_clear_body_generic','stage_clear','tower_defense_clear','value_coin_clear','grain_rain_clear','linked_shield_clear'):v[key]='Selesai!'
   v.update(stage_clear_title='PERINGKAT SELESAI!',stage_clear_body='Peringkat {0} selesai!',stage_clear_all_done='Semua peringkat selesai!',status_clear='Selesai!  R: Cuba semula')
   v.update(option_reset_progress='Set semula kemajuan',option_reset_progress_title='Set semula kemajuan',
    option_reset_progress_confirm='Set semula rekod penyelesaian semua peringkat?\nKelantangan, bahasa, nama pemain dan lukisan akan dikekalkan.',
    option_reset_progress_done='Rekod penyelesaian peringkat telah diset semula.')
  if code=='zh-TW':
   for key,value in table.items():
    if not player_key(key):continue
    fixed=value
    for old,new in [('繪制','繪製'),('復制','複製'),('軀干','軀幹'),('游玩','遊玩'),('就緒后','就緒後'),('准備','準備')]:fixed=fixed.replace(old,new)
    if fixed!=value and key not in v:v[key]=fixed
  verified=REVIEW/'overrides-verified-20261210.json'
  if verified.exists():v.update(json.loads(verified.read_text(encoding='utf-8')).get(code,{}))
  for key,value in v.items():
   assert player_key(key) and key in en,(code,key)
   assert sorted(FORMAT_RE.findall(value))==sorted(FORMAT_RE.findall(en[key])),(code,key,value)
   if table[key]!=value:changes.append({'language':code,'key':key,'before':table[key],'after':value})
  output[code]=v
 for code,values in output.items():
  path=ROOT/f'Assets/Resources/Localization/{code}.json';data=json.loads(path.read_text(encoding='utf-8-sig'))
  index={e['key']:e for e in data['entries']}
  for key,value in values.items():
   if key in index:index[key]['value']=value
   else:data['entries'].append({'key':key,'value':value})
  path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 (REVIEW/'overrides-independent.json').write_text(json.dumps(output,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 for name in ('reviewed-overrides.json','release-overrides.json'):
  path=REVIEW/name;data=json.loads(path.read_text(encoding='utf-8'))
  for code,values in output.items():data[code].update(values)
  path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 (WORK/'last-pass-changes.json').write_text(json.dumps(changes,ensure_ascii=False,indent=2),encoding='utf-8')
 cumulative=[]
 baseline={(r['language'],r['key']):r['translation']for r in json.loads((WORK/'before-direct-audit.json').read_text(encoding='utf-8'))}
 for code,table in tables.items():
  for key in keys:
   value=output[code].get(key,table[key]);old=baseline[code,key]
   if old!=value:cumulative.append({'language':code,'key':key,'before':old,'after':value})
 (WORK/'changes.json').write_text(json.dumps(cumulative,ensure_ascii=False,indent=2),encoding='utf-8')
 print('Applied independently reviewed player-text changes:',len(changes))
 print('Total changed player text since review baseline:',len(cumulative))

if __name__=='__main__':main()

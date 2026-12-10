"""Rebuild player-facing translations, preserving reviewed terminology.

Only public UI strings are sent to the translation endpoint. Code, credentials,
player data and stage data are never transmitted. Machine output is a draft;
the curated files under LocalizationReview take precedence and are validated.
"""
from __future__ import annotations
import argparse, concurrent.futures, csv, hashlib, json, re, time
from pathlib import Path
import requests
from ValidateLocalizationTables import load_effective_english, load_effective_japanese, load_table, FORMAT_RE

ROOT=Path(__file__).resolve().parents[1]
LOCALES=ROOT/'Assets/Resources/Localization'
WORK=ROOT/'.tmp/locale-audit-20261209'
REVIEW=ROOT/'Tools/LocalizationReview'
EXCLUDED_PREFIXES=('stage_editor_','editor_','stage_category_','sfx_browser_',
    'trailer_','steam_header_','title_debug','stage_select_debug_','laser_relay_editor_')
EXCLUDED_KEYS={'debug_stage','stage_select_edit_off','stage_select_edit_on',
    'stage_select_help','stage_select_info','locked_stage','online_fake_initialized',
    'online_fake_stage_start','online_fake_random_ready','online_joined_fake_room',
    'online_local_test_player','multi_local_test_no_invite'}
ART_ENGLISH={'campaign_ending_thanks','boss_health','tower_defense_rank_up',
    'escort_friend_word_go','escort_friend_word_run','escort_friend_word_wait',
    'escort_friend_word_jump','escort_friend_word_move',
    'tower_ally_speech_get_ready','tower_ally_speech_wait','tower_ally_speech_run',
    'tower_ally_speech_ready','tower_ally_speech_together',
    'umbrella_friend_speech_nice_rain','umbrella_friend_speech_fools_get_wet',
    'umbrella_friend_speech_keep_close','umbrella_friend_speech_puddle_weather',
    'umbrella_friend_speech_dry_and_clever'}
JOIN_VERBS=dict(zip(('ja','en','fr','it','de','es','es-419','pt-BR','pt-PT','ru','zh-CN','zh-TW','ko','ar','id','uk','nl','el','sv','th','cs','da','tr','no','hu','fi','bg','vi','pl','ro','ms'),
    ('参加','Join','Participer','Partecipa','Beitreten','Unirse','Unirse','Entrar','Entrar','Присоединиться','加入','加入','참가','انضمام','Gabung','Приєднатись','Meedoen','Συμμετοχή','Gå med','เข้าร่วม','Připojit','Deltag','Katıl','Bli med','Csatlakozás','Liity','Влез','Tham gia','Dołącz','Alătură-te','Sertai')))
TOKENS=re.compile(r'\{[^{}]+\}|(?<![A-Za-z0-9_])(?:NICO DRAW|Steam|EOS|INK|BGM|SE|WASD|SPACE|ENTER|ESC|TAB|SHIFT|ALT|CTRL|CREATE|VIEW|SELECT|OPTIONS|START|MENU|BACKSPACE|CLICK|RT|LT|RB|LB|SQUARE|CROSS|TRIANGLE|[A-Z])(?![A-Za-z0-9_])')
MARKER=re.compile(r'[【\[［]\s*(\d{4})\s*[】\]］]')
TOKEN_MARKER=re.compile(r'(?:⟦|\[\[?)\s*(\d{5})\s*(?:⟧|\]\]?)')

def player_key(key):
    # Object names also appear in gameplay HUDs. Translate collectible names,
    # not the editor's entire object catalogue.
    if key.startswith('stage_object_'):return key.startswith('stage_object_collectible_')
    return key not in EXCLUDED_KEYS and not key.startswith(EXCLUDED_PREFIXES)

def tables():
    en={e['key']:e['value'] for e in load_effective_english()}
    ja=load_effective_japanese()
    defs=json.loads((LOCALES/'languages.json').read_text(encoding='utf-8-sig'))['entries']
    return en,ja,defs

def source_batches(en,ja):
    batches=[];batch=[];size=0
    for key,english in en.items():
        if not player_key(key) or key in ART_ENGLISH:continue
        source=english
        if batch and size+len(source)>1000:batches.append(batch);batch=[];size=0
        batch.append((key,source));size+=len(source)+15
    if batch:batches.append(batch)
    return batches

def translate_batch(code,batch):
    tokens={}
    def protect(match):
        # A is also an English article; SELECT is also an ordinary action.
        # Preserve these only in a binding position, not in game instructions.
        if match[0] in ('A','SELECT') and not re.match(r'\s*(?::|/|\+|$|TO\b)',match.string[match.end():]):
            return match[0].lower()
        token=str(10000+len(tokens));tokens[token]=match[0];return '⟦'+token+'⟧'
    query='\n'.join('【%04d】%s'%(i,TOKENS.sub(protect,text)) for i,(_,text) in enumerate(batch))
    legacy_digest=hashlib.sha256(('en\n'+code+'\n'+query).encode()).hexdigest()
    digest=hashlib.sha256(('en\n'+code+'\n'+json.dumps(batch,ensure_ascii=False)).encode()).hexdigest()
    path=WORK/'draft-cache'/code/(digest+'.json');path.parent.mkdir(parents=True,exist_ok=True)
    if path.exists():return json.loads(path.read_text(encoding='utf-8'))
    legacy=path.with_name(legacy_digest+'.json')
    if legacy.exists():
        cached=json.loads(legacy.read_text(encoding='utf-8'))
        if set(cached)=={k for k,_ in batch}:
            path.write_text(json.dumps(cached,ensure_ascii=False,indent=2),encoding='utf-8');return cached
    last=None
    for attempt in range(5):
        try:
            response=requests.get('https://translate.googleapis.com/translate_a/single',params={
                'client':'gtx','sl':'en','tl':code,'dt':'t','q':query},timeout=40)
            response.raise_for_status();result=''.join(x[0] or '' for x in response.json()[0])
            markers=list(MARKER.finditer(result))
            if [int(m[1]) for m in markers]!=list(range(len(batch))):raise ValueError('Changed record boundaries')
            values={}
            for i,((key,source),marker) in enumerate(zip(batch,markers)):
                value=result[marker.end():markers[i+1].start() if i+1<len(markers) else len(result)].strip()
                value=TOKEN_MARKER.sub(lambda m:tokens[m[1]],value)
                if not value or '⟦' in value:raise ValueError('Changed protected token')
                if sorted(FORMAT_RE.findall(value))!=sorted(FORMAT_RE.findall(source)):raise ValueError('Changed placeholders: '+key)
                values[key]=value
            path.write_text(json.dumps(values,ensure_ascii=False,indent=2),encoding='utf-8')
            time.sleep(.4)
            return values
        except requests.RequestException as error:
            last=error;time.sleep(min(30,2**attempt))
        except (ValueError,KeyError,TypeError) as error:
            last=error;break # A deterministic boundary change needs a smaller batch, not repeated requests.
    if len(batch)>1:
        mid=len(batch)//2
        return {**translate_batch(code,batch[:mid]),**translate_batch(code,batch[mid:])}
    with (WORK/'draft-unresolved.jsonl').open('a',encoding='utf-8') as log:
        log.write(json.dumps({'code':code,'key':batch[0][0],'error':str(last)},ensure_ascii=False)+'\n')
    print(f'NEEDS REVIEW: {code}/{batch[0][0]}: {last}',flush=True)
    return {batch[0][0]:batch[0][1]}

def fetch():
    en,ja,defs=tables();batches=source_batches(en,ja);WORK.mkdir(exist_ok=True)
    defs.sort(key=lambda d: (0 if d['code'] in ('zh-CN','zh-TW','ko','uk') else 1))
    for definition in defs:
        code=definition['code']
        if code in ('ja','en'):continue
        output=WORK/('draft-'+code+'.json')
        with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
            results=list(pool.map(lambda b:translate_batch(code,b),batches))
        values={key:value for result in results for key,value in result.items()}
        assert set(values)=={key for batch in batches for key,_ in batch},(code,'draft key mismatch')
        output.write_text(json.dumps(values,ensure_ascii=False,indent=2),encoding='utf-8')
        print(f'{code}: {len(values)} public strings drafted in {len(batches)} batches',flush=True)

def read_terms(name):
    with (REVIEW/name).open(encoding='utf-8',newline='') as stream:
        rows=list(csv.DictReader(stream,delimiter='|'))
    assert len(rows)==31 and all(None not in row for row in rows),name
    return {row['code']:row for row in rows}

def curated():
    terms=read_terms('ui-terms.tsv');parts=read_terms('body-parts.tsv');dialogs=read_terms('drawing-dialogs.tsv');controls=read_terms('controls.tsv')
    abilities=read_terms('abilities.tsv');gauges=read_terms('ability-labels.tsv')
    rules=read_terms('rules.tsv');network=read_terms('network.tsv');progress=read_terms('progress.tsv')
    cat_tabs=read_terms('cat-leg-tabs.tsv')
    cat_tabs=read_terms('cat-leg-tabs.tsv')
    result={}
    groups={
        'cancel':['cancel','draw_reset_confirm_no','option_reset_cancel','multi_leave_no'],
        'reset':['draw_reset_confirm_yes','option_reset_confirm'],
        'save':['draw_preset_register','option_register'],
        'apply':['draw_preset_apply'],
        'back':['draw_preset_back','draw_redo'],
        'stage':['stage_select','menu_stage_select','menu_stage_select_confirm_yes','stage_clear_back','multi_stage_select'],
        'private':['multi_private','multi_room_button'],'public':['multi_public'],
        'local':['title_menu_local'],'online':['title_menu_online'],
        'draw':['title_menu_draw'],'settings':['title_menu_settings','title_option'],
        'exit':['title_menu_exit','title_exit'],'presets':['draw_preset_button','draw_preset_sets_title'],
        'reset_all':['draw_reset_all'],'done':['draw_finish','option_complete','decide'],
        'pen':['pen'],'eraser':['eraser'],'undo':['undo','draw_undo_once'],
        'flip':['draw_flip_horizontal'],'clear_part':['draw_clear_part'],
        'ready':['multi_ready','stage_ready_label'],'wait':['multi_wait'],'host':['multi_host','online_player_host'],
        'menu':['menu']}
    dialog_keys={'reset_title':'draw_reset_confirm_title','reset_message':'draw_reset_confirm_message',
        'save_title':'draw_preset_save_confirm_title','save_message':'draw_preset_save_confirm_message',
        'overwrite_message':'draw_preset_overwrite_confirm_message','load_title':'draw_preset_load_confirm_title',
        'load_message':'draw_preset_load_confirm_message'}
    for code,t in terms.items():
        values={key:t[column] for column,keys in groups.items() for key in keys}
        values.update({k:v for k,v in parts[code].items() if k!='code'})
        values.update({k:v for k,v in cat_tabs[code].items() if k!='code'})
        values.update({k:v for k,v in cat_tabs[code].items() if k!='code'})
        for species in ('human','cat','bird','turtle','slime'):
            for prefix in ('species_','ability_card_'):values[prefix+species]=parts[code][species]
        values['slime_body']=parts[code]['slime']
        values['draw_ink']=parts[code]['ink']
        values['draw_preset_five_species']='   '.join(parts[code][s] for s in ('human','cat','bird','turtle','slime'))
        values.update({key:dialogs[code][column] for column,key in dialog_keys.items()})
        # These are labels, not sentences. Keeping an identical label prevents
        # one UI action acquiring several different translations.
        values['draw_preset_title']='{0} · '+t['presets']
        values['lang_en']='English';values['lang_ja']='日本語'
        c=controls[code]
        values['title_play_keyboard']=f"A D: {c['move']}   SPACE: {c['jump']}   F: {c['action']}"
        values['title_play_controller']=f"L: {c['move']}   A: {c['jump']}   X: {c['action']}"
        values['title_menu_keys']=f"↑ ↓: {c['select']}   ENTER / A: {c['confirm']}   ESC / B: {t['back']}"
        values['title_single']=t['local'];values['title_multi']=t['online'];values['title_draw']=t['draw']
        for prefix,button,jump in [('ability_control_','F','SPACE'),('ability_control_pad_','SQUARE / X','CROSS / A'),('ability_control_ps_','SQUARE','CROSS'),('ability_control_xbox_','X','A')]:
            values[prefix+'human']=f"{button}: {c['throw']}"
            values[prefix+'cat']=f"{button}: {c['scratch']} / {c['grab']}"
            values[prefix+'bird']=f"{jump} ({c['hold']}): {c['glide']}\n{button}: {c['grab']}"
            values[prefix+'turtle']=f"{jump} ({c['hold']}): {c['shell']}\n{button} ({c['hold']}): {c['turn']}"
            values[prefix+'slime']=f"{button}: {c['spike_mouse'] if prefix=='ability_control_' else c['spike_stick']}"
        for key,button in [('gameplay_control_keyboard_switch','Q'),('gameplay_control_pad_switch','TRIANGLE / Y'),('gameplay_control_ps_switch','TRIANGLE'),('gameplay_control_xbox_switch','Y')]:values[key]=button+': '+c['switch']
        for suffix,draw_button,menu_button in [('keyboard','TAB','ESC'),('pad','CREATE / SELECT','OPTIONS / START'),('ps','CREATE','OPTIONS'),('xbox','VIEW','MENU')]:
            values['gameplay_actions_'+suffix]=draw_button+': '+c['redraw']+'\n'+menu_button+': '+t['menu']
            if suffix!='pad':values['gameplay_actions_'+suffix+'_secondary']=draw_button+': '+c['redraw']
        for key in ('character_switch','character_control_switch','gameplay_control_switch'):values[key]=c['switch']
        values['redraw']=c['redraw']
        values['ability_turtle_hint']=f"SPACE / F ({c['hold']})"
        values['ability_effect_turtle']=f"SPACE: {c['shell']} / F: {c['turn']}"
        values['status_play']=f"A/D / L: {c['move']}   SPACE / A: {c['jump']}   F / X: {c['action']}\nTAB / SELECT: {c['redraw']}   ESC / START: {t['menu']}"
        values['status_draw']=f"L: {c['move']}   RT: {t['pen']} / {c['select']}   LT: {t['eraser']}   CREATE / VIEW: {t['back']}"
        g=gauges[code]
        for species in ('human','cat','bird','turtle','slime'):values['ability_description_'+species]=abilities[code][species].replace('\\n','\n')
        for key,col in {'ability_gauge_low':'low','ability_gauge_high':'high','ability_bird_gauge':'glide',
            'ability_turtle_gauge':'defense','ability_slime_gauge':'mobility','ability_slime_ink_gauge':'body_ink',
            'ability_slime_gauge_low':'light_grip','ability_slime_gauge_high':'heavy_speed','ability_growth_hint':'growth',
            'ink_personal_cap':'personal_cap','ink_team_formula':'team_cap'}.items():values[key]=g[col]
        for key,col in {'ability_human_jump_gauge':'jump','ability_human_arm_gauge':'throw',
            'ability_cat_back_leg_gauge':'move','ability_cat_front_leg_gauge':'scratch'}.items():values[key]=c[col]
        values['ability_effect_human_combined']=c['throw']+' ×{0:0.00}  '+c['jump']+' ×{1:0.00}'
        values['ability_effect_cat']=g['speed']+' ×{0:0.00}  '+g['range']+' ×{1:0.00}'
        values['ability_effect_bird']=g['glide']+' {0:0}%'
        values['ability_effect_slime']=g['spike']+' ×{0:0.00}'
        values['ability_human_status_combined']=parts[code]['human']+'\n'+c['throw']+' {0:0.0} INK ×{1:0.00}\n'+c['jump']+' {2:0.0} INK ×{3:0.00}'
        values['ability_cat_status']=parts[code]['cat']+'\n'+g['speed']+' {0:0.0} INK ×{1:0.00}\n'+c['scratch']+' {2:0.0} INK ×{3:0.00}'
        values['ability_bird_status']=parts[code]['bird']+'\n'+c['glide']+' {0:0.0} / 700 INK\n'+g['speed']+' {1:0.00}'
        values['ability_turtle_status']=parts[code]['turtle']+'\n'+values['ability_control_turtle']
        values['ability_slime_status']=parts[code]['slime']+'\n'+g['body_ink']+' {0:0.0} / 700 INK\n'+g['spike']+' {1:0.0}'
        values['ability_ink_human_combined']=c['throw']+' {0:0.0}/280  '+c['jump']+' {1:0.0}/160 INK'
        values['ability_ink_cat']=g['speed']+' {0:0.0}/240  '+c['scratch']+' {1:0.0}/240 INK'
        values['ability_ink_bird']=c['glide']+' {0:0.0} / 700 INK'
        values['ability_ink_slime']=g['body_ink']+' {0:0.0} / 700 INK'
        values['ability_slime_hint']=values['ability_description_slime']
        en_table,ja_table,definitions=tables()
        current=ja_table if code=='ja' else en_table if code=='en' else load_table(next(d['resourcePaths'] for d in definitions if d['code']==code))[0]
        for key,value in current.items():
            if key.startswith(('option_reset_progress','campaign_locked_')) or key in {
                'draw_cancel_confirm_message','draw_cancel_confirm_yes','draw_save_complete','draw_save_failed',
                'local_play_coop_notice','single_recommend_message','single_recommend_title',
                'stage_clear_title','stage_clear_body','stage_clear_body_generic','stage_clear_next','stage_clear_all_done'}:
                values[key]=value
        r=rules[code];n=network[code];p=progress[code]
        for col,keys in {'create':['multi_create_room','multi_room_create_title','multi_create'],
            'join':['multi_join_room','multi_room_join_title','multi_join'],
            'room':['multi_room','multi_room_title','multi_room_lobby'],
            'players':['multi_players','multi_participants'],
            'copy':['multi_copy_id'],'code_label':['multi_room_code_label'],
            'placeholder':['multi_lobby_id_placeholder'],
            'random':['multi_random_button','multi_random_match'],
            'leave':['multi_leave','multi_leave_yes','menu_leave_session_yes'],
            'searching':['multi_searching_slot'],'connecting':['multi_connecting'],
            'you':['multi_you_badge','online_player_you','player_controlled_marker'],
            'add':['character_add'],'delete':['character_delete']}.items():
            for key in keys:values[key]=n[col]
        values['multi_room_id']=n['room']+' ID'
        values['multi_play']=t['online']
        values['multi_max_players']=n['players']+' MAX'
        values['draw_preset_saved']=p['saved'];values['draw_preset_empty']=p['empty']
        values['draw_preset_all_species']=p['all_species'];values['draw_preset_slot']=t['presets']+' {0}'
        values['draw_pen_size']=t['pen']+' · '+current.get('brush_size','Size')
        for key in ('laser_relay_round_clear','aquarium_seal_round_clear','pose_rooms_round_clear',
            'drawn_escort_round_clear','slime_crate_round_clear','tilt_board_round_clear'):values[key]=r['round_clear']
        for key in ('ricochet_enemy_clear','slime_crate_complete'):values[key]=r['all_clear']
        for key in ('ready_room_clear_one_survivor','survival_goal','jump_rope_goal'):values[key]=r['one_survivor']
        values['ready_room_clear_one_goal']=r['one_goal'];values['ready_room_clear_team_time']=r['team_time']
        values['ready_room_restriction_redraw_allowed']=r['redraw_allowed'];values['ready_room_restriction']=r['redraw_forbidden']
        values['boss_invulnerable']=r['invulnerable'];values['slime_missile_floor_warning']=r['floor_warning']
        for key in ('ricochet_enemy_round','ricochet_round'):values[key]=p['round']+' {0} / {1}'
        values['tower_defense_phase']=p['phase']+' {0} / {1}'
        values['mirror_boss_phase']=p['phase']+' {0} · '+p['remaining']+' {1}'
        values['mirror_brawl_phase']=p['phase']+' {0} · '+p['remaining']+' {1}'
        values['mirror_brawl_phase_clear']=p['phase']+' · '+r['round_clear']
        values['ricochet_enemy_remaining']=p['enemies']+' {0}'
        for key in ('ricochet_breaker_start_in','cat_escape_ready'):values[key]=p['start_in']
        for key in ('ice_race_retry','block_breaker_retry','ricochet_breaker_retry','ice_speedrun_time_up'):values[key]=p['retry_in']
        for key in ('laser_relay_monitor','aquarium_seal_monitor','pose_rooms_monitor','tilt_board_monitor'):
            values[key]=p['round']+' {0}/3 · '+p['remaining']+' {1:0.0}s'
        for key in ('pose_rooms_round','drawn_escort_round_running'):values[key]=p['round']+' {0}/3'
        generic=current.get('stage_clear_body_generic',r['all_clear'])
        for key in ('grain_rain_clear','tower_defense_clear','linked_shield_clear','stage_clear','value_coin_clear'):values[key]=generic
        values['status_clear']=generic+'  R: '+current.get('retry',t['reset'])
        values['ricochet_clear']=r['round_clear'].replace('{0}','5')
        values['ready_room_status']=t['ready']+' {0} / {1}'
        values['cat_escape_room_count']=t['wait']+' {0} / {1}'
        values['local_roster_compact_join']='ENTER / START: '+JOIN_VERBS[code]
        values['local_lobby_controls']='START: '+JOIN_VERBS[code]+' / ENTER: '+JOIN_VERBS[code]+' / BACKSPACE: '+n['leave']+' / P2: SELECT + B: '+n['leave']
        values['local_roster_status']=n['players']+' {0}/2\nENTER / START: '+JOIN_VERBS[code]+'\nBACKSPACE / B ('+c['hold']+'): '+n['leave']
        draft_path=WORK/('draft-'+code+'.json')
        draft=json.loads(draft_path.read_text(encoding='utf-8')) if draft_path.exists() else current
        values['value_coin_amount']=draft.get('stage_object_collectible_coin',parts[code]['ink'])+' {0} / {1}'
        values['value_coin_time']=p['time']+' {0}'
        values['monitor_time_caption']=p['time'].upper()
        values['monitor_time_caption']=p['time'].upper()
        for key in ('option_back','option_back_esc','ui_back_esc'):values[key]=t['back']+'  ESC'
        result[code]=values
    for path in sorted(REVIEW.glob('overrides-*.json')):
        data=json.loads(path.read_text(encoding='utf-8-sig'))
        if path.name=='overrides-chinese.json':
            import ctypes
            convert=ctypes.windll.kernel32.LCMapStringEx
            convert.argtypes=[ctypes.c_wchar_p,ctypes.c_uint,ctypes.c_wchar_p,ctypes.c_int,ctypes.c_wchar_p,ctypes.c_int,ctypes.c_void_p,ctypes.c_void_p,ctypes.c_long]
            for key,value in data['zh-CN'].items():
                buffer=ctypes.create_unicode_buffer(len(value)*2+1)
                assert convert('zh-TW',0x04000000,value,len(value),buffer,len(buffer),None,None,0)>0
                text=buffer.value
                for old,new in [('保存','儲存'),('設置','設定'),('默認','預設'),('加載','載入'),('鼠標','滑鼠'),('手柄','手把'),('重置','重設'),('復原預設','恢復預設'),('激光','雷射'),('導彈','飛彈'),('程序','程式'),('數據','資料'),('信息','資訊'),('在線','線上'),('本地','本機'),('聯機','連線'),('窗口','視窗')]:text=text.replace(old,new)
                result['zh-TW'][key]=text
        for code,values in data.items():result[code].update(values)
    return result

def apply():
    en,ja,defs=tables();reviewed=curated();audit=[]
    for definition in defs:
        code=definition['code'];draft_path=WORK/('draft-'+code+'.json')
        changes={} if code in ('ja','en') else json.loads(draft_path.read_text(encoding='utf-8-sig'))
        changes.update(reviewed[code])
        for key,value in changes.items():
            assert key in en,(code,key)
            assert sorted(FORMAT_RE.findall(value))==sorted(FORMAT_RE.findall(en[key])),(code,key,value)
        path=LOCALES/(code+'.json');data=json.loads(path.read_text(encoding='utf-8-sig'))
        present={e['key'] for e in data['entries']}
        count=0
        for entry in data['entries']:
            key=entry['key']
            if key in changes and entry['value']!=changes[key]:entry['value']=changes[key];count+=1
        for key in changes.keys()-present:data['entries'].append({'key':key,'value':changes[key]});count+=1
        path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
        audit.append({'code':code,'changed':count,'drafted':0 if code in ('ja','en') else len(changes),'curated':len(reviewed[code])})
    (WORK/'applied.json').write_text(json.dumps(audit,indent=2),encoding='utf-8')
    (REVIEW/'reviewed-overrides.json').write_text(json.dumps(reviewed,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    final_en,final_ja,final_defs=tables();release={}
    for definition in final_defs:
        code=definition['code'];table=final_ja if code=='ja' else final_en if code=='en' else load_table(definition['resourcePaths'])[0]
        release[code]={key:table[key] for key in final_en if player_key(key)}
    (REVIEW/'release-overrides.json').write_text(json.dumps(release,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(audit,ensure_ascii=True))

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('command',choices=['fetch','apply']);args=parser.parse_args()
    fetch() if args.command=='fetch' else apply()

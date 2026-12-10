"""Apply explicit contextual corrections from the exhaustive round-trip review."""
import csv,json
from AuditLocalizationMeaning import inventory,ROOT
from ReviewLocalizationRelease import player_key
from ValidateLocalizationTables import FORMAT_RE

REVIEW=ROOT/'Tools/LocalizationReview'
WORK=ROOT/'.tmp/locale-roundtrip-20261209'

def main():
    keys,en,ja,tables=inventory()
    with (REVIEW/'roundtrip-context.tsv').open(encoding='utf-8',newline='') as stream:
        rows={r['code']:r for r in csv.DictReader(stream,delimiter='|')}
    with (REVIEW/'roundtrip-navigation.tsv').open(encoding='utf-8',newline='') as stream:
        navigation={r['code']:r for r in csv.DictReader(stream,delimiter='|')}
    with (REVIEW/'roundtrip-combat.tsv').open(encoding='utf-8',newline='') as stream:
        combat={r['code']:r for r in csv.DictReader(stream,delimiter='|')}
    with (REVIEW/'roundtrip-gameplay.tsv').open(encoding='utf-8',newline='') as stream:
        gameplay={r['code']:r for r in csv.DictReader(stream,delimiter='|')}
    with (REVIEW/'roundtrip-ambiguities.tsv').open(encoding='utf-8',newline='') as stream:
        ambiguities={r['code']:r for r in csv.DictReader(stream,delimiter='|')}
    with (REVIEW/'roundtrip-results.tsv').open(encoding='utf-8',newline='') as stream:
        results={r['code']:r for r in csv.DictReader(stream,delimiter='|')}
    with (REVIEW/'roundtrip-hazards.tsv').open(encoding='utf-8',newline='') as stream:
        hazards={r['code']:r for r in csv.DictReader(stream,delimiter='|')}
    with (REVIEW/'roundtrip-missiles.tsv').open(encoding='utf-8',newline='') as stream:
        missiles={r['code']:r for r in csv.DictReader(stream,delimiter='|')}
    with (REVIEW/'roundtrip-shapes.tsv').open(encoding='utf-8',newline='') as stream:
        shapes={r['code']:r for r in csv.DictReader(stream,delimiter='|')}
    with (REVIEW/'roundtrip-ink-limits.tsv').open(encoding='utf-8',newline='') as stream:
        limits={r['code']:r for r in csv.DictReader(stream,delimiter='|')}
    assert set(rows)==set(tables) and all(None not in r for r in rows.values())
    assert set(navigation)==set(tables) and all(None not in r for r in navigation.values())
    assert set(combat)==set(tables) and all(None not in r for r in combat.values())
    assert set(gameplay)==set(tables) and all(None not in r for r in gameplay.values())
    assert set(ambiguities)==set(tables) and all(None not in r for r in ambiguities.values())
    assert set(results)==set(tables) and all(None not in r for r in results.values())
    assert set(hazards)==set(tables) and all(None not in r for r in hazards.values())
    assert set(missiles)==set(tables) and all(None not in r for r in missiles.values())
    assert set(shapes)==set(tables) and all(None not in r for r in shapes.values())
    assert set(limits)==set(tables) and all(None not in r for r in limits.values())
    corrections={};changes=[]
    extra_path=REVIEW/'roundtrip-extra.json'
    extra=json.loads(extra_path.read_text(encoding='utf-8')) if extra_path.exists() else {}
    for code,table in tables.items():
        row=rows[code]
        patch={key:row[column].replace('{done}',table['draw_finish']) for key,column in {
            'draw_species_swap_hint':'swap','shape_square':'square','torso_switch':'heavy_switch',
            'flying_boss_target_warning':'target','flying_boss_homing_warning':'homing',
            'flying_boss_suction_warning':'suction','grain_rain_forecast':'forecast',
            'drawn_escort_tutorial':'walk'}.items()}
        # The current survival rule explicitly says glowing floors drop.
        # Keep the old, unused subtitle consistent too, instead of telling
        # players to run toward the hazardous warning.
        patch['survival_goal_sub']=table['survival_watch_floor']
        for key,column in {'menu_stage_select_confirm_message':'stage_return',
            'multi_all_ready_required':'ready_gate','draw_species_swap_outgoing_confirm':'swap_request',
            'boss_charge_countdown':'charge'}.items():
            patch[key]=navigation[code][column].replace('{stage}',table['stage_select']).replace('{ready}',table['multi_ready'])
        for key,column in {'boss_fight':'fight','boss_charge':'charge','boss_special_warning':'special','grain_rain_blizzard':'blizzard'}.items():
            patch[key]=combat[code][column]
        for key,column in {'msg_body_too_large_for_spawn':'spawn','msg_body_too_large_for_ready_room':'ready_fit',
            'grain_rain_floor_clear':'floor_grains','grain_rain_result':'heads','redraw_unavailable_escort_run':'redraw_moving',
            'slime_crate_hint':'spike_crates','tilt_board_countdown_hint':'lane'}.items():
            patch[key]=gameplay[code][column]
        for key,column in {'pose_rooms_turtle_hint':'springs','mirror_brawl_ready_hint':'cpu',
            'jump_rope_ready':'hurdles','jump_rope_slow':'slow'}.items():
            patch[key]=ambiguities[code][column]
        for key,column in {'pose_rooms_retry':'retry_round','slime_crate_retry':'crate_retry',
            'tower_defense_retry':'friend_retry','grain_rain_success':'rare_target'}.items():
            patch[key]=results[code][column]
        for key in ('laser_relay_timeout','aquarium_seal_timeout','tilt_board_timeout'):
            patch[key]=table['challenge_time_up']+' · '+results[code]['retry_round']
        for key,column in {'survival_safe_countdown':'safe_count','pillar_survival_watch_up':'incoming',
            'slime_crate_enemy_hint':'small_crates'}.items():
            patch[key]=hazards[code][column]
        patch['slime_missile_hint']=missiles[code]['hint']
        patch['flying_boss_controls']=missiles[code]['controls']
        for key,column in {'pose_rooms_human_hint':'human_pose','pose_rooms_bird_hint':'bird_pose','laser_relay_hint':'laser_angle'}.items():
            patch[key]=shapes[code][column]
        for key,column in {'msg_personal_ink_over':'personal','msg_team_ink_over':'team'}.items():
            patch[key]=limits[code][column]+' · {0:0.#}/{1:0}. '+limits[code]['reduce']
        patch.update(extra.get(code,{}))
        verified=REVIEW/'overrides-verified-20261210.json'
        if verified.exists():patch.update(json.loads(verified.read_text(encoding='utf-8')).get(code,{}))
        for key,value in patch.items():
            assert player_key(key) and key in en,(code,key)
            assert sorted(FORMAT_RE.findall(value))==sorted(FORMAT_RE.findall(en[key])),(code,key)
            if table[key]!=value:changes.append({'language':code,'key':key,'before':table[key],'after':value})
        corrections[code]=patch
    WORK.mkdir(parents=True,exist_ok=True)
    # Snapshot before mutating, retained across idempotent reapplication.
    if not (WORK/'before-corrections.json').exists():
        (WORK/'before-corrections.json').write_text(json.dumps(tables,ensure_ascii=False,indent=2),encoding='utf-8')
    for code,patch in corrections.items():
        path=ROOT/f'Assets/Resources/Localization/{code}.json'
        data=json.loads(path.read_text(encoding='utf-8-sig'));index={e['key']:e for e in data['entries']}
        for key,value in patch.items():
            if key in index:index[key]['value']=value
            else:data['entries'].append({'key':key,'value':value})
        path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    for name in ('release-overrides.json','reviewed-overrides.json'):
        path=REVIEW/name;data=json.loads(path.read_text(encoding='utf-8'))
        for code,patch in corrections.items():data[code].update(patch)
        path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    (REVIEW/'overrides-roundtrip.json').write_text(json.dumps(corrections,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    (WORK/'last-changes.json').write_text(json.dumps(changes,ensure_ascii=False,indent=2),encoding='utf-8')
    before=json.loads((WORK/'before-corrections.json').read_text(encoding='utf-8'))
    cumulative=[{'language':code,'key':key,'before':before[code][key],'after':patch[key]}for code,patch in corrections.items()for key in patch if before[code][key]!=patch[key]]
    (WORK/'changes.json').write_text(json.dumps(cumulative,ensure_ascii=False,indent=2),encoding='utf-8')
    print('Applied',len(changes),'changes;',len(cumulative),'cumulative changes')

if __name__=='__main__':main()

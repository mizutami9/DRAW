"""Root-reviewed decisions; an agreement score never automatically edits text.

The explicit hold lists below retain contextually legitimate/ambiguous wording.
Reviewer B also has a completed independent second pass. A/C findings receive
root source/meaning review; their additional agent passes stopped at quota.
"""
import json
from AuditLocalizationMeaning import ROOT
WORK=ROOT/'.tmp/locale-conservative-20261210'
def read(path):return json.loads(path.read_text(encoding='utf-8'))
before=read(WORK/'before.json')['tables']
cross={r['id']:r for r in read(WORK/'cross-result-a.json')['decisions']}
holds={
 'a':{'stage_goal_label','ricochet_title','ice_race_rule','ice_speedrun_title','pillar_survival_title',
      'human_circuit_powered','stage_label','survival_all_dead','jump_rope_all_out','survival_floor_dropped',
      'online_eos_room_code_collision','online_session_disconnected'},
 'b':{'ice_race_rule','stage_rule_block_breaker','pillar_survival_title','ice_speedrun_title',
      'survival_all_dead','jump_rope_all_out','boss_all_out','online_eos_create_lobby_failed','online_ready_changed'},
 'c':{'ice_race_rule','option_reset_confirm','local_roster_locked_during_stage','stage_goal_label',
      'grain_rain_round','ice_speedrun_title','multi_host_selecting_stage','flying_boss_ready',
      'human_circuit_powered','local_player_rejected_full','survival_all_dead','jump_rope_all_out'}
}
specific_holds={
 ('a','el','laser_relay_progress'),('a','zh-TW','laser_relay_hint'),('a','id','mirror_boss_clear'),
 ('a','id','block_breaker_goal'),('c','th','ability_description_slime'),('c','th','slime_missile_hint'),
 ('c','th','spectator_following'),('c','fi','mirror_boss_clear'),('b','ko','grain_rain_failed')}
approved=[];held=[]
for author in 'abc':
 report=read(WORK/f'reviewer-{author}.json')
 for finding in report['findings']:
  code,key=finding['language'],finding['key'];identity=code+'/'+key
  decision=cross.get(identity) if author=='b' else None
  reason=None
  if key in holds[author]:
   reason='Editor-only use, valid technical/genre wording, or insufficient evidence of a meaning error; preserve current text.'
  elif (author,code,key)in specific_holds:
   reason='Current wording has a legitimate or ambiguous contextual interpretation; proposed clarification is not required to fix a confirmed error.'
  elif key=='escort_friend_active' and not (author=='a' and code=='el'):
   reason='Moving/relocating wording may be a legitimate short game status; preserve rather than enforce a stylistic preference.'
  elif author=='a' and code=='el' and key.startswith(('ability_bird','ability_description_bird','ability_control_','ability_effect_bird','ability_ink_bird')):
   reason='Greek hovering/soaring terminology can overlap with gliding; no sufficiently certain semantic reversal established.'
  elif author=='b' and decision['verdict']!='accept':
   reason='Independent challenge rejected or could not confirm: '+decision['reason']
  if reason:
   held.append({'language':code,'key':key,'before':finding['current'],'proposed':finding['proposed'],'decision':'unchanged','reason':reason,'author':author})
   continue
  proposed=decision['preferred'] if decision else finding['proposed']
  assert before[code][key]==finding['current'],(code,key,'stale finding')
  # Keep the existing correct sphere noun when repairing this malformed clause.
  if code=='uk' and key=='tilt_board_maze':
   proposed='ПРОТЯГНІТЬ КУЛЮ КРІЗЬ ЛАБІРИНТ ЗА ДОПОМОГОЮ МАГНІТНОЇ СИЛИ!'
  # Preserve the original "survivor found" meaning; repair only the verb form.
  if code=='no' and key=='survival_clear_title':proposed='OVERLEVENDE FUNNET!'
  evidence=finding.get('evidence','')
  refs=finding.get('usage',[])
  if finding.get('reference'):refs=[*refs,finding['reference']]
  approved.append({'language':code,'key':key,'before':finding['current'],'after':proposed,
   'decision':'approved','reviewers':['locale_blind_'+author,'root']+(['locale_blind_a']if author=='b' else []),
   'reason':'Confirmed wrong action/object/state, lost meaning, or malformed term; root checked the proposed wording against the English/Japanese intent. '+(decision['reason']if decision else evidence),
   'evidence':{'firstReview':evidence,'references':refs,'secondAgentReview':decision,
     'rootReview':'Read the complete current/proposed pairs; ambiguous/genre/polysemous alternatives are explicitly withheld above.'}})

# This is a separately verified prior-review regression, not a model flag:
# safeFloors alone pulse, and only safeFloors keep their colliders after collapse.
old=read(ROOT/'.tmp/locale-roundtrip-20261209/before-snapshot.json')['tables']
safe_fixes={'el':'Πήγαινε στο φωτεινό δάπεδο!',
 'uk':'Перейдіть на підлогу, що світиться!',
 'fi':'Siirry hohtavalle lattialle!',
 'vi':'Di chuyển tới sàn phát sáng!'}
for code,table in before.items():
 restored=safe_fixes.get(code,old[code]['survival_goal_sub'])
 for key in ('survival_goal_sub','survival_watch_floor'):
  approved.append({'language':code,'key':key,'before':table[key],'after':restored,'decision':'approved',
   'reviewers':['root','locale_blind_a'],
   'reason':'Undo a proven prior-review inversion. Glowing floors are the safe floors. Restore the previously correct instruction; repair only the explicitly broken Finnish/Greek/Ukrainian/Vietnamese variants.',
   'evidence':{'code':['StageSurvivalController.cs:552-575 records SafeFloors and starts warning',
     'StageSurvivalController.cs:601-618 pulses safeFloors only',
     'StageSurvivalController.cs:579-587 keeps colliders only for safeFloors'],
    'scope':'Currently unused dictionary hints, not the separate falling-pillar warning. No gameplay logic changed.'}})
for code,term,wrong_sense,locale in [('ar','الدقة','decision','ar-sa'),('ko','해상도','solution','ko-kr')]:
 approved.append({'language':code,'key':'option_resolution_format',
  'before':before[code]['option_resolution_format'],'after':term+': {0}x{1}',
  'decision':'approved','reviewers':['root'],
  'reason':'Manual follow-up confirmed a display-resolution false friend ('+wrong_sense+'). Official Microsoft terminology independently confirms the replacement.',
  'evidence':{'references':['OptionSettingsController.cs:807 formats display pixel width and height'],
   'publicTerminology':'https://support.microsoft.com/'+locale+'/windows/hardware/display-graphics/change-your-screen-resolution-and-layout-in-windows',
   'localContrast':'resolution-contrast.json: both margins improve, but both remain negative. The model is inconclusive and is NOT the approval source.'}})
assert len({(r['language'],r['key'])for r in approved})==len(approved)
result={'policy':'No score-driven rewrites. Explicit root adjudication, exact preimages, independent confirmation and valid-polysemy controls.',
 'firstPassRows':10666,'firstPassLanguages':31,'additionalAgentChallengeCompleted':'a on b: 174 rows',
 'additionalAgentChallengesIncomplete':['b on c','c on a'],'reasonIncomplete':'Additional agents reached usage quota; no retry or uncompleted approval assumed.',
 'approved':approved,'unchanged':held}
(WORK/'adjudication.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
print('Explicitly approved',len(approved),'held unchanged',len(held))

"""Classify all retained candidates by actual source paths, not ID naming alone.

No game strings are deleted. No hit in sampled screenshots is never sufficient
to call a key unused. Known dynamic controller lookups are explicitly retained.
"""
import collections,hashlib,json,re,unicodedata
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
REPORT=ROOT/'Reviews/localization-conservative-20261210'
WORK=ROOT/'.tmp/locale-conservative-20261210'
UNUSED={
    'ability_control_pad_bird','ability_effect_bird','ability_ink_bird','flying_boss_ready',
    'ice_speedrun_title','jump_rope_all_out','laser_relay_progress','mirror_boss_clear',
    'pillar_survival_title','ricochet_title','slime_missile_hint','survival_all_dead','survival_floor_dropped'}
LEGACY={
    'ability_bird_status':('旧能力説明APIのみ',
        'PlayerAbilityController.GetProfileSummaryの利用者はEditorのPhase0SceneBuilder.Drawのみ。現行DRAWはDrawManager.cs:2918-2946で旧abilityTextを空にして非表示。',
        ['Assets/Scripts/PlayerAbilityController.cs:158','Assets/Editor/Phase0SceneBuilder.Draw.cs:151','Assets/Scripts/DrawManager.cs:2918']),
    'boss_all_out':('旧表示先が生成されない',
        'StageBossBattleController.cs:1243でmonitorStatus=null。別の代入はなく、313行のnullガードで表示されない。',
        ['Assets/Scripts/StageBossBattleController.cs:313','Assets/Scripts/StageBossBattleController.cs:1243']),
    'escort_friend_active':('旧モニター生成処理が未呼び出し',
        'StageEscortControllerの2引数CreateMonitorは定義のみ。statusTitlesへの追加はこの未呼び出しメソッドだけで、RefreshStatusは空リストでreturnする。別クラスの1引数CreateMonitorとは区別。',
        ['Assets/Scripts/StageEscortController.cs:394','Assets/Scripts/StageEscortController.cs:400','Assets/Scripts/StageEscortController.cs:407']),
    'human_circuit_powered':('旧表示先が未生成',
        'RoomCircuit.Statusは宣言とnullチェック付き読み出しのみで代入なし。現行CreateMonitorはmonitorTextだけを生成。通電時のStatus表示経路は無効。',
        ['Assets/Scripts/StageHumanCircuitController.cs:174','Assets/Scripts/StageHumanCircuitController.cs:550','Assets/Scripts/StageHumanCircuitController.cs:678','Assets/Scripts/StageHumanCircuitController.cs:1250']),
    'ice_race_rule':('プレビュー用旧文字が現行では置換・非表示',
        'StageObjectFactoryではプレビュー文字を作るが、StageIceSpeedrunController.BuildMonitorsが旧TextMeshを非表示にし、現行のice_race_team等の表示を新設する。',
        ['Assets/Scripts/StageObjectFactory.cs:6110','Assets/Scripts/StageIceSpeedrunController.cs:602','Assets/Scripts/StageIceSpeedrunController.cs:618','Assets/Scripts/StageIceSpeedrunController.cs:648'])}
EDITOR={'stage_label','stage_rule_block_breaker'}
DYNAMIC={
    'ability_control_ps_bird':'鳥のPlayStation操作説明。LocalCoopSessionManager.cs:1468-1473でprefixと種族名を結合して取得。',
    'ability_control_xbox_bird':'鳥のXbox操作説明。LocalCoopSessionManager.cs:1468-1473でprefixと種族名を結合して取得。'}
SCREENS={
    'ability_bird_gauge':'DRAWで鳥を選択したときの能力ゲージ名。',
    'ability_control_bird':'DRAWで鳥を選択したときの操作説明／ゲーム内の操作ヒント。',
    'ability_description_bird':'DRAWで鳥を選択したときの能力説明。',
    'ability_description_slime':'DRAWでスライムを選択したときの能力説明。',
    'block_breaker_goal':'11-1のブロック破壊モニター、開始前の説明。',
    'cat_escape_title':'2-3のスタート地点のモニター見出し。',
    'grain_rain_failed':'収集チャレンジの失敗結果。初期撮影では未再現だが結果表示への代入あり。',
    'grain_rain_round':'落下物収集・複数ラウンドのステージ進捗モニター。',
    'laser_relay_hint':'レーザー反射ステージのラウンド終了・失敗時の補足説明。初期撮影では未再現。',
    'local_player_rejected_full':'4人満員のとき追加参加を拒否する通知。エラー分岐は今回未再現。',
    'local_roster_locked_during_stage':'ステージ中にローカル参加・退出が拒否される通知。今回未再現の条件分岐。',
    'multi_host_selecting_stage':'参加側のステージ選択待ち／クリア後のホスト待ち表示。',
    'online_eos_create_lobby_failed':'EOSロビー作成失敗時の接続エラー表示。実エラーは今回未再現。',
    'online_eos_room_code_collision':'ルームコード重複時の接続エラー表示。実エラーは今回未再現。',
    'online_ready_changed':'オンライン状態メッセージ。通常ロビーでは抑制されるがMultiMenuController.FormatRandomMatchStatusはmessageを表示する経路を持つ。今回未再現。',
    'online_session_disconnected':'セッション切断時の通知・接続エラー。今回未再現。',
    'option_reset_confirm':'OPTIONのデータリセット確認ボタン。',
    'spectator_following':'脱落後の観戦対象と切り替え案内。今回未再現。',
    'stage_goal_label':'護衛系などのゴール看板。StageEscortController内の複数の生成処理から使用。モニター文字だけの撮影では看板を記録していない。',
    'tilt_board_hint':'8-3の磁力盤モニターの補足説明。'}
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def norm(text):return re.sub(r'\s+','',unicodedata.normalize('NFKC',re.sub(r'<[^>]+>','',text)))
def main():
    decisions=read(REPORT/'adjudication.json');held=decisions['unchanged']
    keys={r['key']for r in held};base=read(WORK/'before.json')['tables']['ja']
    assert keys==UNUSED|set(LEGACY)|EDITOR|set(DYNAMIC)|set(SCREENS)
    sources={}
    for path in (ROOT/'Assets').rglob('*'):
        if not path.is_file()or path.suffix not in ('.cs','.unity','.prefab','.asset','.json'):continue
        if 'Localization'in path.parts or path.name=='LocalizationManager.cs':continue
        sources[path]=path.read_text(encoding='utf-8-sig',errors='replace')
    refs={k:[]for k in keys}
    for path,text in sources.items():
        relevant=[k for k in keys if k in text]
        if not relevant:continue
        for line_no,line in enumerate(text.splitlines(),1):
            for key in relevant:
                if re.search(r'(?<![A-Za-z0-9_])'+re.escape(key)+r'(?![A-Za-z0-9_])',line):
                    refs[key].append({'file':path.relative_to(ROOT).as_posix(),'line':line_no,'text':line.strip()})
    for key in UNUSED:assert not refs[key],(key,'A new reference requires manual reclassification')
    coop=(ROOT/'Assets/Scripts/LocalCoopSessionManager.cs').read_text(encoding='utf-8-sig')
    assert '"ability_control_ps_"'in coop and '"ability_control_xbox_"'in coop
    assert 'prefix + species.ToString().ToLowerInvariant()'in coop
    boss=(ROOT/'Assets/Scripts/StageBossBattleController.cs').read_text(encoding='utf-8-sig')
    assert re.findall(r'monitorStatus\s*=(?!=)\s*([^;]+);',boss)==['null']
    circuit=(ROOT/'Assets/Scripts/StageHumanCircuitController.cs').read_text(encoding='utf-8-sig')
    assert not re.search(r'\bStatus\s*=(?!=)',circuit)
    escort=(ROOT/'Assets/Scripts/StageEscortController.cs').read_text(encoding='utf-8-sig').split('public sealed class StageEscortPlayerOnlyFloor',1)[0]
    assert len(re.findall(r'\bCreateMonitor\s*\(',escort))==1
    captures=[]
    for path,kind in [(Path('D:/CodexBuildWorkspace/PICO/Reviews/localization-conservative-20261210/ui-review.json'),'UI'),
                      (Path('D:/CodexBuildWorkspace/PICO/Reviews/monitor-conservative-20261210/monitor-review.json'),'モニター')]:
        data=read(path)
        for shot in data.get('shots',data.get('captures',[])):
            if shot['language']!='ja':continue
            for label in shot['labels']:
                captures.append({'kind':kind,'screen':shot.get('screen',shot.get('stage','')),
                    'phase':shot.get('phase',''),'image':str(path.parent/shot['image']),'text':label['text']})
    output={}
    for key in sorted(keys):
        pattern=''.join('.+?'if part.startswith('{')and part.endswith('}')else re.escape(norm(part))
            for part in re.split(r'(\{[^{}]+\})',base[key]))
        matches=[shot for shot in captures if re.fullmatch(pattern,norm(shot['text']))]
        if key in UNUSED:
            category='未使用';detail='辞書以外のAssets内コード・シーン・Prefab・データに参照なし。関連する動的取得も確認し、現行表示経路なし。'
            if key=='pillar_survival_title':detail+=' 2026-08-28のcommit 46a6cddaでモニター表示を削除。辞書は2026-08-17のcommit 1d401aedから残存。'
            references=[];eligible=False
        elif key in LEGACY:
            category='旧表示・非表示';label,detail,references=LEGACY[key];detail=label+'。'+detail;eligible=False
        elif key in EDITOR:
            category='エディタ専用';detail='参照先はRuntimeStageEditorまたはEditor内の画面生成処理のみ。製品UIの翻訳確認対象外。';references=[];eligible=False
        else:
            category='現行表示経路あり';detail=DYNAMIC.get(key,SCREENS.get(key));eligible=True
            references=['Assets/Scripts/LocalCoopSessionManager.cs:1468-1473']if key in DYNAMIC else []
            assert refs[key]or key in DYNAMIC,key
        output[key]={'category':category,'releaseReviewEligible':eligible,'detail':detail,
            'sourceReferences':refs[key],'additionalReferences':references,
            'captureTextMatches':matches[:5],
            'captureNote':'画像内の同じ文言との一致。実行時にIDを記録したものではない。画像にないだけで未使用とは判定していない。'}
    counts=collections.Counter(output[r['key']]['category']for r in held)
    result={'scope':'前回の変更保留101件（42 ID）の現行使用状況を全件確認。全辞書の未使用ID総数ではない。',
        'rows':len(held),'ids':len(keys),'countsByTranslation':dict(counts),'keys':output,
        'cause':'表示廃止・置換後も辞書と旧表示コードが残存。従来の監査はID名中心の除外条件で、使用状況を確認していなかった。',
        'history':{'removedDisplayCommit':'46a6cdda6ca42e968fc1d1181556426b795c1d26','removedDisplayDate':'2026-08-28',
            'dictionaryAddedCommit':'1d401aed','dictionaryAddedDate':'2026-08-17'},
        'gameTranslationsChanged':False}
    (REPORT/'held-usage-classification.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
    print(json.dumps({k:v for k,v in result.items()if k!='keys'},ensure_ascii=False,indent=2))
if __name__=='__main__':main()

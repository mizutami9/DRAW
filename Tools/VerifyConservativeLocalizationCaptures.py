"""Require complete captures, real preset dialogs, final terminology and source hashes."""
import collections,hashlib,json,re,unicodedata
from pathlib import Path
from AuditLocalizationMeaning import ROOT,inventory
from VerifyConservativeLocalizationReview import main as verify_text

WORK=ROOT/'.tmp/locale-conservative-20261210'
UI=Path('D:/CodexBuildWorkspace/PICO/Reviews/localization-conservative-20261210')
MONITORS=Path('D:/CodexBuildWorkspace/PICO/Reviews/monitor-conservative-20261210')
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def main():
    verify_text()
    keys,en,ja,tables=inventory();languages={c.lower()for c in tables}
    ui=read(UI/'ui-review.json');ui_summary=read(UI/'review-summary.json')
    assert ui_summary['issues']==0 and len(ui['shots'])==38*31
    assert {s['language']for s in ui['shots']}==languages
    assert len({(s['language'],s['screen'])for s in ui['shots']})==38*31
    counts=collections.Counter(s['language']for s in ui['shots'])
    assert all(n==38 for n in counts.values())
    required_dialogs={'draw-preset-save-confirm':'DrawingPresetConfirmTitle',
        'draw-reset-confirm':'FullResetConfirmTitle','title-exit-confirm':'TitleExitConfirmationMessage',
        'options-reset-confirm':'OptionDataResetPopup/ResetCard/Message',
        'gameplay-retry-confirm':'GameplayActionConfirmMessage',
        'gameplay-stage-select-confirm':'GameplayActionConfirmMessage',
        'leave-session-confirm':'LeaveSessionMessage','draw-swap-outgoing':'SpeciesSwapTitle',
        'draw-swap-incoming':'SpeciesSwapTitle','draw-swap-pending':'SpeciesSwapTitle'}
    for shot in ui['shots']:
        assert (UI/shot['image']).is_file()
        assert all(not label['issues']for label in shot['labels'])
        if shot['screen'] in required_dialogs:
            expected=required_dialogs[shot['screen']]
            assert any(expected in label['path']for label in shot['labels']),(shot['language'],shot['screen'])
    for code,term in [('ko','해상도'),('ar','الدقة')]:
        shot=next(s for s in ui['shots']if s['language']==code and s['screen']=='options')
        texts=[unicodedata.normalize('NFKC',l['text'])for l in shot['labels']if 'OptionResolutionButton'in l['path']]
        assert any(term in t or term[::-1]in t for t in texts),(code,texts)
    monitors=read(MONITORS/'monitor-review.json');monitor_summary=read(MONITORS/'review-summary.json')
    assert monitor_summary['issueCount']==0
    assert set(monitors['languages'])==languages
    board_stages={c['stage']for c in monitors['captures']}
    empty_stages=set(monitors['emptyStages'])
    assert not board_stages & empty_stages
    assert board_stages | empty_stages=={f'{w}-{s}'for w in range(1,16)for s in range(1,4)}
    phases=collections.defaultdict(set)
    for capture in monitors['captures']:
        assert (MONITORS/capture['image']).is_file()
        assert all(not label['issues']for label in capture['labels'])
        phases[capture['stage'],capture['phase']].add(capture['language'])
    assert all(codes==languages for codes in phases.values())
    native=read(WORK/'runtime-native.json')
    assert native['corpusSha256']==hashlib.sha256((WORK/'runtime-corpus.json').read_bytes()).hexdigest()
    assert not native['errors'] and native['loadedValues']==len(keys)*len(tables)
    log_names=['unity-runtime-contract.log','unity-ui-review.log','unity-ui-options-review.log',
               'unity-ui-draw-review.log','unity-monitor-review.log']
    for name in log_names:
        text=(WORK/name).read_text(encoding='utf-8-sig',errors='replace')
        assert not re.search(r'error CS\d+|\b\w*Exception:',text),name
    proof={**read(WORK/'conservative-verification.json'),
        'native':{k:v for k,v in native.items()if k!='dynamicMessages'},
        'ui':ui_summary,'actualPresetDialogsCaptured':31,
        'dialogPresenceChecks':len(required_dialogs)*len(languages),
        'monitors':{'languages':len(languages),'inspectedStages':45,'stagesWithMonitors':len(board_stages),
                    'stagesWithoutMonitors':sorted(empty_stages),'monitorImages':len(monitors['captures']),
                    'contextImages':len(monitors.get('contexts',[])),'issues':monitor_summary['issueCount']},
        'logsChecked':log_names,
        'note':'UI and monitor initial-state fixtures; not native certification or a real multiplayer session. No Steam upload.'}
    (WORK/'final-verification.json').write_text(json.dumps(proof,ensure_ascii=False,indent=2),encoding='utf-8')
    destination=ROOT/'Reviews/localization-conservative-20261210/final-verification.json'
    destination.write_text(json.dumps(proof,ensure_ascii=False,indent=2),encoding='utf-8')
    print('FINAL CAPTURE AND SOURCE VERIFICATION PASSED')
if __name__=='__main__':main()

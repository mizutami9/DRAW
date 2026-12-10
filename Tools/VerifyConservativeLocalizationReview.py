"""Verify approved-only edits and semantic/format guards against a frozen baseline."""
import hashlib,json
from AuditLocalizationMeaning import inventory,ROOT
from AuditLocalizationRuntimeContracts import inspect
from ReviewLocalizationRelease import player_key

WORK=ROOT/'.tmp/locale-conservative-20261210'
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def main():
    keys,en,ja,tables=inventory()
    baseline=read(WORK/'before.json')['tables']
    decisions=read(WORK/'adjudication.json')
    approved={(r['language'],r['key']):r for r in decisions['approved']}
    differences={(c,k)for c,t in tables.items()for k,v in t.items()if baseline[c][k]!=v}
    assert differences==set(approved),'Unapproved changes or missing approved change'
    for (code,key),row in approved.items():
        assert baseline[code][key]==row['before'] and tables[code][key]==row['after']
    for row in decisions['unchanged']:
        assert tables[row['language']][row['key']]==baseline[row['language']][row['key']]
    controls=read(WORK/'preserve-controls.json')
    for row in controls:assert tables[row['language']][row['key']]==row['current']
    excluded=[(c,k)for c,t in tables.items()for k in t if not player_key(k)]
    assert all(tables[c][k]==baseline[c][k]for c,k in excluded)
    issues=inspect(tables,en,keys)
    assert not issues,issues
    # Regression: this game highlights the SAFE floor, unlike the separate pillar game.
    source=(ROOT/'Assets/Scripts/StageSurvivalController.cs').read_text(encoding='utf-8-sig')
    collapse=source.split('private void CollapseUnsafeFloors()',1)[1].split('private void ',1)[0]
    pulse=source.split('private void UpdateFloorPulse()',1)[1].split('private void ',1)[0]
    assert 'bool active = safeFloors.Contains(i)' in collapse
    assert 'floors[i].Collider.enabled = active' in collapse
    assert 'foreach (int index in safeFloors)' in pulse
    assert all(t['survival_goal_sub']==t['survival_watch_floor']for t in tables.values())
    # These meaning inversions were independently confirmed, unlike score-only flags.
    assert 'TERHUBUNG' in baseline['id']['local_gamepad_disconnected']
    assert 'TERPUTUS' in tables['id']['local_gamepad_disconnected']
    assert '反射' in tables['zh-CN']['ready_room_game_14_3']
    assert '反射' in tables['zh-TW']['ready_room_game_14_3']
    report={'languages':len(tables),'playerIdsPerLanguage':len(keys),
        'playerValuesChecked':len(keys)*len(tables),'approvedChanges':len(differences),
        'unchangedCandidates':len(decisions['unchanged']),'validPolysemyControlsPreserved':len(controls),
        'excludedEditorAndDebugValuesUnchanged':len(excluded),'semanticContractIssues':issues,
        'sourceSha256':{str(p.relative_to(ROOT)).replace('\\','/'):hashlib.sha256(p.read_bytes()).hexdigest()
            for p in sorted((ROOT/'Assets/Resources/Localization').glob('*.json'))}}
    (WORK/'conservative-verification.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    print(json.dumps({k:v for k,v in report.items()if k!='sourceSha256'},indent=2))
if __name__=='__main__':main()

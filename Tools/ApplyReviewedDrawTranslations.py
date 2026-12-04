"""Apply the reviewed DRAW labels without changing localization IDs."""
import json
from pathlib import Path

root = Path(__file__).resolve().parents[1]
tables = root / "Assets/Resources/Localization"
reviewed = root / "Tools/Localization"
species = json.loads((reviewed / "SpeciesNamesReviewed.json").read_text(encoding="utf-8"))
terms = json.loads((reviewed / "AbilityControlTerms.json").read_text(encoding="utf-8"))
mouse = json.loads((reviewed / "MouseTerms.json").read_text(encoding="utf-8"))
for language, names in species.items():
    path = tables / (language + ".json")
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    updates = {}
    kinds = ["human", "cat", "bird", "turtle", "slime"]
    for kind, name in zip(kinds, names):
        for key in [kind, "species_" + kind, "ability_card_" + kind]:
            updates[key] = name
    updates["slime_body"] = names[4]
    hold, throw, scratch, grab, glide, shell, turn, spike, right = terms[language]
    for prefix, action, jump in [("", "F", "SPACE"), ("pad_", "□ / X", "× / A"),
                                 ("ps_", "□", "×"), ("xbox_", "X", "A")]:
        values = [f"{action}: {throw}", f"{action}: {scratch} / {grab}",
                  f"{jump} ({hold}): {glide}\n{action}: {grab}",
                  f"{jump} ({hold}): {shell}\n{action} ({hold}): {turn} 90°",
                  f"{action}: {spike} → " + (right if prefix else mouse[language])]
        for kind, value in zip(kinds, values):
            updates["ability_control_" + prefix + kind] = value
    if language == "ko":
        updates.update(json.loads((reviewed / "KoreanPresetCorrections.json").read_text(encoding="utf-8")))
        updates.update({"stage_object_background_smiley": "웃는 얼굴",
                        "stage_object_background_slime_blob": "슬라임 덩어리",
                        "stage_object_background_canvas": "캔버스"})
    for entry in data["entries"]:
        if entry["key"] in updates:
            entry["value"] = updates[entry["key"]]
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print("Reviewed DRAW translations applied to", len(species), "locale tables; Japanese/English unchanged.")

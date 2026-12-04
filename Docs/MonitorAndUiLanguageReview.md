# Monitor / UI language review — 2026-12-03

## Changes

- Monitor labels reload both their font and font material when the locale changes. Their available area follows the actual asymmetric inset of the black glass, including on square clocks. Description text wraps; font metrics and line height determine fitting. Clock status lights sit inside the glass.
- Shared event-driven UI presentation handles late-created labels, placeholders, locale round trips, multilingual player names and Arabic shaping. Editable input retains its original logical text and caret data. Unchanged labels reuse their previous layout.
- Stage-selection species headings, DRAW descriptions/gauges/hints and preset slot/species labels use contained layouts. Returning to the title also closes the settings/multiplayer overlays.
- Reviewed corrections cover common monitor instructions, Chinese monitor instructions, species names and keyboard/controller ability hints. These do not constitute native-language certification of every legacy machine-translated sentence.
- Arabic shaping uses the pinned MIT-licensed ArabicSupport dependency. Its notice ships under `StreamingAssets/Licenses/ArabicSupport-MIT.txt`.

## Captures and scope

- `D:/04_tiktok_game/NICODROW/UI_LANGUAGES_20261203/index.html`: 31 languages × 24 UI states. Includes title, settings/dialogs, stage-selection pages, multiplayer menus/lobby, five DRAW species, presets and gameplay/clear dialogs. Lobby names are fixtures, not a real-network test.
- `D:/04_tiktok_game/NICODROW/MONITOR_LANGUAGES_20261203/index.html`: ready-room and in-stage monitors discovered across all 45 stages, in all 31 languages. Identical boards are deduplicated and their placement count retained. Intro-blank survival monitors also have playing/failure/clear captures.
- Each gallery includes the displayed text, selected font and audit records. Monitor bounds are checked against `DoodleMonitorVisuals.GetContentRect`, rather than the outer casing. Screenshots are frozen, repeatable display states; they are not new stage-clear or real multiplayer tests.
- A pure bounds-audit rerun can reuse the previously rendered images when runtime monitor code/text are unchanged, while rendering any newly added state images.

## Release safeguards

The full product build uses IL2CPP and the normal Steam product feature set, without development/AI/demo defines. Scene processing removes internal editor/debug UI from the build copy. Runtime creation of the clear-all/trailer menus, editor-return button and AI recorder is excluded from the production path. Public character drawing remains available.

Camera reference research and framing behavior are documented in [CameraReferenceReview.md](CameraReferenceReview.md).

Released to Steam product App **5090120**, depot **5090121**, **default** branch as Build **27118126** (manifest **7923482932119829109**). Steamworks branch verification succeeded. See [SteamProductUiRelease20261203.md](SteamProductUiRelease20261203.md).

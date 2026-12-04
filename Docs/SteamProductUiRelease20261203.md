# Steam product UI release — 2026-12-03

- App: **5090120**, depot: **5090121**, branch: **default**.
- New Build: **27118126**, previous Build: **27004279**.
- Depot manifest: **7923482932119829109**.
- SteamCMD confirmed successful upload; Steamworks confirmed the default branch now points to 27118126. This changes the product build, not the store release state.
- Local artifact: `Builds/NICO DRAW Steam Product UI 20261203`.

## Validation

- Unity build succeeded, with no C# compilation errors. IL2CPP, non-development product flavor; extra feature define is `NICO_DRAW_STEAM` only.
- Production scene stripping removed four internal editor/debug elements. Clear-all button creation is absent from generated project C++; runtime creation of the trailer menu, editor-return control and AI recorder is excluded from the product path.
- Steam build validator passed. All 45 story stages are packaged. Exact source TextAssets for the 31 locales and supporting localization tables/catalogs matched the built assets. ArabicSupport MIT notice is included.
- Localization validator: 1,211 reference IDs × 31 languages passed completeness, placeholders and encoding checks.
- Camera framing (53 checks), stage camera polish (13), ricochet prediction, untimed coin collection, monitor/coin rules and UI locale regressions passed.
- UI review: **744** images, **31** languages, **0** automatic display findings.
- Monitor review: **2,263** board images plus **1,829** context images, **31** languages, **0** automatic display findings. All 45 stages were scanned; 31 contain captured monitors. Identical monitors are deduplicated.
- Representative screenshots were visually reviewed, including square clocks, Arabic, Chinese boss HP, long French failure text, DRAW hints and Korean presets. Galleries contain every captured language/state.

This is a display/build verification, not a new full playthrough or real two-PC multiplayer test. Existing translations outside the reviewed corrections have not received blanket native-language certification.

Evidence and artifact SHA-256 hashes: `.tmp/release-20261203/release-verification.json`. The broader change and capture scope is documented in [MonitorAndUiLanguageReview.md](MonitorAndUiLanguageReview.md).

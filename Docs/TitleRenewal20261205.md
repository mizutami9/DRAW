# Title sketchbook renewal — implementation record

Baseline for restoration: `6ebd00f42d638ddf7a2550f93669b808bd927be4`.

## Survey and decisions before implementation

- `GameScene.unity` contains the persistent stage, camera, character and Canvas systems. `StageManager.EnterTitle` builds a real title playground through `StageLoader.ShowTitlePlayground`. Preserve these entry points, the current BGM and all five `TitleButtonCommand` actions.
- `LocalCoopSessionManager` pairs at most **two local people per connection**; online lobbies can contain four players. Its existing START/Enter pairing, leave chords and separate DRAW sessions remain authoritative.
- P1's controller previously operated a UI cursor throughout the title. Introduce a title-only play/menu focus boundary; do not replace the gameplay input backend or online lobby implementation. Joining takes precedence over menu activation.
- Use the main orthographic camera and physical stage boundaries, with opaque left UI drawn above the world. No RenderTexture, new rendering layer, extra camera or aspect-dependent world-to-pointer conversion is necessary.
- Reuse the existing logo, scrapbook border, notebook appearance, cloud/mountain/plant sprites, stage object artwork and icon family. Keep the real box and jump-pad components. Build a smaller nonviolent playground without the previous enemy spawner or weapons.
- A newly generated, text-free graphite/paper button sprite supplies actual texture. Use one nine-slice asset with pastel tints, independent localized text and pointer/controller state feedback. The concept image is never used as the screen background.
- Keep `UnityEngine.UI.Text` with `LocalizationManager`, font fallback and Arabic presenter. Replacing this tested 31-language/RTL path with TMP just before launch would increase regression risk. The visible labels remain independent of image assets.
- Decorative actors use cloned real player components and `DrawManager.DrawingState` through the normal body/ability builder. Only these isolated actors receive scripted inputs. Never write demo drawings into player presets or alter the participating player's saved state.

## Verification and final asset inventory

Completed implementation and verification: [final report](TitleRenewalFinal20261205.md).

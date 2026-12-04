# In-stage DRAW overlay

In-stage redraw uses the current stage camera and existing drawing tools. Title DRAW retains its full-screen layout. Enter/exit transitions take 0.32 seconds using unscaled time. Only the editing avatar is frozen; stage time continues.

Tool cards drift slowly by approximately two reference pixels; the drawing sheet and warning messages stay stationary. Thickness controls are about 18% larger and the erase/undo/reset card is 22% larger. Open/close play a quiet 0.28-second synthesized air sweep through the existing SE volume control. These original generated sounds use no external audio assets.

## Ownership and lifetime

- `DrawManager.SetActive` opens/closes `StageDrawOverlay`. Its layout preserves the drawing sheet's logical 300-unit coordinate system and uses transform scaling for each local viewport.
- `StageDrawCameraFocus` restores the regular camera state before normal camera updates and applies the close-up afterwards. Close-ups are never fed back into split-screen camera sizing.
- The overlay retains each affected UI transform/visibility state and restores it on completion, cancellation, stage exit, or destruction. Movement remains blocked through the exit animation.
- Pen, eraser, thickness, species/parts, presets, reset/undo, completion, and cancellation keep their existing handlers and localization IDs. Ink, connection, unique-species, and stage-fit validation still run before completion.
- Draft changes, including species changes and preset loads, do not rebuild the live collider body. Completion/cancellation still use the existing commit/restore path.

## Online preview

`StageDrawPreviewSync` sends `draw_live_preview` gimmick messages independently of confirmed `OnlineBodyData`. The preview is visual only: it never changes saved drawings, body revisions, collider state, ability values, or confirmed ink accounting.

Changed drawings are sent at most once every 0.18 seconds, with a 0.8-second unchanged heartbeat. Messages contain a versioned, bounded binary stroke snapshot encoded as base64. Coordinates use 1/256 world-unit precision (less than 0.6 drawing pixels of positional error at the standard scale). Confirmed body data retains its existing precision and format.

Messages use the existing EOS reliable-message fragmentation path, including its 1170-byte physical-packet limit and stage/retry/session checks. Receivers validate the sender/object identity, monotonic sequence, snapshot bounds and finite coordinates. End messages and sequence checks prevent a delayed snapshot from reopening a closed preview; inactive peers expire after three seconds. Stage/retry changes clear previews.

Confirmed peer bodies are decoded using a permanently inactive, UI-free `DrawManager` owned by `StageManager`. They no longer temporarily replace a local editor's drawing/build target. `OnlinePlayerSync` can therefore apply a peer's completion during local editing; carry-related rebuild deferral is preserved.

## Validation

DRAW cursor ownership follows the editing player's input binding. An explicitly
assigned gamepad keeps its cursor; an AutoPrimary player starts without a gamepad
cursor even if an unclaimed pad is connected. Actual pad input activates it, and
mouse/keyboard activity hides it again. Reopening or restoring a panel does not
reactivate a previously created cursor merely because the panel is active.
The regression suite covers idle connected pads, device switching, reopening,
and both keyboard/gamepad assignments for local P1/P2.

Run on an isolated Unity project copy, with GameScene and resources present:

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.1.2f1\Editor\Unity.exe' `
  -batchmode -projectPath '<isolated project>' `
  -executeMethod DrawBody.EditorTools.StageDrawOverlayRegression.Run `
  -logFile '<output log>'
```

Do not add `-quit`: the runner enters Play Mode and exits after its checks. The suite covers live unfinished strokes, preservation of collider bodies, all five species' wire snapshots, invalid ink completion, preset/reset dialogs, cancellation, successful completion, local keyboard/gamepad P1/P2 combinations, concurrent local editing, peer preview/end/reordered packets, confirmed peer body updates during an unfinished local stroke, and return to title DRAW.

The network checks exercise serialization and receive/apply handlers in-process. They are not a two-machine EOS connectivity test. Captures are written to `Artifacts/stage-draw-review` when using the standard `Temp/CosmicRevivalRegressionProject` copy.

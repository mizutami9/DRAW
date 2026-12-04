# NICO DRAW AI online test

This harness launches four separate game processes. Each process owns one local
player and sends decisions through `PlayerController2D.SetScriptedInput` and
`PlayerCarryController.ApplyActionForScript`; it never moves gameplay transforms
or rigidbodies directly.

## Build

Use `PICO > Build Windows AI Online Test` in Unity. The output is
`Builds/NICO DRAW AI Test/NICO DRAW.exe`. The runtime bootstrap is compiled
only when the `NICO_DRAW_AI_TEST` build define is present, so a normal product
build cannot activate the harness even if test command-line arguments are passed.

## Run

Fast deterministic transport:

```powershell
.\Tools\RunAiOnlineTest.ps1 -Transport Direct -Stage "1-1"
```

EOS lobby and P2P transport:

```powershell
.\Tools\RunAiOnlineTest.ps1 -Transport EOS -Stage "1-1" -TimeoutMinutes 20
```

EOS runs isolate `TEMP`, `LOCALAPPDATA`, `APPDATA`, and `USERPROFILE` for every
process so Device ID accounts and PlayEveryWare's `Application.temporaryCachePath`
are independent. EOS can still map all processes on one Windows device to the
same Device ID ProductUserId; a trustworthy four-player EOS run therefore needs
four Steam/Epic authentication contexts or separate VMs/devices. Duplicate
ProductUserIds are detected as `identityCollisions` and make the run fail. The
host publishes only the temporary private room code; clients join through the
normal EOS lobby API.

Reports, telemetry, Unity logs, incidents, and screenshots are written under
`Temp/AiOnlineTests/<run-id>/`.

## Record clear videos

Build the AI test player including `AiClearVideoRecorder`, then run:

```powershell
python Tools/RecordAiClearVideos.py
```

This sequentially reruns the 19 stages with previously documented clears and
writes recordings to `D:\04_tiktok_game\NICODROW\AI_CLEAR`. Use `--stages 13-1`
to select a stage, `--attempts 1` to limit retries, or `--output` for another folder.
Each stage gets one attempt by default; unsuccessful stages are left without a
published video. Existing verified SE recordings are skipped. The script never changes game timing,
health, positions, goals, or save progression. Only the host records frames;
four separate clients still play through the existing input-driven harness.

Recordings contain the rendered game, including UI, at original speed, 30 fps,
H.264 MP4. BGM is muted without changing saved volume settings. Only the host's
AudioListener output is captured, so the AAC track contains sound effects from
one client and no OS loopback or other clients' audio. Failed attempts remain under `attempts`; a top-level
`<stage>_4P_CLEAR.mp4` is published only after all four logs show a clear arrival
and the entire MP4 decodes successfully, with a non-silent AAC audio track. The index also retains regression
failures separately: reaching clear does not prove zero bugs or four survivors.
Video arguments and the recorder are available only in `NICO_DRAW_AI_TEST` builds.

For a single runner invocation, pass `-VideoFile <absolute.mp4>` and
`-VideoFfmpeg <ffmpeg.exe>` to `RunAiOnlineTest.ps1`. It waits for video finalization
before closing the clients. `.done`, `.error`, and `.stop` suffixes coordinate
finalization; normal product builds contain no video recorder.

## Current stage coverage

The first semantic definition targets stage 1-1. It observes linked-object state
and assigns the two key deliveries to different player slots. Navigation reacts
to target position, vertical difference, ground, obstacles, gaps, and stalls;
the definition contains objectives rather than timed input playback.

The 1-1 coordinator follows the intended solution as semantic phases:

1. One player throws a teammate across the first gap to reveal the bridge.
2. All four players wait for the bridge animation, then cross it.
3. The thrower carries and throws a teammate over the tall wall to reveal the
   jump pad; all players move to the upper route.
4. Two players are assigned to the separate upper-left key platforms. They
   discard obstructing boxes through the normal carry/throw action and collect
   one key each.
5. All players gather in the right basin. The thrower sends three teammates out.
6. The last player uses the DRAW flow to create long legs and jumps out.
7. Both locks are opened and every player moves to the goal.

Positions in the definition are staging areas and object goals, not recorded
input timings. Each client continuously observes current networked state before
choosing movement, jump, grab, throw, redraw, or retry actions.

using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private bool festivalDrawingSubmitted;
        private float festivalDrawingDeadline;
        private float festivalConfirmAgainAt;
        private float festivalNextSense;
        private float festivalNextAttack;
        private float festivalJumpHoldUntil;
        private Vector2 festivalTarget;
        private int festivalAttacks;
        private int festivalRoom = -1;
        private bool festivalExitingRoom;
        private int festivalRoomsVisited;
        private bool festivalHudSeen;
        private bool festivalHudCaptured;
        private StageValueCoinChallengeController festivalCrusher;
        private readonly List<StageCollectible> festivalCoins = new();

        private static bool IsCoinFestival(string id) => id == "12-1" || id == "12-2" || id == "12-3";

        private DrawManager.DrawingState CreateFestivalDrawing()
        {
            if (slot == 1) return CreateCompactCatPreset(0.48f, fastBackLegs: true, longScratch: true);
            if (slot == 2)
            {
                if (requestedRouteStage != "12-2") return CreateStageOneTwoDrawing(false, tiny: true);
                var human = drawManager.CreateState();
                human.Species = DrawManager.Species.Human;
                human.Part = DrawManager.BodyPart.Head;
                return human;
            }
            if (slot == 0)
            {
                var state = CreateCrateSlimeDrawing();
                var outline = state.Points[DrawManager.Species.Slime][DrawManager.BodyPart.SlimeBody];
                for (int i = 0; i < 20; i++) outline.Add(new Vector2(i % 2 == 0 ? -25f : 25f, -10f));
                return state;
            }
            var bird = CreateLongGlideBirdDrawing();
            foreach (var part in bird.Points[DrawManager.Species.Bird])
            {
                if (part.Value.Count == 0) continue;
                Vector2 socket = part.Key == DrawManager.BodyPart.Torso ? Vector2.zero : part.Value[0];
                if (part.Key == DrawManager.BodyPart.LeftWing || part.Key == DrawManager.BodyPart.RightWing)
                {
                    float side = part.Key == DrawManager.BodyPart.LeftWing ? -1f : 1f;
                    part.Value.Clear();
                    part.Value.Add(socket);
                    for (int i = 0; i < 35; i++)
                        part.Value.Add(socket + new Vector2(side * 80f, i % 2 == 0 ? -25f : 25f));
                }
                else
                    for (int i = 1; i < part.Value.Count; i++)
                        if (float.IsFinite(part.Value[i].x)) part.Value[i] = socket + (part.Value[i] - socket) * 0.45f;
            }
            return bird;
        }

        private bool TryPrepareFestivalDrawing()
        {
            if (!stageManager.IsChallengeReadyRoomActive) return false;
            festivalRoom = -1;
            festivalExitingRoom = false;
            routeCheckpoint = "coin-festival-confirm-assigned-species";
            player.SetScriptedInput(0f, false);
            if (!HoldRegressionReadyRoomAutoReady) return true;
            // Initial unique slots are Human/Cat/Bird/Turtle. Free Human by
            // confirming Slime first, then free Bird by confirming Human.
            if (!festivalDrawingSubmitted && slot != 0
                && GetPlayerForSlot(0)?.CurrentSpecies != DrawManager.Species.Slime) return true;
            if (!festivalDrawingSubmitted && slot == 3
                && GetPlayerForSlot(2)?.CurrentSpecies != DrawManager.Species.Human) return true;
            if (festivalDrawingSubmitted && !stageManager.IsDrawingMode)
            {
                if (Time.unscaledTime < festivalDrawingDeadline - 4f) return true;
                HoldRegressionReadyRoomAutoReady = false;
                return true;
            }
            if (festivalDrawingSubmitted)
            {
                if (drawManager.IsActive && drawManager.CanConfirmCurrentSpecies()
                    && Time.unscaledTime >= festivalConfirmAgainAt)
                {
                    stageManager.CancelOutgoingSpeciesSwapRequest();
                    drawManager.ConfirmDrawing();
                    festivalConfirmAgainAt = Time.unscaledTime + 0.5f;
                }
                if (Time.unscaledTime < festivalDrawingDeadline) return true;
                var field = typeof(DrawManager).GetField("messageText",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                string message = (field?.GetValue(drawManager) as UnityEngine.UI.Text)?.text;
                AddSmokeCheck(false, string.Empty, "coin festival drawing was rejected: " + message
                    + $" active={drawManager.IsActive} available={drawManager.CanConfirmCurrentSpecies()}");
                stageManager.CancelDrawingMode();
                HoldRegressionReadyRoomAutoReady = false;
                return true;
            }
            if (!stageManager.CanEnterDrawingMode()) return true;
            stageManager.EnterDrawingMode();
            if (!stageManager.IsDrawingMode) return true;
            drawManager.ResetAllToDefault();
            drawManager.LoadState(CreateFestivalDrawing(), false);
            drawManager.ConfirmDrawing();
            festivalDrawingSubmitted = true;
            festivalDrawingDeadline = Time.unscaledTime + 5f;
            festivalConfirmAgainAt = Time.unscaledTime + 0.5f;
            return true;
        }

        private void DriveCoinFestival()
        {
            string id = stageManager.CurrentStageId;
            if (festivalCrusher == null && id == "12-1")
                festivalCrusher = stageLoader.LoadedStageRoot.GetComponent<StageValueCoinChallengeController>();
            int total = id == "12-1" && festivalCrusher != null ? festivalCrusher.CollectedValue : stageManager.ChallengeCollectedCount;
            int required = id == "12-1" && festivalCrusher != null ? festivalCrusher.RequiredValue : stageManager.ChallengeRequiredCollectionCount;
            lastAction = $"coins={total}/{required} attacks={festivalAttacks} room={festivalRoom}";
            if (Time.unscaledTime >= festivalNextSense)
            {
                festivalNextSense = Time.unscaledTime + 0.14f;
                ObserveFestivalHud(total, required);
                festivalTarget = ChooseFestivalTarget(id);
            }
            routeCheckpoint = id == "12-1" && slot < 2 ? "12-1-break-crates" : id + "-collect-coins";
            if (id == "12-2" && slot == 3)
            {
                DriveFestivalRoomBird();
                return;
            }
            bool seekingPad = false;
            float moveX = festivalTarget.x;
            if (id != "12-1" && player.IsGrounded && festivalTarget.y < body.position.y - 1.5f)
            {
                var support = Physics2D.Raycast(body.position, Vector2.down, 5f, 1 << 6);
                if (support.collider != null && support.collider.bounds.size.x < 28f)
                {
                    Bounds bounds = support.collider.bounds;
                    moveX = body.position.x - bounds.min.x < bounds.max.x - body.position.x
                        ? bounds.min.x - 0.8f : bounds.max.x + 0.8f;
                }
            }
            if (id != "12-1" && player.IsGrounded && festivalTarget.y > body.position.y + 1.5f)
            {
                float bestPad = float.PositiveInfinity;
                foreach (var pad in FindObjectsByType<JumpPad>(FindObjectsSortMode.None))
                {
                    Vector2 point = pad.transform.position;
                    if (point.y > body.position.y + 0.7f || point.y < body.position.y - 3f) continue;
                    float cost = Mathf.Abs(point.x - body.position.x) + Mathf.Abs(point.y - body.position.y) * 2f;
                    if (cost >= bestPad) continue;
                    bestPad = cost;
                    moveX = point.x;
                    seekingPad = true;
                }
            }
            float dx = moveX - body.position.x;
            bool jump = player.IsGrounded && Time.unscaledTime >= nextJumpAt
                && (!seekingPad && festivalTarget.y > body.position.y + 0.8f
                    || Mathf.Abs(body.linearVelocity.x) < 0.4f && Mathf.Abs(dx) > 0.5f);
            if (jump) { nextJumpAt = Time.unscaledTime + 0.65f; festivalJumpHoldUntil = Time.unscaledTime + 0.28f; }
            bool glide = player.CurrentSpecies == DrawManager.Species.Bird
                && body.position.y > festivalTarget.y && body.position.y - festivalTarget.y < 2.2f;
            player.SetScriptedInput(Mathf.Abs(dx) < 0.15f ? 0f : Mathf.Clamp(dx, -1f, 1f),
                glide || Time.unscaledTime < festivalJumpHoldUntil, jump);
            if (id != "12-1" || slot >= 2 || Time.unscaledTime < festivalNextAttack) return;
            festivalNextAttack = Time.unscaledTime + 0.55f;
            if (slot == 0 && TryFindSafeSlimeSpike(out Vector2 aim))
            {
                carry.ApplyActionForScript(false, true, aim, true);
                festivalAttacks++;
            }
            if (slot == 1 && carry.PressCatScratchForScript()) festivalAttacks++;
        }

        private Vector2 ChooseFestivalTarget(string id)
        {
            Vector2 position = body.position;
            Vector2 target = new Vector2((slot - 1.5f) * 10f, position.y);
            float best = float.PositiveInfinity;
            if (id == "12-1")
            {
                if (slot < 2)
                {
                    foreach (var crate in FindObjectsByType<StageValueCrate>(FindObjectsSortMode.None))
                    {
                        if (crate.IsBroken) continue;
                        Vector2 point = crate.transform.position;
                        float cost = Mathf.Abs(point.x - position.x) + Mathf.Abs(point.y - position.y) * 1.4f;
                        if (cost >= best) continue;
                        best = cost;
                        target = point;
                    }
                }
                else
                    foreach (var coin in FindObjectsByType<StageValueCoin>(FindObjectsSortMode.None))
                    {
                        if (coin.IsCollected) continue;
                        Vector2 point = coin.transform.position;
                        float cost = Vector2.Distance(position, point) / Mathf.Sqrt(Mathf.Max(1, coin.Value));
                        if (cost >= best) continue;
                        best = cost;
                        target = point;
                    }
                return target;
            }
            festivalCoins.Clear();
            festivalCoins.AddRange(stageLoader.LoadedStageRoot.GetComponentsInChildren<StageCollectible>());
            if (id == "12-2" && slot == 3) return position;
            foreach (var coin in festivalCoins)
            {
                if (coin == null || coin.IsCollected) continue;
                Vector2 point = coin.transform.position;
                if (Mathf.Abs(point.x) > (id == "12-2" ? 28.5f : 26f) || Mathf.Abs(point.y) > 13f) continue;
                float lane = (slot - 1f) * 18f;
                float cost = Mathf.Abs(point.x - position.x) + Mathf.Abs(point.y - position.y) * 1.6f
                    + Mathf.Abs(point.x - lane) * 0.12f;
                if (cost >= best) continue;
                best = cost;
                target = point;
            }
            return target;
        }

        private void DriveFestivalRoomBird()
        {
            Vector2 position = body.position;
            if (festivalExitingRoom)
            {
                if (Mathf.Abs(position.x) < 28.5f)
                {
                    festivalExitingRoom = false;
                    festivalRoom = -1;
                }
                else
                {
                    DriveFestivalRoomExit(position);
                    return;
                }
            }
            StageCollectible nearest = null;
            float best = float.PositiveInfinity;
            bool inRoom = Mathf.Abs(position.x) > 37.6f;
            foreach (var coin in festivalCoins)
            {
                if (coin == null || coin.IsCollected || !coin.ObjectId.Contains("room_coin")) continue;
                Vector2 point = coin.transform.position;
                int room = (point.x < 0f ? 0 : 3) + Mathf.Clamp(Mathf.RoundToInt(point.y / 10f) + 1, 0, 2);
                if ((inRoom || Mathf.Abs(position.x) > 29.5f) && festivalRoom >= 0 && room != festivalRoom) continue;
                float cost = Mathf.Abs(point.x - position.x) + Mathf.Abs(point.y - position.y) * 2f;
                if (cost >= best) continue;
                best = cost;
                nearest = coin;
                if (!inRoom) festivalRoom = room;
            }
            if (nearest == null)
            {
                if (Mathf.Abs(position.x) > 29.5f && festivalRoom >= 0)
                {
                    festivalRoomsVisited |= 1 << festivalRoom;
                    festivalExitingRoom = true;
                    DriveFestivalRoomExit(position);
                }
                else
                {
                    festivalRoom = -1;
                    SteerBirdGunTo(0f, false);
                }
                return;
            }
            Vector2 destination = nearest.transform.position;
            if (!inRoom)
            {
                float roomY = (festivalRoom % 3 - 1) * 10f;
                bool aligned = Mathf.Abs(position.y - roomY) < 0.8f;
                float x = aligned || Mathf.Abs(position.x) > 29.5f ? Mathf.Sign(destination.x) * 43f : Mathf.Sign(destination.x) * 27.5f;
                SteerFestivalBird(x, roomY, aligned);
            }
            else
                SteerFestivalBird(destination.x, destination.y,
                    position.y > destination.y && position.y - destination.y < 1.2f);
        }

        private void DriveFestivalRoomExit(Vector2 position)
        {
            float centerY = (festivalRoom % 3 - 1) * 10f;
            bool glide = Mathf.Abs(position.y - centerY) < 0.85f || Mathf.Abs(position.x) < 38f;
            float targetX = Mathf.Sign(position.x) * (glide ? 27.5f : 42.5f);
            SteerFestivalBird(targetX, centerY, glide);
        }

        private void SteerFestivalBird(float x, float y, bool glide)
        {
            bool jump = player.IsGrounded && Time.unscaledTime >= nextJumpAt
                && (y > body.position.y + 1f || Mathf.Abs(body.linearVelocity.x) < 0.4f && Mathf.Abs(x - body.position.x) > 1f);
            if (jump) { nextJumpAt = Time.unscaledTime + 0.7f; festivalJumpHoldUntil = Time.unscaledTime + 0.3f; }
            player.SetScriptedInput(Mathf.Clamp(x - body.position.x, -1f, 1f),
                glide || Time.unscaledTime < festivalJumpHoldUntil, jump);
        }

        private void ObserveFestivalHud(int total, int required)
        {
            var ui = FindFirstObjectByType<UIManager>();
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var hud = typeof(UIManager).GetField("challengeHud", flags)?.GetValue(ui) as GameObject;
            var label = typeof(UIManager).GetField("challengeProgressText", flags)?.GetValue(ui) as UnityEngine.UI.Text;
            festivalHudSeen |= hud != null && hud.activeInHierarchy && label != null && label.text.Contains("/");
            if (slot == 0 && !festivalHudCaptured && festivalHudSeen && total >= required / 2)
            {
                festivalHudCaptured = true;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(reportDirectory, "coin-counter.png"));
            }
        }

        private void CheckCoinFestivalClear()
        {
            bool crusher = stageManager.CurrentStageId == "12-1";
            int total = crusher ? festivalCrusher.CollectedValue : stageManager.ChallengeCollectedCount;
            int target = crusher ? festivalCrusher.RequiredValue : stageManager.ChallengeRequiredCollectionCount;
            AddSmokeCheck(total >= target, "host-confirmed coin target reached", "coin target did not synchronize");
            AddSmokeCheck(festivalHudSeen, "coin icon and count HUD was visible", "coin count HUD was missing");
            if (stageManager.CurrentStageId != "12-2")
            {
                StageCoinMotionSync motion = stageLoader.LoadedStageRoot.GetComponent<StageCoinMotionSync>();
                AddSmokeCheck(motion != null && (slot == 0 ? motion.SentEntries > 0 : motion.ReceivedEntries > 0),
                    "coin positions shared from host", "coin motion snapshots missing");
                if (slot != 0 && motion != null)
                {
                    AddSmokeCheck(motion.RenderChecks > 100 && motion.RenderFailures == 0,
                        "remote coin positions were not overwritten by local simulation",
                        $"coin render overrides={motion.RenderFailures} checks={motion.RenderChecks}");
                    Debug.Log($"[PICO COIN MOTION CHECK] received={motion.ReceivedEntries} renderChecks={motion.RenderChecks} overrides={motion.RenderFailures}");
                }
            }
            if (crusher && slot < 2) AddSmokeCheck(festivalAttacks > 0, "used assigned crate-breaking ability", "crate-breaking role was not exercised");
        }
    }
}

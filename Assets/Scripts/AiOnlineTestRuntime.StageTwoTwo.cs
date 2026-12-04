using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private const string TwoTwoRightPocket = "obj_04f468c787ac4ba5";
        private const string TwoTwoConveyorFish = "obj_750ed05ea94b4e56";
        private const string TwoTwoKey = "obj_3b6a1e3923c04774";
        private const string TwoTwoLeftGate = "obj_7d8f44409863414d";
        private const string TwoTwoLeftEnd = "obj_61e8be18bfc1473c";
        private const string TwoTwoLeftLedge = "obj_f4a09b68228b4688";
        private const string TwoTwoLeftTop = "obj_57506162ccd549ce";
        private const string TwoTwoMiddleLeft = "obj_4f94a7ed661a4672";
        private const string TwoTwoRightTop = "obj_ddf391d64a274633";
        private const string TwoTwoBoxFish = "obj_6608e2e6b0f442c6";
        private const string TwoTwoGroundFish = "obj_9d93f86782f441fc";
        private static readonly Vector2 TwoTwoKeyhole = new Vector2(-10.34f, 5.26f);
        private float twoTwoLaunchCooldown;
        private float twoTwoPickedUpAt;
        private float twoTwoClawReleaseAt;
        private float twoTwoClawDropX;
        private bool catStageReadyDrawingSubmitted;
        private bool catStageReadyDrawingCanceled;
        private float catStageReadyDrawingDeadline;
        private bool catStageUnexpectedReadyRedraw;

        private bool TryPrepareCatStageReadyRoom(bool allCats)
        {
            if (!stageManager.IsChallengeReadyRoomActive) return false;
            string stage = stageManager.CurrentStageId;
            if (!HoldRegressionReadyRoomAutoReady)
            {
                if (stageManager.IsDrawingMode && !catStageUnexpectedReadyRedraw)
                {
                    catStageUnexpectedReadyRedraw = true;
                    AddSmokeCheck(false, string.Empty, "DRAW reopened after the ready-room drawing was confirmed");
                    Debug.LogWarning("[PICO AI TEST] DRAW reopened after the ready-room drawing was confirmed.");
                }
                routeCheckpoint = stage + (stageManager.IsDrawingMode ? "-unexpected-ready-redraw" : "-wait-for-all-ready");
                player.SetScriptedInput(0f, false);
                return true;
            }
            routeCheckpoint = stage + "-confirm-drawing-in-ready-room";
            bool humanRole = slot == 0 && !allCats;
            if (!catStageReadyDrawingSubmitted)
            {
                if (!stageManager.CanEnterDrawingMode()) return true;
                stageManager.EnterDrawingMode();
                if (!stageManager.IsDrawingMode) return true;
                drawManager.ResetAllToDefault();
                DrawManager.DrawingState drawing = humanRole
                    ? CreateStageOneTwoDrawing(false, strong: true)
                    : CreateCompactCatPreset(0.42f + slot * 0.05f, fastBackLegs: true, longScratch: allCats);
                drawManager.LoadState(drawing, false);
                drawManager.ConfirmDrawing();
                catStageReadyDrawingSubmitted = true;
                catStageReadyDrawingDeadline = Time.unscaledTime + 3f;
                return true;
            }
            if (stageManager.IsDrawingMode)
            {
                if (Time.unscaledTime < catStageReadyDrawingDeadline) return true;
                catStageReadyDrawingCanceled = true;
                AddSmokeCheck(false, string.Empty, "the assigned ready-room drawing did not finish validation");
                stageManager.CancelDrawingMode();
                return true;
            }
            bool readyProfile = humanRole ? HasStrongThrowProfile()
                : player.CurrentSpecies == DrawManager.Species.Cat
                    && player.GetComponent<PlayerAbilityController>().CurrentProfile.CatBackLegInk > 100f;
            AddSmokeCheck(readyProfile && !catStageReadyDrawingCanceled, "confirmed the assigned drawing before pressing Ready",
                "the assigned drawing did not survive the ready-room fit check");
            HoldRegressionReadyRoomAutoReady = false;
            return true;
        }

        private void DriveStageTwoTwo()
        {
            if (!TryGetObject(TwoTwoRightPocket, out _) || !TryGetObject(TwoTwoLeftGate, out _)) return;
            Vector2 position = body.position;
            if (IsObjectActive(TwoTwoRightPocket))
            {
                routeCheckpoint = "2-2-right-pocket";
                if (slot == 1 && IsObjectActive(TwoTwoGroundFish) && position.y < 2f)
                    DriveTwoTwoToX(29.5f);
                else
                    DriveTwoTwoThrow(1, 33.4f, new Vector2(33.5f, 11f), new Vector2(33.5f, 11f), 6f);
                return;
            }
            AddSmokeCheck(true, "collected the fish in the right pocket", string.Empty);

            if (slot == 1 && IsObjectActive(TwoTwoConveyorFish))
            {
                routeCheckpoint = "2-2-right-conveyor";
                DriveTwoTwoToX(64.15f, position.x < 35f);
                return;
            }

            if (IsObjectActive(TwoTwoLeftGate))
            {
                routeCheckpoint = "2-2-left-keyhole";
                if (slot == 0) DriveTwoTwoKey();
                else DriveTwoTwoToX(slot == 2 ? -10.4f : slot == 3 ? 8.2f : 12f);
                return;
            }
            AddSmokeCheck(true, "unlocked the left gate with the key", string.Empty);

            if (IsObjectActive(TwoTwoLeftEnd) && slot == 2)
            {
                routeCheckpoint = "2-2-left-end";
                DriveTwoTwoToX(-25.5f);
                return;
            }

            if (IsObjectActive(TwoTwoLeftLedge))
            {
                routeCheckpoint = "2-2-left-outer-ledge";
                DriveTwoTwoThrow(2, -14.45f, new Vector2(-13.5f, 8.5f), new Vector2(-13.5f, 8.5f), 6.5f);
                return;
            }

            if (IsObjectActive(TwoTwoLeftTop))
            {
                routeCheckpoint = "2-2-over-the-left-roof";
                // The outer wall divides the two left ledges. Reach the higher
                // fish from the roof inside the wall, then drop off its left lip.
                DriveTwoTwoThrow(3, 7.3f, new Vector2(4.8f, 14.5f), new Vector2(-10f, 10f), 12.7f);
                return;
            }

            if (IsObjectActive(TwoTwoMiddleLeft))
            {
                routeCheckpoint = "2-2-left-inner-ledge";
                if (slot == 1 && position.y >= 10f && position.x < 5.1f)
                    DriveTwoTwoToX(4.65f, false);
                else
                    DriveTwoTwoThrow(1, 7.7f, new Vector2(5.15f, 10f), new Vector2(-5.5f, 8.5f), 7.5f);
                return;
            }

            if (IsObjectActive(TwoTwoRightTop))
            {
                routeCheckpoint = "2-2-upper-right-ledge";
                DriveTwoTwoThrow(3, 14.2f, new Vector2(20.2f, 20f), new Vector2(33.5f, 16f), 15f);
                return;
            }

            if (IsObjectActive(TwoTwoBoxFish))
            {
                routeCheckpoint = "2-2-fish-behind-boxes";
                if (slot == 1 && position.y > 12.3f)
                {
                    DriveTwoTwoToX(16.7f, false);
                    return;
                }
                if (slot == 1 && position.y > 6.2f && position.x >= 15.4f && position.x <= 19.1f)
                {
                    DriveTwoTwoToX(22f, false);
                    return;
                }
                if (slot == 1 && position.x > 19.1f && position.y > 5.6f)
                {
                    DriveTwoTwoThroughBoxes();
                    return;
                }
                DriveTwoTwoThrow(1, 7.75f, new Vector2(28.5f, 10.6f), new Vector2(29f, 6.5f), 6.2f);
                return;
            }

            routeCheckpoint = "2-2-remaining-fish";
            foreach (StageEditorObject marker in objects.Values)
            {
                if (marker == null || marker.type != StageObjectType.CollectibleFish || !marker.gameObject.activeInHierarchy) continue;
                DriveTwoTwoToX(marker.transform.position.x);
                return;
            }
            player.SetScriptedInput(0f, false);
        }

        private void DriveTwoTwoKey()
        {
            if (!TryGetObject(TwoTwoKey, out StageEditorObject key)) return;
            Vector2 position = body.position;
            if (!carry.IsHoldingTarget(key.transform))
            {
                if (carry.IsHolding) carry.ForceDrop();
                Vector2 keyPosition = key.transform.position;
                DriveTwoTwoToX(keyPosition.x);
                if (Vector2.Distance(position, keyPosition) < 1.85f && Time.unscaledTime >= nextActionAt)
                {
                    nextActionAt = Time.unscaledTime + 0.18f;
                    carry.TryPickupForScript(key.transform);
                }
                return;
            }

            DriveTwoTwoToX(-8.85f);
            if (Mathf.Abs(position.x + 8.85f) > 0.28f) return;
            if (player.FacingDirection > 0)
            {
                player.SetScriptedInput(-0.18f, false);
                return;
            }
            if (position.y < 1.1f)
            {
                bool jump = player.IsGrounded && Time.unscaledTime >= nextJumpAt;
                if (jump) nextJumpAt = Time.unscaledTime + 0.45f;
                player.SetScriptedInput(0f, true, jump);
                return;
            }
            Vector2 anchor = player.GetComponent<BodyBuilder>().GetCarryAnchorWorld(-1);
            Vector2 aim = TwoTwoKeyhole - anchor;
            aim.y += 0.85f;
            if (carry.ThrowHeldForScript(aim))
            {
                AddSmokeCheck(true, "threw the key toward the left keyhole", string.Empty);
                nextActionAt = Time.unscaledTime + 0.8f;
            }
        }

        private void DriveTwoTwoThrow(int receiverSlot, float launchX, Vector2 aim, Vector2 fish, float steerHeight)
        {
            Vector2 position = body.position;
            if (slot == receiverSlot)
            {
                if (player.IsGrounded && Mathf.Abs(position.x - fish.x) < 0.5f
                    && position.y < fish.y - 0.55f && position.y > fish.y - 1.5f)
                {
                    JumpStageOneTwo(0f, 0.45f);
                    return;
                }
                if (position.y > steerHeight || position.y > steerHeight - 0.85f && player.IsGrounded)
                    DriveTwoTwoToX(fish.x, false);
                else if (position.y > 2f && !player.IsGrounded)
                    player.SetScriptedInput(0f, false);
                else
                    DriveTwoTwoToX(launchX + (aim.x >= launchX ? 0.65f : -0.65f));
                return;
            }
            if (slot != 0)
            {
                float waitX = slot == 2 && !IsObjectActive(TwoTwoLeftLedge) ? -15.2f
                    : slot == 1 ? 12.6f : slot == 2 ? -10.6f : 9.6f;
                DriveTwoTwoToX(waitX);
                return;
            }

            PlayerController2D receiver = GetPlayerForSlot(receiverSlot);
            if (receiver == null) return;
            if (carry.IsHolding && !carry.IsHoldingTarget(receiver.transform)) carry.ForceDrop();
            int facing = aim.x >= launchX ? 1 : -1;
            if (carry.IsHoldingTarget(receiver.transform))
            {
                DriveTwoTwoToX(launchX);
                if (Mathf.Abs(position.x - launchX) > 0.24f || Mathf.Abs(body.linearVelocity.x) > 2f
                    || Time.unscaledTime - twoTwoPickedUpAt < 0.24f) return;
                if (player.FacingDirection != facing)
                {
                    player.SetScriptedInput(facing * 0.18f, false);
                    return;
                }
                Vector2 anchor = player.GetComponent<BodyBuilder>().GetCarryAnchorWorld(facing);
                Vector2 release = aim - anchor;
                release.y += 0.03f * Mathf.Abs(release.x);
                if (carry.ThrowHeldForScript(release))
                {
                    twoTwoLaunchCooldown = Time.unscaledTime + 1.15f;
                    AddSmokeCheck(true, $"threw player {receiverSlot + 1} at {routeCheckpoint}", string.Empty);
                }
                return;
            }

            Vector2 other = receiver.transform.position;
            DriveTwoTwoToX(Mathf.Abs(other.x - launchX) <= 2.4f ? other.x - facing * 0.6f : launchX);
            if (Time.unscaledTime >= twoTwoLaunchCooldown && Time.unscaledTime >= nextActionAt
                && other.y < 1.85f && Vector2.Distance(position, other) < 1.8f)
            {
                nextActionAt = Time.unscaledTime + 0.16f;
                if (carry.TryPickupForScript(receiver.transform))
                    twoTwoPickedUpAt = Time.unscaledTime;
            }
        }

        private void DriveTwoTwoThroughBoxes()
        {
            Vector2 position = body.position;
            if (twoTwoClawReleaseAt > 0f)
            {
                DriveTwoTwoToX(twoTwoClawDropX, false);
                if (Mathf.Abs(position.x - twoTwoClawDropX) < 0.25f || Time.unscaledTime >= twoTwoClawReleaseAt)
                {
                    carry.SetSlimeAttachmentForScript(false);
                    twoTwoClawReleaseAt = 0f;
                    nextActionAt = Time.unscaledTime + 0.35f;
                }
                return;
            }
            bool aboveFish = Mathf.Abs(position.x - 29f) < 0.7f && position.y > 7.45f;
            if (aboveFish && player.FacingDirection > 0 && Time.unscaledTime >= nextActionAt)
            {
                player.SetScriptedInput(-0.16f, false);
                return;
            }
            DriveTwoTwoToX(29f, Time.unscaledTime < nextActionAt);
            if (Mathf.Abs(body.linearVelocity.x) < 1f && Time.unscaledTime >= nextActionAt
                && carry.SetSlimeAttachmentForScript(true))
            {
                twoTwoClawReleaseAt = Time.unscaledTime + 0.4f;
                twoTwoClawDropX = Mathf.Max(19.3f, position.x - (aboveFish ? 1.25f : 2.2f));
                AddSmokeCheck(true, "used the cat claws to move a box", string.Empty);
            }
        }

        private void DriveTwoTwoToX(float target, bool jumpOverObstacles = true)
        {
            float delta = target - body.position.x;
            float steering = Mathf.Abs(delta) < 0.13f ? 0f
                : Mathf.Clamp(delta * 0.95f - body.linearVelocity.x * 0.065f, -1f, 1f);
            bool jump = jumpOverObstacles && Mathf.Abs(delta) > 1.05f && player.IsGrounded
                && Time.unscaledTime >= nextJumpAt
                && (HasSolidAhead(Mathf.Sign(delta)) || Mathf.Abs(body.linearVelocity.x) < 0.6f);
            if (jump) nextJumpAt = Time.unscaledTime + 0.45f;
            player.SetScriptedInput(steering, jump || Time.unscaledTime < nextJumpAt - 0.21f, jump);
        }
    }
}

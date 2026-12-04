using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private const string BlastBridgeOne = "obj_9340c1c8862442a3";
        private const string BlastBridgeTwo = "obj_5efd9cbbb6b34f2c";
        private const string BlastUpperGate = "obj_e89fd5b8988e4c37";
        private const string BlastExitFloor = "obj_c6084f603a974d91";
        private StageBeamEmitter blastUpperLaser;
        private bool blastWasThrown;
        private bool blastAtFirstPlatform;
        private bool blastClearedShaft;
        private bool blastAtSecondPlatform;
        private bool blastReachedRightRoof;
        private bool blastFirstButtonReady;
        private bool blastSecondButtonReady;
        private bool blastSawTurtleAboveGate;
        private bool blastSawTurtlePastSecondBlast;
        private bool blastSawTurtlePastUpperDoor;
        private bool blastBombSweepRight = true;
        private float blastCheckHazardsAt;
        private bool blastNearbyHazard;
        private bool blastCheckedPendingBombs;
        private bool blastWaitingOnFinalFloor;
        private bool blastRejoinedFromRoof;
        private float blastExitOpenedAt = -1f;
        private float blastFirstAlignmentSince = -1f;
        private float blastThrownAt;

        private void DriveTurtleBlastCourse()
        {
            if (slot == 3) DriveBlastTurtle();
            else DriveBlastHuman();
        }

        private void DriveBlastTurtle()
        {
            Vector2 position = body.position;
            if (!blastClearedShaft)
            {
                if (blastAtFirstPlatform && position.y > 12.35f) blastClearedShaft = true;
                else if (blastAtFirstPlatform)
                {
                    routeCheckpoint = "4-2-shell-vertical-for-first-blast";
                    player.SetScriptedInput(0f, true, false, true);
                    if (player.IsGrounded && (position.y < 0.9f
                        || position.y < 3.5f && Mathf.Abs(position.x - 1f) > 0.19f))
                    {
                        blastAtFirstPlatform = false;
                        if (position.y < 0.9f) blastWasThrown = false;
                    }
                    return;
                }
                else
                {
                    routeCheckpoint = "4-2-land-on-first-one-way-platform";
                    if (position.y > 1.85f && (body.linearVelocity.y > 4f || position.x > -1.8f))
                        blastWasThrown = true;
                    MoveLaserPlayerTo(blastWasThrown ? 1f : -2.65f, false);
                    if (blastWasThrown && player.IsGrounded && position.y > 1.55f
                        && Mathf.Abs(position.x - 1f) < 0.085f && Mathf.Abs(body.linearVelocity.x) < 0.35f)
                        blastAtFirstPlatform = true;
                    return;
                }
            }
            if (!blastReachedRightRoof)
            {
                if (blastAtSecondPlatform && position.x > 21.8f && position.y > 10.5f)
                    blastReachedRightRoof = true;
                else if (blastAtSecondPlatform)
                {
                    routeCheckpoint = "4-2-shell-for-second-blast";
                    bool flying = position.x > 15.25f && position.y > 13.2f;
                    MoveLaserPlayerTo(28.7f, !flying);
                    if (position.x < 20f && position.y < 10f && player.IsGrounded)
                        blastAtSecondPlatform = false;
                    return;
                }
                else
                {
                    routeCheckpoint = "4-2-travel-to-second-one-way-platform";
                    MoveLaserPlayerTo(14.28f, false);
                    if (Mathf.Abs(position.x - 14.28f) < 0.18f && position.y > 12.05f
                        && player.IsGrounded && Mathf.Abs(body.linearVelocity.x) < 0.45f)
                        blastAtSecondPlatform = true;
                    return;
                }
            }
            if (blastUpperLaser == null && TryGetObject("obj_c88c8a1264334bb0", out StageEditorObject laser))
                blastUpperLaser = laser.GetComponent<StageBeamEmitter>();
            bool upperLaserThreat = position.x > 22.65f && position.x < 54f && blastUpperLaser != null
                && blastUpperLaser.PulseIsImminentOrActive;
            if (!IsObjectActive(BlastBridgeOne) || position.x < 29f)
            {
                routeCheckpoint = "4-2-open-first-lower-bridge";
                MoveLaserPlayerTo(29.18f, upperLaserThreat);
                return;
            }

            if (!IsObjectActive(BlastBridgeTwo) || position.x < 56.7f)
            {
                routeCheckpoint = "4-2-cross-upper-laser-and-open-second-bridge";
                bool gateClosed = IsObjectActive(BlastUpperGate) && position.x < 42.75f;
                MoveLaserPlayerTo(gateClosed ? 39.65f : 56.95f,
                    upperLaserThreat || gateClosed && position.x > 39.3f || BlastNearbyHazard(position));
                return;
            }

            bool exitOpened = BlastFloorIsBroken();
            if (exitOpened && blastExitOpenedAt < 0f) blastExitOpenedAt = Time.unscaledTime;
            routeCheckpoint = exitOpened ? "4-2-reunite-with-humans" : "4-2-shell-on-breakable-roof";
            if (exitOpened && position.y < 3.5f)
            {
                blastRejoinedFromRoof |= blastWaitingOnFinalFloor && position.x > 60f;
                bool bombsStillFalling = position.x > 55f && position.x < 92f
                    && (Time.unscaledTime - blastExitOpenedAt < 8f || BlastNearbyHazard(position, true));
                MoveLaserPlayerTo(94.4f, bombsStillFalling);
                return;
            }
            blastWaitingOnFinalFloor |= position.x > 77.05f;
            if (position.x < 76.4f && position.y > 9f && player.IsGrounded)
                blastWaitingOnFinalFloor = false;
            MoveLaserPlayerTo(81.05f, blastWaitingOnFinalFloor || BlastNearbyHazard(position));
        }

        private void DriveBlastHuman()
        {
            PlayerController2D turtle = GetPlayerForSlot(3);
            if (turtle == null) return;
            Vector2 position = body.position;
            Vector2 turtlePosition = turtle.transform.position;
            bool alignedTurtle = turtlePosition.y > 1.7f && turtlePosition.y < 3.5f
                && Mathf.Abs(turtlePosition.x - 1f) < 0.17f && turtle.IsTurtleShelled
                && Mathf.Abs(Mathf.DeltaAngle(turtle.transform.eulerAngles.z, 0f)) > 45f;
            if (!alignedTurtle) blastFirstAlignmentSince = -1f;
            else if (blastFirstAlignmentSince < 0f) blastFirstAlignmentSince = Time.unscaledTime;
            bool readyToLight = blastFirstAlignmentSince >= 0f && Time.unscaledTime - blastFirstAlignmentSince > 0.3f;
            blastFirstButtonReady |= readyToLight;
            blastSawTurtleAboveGate |= turtlePosition.y > 12.4f && turtlePosition.x > 2f;
            blastSecondButtonReady |= turtlePosition.x > 13.8f && turtlePosition.x < 15.1f
                && turtlePosition.y > 12f && turtle.IsTurtleShelled;
            blastSawTurtlePastSecondBlast |= turtlePosition.x > 22f && turtlePosition.y > 11f;
            blastSawTurtlePastUpperDoor |= turtlePosition.x > 43.4f && turtlePosition.y > 11f;

            if (slot == 0 && blastWasThrown && !blastSawTurtleAboveGate && turtlePosition.y < 0.9f
                && Time.unscaledTime - blastThrownAt > 2f)
                blastWasThrown = false;
            if (slot == 0 && !blastWasThrown && !blastSawTurtleAboveGate && !readyToLight)
            {
                routeCheckpoint = "4-2-throw-turtle-on-first-platform";
                if (carry.IsHoldingTarget(turtle.transform))
                {
                    MoveBlastHuman(-1.95f, position.x < -3.4f && Mathf.Abs(body.linearVelocity.x) < 1f);
                    if (Mathf.Abs(position.x + 1.95f) < 0.3f && Time.unscaledTime >= nextActionAt)
                    {
                        blastWasThrown = carry.ThrowHeldForScript(new Vector2(0.13f, 1f));
                        if (blastWasThrown) blastThrownAt = Time.unscaledTime;
                    }
                    return;
                }
                float approachX = turtlePosition.x - 0.75f;
                bool jumpToTurtle = position.x < -7.2f && approachX > -7f
                    || position.x < approachX - 1f && Mathf.Abs(body.linearVelocity.x) < 1f;
                MoveBlastHuman(approachX, jumpToTurtle);
                if (Vector2.Distance(position, turtlePosition) < 2.1f && carry.TryPickupForScript(turtle.transform))
                    nextActionAt = Time.unscaledTime + 0.15f;
                return;
            }
            if (slot == 1 && !blastSawTurtleAboveGate)
            {
                routeCheckpoint = "4-2-press-left-dynamite-button";
                float waitingX = position.x < -7.25f ? -9.65f : -5.55f;
                MoveBlastHuman(readyToLight ? -10.5f : waitingX,
                    readyToLight && position.x > -8.15f && position.x < -5.75f);
                return;
            }
            if (slot == 2 && !blastFirstButtonReady)
            {
                routeCheckpoint = "4-2-leave-room-for-first-throw";
                float waitingX = position.x < -7.3f ? -9.05f : 7.8f;
                MoveBlastHuman(waitingX, position.x < waitingX - 2f && Mathf.Abs(body.linearVelocity.x) < 0.8f);
                return;
            }
            if (!BlastBridgeReady(BlastBridgeOne) && !blastSawTurtlePastSecondBlast)
            {
                routeCheckpoint = "4-2-wait-for-turtle-at-second-blast";
                float waitingX = slot == 2 && blastSecondButtonReady ? 13f : slot == 1 ? 9.6f : slot == 2 ? 11.1f : 10.3f;
                MoveBlastHuman(waitingX, position.x < -7.2f
                    || position.x < waitingX - 2f && Mathf.Abs(body.linearVelocity.x) < 0.8f);
                return;
            }
            if (!BlastBridgeReady(BlastBridgeOne))
            {
                routeCheckpoint = "4-2-wait-for-first-lower-bridge";
                MoveBlastHuman(12.25f - slot * 0.8f, position.x > -9.1f && position.x < -6.8f);
                return;
            }

            if (slot == 1 && !blastSawTurtlePastUpperDoor)
            {
                routeCheckpoint = "4-2-hold-upper-gate-button";
                bool stepUp = position.y < 1.65f && position.x > 27f && position.x < 32f;
                MoveBlastHuman(31.6f, stepUp);
                return;
            }
            if (!BlastBridgeReady(BlastBridgeTwo))
            {
                routeCheckpoint = "4-2-wait-for-second-lower-bridge";
                MoveBlastHuman(33.4f - slot * 1.3f, false);
                return;
            }

            bool exitOpened = BlastFloorIsBroken();
            routeCheckpoint = exitOpened ? "4-2-goal-together" : "4-2-drop-bombs-on-breakable-floor";
            float targetX = 94.4f;
            if (!exitOpened)
            {
                float leftButton = 75.3f + slot * 4f;
                float rightButton = leftButton + 3f;
                if (position.x >= rightButton - 0.2f) blastBombSweepRight = false;
                if (position.x <= leftButton + 0.2f) blastBombSweepRight = true;
                targetX = blastBombSweepRight ? rightButton : leftButton;
            }
            MoveBlastHuman(targetX, position.x > 54.2f && position.x < 56.1f);
        }

        private void MoveBlastHuman(float targetX, bool jump)
        {
            if (targetX > -7f && body.position.x < -7.05f && Time.unscaledTime >= nextJumpAt)
            {
                if (!player.IsGrounded && body.position.y > -0.7f)
                {
                    player.SetScriptedInput(0f, false);
                    return;
                }
                if (player.IsGrounded && body.position.x < -9.22f)
                {
                    MoveLaserPlayerTo(-9f, false);
                    return;
                }
                jump = true;
            }
            jump |= targetX > body.position.x + 1f && Mathf.Abs(body.linearVelocity.x) < 0.7f;
            if (jump && player.IsGrounded && Time.unscaledTime >= nextJumpAt)
            {
                nextJumpAt = Time.unscaledTime + 0.55f;
                player.SetScriptedInput(Mathf.Sign(targetX - body.position.x), true, true);
            }
            else MoveLaserPlayerTo(targetX, false);
        }

        private bool BlastFloorIsBroken()
        {
            return TryGetObject(BlastExitFloor, out StageEditorObject floor)
                && floor.TryGetComponent(out StageBombBreakableWall wall) && wall.IsBroken;
        }

        private bool BlastBridgeReady(string id)
        {
            return TryGetObject(id, out StageEditorObject bridge) && bridge.gameObject.activeInHierarchy
                && bridge.transform.localScale.x >= 0.99f;
        }

        private bool BlastNearbyHazard(Vector2 position, bool includePending = false)
        {
            if (Time.unscaledTime < blastCheckHazardsAt && blastCheckedPendingBombs == includePending)
                return blastNearbyHazard;
            blastCheckHazardsAt = Time.unscaledTime + 0.08f;
            blastCheckedPendingBombs = includePending;
            blastNearbyHazard = false;
            foreach (StageBomb bomb in FindObjectsByType<StageBomb>(FindObjectsSortMode.None))
            {
                Vector2 offset = (Vector2)bomb.transform.position - position;
                float reach = bomb.BlastRadius + (includePending ? 3.8f : 1.35f);
                if (includePending ? Mathf.Abs(offset.x) < reach : bomb.RemainingFuseSeconds < 0.85f && offset.sqrMagnitude < reach * reach)
                    return blastNearbyHazard = true;
            }
            foreach (StageMissileProjectile missile in FindObjectsByType<StageMissileProjectile>(FindObjectsSortMode.None))
                if (((Vector2)missile.transform.position - position).sqrMagnitude < 18f)
                    return blastNearbyHazard = true;
            return blastNearbyHazard;
        }

        private void CheckTurtleBlastClear()
        {
            if (slot == 0)
                AddSmokeCheck(blastWasThrown, "threw the turtle onto its first platform", "the initial turtle throw was not observed");
            if (slot == 3)
            {
                AddSmokeCheck(blastClearedShaft && blastReachedRightRoof,
                    "cleared both dynamite launches as the turtle", "the turtle missed a dynamite launch");
                AddSmokeCheck(blastRejoinedFromRoof, "dropped through the broken floor to the lower team",
                    "the turtle did not reach the lower team through the broken floor");
            }
            AddSmokeCheck(IsObjectActive(BlastBridgeOne) && IsObjectActive(BlastBridgeTwo),
                "opened both bridges from the upper route", "a lower bridge remained closed");
            bool allHitsSynced = TryGetObject(BlastExitFloor, out StageEditorObject floor)
                && floor.TryGetComponent(out StageBombBreakableWall wall) && wall.IsBroken && wall.CurrentHits == 30;
            AddSmokeCheck(allHitsSynced, "observed all 30 bomb hits and the broken floor", "the 30-hit floor did not open");
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private const string LaserPlatform = "4-1-coop-upper-platform";
        private const string LaserGate = "4-1-coop-goal-gate";
        private StageBeamEmitter[] turtleLasers;
        private bool turtleFirstShell;
        private bool turtleSecondShell;
        private bool turtleRedrawn;
        private bool turtleThrown;
        private bool turtleShielded;
        private float turtleHighestPlatformX;
        private bool turtlePlatformResetObserved;
        private bool turtleResetButtonCleared;
        private bool turtleOnDriveButton;
        private int turtleCrossingBeam;

        private DrawManager.DrawingState CreateLaserTurtleDrawing(bool wide)
        {
            DrawManager.DrawingState state = drawManager.CreateState();
            state.Species = DrawManager.Species.Turtle;
            state.Part = DrawManager.BodyPart.Torso;
            foreach (KeyValuePair<DrawManager.BodyPart, List<Vector2>> part in state.Points[DrawManager.Species.Turtle])
            {
                if (part.Value.Count == 0) continue;
                bool head = part.Key == DrawManager.BodyPart.Head;
                Vector2 origin = head ? part.Value[0] : Vector2.zero;
                float width = wide && !head ? 3.1f : 0.36f + slot * 0.014f;
                for (int i = 0; i < part.Value.Count; i++)
                {
                    Vector2 point = part.Value[i];
                    if (float.IsNaN(point.x)) continue;
                    point -= origin;
                    part.Value[i] = origin + new Vector2(point.x * width, point.y * (wide ? 0.78f : 0.56f));
                }
            }
            return state;
        }

        private bool TryPrepareTurtleLaserStart()
        {
            if (turtleRedrawn || body.position.y < -3f || player.CurrentSpecies == DrawManager.Species.Turtle
                && !stageManager.IsDrawingMode)
                return false;
            routeCheckpoint = "4-1-confirm-starting-turtle";
            if (!stageManager.IsDrawingMode)
            {
                if (!stageManager.IsGameplayActive || !player.ControlsEnabled) return true;
                MoveLaserPlayerTo(-4.2f, false);
                if (!stageManager.CanEnterDrawingMode()) return true;
                stageManager.EnterDrawingMode();
            }
            if (!stageManager.IsDrawingMode || Time.unscaledTime < nextActionAt) return true;
            nextActionAt = Time.unscaledTime + 0.6f;
            drawManager.LoadState(CreateLaserTurtleDrawing(false), false);
            drawManager.ConfirmDrawing();
            return true;
        }

        private void DriveTurtleLaserCourse()
        {
            if (turtleLasers == null)
                turtleLasers = FindObjectsByType<StageBeamEmitter>(FindObjectsSortMode.None);
            Vector2 position = body.position;
            if (position.y > -3.9f)
            {
                routeCheckpoint = "4-1-first-laser-lane";
                bool shell = position.x > -1f && position.x < 24.55f && TurtlePulseThreat(position, true);
                turtleFirstShell |= player.IsTurtleShelled;
                MoveLaserPlayerTo(25f, shell);
                return;
            }
            if (position.y > -9.5f)
            {
                routeCheckpoint = "4-1-second-laser-lane";
                bool shell = position.x > -2.45f && TurtlePulseThreat(position, false);
                turtleSecondShell |= player.IsTurtleShelled;
                MoveLaserPlayerTo(-3.05f, shell);
                return;
            }

            if (!turtleRedrawn)
            {
                routeCheckpoint = "4-1-redraw-third-lane";
                if (position.y > -22.65f || !player.IsGrounded)
                {
                    MoveLaserPlayerTo(-6.55f, false);
                    return;
                }
                player.SetScriptedInput(0f, false);
                if (Time.unscaledTime < nextActionAt || !stageManager.CanEnterDrawingMode()) return;
                stageManager.EnterDrawingMode();
                if (!stageManager.IsDrawingMode) return;
                drawManager.ResetAllToDefault();
                drawManager.LoadState(slot == 3 ? CreateLaserTurtleDrawing(true) : CreateStageOneTwoDrawing(false, strong: true), false);
                drawManager.ConfirmDrawing();
                turtleRedrawn = true;
                nextActionAt = Time.unscaledTime + 0.5f;
                return;
            }

            if (stageManager.IsDrawingMode || !TryGetObject(LaserPlatform, out StageEditorObject platform)) return;
            turtleHighestPlatformX = Mathf.Max(turtleHighestPlatformX, platform.transform.position.x);
            turtlePlatformResetObserved |= turtleHighestPlatformX > 2f && platform.transform.position.x < 0.55f;
            if (slot == 3) DriveLaserPlatform(platform);
            else DriveLaserFloor(platform);
        }

        private bool TurtlePulseThreat(Vector2 position, bool firstLane)
        {
            foreach (StageBeamEmitter emitter in turtleLasers)
            {
                Vector3 source = emitter.transform.position;
                if (firstLane ? source.y < 0f || Mathf.Abs(source.x - position.x) > 1.3f : source.y < -7f || source.y > 0f)
                    continue;
                if (emitter.PulseIsImminentOrActive) return true;
            }
            return false;
        }

        private void DriveLaserPlatform(StageEditorObject platform)
        {
            Vector2 position = body.position;
            if (position.x > 65f)
            {
                routeCheckpoint = "4-1-turtle-to-goal";
                MoveLaserPlayerTo(75f, false);
                return;
            }
            if (position.y < -21f)
            {
                routeCheckpoint = "4-1-turtle-await-throw";
                MoveLaserPlayerTo(-0.9f, false);
                return;
            }

            if (turtlePlatformResetObserved && !turtleResetButtonCleared)
            {
                routeCheckpoint = "4-1-step-off-and-rearm-drive-button";
                MoveLaserPlayerTo(platform.transform.position.x + 4.75f, false);
                turtleResetButtonCleared = position.x > platform.transform.position.x + 4.55f;
                turtleOnDriveButton = false;
                return;
            }

            if (turtlePlatformResetObserved && turtleResetButtonCleared && platform.transform.position.x < 1.1f
                && (GetPlayerForSlot(1)?.transform.position.x < 7f || GetPlayerForSlot(2)?.transform.position.x < 3f))
            {
                routeCheckpoint = "4-1-wait-for-lower-team";
                MoveLaserPlayerTo(platform.transform.position.x + 4.75f, false);
                return;
            }

            routeCheckpoint = "4-1-turtle-drive-shield";
            float error = platform.transform.position.x - position.x;
            if (platform.transform.position.x < 1.2f && Mathf.Abs(error) > 1f)
                turtleOnDriveButton = false;
            turtleOnDriveButton |= Mathf.Abs(error) < 0.4f;
            MoveLaserPlayerTo(platform.transform.position.x, turtleOnDriveButton);
            if (player.IsTurtleShelled && platform.transform.position.x > 10f)
                turtleShielded |= TurtleBeamBlocked(12f);
        }

        private void DriveLaserFloor(StageEditorObject platform)
        {
            Vector2 position = body.position;
            if (slot == 0 && turtleHighestPlatformX < 0.65f)
            {
                routeCheckpoint = "4-1-throw-turtle-onto-platform";
                PlayerController2D turtle = GetPlayerForSlot(3);
                if (turtle == null || turtle.CurrentSpecies != DrawManager.Species.Turtle) return;
                if (carry.IsHoldingTarget(turtle.transform))
                {
                    MoveLaserPlayerTo(-1.8f, false);
                    if (Time.unscaledTime < nextActionAt || Mathf.Abs(position.x + 1.8f) > 0.36f) return;
                    turtleThrown |= carry.ThrowHeldForScript(new Vector2(0.055f, 1f));
                    nextActionAt = Time.unscaledTime + 0.9f;
                    return;
                }
                if (turtle.transform.position.y > -23.15f || Time.unscaledTime < nextActionAt)
                {
                    player.SetScriptedInput(0f, false);
                    return;
                }
                float approachX = turtle.transform.position.x - 0.8f;
                if (position.x < approachX - 1.25f && player.IsGrounded && Mathf.Abs(body.linearVelocity.x) < 1f
                    && Time.unscaledTime >= nextJumpAt)
                {
                    nextJumpAt = Time.unscaledTime + 0.7f;
                    player.SetScriptedInput(1f, true, true);
                }
                else MoveLaserPlayerTo(approachX, false);
                if (Vector2.Distance(position, turtle.transform.position) < 4.2f
                    && carry.TryPickupForScript(turtle.transform))
                    nextActionAt = Time.unscaledTime + 0.16f;
                return;
            }

            if (!turtlePlatformResetObserved)
            {
                bool canPressReset = slot == 1 && turtleHighestPlatformX > 2.05f;
                if (slot != 0)
                {
                    routeCheckpoint = canPressReset ? "4-1-press-platform-reset" : "4-1-leave-room-for-turtle-throw";
                    if (canPressReset && position.x > -7.7f && player.IsGrounded && Mathf.Abs(body.linearVelocity.x) < 1f
                        && Time.unscaledTime >= nextJumpAt)
                    {
                        nextJumpAt = Time.unscaledTime + 0.7f;
                        player.SetScriptedInput(-1f, true, true);
                    }
                    else MoveLaserPlayerTo(canPressReset ? -8.55f : slot == 1 ? -5.7f : -5.25f, false);
                    return;
                }
                routeCheckpoint = "4-1-wait-for-platform-reset";
                MoveLaserPlayerTo(0f, false);
                return;
            }

            string itemId = slot == 2 ? "4-1-coop-key" : $"4-1-coop-handgun-0{slot + 1}";
            if (TryGetObject(itemId, out StageEditorObject item)
                && !carry.IsHoldingTarget(item.transform) && IsObjectActive(LaserGate)
                && (slot == 2 || position.x < 10f))
            {
                routeCheckpoint = slot == 2 ? "4-1-pick-up-key" : "4-1-pick-up-handgun";
                MoveLaserPlayerTo(SafeLaserFloorTarget(item.transform.position.x, platform), false);
                if (Vector2.Distance(position, item.transform.position) < 1.65f && Time.unscaledTime >= nextActionAt)
                {
                    carry.TryPickupForScript(item.transform);
                    nextActionAt = Time.unscaledTime + 0.16f;
                }
                return;
            }

            routeCheckpoint = "4-1-follow-turtle-shield";
            float targetX = slot == 2 && IsObjectActive(LaserGate) && position.x > 64f ? 69.1f : 75f;
            targetX = SafeLaserFloorTarget(targetX, platform);
            bool hopPastTeammate = turtleCrossingBeam != 0 && player.IsGrounded && position.x < turtleCrossingBeam - 0.3f
                && Mathf.Abs(body.linearVelocity.x) < 3.5f && Time.unscaledTime >= nextJumpAt;
            if (hopPastTeammate)
            {
                nextJumpAt = Time.unscaledTime + 0.45f;
                player.SetScriptedInput(1f, true, true);
            }
            else MoveLaserPlayerTo(targetX, false);
#if NICO_DRAW_AI_TEST
            if (slot != 2 && item != null && item.TryGetComponent(out StageGun gun) && carry.IsHoldingTarget(item.transform))
                FireAtLaserFlyer(gun, position);
#endif
        }

        private float SafeLaserFloorTarget(float targetX, StageEditorObject platform)
        {
            Vector2 position = body.position;
            if (turtleCrossingBeam != 0 && position.x > turtleCrossingBeam + 1.55f) turtleCrossingBeam = 0;
            if (turtleCrossingBeam != 0 && position.x < turtleCrossingBeam - 3f) turtleCrossingBeam = 0;
            for (int x = 12; x <= 60; x += 8)
            {
                if (position.x > x + 1.55f) continue;
                if (turtleCrossingBeam == x) continue;
                if (turtleCrossingBeam == 0 && position.x > x - 3.4f && platform.transform.position.x < x - 0.25f
                    && TurtleBeamBlocked(x))
                {
                    turtleCrossingBeam = x;
                    turtleShielded = true;
                    continue;
                }
                targetX = Mathf.Min(targetX, x - 2.1f);
            }
            return targetX;
        }

        private bool TurtleBeamBlocked(float x)
        {
            foreach (StageBeamEmitter emitter in turtleLasers)
                if (emitter.transform.position.y < -16f && Mathf.Abs(emitter.transform.position.x - x) < 0.1f)
                    return emitter.BeamStopsAbove(-23.25f);
            return false;
        }

#if NICO_DRAW_AI_TEST
        private void FireAtLaserFlyer(StageGun gun, Vector2 position)
        {
            if (Time.unscaledTime < nextActionAt) return;
            nextActionAt = Time.unscaledTime + 0.12f;
            StageEnemyCharacter selected = null;
            PlayerController2D turtle = GetPlayerForSlot(3);
            Vector2 protectedPosition = turtle != null ? turtle.transform.position : (Vector3)position;
            float nearestThreat = float.PositiveInfinity;
            foreach (StageEnemyCharacter enemy in FindObjectsByType<StageEnemyCharacter>(FindObjectsSortMode.None))
            {
                if (enemy.IsDefeated) continue;
                Vector2 delta = (Vector2)enemy.transform.position - position;
                if (delta.x < -9f || delta.y < -3f || delta.sqrMagnitude >= 54f * 54f) continue;
                float threat = ((Vector2)enemy.transform.position - protectedPosition).sqrMagnitude;
                if (threat >= nearestThreat) continue;
                nearestThreat = threat;
                selected = enemy;
            }
            if (selected == null) return;
            Vector2 targetPosition = selected.transform.position;
            Vector2 aim = targetPosition + selected.GetComponent<Rigidbody2D>().linearVelocity
                * (Vector2.Distance(targetPosition, position) / StageGunBullet.TravelSpeed);
            carry.ScriptedWeaponAim = aim;
            gun.UpdateHeldPose(player.GetComponent<BodyBuilder>().GetCarryAnchorWorld(player.FacingDirection), aim);
            gun.TryFire(aim);
            nextActionAt = Time.unscaledTime + 0.22f;
        }
#endif

        private void MoveLaserPlayerTo(float targetX, bool shell)
        {
            if (shell)
            {
                player.SetScriptedInput(0f, true);
                return;
            }
            float error = targetX - body.position.x;
            float direction = Mathf.Abs(error) < 0.045f
                ? 0f : Mathf.Clamp(error * 2.2f - body.linearVelocity.x * 0.095f, -1f, 1f);
            player.SetScriptedInput(direction, false);
        }

        private void CheckTurtleLaserClear()
        {
            AddSmokeCheck(turtleFirstShell && turtleSecondShell, "used shell in both laser lanes", "a lane was crossed without shell");
            AddSmokeCheck(turtleRedrawn && player.CurrentSpecies == (slot == 3 ? DrawManager.Species.Turtle : DrawManager.Species.Human),
                "redrew the assigned role in the third lane", "third-lane drawing was rejected");
            if (slot == 0)
                AddSmokeCheck(turtleThrown, "threw the turtle onto the platform", "the turtle was never thrown");
            AddSmokeCheck(turtleHighestPlatformX > 60f && turtleShielded,
                "used the moving turtle as a laser shield", "the moving laser shield was not observed");
            AddSmokeCheck(turtlePlatformResetObserved, "observed the remote reset button return the platform to its starting point",
                "the moving platform did not return to its starting point");
            AddSmokeCheck(!IsObjectActive(LaserGate), "opened the gate with the key", "the key gate stayed closed");
            bool defeatedFlyer = false;
            foreach (StageEnemyCharacter enemy in FindObjectsByType<StageEnemyCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                defeatedFlyer |= enemy.IsDefeated;
            AddSmokeCheck(defeatedFlyer, "defeated a flyer using the handguns", "no defeated flyer was observed");
            AddSmokeCheck(deaths == 0, "finished without respawning", "a participant respawned during the run");
        }
    }
}

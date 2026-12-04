using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private StageGun gauntletGun;
        private StageFlashlight gauntletLight;
        private Transform gauntletPlatform;
        private bool gauntletHeldGun;
        private bool gauntletHeldLight;
        private bool gauntletSawHorizontal;
        private bool gauntletSawVertical;
        private bool gauntletSawChaseObjects;
        private bool gauntletLightSynchronized;
        private int gauntletShots;
        private float gauntletNextShot;
        private float gauntletNextSense;
        private Vector2 gauntletAim;
        private bool gauntletDrawingSubmitted;
        private float gauntletDrawingDeadline;
        private int gauntletBombThrows;
        private float gauntletBombThrowAt;
        private readonly System.Collections.Generic.HashSet<int> gauntletThrownBombs = new();
        private StageBomb gauntletCarriedBomb;
        private float gauntletMissileJumpUntil;
        private float gauntletMissileJumpDirection;
        private bool gauntletUsedShell;
        private bool gauntletWasEliminated;
        private StageBomb gauntletEmergencyBomb;
        private float gauntletBombHopUntil;
        private float gauntletBombHopDirection;

        private void ObserveGhostGauntlet()
        {
            var root = stageLoader != null ? stageLoader.LoadedStageRoot : null;
            var course = root != null ? root.GetComponent<StageMovingGauntletController>() : null;
            if (course == null || course.RidePlatform == null) return;
            bool eliminated = stageManager.IsPlayerEliminated(player);
            if (eliminated && !gauntletWasEliminated) deaths++;
            gauntletWasEliminated = eliminated;
            Vector2 platform = course.RidePlatform.position;
            gauntletSawHorizontal |= platform.x > 15f && platform.y < 1f;
            gauntletSawVertical |= platform.y > 15f;
            gauntletSawChaseObjects |= root.GetComponentInChildren<StageMovingGauntletGiantGhost>() != null
                && root.GetComponentsInChildren<StageMovingGauntletVerticalGhost>().Length == 4;
            var light = root.GetComponentInChildren<StageFlashlight>();
            var lightPlayer = GetPlayerForSlot(1);
            if (lightPlayer != null && light != null && platform.x > 12f)
                gauntletLightSynchronized |= Vector2.Distance(light.transform.position, lightPlayer.transform.position) < 3f;
        }

        private bool TryPrepareGauntletDrawing()
        {
            if (!stageManager.IsChallengeReadyRoomActive) return false;
            routeCheckpoint = "11-3-confirm-small-human-in-ready-room";
            player.SetScriptedInput(0f, false);
            if (!HoldRegressionReadyRoomAutoReady) return true;
            if (gauntletDrawingSubmitted && !stageManager.IsDrawingMode)
            {
                if (Time.unscaledTime < gauntletDrawingDeadline - 3f) return true;
                HoldRegressionReadyRoomAutoReady = false;
                return true;
            }
            if (gauntletDrawingSubmitted)
            {
                if (Time.unscaledTime < gauntletDrawingDeadline) return true;
                var field = typeof(DrawManager).GetField("messageText",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                string message = (field?.GetValue(drawManager) as UnityEngine.UI.Text)?.text;
                AddSmokeCheck(false, string.Empty, "small human drawing was rejected: " + message);
                stageManager.CancelDrawingMode();
                HoldRegressionReadyRoomAutoReady = false;
                return true;
            }
            if (!stageManager.CanEnterDrawingMode()) return true;
            stageManager.EnterDrawingMode();
            if (!stageManager.IsDrawingMode) return true;
            drawManager.ResetAllToDefault();
            var drawing = slot == 3 ? CreateLaserTurtleDrawing(true)
                : CreateStageOneTwoDrawing(false, tiny: true, strong: slot == 2);
            if (slot == 3)
                foreach (var part in drawing.Points[DrawManager.Species.Turtle])
                {
                    if (part.Key == DrawManager.BodyPart.Head) continue;
                    for (int i = 0; i < part.Value.Count; i++)
                        part.Value[i] = new Vector2(part.Value[i].x / 3.1f, part.Value[i].y);
                }
            foreach (var part in drawing.Points[slot == 3 ? DrawManager.Species.Turtle : DrawManager.Species.Human])
            {
                if (part.Value.Count == 0 || (part.Key != DrawManager.BodyPart.LeftLeg
                    && part.Key != DrawManager.BodyPart.RightLeg)) continue;
                Vector2 socket = part.Value[0];
                float side = part.Key == DrawManager.BodyPart.LeftLeg ? -1f : 1f;
                for (int i = 0; i < 16; i++)
                    part.Value.Add(socket + new Vector2(side * 12f, i % 2 == 0 ? 13f : -13f));
            }
            drawManager.LoadState(drawing, false);
            drawManager.ConfirmDrawing();
            gauntletDrawingSubmitted = true;
            gauntletDrawingDeadline = Time.unscaledTime + 4f;
            return true;
        }

        private void DriveGhostGauntlet()
        {
            if (stageManager.IsChallengeReadyRoomActive)
            {
                routeCheckpoint = "11-3-wait-for-four-ready-buttons";
                player.SetScriptedInput(0f, false);
                return;
            }
            var course = stageLoader.LoadedStageRoot.GetComponent<StageMovingGauntletController>();
            gauntletPlatform = course != null ? course.RidePlatform : null;
            if (gauntletPlatform == null) return;
            if (gauntletGun == null) gauntletGun = stageLoader.LoadedStageRoot.GetComponentInChildren<StageGun>();
            if (gauntletLight == null) gauntletLight = stageLoader.LoadedStageRoot.GetComponentInChildren<StageFlashlight>();
            Vector2 platform = gauntletPlatform.position;
            gauntletSawHorizontal |= platform.x > 15f && platform.y < 1f;
            gauntletSawVertical |= platform.y > 15f;
            bool chase = platform.y > 35.9f;
            if (player.CurrentSpecies == DrawManager.Species.Turtle)
            {
                DriveGauntletShield(platform, chase);
                return;
            }
            int gunSlot = -1;
            int lightSlot = -1;
            int survivors = 0;
            for (int candidate = 0; candidate < 4; candidate++)
            {
                var survivor = GetPlayerForSlot(candidate);
                if (survivor == null || survivor.CurrentSpecies != DrawManager.Species.Human
                    || stageManager.IsPlayerEliminated(survivor)) continue;
                survivors++;
                if (gunSlot < 0) gunSlot = candidate;
                else if (lightSlot < 0) lightSlot = candidate;
            }
            bool gunRole = slot == gunSlot;
            bool lightRole = slot == lightSlot && (survivors >= 3 || platform.y > 0.1f);
            if (!gunRole && !lightRole && carry.IsAimingWeapon) carry.ForceDrop();
            gauntletSawChaseObjects |= FindFirstObjectByType<StageMovingGauntletGiantGhost>() != null
                && FindObjectsByType<StageMovingGauntletVerticalGhost>(FindObjectsSortMode.None).Length == 4;
            PlayerController2D lightPlayer = GetPlayerForSlot(1);
            if (lightPlayer != null && gauntletLight != null && platform.x > 12f)
                gauntletLightSynchronized |= Vector2.Distance(gauntletLight.transform.position, lightPlayer.transform.position) < 3f;
            lastAction = $"gauntlet platform={platform.x:F1},{platform.y:F1}"
                + $" gun={(gauntletGun != null ? (Vector2)gauntletGun.transform.position : Vector2.zero)}"
                + $" light={(gauntletLight != null ? (Vector2)gauntletLight.transform.position : Vector2.zero)} shots={gauntletShots}";

            if (survivors <= 2 && (survivors == 1 || slot == lightSlot)
                && platform.y < 0.1f && TryGauntletEmergencyBomb()) return;

            if (gunRole && gauntletGun != null && !carry.IsHoldingTarget(gauntletGun.transform))
            {
                if (carry.IsHolding) carry.ForceDrop();
                routeCheckpoint = "11-3-pick-up-gun";
                MoveLaserPlayerTo(gauntletGun.transform.position.x - 0.15f, false);
                if (player.IsGrounded && Time.unscaledTime >= nextJumpAt)
                {
                    player.SetScriptedInput(Mathf.Sign(gauntletGun.transform.position.x - body.position.x), true, true);
                    nextJumpAt = Time.unscaledTime + 1.1f;
                }
                carry.TryPickupForScript(gauntletGun.transform);
                return;
            }
            if (lightRole && gauntletLight != null && !carry.IsHoldingTarget(gauntletLight.transform))
            {
                if (carry.IsHolding) carry.ForceDrop();
                routeCheckpoint = "11-3-pick-up-flashlight";
                MoveLaserPlayerTo(gauntletLight.transform.position.x - 0.4f, false);
                carry.TryPickupForScript(gauntletLight.transform);
                return;
            }
            gauntletHeldGun |= slot == 0 && gauntletGun != null && carry.IsHoldingTarget(gauntletGun.transform);
            gauntletHeldLight |= slot == 1 && gauntletLight != null && carry.IsHoldingTarget(gauntletLight.transform);

            if (Time.unscaledTime >= gauntletNextSense)
            {
                gauntletNextSense = Time.unscaledTime + 0.12f;
                gauntletAim = body.position + Vector2.right * 20f;
                float closest = float.PositiveInfinity;
                foreach (StageMovingGauntletGhost ghost in FindObjectsByType<StageMovingGauntletGhost>(FindObjectsSortMode.None))
                {
                    StageEnemyCharacter enemy = ghost.GetComponent<StageEnemyCharacter>();
                    Collider2D hitbox = ghost.GetComponent<Collider2D>();
                    if (enemy == null || enemy.IsDefeated || hitbox == null || !hitbox.enabled) continue;
                    Vector2 target = ghost.transform.position;
                    float distance = Vector2.Distance(body.position, target);
                    float dangerDistance = distance;
                    for (int other = 0; other < 4; other++)
                    {
                        var teammate = GetPlayerForSlot(other);
                        if (teammate != null && !stageManager.IsPlayerEliminated(teammate))
                            dangerDistance = Mathf.Min(dangerDistance, Vector2.Distance(teammate.transform.position, target));
                    }
                    if (dangerDistance >= closest) continue;
                    closest = dangerDistance;
                    Rigidbody2D enemyBody = ghost.GetComponent<Rigidbody2D>();
                    gauntletAim = target + (enemyBody != null ? enemyBody.linearVelocity : Vector2.zero)
                        * Mathf.Min(0.5f, distance / StageGunBullet.TravelSpeed);
                }
            }
#if NICO_DRAW_AI_TEST
            carry.ScriptedWeaponAim = gauntletAim;
#endif
            if (gunRole && gauntletGun != null && Time.unscaledTime >= gauntletNextShot)
            {
                gauntletGun.UpdateHeldPose(player.GetComponent<BodyBuilder>().GetCarryAnchorWorld(player.FacingDirection), gauntletAim);
                gauntletGun.TryFire(gauntletAim);
                gauntletShots++;
                gauntletNextShot = Time.unscaledTime + 0.23f;
            }

            routeCheckpoint = chase ? "11-3-leave-box-and-cross-ghost-gates" : "11-3-defend-moving-box";
            lastAction = $"gauntlet platform={platform.x:F1},{platform.y:F1} shots={gauntletShots}"
                + $" lightSync={gauntletLightSynchronized} bombThrows={gauntletBombThrows}";
            if (chase)
            {
                DriveGauntletExit();
                return;
            }
            if (platform.y > 0.1f && TryDodgeGauntletMissile(platform)) return;
            if (!gunRole && !lightRole && TryRemoveGauntletBomb(platform)) return;
            if (TryDodgeGauntletBomb(platform)) return;
            float[] positions = { -2f, 2f, -7f, 7f };
            float targetX = platform.x + positions[slot];
            MoveLaserPlayerTo(Mathf.Clamp(targetX, platform.x - 8f, platform.x + 8f), false);
        }

        private void DriveGauntletShield(Vector2 platform, bool chase)
        {
            gauntletUsedShell |= player.IsTurtleShelled;
            lastAction = $"gauntlet shield platform={platform.x:F1},{platform.y:F1} shell={player.IsTurtleShelled}";
            if (chase)
            {
                routeCheckpoint = "11-3-turtle-follow-survivors-to-goal";
                foreach (var missile in FindObjectsByType<StageMissileProjectile>(FindObjectsSortMode.None))
                {
                    Vector2 delta = (Vector2)missile.transform.position - body.position;
                    var projectileBody = missile.GetComponent<Rigidbody2D>();
                    if (projectileBody == null || Mathf.Abs(delta.x) > 6f || Mathf.Abs(delta.y) > 4f
                        || delta.x * projectileBody.linearVelocity.x >= 0f) continue;
                    routeCheckpoint = "11-3-shell-block-missile-on-final-path";
                    player.SetScriptedInput(0f, true, false, true);
                    return;
                }
                DriveGauntletExit();
                return;
            }
            routeCheckpoint = "11-3-shell-shield-missiles-and-bombs";
            player.SetScriptedInput(0f, true, false, true);
        }

        private bool TryGauntletEmergencyBomb()
        {
            if (gauntletEmergencyBomb != null && (gauntletEmergencyBomb.HasExploded
                || gauntletThrownBombs.Contains(gauntletEmergencyBomb.GetInstanceID()))) gauntletEmergencyBomb = null;
            if (gauntletEmergencyBomb == null)
            {
                foreach (var bomb in FindObjectsByType<StageBomb>(FindObjectsSortMode.None))
                {
                    if (bomb.HasExploded || bomb.RemainingFuseSeconds > 1.7f
                        || gauntletThrownBombs.Contains(bomb.GetInstanceID())
                        || Vector2.Distance(bomb.transform.position, body.position) > 4.5f) continue;
                    gauntletEmergencyBomb = bomb;
                    if (carry.IsAimingWeapon) carry.ForceDrop();
                    break;
                }
            }
            if (gauntletEmergencyBomb == null) return false;
            routeCheckpoint = "11-3-temporarily-drop-weapon-to-remove-bomb";
            if (carry.IsHoldingTarget(gauntletEmergencyBomb.transform))
            {
                if (Time.unscaledTime >= gauntletBombThrowAt
                    && carry.ThrowHeldForScript(new Vector2(0.18f, 1f)))
                {
                    gauntletThrownBombs.Add(gauntletEmergencyBomb.GetInstanceID());
                    gauntletBombThrows++;
                    gauntletEmergencyBomb = null;
                }
            }
            else
            {
                MoveGauntletBombCollectorTo(gauntletEmergencyBomb.transform.position.x - 0.25f);
                if (carry.TryPickupForScript(gauntletEmergencyBomb.transform)) gauntletBombThrowAt = Time.unscaledTime + 0.08f;
            }
            return true;
        }

        private bool TryDodgeGauntletMissile(Vector2 platform)
        {
            if (Time.unscaledTime < gauntletMissileJumpUntil)
            {
                player.SetScriptedInput(gauntletMissileJumpDirection, true);
                return true;
            }
            foreach (var missile in FindObjectsByType<StageMissileProjectile>(FindObjectsSortMode.None))
            {
                Vector2 delta = (Vector2)missile.transform.position - body.position;
                var missileBody = missile.GetComponent<Rigidbody2D>();
                Vector2 velocity = missileBody != null ? missileBody.linearVelocity : Vector2.zero;
                if (Mathf.Abs(delta.x) > 3.2f || delta.y > 0.55f || delta.y < -1f || delta.x * velocity.x >= 0f) continue;
                routeCheckpoint = "11-3-evade-missile-crossfire";
                if (player.IsGrounded
                    && Time.unscaledTime >= nextJumpAt)
                {
                    nextJumpAt = Time.unscaledTime + 0.8f;
                    gauntletMissileJumpDirection = 0f;
                    gauntletMissileJumpUntil = Time.unscaledTime + 0.45f;
                    player.SetScriptedInput(gauntletMissileJumpDirection, true, true);
                }
                return Time.unscaledTime < gauntletMissileJumpUntil;
            }
            return false;
        }

        private bool TryRemoveGauntletBomb(Vector2 platform)
        {
            if (carry.IsHolding)
            {
                routeCheckpoint = "11-3-throw-bomb-out-of-box";
                player.SetScriptedInput(0f, false);
                if (Time.unscaledTime >= gauntletBombThrowAt
                    && carry.ThrowHeldForScript(new Vector2(0.18f, 1f)))
                {
                    gauntletBombThrows++;
                    if (gauntletCarriedBomb != null) gauntletThrownBombs.Add(gauntletCarriedBomb.GetInstanceID());
                    gauntletCarriedBomb = null;
                }
                return true;
            }
            StageBomb nearest = null;
            float best = float.PositiveInfinity;
            PlayerController2D partner = GetPlayerForSlot(slot == 2 ? 3 : 2);
            var partnerCarry = partner != null ? partner.GetComponent<PlayerCarryController>() : null;
            bool twoHandlers = partner != null && !stageManager.IsPlayerEliminated(partner)
                && partner.CurrentSpecies == DrawManager.Species.Human
                && partnerCarry != null && !partnerCarry.IsAimingWeapon;
            foreach (StageBomb bomb in FindObjectsByType<StageBomb>(FindObjectsSortMode.None))
            {
                Vector2 location = bomb.transform.position;
                Rigidbody2D bombBody = bomb.GetComponent<Rigidbody2D>();
                if (bomb.HasExploded || gauntletThrownBombs.Contains(bomb.GetInstanceID())
                    || (bombBody != null && bombBody.linearVelocity.y > 2f)
                    || location.y < platform.y - 1f || location.y > platform.y + 14.5f
                    || Mathf.Abs(location.x - platform.x) > 9f) continue;
                PlayerCarryController holder = partnerCarry;
                if (holder != null && holder.IsHoldingTarget(bomb.transform)) continue;
                if (twoHandlers && (slot == 2 ? location.x > platform.x : location.x <= platform.x)) continue;
                float distance = Mathf.Abs(location.x - body.position.x);
                float urgency = bomb.RemainingFuseSeconds + distance * 0.12f;
                if (urgency >= best) continue;
                nearest = bomb;
                best = urgency;
            }
            if (nearest == null) return false;
            routeCheckpoint = "11-3-catch-falling-bomb";
            MoveGauntletBombCollectorTo(nearest.transform.position.x - 0.25f);
            if (carry.TryPickupForScript(nearest.transform))
            {
                gauntletCarriedBomb = nearest;
                gauntletBombThrowAt = Time.unscaledTime + 0.12f;
            }
            return true;
        }

        private void MoveGauntletBombCollectorTo(float targetX)
        {
            MoveLaserPlayerTo(targetX, false);
            bool jump = player.IsGrounded && Mathf.Abs(targetX - body.position.x) > 1.5f
                && Mathf.Abs(body.linearVelocity.x) < 3f && Time.unscaledTime >= nextJumpAt;
            if (jump)
            {
                gauntletBombHopUntil = Time.unscaledTime + 0.32f;
                gauntletBombHopDirection = Mathf.Sign(targetX - body.position.x);
                nextJumpAt = Time.unscaledTime + 0.7f;
            }
            if (Time.unscaledTime < gauntletBombHopUntil)
                player.SetScriptedInput(gauntletBombHopDirection, true, jump);
        }

        private bool TryDodgeGauntletBomb(Vector2 platform)
        {
            StageBomb[] bombs = FindObjectsByType<StageBomb>(FindObjectsSortMode.None);
            bool unsafePosition = false;
            foreach (StageBomb bomb in bombs)
                unsafePosition |= !bomb.HasExploded && bomb.RemainingFuseSeconds < 0.85f
                    && bomb.transform.position.y < platform.y + 14f
                    && Mathf.Abs(bomb.transform.position.x - body.position.x) < 3.4f;
            if (!unsafePosition) return false;
            float best = float.NegativeInfinity;
            float target = body.position.x;
            for (float x = platform.x - 7.5f; x <= platform.x + 7.5f; x += 0.75f)
            {
                float score = -Mathf.Abs(x - body.position.x) * 0.18f;
                for (int other = 0; other < 4; other++)
                {
                    if (other == slot) continue;
                    PlayerController2D teammate = GetPlayerForSlot(other);
                    if (teammate == null || stageManager.IsPlayerEliminated(teammate)) continue;
                    score -= 2.5f * Mathf.Clamp01(1f - Mathf.Abs(x - teammate.transform.position.x) / 1.2f);
                }
                foreach (StageBomb bomb in bombs)
                {
                    if (bomb.HasExploded || bomb.RemainingFuseSeconds > 2.2f
                        || Mathf.Abs(bomb.transform.position.y - platform.y) > 14f) continue;
                    score -= 18f * Mathf.Clamp01(1f - Mathf.Abs(x - bomb.transform.position.x) / 4f);
                }
                if (score <= best) continue;
                best = score;
                target = x;
            }
            routeCheckpoint = "11-3-avoid-bomb-blast";
            MoveLaserPlayerTo(target, false);
            return true;
        }

        private void DriveGauntletExit()
        {
            Vector2 position = body.position;
            float target = 185f;
            foreach (StageMovingGauntletVerticalGhost gate in FindObjectsByType<StageMovingGauntletVerticalGhost>(FindObjectsSortMode.None))
            {
                Vector2 obstacle = gate.transform.position;
                if (obstacle.x < position.x - 1.8f || obstacle.x > position.x + 7f) continue;
                if (obstacle.y < 40.2f) target = Mathf.Min(target, obstacle.x - 3.8f);
            }
            bool jump = player.IsGrounded && Mathf.Abs(body.linearVelocity.x) < 0.3f
                && target > position.x + 1f && Time.unscaledTime >= nextJumpAt;
            if (jump)
            {
                nextJumpAt = Time.unscaledTime + 0.8f;
                player.SetScriptedInput(1f, true, true);
            }
            else MoveLaserPlayerTo(target, false);
        }

        private void CheckGhostGauntletClear()
        {
            AddSmokeCheck(gauntletSawHorizontal && gauntletSawVertical, "rode both moving-box sections", "a ride section was not observed");
            AddSmokeCheck(gauntletSawChaseObjects, "giant ghost and all four ghost gates were present", "chase ghosts were missing");
            AddSmokeCheck(gauntletLightSynchronized, "flashlight followed the light carrier", "flashlight position was not synchronized");
            if (slot == 0)
                AddSmokeCheck(gauntletHeldGun && gauntletShots > 20, "used the gun throughout the escort", "gun operation was not observed");
            if (slot == 1)
                AddSmokeCheck(gauntletHeldLight, "carried and aimed the flashlight", "flashlight carry was not observed");
            if (slot == 3)
                AddSmokeCheck(gauntletUsedShell, "used the turtle shell to shield the team", "turtle shell was not observed");
        }
    }
}

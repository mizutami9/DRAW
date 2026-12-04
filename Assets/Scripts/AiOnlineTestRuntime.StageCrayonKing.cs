using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private const int KingCarrierSlot = 2;
        private const float KingShieldX = 14.1f;

        private StageBossBattleController crayonKing;
        private StageBossHitbox crayonKingHitbox;
        private StageGun crayonKingGun;
        private bool kingAttemptSeen;
        private bool kingShieldSeen;
        private bool kingSawOrbVolley;
        private bool kingSawDashWarning;
        private bool kingReachedEscapeFloor;
        private bool kingCarriedTurtleUp;
        private bool kingWasHeldThisCharge;
        private bool kingHadGun;
        private bool kingReadyToShield;
        private bool kingSpecialWasActive;
        private bool kingChargeWasActive;
        private bool kingChargeLaunched;
        private bool kingEliminationRecorded;
        private float kingChargeStartedAt;
        private float kingDropOnPlatformAt;
        private float kingAimReadyAt;
        private float kingNextStatusAt;
        private int kingBeamDirections;
        private float kingHazardCheckAt;
        private float kingDodgeUntil;
        private float kingDodgeX;
        private float kingOrbDodgeUntil;
        private float kingOrbDodgeX;
        private readonly float[] kingOrbSpace = new float[5];

        private void DriveCrayonKingBattle()
        {
            if (crayonKing == null)
            {
                crayonKing = FindFirstObjectByType<StageBossBattleController>();
                if (crayonKing != null)
                {
                    if (kingAttemptSeen) retries++;
                    kingAttemptSeen = true;
                    kingShieldSeen = kingReachedEscapeFloor = kingCarriedTurtleUp = kingHadGun = false;
                    kingReadyToShield = kingSpecialWasActive = kingChargeWasActive = false;
                }
            }
            if (crayonKingHitbox == null) crayonKingHitbox = FindFirstObjectByType<StageBossHitbox>();
            if (crayonKing == null || crayonKingHitbox == null) return;
            if (Time.unscaledTime >= kingNextStatusAt)
            {
                kingNextStatusAt = Time.unscaledTime + 0.5f;
                lastAction = $"Crayon King HP {crayonKing.RemainingHealth}";
            }

            StageBossBeam[] beams = FindObjectsByType<StageBossBeam>(FindObjectsSortMode.None);
            foreach (StageBossBeam beam in beams)
            {
                kingShieldSeen |= beam.StoppedByShell;
                int side = beam.DirectionX > 0f ? 1 : 2;
                if ((kingBeamDirections & side) == 0)
                    Debug.Log($"[4-3 CHECK] beam origin={beam.Origin.x:F2} direction={beam.DirectionX:F0}");
                kingBeamDirections |= side;
            }

            if (!kingSawOrbVolley && crayonKing.ActiveOrbCount == 5)
            {
                kingSawOrbVolley = true;
                Debug.Log("[4-3 CHECK] saw all five ricochet orbs");
                if (slot == 0 || slot == 1)
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(reportDirectory, $"king-orbs-{slot}.png"));
            }
            if (!kingSawDashWarning && crayonKing.ChargeWarningSeconds is < 3.25f and > 0f && slot == 0)
            {
                kingSawDashWarning = true;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(reportDirectory, "king-charge.png"));
            }

            if (slot < 3 && crayonKingGun == null
                && TryGetObject($"4-3_gun_{slot + 1}", out StageEditorObject gunMarker))
                crayonKingGun = gunMarker.GetComponent<StageGun>();

            bool charge = crayonKing.HasChargeEscapeRoute;
            if (charge && !kingChargeWasActive)
            {
                kingChargeLaunched = false;
                kingWasHeldThisCharge = false;
                kingChargeStartedAt = Time.unscaledTime;
                kingDropOnPlatformAt = 0f;
            }
            if (!charge && kingChargeWasActive) kingReadyToShield = false;
            kingChargeWasActive = charge;
            if (charge)
            {
                DriveKingChargeEscape();
                return;
            }

            if (beams.Length > 0 && RespondToKingLaser(beams[0])) return;

            bool special = crayonKing.IsSpecialAttack;
            if (special != kingSpecialWasActive) kingReadyToShield = false;
            kingSpecialWasActive = special;
            if (special)
            {
                DriveKingSpecialDefense();
                return;
            }

            if (slot < 3 && crayonKingGun != null && !carry.IsHoldingTarget(crayonKingGun.transform))
            {
                routeCheckpoint = "4-3-pick-up-assigned-handgun";
                Vector2 toGun = (Vector2)crayonKingGun.transform.position - body.position;
                MoveLaserPlayerTo(crayonKingGun.transform.position.x, false);
                if (toGun.sqrMagnitude < 4f && Time.unscaledTime >= nextActionAt)
                {
                    carry.TryPickupForScript(crayonKingGun.transform);
                    nextActionAt = Time.unscaledTime + 0.18f;
                    kingAimReadyAt = Time.unscaledTime + 0.2f;
                }
                return;
            }

            kingHadGun |= crayonKingGun != null && carry.IsHoldingTarget(crayonKingGun.transform);
            if (crayonKing.IsWaitingForParty)
            {
                routeCheckpoint = "4-3-enter-boss-room";
                MoveLaserPlayerTo(slot == 3 ? -0.2f : -2.25f - (2 - slot) * 1.35f, false);
                return;
            }

            if (slot == 3)
            {
                routeCheckpoint = "4-3-front-shell-shield";
                float shieldX = KingBossOnLeft() ? 5.2f : KingShieldX;
                kingReadyToShield |= Mathf.Abs(body.position.x - shieldX) < 0.5f;
                MoveLaserPlayerTo(shieldX, kingReadyToShield || KingExplosiveThreat());
                return;
            }

            routeCheckpoint = "4-3-fire-behind-turtle";
            float targetX = KingBossOnLeft() ? 9.2f - slot * 1.35f
                : slot == KingCarrierSlot ? 12.4f : 8.45f + slot * 1.35f;
            if (KingBossOnLeft())
            {
                PlayerController2D frontTurtle = GetPlayerForSlot(3);
                if (frontTurtle != null)
                    targetX = Mathf.Max(targetX, frontTurtle.transform.position.x + (3 - slot) * 1.25f);
            }
            CheckKingBombs();
            bool dodge = Time.unscaledTime < kingDodgeUntil;
            MoveLaserPlayerTo(dodge ? kingDodgeX : targetX, false);
#if NICO_DRAW_AI_TEST
            FireAtCrayonKing();
#endif
        }

        private void DriveKingChargeEscape()
        {
            Vector2 position = body.position;
            int carrierSlot = FindKingCarrier();
            bool onUpperFloor = position.y > 3.7f && player.IsGrounded;
            kingReachedEscapeFloor |= onUpperFloor;
            if (slot == 3)
            {
                routeCheckpoint = "4-3-turtle-await-pickup";
                MoveLaserPlayerTo(carrierSlot < 0 && position.y < 1f ? 10.7f : position.x, false);
                return;
            }

            PlayerController2D turtle = slot == carrierSlot ? GetPlayerForSlot(3) : null;
            bool holdingTurtle = turtle != null && carry.IsHoldingTarget(turtle.transform);
            if (holdingTurtle && position.y > 4.7f)
                kingCarriedTurtleUp = true;
            if (holdingTurtle && onUpperFloor)
            {
                if (kingDropOnPlatformAt <= 0f)
                    kingDropOnPlatformAt = Time.unscaledTime + 0.15f;
                if (Time.unscaledTime < kingDropOnPlatformAt)
                {
                    player.SetScriptedInput(0.4f, false);
                    return;
                }
                carry.ForceDrop();
                MoveLaserPlayerTo(position.x, false);
                return;
            }

            bool gunMissing = crayonKingGun != null && !carry.IsHoldingTarget(crayonKingGun.transform);
            bool recoverDuringWarning = gunMissing && kingCarriedTurtleUp && crayonKing.ChargeWarningSeconds > 1.45f;
            if (kingReachedEscapeFloor && (crayonKing.CanTakeGunDamage || recoverDuringWarning))
            {
                if (gunMissing)
                {
                    routeCheckpoint = "4-3-recover-gun-after-dash";
                    Vector2 gunPosition = crayonKingGun.transform.position;
                    float pickupX = position.y > 3.7f && gunPosition.y < 3f
                        ? (gunPosition.x >= 10.7f ? 14.45f : 7.1f) : gunPosition.x;
                    MoveLaserPlayerTo(pickupX, false);
                    if (Vector2.Distance(position, gunPosition) < 1.8f && Time.unscaledTime >= nextActionAt)
                    {
                        carry.TryPickupForScript(crayonKingGun.transform);
                        nextActionAt = Time.unscaledTime + 0.16f;
                    }
                }
                else
                {
                    routeCheckpoint = "4-3-fire-after-dash";
                    MoveLaserPlayerTo(position.x, false);
#if NICO_DRAW_AI_TEST
                    FireAtCrayonKing(focusBoss: true);
#endif
                }
                return;
            }

            if (turtle != null && !holdingTurtle && !kingChargeLaunched && turtle.transform.position.y < 0.6f)
            {
                routeCheckpoint = "4-3-pick-up-turtle-for-charge";
                if (crayonKingGun != null && carry.IsHoldingTarget(crayonKingGun.transform))
                    carry.ForceDrop();
                Vector2 offset = (Vector2)turtle.transform.position - position;
                if (position.x < 10.2f && player.IsGrounded && Time.unscaledTime >= nextJumpAt)
                {
                    player.SetScriptedInput(1f, true, true);
                    nextJumpAt = Time.unscaledTime + 0.65f;
                }
                else MoveLaserPlayerTo(turtle.transform.position.x - 0.7f, false);
                if (offset.sqrMagnitude < 5f && Time.unscaledTime >= nextActionAt)
                {
                    carry.TryPickupForScript(turtle.transform);
                    nextActionAt = Time.unscaledTime + 0.13f;
                }
                return;
            }

            routeCheckpoint = holdingTurtle ? "4-3-launch-with-turtle" : "4-3-jump-to-escape-floor";
            if (slot == 0 && Time.unscaledTime - kingChargeStartedAt < 0.55f)
            {
                MoveLaserPlayerTo(position.x, false);
                return;
            }
            if (body.linearVelocity.y > 25f) kingChargeLaunched = true;
            else if (player.IsGrounded && position.y < 1f && body.linearVelocity.y < 1f)
                kingChargeLaunched = false;
            float targetX = slot == carrierSlot ? 11.45f : slot == 1 ? 10.15f : 8.9f;
            MoveLaserPlayerTo(kingChargeLaunched || onUpperFloor ? targetX : 10.7f, false);
#if NICO_DRAW_AI_TEST
            FireAtCrayonKing();
#endif
        }

        private int FindKingCarrier()
        {
            PlayerController2D carrier = GetPlayerForSlot(KingCarrierSlot);
            if (carrier != null && carrier.gameObject.activeInHierarchy) return KingCarrierSlot;
            for (int i = 0; i < KingCarrierSlot; i++)
            {
                carrier = GetPlayerForSlot(i);
                if (carrier != null && carrier.gameObject.activeInHierarchy) return i;
            }
            return -1;
        }

        private void ObserveCrayonKingState()
        {
            bool eliminated = stageManager.IsPlayerEliminated(player);
            if (eliminated && !kingEliminationRecorded)
            {
                deaths++;
                RecordIncident("elimination", "Player was eliminated by the Crayon King.", false);
            }
            kingEliminationRecorded = eliminated;
            if (slot == 3 && crayonKing != null && crayonKing.HasChargeEscapeRoute)
            {
                kingWasHeldThisCharge |= !string.IsNullOrEmpty(stageManager.GetOnlineCarrierPlayerId(player));
                kingCarriedTurtleUp |= kingWasHeldThisCharge && body.position.y > 4.3f;
            }
        }

        private void DriveKingSpecialDefense()
        {
            bool bossOnLeft = KingBossOnLeft();
            if (slot == 3)
            {
                routeCheckpoint = "4-3-turtle-block-special-orbs";
                float shieldX = bossOnLeft ? 4f : 19.6f;
                kingReadyToShield |= Mathf.Abs(body.position.x - shieldX) < 0.5f;
                MoveLaserPlayerTo(shieldX, kingReadyToShield || KingExplosiveThreat());
                return;
            }
            routeCheckpoint = "4-3-evade-special-orbs";
            float targetX = bossOnLeft ? 5.75f + slot * 5.8f : -5.5f + slot * 5.3f;
            PlayerController2D turtle = GetPlayerForSlot(3);
            if (bossOnLeft && turtle != null)
                targetX = Mathf.Max(targetX, turtle.transform.position.x + (slot + 1) * 1.25f);
            if (Time.unscaledTime < kingOrbDodgeUntil) targetX = kingOrbDodgeX;
            Vector2 position = body.position;
            int dodge = ChooseKingOrbDodge(targetX);
            if (dodge >= 0)
            {
                bool jump = dodge >= 3;
                if (jump) nextJumpAt = Time.unscaledTime + 0.48f;
                float direction = dodge % 2 == 0 ? 1f : -1f;
                kingOrbDodgeX = Mathf.Clamp(body.position.x + direction * 2.6f, -6.1f, 22.1f);
                kingOrbDodgeUntil = Time.unscaledTime + 0.32f;
                player.SetScriptedInput(direction, jump, jump);
                return;
            }
            if (player.IsGrounded && Time.unscaledTime >= nextJumpAt
                && Mathf.Abs(targetX - position.x) > 2f && Mathf.Abs(body.linearVelocity.x) < 0.7f)
            {
                nextJumpAt = Time.unscaledTime + 0.65f;
                player.SetScriptedInput(Mathf.Sign(targetX - position.x), true, true);
                return;
            }
            MoveLaserPlayerTo(targetX, false);
        }

        private bool KingBossOnLeft() => crayonKingHitbox.transform.position.x < 5f;

        private bool RespondToKingLaser(StageBossBeam beam)
        {
            if (slot == 3)
            {
                routeCheckpoint = "4-3-shell-on-laser-warning";
                player.SetScriptedInput(0f, true);
                return true;
            }

            PlayerController2D turtle = GetPlayerForSlot(3);
            if (turtle == null || (body.position.x - beam.Origin.x) * beam.DirectionX < 0f
                || (body.position.x - turtle.transform.position.x) * beam.DirectionX > 0.75f) return false;
            routeCheckpoint = "4-3-fall-back-behind-shell";
            if (player.IsGrounded && Time.unscaledTime >= nextJumpAt)
            {
                nextJumpAt = Time.unscaledTime + 0.65f;
                player.SetScriptedInput(beam.DirectionX, true, true);
            }
            else MoveLaserPlayerTo(turtle.transform.position.x + beam.DirectionX * 1.6f, false);
            return true;
        }

        private bool KingExplosiveThreat()
        {
            foreach (StageBomb bomb in FindObjectsByType<StageBomb>(FindObjectsSortMode.None))
                if (bomb.RemainingFuseSeconds < 0.8f && Vector2.Distance(body.position, bomb.transform.position) < bomb.BlastRadius + 1.5f)
                    return true;
            foreach (StageBossRicochetOrb orb in FindObjectsByType<StageBossRicochetOrb>(FindObjectsSortMode.None))
                if (Vector2.Distance(body.position, orb.transform.position) < 3.8f) return true;
            return false;
        }

        private int ChooseKingOrbDodge(float targetX)
        {
            StageBossRicochetOrb[] orbs = FindObjectsByType<StageBossRicochetOrb>(FindObjectsSortMode.None);
            if (orbs.Length == 0) return -1;
            Vector2 position = body.position;
            Vector2 velocity = body.linearVelocity;
            Bounds bounds = new Bounds(player.transform.position, Vector3.one * 0.2f);
            foreach (Collider2D shape in player.GetComponentsInChildren<Collider2D>())
                if (shape.enabled && !shape.isTrigger) bounds.Encapsulate(shape.bounds);
            Vector2 centerOffset = (Vector2)bounds.center - position;
            Vector2 extents = bounds.extents;
            bool canJump = player.IsGrounded && Time.unscaledTime >= nextJumpAt;
            int candidateCount = canJump ? 5 : 3;
            for (int i = 0; i < candidateCount; i++) kingOrbSpace[i] = float.PositiveInfinity;

            const float step = 0.07f;
            float gravity = Physics2D.gravity.y * body.gravityScale;
            float groundRoot = -2.65f - (bounds.min.y - position.y);
            foreach (StageBossRicochetOrb orb in orbs)
            {
                Vector2 ball = orb.transform.position;
                if ((ball - position).sqrMagnitude > 100f) continue;
                Vector2 ballVelocity = orb.Velocity;
                for (int sample = 1; sample <= 10; sample++)
                {
                    ball += ballVelocity * step;
                    if (ball.y < -2.25f || ball.y > 10.8f)
                    {
                        ball.y = Mathf.Clamp(ball.y, -2.25f, 10.8f);
                        ballVelocity.y = -ballVelocity.y;
                    }
                    if (ball.x < -7.15f || ball.x > 23.9f)
                    {
                        ball.x = Mathf.Clamp(ball.x, -7.15f, 23.9f);
                        ballVelocity.x = -ballVelocity.x;
                    }
                    float elapsed = sample * step;
                    for (int candidate = 0; candidate < candidateCount; candidate++)
                    {
                        float run = candidate == 0 ? Mathf.Clamp((targetX - position.x) * 2.2f, -1f, 1f) : candidate % 2 == 0 ? 1f : -1f;
                        float runSpeed = Mathf.Lerp(velocity.x, run * 6.8f, Mathf.Min(1f, elapsed / 0.15f));
                        float x = Mathf.Clamp(position.x + runSpeed * elapsed, -6.9f, 23.15f);
                        float lift = candidate >= 3 ? 29f : player.IsGrounded ? 0f : velocity.y;
                        float y = Mathf.Max(groundRoot, position.y + lift * elapsed + gravity * 0.5f * elapsed * elapsed);
                        Vector2 gap = ball - new Vector2(x, y) - centerOffset;
                        Vector2 edge = new Vector2(Mathf.Max(0f, Mathf.Abs(gap.x) - extents.x),
                            Mathf.Max(0f, Mathf.Abs(gap.y) - extents.y));
                        kingOrbSpace[candidate] = Mathf.Min(kingOrbSpace[candidate], edge.magnitude);
                    }
                }
            }
            if (kingOrbSpace[0] >= 0.85f) return -1;
            int best = 0;
            for (int i = 1; i < candidateCount; i++)
            {
                float penalty = i >= 3 ? 0.22f : 0.05f;
                if (kingOrbSpace[i] > kingOrbSpace[best] + penalty) best = i;
            }
            return best == 0 ? -1 : best;
        }

        private void CheckKingBombs()
        {
            if (Time.unscaledTime < kingHazardCheckAt) return;
            kingHazardCheckAt = Time.unscaledTime + 0.10f;
            Vector2 position = body.position;
            foreach (StageBomb bomb in FindObjectsByType<StageBomb>(FindObjectsSortMode.None))
            {
                Vector2 delta = (Vector2)bomb.transform.position - position;
                float warningRadius = bomb.BlastRadius + 1.65f;
                if (delta.sqrMagnitude > warningRadius * warningRadius || bomb.RemainingFuseSeconds > 1.1f) continue;
                kingDodgeX = Mathf.Clamp(bomb.transform.position.x + (delta.x > 0f ? -1f : 1f) * (warningRadius + 1.2f), -5f, 14f);
                kingDodgeUntil = Time.unscaledTime + 1.2f;
                return;
            }
        }

        private DrawManager.DrawingState CreateKingShieldTurtle()
        {
            DrawManager.DrawingState state = CreateLaserTurtleDrawing(true);
            var shell = state.Points[DrawManager.Species.Turtle][DrawManager.BodyPart.Torso];
            for (int i = 0; i < shell.Count; i++)
            {
                Vector2 point = shell[i];
                if (!float.IsNaN(point.x)) shell[i] = new Vector2(point.x * 0.6f, point.y * 3.0f);
            }
            return state;
        }

#if NICO_DRAW_AI_TEST
        private void FireAtCrayonKing(bool focusBoss = false)
        {
            if (crayonKingGun == null || !carry.IsHoldingTarget(crayonKingGun.transform)
                || Time.unscaledTime < nextActionAt || Time.unscaledTime < kingAimReadyAt) return;

            Vector2 aim = crayonKingHitbox.transform.position;
            if (kingReachedEscapeFloor && aim.x < body.position.x)
                aim.y += 0.55f;

            if (!focusBoss)
            {
                foreach (StageEnemyCharacter enemy in FindObjectsByType<StageEnemyCharacter>(FindObjectsSortMode.None))
                {
                    if (enemy.IsDefeated || Vector2.Distance(body.position, enemy.transform.position) > 13f) continue;
                    aim = enemy.transform.position;
                    Rigidbody2D enemyBody = enemy.GetComponent<Rigidbody2D>();
                    if (enemyBody != null) aim += enemyBody.linearVelocity * (Vector2.Distance(aim, body.position) / StageGunBullet.TravelSpeed);
                    break;
                }
            }

            // Leave enough health for the first charge so the test exercises both defenses.
            if (aim == (Vector2)crayonKingHitbox.transform.position
                && (!crayonKing.CanTakeGunDamage || !kingReachedEscapeFloor && crayonKing.RemainingHealth <= 65))
                return;

            carry.ScriptedWeaponAim = aim;
            crayonKingGun.UpdateHeldPose(player.GetComponent<BodyBuilder>().GetCarryAnchorWorld(player.FacingDirection), aim);
            crayonKingGun.TryFire(aim);
            nextActionAt = Time.unscaledTime + 0.235f;
        }
#endif

        private void CheckCrayonKingClear()
        {
            AddSmokeCheck(crayonKing != null && crayonKing.RemainingHealth == 0, "defeated the Crayon King", "the Crayon King is still standing");
            AddSmokeCheck(kingShieldSeen, "saw the shelled turtle stop the boss laser", "did not see a shell block a fired laser");
            AddSmokeCheck(kingReachedEscapeFloor, "landed on a charge escape floor", "never reached an escape floor");
            if (slot < 3) AddSmokeCheck(kingHadGun, "picked up the assigned handgun", "did not pick up a handgun");
            if (slot == KingCarrierSlot || slot == 3)
                AddSmokeCheck(kingCarriedTurtleUp, "carried the turtle up with the jump pad", "the turtle was not carried up");
        }
    }
}

using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private static readonly string[] SkywayBazookas = { "obj_166eb20594344962", "obj_42944feaa1e04d15" };
        private StageGimmickSyncManager skywaySync;
        private StageBazooka skywayWeapon;
        private StageBazooka[] skywayWeapons;
        private StageEnemyCharacter[] skywayEnemies;
        private StageMovingSpikePlanet[] skywayPlanets;
        private OnlinePlayerSync routePlayerSync;
        private bool skywayPaired;
        private bool skywayGlided;
        private bool skywayShotDown;
        private bool skywayBoosted;
        private bool skywayLaunchedThisCarry;
        private bool skywayAtGoal;
        private bool skywayLandedOnFinalIsland;
        private float skywayFlightDelay;
        private float skywayPickupStartedAt;
        private float skywayUnarmedSince;

        private void DriveBazookaSkyway()
        {
            PlayerController2D partner = GetPlayerForSlot((slot + 2) % 4);
            if (partner == null) return;
            if (skywaySync == null) skywaySync = FindFirstObjectByType<StageGimmickSyncManager>();
            if (routePlayerSync == null) routePlayerSync = FindFirstObjectByType<OnlinePlayerSync>();
            skywayWeapons ??= FindObjectsByType<StageBazooka>(FindObjectsSortMode.None);
            skywayEnemies ??= FindObjectsByType<StageEnemyCharacter>(FindObjectsSortMode.None);
            skywayPlanets ??= FindObjectsByType<StageMovingSpikePlanet>(FindObjectsSortMode.None);
            lastAction = $"Skyway x={body.position.x:F1} y={body.position.y:F1} vy={body.linearVelocity.y:F1}";

            if (slot < 2)
            {
                if (skywayWeapon == null && TryGetObject(SkywayBazookas[slot], out StageEditorObject marker))
                    skywayWeapon = marker.GetComponent<StageBazooka>();
                if (skywayWeapon == null || !carry.IsHoldingTarget(skywayWeapon.transform)
                    && (skywayWeapon.transform.position.x > -6f || skywayWeapon.transform.position.y < -5f
                        || skywayPickupStartedAt > 0f && Time.unscaledTime - skywayPickupStartedAt > 2.8f))
                {
                    skywayWeapon = FindSkywaySpare();
                    skywayPickupStartedAt = Time.unscaledTime;
                }
                if (skywayWeapon != null) FlyAsBazookaPassenger(skywayWeapon, partner);
            }
            else PilotBazookaPair(partner);
        }

        private StageBazooka FindSkywaySpare()
        {
            StageBazooka nearest = null;
            float best = float.PositiveInfinity;
            foreach (StageBazooka weapon in skywayWeapons)
            {
                if (weapon == null || weapon.Holder != null || weapon.transform.position.x > -15f
                    || weapon.transform.position.y < -5f) continue;
                if (skywaySync != null && skywaySync.TryGetObjectOwnerPlayerId(weapon.transform, out string owner)
                    && !string.IsNullOrEmpty(owner)) continue;
                float range = ((Vector2)weapon.transform.position - body.position).sqrMagnitude;
                if (range >= best) continue;
                best = range;
                nearest = weapon;
            }
            return nearest;
        }

        private void FlyAsBazookaPassenger(StageBazooka bazooka, PlayerController2D bird)
        {
            bool carried = player.IsFriendCarried || !string.IsNullOrEmpty(stageManager.GetOnlineCarrierPlayerId(player));
            if (!carried && body.position.x > 176f)
            {
                routeCheckpoint = "6-3-human-at-goal";
                SteerBirdGunTo(198.45f, false);
                return;
            }
            if (!carry.IsHoldingTarget(bazooka.transform))
            {
                routeCheckpoint = "6-3-pick-up-bazooka";
                if (skywayPickupStartedAt <= 0f) skywayPickupStartedAt = Time.unscaledTime;
                MoveSkywayHumanTo(bazooka.transform.position.x);
                if (Vector2.Distance(body.position, bazooka.transform.position) < 2f && Time.unscaledTime >= nextActionAt)
                {
                    carry.TryPickupForScript(bazooka.transform);
                    nextActionAt = Time.unscaledTime + 0.16f;
                }
                return;
            }

            skywayPickupStartedAt = 0f;
            if (!carried)
            {
                routeCheckpoint = "6-3-meet-bird-with-bazooka";
                MoveSkywayHumanTo(slot == 0 ? -17f : -10f);
                return;
            }
            skywayPaired = true;
            routeCheckpoint = "6-3-fire-down-to-lift-the-pair";
            player.SetScriptedInput(0f, false);
            Vector2 birdPosition = bird.transform.position;
            Vector2 birdVelocity = Vector2.zero;
            routePlayerSync?.TryGetRemoteVelocity(stageManager.GetOnlinePlayerId(bird), out birdVelocity);
            if (Time.unscaledTime < nextActionAt) return;

#if NICO_DRAW_AI_TEST
            Vector3 anchor = player.GetComponent<BodyBuilder>().GetCarryAnchorWorld(player.FacingDirection);
            Vector2 direction;
            StageEnemyCharacter threat = FindSkywayEnemy(birdPosition, birdPosition.x > 180f ? 3f : 2.1f,
                watchBehind: birdPosition.x > 180f);
            if (threat == null) threat = FindSkywayEnemy(anchor, 2.25f);
            if (threat != null)
            {
                Vector2 enemyVelocity = threat.GetComponent<Rigidbody2D>().linearVelocity;
                Vector2 offset = (Vector2)threat.transform.position - (Vector2)anchor;
                direction = (offset + enemyVelocity * (offset.magnitude / 26f)).normalized;
            }
            else
            {
                float desiredApex = SkywayApex(birdPosition.x);
                if (birdPosition.x > 180f || birdPosition.y >= desiredApex - 2.4f || birdVelocity.y > 0.5f) return;
                const float FullDownwardRecoil = 9f * 1.35f * 2.2f;
                float gravity = Mathf.Abs(Physics2D.gravity.y) * 3.3f;
                float desiredVelocity = Mathf.Sqrt(2f * gravity * Mathf.Max(0f, desiredApex - birdPosition.y));
                float pitch = Mathf.Clamp01((desiredVelocity - birdVelocity.y) / FullDownwardRecoil);
                direction = new Vector2(-Mathf.Sqrt(1f - pitch * pitch), -pitch);
                skywayShotDown = true;
            }
            Vector2 aim = (Vector2)anchor + direction * 22f;
            carry.ScriptedWeaponAim = aim;
            bazooka.UpdateHeldPose(anchor, aim);
            bazooka.TryFire(aim);
            nextActionAt = Time.unscaledTime + 0.94f;
#endif
        }

        private void MoveSkywayHumanTo(float targetX)
        {
            float x = body.position.x;
            float delta = targetX - x;
            if (x < -17f && Mathf.Abs(delta) > 0.9f && player.IsGrounded
                && Mathf.Abs(body.linearVelocity.x) < 2.2f && Time.unscaledTime >= nextJumpAt)
            {
                player.SetScriptedInput(Mathf.Sign(delta), true, true);
                nextJumpAt = Time.unscaledTime + 0.65f;
            }
            else SteerBirdGunTo(targetX, false);
        }

        private void PilotBazookaPair(PlayerController2D passenger)
        {
            Vector2 position = body.position;
            if (position.x < 175f) skywayAtGoal = false;
            if (position.x > 193f && position.y < 3.3f && player.IsGrounded)
            {
                PlayerController2D otherBird = GetPlayerForSlot(slot == 2 ? 3 : 2);
                bool bothAtGoal = otherBird != null && otherBird.transform.position.x > 193f
                    && otherBird.transform.position.y < 3.5f;
                if (bothAtGoal)
                {
                    skywayAtGoal = true;
                    if (carry.IsCarryingFriend) carry.SetSlimeAttachmentForScript(false);
                }
            }
            if (skywayAtGoal)
            {
                routeCheckpoint = "6-3-bird-at-goal";
                SteerBirdGunTo(198.45f, false);
                return;
            }

            if (!carry.IsDraggingFriend(passenger.transform))
            {
                routeCheckpoint = "6-3-pair-with-bazooka-human";
                skywayLaunchedThisCarry = false;
                skywayUnarmedSince = 0f;
                if (position.x < 175f) skywayLandedOnFinalIsland = false;
                if (carry.IsCarryingFriend) carry.SetSlimeAttachmentForScript(false);
                float meetingX = slot == 2 ? -17f : -10f;
                bool armed = SkywayIsArmed(passenger);
                SteerBirdGunTo(armed ? Mathf.Clamp(passenger.transform.position.x, -21f, meetingX + 1f) : meetingX, false);
                if (armed && Vector2.Distance(position, passenger.transform.position) < 2.25f
                    && Time.unscaledTime >= nextActionAt)
                {
                    carry.SetSlimeAttachmentForScript(true, passenger.transform);
                    skywayFlightDelay = Time.unscaledTime + (slot == 3 ? 1.45f : 0.25f);
                    nextActionAt = Time.unscaledTime + 0.22f;
                }
                return;
            }

            if (position.x < 0f && !SkywayIsArmed(passenger))
            {
                if (skywayUnarmedSince <= 0f) skywayUnarmedSince = Time.unscaledTime;
                if (Time.unscaledTime - skywayUnarmedSince > 0.9f)
                {
                    carry.SetSlimeAttachmentForScript(false);
                    return;
                }
            }
            else skywayUnarmedSince = 0f;

            skywayPaired = true;
            // This point is left of the first jump pad. Ordinary jumps cannot
            // produce this launch speed, so it verifies recoil on the pilot.
            skywayLaunchedThisCarry |= position.x < -3f && body.linearVelocity.y > 13f;
            skywayBoosted |= skywayLaunchedThisCarry;
            skywayGlided |= player.IsGliding;
            routeCheckpoint = "6-3-glide-after-bazooka-recoil";
            if ((!skywayLaunchedThisCarry || Time.unscaledTime < skywayFlightDelay || position.y < 5.2f) && position.x < -6f)
            {
                SteerBirdGunTo(position.x, true);
                return;
            }
            skywayLandedOnFinalIsland |= position.x > 179f && position.y < 3.4f && player.IsGrounded;
            if (position.x > 179f && !skywayLandedOnFinalIsland)
            {
                routeCheckpoint = "6-3-land-before-final-spike";
                SteerBirdGunTo(183.3f, false);
                return;
            }

            bool hold = false;
            foreach (StageMovingSpikePlanet spike in skywayPlanets)
            {
                if (spike == null) continue;
                Vector2 gap = (Vector2)spike.transform.position - position;
                // On the final island the passenger sits above the bird.
                // Wait back from the lower planet until both drawings fit.
                float lookAhead = skywayLandedOnFinalIsland ? 5.8f : 4.1f;
                float clearance = skywayLandedOnFinalIsland ? 5f : 2.2f;
                if (gap.x < 0f || gap.x > lookAhead || Mathf.Abs(gap.y) > clearance) continue;
                hold = true;
                break;
            }
            StageEnemyCharacter enemy = FindSkywayEnemy(position, 1.5f);
            if (enemy == null) enemy = FindSkywayEnemy(passenger.transform.position, 1.5f);
            if (enemy != null && enemy.transform.position.x - position.x < 6f) hold = true;
            float x = hold ? position.x - 0.2f : 198.45f;
            SteerBirdGunTo(x, !skywayLandedOnFinalIsland);
        }

        private static float SkywayApex(float x)
        {
            if (x < -5f) return 12.4f;
            // Leave room above the carried human near the low upper patrols.
            if (x is > 119f and < 143f || x > 166f) return 11.5f;
            if (x is > 94f and < 111f) return 15f;
            return 13.5f;
        }

        private bool SkywayIsArmed(PlayerController2D passenger)
        {
            string playerId = stageManager.GetOnlinePlayerId(passenger);
            PlayerCarryController passengerCarry = passenger.GetComponent<PlayerCarryController>();
            foreach (StageBazooka weapon in skywayWeapons)
            {
                if (weapon == null || ((Vector2)weapon.transform.position - (Vector2)passenger.transform.position).sqrMagnitude > 9f) continue;
                if (weapon.Holder == passengerCarry
                    || skywaySync != null && skywaySync.TryGetObjectOwnerPlayerId(weapon.transform, out string owner)
                    && owner == playerId) return true;
            }
            return false;
        }

        private StageEnemyCharacter FindSkywayEnemy(Vector2 position, float heightTolerance, bool watchBehind = false)
        {
            StageEnemyCharacter nearest = null;
            float range = 11f;
            foreach (StageEnemyCharacter enemy in skywayEnemies)
            {
                if (enemy == null || enemy.IsDefeated) continue;
                Vector2 delta = (Vector2)enemy.transform.position - position;
                float distance = watchBehind ? Mathf.Abs(delta.x) : delta.x;
                if (distance < 1.6f || distance > range || Mathf.Abs(delta.y) > heightTolerance) continue;
                nearest = enemy;
                range = distance;
            }
            return nearest;
        }

        private void CheckBazookaSkywayClear()
        {
            AddSmokeCheck(skywayPaired, "formed a bird and bazooka pair", "the assigned bird and human never paired");
            if (slot < 2)
                AddSmokeCheck(skywayShotDown, "fired a bazooka downward while carried", "did not fire a carried bazooka");
            else
                AddSmokeCheck(skywayBoosted && skywayGlided && skywayAtGoal,
                    "gained height from recoil, glided and landed at the goal",
                    "did not observe the pilot's recoil, glide or goal landing");
        }
    }
}

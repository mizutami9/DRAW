using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private static readonly float[] BirdGunPadXs = { 1.5f, 47f, 83.5f, 101.85f, 121f };
        private StageBulletBreakableWall[] birdGunWalls;
        private StageEnemyCharacter[] birdGunEnemies;
        private StageGimmickSyncManager birdGunSync;
        private int birdGunNextPad;
        private bool birdGunCarried;
        private bool birdGunGlided;
        private bool birdGunShotWhileCarried;
        private bool birdGunLandedAtGoal;
        private float birdGunAimStartedAt = -1f;

        private DrawManager.DrawingState CreateLongGlideBirdDrawing()
        {
            DrawManager.DrawingState state = drawManager.CreateState();
            state.Species = DrawManager.Species.Bird;
            state.Part = DrawManager.BodyPart.LeftWing;
            foreach (KeyValuePair<DrawManager.BodyPart, List<Vector2>> part in state.Points[DrawManager.Species.Bird])
            {
                List<Vector2> points = part.Value;
                if (points.Count == 0) continue;
                Vector2 socket = part.Key == DrawManager.BodyPart.Torso ? Vector2.zero : points[0];
                for (int index = 1; index < points.Count; index++)
                    if (!float.IsNaN(points[index].x)) points[index] = socket + (points[index] - socket) * (0.52f + slot * 0.04f);
                if (part.Key != DrawManager.BodyPart.LeftWing && part.Key != DrawManager.BodyPart.RightWing) continue;
                float direction = part.Key == DrawManager.BodyPart.LeftWing ? -1f : 1f;
                for (int index = 0; index < 14; index++)
                {
                    float x = 80f + index * (2.6f + slot * 0.15f);
                    points.Add(socket + new Vector2(direction * x, index % 2 == 0 ? 47f : -48f));
                }
            }
            return state;
        }

        private void DriveBirdGunCourse()
        {
            if (!TryGetObject(slot % 2 == 0 ? "3-3_gun" : "3-3_gun_2", out StageEditorObject gunObject)) return;
            if (birdGunWalls == null)
            {
                birdGunWalls = FindObjectsByType<StageBulletBreakableWall>(FindObjectsSortMode.None);
                birdGunEnemies = FindObjectsByType<StageEnemyCharacter>(FindObjectsSortMode.None);
                birdGunSync = FindFirstObjectByType<StageGimmickSyncManager>();
            }
            StageGun gun = gunObject.GetComponent<StageGun>();
            if (gun == null) return;
            if (slot >= 2)
                PilotBirdGunPair(gun);
            else
                DriveBirdGunPassenger(gun);
        }

        private void PilotBirdGunPair(StageGun gun)
        {
            Vector2 position = body.position;
            PlayerController2D teammate = GetPlayerForSlot(slot - 2);
            if (teammate == null) return;

            if (position.x > 137.5f && position.y < 2f && player.IsGrounded)
            {
                birdGunLandedAtGoal = true;
                if (carry.IsCarryingFriend) carry.SetSlimeAttachmentForScript(false);
            }
            if (birdGunLandedAtGoal)
            {
                routeCheckpoint = "3-3-pair-at-goal";
                SteerBirdGunTo(141.4f, false);
                return;
            }

            if (!carry.IsDraggingFriend(teammate.transform))
            {
                routeCheckpoint = "3-3-pair-with-armed-human";
                if (carry.IsCarryingFriend) carry.SetSlimeAttachmentForScript(false);
                Vector2 otherPosition = teammate.transform.position;
                float meetingX = slot == 2 ? -5.7f : -2.5f;
                SteerBirdGunTo(Mathf.Clamp(otherPosition.x, meetingX - 0.3f, meetingX + 0.9f),
                    position.y > otherPosition.y + 1.4f);
                string humanId = stageManager.GetOnlinePlayerId(teammate);
                bool humanHasGun = gun.Holder == teammate.GetComponent<PlayerCarryController>()
                    || birdGunSync != null && birdGunSync.TryGetObjectOwnerPlayerId(gun.transform, out string gunOwner)
                        && gunOwner == humanId && Vector2.Distance(gun.transform.position, otherPosition) < 2f;
                if (humanHasGun && Vector2.Distance(position, otherPosition) < 2.2f
                    && Time.unscaledTime >= nextActionAt)
                {
                    nextActionAt = Time.unscaledTime + 0.2f;
                    carry.SetSlimeAttachmentForScript(true, teammate.transform);
                }
                return;
            }

            birdGunCarried = true;
            birdGunGlided |= player.IsGliding;
            if (birdGunNextPad < BirdGunPadXs.Length
                && Mathf.Abs(position.x - BirdGunPadXs[birdGunNextPad]) < 2.15f
                && body.linearVelocity.y > 25f)
            {
                birdGunNextPad++;
                AddSmokeCheck(true, $"launched the pair from jump pad {birdGunNextPad}", string.Empty);
            }

            routeCheckpoint = birdGunNextPad < BirdGunPadXs.Length ? $"3-3-fly-to-pad-{birdGunNextPad + 1}" : "3-3-fly-to-goal";
            float landingX = birdGunNextPad < BirdGunPadXs.Length ? BirdGunPadXs[birdGunNextPad] : 139.5f;
            float targetX = landingX;
            foreach (StageBulletBreakableWall wall in birdGunWalls)
            {
                if (wall == null || wall.IsBroken || wall.transform.position.x <= position.x) continue;
                targetX = Mathf.Min(targetX, wall.transform.position.x - 2.45f);
            }
            bool glide = birdGunNextPad > 0 && Mathf.Abs(position.x - landingX) > 0.55f;
            if (birdGunNextPad > 0 && position.y > 1.5f)
            {
                foreach (StageEnemyCharacter enemy in birdGunEnemies)
                {
                    if (enemy == null || enemy.IsDefeated) continue;
                    Vector2 gap = (Vector2)enemy.transform.position - position;
                    if (gap.x >= 0f && gap.x < 4.5f && gap.y > -1.6f && gap.y < 4f)
                        targetX = Mathf.Min(targetX, position.x);
                    if (Mathf.Abs(position.x - landingX) < 1.2f && Mathf.Abs(enemy.transform.position.x - landingX) < 2.7f
                        && gap.y < 0f && gap.y > -11f)
                        glide = true;
                }
            }
            if (birdGunNextPad == 4 && position.x >= 109f && position.x < 119f && position.y > 11f)
                glide = false;
            SteerBirdGunTo(targetX, glide);
        }

        private void DriveBirdGunPassenger(StageGun gun)
        {
            Vector2 position = body.position;
            if (!carry.IsHoldingTarget(gun.transform))
            {
                routeCheckpoint = "3-3-pick-up-assigned-handgun";
                SteerBirdGunTo(gun.transform.position.x, false);
                if (Vector2.Distance(position, gun.transform.position) < 1.8f && Time.unscaledTime >= nextActionAt)
                {
                    nextActionAt = Time.unscaledTime + 0.18f;
                    carry.TryPickupForScript(gun.transform);
                }
                return;
            }

            bool carriedNow = !string.IsNullOrEmpty(stageManager.GetOnlineCarrierPlayerId(player)) || player.IsFriendCarried;
            birdGunCarried |= carriedNow;
            if (!carriedNow && position.x >= 135f)
            {
                routeCheckpoint = "3-3-human-at-goal";
                SteerBirdGunTo(141.4f, false);
                return;
            }
            routeCheckpoint = carriedNow ? "3-3-aim-and-shoot-from-bird" : "3-3-wait-for-bird";
            if (carriedNow) player.SetScriptedInput(0f, false);
            else SteerBirdGunTo(slot == 0 ? -5.7f : -2.5f, false);
            if (carriedNow) AimBirdGun(gun);
        }

        private void SteerBirdGunTo(float targetX, bool glide)
        {
            float error = targetX - body.position.x;
            float direction = Mathf.Abs(error) < 0.12f ? 0f : Mathf.Clamp(error * 0.95f - body.linearVelocity.x * 0.07f, -1f, 1f);
            player.SetScriptedInput(direction, glide);
        }

        private void AimBirdGun(StageGun gun)
        {
#if NICO_DRAW_AI_TEST
            Vector2 position = body.position;
            Vector2 aim = position + Vector2.right * 12f;
            StageEnemyCharacter targetEnemy = null;
            float nearest = 25f * 25f;
            if (position.x > 25f)
            {
                foreach (StageEnemyCharacter enemy in birdGunEnemies)
                {
                    if (enemy == null || enemy.IsDefeated || !enemy.gameObject.activeInHierarchy) continue;
                    Vector2 enemyPosition = enemy.transform.position;
                    if (enemyPosition.x < position.x - 2f || enemyPosition.y < -10f) continue;
                    float distance = (enemyPosition - position).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    targetEnemy = enemy;
                }
            }
            if (targetEnemy != null)
            {
                Vector2 enemyPosition = targetEnemy.transform.position;
                Vector2 velocity = targetEnemy.GetComponent<Rigidbody2D>().linearVelocity;
                aim = enemyPosition + velocity * Mathf.Sqrt(nearest) / StageGunBullet.TravelSpeed;
            }
            else
            {
                StageBulletBreakableWall nextWall = null;
                foreach (StageBulletBreakableWall wall in birdGunWalls)
                {
                    if (wall == null || wall.IsBroken || wall.transform.position.x < position.x) continue;
                    if (nextWall == null || wall.transform.position.x < nextWall.transform.position.x) nextWall = wall;
                }
                if (nextWall == null || nextWall.transform.position.x - position.x > 34f) return;
                aim = new Vector2(nextWall.transform.position.x, Mathf.Clamp(position.y + 0.45f, -9f, 24.5f));
            }
            carry.ScriptedWeaponAim = aim;
            if (birdGunAimStartedAt < 0f) birdGunAimStartedAt = Time.unscaledTime;
            if (Time.unscaledTime - birdGunAimStartedAt < 0.12f || Time.unscaledTime < nextActionAt) return;
            nextActionAt = Time.unscaledTime + 0.24f;
            gun.UpdateHeldPose(player.GetComponent<BodyBuilder>().GetCarryAnchorWorld(player.FacingDirection), aim);
            gun.TryFire(aim);
            birdGunShotWhileCarried = true;
#endif
        }

        private void CheckBirdGunClear()
        {
            AddSmokeCheck(birdGunCarried, "formed an armed human and bird pair", "the assigned pair never carried");
            if (slot >= 2)
            {
                AddSmokeCheck(birdGunNextPad == BirdGunPadXs.Length && birdGunGlided,
                    "glided as a pair and launched from all five pads", "a bird skipped a pad or did not glide");
            }
            else
                AddSmokeCheck(birdGunShotWhileCarried, "fired the handgun while carried", "the human did not shoot while carried");
            int walls = 0;
            if (birdGunWalls != null)
                foreach (StageBulletBreakableWall wall in birdGunWalls)
                    if (wall != null && wall.IsBroken) walls++;
            AddSmokeCheck(walls == 4, "broke the four bullet walls", "a bullet wall remained closed");
            bool defeated = false;
            if (birdGunEnemies != null)
                foreach (StageEnemyCharacter enemy in birdGunEnemies)
                    defeated |= enemy == null || enemy.IsDefeated;
            AddSmokeCheck(defeated, "defeated a flying enemy", "no flying enemy was defeated");
            AddSmokeCheck(deaths == 0, "finished without respawning", "a participant respawned during the run");
        }
    }
}

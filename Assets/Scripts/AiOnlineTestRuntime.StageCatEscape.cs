using System;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private static readonly float[] CatEscapeGapEdges = { 14f, 29f, 45f };
        private static readonly float[] CatEscapeJumpMarks = { 7.5f, 27.75f, 40.25f };
        private StageCatEscapeController catEscapeCourse;
        private StageCatEscapeScratchTarget[] catEscapeLaneBoxes;
        private bool catEscapeJumpedOnCourse;
        private bool catEscapeSawTrapdoors;

        private void DriveCatEscape()
        {
            if (catEscapeCourse == null)
            {
                catEscapeCourse = FindFirstObjectByType<StageCatEscapeController>();
                if (catEscapeCourse == null) return;
                catEscapeLaneBoxes = Array.FindAll(catEscapeCourse.GetComponentsInChildren<StageCatEscapeScratchTarget>(true),
                    box => box.TryGetComponent(out StageEditorObject marker)
                        && marker.objectId.StartsWith($"2-3_lane_{slot}_box_", StringComparison.Ordinal));
            }

            Vector2 position = body.position;
            float shaftX = 114f + slot * 7f;
            float laneY = -70f + slot * 14f;
            if (catEscapeCourse.DropRoomPhase < 6)
            {
                if (position.x >= 105.5f)
                {
                    routeCheckpoint = "2-3-stand-on-assigned-marker";
                    SteerCatEscapeTo(shaftX);
                }
                else if (position.x >= 49f)
                {
                    routeCheckpoint = "2-3-scratch-through-box-field";
                    carry.PressCatScratchForScript();
                    player.SetScriptedInput(1f, false);
                }
                else
                {
                    routeCheckpoint = "2-3-jump-across-platforms";
                    bool nearEdge = false;
                    for (int i = 0; i < CatEscapeGapEdges.Length; i++)
                    {
                        if (position.x < CatEscapeJumpMarks[i] || position.x > CatEscapeGapEdges[i] + 0.5f) continue;
                        nearEdge = true;
                        break;
                    }
                    bool jump = player.IsGrounded && Time.unscaledTime >= nextJumpAt && nearEdge;
                    if (jump)
                    {
                        catEscapeJumpedOnCourse = true;
                        nextJumpAt = Time.unscaledTime + 0.30f;
                    }
                    player.SetScriptedInput(1f, jump || Time.unscaledTime < nextJumpAt - 0.15f, jump);
                }
                return;
            }

            catEscapeSawTrapdoors = true;
            if (position.x < shaftX + 2.1f && position.y > laneY + 5.1f)
            {
                routeCheckpoint = "2-3-drop-into-assigned-lane";
                SteerCatEscapeTo(shaftX);
                return;
            }

            if (position.x >= 198f && position.x < 258f && TryApproachCatEscapeEnemy())
            {
                routeCheckpoint = "2-3-scratch-lane-enemies";
                return;
            }

            if (position.x < shaftX + 26.4f)
            {
                routeCheckpoint = "2-3-scratch-lane-boxes";
                DriveCatEscapeLaneBoxes();
                return;
            }

            routeCheckpoint = position.x < 214f ? "2-3-press-cooperative-switches"
                : position.x < 258f ? "2-3-pass-enemy-gate"
                : position.x < 312f ? "2-3-scratch-team-walls" : "2-3-run-to-goal";
            if (position.x >= 258f && position.x < 312f)
                carry.PressCatScratchForScript();
            SteerCatEscapeTo(419f);
        }

        private void DriveCatEscapeLaneBoxes()
        {
            Vector2 position = body.position;
            if (Mathf.Abs(body.linearVelocity.x) < 2f)
            {
                StageCatEscapeScratchTarget nearest = null;
                float nearestDistance = 2.3f;
                foreach (StageCatEscapeScratchTarget box in catEscapeLaneBoxes)
                {
                    if (box == null || box.IsBroken || !box.gameObject.activeInHierarchy) continue;
                    float distance = box.DistanceTo(position);
                    if (distance >= nearestDistance) continue;
                    nearest = box;
                    nearestDistance = distance;
                }
                if (nearest != null)
                {
                    int direction = nearest.transform.position.x < position.x - 0.15f ? -1 : 1;
                    if (player.FacingDirection != direction)
                        player.SetScriptedInput(direction * 0.18f, false);
                    else
                    {
                        player.SetScriptedInput(direction * 0.2f, false);
                        carry.PressCatScratchForScript();
                    }
                    return;
                }
            }
            carry.PressCatScratchForScript();
            player.SetScriptedInput(1f, false);
        }

        private bool TryApproachCatEscapeEnemy()
        {
            StageEnemyCharacter next = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (StageEnemyCharacter enemy in catEscapeCourse.GetLaneEnemies(slot))
            {
                if (enemy == null || enemy.IsDefeated) continue;
                float distance = Mathf.Abs(enemy.transform.position.x - body.position.x);
                if (distance >= nearestDistance) continue;
                next = enemy;
                nearestDistance = distance;
            }
            if (next == null) return false;

            float delta = next.transform.position.x - body.position.x;
            int direction = delta < 0f ? -1 : 1;
            if (direction != player.FacingDirection)
            {
                player.SetScriptedInput(direction * 0.18f, false);
                return true;
            }
            lastAction = $"enemy at {next.transform.position.x:0.0},{next.transform.position.y:0.0}, distance {nearestDistance:0.0}";
            if (nearestDistance <= 3.85f)
            {
                player.SetScriptedInput(0f, false);
                if (carry.PressCatScratchForScript())
                    AddSmokeCheck(true, "used the normal cat scratch on a lane enemy", string.Empty);
            }
            else
                SteerCatEscapeTo(next.transform.position.x - direction * 3.7f, 0.34f);
            return true;
        }

        private void SteerCatEscapeTo(float x, float maximumInput = 1f)
        {
            float delta = x - body.position.x;
            float input = Mathf.Abs(delta) < 0.16f ? 0f
                : Mathf.Clamp(delta * 0.92f - body.linearVelocity.x * 0.065f, -maximumInput, maximumInput);
            player.SetScriptedInput(input, false);
        }

        private void CheckCatEscapeClear()
        {
            AddSmokeCheck(!player.ControlsEnabled, "controls stayed disabled at the finish",
                "course synchronization enabled controls after the finish");
            AddSmokeCheck(catEscapeJumpedOnCourse, "jumped on the first course", "no first-course jump was observed");
            AddSmokeCheck(catEscapeSawTrapdoors && catEscapeCourse != null && catEscapeCourse.AreAllOriginalCatsAlive,
                "all cats survived the drop room and lower lanes", "a cat was missing at the end of the run");
            AddSmokeCheck(catEscapeCourse != null && catEscapeCourse.WereLaneSwitchesPressed(slot),
                "pressed all three switches in the assigned lane", "an assigned lane switch remained unpressed");
            bool enemiesDefeated = catEscapeCourse != null && catEscapeCourse.GetLaneEnemies(slot).Count == 3;
            if (enemiesDefeated)
                foreach (StageEnemyCharacter enemy in catEscapeCourse.GetLaneEnemies(slot))
                    enemiesDefeated &= enemy == null || enemy.IsDefeated;
            AddSmokeCheck(enemiesDefeated,
                "defeated the three enemies in the assigned lane", "an enemy in the assigned lane survived");
            AddSmokeCheck(catEscapeCourse != null && catEscapeCourse.WereAllTeamWallsBroken(),
                "broke all three shared scratch walls", "a shared scratch wall did not break");
        }
    }
}

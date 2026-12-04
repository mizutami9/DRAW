using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private StageSlimeCrateChallengeController slimeCrateStage;
        private readonly List<Collider2D> slimeSpikeHits = new List<Collider2D>();
        private readonly HashSet<StageValueCrate> slimeSpikeCrates = new HashSet<StageValueCrate>();
        private int slimeRound;
        private int slimeAttempt;
        private int slimeSpikes;
        private bool slimeWasEliminated;
        private bool slimeReachedAllRounds;
        private float slimeMoveX;
        private float nextSlimeDecision;

        private DrawManager.DrawingState CreateCrateSlimeDrawing()
        {
            DrawManager.DrawingState drawing = drawManager.CreateState();
            drawing.Species = DrawManager.Species.Slime;
            drawing.Part = DrawManager.BodyPart.SlimeBody;
            List<Vector2> outline = drawing.Points[drawing.Species][drawing.Part];
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 point = outline[i];
                if (!float.IsNaN(point.x))
                    outline[i] = Vector2.Scale(point, new Vector2(0.44f + slot * 0.055f, 0.65f - slot * 0.045f));
            }
            return drawing;
        }

        private void ObserveSlimeCrateState()
        {
            if (slimeCrateStage == null)
                slimeCrateStage = FindFirstObjectByType<StageSlimeCrateChallengeController>();
            if (slimeCrateStage == null) return;
            if (routePlayerSync == null) routePlayerSync = FindFirstObjectByType<OnlinePlayerSync>();
            if (slimeRound != slimeCrateStage.CurrentRound || slimeAttempt != slimeCrateStage.RoundAttempt)
            {
                if (slimeRound == slimeCrateStage.CurrentRound) retries++;
                slimeRound = slimeCrateStage.CurrentRound;
                slimeAttempt = slimeCrateStage.RoundAttempt;
                slimeMoveX = (slot - 1.5f) * 12f;
                nextSlimeDecision = Time.unscaledTime + 0.10f + slot * 0.08f;
                slimeReachedAllRounds |= slimeRound == 3;
            }
            bool eliminated = stageManager.IsPlayerEliminated(player);
            if (eliminated && !slimeWasEliminated)
            {
                deaths++;
                RecordIncident("elimination", "Slime crate arena eliminated this player.", false);
            }
            slimeWasEliminated = eliminated;
            lastAction = $"Round {slimeRound}: {slimeCrateStage.BrokenCrateCount}/{slimeCrateStage.RoundTarget} crates ({slimeCrateStage.PlayTimeRemaining:F1}s left)";
        }

        private void DriveSlimeCrateCourse()
        {
            if (slimeCrateStage == null || !slimeCrateStage.IsPlaying) return;
            routeCheckpoint = "5-2-break-crates-without-hitting-friends";
            Vector2 position = body.position;
            float lane = (slot - 1.5f) * 12f;
            if (slimeCrateStage.PlayTimeRemaining > 43.4f && Mathf.Abs(lane - position.x) > 2f)
            {
                player.SetScriptedInput(Mathf.Sign(lane - position.x), false);
                return;
            }
            if (Time.unscaledTime >= nextSlimeDecision)
            {
                bool foundSpike = TryFindSafeSlimeSpike(out Vector2 aim);
                if (foundSpike)
                {
                    carry.ApplyActionForScript(false, true, aim, true);
                    slimeSpikes++;
                    nextSlimeDecision = Time.unscaledTime + 0.56f;
                }
                else
                {
                    nextSlimeDecision = Time.unscaledTime + 0.20f;
                }
                bool needToSweep = slimeCrateStage.PlayTimeRemaining < 16f
                    || slimeCrateStage.BrokenCrateCount >= slimeCrateStage.RoundTarget - 35;
                float penalty = needToSweep ? 0.04f : 0.16f;
                float bestCost = float.PositiveInfinity;
                foreach (StageValueCrate crate in FindObjectsByType<StageValueCrate>(FindObjectsSortMode.None))
                {
                    Vector2 target = crate.transform.position;
                    float cost = Mathf.Abs(target.x - position.x) * 0.42f
                        + Mathf.Abs(target.y - position.y) * 0.70f + Mathf.Abs(target.x - lane) * penalty;
                    if (cost >= bestCost) continue;
                    bestCost = cost;
                    slimeMoveX = target.x;
                }
            }

            // The springs provide vertical traversal. Jump off the central redraw
            // platform if the nearest remaining crates are outside spike range.
            float deltaX = slimeMoveX - position.x;
            float horizontal = Mathf.Clamp(deltaX - body.linearVelocity.x * 0.08f, -1f, 1f);
            bool jump = Mathf.Abs(deltaX) > 2f && player.IsGrounded && Time.unscaledTime >= nextJumpAt;
            if (jump) nextJumpAt = Time.unscaledTime + 0.8f;
            player.SetScriptedInput(horizontal, jump, jump);
        }

        private bool TryFindSafeSlimeSpike(out Vector2 bestDirection)
        {
            bestDirection = Vector2.zero;
            int bestScore = 0;
            ContactFilter2D filter = new ContactFilter2D().NoFilter();
            for (int sample = 0; sample < 16; sample++)
            {
                float angle = sample * Mathf.PI / 8f;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                carry.GetSlimeSpikeGeometry(direction, out _, out _, out Vector2 center, out Vector2 size, out float rotation);
                if (CouldHitMovingSlime(center, size, direction)) continue;
                Physics2D.OverlapBox(center, size, rotation, filter, slimeSpikeHits);
                bool dangerous = false;
                slimeSpikeCrates.Clear();
                int enemyScore = 0;
                foreach (Collider2D hit in slimeSpikeHits)
                {
                    PlayerController2D teammate = hit.GetComponentInParent<PlayerController2D>();
                    if (teammate != null && teammate != player)
                    {
                        dangerous = true;
                        break;
                    }
                    StageValueCrate crate = hit.GetComponentInParent<StageValueCrate>();
                    if (crate != null && !crate.IsBroken) slimeSpikeCrates.Add(crate);
                    StageEnemyCharacter enemy = hit.GetComponentInParent<StageEnemyCharacter>();
                    if (enemy != null && !enemy.IsDefeated)
                        enemyScore = Mathf.Max(enemyScore,
                            Vector2.Distance(body.position, enemy.transform.position) < 4f ? 10 : 3);
                }
                int score = slimeSpikeCrates.Count + enemyScore;
                if (dangerous || score <= bestScore) continue;
                bestScore = score;
                bestDirection = direction;
            }
            return bestScore > 0;
        }

        private bool CouldHitMovingSlime(Vector2 center, Vector2 size, Vector2 direction)
        {
            Vector2 transverse = new Vector2(-direction.y, direction.x);
            for (int i = 0; i < 4; i++)
            {
                if (i == slot) continue;
                PlayerController2D teammate = GetPlayerForSlot(i);
                if (teammate == null || !teammate.gameObject.activeInHierarchy) continue;
                Vector2 relative = (Vector2)teammate.transform.position - center;
                Vector2 prediction = routePlayerSync != null
                    && routePlayerSync.TryGetRemoteVelocity(stageManager.GetOnlinePlayerId(teammate), out Vector2 velocity)
                    ? Vector2.ClampMagnitude(velocity * 0.10f, 2f) : Vector2.zero;
                Vector2 closest = relative + prediction * 0.55f;
                if (Mathf.Abs(Vector2.Dot(closest, direction)) < size.y * 0.5f + 0.8f + Mathf.Abs(Vector2.Dot(prediction, direction)) * 0.55f
                    && Mathf.Abs(Vector2.Dot(closest, transverse)) < size.x * 0.5f + 0.85f + Mathf.Abs(Vector2.Dot(prediction, transverse)) * 0.55f)
                    return true;
            }
            return false;
        }

        private void CheckSlimeCrateClear()
        {
            AddSmokeCheck(slimeReachedAllRounds && slimeCrateStage != null
                && slimeCrateStage.BrokenCrateCount == slimeCrateStage.RoundTarget,
                "cleared all three crate rounds", "did not finish all three crate rounds");
            AddSmokeCheck(player.CurrentSpecies == DrawManager.Species.Slime && slimeSpikes > 0,
                "used aimed slime spikes", "did not use the assigned slime ability");
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private StageCollectible[] coinDescentCoins;
        private StageEditorObject[] coinDescentMarkers;
        private readonly List<(Vector2 Position, int Value)> coinDescentNearbyCoins = new();
        private readonly List<Vector2> coinDescentNearbyObstacles = new();
        private float coinDescentNextSteer;
        private float coinDescentTargetX;
        private float coinDescentReadyDeadline;
        private bool coinDescentGlided;

        private DrawManager.DrawingState CreateCoinDescentBirdDrawing()
        {
            DrawManager.DrawingState state = CreateLongGlideBirdDrawing();
            foreach (var part in state.Points[DrawManager.Species.Bird])
            {
                List<Vector2> points = part.Value;
                if (points.Count == 0) continue;
                Vector2 origin = points[0];
                float scale = part.Key == DrawManager.BodyPart.LeftWing || part.Key == DrawManager.BodyPart.RightWing
                    ? 0.73f : 0.48f;
                for (int i = 1; i < points.Count; i++)
                    points[i] = origin + (points[i] - origin) * scale;
            }
            return state;
        }

        private bool TryPrepareCoinDescentBird()
        {
            if (!stageManager.IsChallengeReadyRoomActive) return false;
            routeCheckpoint = "9-2-wait-for-all-ready";
            if (!HoldRegressionReadyRoomAutoReady) return true;
            if (!stageManager.IsDrawingMode && player.CurrentSpecies == DrawManager.Species.Bird)
            {
                HoldRegressionReadyRoomAutoReady = false;
                return true;
            }

            routeCheckpoint = "9-2-confirm-bird-in-ready-room";
            if (coinDescentReadyDeadline > 0f)
            {
                if (Time.unscaledTime < coinDescentReadyDeadline) return true;
                if (stageManager.IsDrawingMode) stageManager.CancelDrawingMode();
                AddSmokeCheck(false, string.Empty, "bird drawing could not be confirmed in the ready room");
                HoldRegressionReadyRoomAutoReady = false;
                return true;
            }

            if (!stageManager.CanEnterDrawingMode()) return true;
            stageManager.EnterDrawingMode();
            if (!stageManager.IsDrawingMode) return true;
            drawManager.ResetAllToDefault();
            drawManager.LoadState(CreateCoinDescentBirdDrawing(), false);
            drawManager.ConfirmDrawing();
            coinDescentReadyDeadline = Time.unscaledTime + 5f;
            return true;
        }

        private void DriveCoinDescent()
        {
            Vector2 position = body.position;
            float laneCenter = Mathf.Lerp(-12f, 12f, slot / 3f);
            if (stageManager.ChallengeStarting || position.y > -4f)
            {
                routeCheckpoint = "9-2-spread-out";
                SteerBirdGunTo(laneCenter, false);
                return;
            }

            coinDescentGlided |= player.IsGliding;
            if (coinDescentCoins == null || coinDescentCoins.Length == 0 || coinDescentCoins[0] == null)
            {
                coinDescentCoins = FindObjectsByType<StageCollectible>(FindObjectsSortMode.None);
                coinDescentMarkers = System.Array.FindAll(
                    FindObjectsByType<StageEditorObject>(FindObjectsSortMode.None), IsCoinDescentObstacle);
                coinDescentNextSteer = 0f;
            }

            if (Time.unscaledTime >= coinDescentNextSteer)
            {
                coinDescentNextSteer = Time.unscaledTime + 0.12f;
                coinDescentTargetX = ChooseCoinDescentTarget(position, laneCenter);
            }
            routeCheckpoint = "9-2-glide-and-collect";
            lastAction = $"coin descent {stageManager.ChallengeCollectedCount}/{stageManager.ChallengeRequiredCollectionCount}"
                + $" steer={coinDescentTargetX:F1} glide={player.IsGliding}";
            SteerBirdGunTo(coinDescentTargetX, true);
        }

        private float ChooseCoinDescentTarget(Vector2 position, float laneCenter)
        {
            coinDescentNearbyCoins.Clear();
            foreach (StageCollectible coin in coinDescentCoins)
            {
                if (coin == null || !coin.gameObject.activeInHierarchy) continue;
                Vector2 coinPosition = coin.transform.position;
                float depth = position.y - coinPosition.y;
                if (depth >= -0.55f && depth <= 4f)
                    coinDescentNearbyCoins.Add((coinPosition, coin.CollectibleValue));
            }
            coinDescentNearbyObstacles.Clear();
            foreach (StageEditorObject marker in coinDescentMarkers)
            {
                if (marker == null || !marker.gameObject.activeInHierarchy) continue;
                Vector2 obstacle = marker.transform.position;
                float depth = position.y - obstacle.y;
                if (depth >= -1.4f && depth <= 6f) coinDescentNearbyObstacles.Add(obstacle);
            }

            float target = Mathf.Clamp(laneCenter, -15.5f, 15.5f);
            float best = float.NegativeInfinity;
            for (float x = -15.5f; x <= 15.5f; x += 0.5f)
            {
                float travel = Mathf.Abs(x - position.x);
                if (travel > 9f) continue;

                float score = -0.17f * Mathf.Abs(x - laneCenter) - 0.14f * travel;
                foreach (var coin in coinDescentNearbyCoins)
                {
                    float depth = position.y - coin.Position.y;
                    if (Mathf.Abs(x - coin.Position.x) > 0.95f) continue;
                    if (travel > 2f + depth * 3.2f) continue;
                    score += (1.5f - 0.16f * Mathf.Abs(depth)) * (1f + (coin.Value - 1) * 0.45f);
                }
                foreach (Vector2 obstacle in coinDescentNearbyObstacles)
                {
                    float depth = position.y - obstacle.y;
                    float crossingX = Mathf.Lerp(position.x, x, Mathf.InverseLerp(-0.5f, 2.8f, depth));
                    float clearance = Mathf.Min(Mathf.Abs(x - obstacle.x), Mathf.Abs(crossingX - obstacle.x));
                    score -= 28f * Mathf.Clamp01(1f - clearance / 3.5f);
                }

                if (score <= best) continue;
                best = score;
                target = x;
            }
            return target;
        }

        private static bool IsCoinDescentObstacle(StageEditorObject marker)
        {
            string id = marker.objectId;
            return id != null && (id.StartsWith("9-2_spike_", System.StringComparison.Ordinal)
                || id.StartsWith("9-2_moving_spike_", System.StringComparison.Ordinal)
                || id.StartsWith("9-2_wall_spikes_", System.StringComparison.Ordinal)
                || id.StartsWith("9-2_enemy_", System.StringComparison.Ordinal));
        }

        private void CheckCoinDescentClear()
        {
            AddSmokeCheck(player.CurrentSpecies == DrawManager.Species.Bird && coinDescentGlided,
                "descended as a bird using glide", "bird glide was not observed");
            AddSmokeCheck(stageManager.ChallengeCollectedCount >= stageManager.ChallengeRequiredCollectionCount,
                $"synchronized coin total {stageManager.ChallengeCollectedCount}",
                $"final coin total was {stageManager.ChallengeCollectedCount}/{stageManager.ChallengeRequiredCollectionCount}");
        }
    }
}

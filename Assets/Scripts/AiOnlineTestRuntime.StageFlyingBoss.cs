using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private StageFlyingPlatformBossController flyingStage;
        private bool flyingAttemptSeen;
        private bool flyingWasEliminated;
        private bool flyingCaptured;
        private float flyingNextPlan;
        private float flyingNextShot;
        private float flyingNextBomb;
        private float flyingPreviousBossTime;
        private Vector2 flyingPreviousBoss;
        private Vector2 flyingBossVelocity;
        private Vector2 flyingMovement;
        private int flyingFired;
        private int flyingBombs;
        private int flyingAvoided;
        private int flyingMaximumHoming;

        private void DriveFlyingBoss()
        {
            if (stageManager.IsChallengeReadyRoomActive) return;
            if (flyingStage == null)
            {
                flyingStage = FindFirstObjectByType<StageFlyingPlatformBossController>();
                if (flyingStage == null) return;
                if (flyingAttemptSeen) retries++;
                flyingAttemptSeen = true;
                flyingPreviousBossTime = 0f;
                flyingWasEliminated = false;
            }
            bool eliminated = stageManager.IsPlayerEliminated(player);
            if (eliminated && !flyingWasEliminated)
            {
                deaths++;
                RecordIncident("elimination", "Flying boss eliminated the owned player.", false);
            }
            flyingWasEliminated = eliminated;
            var ids = WeatherRead<string[]>(flyingStage, "roomPlayerIds");
            int room = System.Array.IndexOf(ids, stageManager.GetOnlinePlayerId(player));
            var pads = WeatherRead<StageFlyingPlayerPad[]>(flyingStage, "pads");
            if (room < 0 || room >= pads.Length || pads[room] == null) return;
            Vector2 position = pads[room].Position;
            Vector2 boss = flyingStage.CurrentBossPosition;
            int hp = WeatherRead<int>(flyingStage, "health");
            if (eliminated)
            {
                lastAction = $"flying boss HP={hp}, own player eliminated";
                return;
            }
            if (Time.unscaledTime >= flyingNextPlan)
            {
                float now = Time.unscaledTime;
                flyingNextPlan = now + 0.1f;
                if (flyingPreviousBossTime > 0f)
                    flyingBossVelocity = Vector2.ClampMagnitude((boss - flyingPreviousBoss) / Mathf.Max(0.01f, now - flyingPreviousBossTime), 50f);
                flyingPreviousBoss = boss;
                flyingPreviousBossTime = now;
                Vector2 nominal = new Vector2(Mathf.Clamp(boss.x, -8f, 8f) + (room - 1.5f) * 4.3f,
                    Mathf.Clamp(boss.y - (room % 2 == 0 ? 4.5f : 9f), -5.2f, 4.2f));
                nominal += new Vector2(Mathf.Sin(Time.time * 0.65f + room) * 2f, Mathf.Cos(Time.time * 0.8f + room) * 1.2f);
                var missiles = flyingStage.GetComponentsInChildren<StageFlyingHomingHazard>();
                flyingMaximumHoming = Mathf.Max(flyingMaximumHoming, missiles.Length);
                var friendlyShots = flyingStage.GetComponentsInChildren<StageFlyingBossShot>();
                var bombs = flyingStage.GetComponentsInChildren<StageFlyingPlayerBomb>();
                var items = flyingStage.GetComponentsInChildren<StageFlyingPowerItem>();
                var warnings = new List<SpriteRenderer>();
                foreach (var renderer in flyingStage.GetComponentsInChildren<SpriteRenderer>())
                    if (renderer.transform.parent != null && renderer.transform.parent.name == "Boss Attack Warning"
                        && renderer.sprite != null && renderer.transform.localScale.y < 5f) warnings.Add(renderer);
                float best = float.PositiveInfinity;
                for (int direction = -1; direction < 16; direction++)
                {
                    Vector2 move = direction < 0 ? Vector2.zero : new Vector2(Mathf.Cos(direction * Mathf.PI / 8f), Mathf.Sin(direction * Mathf.PI / 8f));
                    Vector2 candidate = position + move * 2.1f;
                    float cost = Vector2.Distance(candidate, nominal) * 0.3f;
                    if (Mathf.Abs(candidate.x) > 15.1f || candidate.y < -6.9f || candidate.y > 5.9f) cost += 1000f;
                    float bossDistance = FlyingSegmentDistance(candidate, boss, boss + flyingBossVelocity * 0.3f);
                    if (bossDistance < 6.5f) cost += (6.5f - bossDistance) * 70f;
                    foreach (var missile in missiles)
                    {
                        if (missile.TargetRoom != room) continue;
                        Vector2 velocity = WeatherRead<Vector2>(missile, "velocity");
                        float d = FlyingSegmentDistance(candidate, missile.transform.position, (Vector2)missile.transform.position + velocity * 0.35f);
                        if (d < 5f) cost += (5f - d) * 100f;
                    }
                    foreach (var shot in friendlyShots)
                    {
                        if (WeatherRead<int>(shot, "ownerRoom") == room) continue;
                        Vector2 velocity = WeatherRead<Vector2>(shot, "velocity");
                        float d = float.PositiveInfinity;
                        for (int sample = 1; sample <= 7; sample++)
                        {
                            float t = sample * 0.1f;
                            d = Mathf.Min(d, Vector2.Distance(position + move * (7f * t), (Vector2)shot.transform.position + velocity * t));
                        }
                        if (d < 2.2f) cost += (2.2f - d) * 300f;
                    }
                    foreach (var fallingBomb in bombs)
                    {
                        if (WeatherRead<int>(fallingBomb, "ownerRoom") == room) continue;
                        float t = WeatherRead<float>(fallingBomb, "explodeAt") - Time.time;
                        if (t < 0f || t > 0.8f) continue;
                        Vector2 velocity = WeatherRead<Vector2>(fallingBomb, "velocity");
                        Vector2 explosion = (Vector2)fallingBomb.transform.position + velocity * t + Vector2.down * (2.25f * t * t);
                        float d = Vector2.Distance(position + move * (7f * t) + Vector2.up * 0.72f, explosion);
                        if (d < 3.5f) cost += (3.5f - d) * 250f;
                    }
                    foreach (var item in items)
                    {
                        var itemType = WeatherRead<StageFlyingPlatformBossController.PowerItemType>(item, "type");
                        if (itemType == StageFlyingPlatformBossController.PowerItemType.SelfDestruct && hp > 50
                            || itemType == StageFlyingPlatformBossController.PowerItemType.BombRain)
                        {
                            float d = Vector2.Distance(candidate, item.transform.position);
                            if (d < 3f) cost += (3f - d) * 100f;
                        }
                        else if (Vector2.Distance(position, item.transform.position) < 8f)
                            cost += Vector2.Distance(candidate, (Vector2)item.transform.position + Vector2.down * 1.5f) * 0.7f;
                    }
                    foreach (var warning in warnings)
                    {
                        Vector2 local = warning.transform.parent.InverseTransformPoint(candidate);
                        Vector2 size = Vector2.Scale(warning.sprite.bounds.size, warning.transform.localScale);
                        if (Mathf.Abs(local.x) < size.x * 0.5f + 1f && Mathf.Abs(local.y) < size.y * 0.5f + 1.5f)
                            cost += 600f + (size.y * 0.5f + 1.5f - Mathf.Abs(local.y)) * 100f;
                    }
                    for (int i = 0; i < pads.Length; i++)
                        if (i != room && pads[i] != null && Vector2.Distance(candidate, pads[i].Position) < 1.8f) cost += 20f;
                    if (cost < best) { best = cost; flyingMovement = move; }
                }
                if (missiles.Length > 0 || warnings.Count > 0) flyingAvoided++;
            }
            Vector2 targetVelocity = Vector2.ClampMagnitude(flyingBossVelocity, 18f);
            Vector2 relative = boss - position;
            float a = targetVelocity.sqrMagnitude - 169f;
            float b = 2f * Vector2.Dot(relative, targetVelocity);
            float discriminant = b * b - 4f * a * relative.sqrMagnitude;
            float flightTime = relative.magnitude / 13f;
            if (discriminant >= 0f && Mathf.Abs(a) > 0.01f)
            {
                float t1 = (-b - Mathf.Sqrt(discriminant)) / (2f * a);
                float t2 = (-b + Mathf.Sqrt(discriminant)) / (2f * a);
                if (t1 > 0f) flightTime = t1;
                if (t2 > 0f) flightTime = t1 > 0f ? Mathf.Min(t1, t2) : t2;
            }
            Vector2 intercept = boss + targetVelocity * Mathf.Clamp(flightTime, 0f, 3f);
            intercept.x = Mathf.Clamp(intercept.x, -21f, 21f);
            intercept.y = Mathf.Clamp(intercept.y, -10.5f, 11f);
            Vector2 aim = (intercept - position).normalized;
            bool safe = true;
            for (int i = 0; i < pads.Length; i++)
            {
                if (i == room || pads[i] == null || string.IsNullOrEmpty(ids[i])) continue;
                var friend = stageManager.GetOnlinePlayerController(ids[i]);
                if (friend == null || stageManager.IsPlayerEliminated(friend)) continue;
                Vector2 hitPosition = flyingStage.GetRoomHitPosition(i);
                Vector2 relativeFriend = hitPosition - position;
                float alongRay = Vector2.Dot(relativeFriend, aim);
                float acrossRay = Mathf.Abs(relativeFriend.x * aim.y - relativeFriend.y * aim.x);
                // Account for both the entire missile lifetime and teammates
                // moving across the firing line before the missile arrives.
                if (alongRay > 0f && alongRay < 60f && acrossRay < 3.5f + alongRay * 0.3f) safe = false;
            }
            bool fire = safe && flyingBossVelocity.magnitude < 9f && Time.unscaledTime >= flyingNextShot;
            if (fire) { flyingNextShot = Time.unscaledTime + 0.34f; flyingFired++; }
            bool bomb = boss.y < position.y - 0.5f && Mathf.Abs(boss.x - position.x) < 2f && Time.unscaledTime >= flyingNextBomb;
            for (int i = 0; i < pads.Length; i++)
                if (i != room && pads[i] != null && Vector2.Distance(position, pads[i].Position) < 8f) bomb = false;
            if (bomb) { flyingNextBomb = Time.unscaledTime + 1f; flyingBombs++; }
#if NICO_DRAW_AI_TEST
            flyingStage.SetScriptedFlightInput(player, flyingMovement, aim, fire, bomb);
#endif
            routeCheckpoint = "15-1-dodge-and-shoot";
            lastAction = $"boss HP={hp}/{WeatherRead<int>(flyingStage, "maximumHealth")} shots={flyingFired} bombs={flyingBombs} dodgeChecks={flyingAvoided}";
            if (slot == 0 && hp < 200 && !flyingCaptured)
            {
                flyingCaptured = true;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(reportDirectory, "flying-boss-battle.png"));
            }
        }

        private static float FlyingSegmentDistance(Vector2 point, Vector2 from, Vector2 to)
        {
            Vector2 span = to - from;
            float t = Mathf.Clamp01(Vector2.Dot(point - from, span) / Mathf.Max(0.0001f, span.sqrMagnitude));
            return Vector2.Distance(point, from + span * t);
        }

        private void CheckFlyingBossClear()
        {
            AddSmokeCheck(flyingStage != null && WeatherRead<int>(flyingStage, "health") == 0, "host-confirmed boss HP zero", "boss defeat did not synchronize");
            AddSmokeCheck(flyingFired > 0, "used normal missile firing input", "never fired a missile");
            AddSmokeCheck(flyingAvoided > 0, "observed and avoided attack telegraphs", "attack avoidance was not exercised");
            AddSmokeCheck(flyingMaximumHoming <= 1, "at most one homing missile active", "multiple homing missiles were active");
            AddSmokeCheck(CountObservedPlayers() == 4, "all four boss participants observed", "missing boss participant");
            AddSmokeCheck(exceptions == 0 && suspiciousPhysicsEvents == 0, "no exceptions or abnormal physics", "invalid flying boss runtime state");
        }
    }
}

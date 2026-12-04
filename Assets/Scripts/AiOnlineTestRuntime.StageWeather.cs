using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private bool weatherDrawingSubmitted;
        private bool weatherDrawingFinished;
        private float weatherDrawingDeadline;
        private float weatherConfirmAt;
        private float weatherNextSense;
        private float weatherNextAttack;
        private float weatherTargetX;
        private int weatherAttacks;
        private int weatherDodges;
        private bool weatherSawBlizzard;
        private bool weatherSawEnemies;
        private bool weatherCaptured;
        private int weatherReadyRoomId;
        private int WeatherRole => requestedRouteStage != "14-3" ? slot : slot == 0 ? 3 : slot == 1 ? 0 : slot == 3 ? 1 : 2;
        private StageIcicleSeesawSurvivalController weatherSeesaw;
        private readonly List<float> weatherDangerX = new();
        private static readonly BindingFlags WeatherFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static T WeatherRead<T>(object instance, string name) => (T)instance.GetType().GetField(name, WeatherFields).GetValue(instance);

        private DrawManager.DrawingState CreateWeatherDrawing()
        {
            var drawing = CreateWeatherRoleDrawing();
            if (requestedRouteStage != "14-2") return drawing;
            float ink = 0f;
            foreach (var points in drawing.Points[drawing.Species].Values)
                for (int i = 1; i < points.Count; i++)
                    if (!float.IsNaN(points[i - 1].x) && !float.IsNaN(points[i].x)) ink += Vector2.Distance(points[i - 1], points[i]) / 5f;
            var bodyPart = drawing.Species == DrawManager.Species.Slime ? DrawManager.BodyPart.SlimeBody : DrawManager.BodyPart.Torso;
            var fill = drawing.Points[drawing.Species][bodyPart];
            fill.Add(new Vector2(float.NaN, float.NaN));
            fill.Add(Vector2.zero);
            for (int i = 0; ink < 480f && i < 300; i++)
            {
                Vector2 point = new(i % 2 == 0 ? -6f : 6f, 0f);
                ink += Vector2.Distance(fill[fill.Count - 1], point) / 5f;
                fill.Add(point);
            }
            return drawing;
        }

        private DrawManager.DrawingState CreateWeatherRoleDrawing()
        {
            int role = WeatherRole;
            if (role == 0)
            {
                var human = CreateStageOneTwoDrawing(false, tiny: true, strong: requestedRouteStage == "14-3");
                foreach (var part in new[] { DrawManager.BodyPart.LeftLeg, DrawManager.BodyPart.RightLeg })
                {
                    var points = human.Points[DrawManager.Species.Human][part];
                    Vector2 start = points[0];
                    for (int i = 0; i < 18; i++) points.Add(start + new Vector2(i % 2 == 0 ? -10f : 10f, -35f));
                }
                return human;
            }
            if (role == 1) return CreateCompactCatPreset(0.45f, fastBackLegs: true, longScratch: true);
            if (role == 2)
            {
                var slime = CreateCrateSlimeDrawing();
                var points = slime.Points[DrawManager.Species.Slime][DrawManager.BodyPart.SlimeBody];
                for (int i = 0; i < 26; i++) points.Add(new Vector2(i % 2 == 0 ? -12f : 12f, -8f));
                return slime;
            }
            if (requestedRouteStage == "14-3" || requestedRouteStage == "14-2") return CreateLaserTurtleDrawing(false);
            var drawing = drawManager.CreateState();
            drawing.Species = DrawManager.Species.Bird;
            drawing.Part = DrawManager.BodyPart.Torso;
            foreach (var part in drawing.Points[drawing.Species])
            {
                if (part.Value.Count == 0) continue;
                Vector2 start = part.Value[0];
                for (int i = 1; i < part.Value.Count; i++)
                    if (!float.IsNaN(part.Value[i].x)) part.Value[i] = start + (part.Value[i] - start) * 0.35f;
            }
            return drawing;
        }

        private bool TryPrepareWeatherDrawing()
        {
            if (!stageManager.IsChallengeReadyRoomActive) return false;
            var room = FindFirstObjectByType<StageChallengeReadyRoomController>();
            if (room != null && weatherReadyRoomId != room.GetInstanceID())
            {
                if (weatherReadyRoomId != 0) retries++;
                weatherReadyRoomId = room.GetInstanceID();
                weatherDrawingFinished = false;
                weatherDrawingSubmitted = false;
                HoldRegressionReadyRoomAutoReady = true;
            }
            player.SetScriptedInput(0f, false);
            routeCheckpoint = stageManager.CurrentStageId + "-prepare-four-unique-roles";
            lastAction = $"ready room submitted={weatherDrawingSubmitted} confirmed={weatherDrawingFinished} role={WeatherRole}";
            if (weatherDrawingFinished) { HoldRegressionReadyRoomAutoReady = false; return true; }
            if (weatherDrawingSubmitted)
            {
                if (!stageManager.IsDrawingMode)
                {
                    weatherDrawingFinished = true;
                    stageManager.CancelOutgoingSpeciesSwapRequest();
                    HoldRegressionReadyRoomAutoReady = false;
                }
                else if (Time.unscaledTime > weatherDrawingDeadline)
                {
                    var label = typeof(DrawManager).GetField("messageText", WeatherFields)?.GetValue(drawManager) as UnityEngine.UI.Text;
                    Debug.Log($"[PICO WEATHER DRAW REJECT] slot={slot} message={label?.text}");
                    AddSmokeCheck(false, string.Empty, "weather drawing was rejected: " + label?.text);
                    stageManager.CancelDrawingMode();
                    HoldRegressionReadyRoomAutoReady = false;
                }
                else if (drawManager.IsActive && drawManager.CanConfirmCurrentSpecies() && Time.unscaledTime >= weatherConfirmAt)
                {
                    drawManager.ConfirmDrawing();
                    weatherConfirmAt = Time.unscaledTime + 0.5f;
                }
                return true;
            }
            // The default slot-two bird must move to Slime before slot three
            // takes Bird, preserving the normal unique-species rule.
            if (!stageManager.CanEnterDrawingMode()) return true;
            stageManager.EnterDrawingMode();
            if (!stageManager.IsDrawingMode) return true;
            stageManager.CancelOutgoingSpeciesSwapRequest();
            drawManager.ResetAllToDefault();
            drawManager.LoadState(CreateWeatherDrawing(), false);
            drawManager.ConfirmDrawing();
            weatherDrawingSubmitted = true;
            weatherDrawingDeadline = Time.unscaledTime + 8f;
            weatherConfirmAt = Time.unscaledTime + 0.5f;
            return true;
        }

        private void DriveSeesawWeather()
        {
            if (weatherSeesaw == null) weatherSeesaw = FindFirstObjectByType<StageIcicleSeesawSurvivalController>();
            if (weatherSeesaw == null) return;
            routeCheckpoint = "14-2-balance-and-avoid-icicles";
            float elapsed = WeatherRead<float>(weatherSeesaw, "elapsedSeconds");
            float angle = WeatherRead<float>(weatherSeesaw, "currentAngle");
            weatherSawBlizzard |= WeatherRead<object>(weatherSeesaw, "blizzardPhase").ToString() == "Active";
            if (!player.ControlsEnabled || stageManager.IsPlayerEliminated(player)) return;
            if (Time.unscaledTime >= weatherNextSense)
            {
                weatherNextSense = Time.unscaledTime + 0.10f;
                weatherDangerX.Clear();
                foreach (var line in weatherSeesaw.GetComponentsInChildren<LineRenderer>())
                    if (line.name == "14-1 Icicle Warning") weatherDangerX.Add(line.GetPosition(0).x);
                foreach (var icicle in weatherSeesaw.GetComponentsInChildren<Stage14IcicleProjectile>())
                    if (icicle.transform.position.y > body.position.y - 1f) weatherDangerX.Add(icicle.transform.position.x);
                float weight = Mathf.Clamp(0.55f + player.GetComponent<PlayerAbilityController>().CurrentProfile.TotalInk / 170f, 0.55f, 3.5f);
                float nominal = slot == 0 ? -8f : slot == 1 ? -3f : slot == 2 ? 3f : 8f;
                float torque = 0f;
                for (int i = 0; i < 4; i++)
                {
                    PlayerController2D friend = GetPlayerForSlot(i);
                    if (friend == null || stageManager.IsPlayerEliminated(friend)) continue;
                    float mass = Mathf.Clamp(0.55f + friend.GetComponent<PlayerAbilityController>().CurrentProfile.TotalInk / 170f, 0.55f, 3.5f);
                    torque += friend.transform.position.x * mass;
                }
                float center = Mathf.Clamp(nominal - torque * 0.12f + angle * 0.025f, -8f, 8f);
                float best = float.PositiveInfinity;
                for (int step = -12; step <= 12; step++)
                {
                    float candidate = Mathf.Clamp(center + step * 0.25f, -10f, 10f);
                    float cost = Mathf.Abs(candidate - center) * 0.6f + Mathf.Abs(candidate - body.position.x) * 0.8f;
                    foreach (float danger in weatherDangerX)
                        if (Mathf.Abs(candidate - danger) < 1.55f) cost += 100f;
                    for (int i = 0; i < 4; i++)
                    {
                        var friend = GetPlayerForSlot(i);
                        if (i != slot && friend != null && Mathf.Abs(candidate - friend.transform.position.x) < 0.8f) cost += 4f;
                    }
                    if (cost < best) { best = cost; weatherTargetX = candidate; }
                }
                if (Mathf.Abs(weatherTargetX - center) > 0.75f && weatherDangerX.Count > 0) weatherDodges++;
                if (slot == 0 && elapsed > 35f && !weatherCaptured)
                {
                    weatherCaptured = true;
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(reportDirectory, "seesaw-survival.png"));
                }
            }
            MoveLaserPlayerTo(weatherTargetX, false);
            AttackWeatherEnemy();
            lastAction = $"seesaw elapsed={elapsed:F1} angle={angle:F1} x={weatherTargetX:F1} dodges={weatherDodges} attacks={weatherAttacks}";
        }

        private void AttackWeatherEnemy()
        {
            if (Time.unscaledTime < weatherNextAttack) return;
            weatherNextAttack = Time.unscaledTime + 0.25f;
            StageEnemyCharacter closest = null;
            float distance = float.PositiveInfinity;
            foreach (var enemy in FindObjectsByType<StageEnemyCharacter>(FindObjectsSortMode.None))
            {
                if (enemy.IsDefeated) continue;
                weatherSawEnemies = true;
                float d = Vector2.Distance(body.position, enemy.transform.position);
                if (d < distance) { distance = d; closest = enemy; }
            }
            if (closest == null) return;
            Vector2 delta = (Vector2)closest.transform.position - body.position;
            if (WeatherRole == 1 && distance < 4f)
            {
                if (carry.PressCatScratchForScript()) weatherAttacks++;
            }
            else if (WeatherRole == 2 && distance < 4f)
            {
                if (TryFindSafeSlimeSpike(out Vector2 safeAim))
                {
                    carry.ApplyActionForScript(false, true, safeAim, true);
                    weatherAttacks++;
                }
            }
        }

        private void CheckSeesawWeatherClear()
        {
            var species = new HashSet<DrawManager.Species>();
            int survivors = 0;
            for (int i = 0; i < 4; i++)
            {
                var friend = GetPlayerForSlot(i);
                if (friend != null && !stageManager.IsPlayerEliminated(friend)) survivors++;
                if (friend != null) species.Add(friend.CurrentSpecies);
            }
            AddSmokeCheck(species.Count == 4, "four unique species", "duplicate or missing species");
            AddSmokeCheck(survivors > 0, $"survival clear with {survivors}/4 survivors", "all players were eliminated");
            AddSmokeCheck(weatherDrawingFinished, "confirmed weather-role drawing", "weather role was not confirmed");
            AddSmokeCheck(weatherSawBlizzard, "observed synchronized blizzard", "blizzard was never observed");
            AddSmokeCheck(WeatherRead<int>(weatherSeesaw, slot == 0 ? "stateSequence" : "lastStateSequence") > 3,
                "received seesaw phase and angle synchronization", "seesaw state snapshots missing");
            AddSmokeCheck(exceptions == 0 && suspiciousPhysicsEvents == 0, "no exceptions or abnormal physics", "invalid runtime state");
            Debug.Log($"[PICO SEESAW CLEAR] slot={slot} survivors={survivors} enemySeen={weatherSawEnemies} attacks={weatherAttacks} dodges={weatherDodges}");
        }

        private StageUmbrellaRainController weatherUmbrella;
        private float umbrellaNextJump;
        private float umbrellaJumpHeldUntil;
        private float umbrellaJumpDirection;
        private bool umbrellaCarriedTurtle;
        private bool umbrellaSawStop;
        private bool umbrellaSawBackstep;
        private float umbrellaMaximumX = -34f;
        private float umbrellaNextContext;

        private void DriveUmbrellaWeather()
        {
            if (weatherUmbrella == null) weatherUmbrella = FindFirstObjectByType<StageUmbrellaRainController>();
            if (weatherUmbrella == null) return;
            if (Time.unscaledTime > umbrellaNextContext)
            {
                umbrellaNextContext = Time.unscaledTime + 3f;
                Debug.Log($"[PICO UMBRELLA CONTEXT] slot={slot} ready={stageManager.IsChallengeReadyRoomActive} drawing={stageManager.IsDrawingMode} position={body.position} prepared={weatherDrawingFinished}");
            }
            float umbrellaX = WeatherRead<float>(weatherUmbrella, "friendX");
            string motion = WeatherRead<object>(weatherUmbrella, "motion").ToString();
            umbrellaSawStop |= motion == "Stop";
            umbrellaSawBackstep |= motion == "Backstep";
            umbrellaMaximumX = Mathf.Max(umbrellaMaximumX, umbrellaX);
            var human = GetPlayerForSlot(1);
            var turtle = GetPlayerForSlot(0);
            var humanCarry = human != null ? human.GetComponent<PlayerCarryController>() : null;
            int role = WeatherRole;
            bool transported = role == 0 ? turtle != null && carry.IsHoldingTarget(turtle.transform)
                : role == 3 ? carry.IsCarriedForWeaponRecoil()
                : humanCarry != null && turtle != null && humanCarry.IsHoldingTarget(turtle.transform);
            umbrellaCarriedTurtle |= transported;
            lastAction = $"umbrella={umbrellaX:F1} motion={motion} role={role} carrying={transported} controls={player.ControlsEnabled}";
            if (stageManager.IsPlayerEliminated(player)) return;
            routeCheckpoint = "14-3-follow-umbrella-and-carry-turtle";
            if (role == 3 && transported)
            {
                player.SetScriptedInput(0f, false);
                lastAction = $"carried under umbrella={umbrellaX:F1}";
                return;
            }
            if (!player.ControlsEnabled) return;
            float target = umbrellaX + (role == 1 ? 3.4f : role == 2 ? 0.9f : -1.6f);
            if (umbrellaX >= 79.9f) target = 82f;
            if (role == 0 && turtle != null && !transported && body.position.x < 77f && !stageManager.IsPlayerEliminated(turtle))
            {
                // Late ready-room snapshots can still show the teammate in its
                // booth. Stay under the shelter until its stage pose arrives.
                if (Mathf.Abs(turtle.transform.position.x - umbrellaX) < 6.5f)
                    target = turtle.transform.position.x - 0.45f;
                if (turtle.gameObject.activeInHierarchy && Vector2.Distance(body.position, turtle.transform.position) < 2.5f)
                {
                    carry.TryPickupForScript(turtle.transform);
                    umbrellaCarriedTurtle |= carry.IsHoldingTarget(turtle.transform);
                }
            }
            if (role == 3 && human != null && body.position.x < 77f && Mathf.Abs(human.transform.position.x - umbrellaX) < 6.5f)
                target = human.transform.position.x + 0.5f;
            if (role == 0 && transported && body.position.x > 78f)
            {
                carry.ReleaseIfHolding(turtle.transform);
                target = 82f;
            }
            float dx = target - body.position.x;
            float horizontal = Mathf.Abs(dx) < 0.15f ? 0f : Mathf.Clamp(dx * 1.7f - body.linearVelocity.x * 0.10f, -1f, 1f);
            bool jump = false;
            if (role != 3 && player.IsGrounded && Time.unscaledTime >= umbrellaNextJump && Mathf.Abs(dx) > 0.25f)
            {
                float direction = Mathf.Sign(dx);
                Bounds ownBounds = new Bounds(body.position, Vector3.zero);
                bool hasBounds = false;
                foreach (Collider2D collider in player.GetComponentsInChildren<Collider2D>())
                {
                    if (!collider.enabled || collider.isTrigger || collider.GetComponentInParent<PlayerController2D>() != player) continue;
                    if (!hasBounds) { ownBounds = collider.bounds; hasBounds = true; }
                    else ownBounds.Encapsulate(collider.bounds);
                }
                Vector2 probe = new Vector2(body.position.x + direction * (ownBounds.extents.x + 1f), ownBounds.min.y + 0.5f);
                bool gap = !Physics2D.Raycast(probe, Vector2.down, 2.4f, 1 << 6);
                bool wall = false;
                foreach (var hit in Physics2D.RaycastAll(new Vector2(body.position.x, ownBounds.min.y + 0.16f),
                    Vector2.right * direction, ownBounds.extents.x + 1.15f))
                    if (hit.collider != null && !hit.collider.isTrigger && !hit.transform.IsChildOf(player.transform)
                        && (role != 0 || turtle == null || !hit.transform.IsChildOf(turtle.transform))) wall = true;
                if (gap || wall || Mathf.Abs(dx) > 1.2f && Mathf.Abs(body.linearVelocity.x) < 0.4f)
                {
                    jump = true;
                    umbrellaJumpDirection = direction;
                    umbrellaNextJump = Time.unscaledTime + 0.45f;
                    umbrellaJumpHeldUntil = Time.unscaledTime + 0.20f;
                }
            }
            if (Time.unscaledTime < umbrellaJumpHeldUntil) horizontal = umbrellaJumpDirection;
            if (umbrellaX < 79f && body.position.x > umbrellaX + 6.3f) horizontal = -0.6f;
            if (umbrellaX < 79f && body.position.x < umbrellaX - 6.3f) horizontal = 1f;
            player.SetScriptedInput(horizontal, jump, Time.unscaledTime < umbrellaJumpHeldUntil);
            if (role == 1 && Time.unscaledTime >= weatherNextAttack)
            {
                weatherNextAttack = Time.unscaledTime + 0.4f;
                if (carry.PressCatScratchForScript()) weatherAttacks++;
            }
            if (role == 2 && Time.unscaledTime >= weatherNextAttack && TryFindSafeSlimeSpike(out Vector2 aim)
                && Mathf.Abs(aim.x) < 0.4f)
            {
                carry.ApplyActionForScript(false, true, aim, true);
                weatherAttacks++;
                weatherNextAttack = Time.unscaledTime + 0.5f;
            }
            if (slot == 0 && umbrellaX > 30f && !weatherCaptured)
            {
                weatherCaptured = true;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(reportDirectory, "umbrella-cooperation.png"));
            }
            lastAction = $"umbrella={umbrellaX:F1} motion={motion} target={target:F1} carrying={transported} attacks={weatherAttacks}";
        }

        private void CheckUmbrellaWeatherClear()
        {
            var species = new HashSet<DrawManager.Species>();
            int survivors = 0;
            for (int i = 0; i < 4; i++)
            {
                var friend = GetPlayerForSlot(i);
                if (friend != null) species.Add(friend.CurrentSpecies);
                if (friend != null && !stageManager.IsPlayerEliminated(friend)) survivors++;
            }
            AddSmokeCheck(species.Count == 4, "four unique umbrella roles", "duplicate umbrella roles");
            AddSmokeCheck(survivors == 4, "all four reached the goal alive", $"only {survivors}/4 survived the rain course");
            if (WeatherRole == 0 || WeatherRole == 3)
                AddSmokeCheck(umbrellaCarriedTurtle, "human carried turtle", "turtle transport was not observed");
            AddSmokeCheck(umbrellaMaximumX > 74f, "followed umbrella through the full route", "umbrella route was skipped");
            AddSmokeCheck(umbrellaSawStop || umbrellaSawBackstep, "reacted to umbrella pace changes", "umbrella tricks were not observed");
            AddSmokeCheck(exceptions == 0 && suspiciousPhysicsEvents == 0, "no exceptions or abnormal physics", "invalid umbrella runtime state");
        }
    }
}

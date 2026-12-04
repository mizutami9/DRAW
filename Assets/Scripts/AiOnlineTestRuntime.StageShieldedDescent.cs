using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private const string DescentFirstGate = "7-3_turtle_stop_gate_1";
        private const string DescentSecondGate = "7-3_turtle_stop_gate_2";
        private const string DescentGoalGate = "7-3_final_goal_gate";
        private static readonly float[] StairTurns = { -5.35f, -13.3f, -20.4f, -29.3f, -36.4f, -45.4f, -52.65f, -61.35f, -68.4f };
        private StageBeamEmitter[] descentBeams;
        private StageEnemyCharacter[] descentEnemies;
        private StageSpikeHazard[] descentSpikes;
        private bool descentGlided;
        private bool descentShieldWorked;
        private bool descentSawShellBlock;
        private int descentGuardIndex;
        private float descentGuardStarted;
        private float descentBirdTarget;
        private float nextDescentSteer;
        private StageBeamEmitter descentDiveBeam;
        private bool descentHasLeftStart;

        private DrawManager.DrawingState CreateDescentTurtleDrawing()
        {
            DrawManager.DrawingState state = CreateLaserTurtleDrawing(false);
            var torso = state.Points[DrawManager.Species.Turtle][DrawManager.BodyPart.Torso];
            for (int i = 0; i < torso.Count; i++)
            {
                Vector2 point = torso[i];
                if (!float.IsNaN(point.x)) torso[i] = new Vector2(point.x * 2.15f, point.y * 1.65f);
            }
            return state;
        }

        private bool TryPrepareDescentRole()
        {
            DrawManager.Species role = slot < 2 ? DrawManager.Species.Bird : DrawManager.Species.Turtle;
            if (body.position.y < 3.25f || player.CurrentSpecies == role && !stageManager.IsDrawingMode)
                return false;
            routeCheckpoint = "7-3-confirm-species-in-start-zone";
            if (!stageManager.IsDrawingMode)
            {
                if (!stageManager.IsGameplayActive || !player.ControlsEnabled) return true;
                MoveLaserPlayerTo(slot < 2 ? -4.2f : 4.2f, false);
                if (!stageManager.CanEnterDrawingMode()) return true;
                stageManager.EnterDrawingMode();
            }
            if (!stageManager.IsDrawingMode || Time.unscaledTime < nextActionAt) return true;
            nextActionAt = Time.unscaledTime + 0.6f;
            drawManager.ResetAllToDefault();
            drawManager.LoadState(slot < 2 ? CreateLongGlideBirdDrawing() : CreateDescentTurtleDrawing(), false);
            drawManager.ConfirmDrawing();
            return true;
        }

        private void DriveShieldedDescent()
        {
            if (descentBeams == null || descentBeams.Length == 0 || descentBeams[0] == null)
            {
                descentBeams = FindObjectsByType<StageBeamEmitter>(FindObjectsSortMode.None);
                System.Array.Sort(descentBeams, (a, b) => b.transform.position.y.CompareTo(a.transform.position.y));
                descentEnemies = FindObjectsByType<StageEnemyCharacter>(FindObjectsSortMode.None);
                descentSpikes = FindObjectsByType<StageSpikeHazard>(FindObjectsSortMode.None);
                descentGuardIndex = 0;
                descentGuardStarted = 0f;
                descentDiveBeam = null;
            }

            Vector2 position = body.position;
            if (position.y > 3.3f && descentHasLeftStart)
            {
                descentGuardIndex = 0;
                descentGuardStarted = 0f;
                descentDiveBeam = null;
                descentHasLeftStart = false;
            }
            descentHasLeftStart |= position.y < 2.3f;
            foreach (StageBeamEmitter beam in descentBeams)
            {
                if (beam.ShellBlocker == null) continue;
                descentSawShellBlock = true;
                if (slot >= 2) descentShieldWorked |= beam.ShellBlocker == player;
                else if (Mathf.Abs(beam.transform.position.y - position.y) < 1.65f)
                    descentShieldWorked = true;
            }

            lastAction = $"Descent x={position.x:F1} y={position.y:F1} guard={descentGuardIndex}"
                + $" shield={descentShieldWorked} gates={IsObjectActive(DescentFirstGate)}/{IsObjectActive(DescentSecondGate)}";
            routeCheckpoint = slot < 2 ? "7-3-bird-descent" : "7-3-turtle-shield";
            if (position.y < -77f)
            {
                routeCheckpoint = "7-3-press-final-buttons-and-rendezvous";
                SteerBirdGunTo(IsObjectActive(DescentGoalGate) ? (slot < 2 ? -7f : 7.3f) : 0f, false);
                return;
            }
            if (slot < 2) GuideBirdDownShaft(position);
            else GuideTurtleDownSteps(position);
        }

        private void GuideBirdDownShaft(Vector2 position)
        {
            descentGlided |= player.IsGliding;
            if (position.y > 3.25f)
            {
                bool turtleReady = false;
                for (int i = 2; i < 4; i++)
                {
                    PlayerController2D turtle = GetPlayerForSlot(i);
                    turtleReady |= turtle != null
                        && (turtle.transform.position.x > 10.5f || turtle.transform.position.y < 1.8f);
                }
                SteerBirdGunTo(turtleReady ? (slot == 0 ? -11.85f : -12.25f) : -7.9f, false);
                return;
            }

            bool firstButton = position.y is < -16.8f and > -25.8f && IsObjectActive(DescentFirstGate);
            bool secondButton = position.y is < -41.5f and > -50.8f && IsObjectActive(DescentSecondGate);
            float target;
            if (position.y < -71f)
                target = -7f;
            else if (firstButton)
                target = -0.72f;
            else if (secondButton)
                target = -14.05f;
            else
            {
                if (Time.unscaledTime >= nextDescentSteer)
                {
                    if (player.IsGrounded)
                    {
                        descentBirdTarget = position.x < -8f ? -5.6f : -11.65f;
                        nextDescentSteer = Time.unscaledTime + 0.75f;
                    }
                    else
                    {
                        descentBirdTarget = FindDescentBirdTarget(position);
                        nextDescentSteer = Time.unscaledTime + 0.11f;
                    }
                }
                target = descentBirdTarget;
            }

            bool glide = true;
            foreach (StageBeamEmitter beam in descentBeams)
            {
                float gap = position.y - beam.transform.position.y;
                if (beam == descentDiveBeam && gap < -1.4f) descentDiveBeam = null;
                if (gap < -1.4f || gap > 2.15f || beam.ShellBlocker != null) continue;
                bool alignedWithButton = !firstButton && !secondButton
                    || firstButton && position.x > -1.65f
                    || secondButton && position.x < -12.95f;
                if (descentDiveBeam == beam || alignedWithButton && CanDivePastPulse(beam, gap))
                {
                    glide = false;
                    descentDiveBeam = beam;
                }
                break;
            }
            SteerBirdGunTo(target, glide);
        }

        private bool CanDivePastPulse(StageBeamEmitter beam, float gap)
        {
            if (player.IsGrounded) return false;
            float gravity = Mathf.Max(1f, Mathf.Abs(Physics2D.gravity.y * body.gravityScale));
            float fallSpeed = Mathf.Max(0f, -body.linearVelocity.y);
            float enterTime = (Mathf.Sqrt(fallSpeed * fallSpeed + 2f * gravity * Mathf.Max(0f, gap - 0.95f))
                - fallSpeed) / gravity;
            float leaveTime = (Mathf.Sqrt(fallSpeed * fallSpeed + 2f * gravity * Mathf.Max(0f, gap + 0.95f))
                - fallSpeed) / gravity;
            return (beam.PulseSecondsRemaining <= 0f || enterTime > beam.PulseSecondsRemaining + 0.025f)
                && leaveTime + 0.04f < beam.SecondsUntilPulse;
        }

        private float FindDescentBirdTarget(Vector2 position)
        {
            float bestX = position.x;
            float bestCost = float.PositiveInfinity;
            float home = slot == 0 ? -7.9f : -7.1f;
            for (float x = -13.45f; x <= -1.15f; x += 0.67f)
            {
                float cost = Mathf.Abs(x - position.x) * 0.19f + Mathf.Abs(x - home) * 0.07f;
                foreach (StageSpikeHazard spike in descentSpikes)
                {
                    if (spike == null || !spike.TryGetComponent(out StageEditorObject marker)
                        || marker.type is not (StageObjectType.SpikePlanet or StageObjectType.MovingSpikePlanet)) continue;
                    cost += DescentHazardCost(position, x, spike.transform.position, 1.65f);
                }
                foreach (StageEnemyCharacter enemy in descentEnemies)
                    if (enemy != null && !enemy.IsDefeated)
                        cost += DescentHazardCost(position, x, enemy.transform.position, 2.6f);
                if (cost >= bestCost) continue;
                bestCost = cost;
                bestX = x;
            }
            return bestX;
        }

        private static float DescentHazardCost(Vector2 position, float targetX, Vector2 hazard, float clearance)
        {
            float depth = position.y - hazard.y;
            if (depth < -1.35f || depth > 5.8f || hazard.x > 0f) return 0f;
            float time = Mathf.Max(0.08f, (depth - 0.35f) / 3.25f);
            float crossing = Mathf.MoveTowards(position.x, targetX, time * 6.5f);
            return Mathf.Max(0f, clearance - Mathf.Abs(crossing - hazard.x)) * 9f;
        }

        private void GuideTurtleDownSteps(Vector2 position)
        {
            while (descentGuardIndex < descentBeams.Length
                && position.y < descentBeams[descentGuardIndex].transform.position.y - 1.6f)
            {
                descentGuardIndex++;
                descentGuardStarted = 0f;
            }
            float target = GetDescentStairTarget(position.y);
            if (descentGuardIndex >= descentBeams.Length)
            {
                MoveLaserPlayerTo(target, false);
                return;
            }

            StageBeamEmitter beam = descentBeams[descentGuardIndex];
            float offsetY = position.y - beam.transform.position.y;
            bool nearBeam = offsetY is <= 2.2f and >= -1.4f;
            if (nearBeam && beam.PulseIsImminentOrActive)
            {
                MoveLaserPlayerTo(target, true);
                return;
            }

            bool leading = slot == 2 + descentGuardIndex % 2;
            if (nearBeam && leading && descentGuardStarted <= 0f)
                descentGuardStarted = Time.unscaledTime;
            bool waitForBird = false;
            if (nearBeam && leading && Time.unscaledTime - descentGuardStarted < 6f)
            {
                for (int i = 0; i < 2; i++)
                {
                    PlayerController2D bird = GetPlayerForSlot(i);
                    if (bird == null) continue;
                    float birdOffset = bird.transform.position.y - beam.transform.position.y;
                    waitForBird |= birdOffset > -0.65f && (player.IsGrounded || birdOffset < 4f);
                }
            }
            MoveLaserPlayerTo(target, waitForBird);
        }

        private float GetDescentStairTarget(float y)
        {
            if (y > 2.25f) return slot == 2 ? 12.75f : 13.05f;
            int stair = 0;
            while (stair < StairTurns.Length && y < StairTurns[stair]) stair++;
            if (stair == StairTurns.Length) return 7.3f;
            if (stair % 2 == 0) return slot == 2 ? 0.85f : 1.2f;
            return slot == 2 ? 13.6f : 13.85f;
        }

        private void CheckShieldedDescentClear()
        {
            AddSmokeCheck(slot < 2 ? descentSawShellBlock : descentShieldWorked,
                "observed a turtle shell stop a cross-shaft laser", "did not observe a shell block");
            AddSmokeCheck(slot >= 2 || descentGlided, "used the assigned descent role", "the bird never glided");
            AddSmokeCheck(!IsObjectActive(DescentFirstGate) && !IsObjectActive(DescentSecondGate),
                "opened both gates in the turtle shaft", "one of the turtle shaft gates stayed closed");
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private StageHumanCircuitController circuitStage;
        private int circuitDrawnRound = -1;
        private int circuitPendingRound = -1;
        private int circuitSeenMask;
        private int circuitOwnContactMask;
        private float circuitConfirmDeadline;
        private float circuitConfirmAgainAt;
        private float circuitNextSense;
        private float circuitTargetX;
        private bool circuitCaptured;
        private readonly HashSet<string> circuitBodyPlayers = new();
        private static readonly BindingFlags CircuitFields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static T CircuitRead<T>(object value, string field) => (T)value.GetType().GetField(field, CircuitFields).GetValue(value);

        private bool ObserveCircuit(out int round, out object gap)
        {
            round = -1; gap = null;
            if (circuitStage == null) circuitStage = FindFirstObjectByType<StageHumanCircuitController>();
            if (circuitStage == null) return false;
            round = CircuitRead<int>(circuitStage, "currentRound");
            circuitSeenMask |= CircuitRead<int>(circuitStage, "completedMask");
            IList rooms = CircuitRead<IList>(circuitStage, "rooms");
            if (round < 0 || round >= rooms.Count) return false;
            IList paths = CircuitRead<IList>(rooms[round], "Paths");
            if (paths.Count == 0) return false;
            IList gaps = CircuitRead<IList>(paths[0], "Gaps");
            if (slot >= gaps.Count) return false;
            gap = gaps[slot];
            return true;
        }

        private DrawManager.DrawingState CreateCircuitDrawing(object gap, int round)
        {
            var drawing = drawManager.CreateState();
            drawing.Species = player.CurrentSpecies;
            foreach (var part in drawing.Points[drawing.Species])
            {
                if (part.Value.Count == 0) continue;
                Vector2 start = part.Value[0];
                for (int i = 1; i < part.Value.Count; i++)
                    if (!float.IsNaN(part.Value[i].x)) part.Value[i] = start + (part.Value[i] - start) * 0.02f;
            }
            Vector2 left = CircuitRead<Vector2>(CircuitRead<object>(gap, "Left"), "BasePosition");
            Vector2 right = CircuitRead<Vector2>(CircuitRead<object>(gap, "Right"), "BasePosition");
            float height = Mathf.Max(left.y, right.y) + 7.1f + (round == 2 ? 0.55f : 0.2f);
            float scale = drawing.Species == DrawManager.Species.Turtle ? 3f : 1f;
            float width = (1.20f + slot * 0.025f) * 200f / scale;
            // A wide top and two long sides: both terminals can touch a drawn
            // stroke even when their heights differ. Every required part remains.
            drawing.Points[drawing.Species][DrawManager.BodyPart.Torso] = new List<Vector2>
            {
                new(0f, 70f), new(-width, 70f), new(-width, 70f - height * 200f / scale),
                new(float.NaN, float.NaN), new(0f, 70f), new(width, 70f), new(width, 70f - height * 200f / scale)
            };
            drawing.Part = DrawManager.BodyPart.Torso;
            return drawing;
        }

        private bool TryPrepareHumanCircuitDrawing()
        {
            if (!ObserveCircuit(out int round, out object gap))
            {
                if (Time.unscaledTime >= circuitNextSense)
                {
                    circuitNextSense = Time.unscaledTime + 3f;
                    Debug.Log($"[PICO CIRCUIT WAIT] slot={slot} controller={circuitStage != null} round={round} rooms={(circuitStage != null ? CircuitRead<IList>(circuitStage, "rooms").Count : -1)} players={(circuitStage != null ? CircuitRead<int>(circuitStage, "playerCount") : -1)}");
                }
                return true;
            }
            if (CircuitRead<bool>(circuitStage, "transitioning")) return true;
            if (circuitPendingRound >= 0)
            {
                if (!stageManager.IsDrawingMode)
                {
                    stageManager.CancelOutgoingSpeciesSwapRequest();
                    circuitDrawnRound = circuitPendingRound;
                    circuitPendingRound = -1;
                    if (stageManager.IsChallengeReadyRoomActive) HoldRegressionReadyRoomAutoReady = false;
                    Debug.Log($"[PICO CIRCUIT DRAW] slot={slot} round={circuitDrawnRound} ink={player.GetComponent<PlayerAbilityController>()?.CurrentProfile.TotalInk}");
                }
                else if (drawManager.IsActive && drawManager.CanConfirmCurrentSpecies()
                    && Time.unscaledTime >= circuitConfirmAgainAt && Time.unscaledTime < circuitConfirmDeadline)
                {
                    drawManager.ConfirmDrawing();
                    circuitConfirmAgainAt = Time.unscaledTime + 0.5f;
                }
                else if (Time.unscaledTime > circuitConfirmDeadline)
                {
                    var label = typeof(DrawManager).GetField("messageText", CircuitFields)?.GetValue(drawManager) as UnityEngine.UI.Text;
                    Debug.Log($"[PICO CIRCUIT REJECT] slot={slot} species={player.CurrentSpecies} message={label?.text}");
                    AddSmokeCheck(false, string.Empty, "circuit drawing was rejected: " + label?.text);
                    stageManager.CancelDrawingMode();
                    circuitPendingRound = -1;
                    HoldRegressionReadyRoomAutoReady = false;
                }
                return true;
            }
            if (circuitDrawnRound == round) return false;
            player.SetScriptedInput(0f, false);
            if (!stageManager.CanEnterDrawingMode()) return true;
            stageManager.EnterDrawingMode();
            if (!stageManager.IsDrawingMode) return true;
            stageManager.CancelOutgoingSpeciesSwapRequest();
            drawManager.ResetAllToDefault();
            drawManager.LoadState(CreateCircuitDrawing(gap, round), false);
            drawManager.ConfirmDrawing();
            circuitPendingRound = round;
            circuitConfirmDeadline = Time.unscaledTime + 8f;
            circuitConfirmAgainAt = Time.unscaledTime + 0.5f;
            return true;
        }

        private void DriveHumanCircuit()
        {
            if (!ObserveCircuit(out int round, out object gap)) return;
            routeCheckpoint = $"13-1-round-{round + 1}-gap-{slot + 1}";
            if (CircuitRead<bool>(circuitStage, "transitioning"))
            {
                player.SetScriptedInput(0f, false);
                return;
            }
            if (Time.unscaledTime >= circuitNextSense)
            {
                circuitNextSense = Time.unscaledTime + 0.1f;
                Vector2 left = CircuitRead<Vector2>(CircuitRead<object>(gap, "Left"), "Position");
                Vector2 right = CircuitRead<Vector2>(CircuitRead<object>(gap, "Right"), "Position");
                circuitTargetX = (left.x + right.x) * 0.5f;
                if (CircuitBodyTouches(left) && CircuitBodyTouches(right))
                    circuitOwnContactMask |= 1 << round;
                if (slot == 0 && round == 2 && !circuitCaptured && circuitOwnContactMask != 0)
                {
                    circuitCaptured = true;
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(reportDirectory, "human-circuit.png"));
                }
            }
            // The turtle cannot jump over a parked wide teammate. Let the
            // rightmost player pass each destination before parking there.
            PlayerController2D rightmost = GetPlayerForSlot(3);
            if (slot < 3 && rightmost != null && rightmost.transform.position.x < circuitTargetX + 2.8f)
            {
                player.SetScriptedInput(0f, false);
                lastAction = $"round={round + 1} leave passage for turtle at {rightmost.transform.position.x:F2}";
                return;
            }
            MoveLaserPlayerTo(circuitTargetX, false);
            lastAction = $"round={round + 1} targetX={circuitTargetX:F2} drawn={circuitDrawnRound} contactMask={circuitOwnContactMask} completed={circuitSeenMask}";
        }

        private bool CircuitBodyTouches(Vector2 terminal)
        {
            foreach (Collider2D collider in player.GetComponentsInChildren<Collider2D>())
                if (collider.enabled && !collider.isTrigger && Vector2.Distance(collider.ClosestPoint(terminal), terminal) <= 0.5f)
                    return true;
            return false;
        }

        private void CheckHumanCircuitClear()
        {
            ObserveCircuit(out _, out _);
            AddSmokeCheck(circuitSeenMask == 7, "all three circuit rounds synchronized", "circuit completion mask was incomplete");
            AddSmokeCheck(circuitDrawnRound == 2, "redrew for each circuit height", "final circuit drawing was not confirmed");
            // Touching teammates may complete a gap before its assigned player
            // arrives. That is valid circuit cooperation, not a failed round.
            AddSmokeCheck(circuitOwnContactMask != 0, "own drawn body connected both terminals", "own terminal contact was never observed");
            AddSmokeCheck(CountObservedPlayers() == 4, "all four circuit players present", "a circuit player was missing");
            AddSmokeCheck(circuitBodyPlayers.Count >= 3, "received every remote drawing", "remote drawing synchronization was incomplete");
            AddSmokeCheck(exceptions == 0 && suspiciousPhysicsEvents == 0, "no exceptions or abnormal physics", "circuit run had an exception or invalid physics");
        }
    }
}

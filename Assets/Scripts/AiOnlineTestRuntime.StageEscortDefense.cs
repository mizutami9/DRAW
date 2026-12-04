using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private StageEscortFriend escortFriend;
        private StageBeamEmitter[] escortBeams;
        private StageEditorObject[] escortBoxes;
        private bool escortRoleSubmitted;
        private bool escortTurtleThrown;
        private bool escortBridgeThrow;
        private bool escortShieldObserved;
        private bool escortHeldBridge;
        private bool escortSawFriendCrossBridge;
        private int escortBombThrows;
        private int escortSpikes;
        private float escortRoleRetryAt;
        private float escortFriendX = -33f;

        private DrawManager.DrawingState CreateEscortDrawing()
        {
            if (slot == 2)
            {
                DrawManager.DrawingState drawing = CreateLaserTurtleDrawing(true);
                var torso = drawing.Points[DrawManager.Species.Turtle][DrawManager.BodyPart.Torso];
                for (int i = 0; i < torso.Count; i++)
                    if (!float.IsNaN(torso[i].x)) torso[i] = new Vector2(torso[i].x * 1.8f, torso[i].y * 0.45f);
                return drawing;
            }
            if (slot == 3) return CreateCrateSlimeDrawing();
            return CreateStageOneTwoDrawing(false, strong: true);
        }

        private bool TryPrepareEscortRole()
        {
            DrawManager.Species role = slot == 2 ? DrawManager.Species.Turtle
                : slot == 3 ? DrawManager.Species.Slime : DrawManager.Species.Human;
            bool valid = player.CurrentSpecies == role && (slot >= 2 || HasStrongThrowProfile());
            if (valid && !stageManager.IsDrawingMode) return false;
            if (body.position.x > -25f || escortRoleSubmitted && Time.unscaledTime < escortRoleRetryAt) return false;
            routeCheckpoint = "10-2-confirm-assigned-role";
            if (!stageManager.IsDrawingMode)
            {
                if (!stageManager.CanEnterDrawingMode()) return false;
                stageManager.EnterDrawingMode();
            }
            if (!stageManager.IsDrawingMode) return true;
            drawManager.ResetAllToDefault();
            drawManager.LoadState(CreateEscortDrawing(), false);
            drawManager.ConfirmDrawing();
            escortRoleSubmitted = true;
            escortRoleRetryAt = Time.unscaledTime + 2f;
            return true;
        }

        private void DriveEscortDefense()
        {
            if (escortFriend == null) escortFriend = FindFirstObjectByType<StageEscortFriend>();
            if (escortFriend != null) escortFriendX = escortFriend.transform.position.x;
            if (escortBeams == null)
            {
                escortBeams = FindObjectsByType<StageBeamEmitter>(FindObjectsSortMode.None);
                escortBoxes = System.Array.FindAll(FindObjectsByType<StageEditorObject>(FindObjectsSortMode.None),
                    marker => marker.objectId != null && marker.objectId.StartsWith("10-2_box_", System.StringComparison.Ordinal));
            }
            PlayerController2D shieldingTurtle = GetPlayerForSlot(2);
            foreach (StageBeamEmitter beam in escortBeams)
                escortShieldObserved |= beam != null && (beam.ShellBlocker != null
                    || shieldingTurtle != null && shieldingTurtle.IsTurtleShelled && beam.BeamStopsAbove(-1f));
            escortSawFriendCrossBridge |= escortFriendX > 22f;
            lastAction = $"escort x={escortFriendX:F1} bombs={escortBombThrows} spikes={escortSpikes}"
                + $" shield={escortShieldObserved} bridge={escortHeldBridge}";
            if (slot == 2) DriveEscortTurtle();
            else if (slot == 3) DriveEscortSlime();
            else DriveEscortHuman();
        }

        private void DriveEscortTurtle()
        {
            Vector2 position = body.position;
            if (position.y < -0.2f && !escortTurtleThrown)
            {
                routeCheckpoint = "10-2-wait-for-turtle-throw";
                MoveLaserPlayerTo(-30.4f, false);
                return;
            }
            escortTurtleThrown |= position.y > 0.5f;
            if (position.y < -1.5f && player.IsGrounded) escortTurtleThrown = false;
            routeCheckpoint = "10-2-block-beams-above-friend";
            float target = Mathf.Max(-16f, escortFriendX + 3.8f);
            float bestDistance = float.PositiveInfinity;
            foreach (StageBeamEmitter beam in escortBeams)
            {
                if (beam == null) continue;
                Vector2 origin = beam.transform.position;
                Vector2 direction = beam.transform.right;
                if (direction.y >= -0.1f) continue;
                float dangerX = origin.x + direction.x * (-3.7f - origin.y) / direction.y;
                float distance = dangerX - escortFriendX;
                if (distance < -1.4f || distance > 10f || distance >= bestDistance) continue;
                bestDistance = distance;
                target = origin.x + direction.x * (0.6f - origin.y) / direction.y;
            }
            if (bestDistance < float.PositiveInfinity)
            {
                float total = 0f;
                int count = 0;
                foreach (StageBeamEmitter beam in escortBeams)
                {
                    if (beam == null) continue;
                    Vector2 origin = beam.transform.position;
                    Vector2 direction = beam.transform.right;
                    if (direction.y >= -0.1f) continue;
                    float distance = origin.x + direction.x * (-3.7f - origin.y) / direction.y - escortFriendX;
                    if (distance < -1.4f || distance > bestDistance + 3.5f) continue;
                    total += origin.x + direction.x * (0.6f - origin.y) / direction.y;
                    count++;
                }
                if (count > 0) target = total / count;
            }
            bool pulseThreat = false;
            foreach (StageBeamEmitter beam in escortBeams)
            {
                if (beam == null || !beam.PulseIsImminentOrActive) continue;
                Vector2 direction = beam.transform.right;
                if (direction.y >= -0.1f) continue;
                Vector2 origin = beam.transform.position;
                float crossing = origin.x + direction.x * (position.y - origin.y) / direction.y;
                pulseThreat |= Mathf.Abs(crossing - position.x) < 6f;
            }
            MoveLaserPlayerTo(Mathf.Clamp(target, -32f, 45f),
                pulseThreat || Mathf.Abs(target - position.x) < 0.55f);
        }

        private void DriveEscortSlime()
        {
            StageEditorObject closest = null;
            float distance = float.PositiveInfinity;
            foreach (StageEditorObject box in escortBoxes)
            {
                if (box == null || !box.gameObject.activeInHierarchy) continue;
                float candidate = Vector2.Distance(body.position, box.transform.position);
                if (candidate >= distance) continue;
                closest = box;
                distance = candidate;
            }
            routeCheckpoint = closest != null ? "10-2-destroy-boxes-ahead" : "10-2-follow-protected-friend";
            if (closest == null)
            {
                if (body.position.y > -0.1f) MoveLaserPlayerTo(-34f, false);
                else player.SetScriptedInput(0f, false);
                return;
            }
            MoveLaserPlayerTo(closest.transform.position.x - 1.1f, false);
            if (distance < 4.2f && Time.unscaledTime >= nextActionAt)
            {
                Vector2 aim = (Vector2)closest.transform.position - body.position;
                carry.ApplyActionForScript(false, true, aim, true);
                escortSpikes++;
                nextActionAt = Time.unscaledTime + 0.55f;
            }
        }

        private void DriveEscortHuman()
        {
            Vector2 position = body.position;
            PlayerController2D slime = GetPlayerForSlot(3);
            if (slot == 0 && slime != null && !System.Array.Exists(escortBoxes,
                    box => box != null && box.gameObject.activeInHierarchy)
                && (carry.IsHoldingTarget(slime.transform)
                    || !carry.IsHolding && slime.transform.position.y < -0.4f
                    && Vector2.Distance(position, slime.transform.position) < 2.2f))
            {
                routeCheckpoint = "10-2-lift-slime-out-of-bomb-lane";
                MoveLaserPlayerTo(slime.transform.position.x - 0.6f, false);
                if (Time.unscaledTime < nextActionAt) return;
                if (carry.IsHoldingTarget(slime.transform))
                {
                    carry.ThrowHeldForScript(new Vector2(0.02f, 1f));
                    nextActionAt = Time.unscaledTime + 0.8f;
                }
                else if (!carry.IsHolding && carry.TryPickupForScript(slime.transform))
                    nextActionAt = Time.unscaledTime + 0.2f;
                return;
            }
            PlayerController2D turtle = GetPlayerForSlot(2);
            if (slot == 0 && turtle != null && turtle.transform.position.y < -0.2f)
            {
                routeCheckpoint = "10-2-throw-turtle-to-upper-route";
                MoveLaserPlayerTo(turtle.transform.position.x - 0.8f, false);
                if (Time.unscaledTime < nextActionAt) return;
                if (carry.IsHoldingTarget(turtle.transform))
                {
                    escortTurtleThrown |= carry.ThrowHeldForScript(new Vector2(0.08f, 1f));
                    nextActionAt = Time.unscaledTime + 1f;
                }
                else if (carry.TryPickupForScript(turtle.transform)) nextActionAt = Time.unscaledTime + 0.2f;
                return;
            }

            if (slot == 1)
            {
                routeCheckpoint = "10-2-hold-upper-bridge-button";
                escortHeldBridge |= position.y > 2f && Mathf.Abs(position.x - 10f) < 0.7f && player.IsGrounded;
                if (!escortSawFriendCrossBridge)
                {
                    bool jumpToButton = position.y > -0.1f && position.y < 2f && player.IsGrounded
                        && Time.unscaledTime >= nextJumpAt;
                    if (jumpToButton)
                    {
                        nextJumpAt = Time.unscaledTime + 0.7f;
                        player.SetScriptedInput(Mathf.Clamp(10f - position.x, -1f, 1f), true, true);
                    }
                    else MoveLaserPlayerTo(10f, false);
                    return;
                }
            }
            else if (escortFriendX > -8f && escortFriendX < 19f)
            {
                PlayerController2D bridgeHuman = GetPlayerForSlot(1);
                if (bridgeHuman != null && bridgeHuman.transform.position.y < -0.1f)
                {
                    routeCheckpoint = "10-2-throw-human-to-bridge-button";
                    MoveLaserPlayerTo(bridgeHuman.transform.position.x - 0.8f, false);
                    if (Time.unscaledTime >= nextActionAt
                        && Vector2.Distance(position, bridgeHuman.transform.position) < 4.2f)
                    {
                        if (carry.IsHoldingTarget(bridgeHuman.transform))
                        {
                            float steer = Mathf.Clamp((10f - position.x) * 0.06f, -0.15f, 0.15f);
                            escortBridgeThrow |= carry.ThrowHeldForScript(new Vector2(steer, 1f));
                            nextActionAt = Time.unscaledTime + 1f;
                        }
                        else if (carry.TryPickupForScript(bridgeHuman.transform))
                            nextActionAt = Time.unscaledTime + 0.2f;
                    }
                    return;
                }
            }

            routeCheckpoint = "10-2-remove-bombs-in-front-of-friend";
            StageBomb nearest = null;
            float best = 7f;
            foreach (StageBomb bomb in FindObjectsByType<StageBomb>(FindObjectsSortMode.None))
            {
                float distance = Vector2.Distance(position, bomb.transform.position);
                if (distance >= best) continue;
                best = distance;
                nearest = bomb;
            }
            MoveLaserPlayerTo(nearest != null ? nearest.transform.position.x - 0.8f : escortFriendX + 3f, false);
            if (Time.unscaledTime < nextActionAt) return;
            if (carry.IsHolding)
            {
                if (carry.ThrowHeldForScript(new Vector2(1f, 0.3f))) escortBombThrows++;
                nextActionAt = Time.unscaledTime + 0.3f;
            }
            else if (nearest != null && carry.TryPickupForScript(nearest.transform))
                nextActionAt = Time.unscaledTime + 0.15f;
        }

        private void CheckEscortDefenseClear()
        {
            AddSmokeCheck(escortSawFriendCrossBridge, "escort crossed the bridge", "escort bridge crossing was not observed");
            AddSmokeCheck(escortShieldObserved, "turtle blocked an overhead beam", "no shell beam block was observed");
            if (slot == 0)
                AddSmokeCheck(escortTurtleThrown && escortBridgeThrow && escortBombThrows > 0,
                    "threw turtle, bridge operator and bombs", "a required throw was not observed");
            if (slot == 1)
                AddSmokeCheck(escortHeldBridge, "held bridge button until escort passed", "bridge button hold was not observed");
            if (slot == 3)
                AddSmokeCheck(escortSpikes > 0, "destroyed obstacles with slime F action", "slime spikes were not used");
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class AiOnlineTestRuntime
    {
        private StageRicochetChallengeController relayStage;
        private StageGun relayGun;
        private bool relayDrawingSubmitted;
        private bool relayDrawingFinished;
        private float relayDrawingDeadline;
        private float relayNextPlanAt;
        private float relayNextShotAt;
        private float relayTargetX;
        private Vector2 relayAim;
        private int relayShots;
        private readonly HashSet<string> relayRounds = new();
        private readonly HashSet<int> relayReflectors = new();

        private DrawManager.DrawingState CreateRicochetRelayDrawing()
        {
            if (slot == 0) return CreateStageOneTwoDrawing(false);
            DrawManager.DrawingState drawing = drawManager.CreateState();
            drawing.Species = DrawManager.Species.Human;
            drawing.Part = DrawManager.BodyPart.Torso;
            foreach (var part in drawing.Points[DrawManager.Species.Human])
            {
                if (part.Key == DrawManager.BodyPart.Torso)
                {
                    part.Value.Clear();
                    float slope = slot == 1 ? -1f : 1f;
                    part.Value.Add(new Vector2(-140f, -140f * slope));
                    part.Value.Add(new Vector2(140f, 140f * slope));
                    continue;
                }
                if (part.Value.Count == 0) continue;
                Vector2 anchor = part.Value[0];
                for (int i = 1; i < part.Value.Count; i++)
                    if (!float.IsNaN(part.Value[i].x))
                        part.Value[i] = anchor + (part.Value[i] - anchor) * 0.035f;
            }
            return drawing;
        }

        private bool TryPrepareRicochetDrawing()
        {
            if (!stageManager.IsChallengeReadyRoomActive) return false;
            routeCheckpoint = "10-3-confirm-reflection-drawing";
            if (!HoldRegressionReadyRoomAutoReady) return true;
            if (relayDrawingSubmitted && !stageManager.IsDrawingMode)
            {
                relayDrawingFinished = true;
                HoldRegressionReadyRoomAutoReady = false;
                return true;
            }
            if (relayDrawingSubmitted)
            {
                if (Time.unscaledTime < relayDrawingDeadline) return true;
                AddSmokeCheck(false, string.Empty, "reflection drawing was rejected");
                stageManager.CancelDrawingMode();
                HoldRegressionReadyRoomAutoReady = false;
                return true;
            }
            if (!stageManager.CanEnterDrawingMode()) return true;
            stageManager.EnterDrawingMode();
            if (!stageManager.IsDrawingMode) return true;
            drawManager.ResetAllToDefault();
            drawManager.LoadState(CreateRicochetRelayDrawing(), false);
            drawManager.ConfirmDrawing();
            relayDrawingSubmitted = true;
            relayDrawingDeadline = Time.unscaledTime + 4f;
            return true;
        }

        private void DriveRicochetRelay()
        {
            if (relayStage == null) relayStage = FindFirstObjectByType<StageRicochetChallengeController>();
            if (relayStage == null) return;
            if (relayGun == null)
            {
                relayGun = FindFirstObjectByType<StageGun>();
                if (relayGun == null) return;
                if (relayGun.TryGetComponent(out StageEditorObject marker)) relayRounds.Add(marker.objectId);
                relayNextShotAt = Time.unscaledTime + 1.5f;
            }

            routeCheckpoint = slot == 0 ? "10-3-aim-through-three-friends" : "10-3-align-reflection-surface";
            if (slot == 0 && !carry.IsHoldingTarget(relayGun.transform))
            {
                MoveLaserPlayerTo(relayGun.transform.position.x - 0.4f, false);
                carry.TryPickupForScript(relayGun.transform);
                return;
            }
            if (Time.unscaledTime >= relayNextPlanAt)
            {
                relayNextPlanAt = Time.unscaledTime + 0.15f;
                PlanRicochetRelay();
            }
            MoveRelayPlayer(relayTargetX);
            lastAction = $"relay rounds={relayRounds.Count} shots={relayShots}"
                + $" targetX={relayTargetX:F2} reflectors={relayReflectors.Count}";
            if (slot != 0 || !relayStage.IsRoundActive || Time.unscaledTime < relayNextShotAt) return;
            if (Mathf.Abs(body.position.x + 8f) > 0.1f || Mathf.Abs(body.linearVelocity.x) > 0.25f) return;
#if NICO_DRAW_AI_TEST
            carry.ScriptedWeaponAim = relayAim;
#endif
            relayGun.UpdateHeldPose(player.GetComponent<BodyBuilder>().GetCarryAnchorWorld(player.FacingDirection), relayAim);
            if (!relayGun.TryGetCurrentShotRay(out Vector2 origin, out Vector2 direction)) return;
            if (!TraceRelayShot(origin, direction, out _, out _, out bool targetHit) || !targetHit) return;
            relayGun.TryFire(relayAim);
            relayShots++;
            relayNextShotAt = Time.unscaledTime + 3.3f;
        }

        private void MoveRelayPlayer(float x)
        {
            float error = x - body.position.x;
            float direction = Mathf.Abs(error) < 0.045f ? 0f
                : Mathf.Clamp(error * 1.8f - body.linearVelocity.x * 0.14f, -1f, 1f);
            if (direction == 0f && player.FacingDirection < 0) direction = 0.02f;
            player.SetScriptedInput(direction, false);
        }

        private void PlanRicochetRelay()
        {
            relayTargetX = slot == 0 || slot == 3 ? -8f : 8f;
            if (relayGun.Holder == null) return;
            Vector2 origin = relayGun.MuzzleWorldPosition;
            relayAim = new Vector2(10000f, origin.y);
            string owner = StageGunSystem.ResolvePlayerId(stageManager, GetPlayerForSlot(0));
            Vector2 direction = Vector2.right;
            PlayerController2D last = null;
            float distanceLeft = StageGunBullet.MaximumTravelDistance;
            for (int bounce = 0; bounce < 4; bounce++)
            {
                if (!relayStage.TryGetShotImpact(origin, direction, distanceLeft, owner, last,
                        out Vector2 point, out RaycastHit2D hit, out PlayerController2D reflector)) break;
                if (reflector == null) break;
                if (bounce == 0 && slot == 2) relayTargetX = point.x;
                if (bounce == 2 && slot == 3)
                    relayTargetX = Mathf.Clamp(body.position.x - (point.x + 8f), -13f, -3f);
                distanceLeft -= StageGunBullet.ReflectShot(point, hit, distanceLeft, ref direction, out origin);
                last = reflector;
            }
            if (slot != 0) return;
            Vector2 anchor = player.GetComponent<BodyBuilder>().GetCarryAnchorWorld(player.FacingDirection);
            // Read the same collision queries as the displayed guide. Only a
            // path that hits three distinct friends and the actual target fires.
            for (float angle = -5f; angle <= 5f; angle += 0.025f)
            {
                float radians = angle * Mathf.Deg2Rad;
                Vector2 aimDirection = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                Vector2 muzzle = relayGun.GetMuzzleForDirection(anchor, aimDirection);
                if (!TraceRelayShot(muzzle, aimDirection, out _, out _, out bool targetHit) || !targetHit) continue;
                relayAim = anchor + aimDirection * 10000f;
                break;
            }
        }

        private bool TraceRelayShot(Vector2 origin, Vector2 direction, out Vector2 end,
            out PlayerController2D last, out bool targetHit)
        {
            relayReflectors.Clear();
            last = null;
            end = origin;
            targetHit = false;
            string owner = StageGunSystem.ResolvePlayerId(stageManager, GetPlayerForSlot(0));
            float remaining = StageGunBullet.MaximumTravelDistance;
            for (int i = 0; i < 8 && remaining > 0.1f; i++)
            {
                if (!relayStage.TryGetShotImpact(origin, direction, remaining, owner, last,
                        out end, out RaycastHit2D hit, out PlayerController2D reflector)) return false;
                if (reflector == null)
                {
                    targetHit = relayReflectors.Count >= 3 && hit.collider != null
                        && hit.collider.GetComponentInParent<StageRicochetTarget>() != null;
                    return targetHit;
                }
                relayReflectors.Add(reflector.GetInstanceID());
                remaining -= StageGunBullet.ReflectShot(end, hit, remaining, ref direction, out origin);
                last = reflector;
            }
            return false;
        }

        private void CheckRicochetRelayClear()
        {
            AddSmokeCheck(relayDrawingFinished, "confirmed the relay drawing in the ready room", "relay drawing was not confirmed");
            AddSmokeCheck(relayRounds.Count == 5, "observed all five relay rounds", $"only {relayRounds.Count} relay rounds observed");
            if (slot == 0)
                AddSmokeCheck(relayShots >= 5, "fired guided shots through three teammates", "five guided shots were not observed");
        }
    }
}

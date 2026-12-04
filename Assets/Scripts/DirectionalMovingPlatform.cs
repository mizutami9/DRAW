using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    /// <summary>
    /// Moves a linked platform from held directional button input. Releasing every
    /// button stops the platform at its current position instead of returning it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DirectionalMovingPlatform : MonoBehaviour
    {
        private readonly Dictionary<string, Vector2> activeInputs =
            new Dictionary<string, Vector2>();

        private Rigidbody2D body;
        private StageGimmickSyncManager syncManager;
        private Vector2 startPosition;
        private float movementLimit = 6f;
        private float movementSpeed = 3.2f;
        private bool configured;
        private bool hasPositionSample;
        private Vector2 lastPositionSample;
        private bool returningToStart;
        private float resumeAfterResetAt;

        public Vector2 SurfaceVelocity { get; private set; }

        public void Configure(float limit, float speed)
        {
            movementLimit = Mathf.Clamp(limit, 1f, 100f);
            movementSpeed = Mathf.Max(0.1f, speed);
            if (configured)
            {
                return;
            }

            body = GetComponent<Rigidbody2D>();
            syncManager = GetComponentInParent<StageGimmickSyncManager>();
            startPosition = body != null ? body.position : (Vector2)transform.position;
            lastPositionSample = startPosition;
            hasPositionSample = true;
            configured = true;
        }

        public void SetInput(string sourceId, Vector2 direction, bool pressed)
        {
            if (string.IsNullOrEmpty(sourceId))
            {
                return;
            }

            if (pressed)
            {
                activeInputs[sourceId] = direction.normalized;
            }
            else
            {
                activeInputs.Remove(sourceId);
            }
        }

        internal void ReturnToStart()
        {
            if (!configured) return;
            activeInputs.Clear();
            returningToStart = true;
        }

        private void FixedUpdate()
        {
            if (!configured)
            {
                SurfaceVelocity = Vector2.zero;
                return;
            }

            Vector2 current = body != null ? body.position : (Vector2)transform.position;
            if (syncManager != null && syncManager.ShouldAskHost)
            {
                SurfaceVelocity = hasPositionSample
                    ? (current - lastPositionSample) / Mathf.Max(Time.fixedDeltaTime, 0.0001f)
                    : Vector2.zero;
                lastPositionSample = current;
                hasPositionSample = true;
                return;
            }

            if (returningToStart)
            {
                Vector2 nextPosition = Vector2.MoveTowards(current, startPosition, 8f * Time.fixedDeltaTime);
                MoveTo(current, nextPosition);
                if (nextPosition == startPosition)
                {
                    returningToStart = false;
                    resumeAfterResetAt = Time.fixedTime + 0.45f;
                }
                return;
            }

            if (activeInputs.Count == 0 || Time.fixedTime < resumeAfterResetAt)
            {
                SurfaceVelocity = Vector2.zero;
                lastPositionSample = current;
                return;
            }

            Vector2 input = Vector2.zero;
            foreach (Vector2 direction in activeInputs.Values)
            {
                input += direction;
            }

            if (input.sqrMagnitude < 0.001f)
            {
                SurfaceVelocity = Vector2.zero;
                lastPositionSample = current;
                return;
            }

            input = input.normalized;
            Vector2 next = current + input * (movementSpeed * Time.fixedDeltaTime);
            Vector2 offset = next - startPosition;
            offset.x = Mathf.Clamp(offset.x, -movementLimit, movementLimit);
            offset.y = Mathf.Clamp(offset.y, -movementLimit, movementLimit);
            next = startPosition + offset;
            MoveTo(current, next);
        }

        private void MoveTo(Vector2 current, Vector2 next)
        {
            SurfaceVelocity = (next - current) / Mathf.Max(Time.fixedDeltaTime, 0.0001f);
            if (body != null)
            {
                body.MovePosition(next);
            }
            else
            {
                transform.position = next;
            }
            lastPositionSample = next;
        }
    }
}

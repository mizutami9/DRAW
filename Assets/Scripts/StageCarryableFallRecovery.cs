using UnityEngine;

namespace DrawBody.Prototype
{
    [DisallowMultipleComponent]
    internal sealed class StageCarryableFallRecovery : MonoBehaviour
    {
        private const float FallMargin = 8f;
        private const float MinimumDrop = 12f;
        private const float FallbackDrop = 30f;

        private Rigidbody2D body;
        private StageLoader stageLoader;
        private StageGimmickSyncManager syncManager;
        private Vector3 homeLocalPosition;
        private Quaternion homeLocalRotation;
        private Transform movingHome;

        internal void Configure(Rigidbody2D carryableBody, Transform movingAnchor = null)
        {
            body = carryableBody;
            movingHome = movingAnchor;
            homeLocalPosition = movingHome != null ? movingHome.InverseTransformPoint(transform.position) : transform.localPosition;
            homeLocalRotation = movingHome != null ? Quaternion.Inverse(movingHome.rotation) * transform.rotation : transform.localRotation;
        }

        private void Start()
        {
            RuntimeStageEditor editor = FindFirstObjectByType<RuntimeStageEditor>();
            if (editor != null && editor.IsEditing)
            {
                enabled = false;
                return;
            }
            stageLoader = FindFirstObjectByType<StageLoader>();
            syncManager = GetComponentInParent<StageGimmickSyncManager>();
        }

        private void FixedUpdate()
        {
            // Carried objects and keys inserted into their locks must stay
            // attached, even if their current position is below the threshold.
            if (body == null || !body.simulated || body.bodyType != RigidbodyType2D.Dynamic)
                return;

            Transform parent = movingHome != null ? movingHome : transform.parent;
            Vector2 home = parent != null ? parent.TransformPoint(homeLocalPosition) : homeLocalPosition;
            float resetY = stageLoader != null && stageLoader.TryGetStageFallBoundaryY(out float bottomY)
                ? Mathf.Min(bottomY - FallMargin, home.y - MinimumDrop)
                : home.y - FallbackDrop;
            if (body.position.y >= resetY) return;
            if (syncManager != null && syncManager.IsOnlineActive
                && (!syncManager.IsHost || syncManager.TryGetObjectOwnerPlayerId(transform, out _))) return;

            Quaternion homeRotation = parent != null ? parent.rotation * homeLocalRotation : homeLocalRotation;
            if (SnapTo(home, homeRotation.eulerAngles.z))
                syncManager?.BroadcastCarryableRespawn(transform, body.position, body.rotation);
        }

        internal bool SnapTo(Vector2 position, float rotation)
        {
            if (body == null || !body.simulated || !gameObject.activeInHierarchy) return false;
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.WakeUp();
            return true;
        }
    }
}

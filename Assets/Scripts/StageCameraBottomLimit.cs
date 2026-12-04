using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    // Apply after gameplay follow, fixed cameras and split-screen sizing, but
    // before the DRAW close-up captures the normal gameplay camera pose.
    [DefaultExecutionOrder(10500)]
    [RequireComponent(typeof(Camera))]
    internal sealed class StageCameraBottomLimit : MonoBehaviour
    {
        private StageLoader loader;
        private Camera view;
        private CameraFollow2D follow;

        internal static void Bind(Camera camera, StageLoader stageLoader)
        {
            if (camera == null || stageLoader == null) return;
            var limit = camera.GetComponent<StageCameraBottomLimit>();
            if (limit == null) limit = camera.gameObject.AddComponent<StageCameraBottomLimit>();
            limit.view = camera;
            limit.loader = stageLoader;
            limit.follow = camera.GetComponent<CameraFollow2D>();
        }

        internal void BindCopy(Camera camera) => Bind(camera, loader);

        private void LateUpdate()
        {
            // Following cameras constrain their desired frame before smoothing.
            // A second, hard correction here would fight that smoothing.
            if (follow == null) follow = GetComponent<CameraFollow2D>();
            // A controller that disables follow owns its entire viewport. Do
            // not move its fixed frame after it has fitted its arena/monitor.
            if (follow != null && !follow.enabled) return;
            if (follow != null && follow.enabled && (follow.Target == null
                || follow.Target.GetComponent<PlayerController2D>() != null
                || follow.Target.GetComponent<StageDrawnEscortFriend>() != null)) return;
            if (loader == null || view == null || !view.enabled || !view.orthographic
                || !loader.TryGetGameplayCameraBottom(out float bottom)) return;
            Vector3 position = transform.position;
            float minimumCenter = bottom + view.orthographicSize;
            if (position.y >= minimumCenter) return;
            position.y = minimumCenter;
            transform.position = position;
        }
    }

    [DisallowMultipleComponent]
    internal sealed class StageCameraMonitorBounds : MonoBehaviour
    {
        internal static int Revision { get; private set; }
        private void OnEnable() => Revision++;
        private void OnDisable() => Revision++;
    }

    internal sealed class StageCameraContentBounds
    {
        private const float BottomPadding = 0.8f;
        private readonly List<Collider2D> colliders = new List<Collider2D>();
        private readonly List<StageCameraMonitorBounds> monitors = new List<StageCameraMonitorBounds>();
        private readonly List<Renderer> monitorRenderers = new List<Renderer>();
        private int childCount = -1;
        private int monitorRevision = -1;
        private int groundLayer = -1;
        private float nextHierarchyScan;
        private float lowestY = float.PositiveInfinity;
        private Bounds contentBounds;
        private bool hasContentBounds;

        internal void Invalidate() => childCount = -1;

        internal bool TryGetBottom(Transform root, out float bottom)
        {
            bottom = 0f;
            if (root == null || !root.gameObject.activeInHierarchy) return false;
            if (childCount < 0 || monitorRevision != StageCameraMonitorBounds.Revision
                || (childCount != root.childCount && Time.unscaledTime >= nextHierarchyScan))
            {
                Refresh(root);
            }
            if (float.IsPositiveInfinity(lowestY)) return false;
            bottom = lowestY - BottomPadding;
            return true;
        }

        internal bool TryGetRegion(Transform root, out Rect region)
        {
            region = default;
            if (!TryGetBottom(root, out _) || !hasContentBounds) return false;
            region = Rect.MinMaxRect(contentBounds.min.x - 1.2f, contentBounds.min.y - BottomPadding,
                contentBounds.max.x + 1.2f, contentBounds.max.y + 1.2f);
            return true;
        }

        private void IncludeRegion(Bounds bounds)
        {
            if (!hasContentBounds) { contentBounds = bounds; hasContentBounds = true; }
            else contentBounds.Encapsulate(bounds);
        }

        private void Refresh(Transform root)
        {
            childCount = root.childCount;
            monitorRevision = StageCameraMonitorBounds.Revision;
            nextHierarchyScan = Time.unscaledTime + .75f;
            lowestY = float.PositiveInfinity;
            hasContentBounds = false;
            if (groundLayer < 0) groundLayer = LayerMask.NameToLayer("Ground");

            root.GetComponentsInChildren(false, colliders);
            foreach (Collider2D collider in colliders)
            {
                if (!collider.enabled || collider.isTrigger) continue;
                Rigidbody2D body = collider.attachedRigidbody;
                if (body != null && (body.bodyType != RigidbodyType2D.Static || !body.simulated)) continue;
                StageEditorObject authored = collider.GetComponentInParent<StageEditorObject>();
                if (authored != null && authored.type == StageObjectType.StageBoundary) continue;
                bool isGround = collider.gameObject.layer == groundLayer || collider.CompareTag("Ground");
                if (!isGround && (authored == null || StageObjectCatalog.Get(authored.type).Kind != StageObjectKind.Solid)) continue;
                lowestY = Mathf.Min(lowestY, collider.bounds.min.y);
                // Outer walls/ceilings are collision limits, not useful framing
                // targets. A player approaching them still takes priority.
                if (authored == null || authored.type != StageObjectType.Wall && authored.type != StageObjectType.Ceiling)
                    IncludeRegion(collider.bounds);
            }
            colliders.Clear();

            root.GetComponentsInChildren(false, monitors);
            foreach (StageCameraMonitorBounds monitor in monitors)
            {
                monitor.GetComponentsInChildren(false, monitorRenderers);
                foreach (Renderer renderer in monitorRenderers)
                    if (renderer.enabled)
                    {
                        lowestY = Mathf.Min(lowestY, renderer.bounds.min.y);
                        IncludeRegion(renderer.bounds);
                    }
            }
            monitors.Clear();
            monitorRenderers.Clear();
        }
    }
}

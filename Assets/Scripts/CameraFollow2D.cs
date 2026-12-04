using UnityEngine;

namespace DrawBody.Prototype
{
    [DefaultExecutionOrder(100)]
    public sealed class CameraFollow2D : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, -0.6f, -10f);
        [SerializeField] private float followSpeed = 8f;
        [Header("Group Framing")]
        [SerializeField] private bool frameAllActivePlayers = true;
        [SerializeField] private float minimumOrthographicSize = 8f;
        [SerializeField] private float maximumOrthographicSize = 12f;
        [SerializeField] private Vector2 groupPadding = new Vector2(4.5f, 4f);
        [SerializeField] private float zoomSpeed = 4.5f;

        private Camera controlledCamera;
        private PlayerController2D[] cachedPlayers = System.Array.Empty<PlayerController2D>();
        private float nextPlayerCacheRefreshAt;
        private const float PlayerCacheRefreshInterval = 0.25f;
        private StageLoader stageLoader;
        private StageManager stageManager;
        private Bounds framingPlayers;
        private bool hasFramingPlayers;
        private float zoomInAfter;
        // Serialized scene values and per-stage profiles cannot bypass this readability limit.
        internal const float GameplayZoomOutLimit = 12f;
        private bool localContext;
        public bool UsesLocalContext => localContext;

        public float MinimumOrthographicSize => minimumOrthographicSize;
        public Vector3 FollowOffset => offset;
        public Transform Target => target;
        public bool FramesAllActivePlayers => frameAllActivePlayers;

        public void SetMinimumOrthographicSize(float value)
        {
            minimumOrthographicSize = Mathf.Clamp(value, 2f, maximumOrthographicSize);
            if (controlledCamera == null)
            {
                controlledCamera = GetComponent<Camera>();
            }
            if (controlledCamera != null && controlledCamera.orthographic)
            {
                controlledCamera.orthographicSize = Mathf.Max(
                    controlledCamera.orthographicSize,
                    minimumOrthographicSize);
            }
        }

        public void SetFollowOffset(Vector3 value)
        {
            offset = value;
        }

        public void SetFrameAllActivePlayers(bool enabled)
        {
            frameAllActivePlayers = enabled;
            localContext = false;
        }

        public void CopySettingsFrom(CameraFollow2D source, Transform nextTarget, bool frameGroup)
        {
            if (source != null)
            {
                offset = source.offset;
                followSpeed = source.followSpeed;
                minimumOrthographicSize = source.minimumOrthographicSize;
                maximumOrthographicSize = source.maximumOrthographicSize;
                groupPadding = source.groupPadding;
                zoomSpeed = source.zoomSpeed;
            }
            target = nextTarget;
            frameAllActivePlayers = frameGroup;
            if (controlledCamera == null) controlledCamera = GetComponent<Camera>();
            if (controlledCamera == null) return;
        }

        private void Awake()
        {
            controlledCamera = GetComponent<Camera>();

            if (target == null)
            {
                PlayerController2D player = FindFirstObjectByType<PlayerController2D>();
                if (player != null)
                {
                    target = player.transform;
                }
            }

            if (controlledCamera != null && controlledCamera.orthographic)
            {
                controlledCamera.orthographicSize =
                    Mathf.Max(controlledCamera.orthographicSize, minimumOrthographicSize);
            }
        }

        private void LateUpdate() => UpdateFrame(Time.deltaTime, false);

        // Also used by the editor's composition review; never moves characters.
        public void SnapToTargets()
        {
            if (enabled) UpdateFrame(0f, true);
        }

        private void UpdateFrame(float deltaTime, bool instant)
        {
            if (controlledCamera == null) controlledCamera = GetComponent<Camera>();
            if (controlledCamera == null) return;
            if (stageLoader == null) stageLoader = FindFirstObjectByType<StageLoader>();
            if (stageManager == null) stageManager = FindFirstObjectByType<StageManager>();
            StageCameraFramingProfile.Entry profile = StageCameraFramingProfile.Find(stageLoader?.CurrentStageData?.id);
            Transform activeFocus = ResolveActiveFocusTarget();
            bool gameplayFocus = IsGameplayFocus(activeFocus);
            if (!gameplayFocus) profile = null;
            Vector3 focusPosition;
            float desiredSize;
            if (TryGetGroupFrame(activeFocus, out Vector2 groupCenter, out desiredSize))
            {
                focusPosition = new Vector3(groupCenter.x, groupCenter.y, 0f);
            }
            else if (activeFocus != null)
            {
                focusPosition = activeFocus.position;
                desiredSize = minimumOrthographicSize;
            }
            else
            {
                return;
            }

            // Preserve controller/ready-room anchors, including their original
            // zoom response; only player-follow views use the new composition.
            if (!gameplayFocus)
            {
                Vector3 anchored = focusPosition + offset;
                transform.position = instant ? anchored : Vector3.Lerp(transform.position, anchored,
                    1f - Mathf.Exp(-followSpeed * deltaTime));
                if (controlledCamera.orthographic)
                    controlledCamera.orthographicSize = instant ? desiredSize : Mathf.Lerp(controlledCamera.orthographicSize,
                        desiredSize, 1f - Mathf.Exp(-zoomSpeed * deltaTime));
                return;
            }

            float minSize = Mathf.Min(GameplayZoomOutLimit,
                profile != null && profile.minimumSize > 0f ? profile.minimumSize : minimumOrthographicSize);
            float maxSize = Mathf.Clamp(profile != null && profile.maximumSize > 0f
                ? profile.maximumSize : maximumOrthographicSize, minSize, GameplayZoomOutLimit);
            // Hysteresis prevents switching back and forth at the group-fit boundary.
            localContext = frameAllActivePlayers && hasFramingPlayers
                && desiredSize > (localContext ? maxSize - 1f : maxSize);
            if (localContext)
            {
                Transform local = activeFocus;
                if (local.GetComponent<PlayerController2D>() == null
                    && stageManager != null && stageManager.ActivePlayerTransform != null
                    && stageManager.ActivePlayerTransform.gameObject.activeInHierarchy
                    && !IsSuspended(stageManager.ActivePlayerTransform))
                    local = stageManager.ActivePlayerTransform;
                activeFocus = local;
                var player = local.GetComponent<PlayerController2D>();
                framingPlayers = player != null && player.TryGetCameraBounds(out Bounds body)
                    ? body : new Bounds(local.position, new Vector3(1.6f, 2.4f));
                focusPosition = framingPlayers.center;
                Vector2 padding = StageCameraFramingProfile.Padding;
                desiredSize = Mathf.Max(minSize, framingPlayers.extents.y + padding.y,
                    (framingPlayers.extents.x + padding.x) / Mathf.Max(.1f, controlledCamera.aspect));
            }

            if (controlledCamera != null && controlledCamera.orthographic)
            {
                desiredSize = Mathf.Clamp(Mathf.Max(desiredSize, minSize), minSize, maxSize);
                float current = controlledCamera.orthographicSize;
                if (!instant && Mathf.Abs(desiredSize - current) < .35f
                    && (!hasFramingPlayers || FitsVertically(transform.position.y, current)))
                    desiredSize = current;
                bool expanding = desiredSize > current + 0.05f;
                if (expanding) zoomInAfter = Time.unscaledTime + 0.65f;
                float next = instant ? desiredSize : Mathf.Lerp(current,
                    !expanding && Time.unscaledTime < zoomInAfter ? current : desiredSize,
                    1f - Mathf.Exp(-(expanding ? 10f : zoomSpeed * 0.5f) * deltaTime));
                controlledCamera.orthographicSize = Mathf.Clamp(next, minSize, maxSize);
            }

            Vector3 desired = focusPosition + offset;
            float floorBottom = 0f, floorPadding = 1.4f;
            bool guideFloor = stageLoader != null && stageLoader.TryGetGameplayCameraFloor(out floorBottom, out floorPadding);
            if (hasFramingPlayers && frameAllActivePlayers)
                desired.y -= offset.y; // group bounds already include vertical room
            if (gameplayFocus && stageLoader != null && stageLoader.TryGetGameplayCameraRegion(out Rect region))
            {
                Vector2 constrained = ConstrainToRegion(desired, region, controlledCamera.orthographicSize,
                    Mathf.Max(.1f, controlledCamera.aspect));
                if (!localContext) desired.x = constrained.x;
                desired.y = constrained.y;
            }
            if (guideFloor) desired.y = Mathf.Max(desired.y, floorBottom + controlledCamera.orthographicSize);
            // Camera-window / Dead Zone, as described in Scroll Back (GDC 2015)
            // and Cinemachine Position Composer: move only the excess beyond the
            // window edge, then damp. Crossing the edge must not add a full-window
            // jump to the camera target. Stage floor guides retain their framing.
            if (!instant)
            {
                desired.x = ApplyCameraWindow(transform.position.x, desired.x, 0.8f);
                if (!guideFloor)
                    desired.y = ApplyCameraWindow(transform.position.y, desired.y, 0.85f);
            }
            Vector3 nextPosition = instant ? desired : Vector3.Lerp(transform.position, desired,
                1f - Mathf.Exp(-followSpeed * deltaTime));
            // A map edge is a soft limit: never cut off a player to hide a wall.
            if (hasFramingPlayers)
            {
                float halfHeight = controlledCamera.orthographicSize;
                float halfWidth = halfHeight * Mathf.Max(.1f, controlledCamera.aspect);
                Vector2 safetyPadding = StageCameraFramingProfile.Padding;
                if (guideFloor) safetyPadding.y = Mathf.Min(safetyPadding.y, floorPadding);
                nextPosition.x = KeepPlayersVisible(nextPosition.x, framingPlayers.min.x, framingPlayers.max.x, halfWidth, safetyPadding.x);
                nextPosition.y = KeepPlayersVisible(nextPosition.y, framingPlayers.min.y, framingPlayers.max.y, halfHeight, safetyPadding.y);
                // Very distant partners can exceed the zoom cap. In that case
                // keep the controlled/spectated player on screen first.
                PlayerController2D focusPlayer = activeFocus.GetComponent<PlayerController2D>();
                Bounds focusBounds = new Bounds(activeFocus.position, new Vector3(1.6f, 2.4f));
                if (focusPlayer == null || focusPlayer.TryGetCameraBounds(out focusBounds))
                {
                    nextPosition.x = KeepPlayersVisible(nextPosition.x, focusBounds.min.x, focusBounds.max.x, halfWidth, 1f);
                    nextPosition.y = KeepPlayersVisible(nextPosition.y, focusBounds.min.y, focusBounds.max.y, halfHeight, 1.2f);
                }
            }
            transform.position = nextPosition;
        }

        private static float ApplyCameraWindow(float current, float desired, float radius)
        {
            float delta = desired - current;
            return current + Mathf.Sign(delta) * Mathf.Max(0f, Mathf.Abs(delta) - radius);
        }

        private bool FitsVertically(float y, float size) =>
            framingPlayers.min.y > y - size + 1.2f && framingPlayers.max.y < y + size - 1.2f;

        private bool IsGameplayFocus(Transform focus) => focus != null &&
            (focus.GetComponent<PlayerController2D>() != null || stageLoader?.CurrentStageData?.id == "10-2"
                && focus.GetComponent<StageDrawnEscortFriend>() != null);

        private static float KeepPlayersVisible(float center, float minimum, float maximum, float halfSize, float padding)
        {
            float low = maximum + padding - halfSize, high = minimum - padding + halfSize;
            return low <= high ? Mathf.Clamp(center, low, high) : center;
        }

        private static Vector2 ConstrainToRegion(Vector2 center, Rect region, float size, float aspect)
        {
            float width = size * aspect;
            center.x = region.width <= width * 2f ? region.center.x : Mathf.Clamp(center.x, region.xMin + width, region.xMax - width);
            center.y = region.height <= size * 2f ? region.center.y : Mathf.Clamp(center.y, region.yMin + size, region.yMax - size);
            return center;
        }

        private bool TryGetGroupFrame(Transform activeFocus, out Vector2 center, out float desiredSize)
        {
            center = Vector2.zero;
            desiredSize = minimumOrthographicSize;
            hasFramingPlayers = false;
            if (!frameAllActivePlayers || controlledCamera == null || !controlledCamera.orthographic)
            {
                if (activeFocus != null && activeFocus.TryGetComponent(out PlayerController2D solo))
                    hasFramingPlayers = solo.TryGetCameraBounds(out framingPlayers);
                return false;
            }

            PlayerController2D[] players = GetCachedPlayers();
            PlayerController2D firstActive = FindFirstActive(players);
            if (firstActive == null)
            {
                return false;
            }

            Vector2 localPosition = activeFocus != null
                ? (Vector2)activeFocus.position
                : (Vector2)firstActive.transform.position;
            bool hasBounds = false;
            Bounds groupBounds = default;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] == null || !players[i].gameObject.activeInHierarchy
                    || stageManager != null && (stageManager.IsPlayerEliminated(players[i]) || stageManager.IsPlayerRespawning(players[i]))) continue;
                Bounds bounds = players[i].TryGetCameraBounds(out Bounds drawnBounds)
                    ? drawnBounds : new Bounds(players[i].transform.position, new Vector3(1f, 2f, 0f));
                if (!hasBounds) { groupBounds = bounds; hasBounds = true; }
                else groupBounds.Encapsulate(bounds);
            }
            if (!hasBounds) return false;
            bool playerFocus = IsGameplayFocus(activeFocus);
            if (playerFocus && activeFocus.GetComponent<PlayerController2D>() == null)
                groupBounds.Encapsulate(new Bounds(activeFocus.position, new Vector3(1.6f, 2.4f)));
            framingPlayers = groupBounds;
            hasFramingPlayers = true;
            // Ready-room / cutscene anchors are intentional non-player targets.
            if (!playerFocus)
            {
                Vector2 distance = Vector2.zero;
                foreach (PlayerController2D member in players)
                    if (member != null && member.gameObject.activeInHierarchy)
                    {
                        Vector2 delta = (Vector2)member.transform.position - localPosition;
                        distance.x = Mathf.Max(distance.x, Mathf.Abs(delta.x));
                        distance.y = Mathf.Max(distance.y, Mathf.Abs(delta.y));
                    }
                center = localPosition;
                desiredSize = Mathf.Clamp(Mathf.Max(minimumOrthographicSize,
                    distance.y + groupPadding.y, (distance.x + groupPadding.x) / Mathf.Max(.1f, controlledCamera.aspect)),
                    minimumOrthographicSize, maximumOrthographicSize);
                hasFramingPlayers = false;
                return true;
            }
            center = playerFocus ? (Vector2)groupBounds.center : localPosition;
            Vector2 padding = playerFocus ? StageCameraFramingProfile.Padding : groupPadding;
            float aspect = Mathf.Max(0.1f, controlledCamera.aspect);
            float sizeForHeight = Mathf.Max(groupBounds.max.y - center.y, center.y - groupBounds.min.y) + padding.y;
            float sizeForWidth = (Mathf.Max(groupBounds.max.x - center.x, center.x - groupBounds.min.x) + padding.x) / aspect;
            // Profile minima are applied once, in UpdateFrame, including split views.
            StageCameraFramingProfile.Entry profile = StageCameraFramingProfile.Find(stageLoader?.CurrentStageData?.id);
            float baseline = profile != null && profile.minimumSize > 0f ? profile.minimumSize : minimumOrthographicSize;
            desiredSize = Mathf.Max(baseline, sizeForHeight, sizeForWidth);
            return true;
        }

        private Transform ResolveActiveFocusTarget()
        {
            if (target != null && target.gameObject.activeInHierarchy && !IsSuspended(target))
            {
                return target;
            }

            PlayerController2D[] players = GetCachedPlayers();
            PlayerController2D firstActive = FindFirstActive(players);
            if (firstActive == null)
            {
                return null;
            }

            // In no-respawn modes the local avatar is disabled on elimination.
            // Spectate the closest surviving teammate without replacing the saved
            // local target, so the camera automatically returns after a retry.
            Vector2 lastLocalPosition = target != null
                ? (Vector2)target.position
                : (Vector2)transform.position;
            Transform closest = firstActive.transform;
            float closestDistance = Vector2.SqrMagnitude((Vector2)closest.position - lastLocalPosition);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] == null || !players[i].gameObject.activeInHierarchy || IsSuspended(players[i].transform)
                    || players[i] == firstActive) continue;
                float distance = Vector2.SqrMagnitude((Vector2)players[i].transform.position - lastLocalPosition);
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closest = players[i].transform;
                }
            }
            return closest;
        }

        private PlayerController2D[] GetCachedPlayers()
        {
            if (cachedPlayers == null || Time.unscaledTime >= nextPlayerCacheRefreshAt)
            {
                cachedPlayers = FindObjectsByType<PlayerController2D>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                nextPlayerCacheRefreshAt = Time.unscaledTime + PlayerCacheRefreshInterval;
            }
            return cachedPlayers;
        }

        private bool IsSuspended(Transform candidate)
        {
            return stageManager != null && candidate != null && candidate.TryGetComponent(out PlayerController2D controller)
                && (stageManager.IsPlayerEliminated(controller) || stageManager.IsPlayerRespawning(controller));
        }

        private PlayerController2D FindFirstActive(PlayerController2D[] players)
        {
            if (players == null) return null;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null && players[i].gameObject.activeInHierarchy && !IsSuspended(players[i].transform))
                    return players[i];
            }
            return null;
        }

        public void SetTarget(Transform nextTarget)
        {
            target = nextTarget;
            localContext = false;
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class StageLaserRelayController : MonoBehaviour
    {
        private const string StageId = "14-1";
        private const string StateKind = "laser_relay_state";
        private const string ReflectionRequestKind = "laser_relay_reflection_request";
        private const float RoundOneSeconds = 60f;
        private const float RoundTwoSeconds = 120f;
        private const float RoundThreeSeconds = 180f;
        // Layout JSON stores world coordinates at this scale; never scale it a
        // second time when loading. Characters retain their normal world size.
        public const float SpatialScale = 1.2f;
        private const float FloorY = -6.4f * SpatialScale;
        private const float RoomHalfWidth = 18f * SpatialScale;
        private const float BoxRoomRightX = 24f * SpatialScale;
        private const float BoxRoomCeilingY = 0.4f * SpatialScale;
        private const float CeilingY = 7.4f * SpatialScale;
        private const float RayDistance = 80f * SpatialScale;
        private const float LaserGlowWidth = 0.84f;
        private const float LaserCoreWidth = 0.255f;
        private const float LaserReflectionAssistRadius = 0.42f;
        private const float GoalReceiveRadius = 1f;
        private const float BoxPreviewSeconds = 1.35f;
        private const float BoxCooldownSeconds = 0.55f;
        private const float GoalChargeSeconds = 1.2f;
        private const float BeamPointNetworkScale = 100f;

        private static readonly Vector2[] BoxSizes =
        {
            new Vector2(0.9f, 0.9f), new Vector2(1.5f, 1.5f),
            new Vector2(2.2f, 2.2f), new Vector2(1.1f, 2.7f),
            new Vector2(2.5f, 0.8f)
        };

        private enum RelayPhase { Active, RoundClear, Failed, Complete }

        [System.Serializable]
        private sealed class NetworkState
        {
            public int Sequence;
            public int Round;
            public int Attempt;
            public int Phase;
            public float Remaining;
            public int GoalMask;
            public float[] GoalCharges;
            public BeamNetworkState[] BeamPaths;
            public int PreviewIndex;
            public bool ButtonPressed;
        }

        [System.Serializable]
        private sealed class BeamNetworkState
        {
            public string PackedPoints;
            public int PointCount;
            public int ReflectionCount;
            public bool RouteValid;
            public int ReachedGoalIndex = -1;
        }

        [System.Serializable]
        private sealed class BeamReflectionRequest
        {
            public int Round;
            public int Attempt;
            public int BeamIndex;
            public int RequestSequence;
            public bool HasHit;
            public Vector2 Point;
            public Vector2 Normal;
            public Vector2 IncomingDirection;
            public Vector2 PlayerPosition;
            [System.NonSerialized]
            public string PlayerId;
            [System.NonSerialized]
            public float ReceivedAt;
        }

        private struct LocalBeamReflection
        {
            public PlayerController2D Player;
            public Vector2 Point, Normal, IncomingDirection;
        }

        private sealed class BeamState
        {
            public int Index;
            public Vector2 Origin;
            public Vector2 Direction;
            public Color PairColor;
            public GameObject Source;
            public LineRenderer Glow;
            public LineRenderer Core;
            public readonly List<SpriteRenderer> ReflectionMarks = new List<SpriteRenderer>(4);
            public readonly List<Vector3> Points = new List<Vector3>(7);
            public readonly HashSet<PlayerController2D> ReflectedPlayers = new HashSet<PlayerController2D>();
            public readonly List<LocalBeamReflection> LocalReflections = new List<LocalBeamReflection>(4);
            public Vector2[] NetworkTargetPoints;
            public int ReflectionCount;
            public bool HasNetworkPath;
            public bool RouteValid;
            public int ReachedGoalIndex = -1;
        }

        private sealed class GoalState
        {
            public int Index;
            public Vector2 Position;
            public SpriteRenderer Core;
            public SpriteRenderer Ring;
            public SpriteRenderer ChargeCore;
            public Transform RaysRoot;
            public Color PairColor;
            public float Charge;
        }

        private StageManager stageManager;
        private StageLoader stageLoader;
        private StageObjectFactory factory;
        private OnlineManager onlineManager;
        private UIManager uiManager;
        private StageCountdownPresenter countdownPresenter;
        private CameraFollow2D cameraFollow;
        private Camera gameCamera;
        private Transform arenaRoot;
        private TextMesh monitorMain;
        private TextMesh monitorSub;
        private StageBoxDropper boxDropper;
        private Collider2D boxButton;
        private Transform buttonCap;
        private Vector3 buttonCapScale;
        private SpriteRenderer buttonGlow;
        private Transform boxPreview;
        private readonly List<BeamState> beams = new List<BeamState>(3);
        private readonly List<GoalState> goals = new List<GoalState>(3);
        private readonly List<PlayerController2D> orderedPlayers = new List<PlayerController2D>(4);
        private readonly HashSet<Collider2D> relayBlockers = new HashSet<Collider2D>();
        private readonly List<Vector2> relaySpawnPositions = new List<Vector2>(4);
        private readonly List<Vector2> authoredBeamOrigins = new List<Vector2>(3);
        private readonly List<Vector2> authoredGoalPositions = new List<Vector2>(3);
        private readonly List<StageObjectData> authoredWalls = new List<StageObjectData>();
        private readonly List<StageObjectData> authoredPassThroughFloors = new List<StageObjectData>();
        private readonly List<StageObjectData> authoredJumpPads = new List<StageObjectData>();
        private readonly List<StageObjectData> authoredLifts = new List<StageObjectData>();
        private readonly Dictionary<string, BeamReflectionRequest> reflectionRequests =
            new Dictionary<string, BeamReflectionRequest>();
        private readonly Dictionary<string, float> nextLocalReflectionAt = new Dictionary<string, float>();
        private Vector2 beamSourceAnchor;
        private Vector2 beamGoalAnchor;
        private float remaining;
        private float transitionRemaining;
        private float nextBroadcastAt;
        private float nextPreviewAt;
        private float nextBoxAt;
        private float roundReadyAt;
        private int round = 1;
        private int roundAttempt;
        private int goalMask;
        private int previewIndex;
        private int sequence;
        private int receivedSequence;
        private int playerCount;
        private bool buttonPressed;
        private bool initialized;
        private bool cameraCaptured;
        private bool previousCameraFollowEnabled;
        private Vector3 previousCameraPosition;
        private float previousCameraSize;
        private RelayPhase phase;

        private bool IsOnline => stageManager != null && stageManager.IsOnlineStageActive;
        private bool HasAuthority => !IsOnline || stageManager.IsOnlineStageHost;
        private int reflectionRequestSequence;

        private void Awake()
        {
            stageManager = Object.FindFirstObjectByType<StageManager>();
            stageLoader = Object.FindFirstObjectByType<StageLoader>();
            factory = Object.FindFirstObjectByType<StageObjectFactory>();
            onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            uiManager = Object.FindFirstObjectByType<UIManager>();
            countdownPresenter = new StageCountdownPresenter(uiManager);
            cameraFollow = Object.FindFirstObjectByType<CameraFollow2D>();
            gameCamera = Camera.main;
        }

        private void OnEnable()
        {
            if (onlineManager == null) onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            if (onlineManager != null) onlineManager.GimmickDataReceived += HandleNetworkState;
        }

        private void OnDisable()
        {
            if (onlineManager != null) onlineManager.GimmickDataReceived -= HandleNetworkState;
            countdownPresenter?.Hide();
            RestoreCamera();
        }

        private void Start()
        {
            EnsureInitializedForPlay();
        }

        public void EnsureInitializedForPlay()
        {
            if (initialized) return;
            RuntimeStageEditor editor = Object.FindFirstObjectByType<RuntimeStageEditor>();
            if (editor != null && editor.IsEditing)
            {
                enabled = false;
                return;
            }
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                GameObject obsolete = transform.GetChild(i).gameObject;
                // Runtime arena rebuilding replaces the authored preview only.
                // Keep the decoration-only factory backdrop made by StageLoader.
                if (obsolete.name == "Factory Stage Backdrop")
                {
                    continue;
                }
                obsolete.SetActive(false);
                Destroy(obsolete);
            }
            initialized = true;
            CaptureCamera();
            BeginRound(1);
        }

        private void Update()
        {
            if (!initialized || stageManager == null || stageManager.CurrentStageId != StageId) return;
            ConfigureCamera();
            RefreshPlayerOrder();
            if (HasAuthority) TraceAllBeams();
            else RenderNetworkBeams();
            AnimateBeamEffects();

            float countdownRemaining = roundReadyAt - Time.unscaledTime;
            ApplyCountdownControls(countdownRemaining <= 0f);
            if (phase == RelayPhase.Failed)
            {
                countdownPresenter?.ShowGameOver();
            }
            else if (phase == RelayPhase.Active && countdownRemaining > 0f)
            {
                countdownPresenter?.Show(countdownRemaining);
                if (HasAuthority) BroadcastState();
                RefreshMonitor();
                return;
            }
            else countdownPresenter?.Hide();

            if (!HasAuthority)
            {
                if (phase == RelayPhase.Active && !LocalMultiplayerDebugMode.NoTimeLimit)
                    remaining = Mathf.Max(0f, remaining - Time.unscaledDeltaTime);
                RefreshMonitor();
                return;
            }

            switch (phase)
            {
                case RelayPhase.Active:
                    if (!LocalMultiplayerDebugMode.NoTimeLimit)
                        remaining = Mathf.Max(0f, remaining - Time.unscaledDeltaTime);
                    UpdateBoxStation();
                    UpdateGoalCharging();
                    if (AllGoalsReached()) ClearRound();
                    else if (!LocalMultiplayerDebugMode.NoTimeLimit && remaining <= 0f) FailRound();
                    break;
                case RelayPhase.RoundClear:
                    transitionRemaining -= Time.unscaledDeltaTime;
                    if (transitionRemaining <= 0f) BeginRound(round + 1);
                    break;
                case RelayPhase.Failed:
                    transitionRemaining -= Time.unscaledDeltaTime;
                    if (transitionRemaining <= 0f) BeginRound(round);
                    break;
            }
            BroadcastState();
            RefreshMonitor();
        }

        private void BeginRound(int nextRound, int synchronizedAttempt = -1)
        {
            round = Mathf.Clamp(nextRound, 1, 3);
            roundAttempt = synchronizedAttempt >= 0
                ? synchronizedAttempt
                : roundAttempt + 1;
            phase = RelayPhase.Active;
            remaining = GetRoundSeconds(round);
            transitionRemaining = 0f;
            goalMask = 0;
            roundReadyAt = Time.unscaledTime + 4f;
            previewIndex = (round - 1) % BoxSizes.Length;
            buttonPressed = false;
            reflectionRequests.Clear();
            nextLocalReflectionAt.Clear();
            nextPreviewAt = Time.unscaledTime + BoxPreviewSeconds;
            nextBoxAt = 0f;
            playerCount = ResolveRelayPlayerCount();
            Debug.Log($"[PICO LASER RELAY] Begin round={round} attempt={roundAttempt} players={playerCount} authority={HasAuthority}");
            BuildArena();
            StartCoroutine(PositionPlayersAfterBuild());
            BroadcastState(true);
            RefreshMonitor();
        }

        private static float GetRoundSeconds(int targetRound)
        {
            switch (targetRound)
            {
                case 2: return RoundTwoSeconds;
                case 3: return RoundThreeSeconds;
                default: return RoundOneSeconds;
            }
        }

        private void BuildArena()
        {
            // Dropper boxes are parented to the network sync manager online,
            // so destroying only the arena would leave them in the next try.
            boxDropper?.ClearSpawnedBoxes();
            if (arenaRoot != null)
            {
                StageGimmickSyncManager sync = GetComponentInParent<StageGimmickSyncManager>();
                foreach (AutomaticMovingPlatform lift in arenaRoot.GetComponentsInChildren<AutomaticMovingPlatform>())
                    sync?.UnregisterRuntimeObject(lift.transform);
                arenaRoot.gameObject.SetActive(false);
                Destroy(arenaRoot.gameObject);
            }
            beams.Clear();
            goals.Clear();
            orderedPlayers.Clear();
            relayBlockers.Clear();
            relaySpawnPositions.Clear();
            authoredBeamOrigins.Clear();
            authoredGoalPositions.Clear();
            authoredWalls.Clear();
            authoredPassThroughFloors.Clear();
            authoredJumpPads.Clear();
            authoredLifts.Clear();
            boxDropper = null;
            boxButton = null;
            buttonCap = null;
            buttonGlow = null;
            boxPreview = null;
            monitorMain = null;
            monitorSub = null;

            GameObject arena = new GameObject("14-3 Laser Relay Round " + round);
            arena.transform.SetParent(transform, false);
            arenaRoot = arena.transform;
            CreateRoom();
            LoadAuthoredLayout();
            CreatePlayerCountBaffles();
            CreateBeams();
            CreateBoxStation();
            CreateMonitor();
            stageLoader?.SetRuntimeSpawnPosition(new Vector2(-9f, -5.05f) * SpatialScale);
            ConfigureCamera();
        }

        private void CreateRoom()
        {
            const float wallThickness = 0.65f * SpatialScale;
            const float floorThickness = 0.8f * SpatialScale;
            const float ceilingThickness = 0.65f * SpatialScale;
            float innerWidth = RoomHalfWidth * 2f - wallThickness;
            float floorTop = FloorY + floorThickness * 0.5f;
            float ceilingY = CeilingY;
            float ceilingBottom = ceilingY - ceilingThickness * 0.5f;
            float wallHeight = ceilingBottom - floorTop;
            float wallCenterY = (ceilingBottom + floorTop) * 0.5f;
            StageEscortController.AddFilledRect(arenaRoot, "Laser Relay Room", new Vector2(0f, 0.3f * SpatialScale),
                new Vector2(RoomHalfWidth * 2f, 15f * SpatialScale), new Color(0.66f, 0.72f, 0.76f, 0.3f), -60);
            CreateSolid("Laser Relay Floor", new Vector2(0f, FloorY), new Vector2(innerWidth, floorThickness));
            float boxRoomWidth = BoxRoomRightX - RoomHalfWidth + wallThickness;
            float boxRoomCenterX = RoomHalfWidth - wallThickness * 0.5f + boxRoomWidth * 0.5f;
            StageEscortController.AddFilledRect(arenaRoot, "Box Workshop Room",
                new Vector2(boxRoomCenterX, (FloorY + BoxRoomCeilingY) * 0.5f),
                new Vector2(boxRoomWidth, BoxRoomCeilingY - FloorY),
                new Color(0.76f, 0.67f, 0.52f, 0.34f), -59);
            CreateSolid("Box Workshop Floor", new Vector2(boxRoomCenterX, FloorY),
                new Vector2(boxRoomWidth, floorThickness));
            CreateSolid("Box Workshop Ceiling", new Vector2(boxRoomCenterX, BoxRoomCeilingY),
                new Vector2(boxRoomWidth, ceilingThickness));
            float boxRoomWallHeight = BoxRoomCeilingY - ceilingThickness * 0.5f - floorTop;
            CreateSolid("Box Workshop Right Wall",
                new Vector2(BoxRoomRightX, floorTop + boxRoomWallHeight * 0.5f),
                new Vector2(wallThickness, boxRoomWallHeight));
            StageRedrawZoneFactory.CreateRuntimeFloorZone(arenaRoot,
                "14-3_runtime_redraw_zone_" + round,
                new Vector2((BoxRoomRightX - RoomHalfWidth) * 0.5f, FloorY),
                BoxRoomRightX + RoomHalfWidth - wallThickness, ceilingY - FloorY,
                floorThickness);
            CreateSolid("Laser Relay Ceiling", new Vector2(0f, ceilingY), new Vector2(innerWidth, ceilingThickness));
            CreateSolid("Laser Relay Left Wall", new Vector2(-RoomHalfWidth, wallCenterY),
                new Vector2(wallThickness, wallHeight));
            float upperRightWallBottom = BoxRoomCeilingY + ceilingThickness * 0.5f;
            float upperRightWallHeight = ceilingBottom - upperRightWallBottom;
            CreateSolid("Laser Relay Right Upper Wall",
                new Vector2(RoomHalfWidth, upperRightWallBottom + upperRightWallHeight * 0.5f),
                new Vector2(wallThickness, upperRightWallHeight));
        }

        private void CreateSolid(string name, Vector2 position, Vector2 size)
        {
            CreateSolid(name, position, size, 0f);
        }

        private void CreateSolid(string name, Vector2 position, Vector2 size, float rotation)
        {
            GameObject solid = new GameObject(name);
            solid.transform.SetParent(arenaRoot, false);
            solid.transform.position = position;
            solid.transform.rotation = Quaternion.Euler(0f, 0f, rotation);
            solid.layer = 6;
            solid.tag = "Ground";
            BoxCollider2D collider = solid.AddComponent<BoxCollider2D>();
            collider.size = size;
            relayBlockers.Add(collider);
            StageObjectFactory.AddFactorySteelPanelVisual(
                solid.transform,
                size,
                "14-3-" + name,
                3);
        }

        private int ResolveRelayPlayerCount()
        {
            int count = stageManager != null ? stageManager.GetInkBudgetPlayerCount() : 1;
            PlayerController2D[] activePlayers = Object.FindObjectsByType<PlayerController2D>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            count = Mathf.Max(count, activePlayers.Length);
            OnlinePlayerInfo[] lobbyPlayers = onlineManager?.CurrentLobby?.Players;
            if (lobbyPlayers != null)
            {
                int lobbyCount = 0;
                for (int i = 0; i < lobbyPlayers.Length; i++)
                    if (lobbyPlayers[i] != null && !string.IsNullOrEmpty(lobbyPlayers[i].PlayerId))
                        lobbyCount++;
                count = Mathf.Max(count, lobbyCount);
            }
            return Mathf.Clamp(count, 1, 4);
        }

        private void CreatePlayerCountBaffles()
        {
            if (relaySpawnPositions.Count > 0
                && authoredBeamOrigins.Count >= round && authoredGoalPositions.Count >= round)
            {
                for (int i = 0; i < authoredWalls.Count; i++)
                {
                    StageObjectData wall = authoredWalls[i];
                    CreateSolid("Authored Relay Wall " + (i + 1), wall.position, wall.size, wall.rotation);
                }
                for (int i = 0; i < authoredPassThroughFloors.Count; i++)
                {
                    // Player-only floors are gameplay platforms, but never
                    // laser blockers.
                    factory?.Create(authoredPassThroughFloors[i], arenaRoot);
                }
                for (int i = 0; i < authoredJumpPads.Count; i++)
                {
                    // Keep the editor-authored gimmick type and action strength.
                    // It is a physical jump pad, but intentionally not a laser blocker.
                    CreateRelayJumpPad(authoredJumpPads[i]);
                }
                for (int i = 0; i < authoredLifts.Count; i++) CreateRelayLift(authoredLifts[i]);
                beamSourceAnchor = authoredBeamOrigins[0];
                beamGoalAnchor = authoredGoalPositions[0];
                return;
            }

            // Round two mirrors the route. The other rounds retain the same
            // readable maze while increasing the number of simultaneous beams.
            float mirror = round == 2 ? -1f : 1f;
            beamSourceAnchor = MirrorX(new Vector2(-17.35f, -5.18f), mirror);

            if (playerCount == 1)
            {
                // One player stands on the main floor. The ceiling stem blocks
                // only the emitter-to-bulb shortcut; emitter -> player -> bulb
                // remains a clear, single-reflection route below its tip.
                CreateCeilingStem("Single Relay Ceiling Blocker", 0.15f, 1.2f, mirror);
                relaySpawnPositions.Add(MirrorX(new Vector2(-3.2f, -5.05f), mirror));
                beamGoalAnchor = MirrorX(new Vector2(10.4f, 5.82f), mirror);
            }
            else if (playerCount == 2)
            {
                CreateHookedShelf("Two Relay Lower Maze", false, -2.55f, -2.1f, -1f, mirror);
                CreateHookedShelf("Two Relay Upper Maze", false, 2.7f, -3.8f, -1f, mirror);
                relaySpawnPositions.Add(MirrorX(new Vector2(7.2f, -5.05f), mirror));
                relaySpawnPositions.Add(MirrorX(new Vector2(-2.75f, -1.3f), mirror));
                beamGoalAnchor = MirrorX(new Vector2(10.2f, 5.82f), mirror);
            }
            else if (playerCount == 3)
            {
                CreateHookedShelf("Three Relay Lower Maze", false, -2.7f, -2f, -1f, mirror);
                CreateHookedShelf("Three Relay Middle Maze", true, 0.75f, 2.15f, -1f, mirror);
                CreateHookedShelf("Three Relay Upper Maze", true, 4.35f, 3.6f, -1f, mirror);
                relaySpawnPositions.Add(MirrorX(new Vector2(7.3f, -5.05f), mirror));
                relaySpawnPositions.Add(MirrorX(new Vector2(-2.7f, -1.45f), mirror));
                relaySpawnPositions.Add(MirrorX(new Vector2(2.85f, 2.05f), mirror));
                beamGoalAnchor = MirrorX(new Vector2(-10.2f, 5.82f), mirror);
            }
            else
            {
                // Four distinct turning chambers, matching the player's sketch:
                // floor -> lower-left tip -> middle-right tip -> upper-left tip.
                CreateHookedShelf("Four Relay Lower Left Room", false, -3.35f, -1.8f, -1f, mirror);
                CreateHookedShelf("Four Relay Middle Right Room", true, -0.65f, 2.15f, -1f, mirror);
                CreateHookedShelf("Four Relay Upper Left Room", false, 2.05f, -2.15f, -1f, mirror);
                CreateHookedShelf("Four Relay Goal Room", true, 4.72f, 3.25f, -1f, mirror);
                CreateCeilingStem("Four Relay Ceiling Spine", 0.35f, 2.15f, mirror);
                relaySpawnPositions.Add(MirrorX(new Vector2(7.4f, -5.05f), mirror));
                relaySpawnPositions.Add(MirrorX(new Vector2(-2.55f, -2.12f), mirror));
                relaySpawnPositions.Add(MirrorX(new Vector2(2.85f, 0.58f), mirror));
                relaySpawnPositions.Add(MirrorX(new Vector2(-2.85f, 3.28f), mirror));
                beamGoalAnchor = MirrorX(new Vector2(-10.5f, 5.82f), mirror);
            }
        }

        private void CreateHookedShelf(
            string name, bool fromRight, float y, float innerTipX,
            float hookDirection, float mirror)
        {
            fromRight = mirror < 0f ? !fromRight : fromRight;
            innerTipX *= mirror;
            const float innerSide = 17.675f;
            float sideX = fromRight ? innerSide : -innerSide;
            float length = Mathf.Abs(sideX - innerTipX);
            float centerX = (sideX + innerTipX) * 0.5f;
            const float thickness = 0.72f;
            CreateSolid(name + " Shelf", new Vector2(centerX, y), new Vector2(length, thickness));

            const float hookHeight = 1.45f;
            float hookY = y + hookDirection * (hookHeight * 0.5f - thickness * 0.25f);
            CreateSolid(name + " Inner Hook", new Vector2(innerTipX, hookY),
                new Vector2(0.72f, hookHeight));
        }

        private void CreateCeilingStem(string name, float x, float bottomY, float mirror)
        {
            const float ceilingBottom = 7.075f;
            float height = Mathf.Max(0.5f, ceilingBottom - bottomY);
            CreateSolid(name, new Vector2(x * mirror, bottomY + height * 0.5f),
                new Vector2(0.82f, height));
        }

        private static Vector2 MirrorX(Vector2 point, float mirror)
        {
            point.x *= mirror;
            return point;
        }

        public static string GetEditorLayoutPrefix(int players, int targetRound)
        {
            return $"14-3-layout-p{Mathf.Clamp(players, 1, 4)}-r{Mathf.Clamp(targetRound, 1, 3)}-";
        }

        public static List<StageObjectData> CreateEditorLayoutDefaults(int players, int targetRound)
        {
            players = Mathf.Clamp(players, 1, 4);
            targetRound = Mathf.Clamp(targetRound, 1, 3);
            string prefix = GetEditorLayoutPrefix(players, targetRound);
            float mirror = targetRound == 2 ? -1f : 1f;
            List<StageObjectData> result = new List<StageObjectData>();
            List<Vector2> spawns = new List<Vector2>(4);
            Vector2 baseGoal;

            void Add(string kind, int index, StageObjectType type, Vector2 position, Vector2 size, float rotation = 0f)
            {
                result.Add(new StageObjectData
                {
                    objectId = $"{prefix}{kind}-{index:00}", type = type,
                    position = position * SpatialScale, size = size * SpatialScale,
                    rotation = rotation, keepSeparate = true
                });
            }

            void Shelf(bool fromRight, float y, float innerTipX, float hookDirection)
            {
                fromRight = mirror < 0f ? !fromRight : fromRight;
                innerTipX *= mirror;
                const float innerSide = 17.675f;
                float sideX = fromRight ? innerSide : -innerSide;
                float length = Mathf.Abs(sideX - innerTipX);
                float centerX = (sideX + innerTipX) * 0.5f;
                int index = result.FindAll(item => item.objectId.Contains("-wall-")).Count + 1;
                Add("wall", index, StageObjectType.Wall, new Vector2(centerX, y), new Vector2(length, 0.72f));
                float hookY = y + hookDirection * (1.45f * 0.5f - 0.72f * 0.25f);
                Add("wall", index + 1, StageObjectType.Wall, new Vector2(innerTipX, hookY), new Vector2(0.72f, 1.45f));
            }

            void Stem(float x, float bottomY)
            {
                const float ceilingBottom = 7.075f;
                float height = Mathf.Max(0.5f, ceilingBottom - bottomY);
                int index = result.FindAll(item => item.objectId.Contains("-wall-")).Count + 1;
                Add("wall", index, StageObjectType.Wall,
                    new Vector2(x * mirror, bottomY + height * 0.5f), new Vector2(0.82f, height));
            }

            if (players == 1)
            {
                Stem(0.15f, 1.2f);
                spawns.Add(MirrorX(new Vector2(-3.2f, -5.05f), mirror));
                baseGoal = MirrorX(new Vector2(10.4f, 5.82f), mirror);
            }
            else if (players == 2)
            {
                Shelf(false, -2.55f, -2.1f, -1f);
                Shelf(false, 2.7f, -3.8f, -1f);
                spawns.Add(MirrorX(new Vector2(7.2f, -5.05f), mirror));
                spawns.Add(MirrorX(new Vector2(-2.75f, -1.3f), mirror));
                baseGoal = MirrorX(new Vector2(10.2f, 5.82f), mirror);
            }
            else if (players == 3)
            {
                Shelf(false, -2.7f, -2f, -1f);
                Shelf(true, 0.75f, 2.15f, -1f);
                Shelf(true, 4.35f, 3.6f, -1f);
                spawns.Add(MirrorX(new Vector2(7.3f, -5.05f), mirror));
                spawns.Add(MirrorX(new Vector2(-2.7f, -1.45f), mirror));
                spawns.Add(MirrorX(new Vector2(2.85f, 2.05f), mirror));
                baseGoal = MirrorX(new Vector2(-10.2f, 5.82f), mirror);
            }
            else
            {
                Shelf(false, -3.35f, -1.8f, -1f);
                Shelf(true, -0.65f, 2.15f, -1f);
                Shelf(false, 2.05f, -2.15f, -1f);
                Shelf(true, 4.72f, 3.25f, -1f);
                Stem(0.35f, 2.15f);
                spawns.Add(MirrorX(new Vector2(7.4f, -5.05f), mirror));
                spawns.Add(MirrorX(new Vector2(-2.55f, -2.12f), mirror));
                spawns.Add(MirrorX(new Vector2(2.85f, 0.58f), mirror));
                spawns.Add(MirrorX(new Vector2(-2.85f, 3.28f), mirror));
                baseGoal = MirrorX(new Vector2(-10.5f, 5.82f), mirror);
            }

            // Separate edge locations make rounds two and three visually distinct;
            // these are editable anchors, not a tightly packed parallel bundle.
            Vector2[] sourceSeeds =
            {
                MirrorX(new Vector2(-17.35f, -5.18f), mirror),
                MirrorX(new Vector2(-17.35f, 0.15f), mirror),
                MirrorX(new Vector2(-12.6f, 6.65f), mirror)
            };
            Vector2[] goalSeeds =
            {
                baseGoal,
                MirrorX(new Vector2(15.4f, 2.75f), mirror),
                MirrorX(new Vector2(7.4f, -3.9f), mirror)
            };
            for (int i = 0; i < targetRound; i++)
            {
                Vector2 sourceAim = spawns.Count > 0 ? spawns[0] - sourceSeeds[i] : Vector2.right;
                float sourceRotation = Mathf.Atan2(sourceAim.y, sourceAim.x) * Mathf.Rad2Deg;
                Add("source", i + 1, StageObjectType.BackgroundArrow, sourceSeeds[i],
                    new Vector2(2.7f, 1.8f), sourceRotation);
                Add("goal", i + 1, StageObjectType.BackgroundLightBulb, goalSeeds[i], new Vector2(1.35f, 2.05f));
            }
            for (int i = 0; i < spawns.Count; i++)
                Add("player", i + 1, StageObjectType.BackgroundStickFigure, spawns[i], new Vector2(0.9f, 1.8f));
            return result;
        }

        private void LoadAuthoredLayout()
        {
            StageObjectData[] data = stageLoader != null ? stageLoader.CurrentStageData?.objects : null;
            string prefix = GetEditorLayoutPrefix(playerCount, round);
            List<StageObjectData> matching = new List<StageObjectData>();
            for (int i = 0; data != null && i < data.Length; i++)
                if (data[i] != null && !string.IsNullOrEmpty(data[i].objectId)
                    && data[i].objectId.StartsWith(prefix, System.StringComparison.Ordinal))
                    matching.Add(data[i]);
            if (matching.Count == 0)
                matching.AddRange(CreateEditorLayoutDefaults(playerCount, round));
            matching.Sort((a, b) => string.CompareOrdinal(a.objectId, b.objectId));
            for (int i = 0; i < matching.Count; i++)
            {
                StageObjectData item = matching[i];
                // Older editor saves named custom jump pads "wall" because the
                // relay layout originally only understood walls. The serialized
                // type is authoritative, so restore the real gimmick from it.
                if (item.type == StageObjectType.MovingOneWayPlatform
                    || item.type == StageObjectType.MovingPlatform) authoredLifts.Add(item);
                else if (item.type == StageObjectType.JumpPad) authoredJumpPads.Add(item);
                else if (item.objectId.Contains("-wall-")) authoredWalls.Add(item);
                else if (item.objectId.Contains("-passfloor-")) authoredPassThroughFloors.Add(item);
                else if (item.objectId.Contains("-source-")) authoredBeamOrigins.Add(item.position);
                else if (item.objectId.Contains("-goal-")) authoredGoalPositions.Add(item.position);
                else if (item.objectId.Contains("-player-")) relaySpawnPositions.Add(item.position);
            }
        }

        private void CreateRelayLift(StageObjectData data)
        {
            GameObject platform = factory?.Create(data, arenaRoot);
            if (platform == null) return;
            AutomaticMovingPlatform movement = platform.AddComponent<AutomaticMovingPlatform>();
            movement.Configure(platform.GetComponent<Rigidbody2D>(), data.actionStrength,
                data.movementAngle, data.movementSpeed > 0f ? data.movementSpeed : 2.4f);
            // Runtime round objects are created after the initial stage scan.
            // Register both their collider-bearing body and host-driven motion.
            GetComponentInParent<StageGimmickSyncManager>()?.RegisterRuntimeObject(platform.transform);
        }

        private void CreateRelayJumpPad(StageObjectData data)
        {
            GameObject obj = factory?.Create(data, arenaRoot);
            JumpPad pad = obj != null ? obj.GetComponentInChildren<JumpPad>() : null;
            if (pad == null) return;
            pad.ConfigureCeilingLimit(CeilingY - 0.325f * SpatialScale, 0.05f);
            if (!data.objectId.Contains("-jumppad-access-")) return;
            // Aim at the authored landing tier, so editing its height also
            // updates the launch. Target-height launch works for every species.
            float landingY = data.position.y;
            foreach (StageObjectData floor in authoredPassThroughFloors)
            {
                float horizontalGap = Mathf.Max(0f,
                    Mathf.Abs(floor.position.x - data.position.x) - floor.size.x * 0.5f);
                if (horizontalGap <= 2f * SpatialScale)
                    landingY = Mathf.Max(landingY, floor.position.y + floor.size.y * 0.5f);
            }
            pad.ConfigureTargetHeight(Mathf.Max(1f, landingY - data.position.y + 0.7f));
        }

        private void CreateBeams()
        {
            Color[] colors =
            {
                new Color(1f, 0.18f, 0.08f), new Color(0.12f, 0.62f, 1f), new Color(0.72f, 0.22f, 1f)
            };

            int beamCount = round;
            Vector2[] origins = new Vector2[beamCount];
            Vector2[] directions = new Vector2[beamCount];
            Vector2[] goalPositions = new Vector2[beamCount];
            Vector2 firstRelay = relaySpawnPositions.Count > 0
                ? relaySpawnPositions[0]
                : Vector2.zero;
            Vector2 sourceDirection = (firstRelay - beamSourceAnchor).normalized;
            Vector2 sourcePerpendicular = new Vector2(-sourceDirection.y, sourceDirection.x);
            Vector2 finalRelay = relaySpawnPositions.Count > 0
                ? relaySpawnPositions[relaySpawnPositions.Count - 1]
                : Vector2.zero;
            Vector2 goalDirection = (beamGoalAnchor - finalRelay).normalized;
            Vector2 goalPerpendicular = new Vector2(-goalDirection.y, goalDirection.x);

            for (int i = 0; i < beamCount; i++)
            {
                float centered = i - (beamCount - 1) * 0.5f;
                origins[i] = authoredBeamOrigins.Count >= beamCount
                    ? authoredBeamOrigins[i]
                    : beamSourceAnchor + sourcePerpendicular * (centered * 0.32f);
                directions[i] = authoredBeamOrigins.Count >= beamCount
                    ? (firstRelay - origins[i]).normalized
                    : (firstRelay + sourcePerpendicular * (centered * 0.24f) - origins[i]).normalized;
                goalPositions[i] = authoredGoalPositions.Count >= beamCount
                    ? authoredGoalPositions[i]
                    : beamGoalAnchor + goalPerpendicular * (centered * 1.15f);
            }

            for (int i = 0; i < origins.Length; i++)
            {
                BeamState beam = new BeamState
                {
                    Index = i,
                    Origin = origins[i],
                    Direction = directions[i].normalized,
                    PairColor = colors[i]
                };
                CreateSource(beam, colors[i]);
                CreateBeamRenderers(beam, colors[i]);
                beams.Add(beam);
            }
            for (int i = 0; i < goalPositions.Length; i++) CreateGoal(goalPositions[i], i, colors[i]);
        }

        private void CreateSource(BeamState beam, Color color)
        {
            GameObject source = new GameObject("Laser Source " + (beam.Index + 1));
            source.transform.SetParent(arenaRoot, false);
            float artScale = round == 1 ? 1f : round == 2 ? 0.84f : 0.7f;
            source.transform.position = beam.Origin - beam.Direction * (1.05f * artScale);
            source.transform.rotation = Quaternion.Euler(0f, 0f,
                Mathf.Atan2(beam.Direction.y, beam.Direction.x) * Mathf.Rad2Deg);
            beam.Source = source;

            if (!StageGun.TryCreateResourceSprite(source.transform,
                    "StageObjects/NicoDraw/laser-relay-emitter", "Colored Pencil Laser Emitter",
                    new Vector2(2.7f, 1.8f) * artScale, 27))
            {
                StageEscortController.AddFilledRect(source.transform, "Emitter Fallback",
                    Vector2.zero, new Vector2(2.2f, 1.05f) * artScale, color, 27);
                StageEscortController.AddBoxOutline(source.transform, Vector2.zero,
                    new Vector2(2.2f, 1.05f) * artScale, new Color(0.1f, 0.12f, 0.13f), 28);
            }

            // A broad crayon swatch makes the emitter's pairing readable even
            // before following the beam across the room.
            StageEscortController.AddFilledRect(source.transform, "Emitter Pair Color",
                new Vector2(-0.3f, 0.02f) * artScale,
                new Vector2(0.86f, 0.24f) * artScale,
                new Color(color.r, color.g, color.b, 0.78f), 30);

            GameObject lens = new GameObject("Emitter Lens");
            lens.transform.SetParent(source.transform, false);
            lens.transform.localPosition = new Vector3(1.14f * artScale, 0f, 0f);
            lens.transform.localScale = new Vector3(0.22f, 0.5f, 1f) * artScale;
            SpriteRenderer lensRenderer = lens.AddComponent<SpriteRenderer>();
            lensRenderer.sprite = DoodleRuntimeAssets.CircleSprite;
            lensRenderer.color = new Color(color.r, color.g, color.b, 0.98f);
            lensRenderer.sortingOrder = 29;
            for (int i = 0; i < 3; i++)
            {
                GameObject glow = new GameObject("Emitter Glow");
                glow.transform.SetParent(source.transform, false);
                glow.transform.localPosition = new Vector3(1.14f * artScale, 0f, 0f);
                glow.transform.localScale = Vector3.one * (0.42f + i * 0.2f) * artScale;
                SpriteRenderer halo = glow.AddComponent<SpriteRenderer>();
                halo.sprite = DoodleRuntimeAssets.CircleSprite;
                halo.color = new Color(color.r, color.g, color.b, 0.24f - i * 0.055f);
                halo.sortingOrder = 22 - i;
            }
        }

        private void CreateGoal(Vector2 position, int index, Color color)
        {
            GameObject goal = new GameObject("Laser Bulb Goal " + (index + 1));
            goal.transform.SetParent(arenaRoot, false);
            goal.transform.position = position;
            GoalState state = new GoalState
                { Index = index, Position = position, PairColor = color, Charge = 0f };

            GameObject ringObject = new GameObject("Bulb Glow");
            ringObject.transform.SetParent(goal.transform, false);
            ringObject.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            ringObject.transform.localScale = new Vector3(1.72f, 1.9f, 1f);
            state.Ring = ringObject.AddComponent<SpriteRenderer>();
            state.Ring.sprite = DoodleRuntimeAssets.CircleSprite;
            state.Ring.color = new Color(color.r, color.g, color.b, 0.22f);
            state.Ring.sortingOrder = 18;

            GameObject coreObject = new GameObject("Bulb Warm Glass");
            coreObject.transform.SetParent(goal.transform, false);
            coreObject.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            coreObject.transform.localScale = new Vector3(1.05f, 1.15f, 1f);
            state.Core = coreObject.AddComponent<SpriteRenderer>();
            state.Core.sprite = DoodleRuntimeAssets.CircleSprite;
            state.Core.color = new Color(color.r, color.g, color.b, 0.24f);
            state.Core.sortingOrder = 20;

            if (!StageGun.TryCreateResourceSprite(goal.transform,
                    "StageObjects/NicoDraw/laser-relay-bulb", "Colored Pencil Bulb",
                    new Vector2(1.35f, 2.05f), 22))
            {
                StageEscortController.AddBoxOutline(goal.transform, Vector2.zero,
                    new Vector2(1.05f, 1.65f), new Color(0.12f, 0.16f, 0.16f), 22);
            }

            GameObject chargeObject = new GameObject("Bulb Charge");
            chargeObject.transform.SetParent(goal.transform, false);
            chargeObject.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            chargeObject.transform.localScale = Vector3.one * 0.35f;
            state.ChargeCore = chargeObject.AddComponent<SpriteRenderer>();
            state.ChargeCore.sprite = DoodleRuntimeAssets.CircleSprite;
            state.ChargeCore.color = new Color(color.r, color.g, color.b, 0.48f);
            state.ChargeCore.sortingOrder = 23;

            GameObject pairMarker = new GameObject("Bulb Pair Marker");
            pairMarker.transform.SetParent(goal.transform, false);
            pairMarker.transform.localPosition = new Vector3(0f, -0.72f, 0f);
            pairMarker.transform.localScale = new Vector3(0.72f, 0.22f, 1f);
            SpriteRenderer pairRenderer = pairMarker.AddComponent<SpriteRenderer>();
            pairRenderer.sprite = DoodleRuntimeAssets.CircleSprite;
            pairRenderer.color = new Color(color.r, color.g, color.b, 0.88f);
            pairRenderer.sortingOrder = 24;

            state.RaysRoot = new GameObject("Bulb Light Rays").transform;
            state.RaysRoot.SetParent(goal.transform, false);
            for (int ray = 0; ray < 8; ray++)
            {
                float angle = ray * Mathf.PI * 0.25f;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                StageEscortController.AddLine(state.RaysRoot, direction * 0.82f,
                    direction * 1.15f, 0.055f, new Color(color.r, color.g, color.b, 0.72f), 19);
            }
            state.RaysRoot.gameObject.SetActive(false);
            goals.Add(state);
        }

        private void CreateBeamRenderers(BeamState beam, Color color)
        {
            GameObject root = new GameObject("Continuous Safe Laser " + (beam.Index + 1));
            root.transform.SetParent(arenaRoot, false);
            beam.Glow = CreateLaserLine(root.transform, "Laser Glow", LaserGlowWidth,
                new Color(color.r, color.g, color.b, 0.22f), 16);
            beam.Core = CreateLaserLine(root.transform, "Laser Core", LaserCoreWidth,
                new Color(color.r, color.g, color.b, 0.98f), 17);
            for (int i = 0; i < 4; i++)
            {
                GameObject mark = new GameObject("Reflection Flash " + i);
                mark.transform.SetParent(root.transform, false);
                SpriteRenderer renderer = mark.AddComponent<SpriteRenderer>();
                renderer.sprite = DoodleRuntimeAssets.CircleSprite;
                renderer.color = new Color(color.r, color.g, color.b, 0.7f);
                renderer.sortingOrder = 19;
                mark.SetActive(false);
                beam.ReflectionMarks.Add(renderer);
            }
        }

        private static LineRenderer CreateLaserLine(
            Transform parent, string name, float width, Color color, int order)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            LineRenderer line = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = width;
            line.endWidth = width;
            line.numCapVertices = 5;
            line.numCornerVertices = 5;
            line.sharedMaterial = DoodleRuntimeAssets.LineMaterial;
            line.startColor = color;
            line.endColor = color;
            line.sortingOrder = order;
            return line;
        }

        private void TraceAllBeams()
        {
            // Body animation and remote-player interpolation both move child
            // colliders during Update. Resolve them before tracing either the
            // authoritative host path or the participant's immediate visual path.
            Physics2D.SyncTransforms();
            for (int i = 0; i < beams.Count; i++) TraceBeam(beams[i]);
        }

        private void TraceBeam(BeamState beam)
        {
            beam.Points.Clear();
            beam.Points.Add(beam.Origin);
            beam.ReflectionCount = 0;
            beam.RouteValid = true;
            beam.ReachedGoalIndex = -1;
            beam.ReflectedPlayers.Clear();
            beam.LocalReflections.Clear();
            HashSet<string> usedReportedReflections = new HashSet<string>();
            Vector2 origin = beam.Origin;
            Vector2 direction = beam.Direction.normalized;
            PlayerController2D lastPlayer = null;
            float remainingDistance = RayDistance;
            int markCount = 0;
            int reflectionCount = 0;

            while (remainingDistance > 0.1f && reflectionCount < 12)
            {
                TryFindNearestPlayerHit(beam.Index, origin, direction, remainingDistance, lastPlayer,
                    out RaycastHit2D playerHit, out PlayerController2D hitPlayer);
                TryFindNearestBlockerHit(origin, direction, remainingDistance, out RaycastHit2D blockerHit);
                GoalState pairedGoal = goals[beam.Index];
                bool goalHit = TryRayCircle(origin, direction, pairedGoal.Position, GoalReceiveRadius,
                    remainingDistance, out float goalDistance);
                float playerDistance = hitPlayer != null ? playerHit.distance : float.PositiveInfinity;
                float blockerDistance = blockerHit.collider != null
                    ? blockerHit.distance : float.PositiveInfinity;
                Vector2 playerPoint = hitPlayer != null ? playerHit.point : Vector2.zero;
                Vector2 playerNormal = hitPlayer != null ? playerHit.normal : Vector2.zero;
                if (HasAuthority && TryGetReportedPlayerHit(beam.Index, origin, direction, remainingDistance,
                    lastPlayer, usedReportedReflections, out string claimKey,
                    out BeamReflectionRequest claim, out PlayerController2D claimPlayer,
                    out float claimDistance) && claimDistance < playerDistance)
                {
                    hitPlayer = claimPlayer;
                    playerDistance = claimDistance;
                    playerPoint = claim.Point;
                    playerNormal = claim.Normal;
                    usedReportedReflections.Add(claimKey);
                }

                if (goalHit && goalDistance < playerDistance && goalDistance < blockerDistance)
                {
                    Vector2 point = origin + direction * goalDistance;
                    beam.Points.Add(point);
                    beam.RouteValid = true;
                    beam.ReachedGoalIndex = pairedGoal.Index;
                    break;
                }

                if (blockerDistance < playerDistance)
                {
                    beam.Points.Add(blockerHit.point);
                    beam.RouteValid = false;
                    break;
                }

                if (hitPlayer == null)
                {
                    beam.Points.Add(origin + direction * remainingDistance);
                    beam.RouteValid = false;
                    break;
                }

                beam.Points.Add(playerPoint);
                beam.ReflectedPlayers.Add(hitPlayer);
                reflectionCount++;
                beam.ReflectionCount = reflectionCount;

                if (markCount < beam.ReflectionMarks.Count)
                {
                    SpriteRenderer mark = beam.ReflectionMarks[markCount++];
                    mark.transform.position = playerPoint;
                    mark.gameObject.SetActive(true);
                }
                Vector2 normal = playerNormal.sqrMagnitude > 0.2f
                    ? playerNormal.normalized
                    : -direction;
                beam.LocalReflections.Add(new LocalBeamReflection
                {
                    Player = hitPlayer, Point = playerPoint, Normal = normal, IncomingDirection = direction
                });
                direction = Vector2.Reflect(direction, normal).normalized;
                remainingDistance -= Mathf.Max(0.05f, playerDistance);
                origin = playerPoint + direction * 0.12f;
                lastPlayer = hitPlayer;
            }

            for (int i = markCount; i < beam.ReflectionMarks.Count; i++)
                beam.ReflectionMarks[i].gameObject.SetActive(false);
            ApplyBeamLine(beam);
        }

        private void RenderNetworkBeams()
        {
            // Draw from the same current colliders the participant sees, using
            // the host's tracing algorithm. Waiting for a 10 Hz snapshot and
            // interpolating it adds a round trip to every local aiming change.
            // Only the host updates goal charge / round completion in Update.
            TraceAllBeams();
            for (int i = 0; i < beams.Count; i++) TryReportLocalReflection(beams[i]);
        }

        private void TryReportLocalReflection(BeamState beam)
        {
            if (HasAuthority || phase != RelayPhase.Active || onlineManager == null
                || beam == null) return;
            IReadOnlyList<PlayerController2D> localPlayers = stageManager.LocalPlayers;
            for (int localIndex = 0; localIndex < localPlayers.Count; localIndex++)
            {
                PlayerController2D local = localPlayers[localIndex];
                if (local == null) continue;
                string gamePlayerId = stageManager.GetOnlinePlayerId(local);
                string sendKey = beam.Index + ":" + gamePlayerId;
                if (nextLocalReflectionAt.TryGetValue(sendKey, out float nextAt)
                    && Time.unscaledTime < nextAt) continue;

                bool hasHit = false;
                Vector2 hitPoint = Vector2.zero;
                Vector2 hitNormal = Vector2.zero;
                Vector2 incomingDirection = beam.Direction.normalized;
                // Report exactly the contact used for this frame's picture.
                // Recasting the stale host polyline can claim a contact that is
                // already occluded, or miss a newly moved local reflector.
                for (int index = 0; index < beam.LocalReflections.Count; index++)
                {
                    LocalBeamReflection reflection = beam.LocalReflections[index];
                    if (reflection.Player != local) continue;
                    hasHit = true;
                    hitPoint = reflection.Point;
                    hitNormal = reflection.Normal;
                    incomingDirection = reflection.IncomingDirection;
                    break;
                }
                nextLocalReflectionAt[sendKey] = Time.unscaledTime + 0.12f;
                onlineManager.SendGimmickData(new OnlineGimmickData
                {
                    ObjectId = StageId,
                    Kind = ReflectionRequestKind,
                    PlayerId = gamePlayerId,
                    Json = JsonUtility.ToJson(new BeamReflectionRequest
                    {
                        Round = round,
                        Attempt = roundAttempt,
                        BeamIndex = beam.Index,
                        RequestSequence = ++reflectionRequestSequence,
                        HasHit = hasHit,
                        Point = hitPoint,
                        Normal = hitNormal,
                        IncomingDirection = incomingDirection,
                        PlayerPosition = local.transform.position
                    })
                });
            }
        }

        private bool TryGetReportedPlayerHit(
            int beamIndex, Vector2 origin, Vector2 direction, float maximumDistance,
            PlayerController2D lastPlayer, HashSet<string> used,
            out string selectedKey, out BeamReflectionRequest selected,
            out PlayerController2D selectedPlayer, out float selectedDistance)
        {
            selectedKey = null;
            selected = null;
            selectedPlayer = null;
            selectedDistance = float.PositiveInfinity;
            foreach (KeyValuePair<string, BeamReflectionRequest> pair in reflectionRequests)
            {
                BeamReflectionRequest request = pair.Value;
                if (request == null || !request.HasHit || request.BeamIndex != beamIndex || request.Round != round
                    || request.Attempt != roundAttempt || Time.unscaledTime - request.ReceivedAt > 0.35f
                    || used.Contains(pair.Key)
                    || Vector2.Dot(direction, request.IncomingDirection.normalized) < 0.7f) continue;
                PlayerController2D player = stageManager.GetOnlinePlayerController(request.PlayerId);
                if (player == null || player == lastPlayer) continue;
                Vector2 offset = request.Point - origin;
                float along = Vector2.Dot(offset, direction);
                float sideways = Mathf.Abs(direction.x * offset.y - direction.y * offset.x);
                if (along < 0.02f || along > maximumDistance || sideways > LaserReflectionAssistRadius + 0.65f)
                    continue;
                if (along >= selectedDistance) continue;
                selectedKey = pair.Key;
                selected = request;
                selectedPlayer = player;
                selectedDistance = along;
            }
            return selected != null;
        }

        private bool TryFindNearestPlayerHit(
            int beamIndex, Vector2 origin, Vector2 direction, float distance, PlayerController2D lastPlayer,
            out RaycastHit2D chosen, out PlayerController2D player)
        {
            chosen = default;
            player = null;
            // The visible beam is deliberately broad in 14-3. Use the same
            // radius for reflection so a line grazing a drawn body still hits
            // instead of requiring pixel-perfect aiming at its collider.
            RaycastHit2D[] hits = Physics2D.CircleCastAll(
                origin, LaserReflectionAssistRadius, direction, distance);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D collider = hits[i].collider;
                if (collider == null || collider.isTrigger) continue;
                PlayerController2D candidate = collider.GetComponentInParent<PlayerController2D>();
                if (candidate == null || candidate == lastPlayer) continue;
                string playerId = stageManager != null ? stageManager.GetOnlinePlayerId(candidate) : null;
                string reportKey = beamIndex + ":" + playerId;
                if (HasAuthority && !string.IsNullOrEmpty(playerId)
                    && reflectionRequests.TryGetValue(reportKey, out BeamReflectionRequest report)
                    && report != null && report.Round == round && report.Attempt == roundAttempt
                    && Time.unscaledTime - report.ReceivedAt <= 0.35f) continue;
                chosen = hits[i];
                player = candidate;
                return true;
            }
            return false;
        }

        private bool TryFindNearestBlockerHit(
            Vector2 origin, Vector2 direction, float distance, out RaycastHit2D chosen)
        {
            chosen = default;
            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, direction, distance);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D collider = hits[i].collider;
                if (collider == null || collider.isTrigger || !relayBlockers.Contains(collider)) continue;
                chosen = hits[i];
                return true;
            }
            return false;
        }

        private static bool TryRayCircle(
            Vector2 origin, Vector2 direction, Vector2 center, float radius, float maxDistance,
            out float distance)
        {
            Vector2 offset = center - origin;
            float projection = Vector2.Dot(offset, direction);
            float perpendicularSquared = offset.sqrMagnitude - projection * projection;
            float radiusSquared = radius * radius;
            if (projection < 0f || perpendicularSquared > radiusSquared)
            {
                distance = 0f;
                return false;
            }
            distance = projection - Mathf.Sqrt(Mathf.Max(0f, radiusSquared - perpendicularSquared));
            return distance >= 0f && distance <= maxDistance;
        }

        private void ApplyBeamLine(BeamState beam)
        {
            int count = Mathf.Max(2, beam.Points.Count);
            beam.Glow.positionCount = count;
            beam.Core.positionCount = count;
            for (int i = 0; i < count; i++)
            {
                Vector3 point = i < beam.Points.Count ? beam.Points[i] : beam.Points[beam.Points.Count - 1];
                beam.Glow.SetPosition(i, point);
                beam.Core.SetPosition(i, point);
            }
            bool reached = beam.ReachedGoalIndex >= 0;
            bool latched = (goalMask & (1 << beam.Index)) != 0;
            float glowAlpha = reached || latched ? 0.58f : beam.RouteValid ? 0.38f : 0.22f;
            Color glowColor = new Color(
                beam.PairColor.r, beam.PairColor.g, beam.PairColor.b, glowAlpha);
            beam.Glow.startColor = glowColor;
            beam.Glow.endColor = glowColor;
            Color brightPairColor = Color.Lerp(
                beam.PairColor, Color.white, reached || latched ? 0.28f : 0.08f);
            brightPairColor.a = 0.98f;
            beam.Core.startColor = brightPairColor;
            beam.Core.endColor = beam.Core.startColor;
        }

        private void UpdateGoalCharging()
        {
            bool ready = Time.unscaledTime >= roundReadyAt;
            for (int i = 0; i < goals.Count; i++)
            {
                GoalState goal = goals[i];
                bool lit = (goalMask & (1 << goal.Index)) != 0;
                if (lit)
                {
                    goal.Charge = 1f;
                    continue;
                }

                bool receivingPairedBeam = ready
                    && goal.Index < beams.Count
                    && beams[goal.Index].ReachedGoalIndex == goal.Index;
                goal.Charge = receivingPairedBeam
                    ? Mathf.MoveTowards(goal.Charge, 1f, Time.unscaledDeltaTime / GoalChargeSeconds)
                    : Mathf.MoveTowards(goal.Charge, 0f, Time.unscaledDeltaTime / 0.65f);
                if (goal.Charge < 0.999f) continue;
                goal.Charge = 1f;
                goalMask |= 1 << goal.Index;
                Debug.Log($"[PICO LASER RELAY] Charged round={round} attempt={roundAttempt} goal={goal.Index} mask={goalMask} required={(1 << goals.Count) - 1}");
                GameSfx.PlayAt(SfxId.GoalReached, goal.Position);
                BroadcastState(true);
            }
        }

        private bool AllGoalsReached()
        {
            int all = (1 << goals.Count) - 1;
            return goals.Count > 0 && (goalMask & all) == all;
        }

        private void RefreshPlayerOrder()
        {
            PlayerController2D[] players = Object.FindObjectsByType<PlayerController2D>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            orderedPlayers.Clear();
            orderedPlayers.AddRange(players);
        }

        private void AnimateBeamEffects()
        {
            float pulse = 0.86f + Mathf.Sin(Time.unscaledTime * 12f) * 0.14f;
            for (int i = 0; i < beams.Count; i++)
            {
                BeamState beam = beams[i];
                beam.Core.widthMultiplier = pulse;
                for (int m = 0; m < beam.ReflectionMarks.Count; m++)
                    if (beam.ReflectionMarks[m].gameObject.activeSelf)
                        beam.ReflectionMarks[m].transform.localScale = Vector3.one
                            * (0.48f + Mathf.Sin(Time.unscaledTime * 9f + m) * 0.12f);
            }
            for (int i = 0; i < goals.Count; i++)
            {
                GoalState goal = goals[i];
                bool reached = (goalMask & (1 << goal.Index)) != 0;
                float charge = reached ? 1f : Mathf.Clamp01(goal.Charge);
                float glowPulse = 1f + Mathf.Sin(Time.unscaledTime * (5f + charge * 7f) + i) * 0.08f;
                goal.Ring.transform.localScale = new Vector3(1.72f, 1.9f, 1f) * glowPulse;
                goal.Ring.color = new Color(goal.PairColor.r, goal.PairColor.g, goal.PairColor.b,
                    Mathf.Lerp(0.22f, 0.64f, charge));
                Color unlitPair = new Color(
                    goal.PairColor.r, goal.PairColor.g, goal.PairColor.b, 0.24f);
                Color litPair = Color.Lerp(goal.PairColor, Color.white, 0.25f);
                litPair.a = 0.9f;
                goal.Core.color = Color.Lerp(unlitPair, litPair, charge);
                goal.ChargeCore.transform.localScale = Vector3.one * Mathf.Lerp(0.35f, 0.82f, charge);
                Color chargeColor = Color.Lerp(goal.PairColor, Color.white, charge * 0.2f);
                chargeColor.a = Mathf.Lerp(0.48f, 0.98f, charge);
                goal.ChargeCore.color = chargeColor;
                goal.RaysRoot.gameObject.SetActive(charge > 0.08f);
                goal.RaysRoot.localScale = Vector3.one * Mathf.Lerp(0.72f, 1.08f, charge) * glowPulse;
            }
        }

        private IEnumerator PositionPlayersAfterBuild()
        {
            yield return null;
            yield return new WaitForFixedUpdate();
            RefreshPlayerOrder();
            for (int i = 0; i < orderedPlayers.Count; i++)
            {
                PlayerController2D player = orderedPlayers[i];
                Vector2 position = i < relaySpawnPositions.Count
                    ? relaySpawnPositions[i]
                    : new Vector2(0f, -5.05f) * SpatialScale;
                if (stageManager != null
                    && stageManager.TryResolveChallengeStartPosition(
                        player, position, out Vector3 safePosition))
                {
                    position = safePosition;
                }
                Rigidbody2D body = player.GetComponent<Rigidbody2D>();
                if (body != null) { body.position = position; body.linearVelocity = Vector2.zero; }
                else player.transform.position = position;
                stageManager?.RecordAssignedPlayerStart(player, position);
            }
            Physics2D.SyncTransforms();
        }

        private void CreateBoxStation()
        {
            if (factory == null) factory = Object.FindFirstObjectByType<StageObjectFactory>();
            if (factory == null) return;
            Vector2 dropperPosition = new Vector2(22.1f, -1.05f) * SpatialScale;
            StageObjectData dropperData = StageObjectFactory.CreateDefaultData(StageObjectType.BoxDropper, dropperPosition);
            dropperData.objectId = "14-3_box_generator_round_" + round;
            dropperData.size = new Vector2(2.6f, 1.8f);
            dropperData.actionStrength = 10f;
            dropperData.spawnPattern = 1;
            dropperData.spawnBoxSize = 0.9f;
            GameObject dropperObject = factory.Create(dropperData, arenaRoot);
            boxDropper = dropperObject != null ? dropperObject.GetComponent<StageBoxDropper>() : null;
            boxDropper?.ConfigureManualDispense();

            StageObjectData buttonData = StageObjectFactory.CreateDefaultData(StageObjectType.Button,
                new Vector2(19.7f, -6.4f + 0.52f) * SpatialScale);
            buttonData.objectId = "14-3_box_button_round_" + round;
            buttonData.size = new Vector2(1.7f, 0.8f);
            GameObject buttonObject = factory.Create(buttonData, arenaRoot);
            if (buttonObject == null) return;
            boxButton = buttonObject.GetComponent<Collider2D>();
            buttonCap = buttonObject.transform.Find("Button Cap");
            buttonCapScale = buttonCap != null ? buttonCap.localScale : Vector3.one;
            GameObject glow = new GameObject("Button Glow");
            glow.transform.SetParent(buttonObject.transform, false);
            glow.transform.localScale = new Vector3(1.35f, 0.55f, 1f);
            buttonGlow = glow.AddComponent<SpriteRenderer>();
            buttonGlow.sprite = DoodleRuntimeAssets.CircleSprite;
            buttonGlow.sortingOrder = 26;
            boxPreview = factory.CreateDroppedBoxPreview(
                StageObjectType.WoodBox, dropperObject.transform, 33);
            RefreshBoxStationVisual();
        }

        private void UpdateBoxStation()
        {
            if (Time.unscaledTime >= nextPreviewAt)
            {
                nextPreviewAt = Time.unscaledTime + BoxPreviewSeconds;
                previewIndex = (previewIndex + 1) % BoxSizes.Length;
            }
            bool pressed = IsPlayerPressing(boxButton);
            if (pressed && !buttonPressed && Time.unscaledTime >= nextBoxAt)
            {
                nextBoxAt = Time.unscaledTime + BoxCooldownSeconds;
                if (boxDropper != null && boxDropper.DispenseSelectedSize(BoxSizes[previewIndex]))
                    GameSfx.PlayAt(SfxId.UiButtonPress,
                        boxButton != null ? boxButton.transform.position : transform.position);
            }
            buttonPressed = pressed;
            RefreshBoxStationVisual();
        }

        private static bool IsPlayerPressing(Collider2D button)
        {
            if (button == null || !button.enabled) return false;
            Bounds bounds = button.bounds;
            PlayerController2D[] players = Object.FindObjectsByType<PlayerController2D>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                Collider2D[] colliders = players[i].GetComponentsInChildren<Collider2D>(false);
                for (int c = 0; c < colliders.Length; c++)
                    if (colliders[c] != null && colliders[c].enabled && !colliders[c].isTrigger
                        && colliders[c].bounds.Intersects(bounds)) return true;
            }
            return false;
        }

        private void RefreshBoxStationVisual()
        {
            if (buttonCap != null)
            {
                Vector3 scale = buttonCapScale;
                scale.y *= buttonPressed ? 0.56f : 1f;
                buttonCap.localScale = scale;
            }
            if (buttonGlow != null) buttonGlow.color = buttonPressed
                ? new Color(0.18f, 0.95f, 0.28f, 0.72f)
                : new Color(0.95f, 0.16f, 0.1f, 0.16f);
            if (boxPreview != null)
            {
                Vector2 size = BoxSizes[Mathf.Clamp(previewIndex, 0, BoxSizes.Length - 1)];
                float fit = Mathf.Min(0.78f / size.x, 0.78f / size.y);
                boxPreview.localScale = new Vector3(size.x * fit, size.y * fit, 1f);
            }
        }

        private void CreateMonitor()
        {
            GameObject monitor = new GameObject("14-3 Laser Relay Monitor");
            monitor.transform.SetParent(arenaRoot, false);
            monitor.transform.position = new Vector3(0f, 9.05f * SpatialScale, 0f);
            DoodleMonitorVisuals.Build(monitor.transform, new Vector2(13.5f, 1.9f), 40);
            monitorMain = StageEscortController.CreateText(monitor.transform, "Main",
                new Vector3(0f, 0.3f, -0.03f), 54, 0.11f, new Color(0.42f, 0.12f, 0.04f), 44);
            monitorSub = StageEscortController.CreateText(monitor.transform, "Sub",
                new Vector3(0f, -0.36f, -0.04f), 42, 0.076f, new Color(0.05f, 0.32f, 0.48f), 45);
        }

        private void RefreshMonitor()
        {
            if (monitorMain == null || monitorSub == null) return;
            switch (phase)
            {
                case RelayPhase.Active:
                    monitorMain.text = LocalizationManager.Format("laser_relay_monitor", round, remaining);
                    monitorSub.text = CountBits(goalMask) + "/" + goals.Count;
                    break;
                case RelayPhase.RoundClear:
                    monitorMain.text = LocalizationManager.Format("laser_relay_round_clear", round);
                    monitorSub.text = LocalizationManager.T("laser_relay_hint");
                    break;
                case RelayPhase.Failed:
                    monitorMain.text = LocalizationManager.T("laser_relay_timeout");
                    monitorSub.text = LocalizationManager.T("laser_relay_hint");
                    break;
            }
        }

        private void ClearRound()
        {
            if (phase != RelayPhase.Active) return;
            Debug.Log($"[PICO LASER RELAY] Clear round={round} attempt={roundAttempt} mask={goalMask}");
            GameSfx.Play(SfxId.GoalReached);
            if (round >= 3)
            {
                phase = RelayPhase.Complete;
                BroadcastState(true);
                stageManager.ClearStage();
                return;
            }
            phase = RelayPhase.RoundClear;
            transitionRemaining = 1.8f;
            BroadcastState(true);
        }

        private void FailRound()
        {
            if (phase != RelayPhase.Active) return;
            Debug.Log($"[PICO LASER RELAY] Fail round={round} attempt={roundAttempt} mask={goalMask}");
            phase = RelayPhase.Failed;
            transitionRemaining = 2.2f;
            BroadcastState(true);
        }

        private void CaptureCamera()
        {
            if (cameraCaptured) return;
            if (gameCamera == null) gameCamera = Camera.main;
            if (gameCamera == null) return;
            cameraCaptured = true;
            previousCameraPosition = gameCamera.transform.position;
            previousCameraSize = gameCamera.orthographicSize;
            previousCameraFollowEnabled = cameraFollow != null && cameraFollow.enabled;
        }

        private void ConfigureCamera()
        {
            if (!cameraCaptured) CaptureCamera();
            if (gameCamera == null) return;
            if (cameraFollow != null) cameraFollow.enabled = false;
            float viewLeft = -RoomHalfWidth - 0.5f;
            float viewRight = BoxRoomRightX + 0.5f;
            float viewCenterX = (viewLeft + viewRight) * 0.5f;
            float requiredHalfWidth = (viewRight - viewLeft) * 0.5f;
            gameCamera.transform.position = new Vector3(viewCenterX, 1.15f * SpatialScale, -10f);
            gameCamera.orthographicSize = Mathf.Max(
                10.25f * SpatialScale,
                requiredHalfWidth / Mathf.Max(0.1f, gameCamera.aspect));
        }

        private void RestoreCamera()
        {
            if (!cameraCaptured || gameCamera == null) return;
            gameCamera.transform.position = previousCameraPosition;
            gameCamera.orthographicSize = previousCameraSize;
            if (cameraFollow != null) cameraFollow.enabled = previousCameraFollowEnabled;
            cameraCaptured = false;
        }

        private void ApplyCountdownControls(bool enabled)
        {
            if (stageManager == null) return;
            IReadOnlyList<PlayerController2D> localPlayers = stageManager.LocalPlayers;
            for (int i = 0; i < localPlayers.Count; i++)
                localPlayers[i]?.SetControlsEnabled(enabled && !stageManager.IsDrawingMode);
        }

        private void BroadcastState(bool force = false)
        {
            if (!IsOnline || !HasAuthority || onlineManager == null
                || !force && Time.unscaledTime < nextBroadcastAt) return;
            nextBroadcastAt = Time.unscaledTime + 0.1f;
            NetworkState state = new NetworkState
            {
                Sequence = ++sequence, Round = round, Attempt = roundAttempt, Phase = (int)phase,
                Remaining = remaining, GoalMask = goalMask,
                GoalCharges = GetGoalCharges(),
                BeamPaths = GetBeamPaths(),
                PreviewIndex = previewIndex, ButtonPressed = buttonPressed
            };
            onlineManager.SendGimmickData(new OnlineGimmickData
            {
                ObjectId = StageId, Kind = StateKind, Json = JsonUtility.ToJson(state)
            });
        }

        private void HandleNetworkState(OnlineGimmickData data)
        {
            if (data == null || data.ObjectId != StageId) return;
            if (data.Kind == ReflectionRequestKind && HasAuthority)
            {
                BeamReflectionRequest request = JsonUtility.FromJson<BeamReflectionRequest>(data.Json);
                PlayerController2D player = stageManager.GetOnlinePlayerController(data.PlayerId);
                if (request == null || player == null || request.Round != round
                    || request.Attempt != roundAttempt || request.BeamIndex < 0
                    || request.BeamIndex >= beams.Count || request.RequestSequence <= 0
                    || request.HasHit && request.Normal.sqrMagnitude < 0.25f
                    || request.HasHit && request.IncomingDirection.sqrMagnitude < 0.25f
                    || Vector2.Distance(player.transform.position, request.PlayerPosition) > 5f
                    || Vector2.Distance(request.Point, request.PlayerPosition) > 7f) return;
                string key = request.BeamIndex + ":" + data.PlayerId;
                if (reflectionRequests.TryGetValue(key, out BeamReflectionRequest previous)
                    && request.RequestSequence <= previous.RequestSequence) return;
                request.PlayerId = data.PlayerId;
                request.ReceivedAt = Time.unscaledTime;
                reflectionRequests[key] = request;
                return;
            }
            if (data.Kind != StateKind || HasAuthority || !IsHost(data.PlayerId)) return;
            NetworkState state = JsonUtility.FromJson<NetworkState>(data.Json);
            if (state == null || state.Sequence <= receivedSequence) return;
            bool hadNetworkState = receivedSequence > 0;
            bool sameAttempt = state.Round == round && state.Attempt == roundAttempt;
            RelayPhase previousPhase = phase;
            int previousGoalMask = goalMask;
            bool previousButtonPressed = buttonPressed;
            receivedSequence = state.Sequence;
            if (!sameAttempt)
                BeginRound(state.Round, state.Attempt);
            RelayPhase incomingPhase = (RelayPhase)state.Phase;
            if (hadNetworkState && sameAttempt)
            {
                int newlyLitMask = state.GoalMask & ~previousGoalMask;
                for (int i = 0; i < goals.Count; i++)
                {
                    if ((newlyLitMask & (1 << goals[i].Index)) != 0)
                        GameSfx.PlayAt(SfxId.GoalReached, goals[i].Position);
                }
                if (state.ButtonPressed && !previousButtonPressed)
                {
                    GameSfx.PlayAt(SfxId.UiButtonPress,
                        boxButton != null ? boxButton.transform.position : transform.position);
                }
                if (previousPhase == RelayPhase.Active
                    && (incomingPhase == RelayPhase.RoundClear || incomingPhase == RelayPhase.Complete))
                    GameSfx.Play(SfxId.GoalReached);
            }
            phase = incomingPhase;
            remaining = state.Remaining;
            goalMask = state.GoalMask;
            if (state.GoalCharges != null)
                for (int i = 0; i < goals.Count && i < state.GoalCharges.Length; i++)
                    goals[i].Charge = Mathf.Clamp01(state.GoalCharges[i]);
            ApplyNetworkBeamPaths(state.BeamPaths);
            previewIndex = Mathf.Clamp(state.PreviewIndex, 0, BoxSizes.Length - 1);
            buttonPressed = state.ButtonPressed;
            RefreshBoxStationVisual();
            RefreshMonitor();
        }

        private bool IsHost(string playerId)
        {
            OnlinePlayerInfo[] players = onlineManager?.CurrentLobby?.Players;
            if (players == null) return false;
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && players[i].IsHost && players[i].PlayerId == playerId) return true;
            return false;
        }

        private static int CountBits(int value)
        {
            int count = 0;
            while (value != 0) { count += value & 1; value >>= 1; }
            return count;
        }

        private float[] GetGoalCharges()
        {
            float[] values = new float[goals.Count];
            for (int i = 0; i < goals.Count; i++) values[i] = goals[i].Charge;
            return values;
        }

        private BeamNetworkState[] GetBeamPaths()
        {
            BeamNetworkState[] paths = new BeamNetworkState[beams.Count];
            for (int i = 0; i < beams.Count; i++)
            {
                BeamState beam = beams[i];
                paths[i] = new BeamNetworkState
                {
                    PackedPoints = PackBeamPoints(beam.Points),
                    PointCount = beam.Points.Count,
                    ReflectionCount = beam.ReflectionCount,
                    RouteValid = beam.RouteValid,
                    ReachedGoalIndex = beam.ReachedGoalIndex
                };
            }
            return paths;
        }

        private void ApplyNetworkBeamPaths(BeamNetworkState[] paths)
        {
            if (paths == null) return;
            int count = Mathf.Min(beams.Count, paths.Length);
            for (int i = 0; i < count; i++)
            {
                BeamNetworkState path = paths[i];
                if (path == null || path.PointCount < 2 || path.PointCount > 14
                    || !TryUnpackBeamPoints(path.PackedPoints, path.PointCount, out Vector2[] points))
                    continue;
                bool valid = true;
                for (int point = 0; point < points.Length; point++)
                {
                    Vector2 value = points[point];
                    if (float.IsNaN(value.x) || float.IsInfinity(value.x)
                        || float.IsNaN(value.y) || float.IsInfinity(value.y)
                        || Mathf.Abs(value.x) > 200f || Mathf.Abs(value.y) > 200f)
                    {
                        valid = false;
                        break;
                    }
                }
                if (!valid) continue;

                BeamState beam = beams[i];
                beam.NetworkTargetPoints = points;
                beam.ReflectionCount = Mathf.Clamp(
                    path.ReflectionCount, 0, beam.NetworkTargetPoints.Length - 1);
                beam.RouteValid = path.RouteValid;
                beam.ReachedGoalIndex = path.ReachedGoalIndex >= 0
                    && path.ReachedGoalIndex < goals.Count
                        ? path.ReachedGoalIndex
                        : -1;
                beam.HasNetworkPath = true;
            }
        }

        private static string PackBeamPoints(List<Vector3> points)
        {
            if (points == null || points.Count == 0) return string.Empty;
            byte[] bytes = new byte[points.Count * 4];
            for (int i = 0; i < points.Count; i++)
            {
                short x = (short)Mathf.Clamp(
                    Mathf.RoundToInt(points[i].x * BeamPointNetworkScale),
                    short.MinValue,
                    short.MaxValue);
                short y = (short)Mathf.Clamp(
                    Mathf.RoundToInt(points[i].y * BeamPointNetworkScale),
                    short.MinValue,
                    short.MaxValue);
                ushort packedX = unchecked((ushort)x);
                ushort packedY = unchecked((ushort)y);
                int offset = i * 4;
                bytes[offset] = (byte)(packedX & 0xff);
                bytes[offset + 1] = (byte)(packedX >> 8);
                bytes[offset + 2] = (byte)(packedY & 0xff);
                bytes[offset + 3] = (byte)(packedY >> 8);
            }
            return System.Convert.ToBase64String(bytes);
        }

        private static bool TryUnpackBeamPoints(string packed, int pointCount, out Vector2[] points)
        {
            points = null;
            if (string.IsNullOrEmpty(packed) || pointCount < 2 || pointCount > 14) return false;
            byte[] bytes;
            try { bytes = System.Convert.FromBase64String(packed); }
            catch (System.FormatException) { return false; }
            if (bytes.Length != pointCount * 4) return false;

            points = new Vector2[pointCount];
            for (int i = 0; i < pointCount; i++)
            {
                int offset = i * 4;
                short x = unchecked((short)(bytes[offset] | bytes[offset + 1] << 8));
                short y = unchecked((short)(bytes[offset + 2] | bytes[offset + 3] << 8));
                points[i] = new Vector2(
                    x / BeamPointNetworkScale,
                    y / BeamPointNetworkScale);
            }
            return true;
        }
    }

}

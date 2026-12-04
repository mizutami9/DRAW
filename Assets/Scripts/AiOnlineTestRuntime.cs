using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DrawBody.Prototype
{
    /// <summary>
    /// Development-build-only black-box player. It observes scene state and feeds
    /// the same scripted input seam used by recorded gameplay. It never writes a
    /// Transform, Rigidbody, gimmick state, or network model directly.
    /// </summary>
    public sealed partial class AiOnlineTestRuntime : MonoBehaviour
    {
        public static bool HoldRegressionReadyRoomAutoReady { get; private set; }

        [Serializable]
        private sealed class PlayerObservation
        {
            public string playerId;
            public int slot;
            public Vector2 position;
            public Vector2 velocity;
            public string species;
            public float legInk;
            public float armInk;
            public float totalInk;
            public bool grounded;
            public bool controlsEnabled;
            public bool respawning;
            public bool eliminated;
            public int activeSolidColliders;
        }

        [Serializable]
        private sealed class ObjectObservation
        {
            public string objectId;
            public string type;
            public Vector2 position;
            public bool active;
        }

        [Serializable]
        private sealed class BodyObservation
        {
            public string playerId;
            public string digest;
        }

        [Serializable]
        private sealed class ClientReport
        {
            public string runId;
            public string capturedAtUtc;
            public int processId;
            public int clientInstance;
            public int rosterRevision;
            public string rosterSignature;
            public string stage;
            public string transport;
            public string playerId;
            public int slot;
            public string result;
            public float elapsedSeconds;
            public int deaths;
            public int retries;
            public int stalls;
            public int exceptions;
            public int suspiciousPhysicsEvents;
            public float networkRoundTripMs;
            public int inboundPackets;
            public int simulatedPacketDrops;
            public int networkCorrections;
            public string currentObjective;
            public string lastAction;
            public string[] passedChecks;
            public string[] failedChecks;
            public string drawingDigest;
            public BodyObservation[] receivedDrawings;
            public PlayerObservation[] players;
            public ObjectObservation[] importantObjects;
        }

        private enum ObjectiveKind
        {
            Touch,
            CarryTo,
            Wait,
            Goal
        }

        [Serializable]
        private sealed class StageObjective
        {
            public string name;
            public ObjectiveKind kind;
            public string objectId;
            public string completionObjectId;
            public string targetObjectId;
            public Vector2 fallbackPosition;
            public int roleSlot = -1;
        }

        private sealed class StageTestDefinition
        {
            public string stageId;
            public StageObjective firstButton;
            public StageObjective upperButton;
            public StageObjective firstKey;
            public StageObjective secondKey;
            public StageObjective waitAtStart;
            public StageObjective waitAtBridge;
            public StageObjective waitForKeys;
            public StageObjective goal;

            public static StageTestDefinition For(string stageId)
            {
                if (stageId != "1-1") return null;
                return new StageTestDefinition
                {
                    stageId = "1-1",
                    firstButton = Objective("reveal-first-bridge", ObjectiveKind.Touch,
                        "Button_f9e3a5e", "Platform_0ac2f", null, new Vector2(10f, -0.2f), 3),
                    upperButton = Objective("reveal-jump-pad", ObjectiveKind.Touch,
                        "Button_db2acc2", "JumpPad_6fab90", null, new Vector2(17f, 12.6f), 3),
                    firstKey = Objective("deliver-lower-key", ObjectiveKind.CarryTo,
                        "obj_51a1d398d022421e", "obj_7b4b8157480f41fc",
                        "obj_97cacc6c611a4413", new Vector2(1.5f, 20f), 0),
                    secondKey = Objective("deliver-upper-key", ObjectiveKind.CarryTo,
                        "obj_737a1c53c1984216", "obj_189b60d7a10442c9",
                        "obj_07fe2ebe0ed84257", new Vector2(3.5f, 35.5f), 1),
                    waitAtStart = Objective("wait-for-first-bridge", ObjectiveKind.Wait,
                        null, null, null, new Vector2(-4f, 0.5f)),
                    waitAtBridge = Objective("wait-for-jump-pad", ObjectiveKind.Wait,
                        null, null, null, new Vector2(11f, 0.5f)),
                    waitForKeys = Objective("support-at-key-gates", ObjectiveKind.Wait,
                        null, null, null, new Vector2(34.5f, 13f)),
                    goal = Objective("reach-goal", ObjectiveKind.Goal,
                        "obj_b44c3402ed6d4547", null, null, new Vector2(53f, 14f))
                };
            }

            private static StageObjective Objective(string name, ObjectiveKind kind,
                string objectId, string completionObjectId, string targetObjectId,
                Vector2 fallback, int role = -1)
            {
                return new StageObjective
                {
                    name = name,
                    kind = kind,
                    objectId = objectId,
                    completionObjectId = completionObjectId,
                    targetObjectId = targetObjectId,
                    fallbackPosition = fallback,
                    roleSlot = role
                };
            }
        }

        private StageManager stageManager;
        private StageLoader stageLoader;
        private OnlineManager onlineManager;
        private DrawManager drawManager;
        private PlayerController2D player;
        private PlayerCarryController carry;
        private Rigidbody2D body;
        private StageTestDefinition definition;
        private StageObjective objective;
        private readonly Dictionary<string, StageEditorObject> objects =
            new Dictionary<string, StageEditorObject>(StringComparer.Ordinal);
        private string reportDirectory;
        private string runId;
        private string transport;
        private int slot = -1;
        private int clientInstance = -1;
        private int processId;
        private int telemetryRosterRevision;
        private string telemetryRosterSignature = string.Empty;
        private float startedAt;
        private float nextResolveAt;
        private float nextReportAt;
        private float nextActionAt;
        private float nextJumpAt;
        private float nextScreenshotAt;
        private float firstBridgeSeenAt = -1f;
        private float bestDistance = float.PositiveInfinity;
        private float lastProgressAt;
        private float recoveryUntil;
        private int recoveryDirection = 1;
        private int deaths;
        private int retries;
        private int stalls;
        private int exceptions;
        private int suspiciousPhysicsEvents;
        private bool wasRespawning;
        private bool finished;
        private float clearObservedAt = -1f;
        private bool recordingIncident;
        private bool smokeMode;
        private bool worldOneDrawSmoke;
        private string worldOneDrawingBefore;
        private bool worldOneDrawingChanged;
        private string worldOneDrawingDigest;
        private readonly Dictionary<string, BodyObservation> worldOneReceivedDrawings = new(StringComparer.Ordinal);
        private bool soakMode;
        private int soakDurationSeconds = 300;
        private int soakSeed = 1337;
        private System.Random soakRandom;
        private float soakNextMovementAt;
        private float soakNextActionAt;
        private float soakHorizontal;
        private bool soakJumpPressed;
        private int soakActionCount;
        private int soakMovementChanges;
        private bool smokeConcurrentRedraw;
        private bool smokeSkipRedraw;
        private bool manualReadyRoomInspectionMode;
        private bool readyRoomSmokeMode;
        private bool catBombSmokeMode;
        private bool readyRoomRedrawApplied;
        private bool readyRoomAutoReadyReleased;
        private bool readyRoomLaunchObserved;
        private bool smokeStarted;
        private bool smokeMoveRecorded;
        private bool smokeBodyWindowOpened;
        private bool smokeRedrawAttempted;
        private bool smokeRedrawEntered;
        private bool smokeControlsDisabledDuringDraw;
        private bool smokeRedrawClosed;
        private bool smokeControlsRestored;
        private bool smokeScreenshotTaken;
        private bool smokeReadyButtonSeen;
        private bool smokeReadyButtonDisplaced;
        private bool readyRoomMonitorVisible;
        private bool readyRoomFallForced;
        private bool readyRoomRespawnSeen;
        private bool readyRoomRespawnRecovered;
        private float readyRoomRespawnStableSince = -1f;
        private bool ricochetMotionObserved;
        private bool ricochetTwoBallsObserved;
        private bool ricochetOneBallContinued;
        private bool ricochetRestartCountdownObserved;
        private bool ricochetGameOverObserved;
        private int ricochetTestStep;
        private float ricochetNextStepAt;
        private Vector2 ricochetPreviousBallPosition;
        private bool ricochetHasPreviousBallPosition;
        private bool catBombDrawingApplied;
        private bool catBombCreated;
        private bool catBombScratchConnected;
        private bool catBombExplosionObserved;
        private StageBomb catBomb;
        private float catBombCreatedAt;
        private float smokeStartedAt;
        private Vector2 smokeStartPosition;
        private float smokeMovementDistance;
        private int smokeExpectedPlayers = 4;
        private OnlineManager smokeSubscribedManager;
        private readonly HashSet<string> smokeBodyPlayers = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> smokePassedChecks = new List<string>();
        private readonly List<string> smokeFailedChecks = new List<string>();
        private bool lobbySpeciesAttempted;
        private int lobbyPreparedSlot = -1;
        private bool roleSpeciesAttempted;
        private bool precisionRedrawStarted;
        private bool precisionRedrawCompleted;
        private bool basinEscapeStarted;
        private bool basinJumpAttempted;
        private float basinExitStartedAt = -1f;
        private bool basinBoxAdjusted;
        private bool basinStepDropped;
        private float basinStepDropX = 33.9f;
        private float basinStepLaunchAt = -1f;
        private bool keyPlatformWasCarried;
        private bool keyPlatformThrowReceived;
        private float keyThrowReleasedAt;
        private int lowerKeyThrowAttempts;
        private int upperKeyThrowAttempts;
        private static readonly float[] LowerKeyThrowSlopes = { 0.84f, 0.9f, 0.78f, 0.70f };
        private static readonly float[] UpperKeyThrowSlopes = { 0.28f, 0.35f, 0.42f, 0.48f, 0.32f };
        private string progressObjectiveName;
        private string lastAction = "boot";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
#if NICO_DRAW_AI_TEST
            string[] args = Environment.GetCommandLineArgs();
            if (!HasFlag(args, "-pico-ai-test")) return;
            if (HasFlag(args, "-pico-local-online-test")) return;
            GameObject root = new GameObject("NICO DRAW AI Online Test");
            DontDestroyOnLoad(root);
            root.AddComponent<AiOnlineTestRuntime>();
#endif
        }

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            reportDirectory = GetArg(args, "-pico-ai-report-dir") ??
                Path.Combine(Application.persistentDataPath, "AiOnlineTest");
            runId = GetArg(args, "-pico-ai-run-id") ?? DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            transport = GetArg(args, "-pico-regression-backend") ?? "direct";
            requestedRouteStage = GetArg(args, "-pico-regression-stage");
            smokeMode = HasFlag(args, "-pico-multiplayer-smoke");
            worldOneDrawSmoke = smokeMode && HasFlag(args, "-pico-smoke-world-one-draw");
            soakMode = HasFlag(args, "-pico-random-soak");
            if (int.TryParse(GetArg(args, "-pico-soak-seconds"), out int configuredSoakSeconds))
                soakDurationSeconds = Mathf.Clamp(configuredSoakSeconds, 10, 7200);
            if (int.TryParse(GetArg(args, "-pico-soak-seed"), out int configuredSoakSeed))
                soakSeed = configuredSoakSeed;
            smokeConcurrentRedraw = HasFlag(args, "-pico-smoke-concurrent-redraw");
            smokeSkipRedraw = HasFlag(args, "-pico-smoke-skip-redraw");
            manualReadyRoomInspectionMode = HasFlag(args, "-pico-ready-room-manual");
            readyRoomSmokeMode = HasFlag(args, "-pico-ready-room-smoke");
            catBombSmokeMode = HasFlag(args, "-pico-cat-bomb-smoke");
            HoldRegressionReadyRoomAutoReady = readyRoomSmokeMode || manualReadyRoomInspectionMode
                || !smokeMode && (requestedRouteStage == "2-2" || requestedRouteStage == "2-3"
                    || requestedRouteStage == "9-2" || requestedRouteStage == "10-3" || requestedRouteStage == "11-3" || requestedRouteStage == "13-1" || requestedRouteStage == "14-2" || requestedRouteStage == "14-3" || IsCoinFestival(requestedRouteStage));
            if (int.TryParse(GetArg(args, "-pico-regression-players"), out int expectedPlayers))
                smokeExpectedPlayers = Mathf.Clamp(expectedPlayers, 2, 4);
            Directory.CreateDirectory(reportDirectory);
            if (int.TryParse(GetArg(args, "-pico-ai-slot"), out int configuredSlot))
            {
                slot = Mathf.Clamp(configuredSlot, 0, 3);
                clientInstance = slot;
            }
            if (int.TryParse(GetArg(args, "-pico-ai-client-id"), out int configuredClient))
                clientInstance = Mathf.Max(0, configuredClient);
            processId = System.Diagnostics.Process.GetCurrentProcess().Id;
            soakRandom = new System.Random(unchecked(soakSeed * 397 + clientInstance * 7919));
            Application.logMessageReceived += HandleLog;
            startedAt = Time.unscaledTime;
            lastProgressAt = startedAt;
        }

        private void OnDestroy()
        {
            HoldRegressionReadyRoomAutoReady = false;
            Application.logMessageReceived -= HandleLog;
            if (smokeSubscribedManager != null)
                smokeSubscribedManager.BodyDataReceived -= HandleSmokeBodyData;
            player?.ClearScriptedInput();
        }

        private string requestedRouteStage;
        private string routeCheckpoint;
        private bool leftStartShelf;
        private bool clearedBoxShaft;
        private bool steppingOntoFirstScale;
        private bool jumpingOntoFirstCrate;
        private bool jumpingPastFirstCrate;
        private bool broughtShaftBox;
        private bool leavingFirstShelf;
        private bool reachedFirstScaleFloor;
        private bool movingFirstApproachBox;
        private bool crossedFirstScaleDeck;
        private bool enteredFirstLockReturn;
        private bool droppedToSecondRoom;
        private bool reachedLowerRoom;
        private bool landedBelowLowerShaft;
        private bool tookLowerJumpPad;
        private bool enteredGallery;
        private int stageOneTwoThrowAttempts;
        private Vector2 galleryAim;
#if NICO_DRAW_AI_TEST
        private StageBalloonTarget[] galleryBalloons;
        private CircleCollider2D galleryShotTarget;
#endif
        private const string FirstScaleGate = "obj_3debb6cd47bb4d2c";
        private const string FirstStageOneTwoKey = "obj_adda79d3d7d448e9";
        private const string FirstStageOneTwoLockGate = "obj_1af381ff6d104ea8";
        private const string FirstStageOneTwoButtonFloor = "obj_bc81c297222c45ed";
        private const string SecondStageOneTwoButtonFloor = "obj_9646f77e691d40ad";
        private const string SecondScaleGate = "obj_145eb4ba740f45cd";
        private const string LowerRoomFloor = "obj_ff4d993c6b244ca0";
        private const string LowerKey = "obj_e1008c76e3394793";
        private const string LowerLockGate = "obj_a7d76c604b1349c4";
        private const string LowerJumpPad = "obj_1092693c2f764f33";
        private const string GalleryGate = "obj_cd4ea0b0ec634b7d";
        private const float ScaleDrawingMinimumInk = 305f;

        private void DriveStageOneTwo()
        {
            Vector2 position = body.position;
            if (clearedBoxShaft && position.y > 10.55f && position.x < -3f)
                clearedBoxShaft = false;
            if (!clearedBoxShaft && position.y >= 24.7f && position.x < 5.25f && player.IsGrounded)
                leftStartShelf = false;
            if (!leftStartShelf)
            {
                leftStartShelf = position.y < 24f;
                if (!leftStartShelf)
                {
                    routeCheckpoint = "leave-start-shelf";
                    if (carry != null && carry.IsHolding) carry.ForceDrop();
                    if (Mathf.Abs(body.linearVelocity.x) < 0.5f && position.x < 5f)
                        JumpStageOneTwo(0.8f, 0.6f);
                    else
                        player.SetScriptedInput(0.8f, false);
                    return;
                }
            }

            if (!clearedBoxShaft)
            {
                clearedBoxShaft = position.y < 10.5f && position.x >= -6.3f && position.x <= -3.7f;
                if (!clearedBoxShaft)
                {
                    routeCheckpoint = "clear-left-box-shaft";
                    MoveThroughBoxShaft(position);
                    return;
                }
                AddSmokeCheck(true, "crossed the left shaft below the box floor", string.Empty);
            }

            if (!TryGetObject(FirstScaleGate, out StageEditorObject gate))
                return;

            if (slot == 3 && !broughtShaftBox)
            {
                if (position.y > -1.8f && position.x < -2f && !carry.IsHolding)
                {
                    routeCheckpoint = "bring-crate-down-from-shaft";
                    float delta = -4.9f - position.x;
                    player.SetScriptedInput(Mathf.Abs(delta) > 0.22f ? Mathf.Sign(delta) * 0.45f : 0f, false);
                    if (Time.unscaledTime >= nextActionAt)
                    {
                        nextActionAt = Time.unscaledTime + 0.35f;
                        carry.TryPickupForScript(objectType: StageObjectType.WoodBox);
                        if (carry.IsHolding && FindStageOneTwoBox(position, true) == null)
                            carry.ForceDrop();
                    }
                    return;
                }
                if (position.y < -3.5f && position.x > 0.5f)
                {
                    if (carry.IsHolding) carry.ForceDrop();
                    broughtShaftBox = true;
                    AddSmokeCheck(true, "reached the floor below the crate shelf", string.Empty);
                }
            }

            if (position.y < -3.45f && position.x >= -1.15f)
            {
                reachedFirstScaleFloor = true;
                leavingFirstShelf = false;
            }
            if (position.x < -0.8f && position.y > (reachedFirstScaleFloor ? -0.3f : -2.05f))
                leavingFirstShelf = true;
            if (leavingFirstShelf)
            {
                routeCheckpoint = "leave-shelf-below-shaft";
                // A player pushed onto the corridor roof can drop around its right edge.
                MoveStageOneTwoHorizontally(position.x > 7.3f ? 13.35f : 3.35f, 0.18f);
                return;
            }

            bool firstScaleClosed = gate.gameObject.activeInHierarchy;
            bool firstLockClosed = IsObjectActive(FirstStageOneTwoLockGate);
            if (firstScaleClosed || firstLockClosed && GetStageOneTwoInk() < ScaleDrawingMinimumInk)
            {
                if ((movingFirstApproachBox || position.x >= -1.45f && position.x < 2.1f)
                    && TryClearFirstScaleApproach()) return;
                if (GetStageOneTwoInk() < ScaleDrawingMinimumInk)
                {
                    routeCheckpoint = "redraw-for-first-scale";
                    DriveToward(new Vector2(2.4f, -4.25f));
                    if (position.x >= -1.3f && position.x < 4f && player.IsGrounded
                        && Time.unscaledTime >= nextActionAt && stageManager.CanEnterDrawingMode())
                    {
                        nextActionAt = Time.unscaledTime + 2f;
                        player.SetScriptedInput(0f, false);
                        stageManager.EnterDrawingMode();
                        drawManager.ResetAllToDefault();
                        drawManager.LoadState(CreateStageOneTwoDrawing(true), false);
                        drawManager.ConfirmDrawing();
                        if (stageManager.IsDrawingMode
                            && GetStageOneTwoInk() < ScaleDrawingMinimumInk)
                            stageManager.CancelDrawingMode();
                    }
                    return;
                }

                routeCheckpoint = "weigh-all-four-players";
                DriveOntoFirstScale(4.65f + slot * 0.85f);
                return;
            }

            AddSmokeCheck(true, "first scale opened its linked gate", string.Empty);
            if (TryGetObject(FirstStageOneTwoLockGate, out StageEditorObject lockGate)
                && !lockGate.gameObject.activeInHierarchy)
            {
                routeCheckpoint = "first-key-inserted";
                AddSmokeCheck(true, "first key opened its linked gate", string.Empty);
                DriveStageOneTwoFirstButton();
                return;
            }

            if (TryGetObject(FirstStageOneTwoKey, out StageEditorObject key)
                && (slot != 0 || carry.IsHoldingTarget(key.transform)))
            {
                if (slot == 0) AddSmokeCheck(true, "picked up the first key", string.Empty);
                DriveOverFirstScaleStep();
                return;
            }

            routeCheckpoint = "collect-first-key";
            if (slot != 0 || key == null)
            {
                player.SetScriptedInput(0f, false);
                return;
            }

            Vector2 toKey = key.transform.position;
            if (carry.IsHolding)
            {
                if (TryClearFirstScaleApproach()) return;
            }
            else if (Time.unscaledTime >= nextActionAt
                && (Vector2.Distance(position, toKey) < 1.8f
                    || Mathf.Abs(body.linearVelocity.x) < 1.2f && HasSolidAhead(Mathf.Sign(toKey.x - position.x))))
            {
                nextActionAt = Time.unscaledTime + 0.45f;
                if (!carry.TryPickupForScript(key.transform))
                    carry.TryPickupForScript(objectType: StageObjectType.WoodBox);
            }
            player.SetScriptedInput(Mathf.Abs(toKey.x - position.x) > 0.22f
                ? Mathf.Sign(toKey.x - position.x) * 0.65f : 0f, false);
        }

        private void DriveOntoFirstScale(float targetX)
        {
            Vector2 position = body.position;
            if (position.y > -2.75f) steppingOntoFirstScale = true;
            if (position.y < -3.6f && player.IsGrounded) steppingOntoFirstScale = false;
            if (steppingOntoFirstScale)
            {
                if (position.x < 4.35f && !player.IsGrounded)
                    player.SetScriptedInput(0.85f, true);
                else
                    DriveToward(new Vector2(targetX, -2.3f));
            }
            else if (Mathf.Abs(position.x - 3.35f) > 0.33f)
            {
                DriveToward(new Vector2(3.35f, -4.25f));
            }
            else
            {
                bool jump = player.IsGrounded && Time.unscaledTime >= nextJumpAt;
                if (jump) nextJumpAt = Time.unscaledTime + 0.55f;
                player.SetScriptedInput(0f, jump, jump);
            }
        }

        private bool TryClearFirstScaleApproach()
        {
            if (carry.IsHolding)
            {
                if (FindStageOneTwoBox(body.position, true) == null)
                    carry.ForceDrop();
                else if (body.position.x < 2.8f)
                {
                    movingFirstApproachBox = true;
                    routeCheckpoint = "move-blocking-box-toward-first-scale";
                    DriveToward(new Vector2(3.1f, -4.25f));
                    return true;
                }
                else if (player.FacingDirection < 0)
                {
                    player.SetScriptedInput(0.12f, false);
                    return true;
                }
                else
                    carry.ForceDrop();
                movingFirstApproachBox = false;
                nextActionAt = Time.unscaledTime + 0.6f;
                return true;
            }

            movingFirstApproachBox = false;
            if (Time.unscaledTime < nextActionAt || Mathf.Abs(body.linearVelocity.x) >= 1.2f
                || !HasSolidAhead(1f)) return false;
            nextActionAt = Time.unscaledTime + 0.4f;
            return carry.TryPickupForScript(objectType: StageObjectType.WoodBox);
        }

        private void DriveStageOneTwoFirstButton()
        {
            Vector2 position = body.position;
            crossedFirstScaleDeck |= position.y < 6f
                && (position.x >= 11.1f && position.y > 1.8f || position.x >= 29.6f);
            if (!crossedFirstScaleDeck)
            {
                DriveOverFirstScaleStep();
                return;
            }
            AddSmokeCheck(true, "crossed to the right of the first scale", string.Empty);

            if (TryGetObject(FirstStageOneTwoButtonFloor, out StageEditorObject linkedFloor)
                && !linkedFloor.gameObject.activeInHierarchy)
            {
                AddSmokeCheck(true, "pressed the first right-hand passage button", string.Empty);
                DriveStageOneTwoSecondRoom();
                return;
            }

            enteredFirstLockReturn |= position.x > 29.5f && position.y < -0.6f;
            if (!enteredFirstLockReturn)
            {
                routeCheckpoint = "enter-return-passage-from-right";
                player.SetScriptedInput(position.x < 31.1f ? 0.8f : 0f, false);
                return;
            }

            Vector2 assembly = new Vector2(slot == 0 ? 14.6f : 11.85f + slot * 0.65f, -4.4f);
            bool tiny = slot == 0 && player.GetComponent<PlayerAbilityController>().CurrentProfile.TotalInk < 110f;
            if (!tiny)
            {
                routeCheckpoint = "assemble-at-return-redraw-zone";
                float delta = assembly.x - position.x;
                bool jumpPastTeammates = slot != 0 && position.x < 18.5f && position.x > 14f
                    && player.IsGrounded && Mathf.Abs(body.linearVelocity.x) < 1f && Time.unscaledTime >= nextJumpAt;
                if (jumpPastTeammates) nextJumpAt = Time.unscaledTime + 0.65f;
                player.SetScriptedInput(Mathf.Abs(delta) > 0.3f ? Mathf.Sign(delta) * 0.8f : 0f,
                    jumpPastTeammates, jumpPastTeammates);
                if (slot == 0 && Mathf.Abs(delta) <= 0.65f && player.IsGrounded
                    && Time.unscaledTime >= nextActionAt && stageManager.CanEnterDrawingMode())
                {
                    nextActionAt = Time.unscaledTime + 1.5f;
                    player.SetScriptedInput(0f, false);
                    stageManager.EnterDrawingMode();
                    drawManager.ResetAllToDefault();
                    drawManager.LoadState(CreateStageOneTwoDrawing(false, true), false);
                    drawManager.ConfirmDrawing();
                    if (stageManager.IsDrawingMode
                        && player.GetComponent<PlayerAbilityController>().CurrentProfile.TotalInk >= 110f)
                        stageManager.CancelDrawingMode();
                }
                return;
            }

            for (int otherSlot = 1; otherSlot < 4; otherSlot++)
            {
                PlayerController2D teammate = GetPlayerForSlot(otherSlot);
                if (teammate == null || teammate.transform.position.x < 11.1f
                    || teammate.transform.position.x > position.x - 0.55f
                    || teammate.transform.position.y >= -0.6f)
                {
                    player.SetScriptedInput(0f, false);
                    return;
                }
            }
            routeCheckpoint = "press-first-right-passage-button";
            player.SetScriptedInput(position.x < 33.5f ? 0.8f : 0f, false);
        }

        private void DriveStageOneTwoSecondRoom()
        {
            Vector2 position = body.position;
            bool buttonPressed = !IsObjectActive(SecondStageOneTwoButtonFloor);
            if (!buttonPressed && slot == 0 && position.x >= 27.6f
                && position.y >= -8.45f && position.y < -7f)
            {
                routeCheckpoint = "press-second-right-passage-button";
                MoveStageOneTwoHorizontally(33.45f, 0.12f);
                return;
            }

            droppedToSecondRoom |= position.y < -9.1f;
            if (!droppedToSecondRoom)
            {
                routeCheckpoint = "drop-through-first-button-opening";
                MoveStageOneTwoHorizontally(22.66f, 0.16f);
                return;
            }

            if (!buttonPressed)
            {
                routeCheckpoint = "throw-small-player-to-second-button";
                // Steer the released player only once they can clear the side of the shelf.
                if (slot == 0 && position.y > -8.2f && body.linearVelocity.y > -15f)
                {
                    player.SetScriptedInput(1f, false);
                    return;
                }
                DriveStageOneTwoThrow(3, 0, new Vector2(23.6f, -12.3f),
                    new Vector2(25f, -12.55f), new Vector2(0.52f, 1f));
                return;
            }

            AddSmokeCheck(true, "pressed the second right-hand passage button", string.Empty);
            if (IsObjectActive(SecondScaleGate))
            {
                if (GetStageOneTwoInk() < ScaleDrawingMinimumInk)
                {
                    routeCheckpoint = "redraw-for-second-scale";
                    MoveStageOneTwoHorizontally(22.5f, 0.22f);
                    if (Mathf.Abs(position.x - 22.5f) < 1.7f && player.IsGrounded)
                        RedrawStageOneTwo(true, false);
                    return;
                }

                routeCheckpoint = "weigh-all-four-on-second-scale";
                float entry = 9.15f;
                if (position.y > -10.72f)
                    MoveStageOneTwoHorizontally(5.1f + slot * 0.85f, 0.2f);
                else if (position.x > entry + 0.28f)
                    MoveStageOneTwoHorizontally(entry, 0.22f);
                else
                    JumpStageOneTwo(0f, 0.55f);
                return;
            }

            AddSmokeCheck(true, "second scale opened its linked gate", string.Empty);
            if (IsObjectActive(LowerRoomFloor))
            {
                routeCheckpoint = "press-left-button";
                DriveToward(new Vector2(-3.9f + slot * 0.55f, -12.25f));
                return;
            }

            AddSmokeCheck(true, "left button opened the lower room", string.Empty);
            DriveStageOneTwoLowerRoom();
        }

        private void DriveStageOneTwoLowerRoom()
        {
            Vector2 position = body.position;
            reachedLowerRoom |= position.y < -16.5f;
            if (!reachedLowerRoom)
            {
                routeCheckpoint = "drop-through-middle-floor";
                MoveStageOneTwoHorizontally(14.7f, 0.2f);
                return;
            }

            bool lowerUnlocked = !IsObjectActive(LowerLockGate);
            if (lowerUnlocked)
            {
                AddSmokeCheck(true, "opened the second keyhole", string.Empty);
                DriveStageOneTwoGallery();
                return;
            }

            if (slot >= 2)
            {
                routeCheckpoint = "wait-at-lower-keyhole";
                DriveToward(new Vector2(19.1f + (slot - 2) * 1.3f, -18.2f));
                return;
            }

            if (!landedBelowLowerShaft)
            {
                landedBelowLowerShaft = position.y < -33.75f;
                if (!landedBelowLowerShaft)
                {
                    routeCheckpoint = "descend-lower-key-shaft";
                    // DRAW is on the right side of the lower corridor. Attain
                    // clearance before approaching the narrow left shaft.
                    if (GetStageOneTwoInk() >= 270f && position.y > -21f)
                    {
                        float redrawX = 28.5f + slot * 1.7f;
                        DriveToward(new Vector2(redrawX, -18.4f));
                        if (Mathf.Abs(position.x - redrawX) < 1.3f && player.IsGrounded)
                            RedrawStageOneTwo(false, true, slot == 1);
                    }
                    else
                    {
                        if (position.x > 6f && position.y > -20f)
                            DriveToward(new Vector2(4.02f, -18.6f));
                        else
                            MoveStageOneTwoHorizontally(4.02f, 0.10f);
                    }
                    return;
                }
            }

            if (!IsObjectActive(LowerJumpPad))
            {
                routeCheckpoint = "throw-small-player-to-ceiling-button";
                if (slot == 0 && position.y > -28f)
                    MoveStageOneTwoHorizontally(-1.7f, 0.08f);
                else
                    DriveStageOneTwoThrow(1, 0, new Vector2(-2.2f, -35.25f),
                        new Vector2(-1.27f, -35.25f), Vector2.up);
                return;
            }

            AddSmokeCheck(true, "ceiling button revealed the return jump pad", string.Empty);
            if (slot == 0 && TryGetObject(LowerKey, out StageEditorObject key)
                && !carry.IsHoldingTarget(key.transform))
            {
                routeCheckpoint = "pick-up-lower-key";
                if (Vector2.Distance(position, key.transform.position) < 1.7f
                    && Time.unscaledTime >= nextActionAt)
                {
                    nextActionAt = Time.unscaledTime + 0.35f;
                    carry.TryPickupForScript(key.transform);
                }
                MoveStageOneTwoHorizontally(key.transform.position.x, 0.13f);
                return;
            }

            routeCheckpoint = "return-with-lower-key";
            tookLowerJumpPad |= position.y > -18.65f;
            if (tookLowerJumpPad)
                DriveToward(new Vector2(slot == 0 ? 20.5f : 19.6f, -18.1f));
            else
                MoveStageOneTwoHorizontally(4.02f, 0.12f);
        }

        private void DriveStageOneTwoGallery()
        {
#if NICO_DRAW_AI_TEST
            Vector2 position = body.position;
            if (!IsObjectActive(GalleryGate))
            {
                carry.ScriptedWeaponAim = null;
                routeCheckpoint = "walk-to-1-2-goal";
                AddSmokeCheck(true, "cleared the balloon barrier", string.Empty);
                if (carry.IsHolding) carry.ForceDrop();
                DriveToward(new Vector2(26f, -47f));
                return;
            }

            enteredGallery |= position.y < -26f;
            if (!enteredGallery)
            {
                routeCheckpoint = "descend-to-balloon-gallery";
                MoveStageOneTwoHorizontally(position.y > -21.4f ? 16.65f : 9.83f, 0.13f);
                return;
            }

            if (slot == 1 || slot == 2)
            {
                routeCheckpoint = "stay-on-gallery-ledge";
                MoveStageOneTwoHorizontally(slot == 1 ? 6.85f : 7.55f, 0.16f);
                return;
            }

            const string firstGun = "obj_50b35e1d59554221";
            const string secondGun = "obj_0e9426a8d45e41ae";
            if (!TryGetObject(slot == 0 ? firstGun : secondGun, out StageEditorObject gunObject)) return;
            StageGun gun = gunObject.GetComponent<StageGun>();
            if (gun == null) return;
            routeCheckpoint = "pick-up-gallery-gun";
            if (!carry.IsHoldingTarget(gunObject.transform))
            {
                if (carry.IsHolding) carry.ForceDrop();
                else if (Vector2.Distance(position, gunObject.transform.position) <= 1.8f
                    && Time.unscaledTime >= nextActionAt)
                {
                    nextActionAt = Time.unscaledTime + 0.35f;
                    carry.TryPickupForScript(gunObject.transform);
                }
                Vector2 pickup = gunObject.transform.position;
                DriveToward(new Vector2(pickup.x + (position.x < pickup.x ? 0.35f : -0.35f), pickup.y));
                return;
            }

            routeCheckpoint = "shoot-gallery-balloons";
            float firingX = slot == 0 ? 13.65f : 11.9f;
            if (Mathf.Abs(position.x - firingX) > 0.3f)
            {
                DriveToward(new Vector2(firingX, -32.6f));
                return;
            }
            MoveStageOneTwoHorizontally(firingX, 0.16f);
            if (player.FacingDirection < 0)
            {
                player.SetScriptedInput(0.12f, false);
                return;
            }
            if (galleryBalloons == null || galleryBalloons.Length == 0)
                galleryBalloons = FindObjectsByType<StageBalloonTarget>(FindObjectsSortMode.None);

            BodyBuilder builder = player.GetComponent<BodyBuilder>();
            Vector3 anchor = builder.GetCarryAnchorWorld(player.FacingDirection);
            int remaining = 0;
            foreach (StageBalloonTarget balloon in galleryBalloons)
                if (balloon != null && !balloon.IsPoppedForTest) remaining++;
            lastAction = $"{remaining} balloons remaining";
            if (galleryShotTarget != null && galleryShotTarget.enabled)
            {
                galleryAim = galleryShotTarget.bounds.center;
                carry.ScriptedWeaponAim = galleryAim;
                if (Time.unscaledTime < nextActionAt) return;
                gun.UpdateHeldPose(anchor, galleryAim);
                AddSmokeCheck(true, "fired a held handgun into the balloon gallery", string.Empty);
                gun.TryFire(galleryAim);
                galleryShotTarget = null;
                return;
            }
            if (Time.unscaledTime < nextActionAt) return;
            float distance = float.PositiveInfinity;
            foreach (StageBalloonTarget balloon in galleryBalloons)
            {
                if (balloon == null || !balloon.gameObject.activeInHierarchy
                    || !balloon.TryGetComponent(out CircleCollider2D hitbox) || !hitbox.enabled) continue;
                float candidateDistance = Vector2.SqrMagnitude((Vector2)balloon.transform.position - position);
                if (candidateDistance >= distance) continue;
                Vector2 aim = hitbox.bounds.center;
                gun.UpdateHeldPose(anchor, aim);
                RaycastHit2D obstruction = Physics2D.Linecast(gun.MuzzleWorldPosition, aim, LayerMask.GetMask("Ground"));
                if (obstruction.collider != null && !obstruction.collider.isTrigger) continue;
                galleryAim = aim;
                galleryShotTarget = hitbox;
                distance = candidateDistance;
            }
            if (float.IsPositiveInfinity(distance)) return;
            carry.ScriptedWeaponAim = galleryAim;
            nextActionAt = Time.unscaledTime + 0.28f;
#endif
        }

        private void DriveStageOneTwoThrow(int throwerSlot, int receiverSlot, Vector2 launch,
            Vector2 receiverMark, Vector2 direction)
        {
            if (slot == receiverSlot)
            {
                MoveStageOneTwoHorizontally(receiverMark.x, 0.16f);
                return;
            }
            if (slot != throwerSlot)
            {
                MoveStageOneTwoHorizontally(21.6f + (slot - 1) * 0.75f, 0.2f);
                return;
            }

            PlayerController2D teammate = GetPlayerForSlot(receiverSlot);
            if (teammate == null) return;
            if (carry.IsHoldingTarget(teammate.transform))
            {
                if (Mathf.Abs(body.position.x - launch.x) > 0.23f)
                {
                    MoveStageOneTwoHorizontally(launch.x, 0.18f);
                    return;
                }
                if (player.FacingDirection < 0)
                {
                    player.SetScriptedInput(0.12f, false);
                    return;
                }
                player.SetScriptedInput(0f, false);
                if (Time.unscaledTime >= nextActionAt)
                {
                    nextActionAt = Time.unscaledTime + 0.65f;
                    float variation = (stageOneTwoThrowAttempts++ % 3 - 1) * 0.11f;
                    carry.ThrowHeldForScript(direction + Vector2.right * variation);
                }
                return;
            }

            MoveStageOneTwoHorizontally(teammate.transform.position.x - 0.45f, 0.17f);
            if (carry.IsHolding) carry.ForceDrop();
            else if (Vector2.Distance(body.position, teammate.transform.position) < 1.9f
                && Time.unscaledTime >= nextActionAt)
            {
                nextActionAt = Time.unscaledTime + 0.35f;
                carry.TryPickupForScript(teammate.transform);
            }
        }

        private float GetStageOneTwoInk() => player.GetComponent<PlayerAbilityController>().CurrentProfile.TotalInk;

        private void RedrawStageOneTwo(bool heavy, bool tiny, bool strong = false)
        {
            if (Time.unscaledTime < nextActionAt || !stageManager.CanEnterDrawingMode()) return;
            nextActionAt = Time.unscaledTime + 1.5f;
            player.SetScriptedInput(0f, false);
            stageManager.EnterDrawingMode();
            drawManager.ResetAllToDefault();
            drawManager.LoadState(CreateStageOneTwoDrawing(heavy, tiny, strong), false);
            drawManager.ConfirmDrawing();
        }

        private void MoveStageOneTwoHorizontally(float targetX, float tolerance)
        {
            float delta = targetX - body.position.x;
            player.SetScriptedInput(Mathf.Abs(delta) > tolerance ? Mathf.Sign(delta) * 0.75f : 0f, false);
        }

        private void JumpStageOneTwo(float horizontal, float cooldown)
        {
            bool jump = player.IsGrounded && Time.unscaledTime >= nextJumpAt;
            if (jump) nextJumpAt = Time.unscaledTime + cooldown;
            player.SetScriptedInput(horizontal, jump, jump);
        }

        private void DriveOverFirstScaleStep()
        {
            Vector2 position = body.position;
            StageEditorObject step = null;
            foreach (StageEditorObject marker in objects.Values)
            {
                if (marker == null || marker.type != StageObjectType.WoodBox || !marker.gameObject.activeInHierarchy) continue;
                Vector2 location = marker.transform.position;
                if (location.x >= 4f && location.x <= 8.8f && location.y > -2.6f && location.y < 0.2f
                    && (step == null || location.x > step.transform.position.x))
                {
                    step = marker;
                }
            }

            if (position.x >= 9.4f && position.y > -0.3f)
            {
                routeCheckpoint = "carry-first-key-to-lock";
                DriveToward(new Vector2(slot == 0 ? 32f : 25f + slot, 2.65f));
                return;
            }

            if (carry.IsHolding && FindStageOneTwoBox(position, true) != null)
            {
                routeCheckpoint = "place-box-on-first-scale";
                if (position.y < -2.65f || Mathf.Abs(position.x - 6.65f) > 0.34f)
                {
                    DriveOntoFirstScale(6.65f);
                }
                else if (player.FacingDirection < 0)
                {
                    player.SetScriptedInput(0.12f, false);
                }
                else
                {
                    player.SetScriptedInput(0f, false);
                    carry.ForceDrop();
                }
                return;
            }

            int crateHandler = -1;
            if (step == null || step.transform.position.x < 5.75f)
            {
                for (int otherSlot = 3; otherSlot >= 1; otherSlot--)
                {
                    PlayerController2D teammate = GetPlayerForSlot(otherSlot);
                    if (teammate == null) continue;
                    Vector2 teammatePosition = teammate.transform.position;
                    if (teammatePosition.x < 8.9f && teammatePosition.y > -6f && teammatePosition.y < 1.8f)
                    {
                        crateHandler = otherSlot;
                        break;
                    }
                }
            }
            if (step == null || crateHandler >= 0)
            {
                routeCheckpoint = "find-box-for-first-scale";
                StageEditorObject box = slot == crateHandler
                    ? step != null ? step : FindStageOneTwoBox(position, false)
                    : null;
                if (box == null)
                {
                    player.SetScriptedInput(0f, false);
                    return;
                }
                Vector2 boxPosition = box.transform.position;
                if (Vector2.Distance(position, boxPosition) < 2f && Time.unscaledTime >= nextActionAt)
                {
                    nextActionAt = Time.unscaledTime + 0.4f;
                    carry.TryPickupForScript(box.transform);
                    if (carry.IsHolding && FindStageOneTwoBox(position, true) == null) carry.ForceDrop();
                }
                DriveToward(boxPosition);
                return;
            }

            routeCheckpoint = "climb-first-scale-box";
            if (position.y < -2.75f || position.x < 4.35f && position.y < -1.5f)
            {
                DriveOntoFirstScale(5.2f);
                return;
            }

            Vector2 stepPosition = step.transform.position;
            if (position.y < -1.45f) jumpingPastFirstCrate = false;
            if (player.IsGrounded && position.y > stepPosition.y + 1.35f
                && Mathf.Abs(position.x - stepPosition.x) < 0.8f)
                jumpingPastFirstCrate = true;
            if (jumpingPastFirstCrate || position.x >= 9.15f)
            {
                DriveToward(new Vector2(12f, 2.7f));
                return;
            }

            if (position.x > stepPosition.x + 0.75f && position.y < -1.45f
                && !carry.IsHolding && Time.unscaledTime >= nextActionAt)
            {
                nextActionAt = Time.unscaledTime + 0.4f;
                carry.TryPickupForScript(step.transform);
                if (carry.IsHolding && FindStageOneTwoBox(position, true) == null) carry.ForceDrop();
            }
            if (position.y < -1.5f && player.IsGrounded) jumpingOntoFirstCrate = false;
            if (position.y > -0.8f) jumpingOntoFirstCrate = true;
            if (jumpingOntoFirstCrate)
                MoveStageOneTwoHorizontally(stepPosition.x, 0.15f);
            else if (Mathf.Abs(position.x - (stepPosition.x - 1.36f)) > 0.3f)
                MoveStageOneTwoHorizontally(stepPosition.x - 1.36f, 0.18f);
            else
                JumpStageOneTwo(0f, 0.55f);
        }

        private StageEditorObject FindStageOneTwoBox(Vector2 position, bool held)
        {
            StageEditorObject nearest = null;
            float bestDistance = float.PositiveInfinity;
            foreach (StageEditorObject marker in objects.Values)
            {
                if (marker == null || marker.type != StageObjectType.WoodBox || !marker.gameObject.activeInHierarchy) continue;
                if (held)
                {
                    if (carry.IsHoldingTarget(marker.transform)) return marker;
                    continue;
                }
                Vector2 location = marker.transform.position;
                if (location.y >= 0.8f || location.x < -0.8f || location.x > 8.8f) continue;
                float distance = Vector2.SqrMagnitude(location - position);
                if (distance >= bestDistance) continue;
                nearest = marker;
                bestDistance = distance;
            }
            return nearest;
        }

        private void MoveThroughBoxShaft(Vector2 position)
        {
            const float shaftCenter = -5.05f;
            float horizontal = Mathf.Abs(position.x - shaftCenter) > 0.18f
                ? Mathf.Sign(shaftCenter - position.x) : 0f;

            if (carry != null && Time.unscaledTime >= nextActionAt && position.y < 23.8f)
            {
                if (carry.IsHolding)
                {
                    bool heldTeammate = false;
                    for (int otherSlot = 0; otherSlot < 4; otherSlot++)
                    {
                        if (otherSlot == slot) continue;
                        PlayerController2D teammate = GetPlayerForSlot(otherSlot);
                        if (teammate != null && carry.IsHoldingTarget(teammate.transform))
                            heldTeammate = true;
                    }
                    if (heldTeammate) carry.ForceDrop();
                    else if (player.FacingDirection < 0)
                    {
                        player.SetScriptedInput(0.12f, false);
                        return;
                    }
                    else carry.ThrowHeldForScript(new Vector2(1f, 0.28f));
                    nextActionAt = Time.unscaledTime + 0.45f;
                }
                else if (Mathf.Abs(body.linearVelocity.x) < 2.2f && body.linearVelocity.y > -2f)
                {
                    carry.TryPickupForScript(objectType: StageObjectType.WoodBox);
                    nextActionAt = Time.unscaledTime + 0.28f;
                }
            }

            bool jump = position.x > -4.3f && player.IsGrounded && Mathf.Abs(body.linearVelocity.x) < 1f
                && Time.unscaledTime >= nextJumpAt;
            if (jump) nextJumpAt = Time.unscaledTime + 0.55f;
            player.SetScriptedInput(horizontal * 0.85f, jump, jump);
        }

        private DrawManager.DrawingState CreateStageOneTwoDrawing(bool heavy, bool tiny = false, bool strong = false)
        {
            DrawManager.DrawingState state = drawManager.CreateState();
            state.Species = DrawManager.Species.Human;
            state.Part = DrawManager.BodyPart.Head;
            foreach (var part in state.Points[DrawManager.Species.Human])
            {
                List<Vector2> points = part.Value;
                if (points.Count == 0) continue;
                Vector2 start = points[0];
                for (int index = 1; index < points.Count; index++)
                {
                    Vector2 offset = points[index] - start;
                    if (float.IsNaN(offset.x) || float.IsNaN(offset.y)) continue;
                    Vector2 compact = new Vector2(offset.x * (tiny ? 0.32f : 0.57f + 0.025f * slot),
                        offset.y * (tiny ? 0.27f : 0.63f));
                    points[index] = start + compact;
                }
                if (strong && (part.Key == DrawManager.BodyPart.LeftArm || part.Key == DrawManager.BodyPart.RightArm))
                {
                    float armSide = part.Key == DrawManager.BodyPart.LeftArm ? -1f : 1f;
                    for (int index = 0; index < 16; index++)
                        points.Add(start + new Vector2(armSide * 12f, index % 2 == 0 ? 13f : -13f));
                }
                if (!heavy || (part.Key != DrawManager.BodyPart.LeftLeg && part.Key != DrawManager.BodyPart.RightLeg))
                    continue;
                float side = part.Key == DrawManager.BodyPart.LeftLeg ? -1f : 1f;
                for (int index = 0; index < 11; index++)
                    points.Add(start + new Vector2(side * (6f + index * 1.6f), index % 2 == 0 ? -78f : -14f));
            }
            return state;
        }

        private void Update()
        {
            ResolveRuntimeReferences();
            if (stageManager == null || onlineManager == null || player == null || body == null) return;

            // Visual/manual four-client inspection mode only suppresses the
            // regression auto-player. Normal keyboard input remains untouched.
            if (manualReadyRoomInspectionMode) return;

            TryPrepareLobbySpecies();

            if (smokeMode)
            {
                UpdateMultiplayerSmoke();
                return;
            }

            if (stageManager.IsStageCleared)
            {
                if (clearObservedAt < 0f)
                {
                    clearObservedAt = Time.unscaledTime;
                    player.ClearScriptedInput();
                    WriteReport("CLEARED", false);
                    Debug.Log($"[PICO AI TEST] Player {slot + 1} observed stage clear.");
                }
                // Check final positions after the last fall and remote interpolation
                // have settled. The capture at the instant of clear stays in telemetry.
                float settleTime = Mathf.Max(0.6f, LocalMultiplayerDebugMode.SimulatedLatencySeconds * 2f + 0.2f);
                if (!finished && Time.unscaledTime >= clearObservedAt + settleTime)
                {
                    finished = true;
                    if (stageManager.CurrentStageId == "2-3") CheckCatEscapeClear();
                    if (stageManager.CurrentStageId == "3-3") CheckBirdGunClear();
                    if (stageManager.CurrentStageId == "4-1") CheckTurtleLaserClear();
                    if (stageManager.CurrentStageId == "4-2") CheckTurtleBlastClear();
                    if (stageManager.CurrentStageId == "4-3") CheckCrayonKingClear();
                    if (stageManager.CurrentStageId == "5-2") CheckSlimeCrateClear();
                    if (stageManager.CurrentStageId == "6-3") CheckBazookaSkywayClear();
                    if (stageManager.CurrentStageId == "7-3") CheckShieldedDescentClear();
                    if (stageManager.CurrentStageId == "9-2") CheckCoinDescentClear();
                    if (stageManager.CurrentStageId == "10-2") CheckEscortDefenseClear();
                    if (stageManager.CurrentStageId == "10-3") CheckRicochetRelayClear();
                    if (stageManager.CurrentStageId == "11-3") CheckGhostGauntletClear();
                    if (IsCoinFestival(stageManager.CurrentStageId)) CheckCoinFestivalClear();
                    if (stageManager.CurrentStageId == "13-1") CheckHumanCircuitClear();
                    if (stageManager.CurrentStageId == "14-2") CheckSeesawWeatherClear();
                    if (stageManager.CurrentStageId == "14-3") CheckUmbrellaWeatherClear();
                    if (stageManager.CurrentStageId == "15-1") CheckFlyingBossClear();
                    bool checksPassed = (stageManager.CurrentStageId != "2-2" && stageManager.CurrentStageId != "2-3"
                        && stageManager.CurrentStageId != "3-3" && stageManager.CurrentStageId != "4-1"
                        && stageManager.CurrentStageId != "4-2" && stageManager.CurrentStageId != "4-3"
                        && stageManager.CurrentStageId != "5-2" && stageManager.CurrentStageId != "6-3"
                        && stageManager.CurrentStageId != "7-3" && stageManager.CurrentStageId != "9-2"
                        && stageManager.CurrentStageId != "10-2" && stageManager.CurrentStageId != "10-3"
                        && stageManager.CurrentStageId != "11-3")
                        || smokeFailedChecks.Count == 0;
                    if (IsCoinFestival(stageManager.CurrentStageId)) checksPassed = smokeFailedChecks.Count == 0;
                    if (stageManager.CurrentStageId == "13-1") checksPassed = smokeFailedChecks.Count == 0;
                    if (stageManager.CurrentStageId == "14-2") checksPassed = smokeFailedChecks.Count == 0;
                    if (stageManager.CurrentStageId == "14-3") checksPassed = smokeFailedChecks.Count == 0;
                    if (stageManager.CurrentStageId == "15-1") checksPassed = smokeFailedChecks.Count == 0;
                    WriteReport(checksPassed ? "PASS" : "FAIL", true);
                }
                return;
            }

            bool catEscape = stageManager.CurrentStageId == "2-3";
            if ((catEscape || stageManager.CurrentStageId == "2-2") && TryPrepareCatStageReadyRoom(catEscape))
            {
                WritePeriodicReport("RUNNING");
                return;
            }

            if (stageManager.CurrentStageId == "4-1" && TryPrepareTurtleLaserStart())
            {
                WritePeriodicReport("RUNNING");
                return;
            }

            if (stageManager.CurrentStageId == "7-3" && TryPrepareDescentRole())
            {
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "10-2" && TryPrepareEscortRole())
            {
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "10-3" && TryPrepareRicochetDrawing())
            {
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "11-3" && TryPrepareGauntletDrawing())
            {
                WritePeriodicReport("RUNNING");
                return;
            }

            if (stageManager.CurrentStageId == "9-2" && TryPrepareCoinDescentBird())
            {
                WritePeriodicReport("RUNNING");
                return;
            }

            if (IsCoinFestival(stageManager.CurrentStageId) && TryPrepareFestivalDrawing())
            {
                WritePeriodicReport("RUNNING");
                return;
            }

            if (stageManager.CurrentStageId == "13-1" && TryPrepareHumanCircuitDrawing())
            {
                WritePeriodicReport("RUNNING");
                return;
            }

            if ((stageManager.CurrentStageId == "14-2" || stageManager.CurrentStageId == "14-3") && TryPrepareWeatherDrawing())
            {
                WritePeriodicReport("RUNNING");
                return;
            }

            if (!stageManager.IsGameplayActive)
            {
                player.SetScriptedInput(0f, false);
                WritePeriodicReport("RUNNING");
                return;
            }

            bool respawning = stageManager.IsPlayerRespawning(player);
            if (respawning && !wasRespawning)
            {
                deaths++;
                if (stageManager.CurrentStageId == "1-2")
                {
                    leftStartShelf = false;
                    clearedBoxShaft = false;
                    broughtShaftBox = false;
                    leavingFirstShelf = false;
                    reachedFirstScaleFloor = false;
                    movingFirstApproachBox = false;
                    steppingOntoFirstScale = false;
                    jumpingOntoFirstCrate = false;
                    jumpingPastFirstCrate = false;
                    crossedFirstScaleDeck = false;
                    enteredFirstLockReturn = false;
                    droppedToSecondRoom = false;
                    reachedLowerRoom = false;
                    landedBelowLowerShaft = false;
                    tookLowerJumpPad = false;
                    enteredGallery = false;
                }
                keyPlatformWasCarried = false;
                keyPlatformThrowReceived = false;
                recoveryUntil = 0f;
                recoveryDirection = 1;
                lastProgressAt = Time.unscaledTime;
                RecordIncident("death", "Player entered respawn state.", false);
            }
            wasRespawning = respawning;
            if (catEscape && stageManager.IsPlayerEliminated(player))
                AddSmokeCheck(false, string.Empty, "a cat was eliminated before the finish");
            if (stageManager.CurrentStageId == "4-3")
                ObserveCrayonKingState();
            if (stageManager.CurrentStageId == "5-2")
                ObserveSlimeCrateState();
            if (stageManager.CurrentStageId == "11-3")
                ObserveGhostGauntlet();
            if (!respawning && slot < 2 && definition != null
                && IsObjectActive(definition.upperButton.completionObjectId)
                && !string.IsNullOrEmpty(stageManager.GetOnlineCarrierPlayerId(player)))
                keyPlatformWasCarried = true;

            if (stageManager.CurrentStageId == "15-1")
            {
                DriveFlyingBoss();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (respawning || stageManager.IsPlayerEliminated(player) || !player.ControlsEnabled)
            {
                player.SetScriptedInput(0f, false);
                WritePeriodicReport("RUNNING");
                return;
            }

            DetectPhysicsAnomalies();
            if (stageManager.CurrentStageId == "1-2")
            {
                DriveStageOneTwo();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "2-2")
            {
                DriveStageTwoTwo();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (catEscape)
            {
                DriveCatEscape();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "3-3")
            {
                DriveBirdGunCourse();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "4-1")
            {
                DriveTurtleLaserCourse();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "4-2")
            {
                DriveTurtleBlastCourse();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "4-3")
            {
                DriveCrayonKingBattle();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "5-2")
            {
                DriveSlimeCrateCourse();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "6-3")
            {
                DriveBazookaSkyway();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "7-3")
            {
                DriveShieldedDescent();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "9-2")
            {
                DriveCoinDescent();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "10-2")
            {
                DriveEscortDefense();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "10-3")
            {
                DriveRicochetRelay();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "11-3")
            {
                DriveGhostGauntlet();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (IsCoinFestival(stageManager.CurrentStageId))
            {
                DriveCoinFestival();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "13-1")
            {
                DriveHumanCircuit();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "14-2")
            {
                DriveSeesawWeather();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (stageManager.CurrentStageId == "14-3")
            {
                DriveUmbrellaWeather();
                WritePeriodicReport("RUNNING");
                return;
            }
            if (TryPrepareRoleSpecies())
            {
                WritePeriodicReport("RUNNING");
                return;
            }
            objective = SelectObjective();
            if (objective == null)
            {
                player.SetScriptedInput(0f, false);
                WritePeriodicReport("UNSUPPORTED_STAGE");
                return;
            }

            if (TryDriveCooperativeTraversal())
            {
                WritePeriodicReport("RUNNING");
                return;
            }
            if (TryDriveKeyPlatformThrows())
            {
                WritePeriodicReport("RUNNING");
                return;
            }
            if (TryDriveBasinEscape())
            {
                WritePeriodicReport("RUNNING");
                return;
            }
            if (TryDiscardKeyObstacle())
            {
                WritePeriodicReport("RUNNING");
                return;
            }

            Vector2 target = ResolveObjectivePosition(objective);
            DriveToward(target);
            TryInsertCarriedKey();
            UpdateProgress(target);
            WritePeriodicReport("RUNNING");
        }

        private void ResolveRuntimeReferences()
        {
            if (Time.unscaledTime < nextResolveAt) return;
            nextResolveAt = Time.unscaledTime + 0.5f;
            if (stageManager == null) stageManager = FindFirstObjectByType<StageManager>();
            if (stageLoader == null) stageLoader = FindFirstObjectByType<StageLoader>();
            if (onlineManager == null) onlineManager = FindFirstObjectByType<OnlineManager>();
            if (drawManager == null) drawManager = FindFirstObjectByType<DrawManager>();
            if (stageManager == null || onlineManager == null) return;

            Transform active = stageManager.ActivePlayerTransform;
            if (active != null && (player == null || player.transform != active))
            {
                player?.ClearScriptedInput();
                player = active.GetComponent<PlayerController2D>();
                carry = active.GetComponent<PlayerCarryController>();
                body = active.GetComponent<Rigidbody2D>();
            }

            OnlineLobbyInfo lobby = onlineManager.CurrentLobby;
            if (lobby?.Players != null)
            {
                for (int i = 0; i < lobby.Players.Length; i++)
                {
                    OnlinePlayerInfo member = lobby.Players[i];
                    if (member != null && member.PlayerId == onlineManager.LocalPlayerId)
                    {
                        slot = PlayerColorPalette.GetLobbyPlayerSlot(lobby, onlineManager.LocalPlayerId);
                        break;
                    }
                }
            }
            if (slot < 0) slot = ParseSlot(GetArg(Environment.GetCommandLineArgs(), "-pico-regression-name"));

            if (definition == null || definition.stageId != stageManager.CurrentStageId)
            {
                definition = StageTestDefinition.For(stageManager.CurrentStageId);
                bestDistance = float.PositiveInfinity;
                lastProgressAt = Time.unscaledTime;
            }
            RebuildObjectIndex();

            if (smokeSubscribedManager != onlineManager)
            {
                if (smokeSubscribedManager != null)
                    smokeSubscribedManager.BodyDataReceived -= HandleSmokeBodyData;
                smokeSubscribedManager = onlineManager;
                smokeSubscribedManager.BodyDataReceived += HandleSmokeBodyData;
            }
        }

        private void HandleSmokeBodyData(OnlineBodyData data)
        {
            if (requestedRouteStage == "13-1" && data != null && !string.IsNullOrEmpty(data.Json)
                && !string.IsNullOrEmpty(data.PlayerId) && data.PlayerId != onlineManager.LocalPlayerId)
                circuitBodyPlayers.Add(data.PlayerId);
            if (!smokeMode || !smokeBodyWindowOpened || data == null
                || string.IsNullOrEmpty(data.PlayerId) || string.IsNullOrEmpty(data.Json)) return;
            if (worldOneDrawSmoke)
            {
                if (data.PlayerId == onlineManager.LocalPlayerId) return;
                worldOneReceivedDrawings[data.PlayerId] = new BodyObservation
                {
                    playerId = data.PlayerId,
                    digest = GetDrawingDigest(data.Json)
                };
            }
            smokeBodyPlayers.Add(data.PlayerId);
        }

        private static string GetDrawingDigest(string json)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(json)));
        }

        private void UpdateMultiplayerSmoke()
        {
            if (finished) return;
            if (readyRoomSmokeMode)
            {
                UpdateReadyRoomSmoke();
                return;
            }

            OnlinePlayerInfo[] roster = onlineManager.CurrentLobby?.Players;
            int rosterCount = CountValidPlayers(roster);
            if (!smokeStarted)
            {
                if (stageManager.CurrentStageId == "title" || !stageManager.IsGameplayActive)
                {
                    player.SetScriptedInput(0f, false);
                    WritePeriodicReport("WAITING_FOR_STAGE");
                    return;
                }
                if (rosterCount < smokeExpectedPlayers)
                {
                    player.SetScriptedInput(0f, false);
                    WritePeriodicReport("WAITING_FOR_ROSTER");
                    return;
                }

                smokeStarted = true;
                smokeStartedAt = Time.unscaledTime;
                smokeStartPosition = player.transform.position;
                AddSmokeCheck(rosterCount == smokeExpectedPlayers,
                    $"lobby roster is {smokeExpectedPlayers}", $"lobby roster was {rosterCount}/{smokeExpectedPlayers}");
                AddSmokeCheck(AllPlayerIdsUnique(roster), "all player IDs are unique", "duplicate or missing player ID");
                lastAction = "multiplayer smoke started";
                Debug.Log($"[PICO MULTI SMOKE] START stage={stageManager.CurrentStageId} slot={slot} roster={rosterCount}");
            }

            float elapsed = Time.unscaledTime - smokeStartedAt;
            if (soakMode)
            {
                UpdateRandomSoak(elapsed);
                return;
            }
            if (stageManager.CurrentStageId == "8-2")
                UpdateRicochetSmoke();
            if (catBombSmokeMode)
                UpdateCatBombSmoke(elapsed);
            // Confirm the drawings before walking out of the spawn redraw zone.
            float movementStart = worldOneDrawSmoke ? 9f : 2f;
            if (elapsed < movementStart)
            {
                player.SetScriptedInput(0f, false);
            }
            else if (elapsed < movementStart + 3f)
            {
                float horizontal = slot % 2 == 0 ? 1f : -1f;
                float jumpStart = movementStart + 0.5f + slot * 0.15f;
                bool jump = elapsed >= jumpStart && elapsed < jumpStart + 0.15f;
                player.SetScriptedInput(horizontal, jump, jump);
                smokeMovementDistance = Mathf.Max(
                    smokeMovementDistance,
                    Vector2.Distance(smokeStartPosition, player.transform.position));
                lastAction = jump ? "independent jump input" : $"independent move input {horizontal:+0;-0}";
            }
            else
            {
                player.SetScriptedInput(0f, false);
                if (!smokeMoveRecorded)
                {
                    smokeMoveRecorded = true;
                    smokeMovementDistance = Mathf.Max(
                        smokeMovementDistance,
                        Vector2.Distance(smokeStartPosition, player.transform.position));
                    AddSmokeCheck(smokeMovementDistance >= 0.02f,
                        $"local input moved only owned player ({smokeMovementDistance:0.00})",
                        $"owned player did not respond to scripted input ({smokeMovementDistance:0.00})");
                }
            }

            float redrawStart = worldOneDrawSmoke ? 2.5f : 7.5f;
            if (!smokeSkipRedraw && !smokeBodyWindowOpened && elapsed >= redrawStart - 1f)
            {
                smokeBodyWindowOpened = true;
                smokeBodyPlayers.Clear();
                lastAction = "opened redraw synchronization observation window";
            }

            float redrawAt = redrawStart + (smokeConcurrentRedraw ? 0f : slot * 1.5f);
            if (!smokeSkipRedraw && !smokeRedrawAttempted && elapsed >= redrawAt)
            {
                if (stageManager.CanEnterDrawingMode())
                {
                    smokeRedrawAttempted = true;
                    stageManager.EnterDrawingMode();
                    smokeRedrawEntered = stageManager.IsDrawingMode;
                    smokeControlsDisabledDuringDraw = !player.ControlsEnabled;
                    if (smokeRedrawEntered)
                    {
                        // Change only the already test-owned head/torso artwork. This
                        // exercises the normal DRAW validation, body rebuild and send path.
                        if (worldOneDrawSmoke) worldOneDrawingBefore = drawManager.ExportCurrentBodyJson();
                        drawManager.LoadState(CreateSmokeRedrawPreset(), false);
                        drawManager.ConfirmDrawing();
                        lastAction = "confirmed a unique redraw through normal DRAW commands";
                    }
                }
                else if (elapsed >= redrawAt + 5f)
                {
                    smokeRedrawAttempted = true;
                    lastAction = "redraw remained unavailable";
                }
            }

            if (smokeRedrawEntered && !stageManager.IsDrawingMode)
            {
                smokeRedrawClosed = true;
                smokeControlsRestored |= player.ControlsEnabled;
                if (worldOneDrawSmoke && !worldOneDrawingChanged)
                {
                    string json = drawManager.ExportCurrentBodyJson();
                    worldOneDrawingChanged = json != worldOneDrawingBefore;
                    if (worldOneDrawingChanged) worldOneDrawingDigest = GetDrawingDigest(json);
                }
            }

            if (!smokeScreenshotTaken && elapsed >= 15f)
            {
                smokeScreenshotTaken = true;
                ScreenCapture.CaptureScreenshot(Path.Combine(reportDirectory, $"smoke-client-{Mathf.Max(0, slot)}.png"));
            }

            float smokeDuration = stageManager.CurrentStageId == "8-2" ? 26f : 20f;
            if (elapsed < smokeDuration)
            {
                WritePeriodicReport("RUNNING_SMOKE");
                return;
            }

            if (!smokeSkipRedraw)
            {
                AddSmokeCheck(smokeRedrawEntered, "DRAW opened inside stage", "DRAW could not open inside stage");
                AddSmokeCheck(smokeControlsDisabledDuringDraw,
                    "owned player controls disabled during DRAW", "owned player controls remained active during DRAW");
                AddSmokeCheck(smokeRedrawClosed, "DRAW confirmation closed normally", "DRAW confirmation did not close");
                AddSmokeCheck(smokeControlsRestored,
                    "owned player controls restored after DRAW", "owned player controls were not restored after DRAW");
                if (worldOneDrawSmoke)
                    AddSmokeCheck(worldOneDrawingChanged, "confirmed drawing differs from the initial body",
                        "confirmed drawing did not change the initial body");
                // The Direct TCP host applies its own body locally and does not echo
                // that packet back through BodyDataReceived. Every peer body must be
                // observed; a client may additionally receive its own server echo.
                int expectedRemoteBodies = Mathf.Max(1, smokeExpectedPlayers - 1);
                AddSmokeCheck(smokeBodyPlayers.Count >= expectedRemoteBodies,
                    $"redraw bodies received for every remote player ({smokeBodyPlayers.Count}/{expectedRemoteBodies})",
                    $"redraw body synchronization reached only {smokeBodyPlayers.Count}/{expectedRemoteBodies} remote players");
            }
            AddSmokeCheck(CountObservedPlayers() == smokeExpectedPlayers,
                $"all {smokeExpectedPlayers} player avatars are observable",
                $"only {CountObservedPlayers()}/{smokeExpectedPlayers} player avatars are observable");
            AddSmokeCheck(exceptions == 0, "no Unity exceptions", $"Unity exceptions: {exceptions}");
            AddSmokeCheck(suspiciousPhysicsEvents == 0,
                "no NaN/Infinity or abnormal velocity", $"suspicious physics events: {suspiciousPhysicsEvents}");
            if (stageManager.CurrentStageId == "8-2")
            {
                AddSmokeCheck(ricochetMotionObserved,
                    "ricochet ball kept moving on this client", "ricochet ball never moved on this client");
                AddSmokeCheck(ricochetTwoBallsObserved,
                    "two simultaneous balls were synchronized", "two simultaneous balls were never observed");
                AddSmokeCheck(ricochetOneBallContinued,
                    "losing one of two balls decremented stock and continued",
                    "two-to-one ball loss did not continue play with stock decremented");
                AddSmokeCheck(ricochetRestartCountdownObserved,
                    "countdown restarted only after all active balls fell",
                    "all-ball loss did not enter the restart countdown");
                AddSmokeCheck(ricochetGameOverObserved,
                    "zero remaining balls produced game over", "zero remaining balls did not produce game over");
            }
            if (catBombSmokeMode)
            {
                AddSmokeCheck(catBombDrawingApplied,
                    "cat body was applied for the scratch test", "cat body could not be applied");
                if (slot == 1)
                    AddSmokeCheck(catBombScratchConnected,
                        "participant cat scratch connected with the bomb",
                        "participant cat scratch did not connect with the bomb");
                AddSmokeCheck(catBombExplosionObserved,
                    "cat-triggered bomb explosion synchronized to this client",
                    "cat-triggered bomb explosion was not synchronized to this client");
            }

            finished = true;
            bool passed = smokeFailedChecks.Count == 0;
            string result = passed ? "PASS" : "FAIL";
            WriteReport(result, true);
            Debug.Log($"[PICO MULTI SMOKE] {result} slot={slot} passed={smokePassedChecks.Count} failed={smokeFailedChecks.Count}");
            // The launcher closes all World 1 processes together after all reports are written.
            if (!worldOneDrawSmoke) StartCoroutine(QuitAfterSmoke());
        }

        private void UpdateRandomSoak(float elapsed)
        {
            DetectPhysicsAnomalies();

            bool settling = elapsed >= soakDurationSeconds;
            if (!settling && stageManager.IsGameplayActive
                && !stageManager.IsPlayerRespawning(player)
                && !stageManager.IsPlayerEliminated(player)
                && player.ControlsEnabled)
            {
                if (Time.unscaledTime >= soakNextMovementAt)
                {
                    int movement = soakRandom.Next(0, 5);
                    soakHorizontal = movement <= 1 ? -1f : movement >= 3 ? 1f : 0f;
                    soakJumpPressed = soakRandom.NextDouble() < 0.58;
                    soakNextMovementAt = Time.unscaledTime + 0.35f
                        + (float)soakRandom.NextDouble() * 1.65f;
                    soakMovementChanges++;
                    lastAction = soakJumpPressed
                        ? $"random move {soakHorizontal:+0;-0;0} and jump"
                        : $"random move {soakHorizontal:+0;-0;0}";
                }

                player.SetScriptedInput(soakHorizontal, soakJumpPressed, soakJumpPressed);
                soakJumpPressed = false;

                bool actionPressed = Time.unscaledTime >= soakNextActionAt;
                if (actionPressed)
                {
                    float angle = (float)(soakRandom.NextDouble() * Math.PI * 0.85 + Math.PI * 0.075);
                    Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    if (soakRandom.NextDouble() < 0.5) direction.x = -direction.x;
                    carry?.ApplyActionForScript(true, true, direction, true);
                    soakActionCount++;
                    soakNextActionAt = Time.unscaledTime + 1.5f
                        + (float)soakRandom.NextDouble() * 4.5f;
                    lastAction = carry != null && carry.IsHolding
                        ? "random F action picked up or held a target"
                        : "random F action or species ability";
                }
                else
                {
                    carry?.ApplyActionForScript(false, false, Vector2.zero, false);
                }
            }
            else
            {
                player.SetScriptedInput(0f, false);
                carry?.ApplyActionForScript(false, false, Vector2.zero, false);
            }

            if (!smokeScreenshotTaken && elapsed >= Mathf.Min(30f, soakDurationSeconds * 0.5f))
            {
                smokeScreenshotTaken = true;
                ScreenCapture.CaptureScreenshot(Path.Combine(reportDirectory,
                    $"soak-client-{Mathf.Max(0, clientInstance)}.png"));
            }

            // Leave a short quiet window so the final cross-client snapshots can
            // converge instead of comparing players in the middle of a jump.
            if (elapsed < soakDurationSeconds + 3f)
            {
                WritePeriodicReport("RUNNING_SOAK");
                return;
            }

            OnlinePlayerInfo[] roster = onlineManager.CurrentLobby?.Players;
            AddSmokeCheck(CountValidPlayers(roster) == smokeExpectedPlayers,
                $"lobby roster remained at {smokeExpectedPlayers}",
                $"lobby roster ended at {CountValidPlayers(roster)}/{smokeExpectedPlayers}");
            AddSmokeCheck(AllPlayerIdsUnique(roster),
                "all player IDs remained unique", "duplicate or missing player ID after soak");
            AddSmokeCheck(CountObservedPlayers() == smokeExpectedPlayers,
                $"all {smokeExpectedPlayers} player avatars remained observable",
                $"only {CountObservedPlayers()}/{smokeExpectedPlayers} player avatars were observable after soak");
            AddSmokeCheck(soakMovementChanges >= 3,
                $"random movement changed {soakMovementChanges} times",
                $"random movement changed only {soakMovementChanges} times");
            AddSmokeCheck(soakActionCount >= 1,
                $"random F actions ran {soakActionCount} times",
                "no random F action was executed");
            AddSmokeCheck(exceptions == 0, "no Unity exceptions", $"Unity exceptions: {exceptions}");
            AddSmokeCheck(suspiciousPhysicsEvents == 0,
                "no NaN/Infinity or abnormal velocity", $"suspicious physics events: {suspiciousPhysicsEvents}");

            finished = true;
            bool passed = smokeFailedChecks.Count == 0;
            WriteReport(passed ? "PASS" : "FAIL", true);
            Debug.Log($"[PICO RANDOM SOAK] {(passed ? "PASS" : "FAIL")} slot={slot} " +
                $"duration={soakDurationSeconds}s movements={soakMovementChanges} actions={soakActionCount}");
            StartCoroutine(QuitAfterSmoke());
        }

        private void UpdateRicochetSmoke()
        {
            StageRicochetBreakerController controller =
                FindFirstObjectByType<StageRicochetBreakerController>();
            if (controller == null) return;

            StageRicochetBall[] balls = FindObjectsByType<StageRicochetBall>(FindObjectsSortMode.None);
            if (balls.Length > 0)
            {
                Vector2 current = balls[0].transform.position;
                if (ricochetHasPreviousBallPosition
                    && Vector2.Distance(current, ricochetPreviousBallPosition) >= 0.02f)
                    ricochetMotionObserved = true;
                ricochetPreviousBallPosition = current;
                ricochetHasPreviousBallPosition = true;
            }

            if (!stageManager.IsOnlineStageHost)
            {
                ricochetTwoBallsObserved |= controller.ActiveBallCountForTest >= 2;
                ricochetOneBallContinued |= ricochetTwoBallsObserved
                    && controller.ActiveBallCountForTest == 1
                    && controller.AvailableBallCountForTest == 2
                    && controller.IsPlayingForTest;
                ricochetRestartCountdownObserved |= controller.IsCountdownForTest
                    && controller.AvailableBallCountForTest == 1;
                ricochetGameOverObserved |= controller.IsFailedForTest
                    && controller.AvailableBallCountForTest == 0;
                return;
            }

            switch (ricochetTestStep)
            {
                case 0:
                    if (!controller.IsPlayingForTest) return;
                    controller.EnsureAdditionalBallForTest();
                    if (controller.ActiveBallCountForTest < 2) return;
                    ricochetTwoBallsObserved = true;
                    ricochetNextStepAt = Time.unscaledTime + 0.8f;
                    ricochetTestStep = 1;
                    break;
                case 1:
                    if (Time.unscaledTime < ricochetNextStepAt) return;
                    controller.DropOneBallForTest();
                    ricochetNextStepAt = Time.unscaledTime + 0.8f;
                    ricochetTestStep = 2;
                    break;
                case 2:
                    if (controller.ActiveBallCountForTest == 1 && controller.IsPlayingForTest
                        && controller.AvailableBallCountForTest == 2)
                        ricochetOneBallContinued = true;
                    if (Time.unscaledTime < ricochetNextStepAt || !ricochetOneBallContinued) return;
                    controller.DropOneBallForTest();
                    ricochetTestStep = 3;
                    break;
                case 3:
                    if (!controller.IsCountdownForTest || controller.AvailableBallCountForTest != 1) return;
                    ricochetRestartCountdownObserved = true;
                    ricochetTestStep = 4;
                    break;
                case 4:
                    if (!controller.IsPlayingForTest || controller.ActiveBallCountForTest != 1) return;
                    ricochetNextStepAt = Time.unscaledTime + 0.8f;
                    ricochetTestStep = 5;
                    break;
                case 5:
                    if (Time.unscaledTime < ricochetNextStepAt) return;
                    controller.DropOneBallForTest();
                    ricochetGameOverObserved = controller.IsFailedForTest
                        && controller.AvailableBallCountForTest == 0;
                    ricochetTestStep = 6;
                    break;
                case 6:
                    ricochetGameOverObserved |= controller.IsFailedForTest
                        && controller.AvailableBallCountForTest == 0;
                    break;
            }
        }

        private void UpdateCatBombSmoke(float elapsed)
        {
            if (!catBombDrawingApplied && elapsed >= 5.5f && stageManager.CanEnterDrawingMode())
            {
                stageManager.EnterDrawingMode();
                DrawManager.DrawingState state = CreateCompactCatPreset();
                drawManager.LoadState(state, false);
                bool applied = drawManager.TryApplyDrawing(false);
                PlayerAbilityController appliedAbility = player.GetComponent<PlayerAbilityController>();
                catBombDrawingApplied = applied && appliedAbility != null
                    && appliedAbility.CurrentProfile.Species == DrawManager.Species.Cat;
                if (applied) stageManager.ConfirmDrawingMode();
                return;
            }

            PlayerAbilityController ability = player != null
                ? player.GetComponent<PlayerAbilityController>()
                : null;
            if (!catBombCreated && catBombDrawingApplied && !stageManager.IsDrawingMode
                && ability != null && ability.CurrentProfile.Species == DrawManager.Species.Cat)
            {
                StageGimmickSyncManager sync = FindFirstObjectByType<StageGimmickSyncManager>();
                GameObject root = new GameObject("ai_cat_scratch_bomb");
                if (sync != null) root.transform.SetParent(sync.transform, true);
                int facing = player.FacingDirection == 0 ? 1 : player.FacingDirection;
                root.transform.position = player.transform.position + Vector3.right * facing * 1.15f;
                Rigidbody2D bombBody = root.AddComponent<Rigidbody2D>();
                bombBody.bodyType = RigidbodyType2D.Static;
                CircleCollider2D bombCollider = root.AddComponent<CircleCollider2D>();
                bombCollider.radius = 0.32f;
                StageEditorObject marker = root.AddComponent<StageEditorObject>();
                marker.objectId = "ai_cat_scratch_bomb";
                marker.type = StageObjectType.Bomb;
                catBomb = root.AddComponent<StageBomb>();
                catBomb.Configure(false, 60f);
                catBombCreated = true;
                catBombCreatedAt = Time.unscaledTime;
                return;
            }

            if (catBombCreated && !catBombExplosionObserved && catBomb == null)
                catBombExplosionObserved = true;
            if (slot == 1 && catBombCreated && !catBombScratchConnected
                && Time.unscaledTime - catBombCreatedAt >= 1f && catBomb != null)
            {
                catBombScratchConnected = carry != null && carry.TryCatScratchForTest();
            }
        }

        private void UpdateReadyRoomSmoke()
        {
            OnlinePlayerInfo[] roster = onlineManager.CurrentLobby?.Players;
            int rosterCount = CountValidPlayers(roster);
            if (!smokeStarted)
            {
                if (stageManager.CurrentStageId != "9-1" || !stageManager.IsChallengeReadyRoomActive)
                {
                    player.SetScriptedInput(0f, false);
                    WritePeriodicReport("WAITING_FOR_9_3_READY_ROOM");
                    return;
                }

                smokeStarted = true;
                smokeStartedAt = Time.unscaledTime;
                smokeStartPosition = player.transform.position;
                smokeBodyWindowOpened = true;
                smokeBodyPlayers.Clear();
                AddSmokeCheck(rosterCount == smokeExpectedPlayers,
                    $"lobby roster is {smokeExpectedPlayers}", $"lobby roster was {rosterCount}/{smokeExpectedPlayers}");
                AddSmokeCheck(AllPlayerIdsUnique(roster), "all player IDs are unique", "duplicate or missing player ID");
                lastAction = "9-1 ready-room smoke started";
                Debug.Log($"[PICO READY ROOM SMOKE] START slot={slot} roster={rosterCount}");
            }

            float elapsed = Time.unscaledTime - smokeStartedAt;
            player.SetScriptedInput(0f, false);
            StageChallengeReadyRoomController activeReadyRoom =
                FindFirstObjectByType<StageChallengeReadyRoomController>();
            if (activeReadyRoom != null)
                readyRoomMonitorVisible |= activeReadyRoom.IsTopMonitorFullyVisibleForTest();
            float fallAt = 1f + Mathf.Max(0, slot) * 2f;
            if (!readyRoomFallForced && elapsed >= fallAt && activeReadyRoom != null)
            {
                readyRoomFallForced = true;
                body.position += Vector2.down * 24f;
                body.linearVelocity = Vector2.zero;
                player.transform.position = body.position;
                Physics2D.SyncTransforms();
                stageManager.RespawnFromHazard(player);
                lastAction = "forced a lower-room fall to verify safe respawn";
            }
            if (readyRoomFallForced)
            {
                readyRoomRespawnSeen |= stageManager.IsPlayerRespawning(player);
                if (readyRoomRespawnSeen && !stageManager.IsPlayerRespawning(player)
                    && activeReadyRoom != null
                    && activeReadyRoom.IsLocalPlayerInsideAssignedRoomForTest())
                {
                    if (readyRoomRespawnStableSince < 0f)
                        readyRoomRespawnStableSince = Time.unscaledTime;
                    readyRoomRespawnRecovered = Time.unscaledTime - readyRoomRespawnStableSince >= 0.75f;
                }
                else if (stageManager.IsPlayerRespawning(player)
                    || activeReadyRoom == null
                    || !activeReadyRoom.IsLocalPlayerInsideAssignedRoomForTest())
                {
                    readyRoomRespawnStableSince = -1f;
                }
            }

            float redrawAt = 10f + Mathf.Max(0, slot) * 0.75f;
            if (!smokeRedrawAttempted && readyRoomRespawnRecovered && elapsed >= redrawAt)
            {
                smokeRedrawAttempted = true;
                if (stageManager.IsChallengeReadyRoomActive && stageManager.CanEnterDrawingMode())
                {
                    stageManager.EnterDrawingMode();
                    smokeRedrawEntered = stageManager.IsDrawingMode;
                    smokeControlsDisabledDuringDraw = !player.ControlsEnabled;
                    if (smokeRedrawEntered)
                    {
                        drawManager.LoadState(CreateReadyRoomSlimePreset(), false);
                        readyRoomRedrawApplied = drawManager.TryApplyDrawing(true);
                        if (readyRoomRedrawApplied)
                        {
                            stageManager.ConfirmDrawingMode();
                            lastAction = "confirmed a large unique slime in the 9-1 ready room";
                        }
                        else
                        {
                            lastAction = "9-1 ready-room slime redraw was rejected";
                        }
                    }
                }
            }

            if (smokeRedrawEntered && !stageManager.IsDrawingMode)
            {
                smokeRedrawClosed = true;
                smokeControlsRestored |= player.ControlsEnabled;
            }

            // Keep automatic ready placement paused until both the forced respawn
            // and the normal DRAW fit coroutine have completed.
            if (!readyRoomAutoReadyReleased && smokeRedrawClosed && readyRoomRespawnRecovered)
            {
                readyRoomAutoReadyReleased = true;
                HoldRegressionReadyRoomAutoReady = false;
                lastAction = "released physical ready-button automation after redraw fit completed";
            }

            if (readyRoomAutoReadyReleased && stageManager.IsChallengeReadyRoomActive)
            {
                StageChallengeReadyRoomController readyRoom =
                    FindFirstObjectByType<StageChallengeReadyRoomController>();
                bool onAssignedButton = readyRoom != null
                    && readyRoom.IsLocalPlayerOnAssignedButtonForTest();
                if (onAssignedButton)
                {
                    smokeReadyButtonSeen = true;
                }
                else if (smokeReadyButtonSeen)
                {
                    smokeReadyButtonDisplaced = true;
                }
            }

            if (!stageManager.IsChallengeReadyRoomActive && readyRoomAutoReadyReleased)
            {
                readyRoomLaunchObserved = true;
                // Reaching launch means this owner recovered into its booth and
                // physically reached the assigned ready button. The last player
                // can launch before the extra stability observation window ends.
                if (readyRoomRespawnSeen) readyRoomRespawnRecovered = true;
            }

            if (!smokeScreenshotTaken && elapsed >= 12f)
            {
                smokeScreenshotTaken = true;
                ScreenCapture.CaptureScreenshot(Path.Combine(reportDirectory,
                    $"ready-room-smoke-client-{Mathf.Max(0, slot)}.png"));
            }

            if (elapsed < 32f)
            {
                WritePeriodicReport("RUNNING_READY_ROOM_SMOKE");
                return;
            }

            AddSmokeCheck(smokeRedrawEntered,
                "DRAW opened in the 9-1 ready room", "DRAW could not open in the 9-1 ready room");
            AddSmokeCheck(readyRoomRedrawApplied,
                "large slime passed normal DRAW validation", "large slime was rejected by normal DRAW validation");
            AddSmokeCheck(smokeControlsDisabledDuringDraw,
                "owned player controls disabled during DRAW", "owned player controls remained active during DRAW");
            AddSmokeCheck(smokeRedrawClosed,
                "ready-room redraw fit completed and DRAW closed", "ready-room redraw fit did not close DRAW");
            AddSmokeCheck(smokeControlsRestored,
                "owned player controls restored after DRAW", "owned player controls were not restored after DRAW");
            AddSmokeCheck(readyRoomMonitorVisible,
                "top monitor stayed fully visible from the lower room",
                "top monitor was clipped while viewing the lower room");
            AddSmokeCheck(readyRoomRespawnSeen && readyRoomRespawnRecovered,
                "falling from the ready room respawned inside the assigned room",
                readyRoomRespawnSeen
                    ? "ready-room respawn did not return inside the assigned room"
                    : "forced ready-room fall never entered respawn");
            AddSmokeCheck(readyRoomLaunchObserved,
                "all four ready buttons launched stage 9-1", "four-player ready flow did not launch stage 9-1");
            bool shouldHaveWaitedForLaterRedraw = slot >= 0 && slot < smokeExpectedPlayers - 1;
            AddSmokeCheck(!smokeReadyButtonDisplaced
                    && (!shouldHaveWaitedForLaterRedraw || smokeReadyButtonSeen),
                "ready player stayed on its button while later redraws resized the rooms",
                smokeReadyButtonDisplaced
                    ? "a later redraw pulled the ready player off its button"
                    : "the ready player never reached its assigned button before the later redraw");
            int expectedRemoteBodies = Mathf.Max(1, smokeExpectedPlayers - 1);
            AddSmokeCheck(smokeBodyPlayers.Count >= expectedRemoteBodies,
                $"slime redraw bodies received for every remote player ({smokeBodyPlayers.Count}/{expectedRemoteBodies})",
                $"slime redraw synchronization reached only {smokeBodyPlayers.Count}/{expectedRemoteBodies} remote players");
            PlayerObservation[] observed = ObservePlayers();
            int slimeCount = 0;
            for (int i = 0; i < observed.Length; i++)
                if (observed[i].species == DrawManager.Species.Slime.ToString()) slimeCount++;
            AddSmokeCheck(slimeCount == smokeExpectedPlayers,
                $"all {smokeExpectedPlayers} clients agree on slime bodies",
                $"only {slimeCount}/{smokeExpectedPlayers} observed bodies were slime");
            AddSmokeCheck(exceptions == 0, "no Unity exceptions", $"Unity exceptions: {exceptions}");
            AddSmokeCheck(suspiciousPhysicsEvents == 0,
                "no NaN/Infinity or abnormal velocity", $"suspicious physics events: {suspiciousPhysicsEvents}");

            finished = true;
            bool passed = smokeFailedChecks.Count == 0;
            WriteReport(passed ? "PASS" : "FAIL", true);
            Debug.Log($"[PICO READY ROOM SMOKE] {(passed ? "PASS" : "FAIL")} slot={slot} " +
                $"passed={smokePassedChecks.Count} failed={smokeFailedChecks.Count}");
            StartCoroutine(QuitAfterSmoke());
        }

        private DrawManager.DrawingState CreateReadyRoomSlimePreset()
        {
            DrawManager.DrawingState state = drawManager.CreateState();
            state.Species = DrawManager.Species.Slime;
            state.Part = DrawManager.BodyPart.SlimeBody;
            if (!state.Points.TryGetValue(DrawManager.Species.Slime,
                    out Dictionary<DrawManager.BodyPart, List<Vector2>> slime)
                || !slime.TryGetValue(DrawManager.BodyPart.SlimeBody, out List<Vector2> points)
                || points == null || points.Count == 0)
            {
                return state;
            }

            Vector2 center = Vector2.zero;
            int finiteCount = 0;
            for (int i = 0; i < points.Count; i++)
            {
                if (float.IsNaN(points[i].x) || float.IsNaN(points[i].y)) continue;
                center += points[i];
                finiteCount++;
            }
            if (finiteCount == 0) return state;
            center /= finiteCount;

            float scale = 0.35f + Mathf.Max(0, slot) * 0.025f;
            float wobble = 0.05f + Mathf.Max(0, slot) * 0.02f;
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 point = points[i];
                if (float.IsNaN(point.x) || float.IsNaN(point.y)) continue;
                point = center + (point - center) * scale;
                point.x += Mathf.Sin(i * 1.7f + slot) * wobble;
                point.y += Mathf.Cos(i * 1.3f + slot * 0.7f) * wobble * 0.55f;
                points[i] = point;
            }
            return state;
        }

        private IEnumerator QuitAfterSmoke()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit(smokeFailedChecks.Count == 0 ? 0 : 2);
        }

        private DrawManager.DrawingState CreateSmokeRedrawPreset()
        {
            DrawManager.DrawingState state = drawManager.CreateState();
            DrawManager.BodyPart[] parts = DrawManager.GetPartsForSpecies(state.Species);
            DrawManager.BodyPart part = state.Species == DrawManager.Species.Slime
                ? DrawManager.BodyPart.SlimeBody
                : DrawManager.BodyPart.Head;
            bool found = false;
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] != part) continue;
                found = true;
                break;
            }
            if (!found && parts.Length > 0) part = parts[0];
            state.Part = part;

            if (!state.Points.TryGetValue(state.Species, out Dictionary<DrawManager.BodyPart, List<Vector2>> species)
                || !species.TryGetValue(part, out List<Vector2> points) || points == null)
                return state;

            if (worldOneDrawSmoke)
            {
                ApplyWorldOneSilhouette(points);
                return state;
            }

            float wobble = 0.25f + Mathf.Max(0, slot) * 0.1f;
            if (points.Count <= 2 && points.Count > 0)
            {
                Vector2 first = points[0];
                Vector2 last = points[points.Count - 1];
                points.Insert(1, (first + last) * 0.5f + new Vector2(wobble, -wobble));
            }
            else
            {
                // Preserve both connection endpoints and add a small, unmistakable
                // hand-drawn wobble to the existing species-specific part.
                for (int i = 1; i < points.Count - 1; i++)
                {
                    Vector2 point = points[i];
                    point.x += (i % 2 == 0 ? wobble : -wobble);
                    point.y += (i % 3 == 0 ? wobble * 0.6f : -wobble * 0.35f);
                    points[i] = point;
                }
            }
            return state;
        }

        private void ApplyWorldOneSilhouette(List<Vector2> points)
        {
            if (points.Count < 2) return;
            Vector2 anchor = points[0];
            if (float.IsNaN(anchor.x) || float.IsNaN(anchor.y)) return;
            if (points.Count == 2)
                points.Insert(1, (anchor + points[1]) * 0.5f + Vector2.up * (4f + slot * 2f));

            // Preserve the endpoints while sampling narrow, low, tall and asymmetric heads.
            for (int i = 1; i < points.Count - 1; i++)
            {
                Vector2 offset = points[i] - anchor;
                if (float.IsNaN(offset.x) || float.IsNaN(offset.y)) continue;
                switch (slot)
                {
                    case 0: offset.x *= 0.70f; break;
                    case 1: offset.y *= 0.72f; break;
                    case 2: offset.y *= 1.20f; break;
                    default: offset.x += offset.y * 0.4f; break;
                }
                points[i] = anchor + offset;
            }
        }

        private void AddSmokeCheck(bool passed, string passText, string failText)
        {
            List<string> target = passed ? smokePassedChecks : smokeFailedChecks;
            string value = passed ? passText : failText;
            if (!target.Contains(value)) target.Add(value);
        }

        private int CountObservedPlayers()
        {
            PlayerObservation[] observations = ObservePlayers();
            int count = 0;
            for (int i = 0; i < observations.Length; i++)
                if (observations[i].species != "Missing") count++;
            return count;
        }

        private static int CountValidPlayers(OnlinePlayerInfo[] players)
        {
            if (players == null) return 0;
            int count = 0;
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && !string.IsNullOrEmpty(players[i].PlayerId)) count++;
            return count;
        }

        private static bool AllPlayerIdsUnique(OnlinePlayerInfo[] players)
        {
            if (players == null || players.Length == 0) return false;
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < players.Length; i++)
            {
                string id = players[i]?.PlayerId;
                if (string.IsNullOrEmpty(id) || !ids.Add(id)) return false;
            }
            return true;
        }

        private bool TryPrepareRoleSpecies()
        {
            if (definition == null || drawManager == null || roleSpeciesAttempted
                || slot != 2
                || IsObjectActive(definition.firstButton.completionObjectId)
                || HasStrongThrowProfile())
                return false;

            if (!stageManager.CanEnterDrawingMode()) return false;
            roleSpeciesAttempted = true;
            stageManager.EnterDrawingMode();
            drawManager.ResetAllToDefault();
            drawManager.LoadState(CreateStrongThrowHumanPreset(), false);
            drawManager.ConfirmDrawing();
            lastAction = "load and confirm strong-arm human preset through DRAW commands";
            return true;
        }

        private void TryPrepareLobbySpecies()
        {
            if ((lobbySpeciesAttempted && lobbyPreparedSlot == slot) || drawManager == null
                || stageManager.CurrentStageId != "title")
                return;
            // The regression lobby can restore the title player's drawing on
            // entry. Submit the descent preset after that transition.
            if (!smokeMode && (requestedRouteStage == "9-2" || requestedRouteStage == "10-2"
                    || requestedRouteStage == "10-3" || requestedRouteStage == "11-3" || IsCoinFestival(requestedRouteStage))
                && onlineManager.State != OnlineConnectionState.InLobby)
                return;

            lobbySpeciesAttempted = true;
            lobbyPreparedSlot = slot;
            if (!smokeMode) drawManager.ResetAllToDefault();
            DrawManager.DrawingState lobbyState;
            if (!smokeMode && requestedRouteStage == "1-2")
            {
                lobbyState = CreateStageOneTwoDrawing(false);
            }
            else if (!smokeMode && requestedRouteStage == "2-2")
            {
                lobbyState = slot == 0
                    ? CreateStageOneTwoDrawing(false, strong: true)
                    : CreateCompactCatPreset(0.4f + slot * 0.05f, fastBackLegs: true);
            }
            else if (!smokeMode && requestedRouteStage == "2-3")
            {
                lobbyState = CreateCompactCatPreset(0.4f + slot * 0.05f, fastBackLegs: true, longScratch: true);
            }
            else if (!smokeMode && (requestedRouteStage == "3-3" || requestedRouteStage == "6-3"))
            {
                lobbyState = slot < 2 ? CreateStageOneTwoDrawing(false) : CreateLongGlideBirdDrawing();
            }
            else if (!smokeMode && requestedRouteStage == "4-1")
            {
                lobbyState = CreateLaserTurtleDrawing(false);
            }
            else if (!smokeMode && requestedRouteStage == "4-2")
            {
                lobbyState = slot == 3 ? CreateLaserTurtleDrawing(false) : CreateStageOneTwoDrawing(heavy: slot == 1);
            }
            else if (!smokeMode && requestedRouteStage == "4-3")
            {
                lobbyState = slot == 3 ? CreateKingShieldTurtle() : CreateStageOneTwoDrawing(false);
            }
            else if (!smokeMode && requestedRouteStage == "5-2")
            {
                lobbyState = CreateCrateSlimeDrawing();
            }
            else if (!smokeMode && requestedRouteStage == "7-3")
            {
                lobbyState = slot < 2 ? CreateLongGlideBirdDrawing() : CreateDescentTurtleDrawing();
            }
            else if (!smokeMode && requestedRouteStage == "9-2")
            {
                lobbyState = CreateCoinDescentBirdDrawing();
            }
            else if (!smokeMode && requestedRouteStage == "10-2")
            {
                lobbyState = CreateEscortDrawing();
            }
            else if (!smokeMode && requestedRouteStage == "10-3")
            {
                lobbyState = CreateRicochetRelayDrawing();
            }
            else if (!smokeMode && requestedRouteStage == "11-3")
            {
                lobbyState = CreateStageOneTwoDrawing(false, tiny: true, strong: slot >= 2);
            }
            else if (!smokeMode && IsCoinFestival(requestedRouteStage))
            {
                lobbyState = CreateFestivalDrawing();
            }
            else if (!smokeMode && requestedRouteStage == "13-1")
            {
                lobbyState = CreateStageOneTwoDrawing(false, tiny: true);
            }
            else if (!smokeMode && (requestedRouteStage == "14-2" || requestedRouteStage == "14-3"))
            {
                lobbyState = CreateWeatherDrawing();
            }
            else if (!smokeMode && requestedRouteStage == "15-1")
            {
                lobbyState = slot == 0 ? CreateStageOneTwoDrawing(false)
                    : slot == 1 ? CreateCompactCatPreset(0.45f, fastBackLegs: true)
                    : slot == 3 ? CreateLaserTurtleDrawing(false) : drawManager.CreateState();
                if (slot == 2) lobbyState.Species = DrawManager.Species.Bird;
            }
            else if (catBombSmokeMode)
            {
                lobbyState = CreateCompactCatPreset();
            }
            else
            {
                lobbyState = !smokeMode && (slot == 2 || slot == 3)
                    ? CreateStrongThrowHumanPreset(slot == 3)
                    : CreateFunnyHumanPreset(slot);
            }
            drawManager.LoadState(lobbyState, false);
            bool applied = drawManager.TryApplyDrawing();
            lastAction = applied
                ? $"load and confirm lobby preset {slot + 1} before stage start"
                : $"lobby preset {slot + 1} was rejected";
        }

        private DrawManager.DrawingState CreateCompactCatPreset(float scale = 0.45f, bool fastBackLegs = false,
            bool longScratch = false)
        {
            DrawManager.DrawingState state = drawManager.CreateState();
            state.Species = DrawManager.Species.Cat;
            state.Part = DrawManager.BodyPart.Torso;
            if (!state.Points.TryGetValue(DrawManager.Species.Cat,
                    out Dictionary<DrawManager.BodyPart, List<Vector2>> parts))
                return state;

            foreach (KeyValuePair<DrawManager.BodyPart, List<Vector2>> pair in parts)
            {
                List<Vector2> points = pair.Value;
                if (points == null || points.Count == 0) continue;
                Vector2 center = Vector2.zero;
                int count = 0;
                for (int i = 0; i < points.Count; i++)
                {
                    if (float.IsNaN(points[i].x) || float.IsInfinity(points[i].x)
                        || float.IsNaN(points[i].y) || float.IsInfinity(points[i].y)) continue;
                    center += points[i];
                    count++;
                }
                if (count == 0) continue;
                center /= count;
                Vector2 shrinkOrigin = fastBackLegs && pair.Key != DrawManager.BodyPart.Torso ? points[0] : center;
                for (int i = 0; i < points.Count; i++)
                {
                    if (float.IsNaN(points[i].x) || float.IsInfinity(points[i].x)
                        || float.IsNaN(points[i].y) || float.IsInfinity(points[i].y)) continue;
                    points[i] = shrinkOrigin + (points[i] - shrinkOrigin) * scale;
                }
                bool backLeg = pair.Key == DrawManager.BodyPart.LeftBackLeg || pair.Key == DrawManager.BodyPart.RightBackLeg;
                bool frontLeg = pair.Key == DrawManager.BodyPart.LeftFrontLeg || pair.Key == DrawManager.BodyPart.RightFrontLeg;
                if (fastBackLegs && backLeg || longScratch && frontLeg)
                {
                    Vector2 legCenter = shrinkOrigin + (center - shrinkOrigin) * scale;
                    int extraLegPoints = longScratch && backLeg ? 8 : 6;
                    for (int i = 0; i < extraLegPoints; i++)
                        points.Add(legCenter + new Vector2((i - 2.5f) * 4f, (i % 2 == 0 ? 1f : -1f) * 29f));
                }
            }
            return state;
        }

        private bool HasStrongThrowProfile()
        {
            PlayerAbilityController ability = player != null
                ? player.GetComponent<PlayerAbilityController>()
                : null;
            return ability != null && ability.CurrentProfile.Species == DrawManager.Species.Human
                && ability.CurrentProfile.ArmInk >= 80f;
        }

        private DrawManager.DrawingState CreateStrongThrowHumanPreset(bool maximumStrength = false)
        {
            DrawManager.DrawingState state = drawManager.CreateState();
            state.Species = DrawManager.Species.Human;
            state.Part = DrawManager.BodyPart.LeftArm;
            ApplyFunnyTorsoAndHead(state, slot);
            Dictionary<DrawManager.BodyPart, List<Vector2>> human =
                state.Points[DrawManager.Species.Human];
            human[DrawManager.BodyPart.LeftArm] = new List<Vector2>
            {
                new Vector2(0f, 15f), new Vector2(-25f, 35f),
                new Vector2(-5f, -30f), new Vector2(-30f, 30f),
                new Vector2(-5f, -35f)
            };
            human[DrawManager.BodyPart.RightArm] = new List<Vector2>
            {
                new Vector2(0f, 15f), new Vector2(25f, 35f),
                new Vector2(5f, -30f), new Vector2(30f, 30f),
                new Vector2(5f, -35f)
            };
            if (maximumStrength)
            {
                human[DrawManager.BodyPart.LeftArm].AddRange(new[]
                {
                    new Vector2(-25f, 34f), new Vector2(-3f, -34f), new Vector2(-22f, 30f)
                });
                human[DrawManager.BodyPart.RightArm].AddRange(new[]
                {
                    new Vector2(25f, 34f), new Vector2(3f, -34f), new Vector2(22f, 30f)
                });
            }
            // Keep the stroke lengths and start each arm at its normal DRAW socket.
            List<Vector2> left = human[DrawManager.BodyPart.LeftArm];
            List<Vector2> right = human[DrawManager.BodyPart.RightArm];
            Vector2 leftOffset = new Vector2(115f, 0f) - left[0];
            Vector2 rightOffset = new Vector2(-115f, 0f) - right[0];
            for (int i = 0; i < left.Count; i++) left[i] += leftOffset;
            for (int i = 0; i < right.Count; i++) right[i] += rightOffset;
            return state;
        }

        private DrawManager.DrawingState CreateFunnyHumanPreset(int appearanceSlot)
        {
            DrawManager.DrawingState state = drawManager.CreateState();
            state.Species = DrawManager.Species.Human;
            state.Part = DrawManager.BodyPart.Head;
            ApplyFunnyTorsoAndHead(state, appearanceSlot);
            return state;
        }

        private static void ApplyFunnyTorsoAndHead(
            DrawManager.DrawingState state, int appearanceSlot)
        {
            Dictionary<DrawManager.BodyPart, List<Vector2>> human =
                state.Points[DrawManager.Species.Human];
            switch (Mathf.Clamp(appearanceSlot, 0, 3))
            {
                case 0:
                    // Pear body with a tiny three-point crown.
                    human[DrawManager.BodyPart.Torso] = new List<Vector2>
                    {
                        new Vector2(0f, 70f), new Vector2(-22f, 66f),
                        new Vector2(-42f, -62f), new Vector2(38f, -68f),
                        new Vector2(24f, 64f), new Vector2(0f, 70f)
                    };
                    human[DrawManager.BodyPart.Head] = new List<Vector2>
                    {
                        new Vector2(0f, -70f), new Vector2(-48f, -62f),
                        new Vector2(-42f, 14f), new Vector2(-8f, -2f),
                        new Vector2(4f, 26f), new Vector2(18f, 0f),
                        new Vector2(48f, 18f), new Vector2(48f, -60f),
                        new Vector2(0f, -70f)
                    };
                    break;
                case 1:
                    // Crooked hourglass with an oversized sideways nose.
                    human[DrawManager.BodyPart.Torso] = new List<Vector2>
                    {
                        new Vector2(0f, 70f), new Vector2(-38f, 62f),
                        new Vector2(-19f, 0f), new Vector2(-38f, -66f),
                        new Vector2(35f, -69f), new Vector2(18f, 0f),
                        new Vector2(40f, 60f), new Vector2(0f, 70f)
                    };
                    human[DrawManager.BodyPart.Head] = new List<Vector2>
                    {
                        new Vector2(0f, -70f), new Vector2(-42f, -62f),
                        new Vector2(-48f, 16f), new Vector2(8f, 22f),
                        new Vector2(56f, 4f), new Vector2(30f, -12f),
                        new Vector2(44f, -60f),
                        new Vector2(0f, -70f)
                    };
                    break;
                case 2:
                    // Tiny dented trophy body and a cheap cat-ear head leave
                    // enough ink for this role's deliberately oversized arms.
                    human[DrawManager.BodyPart.Torso] = new List<Vector2>
                    {
                        new Vector2(0f, 70f), new Vector2(-20f, 58f),
                        new Vector2(-18f, -60f), new Vector2(18f, -60f),
                        new Vector2(20f, 58f),
                        new Vector2(0f, 70f)
                    };
                    human[DrawManager.BodyPart.Head] = new List<Vector2>
                    {
                        new Vector2(0f, -70f), new Vector2(-30f, -58f),
                        new Vector2(-24f, 4f), new Vector2(0f, 24f),
                        new Vector2(24f, 4f), new Vector2(30f, -58f),
                        new Vector2(0f, -70f)
                    };
                    break;
                default:
                    // Squashed body and lopsided lightning-bolt hair.
                    human[DrawManager.BodyPart.Torso] = new List<Vector2>
                    {
                        new Vector2(0f, 70f), new Vector2(-36f, 65f),
                        new Vector2(-44f, -58f), new Vector2(30f, -70f),
                        new Vector2(42f, -8f), new Vector2(24f, 62f),
                        new Vector2(0f, 70f)
                    };
                    human[DrawManager.BodyPart.Head] = new List<Vector2>
                    {
                        new Vector2(0f, -70f), new Vector2(-50f, -55f),
                        new Vector2(-42f, 16f), new Vector2(-8f, 2f),
                        new Vector2(8f, 28f), new Vector2(20f, 0f),
                        new Vector2(52f, 16f), new Vector2(44f, -60f),
                        new Vector2(0f, -70f)
                    };
                    break;
            }
        }

        private void RebuildObjectIndex()
        {
            objects.Clear();
            Transform root = stageLoader != null ? stageLoader.LoadedStageRoot : null;
            if (root == null) return;
            StageEditorObject[] markers = root.GetComponentsInChildren<StageEditorObject>(true);
            for (int i = 0; i < markers.Length; i++)
            {
                StageEditorObject marker = markers[i];
                if (marker != null && !string.IsNullOrEmpty(marker.objectId))
                    objects[marker.objectId] = marker;
            }
        }

        private StageObjective SelectObjective()
        {
            if (definition == null) return null;
            if (!IsObjectActive(definition.firstButton.completionObjectId))
                return slot == definition.firstButton.roleSlot ? definition.firstButton : definition.waitAtStart;
            if (!IsObjectActive(definition.upperButton.completionObjectId))
                return slot == definition.upperButton.roleSlot ? definition.upperButton : definition.waitAtBridge;

            bool firstWall = IsObjectActive(definition.firstKey.completionObjectId);
            bool secondWall = IsObjectActive(definition.secondKey.completionObjectId);
            if (firstWall && slot == definition.firstKey.roleSlot) return definition.firstKey;
            if (secondWall && slot == definition.secondKey.roleSlot) return definition.secondKey;
            if (firstWall || secondWall) return definition.waitForKeys;
            return definition.goal;
        }

        private bool TryDriveCooperativeTraversal()
        {
            if (definition == null) return false;
            if (!IsObjectActive(definition.firstButton.completionObjectId))
            {
                firstBridgeSeenAt = -1f;
                return DriveFirstFriendThrow();
            }
            if (firstBridgeSeenAt < 0f)
                firstBridgeSeenAt = Time.unscaledTime;
            if (Time.unscaledTime - firstBridgeSeenAt < 3f)
            {
                player.SetScriptedInput(0f, false);
                lastAction = "wait for revealed bridge to finish extending";
                return true;
            }
            if (!IsObjectActive(definition.upperButton.completionObjectId))
                return DriveUpperFriendThrow();
            return false;
        }

        private bool TryPreparePrecisionThrowProfile()
        {
            if (slot != 2 || precisionRedrawCompleted) return false;
            if (precisionRedrawStarted) return true;

            PlayerAbilityController ability = player != null
                ? player.GetComponent<PlayerAbilityController>()
                : null;
            if (ability == null || ability.CurrentProfile.ArmInk <= 45f)
            {
                precisionRedrawCompleted = true;
                return false;
            }
            if (drawManager == null) return true;
            if (!stageManager.CanEnterDrawingMode())
            {
                DriveToward(new Vector2(18.5f, 13.5f));
                lastAction = "leave jump pad and land before precision redraw";
                return true;
            }

            precisionRedrawStarted = true;
            StartCoroutine(ApplyPrecisionThrowProfile());
            lastAction = "open DRAW to replace strong arms after first bridge";
            return true;
        }

        private IEnumerator ApplyPrecisionThrowProfile()
        {
            stageManager.EnterDrawingMode();
            yield return null;
            yield return new WaitForSecondsRealtime(0.15f);
            drawManager.LoadState(CreatePrecisionThrowHumanPreset(), false);
            yield return null;
            drawManager.ConfirmDrawing();
            precisionRedrawCompleted = true;
            lastAction = "confirmed normal arms for controlled cooperative throws";
        }

        private DrawManager.DrawingState CreatePrecisionThrowHumanPreset()
        {
            DrawManager.DrawingState state = drawManager.CreateState();
            state.Species = DrawManager.Species.Human;
            state.Part = DrawManager.BodyPart.LeftArm;
            Dictionary<DrawManager.BodyPart, List<Vector2>> human =
                state.Points[DrawManager.Species.Human];
            human[DrawManager.BodyPart.LeftArm] = new List<Vector2>
            {
                new Vector2(115f, 0f), new Vector2(20f, -24f)
            };
            human[DrawManager.BodyPart.RightArm] = new List<Vector2>
            {
                new Vector2(-115f, 0f), new Vector2(-20f, -24f)
            };
            return state;
        }

        private bool DriveFirstFriendThrow()
        {
            PlayerController2D receiver = GetPlayerForSlot(3);
            Rigidbody2D receiverBody = receiver != null ? receiver.GetComponent<Rigidbody2D>() : null;

            if (slot == 3)
            {
                if (body.position.x >= 8.8f)
                    DriveToward(definition.firstButton.fallbackPosition);
                else if (body.position.x <= 3.45f)
                    DriveToward(new Vector2(2.55f, 0.5f));
                else
                    DriveToward(definition.firstButton.fallbackPosition);
                lastAction = body.position.x >= 8.8f
                    ? "receiver presses first button"
                    : body.position.x > 3.45f
                        ? "receiver steers across first gap after throw"
                        : "receiver waits at first throw mark";
                return true;
            }

            if (slot != 2)
            {
                player.SetScriptedInput(0f, false);
                lastAction = "wait while throw team reveals first bridge";
                return true;
            }

            if (receiver == null || receiverBody == null)
            {
                player.SetScriptedInput(0f, false);
                lastAction = "wait for first throw receiver observation";
                return true;
            }

            if (receiverBody.position.x >= 8.8f)
            {
                DriveToward(new Vector2(2.25f, 0.5f));
                lastAction = "thrower waits for first button";
                return true;
            }

            if (carry != null && carry.IsHoldingTarget(receiver.transform))
            {
                player.SetScriptedInput(0f, false);
                if (Time.unscaledTime >= nextActionAt)
                {
                    nextActionAt = Time.unscaledTime + 1f;
                    carry.ThrowHeldForScript(new Vector2(1f, 0.38f));
                    player.SetScriptedInput(0f, false);
                    lastAction = "throw receiver across first gap";
                }
                return true;
            }

            // Once released over the gap, do not chase the airborne receiver.
            if (receiverBody.position.x > 3.45f)
            {
                DriveToward(new Vector2(2.25f, 0.5f));
                lastAction = "observe receiver crossing first gap";
                return true;
            }

            Vector2 pickupPoint = receiverBody.position + Vector2.left * 0.65f;
            DriveToward(pickupPoint);
            if (carry != null && Vector2.Distance(body.position, receiverBody.position) <= 1.55f
                && Time.unscaledTime >= nextActionAt)
            {
                nextActionAt = Time.unscaledTime + 0.75f;
                carry.TryPickupForScript();
                lastAction = carry.IsHoldingTarget(receiver.transform)
                    ? "pick up receiver for first gap"
                    : "attempt receiver pickup for first gap";
            }
            return true;
        }

        private bool DriveUpperFriendThrow()
        {
            PlayerController2D receiver = GetPlayerForSlot(3);
            Rigidbody2D receiverBody = receiver != null ? receiver.GetComponent<Rigidbody2D>() : null;

            if (slot == 3)
            {
                if (body.position.y >= 12.8f)
                {
                    float upperButtonDelta = definition.upperButton.fallbackPosition.x
                        - body.position.x;
                    player.SetScriptedInput(Mathf.Abs(upperButtonDelta) > 0.25f
                        ? Mathf.Sign(upperButtonDelta) * 0.2f
                        : 0f, false);
                }
                else
                    DriveToward(new Vector2(14.15f, 0.5f));
                lastAction = body.position.y >= 12.8f
                    ? "receiver moves onto upper button"
                    : "receiver waits at upper throw mark";
                return true;
            }

            if (slot != 2)
            {
                DriveToward(new Vector2(slot == 0 ? 8.5f : 9.8f, 0.5f));
                lastAction = "cross revealed bridge and wait for jump pad";
                return true;
            }

            if (receiver == null || receiverBody == null)
            {
                player.SetScriptedInput(0f, false);
                lastAction = "wait for upper throw receiver observation";
                return true;
            }

            if (receiverBody.position.y >= 8f)
            {
                DriveToward(new Vector2(13f, 0.5f));
                lastAction = "thrower waits for upper button";
                return true;
            }

            if (body.position.x < 10.2f)
            {
                DriveToward(new Vector2(11.2f, 3f));
                lastAction = "thrower jumps bridge-to-platform seam";
                return true;
            }

            if (carry != null && carry.IsHoldingTarget(receiver.transform))
            {
                if (body.position.x < 12.5f)
                {
                    DriveToward(new Vector2(13.2f, 0.5f));
                    lastAction = "carry upper receiver to throw mark";
                    return true;
                }
                player.SetScriptedInput(0f, false);
                if (Time.unscaledTime >= nextActionAt)
                {
                    nextActionAt = Time.unscaledTime + 1f;
                    carry.ThrowHeldForScript(new Vector2(0.08f, 1f));
                    player.SetScriptedInput(0f, false);
                    lastAction = "throw receiver onto upper platform";
                }
                return true;
            }

            if (receiverBody.position.x < 13.2f)
            {
                Vector2 earlyPickupPoint = receiverBody.position + Vector2.left * 0.65f;
                DriveToward(earlyPickupPoint);
                if (carry != null
                    && Vector2.Distance(body.position, receiverBody.position) <= 1.55f
                    && Time.unscaledTime >= nextActionAt)
                {
                    nextActionAt = Time.unscaledTime + 0.75f;
                    carry.TryPickupForScript();
                    lastAction = "pick up upper receiver on right bank";
                }
                return true;
            }

            Vector2 pickupPoint = receiverBody.position + Vector2.left * 0.65f;
            DriveToward(pickupPoint);
            if (carry != null && Vector2.Distance(body.position, receiverBody.position) <= 1.55f
                && Time.unscaledTime >= nextActionAt)
            {
                nextActionAt = Time.unscaledTime + 0.75f;
                carry.TryPickupForScript();
                lastAction = carry.IsHoldingTarget(receiver.transform)
                    ? "pick up receiver for upper platform"
                    : "attempt receiver pickup for upper platform";
            }
            return true;
        }

        private PlayerController2D GetPlayerForSlot(int requestedSlot)
        {
            OnlineLobbyInfo lobby = onlineManager?.CurrentLobby;
            if (lobby?.Players == null || stageManager == null) return null;
            for (int i = 0; i < lobby.Players.Length; i++)
            {
                OnlinePlayerInfo member = lobby.Players[i];
                if (member != null
                    && PlayerColorPalette.GetLobbyPlayerSlot(lobby, member.PlayerId) == requestedSlot)
                    return stageManager.GetOnlinePlayerController(member.PlayerId);
            }
            return null;
        }

        private bool TryDriveBasinEscape()
        {
            if (!basinEscapeStarted)
            {
                basinEscapeStarted = AreAllPlayersInBasin()
                    && IsReadyToBringKey(definition.firstKey) && IsReadyToBringKey(definition.secondKey);
                if (!basinEscapeStarted) return false;
                lastProgressAt = Time.unscaledTime;
                lastAction = "all players assembled in right basin";
            }

            PlayerController2D lastInBasin = GetPlayerForSlot(2);
            if (slot < 2 && IsOutsideBasin(body.position) && lastInBasin != null
                && !IsOutsideBasin(lastInBasin.transform.position))
            {
                if (objective.kind == ObjectiveKind.CarryTo) return false;
                DriveToward(new Vector2(39.6f + slot, 13.4f));
                lastAction = "clear the landing after reaching the far side";
                return true;
            }

            if (slot == 3 && lastInBasin != null && carry != null && carry.IsHoldingTarget(lastInBasin.transform))
            {
                if (body.position.x < 39.5f)
                    DriveToward(new Vector2(39.8f, 13.4f));
                else
                {
                    player.SetScriptedInput(0f, false);
                    carry.ForceDrop();
                    lastAction = "set the final teammate down on the far side";
                }
                return true;
            }

            PlayerController2D receiver = GetNextBasinReceiver();
            if (receiver != null)
            {
                Rigidbody2D receiverBody = receiver.GetComponent<Rigidbody2D>();
                int receiverSlot = GetSlotForPlayer(receiver);
                if (slot == 2)
                {
                    if (carry != null && carry.IsHoldingTarget(receiver.transform))
                    {
                        if (player.FacingDirection < 0)
                        {
                            player.SetScriptedInput(0.12f, false);
                            lastAction = "face the basin exit before throwing";
                            return true;
                        }
                        player.SetScriptedInput(0f, false);
                        if (Time.unscaledTime >= nextActionAt)
                        {
                            nextActionAt = Time.unscaledTime + 1f;
                            carry.ThrowHeldForScript(new Vector2(0.4f, 1f));
                            lastAction = $"throw player {receiverSlot + 1} out of basin";
                        }
                        return true;
                    }

                    if (ReleaseUnexpectedCarry()) return true;

                    float approachSide = body.position.x >= receiverBody.position.x ? 1f : -1f;
                    float approachDistance = body.position.y - receiverBody.position.y > 1.3f ? 1.7f : 0.65f;
                    Vector2 pickupPoint = receiverBody.position + Vector2.right * (approachSide * approachDistance);
                    pickupPoint.x = Mathf.Clamp(pickupPoint.x, 26.5f, 35.4f);
                    DriveToward(pickupPoint);
                    // The normal pickup checks the drawn colliders. Center-to-center
                    // distance is only a broad filter for teammates on different levels.
                    float towardPickup = Mathf.Sign(pickupPoint.x - body.position.x);
                    bool blockedByObstacle = Mathf.Abs(body.linearVelocity.x) < 2f && HasSolidAhead(towardPickup);
                    if (carry != null
                        && (Vector2.Distance(body.position, receiverBody.position) <= 3.2f || blockedByObstacle)
                        && Time.unscaledTime >= nextActionAt)
                    {
                        nextActionAt = Time.unscaledTime + 0.75f;
                        if (carry.TryPickupForScript())
                            lastAction = carry.IsHoldingTarget(receiver.transform)
                                ? $"pick up player {receiverSlot + 1} in basin"
                                : "pick up an obstruction in the basin";
                    }
                    return true;
                }

                if (slot == receiverSlot)
                {
                    if (body.position.y >= 11.5f || body.position.x >= 36.5f)
                    {
                        DriveToward(new Vector2(40f, 13f));
                        lastAction = "steer onto right ledge after basin throw";
                    }
                    else
                    {
                        PlayerController2D thrower = GetPlayerForSlot(2);
                        if (thrower != null)
                        {
                            Vector2 deltaToThrower = (Vector2)thrower.transform.position - body.position;
                            if (Mathf.Abs(deltaToThrower.x) < 2.6f
                                && (deltaToThrower.y > 1.1f || !player.IsGrounded && body.position.y > 7.6f))
                            {
                                bool jump = player.IsGrounded && Time.unscaledTime >= nextJumpAt;
                                if (jump) nextJumpAt = Time.unscaledTime + 0.5f;
                                float steer = Mathf.Abs(deltaToThrower.x) > 0.9f ? Mathf.Sign(deltaToThrower.x) * 0.4f : 0f;
                                player.SetScriptedInput(steer, jump, jump);
                                lastAction = "jump within reach of the teammate on the boxes";
                                return true;
                            }
                        }

                        float meetingX = receiverSlot == 0 ? 34.5f : 31.5f;
                        if (Mathf.Abs(body.position.x - meetingX) > 0.4f)
                        {
                            DriveToward(new Vector2(meetingX, 7f));
                            lastAction = "move to the basin pickup area";
                        }
                        else
                        {
                            player.SetScriptedInput(0f, false);
                            lastAction = "wait to be thrown out of basin";
                        }
                    }
                    return true;
                }

                if (slot == 3 && IsInsideBasin(body.position) && Mathf.Abs(body.position.x - 27.2f) > 0.4f)
                    DriveToward(new Vector2(27.2f, 7f));
                else
                    player.SetScriptedInput(0f, false);
                lastAction = "wait for assigned basin throw";
                return true;
            }

            if (slot == 3 && lastInBasin != null && !IsOutsideBasin(lastInBasin.transform.position)
                && TryReachDownFromBasinLedge(lastInBasin)) return true;

            if (slot == 2 && !IsOutsideBasin(body.position))
            {
                if (basinExitStartedAt < 0f) basinExitStartedAt = Time.unscaledTime;
                if (!basinStepDropped && carry != null && !carry.IsHolding
                    && (body.position.y >= 9.8f || basinStepLaunchAt >= 0f)
                    && TryJumpFromBasinStep()) return true;
                if (TryArrangeBasinStep()) return true;
                if (!HasBasinJumpProfile())
                {
                    if (!basinJumpAttempted && drawManager != null
                        && stageManager.CanEnterDrawingMode())
                    {
                        basinJumpAttempted = true;
                        stageManager.EnterDrawingMode();
                        drawManager.LoadState(CreateBasinJumpHumanPreset(), false);
                        drawManager.ConfirmDrawing();
                        lastAction = "redraw long legs through DRAW commands for basin escape";
                    }
                    else
                    {
                        player.SetScriptedInput(0f, false);
                    }
                    return true;
                }

                if (TryJumpFromBasinStep()) return true;
                DriveToward(new Vector2(40f, 13f));
                lastAction = "long-leg thrower jumps out of basin";
                return true;
            }

            return !AreAllPlayersOutsideBasin();
        }

        private bool IsReadyToBringKey(StageObjective selected)
        {
            if (!IsObjectActive(selected.completionObjectId)) return true;
            if (!TryGetObject(selected.objectId, out StageEditorObject key)) return false;
            if (slot == selected.roleSlot) return carry != null && carry.IsHoldingTarget(key.transform);

            PlayerController2D carrier = GetPlayerForSlot(selected.roleSlot);
            return carrier != null && Vector2.Distance(carrier.transform.position, key.transform.position) <= 1.2f;
        }

        private bool TryReachDownFromBasinLedge(PlayerController2D teammate)
        {
            float toEdge = 36.45f - body.position.x;
            if (Mathf.Abs(toEdge) > 0.22f)
            {
                player.SetScriptedInput(Mathf.Sign(toEdge) * 0.45f, false);
                lastAction = "move to the edge to catch the final teammate";
                return true;
            }

            player.SetScriptedInput(0f, false);
            if (carry == null || Time.unscaledTime < nextActionAt
                || Vector2.Distance(body.position, teammate.transform.position) > 3.25f) return true;
            nextActionAt = Time.unscaledTime + 0.18f;
            if (!carry.TryPickupForScript()) return true;
            if (carry.IsHoldingTarget(teammate.transform)) lastAction = "catch the final teammate from the ledge";
            else carry.ForceDrop();
            return true;
        }

        private bool TryArrangeBasinStep()
        {
            if (basinBoxAdjusted || carry == null || basinStepLaunchAt >= 0f
                || Time.unscaledTime - basinExitStartedAt < 5f)
                return false;

            if (basinStepDropped)
            {
                if (body.position.x > basinStepDropX - 1f)
                {
                    player.SetScriptedInput(-0.65f, false);
                    lastAction = "back away from the box to line up the jump";
                    return true;
                }
                basinBoxAdjusted = true;
                return false;
            }

            if (!carry.IsHolding)
            {
                StageEditorObject rightmost = FindRightmostBasinBox(out int boxesAtRim);
                if (rightmost == null) return false;
                Vector2 selectedBox = rightmost.transform.position;
                bool wedgedOnRight = body.position.x > selectedBox.x + 0.8f
                    && body.position.y < selectedBox.y + 1.4f;
                if (boxesAtRim == 1 && !wedgedOnRight) return false;
                if (Time.unscaledTime >= nextActionAt && Vector2.Distance(body.position, selectedBox) <= 2.2f)
                {
                    nextActionAt = Time.unscaledTime + 0.4f;
                    if (carry.TryPickupForScript()) basinStepDropX = boxesAtRim > 1 ? 32.4f : 33.9f;
                }
                if (!carry.IsHolding)
                {
                    DriveToward(selectedBox);
                    lastAction = "approach a box to make the final step";
                    return true;
                }
            }

            float toDrop = basinStepDropX - body.position.x;
            if (Mathf.Abs(toDrop) > 0.3f)
            {
                DriveToward(new Vector2(basinStepDropX, 7f));
                lastAction = "carry a box to the final step";
                return true;
            }

            if (player.FacingDirection < 0)
            {
                player.SetScriptedInput(0.12f, false);
                return true;
            }

            player.SetScriptedInput(0f, false);
            carry.ForceDrop();
            basinStepDropped = true;
            lastAction = "put the box down as a step";
            return true;
        }

        private bool TryJumpFromBasinStep()
        {
            if (basinStepLaunchAt >= 0f)
            {
                float sinceLaunch = Time.unscaledTime - basinStepLaunchAt;
                if (sinceLaunch < 0.42f || !player.IsGrounded && sinceLaunch < 1.2f)
                {
                    bool canCross = body.position.y >= 10.15f || body.position.x >= 36f;
                    player.SetScriptedInput(canCross ? 1f : 0f, true);
                    lastAction = "jump vertically before steering over the basin wall";
                    return true;
                }
                basinStepLaunchAt = -1f;
            }

            StageEditorObject box = FindRightmostBasinBox(out _);
            if (box == null || box.transform.position.x < 33.7f || body.position.x >= 36f) return false;

            Vector2 step = box.transform.position;
            float launchX = Mathf.Min(35.3f, step.x + 0.75f);
            if (player.IsGrounded && Mathf.Abs(body.position.x - launchX) < 0.45f
                && body.position.y > step.y + 1.3f)
            {
                basinStepLaunchAt = Time.unscaledTime;
                player.SetScriptedInput(0f, true, true);
                lastAction = "launch off the right edge of the box";
                return true;
            }

            float targetX = !player.IsGrounded && body.position.x > step.x + 0.75f
                && Mathf.Abs(body.linearVelocity.y) < 0.1f ? step.x : launchX;
            DriveToward(new Vector2(targetX, step.y + 2.15f));
            lastAction = "climb onto the box and line up at its right edge";
            return true;
        }

        private StageEditorObject FindRightmostBasinBox(out int boxesAtRim)
        {
            StageEditorObject rightmost = null;
            boxesAtRim = 0;
            foreach (StageEditorObject marker in objects.Values)
            {
                if (marker == null || marker.type != StageObjectType.WoodBox || !marker.gameObject.activeInHierarchy) continue;
                Vector2 position = marker.transform.position;
                if (!IsInsideBasin(position)) continue;
                if (position.x >= 34.2f) boxesAtRim++;
                if (rightmost == null || position.x > rightmost.transform.position.x + 0.15f
                    || Mathf.Abs(position.x - rightmost.transform.position.x) <= 0.15f
                        && position.y > rightmost.transform.position.y)
                    rightmost = marker;
            }
            return rightmost;
        }

        private bool TryDriveKeyPlatformThrows()
        {
            if (!IsObjectActive(definition.upperButton.completionObjectId)) return false;
            // Boxes thrown right from the lower platform cross the upper player's
            // launch path. Wait until the lower key has cleared that corridor.
            if (HasReachedKeyPlatform(0) && !HasReachedKeyPlatform(1)
                && IsObjectActive(definition.firstKey.completionObjectId)
                && TryGetObject(definition.firstKey.objectId, out StageEditorObject lowerKey)
                && lowerKey.transform.position.x < 24f)
            {
                if (slot == 0) return false;
                player.SetScriptedInput(0f, false);
                lastAction = "wait for the lower key and boxes to clear the throw path";
                return true;
            }

            PlayerController2D receiver = !HasReachedKeyPlatform(0)
                ? GetPlayerForSlot(0)
                : !HasReachedKeyPlatform(1) ? GetPlayerForSlot(1) : null;
            if (receiver == null) return false;

            int receiverSlot = GetSlotForPlayer(receiver);
            Rigidbody2D receiverBody = receiver.GetComponent<Rigidbody2D>();
            Vector2 stagingPoint = new Vector2(receiverSlot == 0 ? 16.2f : 19.2f, 13.5f);

            // Once the lower-key player has landed, let that player clear boxes
            // and acquire the key while the second throw is coordinated.
            if (slot == 0 && receiverSlot == 1 && HasReachedKeyPlatform(0))
                return false;

            if (slot == receiverSlot)
            {
                bool isCarriedOnline = !string.IsNullOrEmpty(
                    stageManager.GetOnlineCarrierPlayerId(player));
                if (isCarriedOnline)
                {
                    keyPlatformWasCarried = true;
                    player.SetScriptedInput(0f, false);
                    lastAction = $"player {receiverSlot + 1} is carried for key throw";
                    return true;
                }
                if (keyPlatformWasCarried)
                {
                    keyPlatformWasCarried = false;
                    keyPlatformThrowReceived = true;
                    keyThrowReleasedAt = Time.unscaledTime;
                    nextReportAt = keyThrowReleasedAt;
                }
                float minimumLandingY = receiverSlot == 0 ? 19f : 29f;
                if (keyPlatformThrowReceived && Time.unscaledTime - keyThrowReleasedAt > 0.5f
                    && player.IsGrounded && (body.position.y < minimumLandingY
                        || receiverSlot == 0 && body.position.y >= 27f))
                    keyPlatformThrowReceived = false;

                if (keyPlatformThrowReceived)
                {
                    StageObjective keyObjective = receiverSlot == 0
                        ? definition.firstKey
                        : definition.secondKey;
                    Vector2 destination = TryGetObject(keyObjective.objectId, out StageEditorObject key)
                        ? (Vector2)key.transform.position : keyObjective.fallbackPosition;
                    // Clear the side of the upper ledge before steering over it.
                    if (body.linearVelocity.y > 0f && body.position.y < (receiverSlot == 0 ? 20f : 31f))
                        player.SetScriptedInput(0f, false);
                    else
                        DriveToward(destination);
                    lastAction = $"steer toward key platform {receiverSlot + 1} after throw";
                }
                else if (body.position.y < 13f)
                {
                    DriveToward(TryGetObject(definition.upperButton.completionObjectId,
                            out StageEditorObject jumpPad)
                        ? (Vector2)(jumpPad.transform.position + Vector3.up * 0.35f)
                        : new Vector2(14f, 0.5f));
                    lastAction = $"player {receiverSlot + 1} rides jump pad to throw staging";
                }
                else if (!player.IsGrounded)
                {
                    float landingX = receiverSlot == 0 ? 16.2f : 18.8f;
                    float delta = landingX - body.position.x;
                    player.SetScriptedInput(Mathf.Abs(delta) > 0.25f
                        ? Mathf.Sign(delta) * 0.4f
                        : 0f, false);
                    lastAction = $"player {receiverSlot + 1} gently lands on upper wall";
                }
                else
                {
                    Vector2 rendezvous = body.position.y > 14.75f
                        ? stagingPoint + Vector2.right * 1.9f : stagingPoint;
                    DriveToward(rendezvous);
                    lastAction = $"player {receiverSlot + 1} waits at key throw staging";
                }
                return true;
            }

            if (slot == 3)
            {
                if (carry != null && carry.IsHoldingTarget(receiver.transform))
                {
                    float launchDelta = 17.5f - body.position.x;
                    if (receiverSlot == 1 && Mathf.Abs(launchDelta) > 0.25f)
                    {
                        player.SetScriptedInput(Mathf.Sign(launchDelta) * 0.5f, false);
                        lastAction = "carry upper-key player to the launch mark";
                        return true;
                    }
                    if (player.FacingDirection > 0)
                    {
                        player.SetScriptedInput(-0.12f, false);
                        lastAction = "face the key platforms before throwing";
                        return true;
                    }
                    player.SetScriptedInput(0f, false);
                    if (Time.unscaledTime >= nextActionAt)
                    {
                        nextActionAt = Time.unscaledTime + 1f;
                        Vector2 direction = receiverSlot == 0
                            ? new Vector2(-1f, LowerKeyThrowSlopes[lowerKeyThrowAttempts++ % LowerKeyThrowSlopes.Length])
                            : new Vector2(-UpperKeyThrowSlopes[upperKeyThrowAttempts++ % UpperKeyThrowSlopes.Length], 1f);
                        carry.ThrowHeldForScript(direction);
                        lastAction = $"throw player {receiverSlot + 1} to key platform ({direction.x:0.00}, {direction.y:0.00})";
                    }
                    return true;
                }

                if (ReleaseUnexpectedCarry()) return true;

                if (receiverBody.position.y >= 12f && body.position.y >= 12f
                    && (receiver.IsGrounded || Mathf.Abs(receiverBody.linearVelocity.y) < 1f)
                    && player.IsGrounded)
                {
                    float pickupDelta = receiverBody.position.x + 0.65f - body.position.x;
                    player.SetScriptedInput(Mathf.Abs(pickupDelta) > 0.2f
                        ? Mathf.Sign(pickupDelta) * 0.3f : 0f, false);
                    lastAction = "approach key throw receiver without jumping";
                    if (carry != null
                        && (Vector2.Distance(body.position, receiverBody.position) <= 2.4f
                            || HasSolidAhead(Mathf.Sign(pickupDelta)))
                        && AreOtherPlayersClearForPickup(receiver)
                        && Time.unscaledTime >= nextActionAt)
                    {
                        nextActionAt = Time.unscaledTime + 0.75f;
                        carry.TryPickupForScript();
                        lastAction = $"pick up player {receiverSlot + 1} for key platform";
                    }
                }
                else
                {
                    if (body.position.y < 13f)
                    {
                        DriveToward(new Vector2(14f, 0.5f));
                        lastAction = "thrower rises vertically on jump pad";
                    }
                    else if (!player.IsGrounded)
                    {
                        DriveToward(new Vector2(16.5f, 13.5f));
                        lastAction = "thrower lands just beyond upper wall";
                    }
                    else if (body.position.x < 17f)
                    {
                        DriveToward(new Vector2(18.5f, 13.5f));
                        lastAction = "thrower walks to upper staging after landing";
                    }
                    else
                    {
                        player.SetScriptedInput(0f, false);
                        lastAction = $"thrower waits for player {receiverSlot + 1} at upper staging";
                    }
                }
                return true;
            }

            if (slot == 1 && receiverSlot == 0)
            {
                DriveToward(body.position.y >= 12f
                    ? new Vector2(22.5f, 13f)
                    : new Vector2(10f, 0.5f));
                lastAction = "clear the lower-key pickup lane";
                return true;
            }

            if (slot == 2)
            {
                // Keep the landing clear while the assigned pair uses it.
                if (body.position.y < 13f) DriveToward(new Vector2(11.5f, 0.5f));
                else player.SetScriptedInput(0f, false);
                lastAction = "wait clear of the assigned key throw landing";
                return true;
            }

            player.SetScriptedInput(0f, false);
            lastAction = "wait during assigned key-platform throws";
            return true;
        }

        private bool ReleaseUnexpectedCarry()
        {
            if (carry == null || !carry.IsHolding) return false;

            player.SetScriptedInput(0f, false);
            if (Time.unscaledTime >= nextActionAt)
            {
                nextActionAt = Time.unscaledTime + 0.5f;
                bool carryingKey = TryGetObject(definition.firstKey.objectId, out StageEditorObject firstKey)
                    && carry.IsHoldingTarget(firstKey.transform)
                    || TryGetObject(definition.secondKey.objectId, out StageEditorObject secondKey)
                    && carry.IsHoldingTarget(secondKey.transform);
                if (carryingKey) carry.ForceDrop();
                else carry.ThrowHeldForScript(new Vector2(1f, 0.25f));
                lastAction = "release the object or teammate blocking the assigned pickup";
            }
            return true;
        }

        private bool AreOtherPlayersClearForPickup(PlayerController2D receiver)
        {
            for (int i = 0; i < 4; i++)
            {
                if (i == 3) continue;
                PlayerController2D candidate = GetPlayerForSlot(i);
                if (candidate == null || candidate == receiver) continue;
                if (Vector2.Distance(body.position, candidate.transform.position) < 2f)
                    return false;
            }
            return true;
        }

        private bool HasReachedKeyPlatform(int requestedSlot)
        {
            StageObjective keyObjective = requestedSlot == 0 ? definition.firstKey : definition.secondKey;
            if (!IsObjectActive(keyObjective.completionObjectId)
                || TryGetObject(keyObjective.objectId, out StageEditorObject key)
                    && (key.transform.position.x > 11f || key.transform.position.y < keyObjective.fallbackPosition.y - 4f))
                return true;

            PlayerController2D candidate = GetPlayerForSlot(requestedSlot);
            if (candidate == null) return false;
            Vector2 position = candidate.transform.position;
            return requestedSlot == 0
                ? position.x < 9f && position.y >= 19f && position.y < 25f
                : position.x < 10.5f && position.y >= 29f;
        }

        private bool TryDiscardKeyObstacle()
        {
            if (objective == null || objective.kind != ObjectiveKind.CarryTo
                || carry == null || Time.unscaledTime < nextActionAt
                || !TryGetObject(objective.objectId, out StageEditorObject key))
                return false;
            if (carry.IsHoldingTarget(key.transform)) return false;

            if (!carry.IsHolding)
            {
                if (!HasReachedKeyPlatform(slot) || Mathf.Abs(body.linearVelocity.x) > 1.25f
                    || !player.IsGrounded && Mathf.Abs(body.linearVelocity.y) > 0.25f) return false;
                bool onKeyShelves = body.position.x < 11f && body.position.y >= 19f;
                if (!onKeyShelves && (key.transform.position.x > 11f
                    || key.transform.position.y < objective.fallbackPosition.y - 4f)
                    && Vector2.Distance(body.position, key.transform.position) > 1.75f) return false;
                nextActionAt = Time.unscaledTime + 0.35f;
                if (!carry.TryPickupForScript()) return false;
                player.SetScriptedInput(0f, false);
                lastAction = "pick up the key or a nearby obstructing box";
                return true;
            }

            nextActionAt = Time.unscaledTime + 0.75f;
            Vector2 toBasin = new Vector2(30.5f, 8.5f) - body.position;
            float pitch = Mathf.Clamp(toBasin.y / Mathf.Max(1f, toBasin.x) + 0.12f, -0.95f, -0.15f);
            carry.ThrowHeldForScript(new Vector2(1f, pitch));
            player.SetScriptedInput(0f, false);
            lastAction = "throw obstructing box into the right basin";
            return true;
        }

        private void TryInsertCarriedKey()
        {
            if (objective.kind != ObjectiveKind.CarryTo || carry == null
                || Time.unscaledTime < nextActionAt
                || !TryGetObject(objective.objectId, out StageEditorObject key)
                || !carry.IsHoldingTarget(key.transform)
                || !TryGetObject(objective.targetObjectId, out StageEditorObject lockMarker)) return;

            Vector2 delta = lockMarker.transform.position - key.transform.position;
            if (delta.sqrMagnitude > 1.25f * 1.25f) return;
            nextActionAt = Time.unscaledTime + 0.75f;
            carry.ThrowHeldForScript(delta);
            lastAction = "release carried key toward its keyhole";
        }

        private bool AreAllPlayersInBasin()
        {
            for (int i = 0; i < 4; i++)
            {
                PlayerController2D candidate = GetPlayerForSlot(i);
                if (candidate == null) return false;
                Vector2 position = candidate.transform.position;
                if (!IsInsideBasin(position) && !IsOutsideBasin(position)) return false;
            }
            return true;
        }

        private bool AreAllPlayersOutsideBasin()
        {
            for (int i = 0; i < 4; i++)
            {
                PlayerController2D candidate = GetPlayerForSlot(i);
                if (candidate == null || !IsOutsideBasin(candidate.transform.position)) return false;
            }
            return true;
        }

        private PlayerController2D GetNextBasinReceiver()
        {
            int[] order = { 0, 1, 3 };
            for (int i = 0; i < order.Length; i++)
            {
                PlayerController2D candidate = GetPlayerForSlot(order[i]);
                if (candidate != null && !IsOutsideBasin(candidate.transform.position)) return candidate;
            }
            return null;
        }

        private int GetSlotForPlayer(PlayerController2D candidate)
        {
            OnlineLobbyInfo lobby = onlineManager?.CurrentLobby;
            if (candidate == null || lobby?.Players == null) return -1;
            for (int i = 0; i < lobby.Players.Length; i++)
            {
                OnlinePlayerInfo member = lobby.Players[i];
                if (member != null && stageManager.GetOnlinePlayerController(member.PlayerId) == candidate)
                    return PlayerColorPalette.GetLobbyPlayerSlot(lobby, member.PlayerId);
            }
            return -1;
        }

        private static bool IsInsideBasin(Vector2 position) =>
            position.x >= 25.5f && position.x <= 36.4f && position.y < 12f;

        private static bool IsOutsideBasin(Vector2 position) =>
            position.x >= 37.5f && position.y >= 9.5f
            || position.x >= 36.2f && position.y >= 12.4f;

        private bool HasBasinJumpProfile()
        {
            PlayerAbilityController ability = player != null
                ? player.GetComponent<PlayerAbilityController>()
                : null;
            return ability != null && ability.CurrentProfile.Species == DrawManager.Species.Human
                && ability.CurrentProfile.LegInk >= 160f;
        }

        private DrawManager.DrawingState CreateBasinJumpHumanPreset()
        {
            DrawManager.DrawingState state = drawManager.CreateState();
            state.Species = DrawManager.Species.Human;
            state.Part = DrawManager.BodyPart.LeftLeg;
            Dictionary<DrawManager.BodyPart, List<Vector2>> human =
                state.Points[DrawManager.Species.Human];
            human[DrawManager.BodyPart.LeftLeg] = new List<Vector2>
            {
                new Vector2(0f, 40f), new Vector2(-20f, -40f),
                new Vector2(-35f, 40f), new Vector2(-45f, -40f),
                new Vector2(-35f, 40f), new Vector2(-20f, -40f)
            };
            human[DrawManager.BodyPart.RightLeg] = new List<Vector2>
            {
                new Vector2(0f, 40f), new Vector2(20f, -40f),
                new Vector2(35f, 40f), new Vector2(45f, -40f),
                new Vector2(35f, 40f), new Vector2(20f, -40f)
            };
            return state;
        }

        private Vector2 ResolveObjectivePosition(StageObjective selected)
        {
            if (selected == definition.waitAtStart && body != null)
                return body.position;
            if (selected == definition.waitAtBridge)
                return new Vector2(9.7f + slot * 1.15f, 0.5f);
            if (selected == definition.waitForKeys)
            {
                if (body.position.x < 15.75f && body.position.y < 13f
                    && TryGetObject(definition.upperButton.completionObjectId, out StageEditorObject jumpPad))
                    return jumpPad.transform.position + Vector3.up * 0.35f;
                return new Vector2(27f + slot, 7f);
            }
            // 1-1's apparent large floor is a -90 degree platform: in world
            // space it is a tall pillar from x=15.75 to 21.25. Back away from
            // its left face, jump above the top, then steer onto the button.
            if (selected == definition.upperButton && body != null && body.position.y < 16.5f)
                return new Vector2(11.5f, 18f);
            if (selected.kind == ObjectiveKind.CarryTo && carry != null && !carry.IsHolding
                && body != null)
            {
                float ascentThreshold = selected == definition.secondKey ? 27f : 15.5f;
                if (TryGetObject(selected.objectId, out StageEditorObject keyOnPlatform))
                {
                    Vector2 keyPosition = keyOnPlatform.transform.position;
                    if (keyPosition.y < 15f && body.position.y > 17f && body.position.x < 16f)
                        return new Vector2(11.4f, keyPosition.y);

                    if (body.position.y < ascentThreshold && keyPosition.x <= 11f
                        && keyPosition.y >= selected.fallbackPosition.y - 4f
                        && TryGetObject(definition.upperButton.completionObjectId, out StageEditorObject jumpPad))
                        return jumpPad.transform.position + Vector3.up * 0.35f;
                }
            }
            bool holdsSelectedObject = selected.kind == ObjectiveKind.CarryTo
                && carry != null
                && TryGetObject(selected.objectId, out StageEditorObject selectedObject)
                && carry.IsHoldingTarget(selectedObject.transform);
            if (selected.kind == ObjectiveKind.CarryTo && holdsSelectedObject
                && body != null && body.position.x < 25f && body.position.y < 11f
                && TryGetObject(definition.upperButton.completionObjectId, out StageEditorObject carryJumpPad))
            {
                // A key collected on the tower still has to be carried back
                // through the jump pad before heading toward the keyholes.
                return carryJumpPad.transform.position + Vector3.up * 0.35f;
            }
            string id = selected.kind == ObjectiveKind.CarryTo && holdsSelectedObject
                ? selected.targetObjectId
                : selected.objectId;
            return TryGetObject(id, out StageEditorObject marker)
                ? (Vector2)marker.transform.position
                : selected.fallbackPosition;
        }

        private void DriveToward(Vector2 target)
        {
            Vector2 position = body.position;
            Vector2 delta = target - position;
            float horizontal = Mathf.Abs(delta.x) > 0.3f ? Mathf.Sign(delta.x) : 0f;
            bool recovery = Time.unscaledTime < recoveryUntil;
            if (recovery) horizontal = recoveryDirection;

            bool obstacleAhead = HasSolidAhead(horizontal);
            bool gapAhead = !HasGroundAhead(horizontal);
            bool needsHeight = delta.y > 0.8f;
            bool jump = Time.unscaledTime >= nextJumpAt
                && (player.IsGrounded || gapAhead)
                && (needsHeight || obstacleAhead || gapAhead
                    || Mathf.Abs(body.linearVelocity.x) < 0.18f && Mathf.Abs(horizontal) > 0.1f);
            if (jump)
            {
                nextJumpAt = Time.unscaledTime + (recovery ? 0.28f : 0.48f);
                lastAction = $"jump toward {routeCheckpoint ?? objective?.name}";
            }
            else
            {
                lastAction = $"move {horizontal:0.0} toward {routeCheckpoint ?? objective?.name}";
            }
            player.SetScriptedInput(horizontal, needsHeight || gapAhead, jump);
        }

        private bool HasSolidAhead(float direction)
        {
            if (Mathf.Abs(direction) < 0.1f) return false;
            RaycastHit2D[] hits = Physics2D.RaycastAll(body.position + Vector2.up * 0.15f,
                Vector2.right * direction, 1.15f);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D hit = hits[i].collider;
                if (hit != null && !hit.isTrigger && !hit.transform.IsChildOf(player.transform)) return true;
            }
            return false;
        }

        private bool HasGroundAhead(float direction)
        {
            if (Mathf.Abs(direction) < 0.1f) return true;
            Vector2 origin = body.position + new Vector2(direction * 0.9f, 0.2f);
            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, Vector2.down, 1.8f);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D hit = hits[i].collider;
                if (hit != null && !hit.isTrigger && !hit.transform.IsChildOf(player.transform)) return true;
            }
            return false;
        }

        private void UpdateProgress(Vector2 target)
        {
            string objectiveName = objective != null ? objective.name : string.Empty;
            if (!string.Equals(progressObjectiveName, objectiveName, StringComparison.Ordinal))
            {
                progressObjectiveName = objectiveName;
                bestDistance = float.PositiveInfinity;
                lastProgressAt = Time.unscaledTime;
            }
            float distance = Vector2.Distance(body.position, target);
            if (distance + 0.5f < bestDistance)
            {
                bestDistance = distance;
                lastProgressAt = Time.unscaledTime;
            }
            if (objective != null && objective.kind == ObjectiveKind.Wait) return;
            if (Time.unscaledTime - lastProgressAt < 12f) return;

            stalls++;
            recoveryDirection = stalls % 2 == 0 ? 1 : -1;
            recoveryUntil = Time.unscaledTime + 1.1f;
            nextJumpAt = 0f;
            bestDistance = float.PositiveInfinity;
            lastProgressAt = Time.unscaledTime;
            lastAction = $"stall recovery {stalls}: reverse and jump";
            RecordIncident("stall", $"No objective progress for 12 seconds at {objective?.name}.", stalls >= 3);

            // A key carrier can wait at the basin while another client is still
            // working on the upper key. A local stall cannot justify a room reset.
            if (stalls % 3 == 0 && IsLocalHost()
                && !IsObjectActive(definition.upperButton.completionObjectId))
            {
                retries++;
                stageManager.Retry();
                lastAction = "host requested normal stage retry";
            }
        }

        private void DetectPhysicsAnomalies()
        {
            Vector2 position = body.position;
            Vector2 velocity = body.linearVelocity;
            bool nonFinite = !IsFinite(position.x) || !IsFinite(position.y)
                || !IsFinite(velocity.x) || !IsFinite(velocity.y);
            // The strong-arm preset deliberately throws a friend at about 96/s.
            // Keep that valid action below the anomaly threshold while still
            // catching runaway impulses well above normal traversal velocity.
            bool excessive = velocity.sqrMagnitude > 120f * 120f;
            if (!nonFinite && !excessive) return;
            if (Time.unscaledTime < nextActionAt) return;
            nextActionAt = Time.unscaledTime + 2f;
            suspiciousPhysicsEvents++;
            RecordIncident("physics", nonFinite ? "Non-finite player state." :
                $"Excessive player speed: {velocity.magnitude:0.0}.", true);
        }

        private void HandleLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            exceptions++;
            if (recordingIncident) return;
            RecordIncident("unity-log", condition + "\n" + stackTrace, true);
        }

        private void RecordIncident(string kind, string detail, bool screenshot)
        {
            if (recordingIncident) return;
            recordingIncident = true;
            try
            {
            string artifactId = Mathf.Max(0, clientInstance).ToString();
            UpdateTelemetryRosterRevision();
            string line = JsonUtility.ToJson(new ClientReport
            {
                runId = runId,
                capturedAtUtc = DateTime.UtcNow.ToString("O"),
                processId = processId,
                clientInstance = clientInstance,
                rosterRevision = telemetryRosterRevision,
                rosterSignature = telemetryRosterSignature,
                stage = stageManager != null ? stageManager.CurrentStageId : string.Empty,
                transport = transport,
                playerId = onlineManager != null ? onlineManager.LocalPlayerId : string.Empty,
                slot = slot,
                result = kind + ": " + detail,
                elapsedSeconds = Time.unscaledTime - startedAt,
                deaths = deaths,
                retries = retries,
                stalls = stalls,
                exceptions = exceptions,
                suspiciousPhysicsEvents = suspiciousPhysicsEvents,
                networkRoundTripMs = onlineManager != null ? onlineManager.LastNetworkRoundTripMs : -1f,
                inboundPackets = onlineManager != null ? onlineManager.InboundPacketCount : 0,
                simulatedPacketDrops = onlineManager != null ? onlineManager.SimulatedDropCount : 0,
                networkCorrections = onlineManager != null ? onlineManager.NetworkCorrectionCount : 0,
                currentObjective = routeCheckpoint ?? objective?.name,
                lastAction = lastAction,
                passedChecks = smokePassedChecks.ToArray(),
                failedChecks = smokeFailedChecks.ToArray(),
                players = ObservePlayers(),
                importantObjects = ObserveObjects()
            });
            File.AppendAllText(Path.Combine(reportDirectory, $"incidents-client-{artifactId}.jsonl"), line + Environment.NewLine);
            if (screenshot && Time.unscaledTime >= nextScreenshotAt)
            {
                nextScreenshotAt = Time.unscaledTime + 3f;
                string path = Path.Combine(reportDirectory,
                    $"incident-{artifactId}-{DateTime.UtcNow:HHmmssfff}-{kind}.png");
                ScreenCapture.CaptureScreenshot(path);
            }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[PICO AI TEST] Could not write incident artifact: {exception.Message}");
            }
            finally
            {
                recordingIncident = false;
            }
        }

        private void WritePeriodicReport(string result)
        {
            if (Time.unscaledTime < nextReportAt) return;
            bool trackingKeyThrow = keyPlatformThrowReceived && Time.unscaledTime - keyThrowReleasedAt < 2f;
            bool trackingCatThrow = requestedRouteStage == "2-2" && slot != 0 && body != null
                && body.position.y > 1.7f && !player.IsGrounded;
            bool trackingCatEscape = requestedRouteStage == "2-3" && body != null && player.ControlsEnabled
                && (body.position.x >= 6f && body.position.x < 51f && body.position.y > -10f
                    || body.position.x >= 198f && body.position.x < 258f);
            nextReportAt = Time.unscaledTime + (trackingKeyThrow || trackingCatThrow || trackingCatEscape ? 0.15f : 1f);
            WriteReport(result, false);
        }

        private void WriteReport(string result, bool final)
        {
            int artifactId = Mathf.Max(0, clientInstance);
            UpdateTelemetryRosterRevision();
            ClientReport report = new ClientReport
            {
                runId = runId,
                capturedAtUtc = DateTime.UtcNow.ToString("O"),
                processId = processId,
                clientInstance = clientInstance,
                rosterRevision = telemetryRosterRevision,
                rosterSignature = telemetryRosterSignature,
                stage = stageManager != null ? stageManager.CurrentStageId : string.Empty,
                transport = transport,
                playerId = onlineManager != null ? onlineManager.LocalPlayerId : string.Empty,
                slot = slot,
                result = result,
                elapsedSeconds = (final && clearObservedAt >= 0f ? clearObservedAt : Time.unscaledTime) - startedAt,
                deaths = deaths,
                retries = retries,
                stalls = stalls,
                exceptions = exceptions,
                suspiciousPhysicsEvents = suspiciousPhysicsEvents,
                networkRoundTripMs = onlineManager != null ? onlineManager.LastNetworkRoundTripMs : -1f,
                inboundPackets = onlineManager != null ? onlineManager.InboundPacketCount : 0,
                simulatedPacketDrops = onlineManager != null ? onlineManager.SimulatedDropCount : 0,
                networkCorrections = onlineManager != null ? onlineManager.NetworkCorrectionCount : 0,
                currentObjective = routeCheckpoint ?? objective?.name,
                lastAction = lastAction,
                passedChecks = smokePassedChecks.ToArray(),
                failedChecks = smokeFailedChecks.ToArray(),
                drawingDigest = worldOneDrawingDigest,
                receivedDrawings = worldOneDrawSmoke ? new List<BodyObservation>(worldOneReceivedDrawings.Values).ToArray() : null,
                players = ObservePlayers(),
                importantObjects = ObserveObjects()
            };
            string json = JsonUtility.ToJson(report, true);
            TryWriteShared(Path.Combine(reportDirectory, $"client-{artifactId}.json"), json);
            TryAppendShared(Path.Combine(reportDirectory, $"telemetry-client-{artifactId}.jsonl"),
                JsonUtility.ToJson(report) + Environment.NewLine);
            if (final) TryWriteShared(Path.Combine(reportDirectory, $"client-{artifactId}.done"), result);
        }

        private void UpdateTelemetryRosterRevision()
        {
            OnlineLobbyInfo lobby = onlineManager != null ? onlineManager.CurrentLobby : null;
            List<string> entries = new List<string>();
            if (lobby?.Players != null)
            {
                for (int i = 0; i < lobby.Players.Length; i++)
                {
                    OnlinePlayerInfo member = lobby.Players[i];
                    if (member == null || string.IsNullOrEmpty(member.PlayerId)) continue;
                    int memberSlot = PlayerColorPalette.GetLobbyPlayerSlot(lobby, member.PlayerId);
                    entries.Add(member.PlayerId + ":" + memberSlot);
                }
            }
            entries.Sort(StringComparer.Ordinal);
            string signature = string.Join("|", entries);
            if (string.Equals(signature, telemetryRosterSignature, StringComparison.Ordinal)) return;
            telemetryRosterSignature = signature;
            telemetryRosterRevision++;
        }

        private static void TryWriteShared(string path, string contents)
        {
            try
            {
                using (FileStream stream = new FileStream(
                    path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                using (StreamWriter writer = new StreamWriter(stream))
                    writer.Write(contents);
            }
            catch (IOException)
            {
                // The runner samples this file while clients are live. A missed
                // one-second sample is harmless and the next update retries.
            }
        }

        private static void TryAppendShared(string path, string contents)
        {
            try
            {
                using (FileStream stream = new FileStream(
                    path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                using (StreamWriter writer = new StreamWriter(stream))
                    writer.Write(contents);
            }
            catch (IOException)
            {
                // Live report readers may briefly overlap this append. The next
                // telemetry sample is sufficient for diagnostics.
            }
        }

        private PlayerObservation[] ObservePlayers()
        {
            OnlineLobbyInfo lobby = onlineManager?.CurrentLobby;
            if (lobby?.Players == null) return Array.Empty<PlayerObservation>();
            List<PlayerObservation> result = new List<PlayerObservation>();
            for (int i = 0; i < lobby.Players.Length; i++)
            {
                OnlinePlayerInfo info = lobby.Players[i];
                if (info == null || string.IsNullOrEmpty(info.PlayerId)) continue;
                PlayerController2D observed = stageManager.GetOnlinePlayerController(info.PlayerId);
                Rigidbody2D observedBody = observed != null ? observed.GetComponent<Rigidbody2D>() : null;
                PlayerAbilityController observedAbility = observed != null
                    ? observed.GetComponent<PlayerAbilityController>()
                    : null;
                int activeSolidColliders = 0;
                if (observed != null && observed.gameObject.activeInHierarchy)
                {
                    Collider2D[] colliders = observed.GetComponentsInChildren<Collider2D>(true);
                    for (int colliderIndex = 0; colliderIndex < colliders.Length; colliderIndex++)
                    {
                        Collider2D collider = colliders[colliderIndex];
                        if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy
                            && !collider.isTrigger
                            && (collider.attachedRigidbody == null || collider.attachedRigidbody.simulated))
                        {
                            activeSolidColliders++;
                        }
                    }
                }
                result.Add(new PlayerObservation
                {
                    playerId = info.PlayerId,
                    slot = PlayerColorPalette.GetLobbyPlayerSlot(lobby, info.PlayerId),
                    position = observed != null ? (Vector2)observed.transform.position : Vector2.zero,
                    velocity = observedBody != null ? observedBody.linearVelocity : Vector2.zero,
                    species = observed != null ? observed.CurrentSpecies.ToString() : "Missing",
                    legInk = observedAbility != null ? observedAbility.CurrentProfile.LegInk : 0f,
                    armInk = observedAbility != null ? observedAbility.CurrentProfile.ArmInk : 0f,
                    totalInk = observedAbility != null ? observedAbility.CurrentProfile.TotalInk : 0f,
                    grounded = observed != null && observed.IsGrounded,
                    controlsEnabled = observed != null && observed.ControlsEnabled,
                    respawning = observed != null && stageManager.IsPlayerRespawning(observed),
                    eliminated = observed != null && stageManager.IsPlayerEliminated(observed),
                    activeSolidColliders = activeSolidColliders
                });
            }
            return result.ToArray();
        }

        private ObjectObservation[] ObserveObjects()
        {
            List<ObjectObservation> result = new List<ObjectObservation>();
            foreach (KeyValuePair<string, StageEditorObject> pair in objects)
            {
                StageEditorObject marker = pair.Value;
                if (marker == null || !IsImportant(marker.type)) continue;
                result.Add(new ObjectObservation
                {
                    objectId = pair.Key,
                    type = marker.type.ToString(),
                    position = marker.transform.position,
                    active = marker.gameObject.activeInHierarchy
                });
            }
            return result.ToArray();
        }

        private bool IsLocalHost()
        {
            OnlinePlayerInfo[] players = onlineManager?.CurrentLobby?.Players;
            if (players == null) return false;
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && players[i].PlayerId == onlineManager.LocalPlayerId)
                    return players[i].IsHost;
            return false;
        }

        private bool IsObjectActive(string id)
        {
            return TryGetObject(id, out StageEditorObject marker) && marker.gameObject.activeInHierarchy;
        }

        private bool TryGetObject(string id, out StageEditorObject marker)
        {
            if (string.IsNullOrEmpty(id))
            {
                marker = null;
                return false;
            }
            return objects.TryGetValue(id, out marker) && marker != null;
        }

        private static bool IsImportant(StageObjectType type)
        {
            return type == StageObjectType.Goal || type == StageObjectType.Button
                || type == StageObjectType.Key || type == StageObjectType.Keyhole
                || type == StageObjectType.WoodBox || type == StageObjectType.Weight
                || type == StageObjectType.JumpPad || type == StageObjectType.Door
                || type == StageObjectType.LockedDoor || type == StageObjectType.HiddenWall
                || type == StageObjectType.Handgun || type == StageObjectType.CollectibleFish
                || type == StageObjectType.MovingOneWayPlatform || type == StageObjectType.BreakableWall;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static int ParseSlot(string name)
        {
            if (string.Equals(name, "Host", StringComparison.OrdinalIgnoreCase)) return 0;
            if (!string.IsNullOrEmpty(name) && name.Length > 1
                && int.TryParse(name.Substring(1), out int number)) return Mathf.Clamp(number - 1, 0, 3);
            return 0;
        }

        private static bool HasFlag(string[] args, string key)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string GetArg(string[] args, string key)
        {
            if (args == null) return null;
            string prefix = key + "=";
            for (int i = 0; i < args.Length; i++)
                if (args[i] != null && args[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return args[i].Substring(prefix.Length).Trim('"');
            return null;
        }
    }
}

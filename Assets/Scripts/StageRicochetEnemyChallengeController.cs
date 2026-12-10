using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    [DisallowMultipleComponent]
    public sealed class StageRicochetEnemyChallengeController : MonoBehaviour
    {
        private const string StageId = "13-3";
        private const string StateKind = "ricochet_enemy_state";
        private const string ReflectionRequestKind = "ricochet_enemy_reflection_request";
        private const float OuterHalfWidth = 15.5f;
        private const float OuterHalfHeight = 9f;
        private const float InnerHalfWidth = 12.35f;
        private const float InnerHalfHeight = 5.7f;
        private const float BallSpeed = 3.6f;
        private const float MaximumBallSpeedMultiplier = 1.22f;
        private const float InitialServeCountdownSeconds = 10f;
        private const float ServeCountdownSeconds = 3f;
        private const float ReflectionRequestCooldown = 0.28f;
        private const float ReflectionRequestPlayerTolerance = 1.1f;
        private const float ReflectionRequestTravelAllowance = 0.35f;

        private enum Phase { Intro, Serve, Playing, Intermission, Failed, Clear }

        [System.Serializable]
        internal sealed class EnemyState
        {
            public string Id;
            public int Type;
            public Vector2 Position;
            public Vector2 Velocity;
            public int Hp;
            public int MaxHp;
            public bool Boss;
            public int Index;
        }

        [System.Serializable]
        private sealed class NetworkState
        {
            public int Sequence;
            public int PhaseValue;
            public int Round;
            public int BallsLost;
            public float PhaseRemaining;
            public float PlayingElapsed;
            public Vector2 BallPosition;
            public Vector2 BallVelocity;
            public Vector2 BallDirection;
            public bool BallActive;
            public int BallGeneration;
            public int PlayerImpacts;
            public int EnemyImpacts;
            public int Defeated;
            public EnemyState[] Enemies;
        }

        [System.Serializable]
        private sealed class ReflectionRequest
        {
            public int Sequence;
            public int BallGeneration;
            public Vector2 Point;
            public Vector2 Normal;
            public Vector2 IncomingVelocity;
        }

        private readonly Dictionary<string, StageRicochetEnemyTarget> enemies =
            new Dictionary<string, StageRicochetEnemyTarget>();
        private readonly Dictionary<string, float> lastAcceptedReflectionAt =
            new Dictionary<string, float>();
        private readonly Dictionary<string, int> lastReflectionRequestSequence =
            new Dictionary<string, int>();
        private StageManager stageManager;
        private OnlineManager onlineManager;
        private StageObjectFactory factory;
        private CameraFollow2D cameraFollow;
        private Camera gameCamera;
        private StageRicochetBall ball;
        private TextMesh roundText;
        private TextMesh ballText;
        private TextMesh statusText;
        private Phase phase = Phase.Intro;
        private int round;
        private int ballsLost;
        private int ballGeneration;
        private int sequence;
        private int lastSequence;
        private int playerImpacts;
        private int enemyImpacts;
        private int defeated;
        internal static int RoundEnemyCount(int value) => Mathf.Clamp(value, 1, 3) * 10;
        internal static int RoundDefeatTarget(int value) => value <= 1 ? 5 : value == 2 ? 10 : 20;
        internal static float RoundEnemySize(int value) => value <= 1 ? 1.2f : value == 2 ? 0.72f : 0.42f;
        private int reflectionRequestSequence;
        private float phaseRemaining = 3f;
        private float playingElapsed;
        private float nextBallAt;
        private float nextStateAt;
        private int lastServeCountdownCue = int.MinValue;
        private Vector2 preparedBallDirection = Vector2.up;
        private bool initialServeStarted;
        private bool oldCameraEnabled;
        private bool cameraLocked;
        private Vector3 oldCameraPosition;
        private float oldCameraSize;

        internal bool HasAuthority => stageManager == null
            || !stageManager.IsOnlineStageActive
            || stageManager.IsOnlineStageHost;

        private void Awake()
        {
            stageManager = Object.FindFirstObjectByType<StageManager>();
            onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            factory = Object.FindFirstObjectByType<StageObjectFactory>();
            cameraFollow = Object.FindFirstObjectByType<CameraFollow2D>();
            gameCamera = cameraFollow != null ? cameraFollow.GetComponent<Camera>() : Camera.main;
        }

        private void OnEnable()
        {
            if (onlineManager == null) onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            if (onlineManager != null) onlineManager.GimmickDataReceived += HandleNetworkData;
        }

        private void OnDisable()
        {
            if (onlineManager != null) onlineManager.GimmickDataReceived -= HandleNetworkData;
            if (!cameraLocked) return;
            if (cameraFollow != null) cameraFollow.enabled = oldCameraEnabled;
            if (gameCamera != null)
            {
                gameCamera.transform.position = oldCameraPosition;
                gameCamera.orthographicSize = oldCameraSize;
            }
        }

        private void Start()
        {
            RuntimeStageEditor editor = Object.FindFirstObjectByType<RuntimeStageEditor>();
            if (editor != null && editor.IsEditing) { enabled = false; return; }
            BuildArena();
            LockCamera();
            if (HasAuthority) BeginRound(1);
            RefreshDisplay();
        }

        private void Update()
        {
            if (stageManager == null || stageManager.CurrentStageId != StageId) return;
            UpdateServeCountdownAudio();
            if (!HasAuthority)
            {
                if (phase == Phase.Serve)
                {
                    phaseRemaining = Mathf.Max(0f, phaseRemaining - Time.deltaTime);
                    ball?.UpdateLaunchCountdown(Mathf.CeilToInt(phaseRemaining));
                }
                else if (phase == Phase.Playing)
                {
                    playingElapsed += Time.deltaTime;
                }
                RefreshDisplay();
                return;
            }

            if (phase == Phase.Intro)
            {
                phaseRemaining = Mathf.Max(0f, phaseRemaining - Time.deltaTime);
                if (phaseRemaining <= 0f) BeginRound(1);
            }
            else if (phase == Phase.Serve)
            {
                phaseRemaining = Mathf.Max(0f, phaseRemaining - Time.deltaTime);
                ball?.UpdateLaunchCountdown(Mathf.CeilToInt(phaseRemaining));
                if (phaseRemaining <= 0f)
                {
                    phase = Phase.Playing;
                    GameSfx.Play(SfxId.StageCountdownGo);
                    ball?.LaunchPrepared();
                    BroadcastState(true);
                }
            }
            else if (phase == Phase.Intermission)
            {
                phaseRemaining = Mathf.Max(0f, phaseRemaining - Time.deltaTime);
                if (phaseRemaining <= 0f) BeginRound(round + 1);
            }
            else if (phase == Phase.Failed)
            {
                phaseRemaining = Mathf.Max(0f, phaseRemaining - Time.deltaTime);
                if (phaseRemaining <= 0f) stageManager.Retry();
            }
            else if (phase == Phase.Clear)
            {
                phaseRemaining = Mathf.Max(0f, phaseRemaining - Time.deltaTime);
                if (phaseRemaining <= 0f) stageManager.ClearStage();
            }
            else if (phase == Phase.Playing)
            {
                playingElapsed += Time.deltaTime;
                ball?.SetCruiseSpeed(GetCurrentBallSpeed());
                ball?.RecoverMissedSideWall(InnerHalfWidth, InnerHalfHeight, 0.62f);
                if (ball != null && (Mathf.Abs(ball.transform.position.x) > OuterHalfWidth + 3f
                    || Mathf.Abs(ball.transform.position.y) > OuterHalfHeight + 3f))
                {
                    LoseBall();
                }
                else if (ball == null && ballsLost < 3 && Time.time >= nextBallAt)
                {
                    BeginServe();
                }
                if (defeated >= RoundDefeatTarget(round)) CompleteRound();
            }

            BroadcastState();
            RefreshDisplay();
        }

        private void BeginRound(int nextRound)
        {
            round = Mathf.Clamp(nextRound, 1, 3);
            defeated = 0;
            ClearEnemies();
            SpawnRoundEnemies(round);
            BeginServe();
            GameSfx.Play(SfxId.EmotePop);
            BroadcastState(true);
        }

        private void SpawnRoundEnemies(int targetRound)
        {
            int count = RoundEnemyCount(targetRound);
            for (int i = 0; i < count; i++)
            {
                bool boss = false;
                StageObjectType type = boss
                    ? i == 0 ? StageObjectType.EnemyFlyerZigzag
                        : i == 1 ? StageObjectType.EnemyFlyerOrbit
                        : StageObjectType.EnemyFlyer
                    : StageObjectType.EnemyFlyer;
                Vector2 position = count == 1
                    ? Vector2.zero
                    : new Vector2(Mathf.Lerp(-8f, 8f, (i % 10) / 9f), 2.8f - (i / 10) * 2.8f);
                int hp = 1;
                CreateEnemy($"13-2_r{targetRound}_enemy_{i}", type, position, hp, boss, i, true);
            }
        }

        private StageRicochetEnemyTarget CreateEnemy(string id, StageObjectType type, Vector2 position,
            int hp, bool boss, int index, bool authoritative)
        {
            if (factory == null) return null;
            float size = RoundEnemySize(round);
            GameObject obj = factory.CreateSpawnedEnemy(type, id, position, size, transform, boss ? 7f : 3.2f, -1f);
            if (obj == null) return null;
            StageEnemyCharacter enemy = obj.GetComponent<StageEnemyCharacter>();
            if (enemy != null) enemy.enabled = false;
            StageRicochetEnemyTarget target = obj.AddComponent<StageRicochetEnemyTarget>();
            target.Configure(this, id, hp, boss, index, authoritative);
            enemies[id] = target;
            return target;
        }

        internal void HitEnemy(StageRicochetEnemyTarget target, Vector2 impact)
        {
            if (!HasAuthority || phase != Phase.Playing || target == null) return;
            if (!target.ApplyBallHit(impact)) return;
            enemyImpacts++;
            GameSfx.Play(SfxId.EnemyShellBounce);
            BroadcastState(true);
        }

        internal void NotifyEnemyDefeated(StageRicochetEnemyTarget target)
        {
            if (target == null) return;
            if (enemies.Remove(target.Id) && HasAuthority && phase == Phase.Playing) defeated++;
        }

        internal void NotifyPlayerReflection(Vector2 point)
        {
            StageRicochetImpactPulse.Create(transform, point);
            if (!HasAuthority) return;
            playerImpacts++;
            GameSfx.Play(SfxId.Ricochet);
        }

        internal void RequestLocalPlayerReflection(
            StageRicochetBall target,
            Vector2 point,
            Vector2 normal,
            Vector2 incomingVelocity)
        {
            if (!IsOnline() || HasAuthority || phase != Phase.Playing
                || onlineManager == null || target == null || target != ball
                || ballGeneration <= 0) return;

            onlineManager.SendGimmickData(new OnlineGimmickData
            {
                ObjectId = StageId,
                Kind = ReflectionRequestKind,
                Json = JsonUtility.ToJson(new ReflectionRequest
                {
                    Sequence = ++reflectionRequestSequence,
                    BallGeneration = ballGeneration,
                    Point = point,
                    Normal = normal,
                    IncomingVelocity = incomingVelocity
                })
            });
        }

        private void HandleReflectionRequest(string playerId, ReflectionRequest request)
        {
            if (!HasAuthority || phase != Phase.Playing || request == null
                || string.IsNullOrEmpty(playerId) || !IsLobbyPlayer(playerId)
                || ball == null || request.BallGeneration != ballGeneration
                || request.Normal.sqrMagnitude < 0.25f
                || request.IncomingVelocity.sqrMagnitude < 0.25f) return;

            string cooldownKey = playerId + ":" + ballGeneration;
            if (request.Sequence <= 0
                || lastReflectionRequestSequence.TryGetValue(cooldownKey, out int lastRequestSequence)
                    && request.Sequence <= lastRequestSequence) return;
            lastReflectionRequestSequence[cooldownKey] = request.Sequence;
            if (lastAcceptedReflectionAt.TryGetValue(cooldownKey, out float lastAccepted)
                && Time.unscaledTime - lastAccepted < ReflectionRequestCooldown) return;

            PlayerController2D player = stageManager != null
                ? stageManager.GetOnlinePlayerController(playerId)
                : null;
            if (player == null
                || !IsPointNearPlayer(player, request.Point, ReflectionRequestPlayerTolerance)) return;

            Rigidbody2D body = ball.Body;
            Vector2 currentVelocity = body != null ? body.linearVelocity : Vector2.zero;
            float speed = Mathf.Max(0.5f, currentVelocity.magnitude);
            float allowedDistance = ReflectionRequestPlayerTolerance
                + speed * ReflectionRequestTravelAllowance;
            if (Vector2.Distance(ball.transform.position, request.Point) > allowedDistance) return;

            Vector2 currentDirection = currentVelocity.sqrMagnitude > 0.1f
                ? currentVelocity.normalized
                : request.IncomingVelocity.normalized;
            if (Vector2.Dot(currentDirection, request.IncomingVelocity.normalized) < 0.15f) return;

            if (!ball.ApplyReportedPlayerReflection(
                    player,
                    request.Point,
                    request.Normal,
                    currentDirection * speed)) return;

            lastAcceptedReflectionAt[cooldownKey] = Time.unscaledTime;
            NotifyPlayerReflection(request.Point);
            BroadcastState(true);
        }

        private static bool IsPointNearPlayer(PlayerController2D player, Vector2 point, float tolerance)
        {
            if (player == null) return false;
            Collider2D[] colliders = player.GetComponentsInChildren<Collider2D>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null || !collider.enabled) continue;
                if (collider.isTrigger && collider.GetComponent<LineRenderer>() == null) continue;
                if (Vector2.Distance(collider.ClosestPoint(point), point) <= tolerance) return true;
            }
            return false;
        }

        private void CompleteRound()
        {
            DestroyBall();
            ClearEnemies();
            if (round >= 3)
            {
                phase = Phase.Clear;
                phaseRemaining = 2.4f;
                GameSfx.Play(SfxId.GoalReached);
            }
            else
            {
                phase = Phase.Intermission;
                phaseRemaining = 2f;
                GameSfx.Play(SfxId.GoalReached, 0.82f);
            }
            BroadcastState(true);
        }

        private void LoseBall()
        {
            DestroyBall();
            ballsLost++;
            GameSfx.Play(SfxId.PlayerHit);
            if (ballsLost >= 3)
            {
                phase = Phase.Failed;
                phaseRemaining = 3f;
                GameSfx.Play(SfxId.StageFailed);
            }
            else nextBallAt = Time.time + 0.9f;
            BroadcastState(true);
        }

        private void BeginServe()
        {
            if (!HasAuthority || ball != null) return;
            playingElapsed = 0f;
            int corner = Random.Range(0, 4);
            bool top = corner >= 2;
            bool right = (corner & 1) == 1;
            Vector2 position = new Vector2((right ? 1f : -1f) * (InnerHalfWidth - 0.75f),
                (top ? 1f : -1f) * (InnerHalfHeight - 0.75f));
            preparedBallDirection = top ? Vector2.down : Vector2.up;
            phase = Phase.Serve;
            lastServeCountdownCue = int.MinValue;
            phaseRemaining = initialServeStarted
                ? ServeCountdownSeconds
                : InitialServeCountdownSeconds;
            initialServeStarted = true;
            ball = StageRicochetBall.Create(transform, this, position, true);
            ballGeneration++;
            ball.PrepareLaunch(preparedBallDirection, GetCurrentBallSpeed(), Mathf.CeilToInt(phaseRemaining));
            BroadcastState(true);
        }

        private void UpdateServeCountdownAudio()
        {
            if (phase != Phase.Serve) return;
            int cue = Mathf.CeilToInt(phaseRemaining);
            if (cue < 1 || cue > 3 || cue == lastServeCountdownCue) return;
            lastServeCountdownCue = cue;
            GameSfx.Play(SfxId.StageCountdownTick);
        }

        private float GetCurrentBallSpeed()
        {
            return Mathf.Min(
                BallSpeed * MaximumBallSpeedMultiplier,
                BallSpeed + playingElapsed * StageRicochetBreakerController.BallAccelerationPerSecond);
        }

        private void DestroyBall()
        {
            if (ball != null) Destroy(ball.gameObject);
            ball = null;
        }

        private void ClearEnemies()
        {
            foreach (StageRicochetEnemyTarget target in enemies.Values)
                if (target != null) Destroy(target.gameObject);
            enemies.Clear();
        }

        private void BuildArena()
        {
            GameObject arena = new GameObject("13-2 Enemy Ricochet Arena");
            arena.transform.SetParent(transform, false);
            CreateSolid(arena.transform, "outer_left", StageObjectType.Wall,
                new Vector2(-OuterHalfWidth, 0f), new Vector2(0.7f, OuterHalfHeight * 2f + 0.7f), true);
            CreateSolid(arena.transform, "outer_right", StageObjectType.Wall,
                new Vector2(OuterHalfWidth, 0f), new Vector2(0.7f, OuterHalfHeight * 2f + 0.7f), true);
            RegisterExistingPassSurface("13-2_outer_bottom");
            CreateSolid(arena.transform, "outer_top", StageObjectType.Platform,
                new Vector2(0f, OuterHalfHeight), new Vector2(OuterHalfWidth * 2f + 0.7f, 0.7f), true);
            CreateSolid(arena.transform, "inner_left", StageObjectType.Wall,
                new Vector2(-InnerHalfWidth, 0f), new Vector2(0.62f, InnerHalfHeight * 2f), false);
            CreateSolid(arena.transform, "inner_right", StageObjectType.Wall,
                new Vector2(InnerHalfWidth, 0f), new Vector2(0.62f, InnerHalfHeight * 2f), false);
            CreateSolid(arena.transform, "inner_bottom", StageObjectType.OneWayPlatform,
                new Vector2(0f, -InnerHalfHeight), new Vector2(InnerHalfWidth * 2f, 0.45f), true);
            CreateSolid(arena.transform, "inner_top", StageObjectType.OneWayPlatform,
                new Vector2(0f, InnerHalfHeight), new Vector2(InnerHalfWidth * 2f, 0.45f), true);
            CreateJumpPad(arena.transform, "left_high_jump", new Vector2(-14.15f, -8.25f));
            CreateJumpPad(arena.transform, "right_high_jump", new Vector2(14.15f, -8.25f));
            CreateSolid(arena.transform, "left_upper_landing", StageObjectType.OneWayPlatform,
                new Vector2(-13.8f, 5.7f), new Vector2(3.1f, 0.45f), true);
            CreateSolid(arena.transform, "right_upper_landing", StageObjectType.OneWayPlatform,
                new Vector2(13.8f, 5.7f), new Vector2(3.1f, 0.45f), true);
            BuildMonitor(arena.transform);
        }

        private void CreateJumpPad(Transform parent, string id, Vector2 position)
        {
            if (factory == null) return;
            StageObjectData data = StageObjectFactory.CreateDefaultData(StageObjectType.JumpPad, position);
            data.objectId = "13-2_" + id;
            data.size = new Vector2(1.55f, 0.68f);
            data.position.y = -OuterHalfHeight + 0.35f + data.size.y * 0.5f;
            data.actionStrength = 82f;
            GameObject created = factory.Create(data, parent);
            if (created != null) StageRicochetBallPassSurface.Mark(created);
        }

        private void CreateSolid(Transform parent, string id, StageObjectType type,
            Vector2 position, Vector2 size, bool passThrough)
        {
            StageObjectData data = StageObjectFactory.CreateDefaultData(type, position);
            data.objectId = "13-2_" + id;
            data.size = size;
            data.keepSeparate = true;
            GameObject obj = factory?.Create(data, parent);
            if (passThrough && obj != null) StageRicochetBallPassSurface.Mark(obj);
        }

        private void RegisterExistingPassSurface(string id)
        {
            StageEditorObject[] markers = Object.FindObjectsByType<StageEditorObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < markers.Length; i++)
            {
                if (markers[i] == null || markers[i].objectId != id) continue;
                StageRicochetBallPassSurface.Mark(markers[i].gameObject);
                return;
            }
        }

        private void BuildMonitor(Transform parent)
        {
            GameObject board = new GameObject("13-2 Status Board");
            board.transform.SetParent(parent, false);
            board.transform.position = new Vector3(0f, 10.15f, 0.2f);
            DoodleMonitorVisuals.Build(board.transform, new Vector2(19f, 2.5f), 24);
            roundText = StageEscortController.CreateText(board.transform, "Round",
                new Vector3(-5.5f, 0.3f, -0.03f), 54, 0.12f, new Color(0.04f, 0.43f, 0.58f), 30);
            ballText = StageEscortController.CreateText(board.transform, "Balls",
                new Vector3(5.5f, 0.3f, -0.03f), 54, 0.12f, new Color(0.78f, 0.39f, 0.06f), 30);
            statusText = StageEscortController.CreateText(board.transform, "Status",
                new Vector3(0f, -0.55f, -0.03f), 48, 0.105f, new Color(0.1f, 0.28f, 0.5f), 30);
        }

        private void RefreshDisplay()
        {
            if (roundText == null) return;
            roundText.text = LocalizationManager.Format("ricochet_enemy_round", Mathf.Max(1, round), 3);
            ballText.text = LocalizationManager.Format("ricochet_enemy_balls", Mathf.Max(0, 3 - ballsLost), 3);
            if (phase == Phase.Intro || phase == Phase.Serve) statusText.text = Mathf.Max(1, Mathf.CeilToInt(phaseRemaining)).ToString();
            else if (phase == Phase.Intermission) statusText.text = LocalizationManager.Format("ricochet_enemy_next", Mathf.CeilToInt(phaseRemaining));
            else if (phase == Phase.Failed) statusText.text = LocalizationManager.T("ricochet_enemy_failed");
            else if (phase == Phase.Clear) statusText.text = LocalizationManager.T("ricochet_enemy_clear");
            else statusText.text = LocalizationManager.Format("ricochet_enemy_remaining", Mathf.Max(0, RoundDefeatTarget(round) - defeated));
        }

        private void LockCamera()
        {
            if (gameCamera == null) return;
            oldCameraPosition = gameCamera.transform.position;
            oldCameraSize = gameCamera.orthographicSize;
            oldCameraEnabled = cameraFollow != null && cameraFollow.enabled;
            if (cameraFollow != null) cameraFollow.enabled = false;
            float widthSize = (OuterHalfWidth + 1.2f) / Mathf.Max(0.2f, gameCamera.aspect);
            gameCamera.transform.position = new Vector3(0f, 0.75f, oldCameraPosition.z);
            gameCamera.orthographicSize = Mathf.Max(11.5f, widthSize);
            cameraLocked = true;
        }

        private void BroadcastState(bool force = false)
        {
            if (!IsOnline() || !HasAuthority || !force && Time.unscaledTime < nextStateAt) return;
            nextStateAt = Time.unscaledTime + 0.1f;
            List<EnemyState> states = new List<EnemyState>();
            foreach (StageRicochetEnemyTarget enemy in enemies.Values)
            {
                if (enemy == null || enemy.Hp <= 0) continue;
                states.Add(enemy.CreateState());
            }
            Rigidbody2D body = ball != null ? ball.Body : null;
            onlineManager.SendGimmickData(new OnlineGimmickData
            {
                ObjectId = StageId,
                Kind = StateKind,
                Json = JsonUtility.ToJson(new NetworkState
                {
                    Sequence = ++sequence,
                    PhaseValue = (int)phase,
                    Round = round,
                    BallsLost = ballsLost,
                    PhaseRemaining = phaseRemaining,
                    PlayingElapsed = playingElapsed,
                    BallPosition = ball != null ? (Vector2)ball.transform.position : Vector2.zero,
                    BallVelocity = body != null ? body.linearVelocity : Vector2.zero,
                    BallDirection = preparedBallDirection,
                    BallActive = ball != null,
                    BallGeneration = ballGeneration,
                    PlayerImpacts = playerImpacts,
                    EnemyImpacts = enemyImpacts,
                    Defeated = defeated,
                    Enemies = states.ToArray()
                })
            });
        }

        private void HandleNetworkData(OnlineGimmickData data)
        {
            if (data == null || data.ObjectId != StageId) return;
            if (data.Kind == ReflectionRequestKind)
            {
                if (HasAuthority)
                    HandleReflectionRequest(data.PlayerId, JsonUtility.FromJson<ReflectionRequest>(data.Json));
                return;
            }
            if (data.Kind != StateKind || HasAuthority || !IsHost(data.PlayerId)) return;
            NetworkState state = JsonUtility.FromJson<NetworkState>(data.Json);
            if (state == null || state.Sequence <= lastSequence) return;
            Phase previousPhase = phase;
            int previousBallsLost = ballsLost;
            if (lastSequence != 0)
            {
                if (state.PlayerImpacts > playerImpacts) GameSfx.Play(SfxId.Ricochet);
                if (state.EnemyImpacts > enemyImpacts) GameSfx.Play(SfxId.EnemyShellBounce);
            }
            playerImpacts = state.PlayerImpacts;
            enemyImpacts = state.EnemyImpacts;
            defeated = Mathf.Clamp(state.Defeated, 0, RoundDefeatTarget(state.Round));
            lastSequence = state.Sequence;
            phase = (Phase)Mathf.Clamp(state.PhaseValue, 0, (int)Phase.Clear);
            if (previousPhase != Phase.Serve && phase == Phase.Serve)
                lastServeCountdownCue = int.MinValue;
            if (previousPhase == Phase.Serve && phase == Phase.Playing)
                GameSfx.Play(SfxId.StageCountdownGo);
            else if (previousPhase == Phase.Playing
                && (phase == Phase.Intermission || phase == Phase.Clear))
                GameSfx.Play(SfxId.GoalReached, phase == Phase.Clear ? 1f : 0.82f);
            else if (previousPhase != Phase.Failed && phase == Phase.Failed)
                GameSfx.Play(SfxId.StageFailed);
            round = state.Round;
            ballsLost = state.BallsLost;
            if (ballsLost > previousBallsLost) GameSfx.Play(SfxId.PlayerHit);
            phaseRemaining = state.PhaseRemaining;
            playingElapsed = Mathf.Max(0f, state.PlayingElapsed);
            preparedBallDirection = state.BallDirection.sqrMagnitude > 0.01f
                ? state.BallDirection.normalized
                : Vector2.up;
            if (state.BallActive)
            {
                if (ball == null || ballGeneration != state.BallGeneration)
                {
                    DestroyBall();
                    ball = StageRicochetBall.Create(transform, this, state.BallPosition, false);
                    ballGeneration = state.BallGeneration;
                }
                if (phase == Phase.Serve)
                    ball.PrepareLaunch(preparedBallDirection, GetCurrentBallSpeed(), Mathf.CeilToInt(phaseRemaining));
                else ball.HideLaunchPreview();
                ball.SetReplicaTarget(state.BallPosition, state.BallVelocity);
            }
            else DestroyBall();
            ApplyEnemyStates(state.Enemies);
            RefreshDisplay();
        }

        private void ApplyEnemyStates(EnemyState[] states)
        {
            HashSet<string> seen = new HashSet<string>();
            if (states != null)
            {
                for (int i = 0; i < states.Length; i++)
                {
                    EnemyState state = states[i];
                    if (state == null || string.IsNullOrEmpty(state.Id)) continue;
                    seen.Add(state.Id);
                    if (!enemies.TryGetValue(state.Id, out StageRicochetEnemyTarget target) || target == null)
                        target = CreateEnemy(state.Id, (StageObjectType)state.Type, state.Position,
                            state.MaxHp, state.Boss, state.Index, false);
                    target?.ApplyReplica(state.Position, state.Velocity, state.Hp);
                }
            }
            List<string> remove = new List<string>();
            foreach (KeyValuePair<string, StageRicochetEnemyTarget> pair in enemies)
                if (!seen.Contains(pair.Key))
                {
                    if (pair.Value != null)
                    {
                        GameSfx.PlayAt(SfxId.EnemyDefeat, pair.Value.transform.position, 0.82f);
                        Destroy(pair.Value.gameObject);
                    }
                    remove.Add(pair.Key);
                }
            for (int i = 0; i < remove.Count; i++) enemies.Remove(remove[i]);
        }

        private bool IsOnline() => stageManager != null && stageManager.IsOnlineStageActive;

        private bool IsHost(string id)
        {
            OnlinePlayerInfo[] players = onlineManager?.CurrentLobby?.Players;
            if (players == null) return false;
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && players[i].IsHost && players[i].PlayerId == id) return true;
            return false;
        }

        private bool IsLobbyPlayer(string id)
        {
            OnlinePlayerInfo[] players = onlineManager?.CurrentLobby?.Players;
            if (players == null || string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && players[i].PlayerId == id) return true;
            return false;
        }

        internal EnemyState BuildEnemyState(StageRicochetEnemyTarget target)
        {
            return target != null ? target.CreateState() : null;
        }
    }

    [DisallowMultipleComponent]
    public sealed class StageRicochetEnemyTarget : MonoBehaviour
    {
        private StageRicochetEnemyChallengeController owner;
        private StageEnemyCharacter enemy;
        private Rigidbody2D body;
        private TextMesh hpText;
        private Vector2 velocity;
        private Vector2 replicaTarget;
        private Vector2 replicaVelocity;
        private bool hasReplicaTarget;
        private string id;
        private int hp;
        private int maxHp;
        private int index;
        private bool boss;
        private bool authoritative;
        private float nextTurnAt;
        private float nextHitAt;

        public string Id => id;
        public int Hp => hp;

        internal void Configure(StageRicochetEnemyChallengeController controller, string targetId,
            int health, bool isBoss, int targetIndex, bool hasAuthority)
        {
            owner = controller;
            id = targetId;
            hp = maxHp = Mathf.Max(1, health);
            boss = isBoss;
            index = targetIndex;
            authoritative = hasAuthority;
            enemy = GetComponent<StageEnemyCharacter>();
            body = GetComponent<Rigidbody2D>();
            CapsuleCollider2D hitbox = GetComponent<CapsuleCollider2D>();
            if (body != null)
            {
                body.bodyType = RigidbodyType2D.Kinematic;
                body.gravityScale = 0f;
                body.linearVelocity = Vector2.zero;
            }
            if (hitbox != null)
            {
                hitbox.isTrigger = false;
                hitbox.size *= 1.2f;
            }
            float angle = (35f + targetIndex * 117f) * Mathf.Deg2Rad;
            velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)).normalized * (boss ? 7f : 3.2f);
            nextTurnAt = Time.time + 0.35f + targetIndex * 0.12f;
            BuildBadge();
        }

        private void FixedUpdate()
        {
            if (!authoritative || body == null || hp <= 0) return;
            if (boss && Time.time >= nextTurnAt)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(6.2f, 8.2f);
                nextTurnAt = Time.time + Random.Range(0.32f, 0.72f);
            }
            Vector2 next = body.position + velocity * Time.fixedDeltaTime;
            if (next.x < -11.1f || next.x > 11.1f) { velocity.x = -velocity.x; next.x = Mathf.Clamp(next.x, -11.1f, 11.1f); }
            if (next.y < -4.5f || next.y > 4.5f) { velocity.y = -velocity.y; next.y = Mathf.Clamp(next.y, -4.5f, 4.5f); }
            if (!boss) velocity = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 1.7f + index) * 0.5f) * velocity;
            body.MovePosition(next);
        }

        private void Update()
        {
            if (authoritative || !hasReplicaTarget || hp <= 0) return;
            Vector2 predicted = replicaTarget + replicaVelocity * 0.07f;
            float blend = 1f - Mathf.Exp(-16f * Time.deltaTime);
            if (body != null) body.position = Vector2.Lerp(body.position, predicted, blend);
            else transform.position = Vector2.Lerp(transform.position, predicted, blend);
        }

        internal bool ApplyBallHit(Vector2 point)
        {
            if (!authoritative || hp <= 0 || Time.time < nextHitAt) return false;
            nextHitAt = Time.time + 0.14f;
            hp--;
            ImpactPresentationPause.Play(transform);
            RefreshBadge();
            StageRicochetImpactPulse.Create(transform.parent, point);
            if (hp > 0) return true;
            GameSfx.Play(SfxId.EnemyDefeat, 0.9f);
            owner?.NotifyEnemyDefeated(this);
            if (enemy != null) enemy.ApplyDefeated();
            else gameObject.SetActive(false);
            return true;
        }

        internal void ApplyReplica(Vector2 position, Vector2 targetVelocity, int health)
        {
            velocity = targetVelocity;
            replicaVelocity = targetVelocity;
            replicaTarget = position;
            hasReplicaTarget = true;
            hp = Mathf.Clamp(health, 0, maxHp);
            Vector2 current = body != null ? body.position : (Vector2)transform.position;
            if ((current - position).sqrMagnitude > 16f)
            {
                if (body != null) body.position = position;
                else transform.position = position;
            }
            RefreshBadge();
        }

        internal StageRicochetEnemyChallengeController.EnemyState CreateState()
        {
            return new StageRicochetEnemyChallengeController.EnemyState
            {
                Id = id,
                Type = (int)(GetComponent<StageEditorObject>()?.type ?? StageObjectType.EnemyFlyer),
                Position = transform.position,
                Velocity = velocity,
                Hp = hp,
                MaxHp = maxHp,
                Boss = boss,
                Index = index
            };
        }

        private void BuildBadge()
        {
            GameObject badge = new GameObject(boss ? "Boss HP" : "Enemy HP");
            badge.transform.SetParent(transform, false);
            badge.transform.localPosition = new Vector3(0f, boss ? 0.85f : 1.05f, -0.08f);
            hpText = badge.AddComponent<TextMesh>();
            hpText.anchor = TextAnchor.MiddleCenter;
            hpText.alignment = TextAlignment.Center;
            hpText.fontSize = 40;
            hpText.characterSize = 0.065f;
            hpText.color = boss ? new Color(1f, 0.22f, 0.62f) : new Color(0.7f, 0.08f, 0.12f);
            badge.GetComponent<MeshRenderer>().sortingOrder = 48;
            if (boss)
            {
                StageGun.AddLine(transform, "Boss Crown", new[]
                {
                    new Vector2(-0.28f, 0.53f), new Vector2(-0.43f, 0.83f), new Vector2(-0.18f, 0.71f),
                    new Vector2(0f, 0.94f), new Vector2(0.18f, 0.71f), new Vector2(0.43f, 0.83f),
                    new Vector2(0.28f, 0.53f), new Vector2(-0.28f, 0.53f)
                }, 0.08f, new Color(1f, 0.65f, 0.05f), 47);
            }
            RefreshBadge();
        }

        private void RefreshBadge()
        {
            if (hpText != null) hpText.text = "♥" + Mathf.Max(0, hp);
        }
    }
}

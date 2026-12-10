using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    [DisallowMultipleComponent]
    public sealed class StageSideScrollBossChaseController : StageEliminationChallengeController
    {
        private const string StageId = "15-2";
        private const string StateKind = "side_boss_state";
        private const string AttackKind = "side_boss_attack";
        private const string WeaponRequestKind = "side_boss_weapon_request";
        private const string EliminateRequestKind = "side_boss_eliminate_request";
        private const string EliminateKind = "side_boss_eliminate";
        private const float FloorY = -3.8f;
        private const float StartDelay = 3f;
        private const int MaximumHealth = 100;
        private const int CounterBombDamage = 20;
        private const float GiantHandWarningDuration = 1.35f;
        private const float GiantHandMaximumReach = 14f;
        private const float GiantHandTipReach = 2.3f;
        private const float GiantHandHitHalfHeight = 1.35f;

        private enum Phase { Ready, Running, Defeated, Failed }
        private enum AttackType { Barrage, AimedShot, Laser, BreakFloor, GiantHand }

        [System.Serializable]
        private sealed class ChaseState
        {
            public int Sequence;
            public int Phase;
            public float Elapsed;
            public float ScrollX;
            public float BossX;
            public int BossHealth;
            public bool[] ActivatedWeapons;
            public string[] EliminatedIds;
        }

        [System.Serializable]
        private sealed class AttackState
        {
            public int Sequence;
            public int Type;
            public Vector2 Origin;
            public Vector2 Target;
            public float Lane;
            public int FloorIndex;
        }

        [System.Serializable] private sealed class EliminationState { public string PlayerId; }
        [System.Serializable] private sealed class WeaponRequest { public int Index; }

        private sealed class BossDecayPiece
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public Vector2 Velocity;
            public float Spin;
            public Vector3 InitialScale;
            public Color InitialColor;
        }

        private readonly HashSet<string> participants = new HashSet<string>();
        private readonly HashSet<string> eliminated = new HashSet<string>();
        private readonly HashSet<int> receivedAttacks = new HashSet<int>();
        private readonly HashSet<string> redrawingPlayers = new HashSet<string>();
        private readonly HashSet<int> landedCounterBombs = new HashSet<int>();
        private readonly List<PlayerController2D> hiddenPlayers = new List<PlayerController2D>();
        private readonly List<StageSideBossFloor> floors = new List<StageSideBossFloor>();
        private readonly List<StageSideBossWeapon> weapons = new List<StageSideBossWeapon>();

        private StageManager stageManager;
        private OnlineManager onlineManager;
        private UIManager uiManager;
        private StageObjectFactory objectFactory;
        private Camera gameCamera;
        private CameraFollow2D cameraFollow;
        private Vector3 previousCameraPosition;
        private float previousCameraSize;
        private bool previousFollowEnabled;
        private Transform boss;
        private Transform bossFace;
        private SpriteRenderer bossCore;
        private SpriteRenderer bossDamageFlashOverlay;
        private Coroutine bossHitFlashRoutine;
        private TextMesh monitorMain;
        private TextMesh monitorSub;
        private Transform hpFill;
        private PlayerController2D[] players = System.Array.Empty<PlayerController2D>();
        private bool[] activatedWeapons;
        private Phase phase = Phase.Ready;
        private float elapsed;
        private float scrollX;
        private float bossX = -15f;
        private float replicaScrollTarget;
        private float replicaBossTarget = -15f;
        private float replicaScrollVelocity;
        private float replicaSnapshotAt;
        private float replicaScrollSmoothVelocity;
        private float replicaBossSmoothVelocity;
        private bool hasReplicaTarget;
        private float nextAttackAt = 6f;
        private float nextBroadcastAt;
        private float nextPlayerRefreshAt;
        private int bossHealth = MaximumHealth;
        private int sequence;
        private int receivedSequence;
        private int attackSequence;
        private int attackCursor;
        private bool controlsReleased;
        private bool retryStarted;
        private bool restored;
        private bool bossDefeatVisualStarted;

        public override bool UsesGlobalFallBoundary => false;
        internal bool RemoteMotionReadyForTest => HasAuthority || hasReplicaTarget;
        private bool HasAuthority => stageManager == null || !stageManager.IsOnlineStageActive || stageManager.IsOnlineStageHost;

        private void Awake()
        {
            stageManager = Object.FindFirstObjectByType<StageManager>();
            onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            uiManager = Object.FindFirstObjectByType<UIManager>();
            objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
            gameCamera = Camera.main;
        }

        private void OnEnable()
        {
            if (onlineManager == null) onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            if (onlineManager != null) onlineManager.GimmickDataReceived += HandleNetworkData;
        }

        private void OnDisable()
        {
            if (onlineManager != null) onlineManager.GimmickDataReceived -= HandleNetworkData;
            RestoreStageState();
        }

        private void Start()
        {
            RuntimeStageEditor editor = Object.FindFirstObjectByType<RuntimeStageEditor>();
            if (editor != null && editor.IsEditing) { enabled = false; return; }
            BuildStage();
            BuildBoss();
            BuildMonitor();
            RefreshPlayers();
            CaptureParticipants();
            activatedWeapons = new bool[weapons.Count];
            PositionPlayersAtStart();
            LockCamera();
            SetLocalControls(false);
            BroadcastState(true);
        }

        private void Update()
        {
            if (stageManager == null || stageManager.CurrentStageId != StageId) return;
            if (phase == Phase.Ready) StabilizePlayersOnStartFloor();
            HandleRedrawProtection();
            RefreshCountdown();
            if (phase == Phase.Defeated || phase == Phase.Failed) { UpdateCameraAndBoss(); return; }

            if (HasAuthority)
            {
                elapsed += Time.deltaTime;
                if (phase == Phase.Ready && elapsed >= StartDelay)
                {
                    phase = Phase.Running;
                    controlsReleased = true;
                    SetLocalControls(true);
                    nextAttackAt = elapsed + 2.5f;
                    GameSfx.Play(SfxId.StageCountdownGo, 1.15f);
                }
                if (phase == Phase.Running)
                {
                    float progress = Mathf.Clamp01(scrollX / 180f);
                    scrollX += Mathf.Lerp(2.25f, 3.15f, Mathf.InverseLerp(0.62f, 1f, progress)) * Time.deltaTime;
                    bossX = scrollX - Mathf.Lerp(15.2f, 12.8f, progress);
                    CheckPlayers();
                    CheckCounterWeapons();
                    if (elapsed >= nextAttackAt) BeginAttack(progress);
                    if (AreAllEliminated()) BeginFailure();
                }
                BroadcastState(false);
            }
            else
            {
                UpdateReplicaMotion();
                CheckLocalFallOrCatch();
            }
            UpdateCameraAndBoss();
            RefreshMonitor();
        }

        private void BuildStage()
        {
            CreateFloor(-14f, 16f, FloorY, false);
            CreateFloor(19f, 34f, FloorY, false);
            CreateFloor(34f, 47f, FloorY + 1f, false);
            CreateMovingFloor(new Vector2(49.5f, FloorY - 0.1f), new Vector2(5f, 0.55f), Vector2.up * 1.6f);
            CreateFloor(52f, 67f, FloorY, false);
            CreateFloor(67f, 75f, FloorY, true);
            CreateFloor(78f, 94f, FloorY - 0.6f, false);
            CreateMovingFloor(new Vector2(97f, FloorY + 0.4f), new Vector2(5.5f, 0.55f), Vector2.right * 1.6f);
            CreateFloor(100f, 119f, FloorY + 0.2f, false);
            CreateFloor(122f, 137f, FloorY - 0.7f, true);
            CreateFloor(140f, 155f, FloorY + 0.8f, false);
            CreateFloor(158f, 176f, FloorY - 0.2f, false);
            CreateFloor(179f, 194f, FloorY, false);

            CreateStep(27f, FloorY + 1.15f, 3.2f);
            CreateStep(31f, FloorY + 2.05f, 3.2f);
            CreateStep(84f, FloorY + 1.1f, 4f);
            CreateStep(88.5f, FloorY + 2f, 3.4f);
            CreateStep(145f, FloorY + 2.1f, 4.5f);
            CreateStep(151f, FloorY + 3f, 4.5f);

            CreateSpikes(11f, FloorY + 0.48f, 3);
            CreateSpikes(39f, FloorY + 1.48f, 4);
            CreateSpikes(59f, FloorY + 0.48f, 3);
            CreateSpikes(106f, FloorY + 0.68f, 4);
            // The fifth bomb button already creates its own approach spring at
            // x=144.8, so do not stack a second spring beside these spikes.
            CreateSpikes(146f, FloorY + 1.28f, 3, false);
            CreateSpikes(169f, FloorY + 0.28f, 5);

            CreateJumpPad(14f, FloorY + 0.55f);
            CreateJumpPad(44f, FloorY + 1.55f);
            CreateJumpPad(73f, FloorY + 0.55f);
            CreateJumpPad(115f, FloorY + 0.75f);
            CreateJumpPad(174f, FloorY + 0.35f);

            // Raised dodge routes: each one starts a little beyond its jump pad
            // and matches the height of the first ceiling-button platform. The
            // three low barrage lanes pass underneath a player standing here.
            CreateElevatedDodgeFloor(14f);
            CreateElevatedDodgeFloor(44f);
            CreateElevatedDodgeFloor(73f);
            CreateElevatedDodgeFloor(115f);
            CreateElevatedDodgeFloor(153f);
            CreateElevatedDodgeFloor(174f);

            CreateCeilingBombButton(27.5f, 0.7f);
            CreateCeilingBombButton(56f, 0.15f);
            CreateCeilingBombButton(87f, 1.15f, -0.6f);
            CreateCeilingBombButton(112f, 0.45f, 0.2f);
            CreateCeilingBombButton(147f, 1.55f, 0.8f);
            CreateCeilingBombButton(184f, 0.35f);
        }

        private void CreateElevatedDodgeFloor(float jumpPadX)
        {
            const float firstButtonFloorY = 0.7f;
            const float landingOffset = 2.1f;
            // Keep this at one factory segment so there is no collider seam in
            // the middle of the landing area.
            const float platformWidth = 5f;
            float left = jumpPadX + landingOffset;
            CreateFloor(left, left + platformWidth, firstButtonFloorY, false);
        }

        private StageSideBossFloor CreateFloor(float left, float right, float y, bool crumble)
        {
            float totalWidth = Mathf.Max(0.5f, right - left);
            int pieceCount = Mathf.Max(1, Mathf.CeilToInt(totalWidth / 5f));
            float pieceWidth = totalWidth / pieceCount;
            StageSideBossFloor first = null;
            for (int i = 0; i < pieceCount; i++)
            {
                float pieceLeft = left + pieceWidth * i;
                StageSideBossFloor piece = CreateFloorPiece(pieceLeft, pieceLeft + pieceWidth, y, crumble);
                if (first == null) first = piece;
            }
            return first;
        }

        private StageSideBossFloor CreateFloorPiece(float left, float right, float y, bool crumble)
        {
            GameObject root = new GameObject(crumble ? "Crumbling Escape Floor" : "Escape Floor");
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3((left + right) * 0.5f, y, 0f);
            root.layer = 6;
            Vector2 size = new Vector2(right - left, 0.65f);
            string visualKey = "15-2-floor-"
                + Mathf.RoundToInt(left * 100f) + "-"
                + Mathf.RoundToInt(right * 100f) + "-"
                + Mathf.RoundToInt(y * 100f);
            StageObjectFactory.AddSpaceFuturisticPanelVisual(
                root.transform,
                size,
                visualKey,
                -4,
                crumble);
            BoxCollider2D collider = root.AddComponent<BoxCollider2D>(); collider.size = size;
            if(StageArtRollout.Includes(StageId))TitleCrayonSurface.AttachColliderTerrain(collider,StageArtRollout.Profile(StageId));
            StageSideBossFloor floor = root.AddComponent<StageSideBossFloor>();
            floor.Configure(collider, crumble);
            floors.Add(floor);
            return floor;
        }

        private void CreateStep(float x, float y, float width) => CreateFloor(x - width * 0.5f, x + width * 0.5f, y, false);

        private void CreateMovingFloor(Vector2 position, Vector2 size, Vector2 travel)
        {
            GameObject root = new GameObject("Moving Escape Floor");
            root.transform.SetParent(transform, false); root.transform.position = position;
            root.layer = 6;
            string visualKey = "15-2-moving-floor-"
                + Mathf.RoundToInt(position.x * 100f) + "-"
                + Mathf.RoundToInt(position.y * 100f);
            StageObjectFactory.AddSpaceFuturisticPanelVisual(
                root.transform,
                size,
                visualKey,
                -4);
            BoxCollider2D collider = root.AddComponent<BoxCollider2D>(); collider.size = size;
            Rigidbody2D body = root.AddComponent<Rigidbody2D>(); body.bodyType = RigidbodyType2D.Kinematic; body.interpolation = RigidbodyInterpolation2D.Interpolate;
            root.AddComponent<StageSideBossMovingFloor>().Configure(position, travel);
        }

        private void CreateSpikes(float startX, float y, int count, bool createLeadJumpPad = true)
        {
            // Spike rows normally get an approach pad. A nearby authored pad can
            // opt out so two springs are never stacked beside each other.
            if (createLeadJumpPad) CreateJumpPad(startX - 2f, y + 0.05f, floorHeightOffset: 0.02f);
            if (objectFactory == null) objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
            if (objectFactory == null) objectFactory = gameObject.AddComponent<StageObjectFactory>();
            float width = count * 0.72f;
            StageObjectData data = StageObjectFactory.CreateDefaultData(
                StageObjectType.Spike,
                new Vector2(startX + width * 0.5f - 0.36f, y));
            data.objectId = "15-2_spikes_" + Mathf.RoundToInt(startX * 10f);
            data.size = new Vector2(width, 0.75f);
            data.keepSeparate = true;
            objectFactory.Create(data, transform);
        }

        private void CreateJumpPad(float x, float y, float floorHeightOffset = 0f)
        {
            if (objectFactory == null) objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
            if (objectFactory == null) objectFactory = gameObject.AddComponent<StageObjectFactory>();
            StageObjectData data = StageObjectFactory.CreateDefaultData(StageObjectType.JumpPad, new Vector2(x, y));
            data.objectId = "15-2_jump_" + Mathf.RoundToInt(x * 10f) + "_" + Mathf.RoundToInt(y * 10f);
            data.size = Vector2.one;
            // Keep the existing ID, then seat the base on the 0.65-high floor.
            // Authored y used floor center + 0.55; contact needs 0.325 + 0.5.
            data.position.y += 0.275f + floorHeightOffset;
            // The old stage-only pad launched at 13. This existing pad launches at
            // 39, preserving the requested roughly three-times higher jump.
            data.actionStrength = 39f;
            data.keepSeparate = true;
            GameObject jumpObject = objectFactory.Create(data, transform);
            JumpPad jumpPad = jumpObject != null ? jumpObject.GetComponentInChildren<JumpPad>(true) : null;
            // The common jump pad normally triples bird launch power. This stage
            // already uses a three-times stronger pad, so stacking both bonuses
            // would launch birds at 117 instead of the intended 39.
            jumpPad?.ConfigureBirdMultiplier(1f);
        }

        private void CreateCeilingBombButton(float x, float ceilingY, float floorHeightOffset = 0f)
        {
            const float ceilingThickness = 0.55f;
            const float buttonHeight = 0.72f;
            // The factory's drawn base occupies 33% of the configured button
            // height above the upside-down root pivot.
            const float buttonVisualTopRatio = 0.33f;
            CreateButtonCeiling(x, ceilingY);
            CreateJumpPad(x - 2.2f, FloorY + 0.55f, floorHeightOffset);
            if (objectFactory == null) objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
            if (objectFactory == null) objectFactory = gameObject.AddComponent<StageObjectFactory>();
            StageSideBossWeapon weapon = StageSideBossWeapon.Create(
                transform,
                weapons.Count,
                // Put the visible base (not the larger interaction trigger)
                // exactly against the underside of the ceiling.
                new Vector2(x, ceilingY - ceilingThickness * 0.5f - buttonHeight * buttonVisualTopRatio),
                objectFactory,
                this,
                HasAuthority);
            weapons.Add(weapon);
        }

        private void CreateButtonCeiling(float x, float y)
        {
            GameObject root = new GameObject("Bomb Button Ceiling");
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3(x, y, 0f);
            root.layer = 6;
            Vector2 size = new Vector2(4.2f, 0.55f);
            string visualKey = "15-2-button-ceiling-"
                + Mathf.RoundToInt(x * 100f) + "-"
                + Mathf.RoundToInt(y * 100f);
            StageObjectFactory.AddSpaceFuturisticPanelVisual(
                root.transform,
                size,
                visualKey,
                -4);
            BoxCollider2D collider = root.AddComponent<BoxCollider2D>(); collider.size = size;
        }

        private void BuildBoss()
        {
            boss = new GameObject("15-2 Crayon Stalker").transform;
            boss.SetParent(transform, false);
            bossFace = new GameObject("Giant Boss Doodle").transform;
            bossFace.SetParent(boss, false);
            bossCore = AddDisc(bossFace, "Boss Ink", Vector2.zero, new Vector2(7.4f, 8.3f), new Color(0.25f, 0.04f, 0.38f), 70);
            AddDisc(bossFace, "Left Eye", new Vector2(-1.45f, 1.1f), new Vector2(1.2f, 1.5f), Color.white, 73);
            AddDisc(bossFace, "Right Eye", new Vector2(1.35f, 1.1f), new Vector2(1.2f, 1.5f), Color.white, 73);
            AddDisc(bossFace, "Left Pupil", new Vector2(-1.15f, 0.95f), new Vector2(0.42f, 0.62f), Color.black, 74);
            AddDisc(bossFace, "Right Pupil", new Vector2(1.65f, 0.95f), new Vector2(0.42f, 0.62f), Color.black, 74);
            Color ink = new Color(0.08f, 0.01f, 0.12f);
            StageEscortController.AddLine(bossFace, new Vector2(-2.2f, 2.2f), new Vector2(-0.55f, 1.65f), 0.3f, ink, 76);
            StageEscortController.AddLine(bossFace, new Vector2(2.15f, 2.25f), new Vector2(0.55f, 1.65f), 0.3f, ink, 76);
            StageEscortController.AddLine(bossFace, new Vector2(-2.25f, -1.25f), new Vector2(0f, -2.25f), 0.28f, Color.white, 76);
            StageEscortController.AddLine(bossFace, new Vector2(0f, -2.25f), new Vector2(2.25f, -1.25f), 0.28f, Color.white, 76);
            for (int i = 0; i < 7; i++)
            {
                float y = -1.25f - i % 2 * 0.65f;
                float x = -1.8f + i * 0.6f;
                StageEscortController.AddLine(bossFace, new Vector2(x, y), new Vector2(x + 0.25f, y - 0.75f), 0.16f, Color.white, 77);
            }
            StageEscortController.AddLine(bossFace, new Vector2(-3.1f, 1.5f), new Vector2(-4.3f, 3.4f), 0.34f, ink, 69);
            StageEscortController.AddLine(bossFace, new Vector2(3.1f, 1.5f), new Vector2(4.1f, 3.55f), 0.34f, ink, 69);
            StageEscortController.AddLine(bossFace, new Vector2(-3.4f, -0.4f), new Vector2(-5f, -1.6f), 0.38f, new Color(0.62f, 0.12f, 0.78f), 69);
            StageEscortController.AddLine(bossFace, new Vector2(3.4f, -0.4f), new Vector2(4.9f, -1.5f), 0.38f, new Color(0.62f, 0.12f, 0.78f), 69);
            SpriteRenderer messyBoss = NicoDrawBossArt.Apply(
                bossFace, "boss-chase", new Vector2(10f, 7f), 70);
            if (messyBoss != null) bossCore = messyBoss;
            CreateBossDamageFlashOverlay();
        }

        private void CreateBossDamageFlashOverlay()
        {
            if (bossCore == null || bossCore.sprite == null) return;
            GameObject overlay = new GameObject("Boss Damage Flash");
            overlay.transform.SetParent(bossCore.transform, false);
            bossDamageFlashOverlay = overlay.AddComponent<SpriteRenderer>();
            bossDamageFlashOverlay.sprite = bossCore.sprite;
            bossDamageFlashOverlay.drawMode = bossCore.drawMode;
            bossDamageFlashOverlay.size = bossCore.size;
            bossDamageFlashOverlay.flipX = bossCore.flipX;
            bossDamageFlashOverlay.flipY = bossCore.flipY;
            bossDamageFlashOverlay.sortingLayerID = bossCore.sortingLayerID;
            bossDamageFlashOverlay.sortingOrder = bossCore.sortingOrder + 12;
            bossDamageFlashOverlay.color = new Color(1f, 0.04f, 0.03f, 0f);
        }

        private void BuildMonitor()
        {
            GameObject monitor = new GameObject("15-2 Chase Monitor");
            monitor.transform.SetParent(transform, false);
            DoodleMonitorVisuals.Build(monitor.transform, new Vector2(12.8f, 2.05f), 178);
            DoodleMonitorVisuals.AddHealthTrack(monitor.transform, new Vector2(0f, -0.28f), new Vector2(8.8f, 0.32f), 181, 184);
            GameObject fill = new GameObject("Boss HP Fill"); fill.transform.SetParent(monitor.transform, false);
            fill.transform.localPosition = new Vector3(-4.4f, -0.28f, -0.03f); fill.transform.localScale = new Vector3(8.8f, 0.22f, 1f);
            SpriteRenderer renderer = fill.AddComponent<SpriteRenderer>(); renderer.sprite = StageLinkedShieldSurvivalController.GetSquareSprite(); renderer.color = DoodleMonitorVisuals.Cyan; renderer.sortingOrder = 184;
            hpFill = fill.transform;
            monitorMain = StageEscortController.CreateText(monitor.transform, "Main", new Vector3(0f, 0.4f, -0.04f), 48, 0.12f, new Color(0.08f, 0.25f, 0.48f), 185);
        }

        private void BeginAttack(float progress)
        {
            List<AttackType> choices = new List<AttackType> { AttackType.Barrage, AttackType.AimedShot };
            if (progress >= 0.32f) { choices.Add(AttackType.Laser); choices.Add(AttackType.BreakFloor); choices.Add(AttackType.GiantHand); }
            AttackType type = choices[attackCursor++ % choices.Count];
            if (progress >= 0.72f && Random.value < 0.55f) type = choices[Random.Range(0, choices.Count)];
            float interval = progress >= 0.72f ? 1.85f : progress >= 0.32f ? 2.75f : 3.8f;
            nextAttackAt = elapsed + interval;
            AttackState state = BuildAttack(type);
            ApplyAttack(state);
            if (stageManager.IsOnlineStageActive) Send(AttackKind, state);
        }

        private AttackState BuildAttack(AttackType type)
        {
            PlayerController2D targetPlayer = RandomLivingPlayer();
            Vector2 target = targetPlayer != null
                ? (Vector2)targetPlayer.transform.position
                : new Vector2(scrollX + 2f, FloorY + 1f);
            float lane = type == AttackType.Laser
                ? (Random.value < 0.5f ? FloorY + 1.05f : FloorY + 4.1f)
                : Random.Range(FloorY + 0.8f, FloorY + 5.5f);
            int floorIndex = FindBreakableFloorAhead();
            return new AttackState
            {
                Sequence = ++attackSequence,
                Type = (int)type,
                Origin = new Vector2(bossX + 2.8f, lane),
                Target = target,
                Lane = lane,
                FloorIndex = floorIndex
            };
        }

        private void ApplyAttack(AttackState state)
        {
            if (state == null || !receivedAttacks.Add(state.Sequence)) return;
            StartCoroutine(RunAttack(state));
        }

        private IEnumerator RunAttack(AttackState state)
        {
            AttackType type = (AttackType)state.Type;
            if (type == AttackType.Barrage) yield return RunBarrage(state);
            else if (type == AttackType.AimedShot) yield return RunAimedShot(state);
            else if (type == AttackType.Laser) yield return RunLaser(state);
            else if (type == AttackType.BreakFloor) yield return RunBreakFloor(state);
            else yield return RunGiantHand(state);
        }

        private IEnumerator RunBarrage(AttackState state)
        {
            GameSfx.PlayAt(SfxId.BossAttackWarning, new Vector2(scrollX - 6f, 5.8f));
            yield return new WaitForSeconds(0.9f);
            const int count = 3;
            System.Random random = new System.Random(state.Sequence * 7919 + 152);
            for (int i = 0; i < count; i++)
            {
                float y = FloorY + 0.8f + (i % 4) * 1.55f + Mathf.Lerp(-0.25f, 0.25f, (float)random.NextDouble());
                float speed = Mathf.Lerp(8f, 11f, (float)random.NextDouble());
                Vector2 origin = new Vector2(state.Origin.x, y);
                StageSideBossProjectile.Create(transform, this, origin, Vector2.right * speed, HasAuthority, false);
                GameSfx.PlayAt(SfxId.CannonFire, origin, 0.35f);
                yield return new WaitForSeconds(0.12f);
            }
        }

        private IEnumerator RunAimedShot(AttackState state)
        {
            GameObject marker = CreateTargetMarker(state.Target, 1.15f);
            GameSfx.PlayAt(SfxId.BossAttackWarning, state.Target, 1.05f);
            yield return new WaitForSeconds(1.25f);
            if (marker != null) Destroy(marker);
            Vector2 direction = (state.Target - state.Origin).normalized;
            StageSideBossProjectile.Create(transform, this, state.Origin, direction * 17f, HasAuthority, true);
            GameSfx.PlayAt(SfxId.CannonFire, state.Origin, 0.8f);
        }

        private IEnumerator RunLaser(AttackState state)
        {
            Vector2 center = new Vector2(scrollX + 1f, state.Lane);
            GameObject warning = CreateWarningRect(center, new Vector2(34f, 2.2f), new Color(1f, 0.2f, 0.08f, 0.2f));
            GameSfx.PlayAt(SfxId.BossBeamCharge, new Vector2(bossX, state.Lane), 1.05f);
            yield return new WaitForSeconds(1.65f);
            if (warning != null) Destroy(warning);
            GameSfx.PlayAt(SfxId.BeamFire, new Vector2(bossX, state.Lane), 1f);
            GameObject laser = BossAttackVisuals.CreateLaser(transform,
                new Vector2(scrollX - 16f, state.Lane),
                new Vector2(scrollX + 18f, state.Lane), 1.05f, 121);
            if (HasAuthority) HitPlayersInHorizontalBand(state.Lane, 1.1f);
            yield return new WaitForSeconds(0.2f);
            if (laser != null) Destroy(laser);
        }

        private IEnumerator RunBreakFloor(AttackState state)
        {
            if (state.FloorIndex < 0 || state.FloorIndex >= floors.Count) yield break;
            StageSideBossFloor floor = floors[state.FloorIndex];
            if (floor == null) yield break;
            floor.SetWarning(true);
            GameSfx.PlayAt(SfxId.CrumblingFloorWarning, floor.transform.position, 1.05f);
            yield return new WaitForSeconds(1.45f);
            yield return floor.BreakTemporarily(3.8f);
        }

        private IEnumerator RunGiantHand(AttackState state)
        {
            float dangerLength = GiantHandMaximumReach + GiantHandTipReach;
            Vector2 warningSize = new Vector2(dangerLength, GiantHandHitHalfHeight * 2f);
            Vector2 center = new Vector2(
                PredictGiantHandOriginX(GiantHandWarningDuration) + dangerLength * 0.5f,
                state.Lane);
            GameObject warning = CreateWarningRect(center, warningSize, new Color(0.95f, 0.18f, 0.35f, 0.2f));
            GameSfx.PlayAt(SfxId.BossAttackWarning, center, 1.05f);
            float warningTimer = 0f;
            while (warningTimer < GiantHandWarningDuration && phase == Phase.Running)
            {
                warningTimer += Time.deltaTime;
                float remaining = Mathf.Max(0f, GiantHandWarningDuration - warningTimer);
                if (warning != null)
                {
                    warning.transform.position = new Vector3(
                        PredictGiantHandOriginX(remaining) + dangerLength * 0.5f,
                        state.Lane,
                        warning.transform.position.z);
                }
                yield return null;
            }
            if (warning != null) Destroy(warning);
            if (phase != Phase.Running) yield break;
            GameSfx.PlayAt(SfxId.BossDash, new Vector2(bossX + 1f, state.Lane), 1.05f);
            GameObject hand = CreateGiantDoodleHand(out LineRenderer armOutline, out LineRenderer armFill, out Transform handTip);
            hand.transform.position = new Vector3(bossX + 1f, state.Lane, -0.3f);

            float timer = 0f;
            while (timer < 0.34f && phase == Phase.Running)
            {
                timer += Time.deltaTime;
                float normalized = Mathf.Clamp01(timer / 0.34f);
                float reach = GiantHandMaximumReach * (1f - Mathf.Pow(1f - normalized, 3f));
                UpdateGiantHandPose(armOutline, armFill, handTip, reach, normalized);
                HitPlayersAlongHand(hand.transform.position, state.Lane, reach);
                yield return null;
            }

            timer = 0f;
            while (timer < 0.22f && phase == Phase.Running)
            {
                timer += Time.deltaTime;
                UpdateGiantHandPose(armOutline, armFill, handTip, GiantHandMaximumReach, 1f);
                HitPlayersAlongHand(hand.transform.position, state.Lane, GiantHandMaximumReach);
                yield return null;
            }

            timer = 0f;
            while (timer < 0.38f && phase == Phase.Running)
            {
                timer += Time.deltaTime;
                float normalized = Mathf.Clamp01(timer / 0.38f);
                float reach = GiantHandMaximumReach * (1f - Mathf.SmoothStep(0f, 1f, normalized));
                UpdateGiantHandPose(armOutline, armFill, handTip, reach, 1f - normalized);
                HitPlayersAlongHand(hand.transform.position, state.Lane, reach);
                yield return null;
            }
            if (hand != null) Destroy(hand);
        }

        private GameObject CreateGiantDoodleHand(out LineRenderer armOutline, out LineRenderer armFill, out Transform handTip)
        {
            Color outline = new Color(0.16f, 0.025f, 0.22f);
            Color crayon = new Color(0.68f, 0.2f, 0.84f);
            GameObject root = new GameObject("Giant Child Doodle Hand");
            root.transform.SetParent(transform, false);
            armOutline = CreateHandStroke(root.transform, "Wobbly Arm Outline", 1.35f, outline, 96);
            armFill = CreateHandStroke(root.transform, "Wobbly Arm Crayon", 0.94f, crayon, 97);

            handTip = new GameObject("Wonky Five Finger Hand").transform;
            handTip.SetParent(root.transform, false);
            AddDisc(handTip, "Palm Outline", Vector2.zero, new Vector2(3.05f, 2.55f), outline, 98);
            AddDisc(handTip, "Palm Crayon", new Vector2(-0.04f, 0.02f), new Vector2(2.7f, 2.2f), new Color(0.76f, 0.3f, 0.9f), 99);

            Vector2[] fingerStarts =
            {
                new Vector2(0.5f, 0.78f), new Vector2(0.72f, 0.32f),
                new Vector2(0.72f, -0.14f), new Vector2(0.5f, -0.58f),
                new Vector2(0.05f, -0.75f)
            };
            Vector2[] fingerEnds =
            {
                new Vector2(1.7f, 1.18f), new Vector2(2.05f, 0.52f),
                new Vector2(1.95f, -0.12f), new Vector2(1.55f, -0.76f),
                new Vector2(0.72f, -1.48f)
            };
            for (int i = 0; i < fingerStarts.Length; i++)
            {
                string label = i == fingerStarts.Length - 1 ? "Thumb" : "Finger " + (i + 1);
                StageEscortController.AddLine(handTip, fingerStarts[i], fingerEnds[i], 0.48f, outline, 100);
                StageEscortController.AddLine(handTip, fingerStarts[i], fingerEnds[i], 0.27f, crayon, 101);
                AddDisc(handTip, label + " Tip", fingerEnds[i], new Vector2(0.5f, 0.5f), crayon, 102);
            }
            StageEscortController.AddLine(handTip, new Vector2(-0.75f, 0.46f), new Vector2(0.38f, 0.2f), 0.1f, new Color(0.46f, 0.1f, 0.6f), 102);
            StageEscortController.AddLine(handTip, new Vector2(-0.62f, -0.24f), new Vector2(0.32f, -0.43f), 0.1f, new Color(0.46f, 0.1f, 0.6f), 102);
            UpdateGiantHandPose(armOutline, armFill, handTip, 0.05f, 0f);
            return root;
        }

        private static LineRenderer CreateHandStroke(Transform parent, string name, float width, Color color, int sortingOrder)
        {
            GameObject stroke = new GameObject(name);
            stroke.transform.SetParent(parent, false);
            LineRenderer line = stroke.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 7;
            line.startWidth = line.endWidth = width;
            line.numCapVertices = 8;
            line.numCornerVertices = 6;
            line.sharedMaterial = DoodleRuntimeAssets.LineMaterial;
            line.startColor = line.endColor = color;
            line.sortingOrder = sortingOrder;
            return line;
        }

        private static void UpdateGiantHandPose(LineRenderer armOutline, LineRenderer armFill, Transform handTip, float reach, float motion)
        {
            float wobbleTime = Time.time * 10f;
            Vector3 endPoint = Vector3.zero;
            for (int i = 0; i < 7; i++)
            {
                float t = i / 6f;
                float envelope = Mathf.Sin(t * Mathf.PI);
                float y = envelope * (Mathf.Sin(wobbleTime + t * 7f) * 0.16f + Mathf.Sin(t * 4.7f) * 0.1f);
                y += t * Mathf.Sin(wobbleTime * 0.55f) * 0.07f * Mathf.Clamp01(motion);
                Vector3 point = new Vector3(reach * t, y, 0f);
                armOutline.SetPosition(i, point);
                armFill.SetPosition(i, point);
                if (i == 6) endPoint = point;
            }
            handTip.localPosition = endPoint;
            handTip.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(wobbleTime * 0.65f) * 4.5f);
            float squash = Mathf.Clamp01(reach / 2.2f);
            handTip.localScale = new Vector3(Mathf.Lerp(0.45f, 1f, squash), Mathf.Lerp(1.15f, 1f, squash), 1f);
        }

        private void HitPlayersAlongHand(Vector3 origin, float lane, float reach)
        {
            if (!HasAuthority || phase != Phase.Running || reach < 0.45f) return;
            float dangerLength = reach + GiantHandTipReach;
            HitPlayersInRect(
                new Vector2(origin.x + dangerLength * 0.5f, lane),
                new Vector2(dangerLength * 0.5f, GiantHandHitHalfHeight));
        }

        private float PredictGiantHandOriginX(float secondsAhead)
        {
            float currentModelBossX = CalculateBossX(scrollX);
            float predictedScrollX = scrollX;
            const int predictionSteps = 4;
            float stepDuration = Mathf.Max(0f, secondsAhead) / predictionSteps;
            for (int i = 0; i < predictionSteps; i++)
            {
                float progress = Mathf.Clamp01(predictedScrollX / 180f);
                float speed = Mathf.Lerp(2.25f, 3.15f, Mathf.InverseLerp(0.62f, 1f, progress));
                predictedScrollX += speed * stepDuration;
            }
            float predictedBossX = CalculateBossX(predictedScrollX);
            return bossX + (predictedBossX - currentModelBossX) + 1f;
        }

        private static float CalculateBossX(float atScrollX)
        {
            float progress = Mathf.Clamp01(atScrollX / 180f);
            return atScrollX - Mathf.Lerp(15.2f, 12.8f, progress);
        }

        private void CheckCounterWeapons()
        {
            RefreshPlayersIfNeeded();
            for (int w = 0; w < weapons.Count; w++)
            {
                if (activatedWeapons[w] || weapons[w] == null) continue;
                for (int p = 0; p < players.Length; p++)
                {
                    PlayerController2D player = players[p];
                    if (!IsLiving(player) || Vector2.Distance(player.transform.position, weapons[w].transform.position) > 1.45f) continue;
                    ActivateCounterWeapon(w);
                    break;
                }
            }
        }

        private void CheckPlayers()
        {
            RefreshPlayersIfNeeded();
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController2D player = players[i];
                if (!IsLiving(player)) continue;
                Vector3 p = player.transform.position;
                if (p.y < -8.4f || p.x <= bossX + 3.2f) RequestForcedElimination(player);
            }
        }

        private void CheckLocalFallOrCatch()
        {
            IReadOnlyList<PlayerController2D> localPlayers = stageManager.LocalPlayers;
            for (int i = 0; i < localPlayers.Count; i++)
            {
                PlayerController2D local = localPlayers[i];
                if (IsLiving(local) && (local.transform.position.y < -8.4f
                    || local.transform.position.x <= bossX + 2.8f)) RequestForcedElimination(local);
            }
        }

        internal void ProjectileHit(PlayerController2D player) => RequestElimination(player);
        internal bool CanProjectileHit(PlayerController2D player) => IsLiving(player);

        internal void NotifyCounterButtonTouched(int weaponIndex, PlayerController2D player)
        {
            if (player == null || weaponIndex < 0 || weaponIndex >= weapons.Count || activatedWeapons[weaponIndex]) return;
            string id = ResolvePlayerId(player);
            if (string.IsNullOrEmpty(id) || eliminated.Contains(id)) return;
            if (stageManager.IsOnlineStageActive && !HasAuthority)
            {
                if (OnlinePlayerIdentity.IsOwnedByConnection(id, onlineManager?.LocalPlayerId))
                    Send(WeaponRequestKind, new WeaponRequest { Index = weaponIndex });
                return;
            }
            ActivateCounterWeapon(weaponIndex);
        }

        private void ActivateCounterWeapon(int weaponIndex)
        {
            if (!HasAuthority || weaponIndex < 0 || weaponIndex >= weapons.Count || activatedWeapons[weaponIndex]) return;
            activatedWeapons[weaponIndex] = true;
            weapons[weaponIndex]?.Activate(boss);
            BroadcastState(true);
        }

        internal void CounterBombLanded(int weaponIndex, Vector2 position)
        {
            if (!HasAuthority || weaponIndex < 0 || weaponIndex >= weapons.Count || !landedCounterBombs.Add(weaponIndex)) return;
            bossHealth = Mathf.Max(0, bossHealth - CounterBombDamage);
            PlayBossHitFlash();
            GameSfx.PlayAt(SfxId.BombExplosion, position, 1f);
            BroadcastState(true);
            if (bossHealth <= 0) StartCoroutine(DefeatBoss());
        }

        public override void RequestElimination(PlayerController2D player)
        {
            RequestEliminationCore(player, true);
        }

        private void RequestForcedElimination(PlayerController2D player)
        {
            RequestEliminationCore(player, false);
        }

        private void RequestEliminationCore(PlayerController2D player, bool canBlockWithShell)
        {
            if (player == null || phase == Phase.Defeated || phase == Phase.Failed) return;
            if (IsPlayerRedrawing(player)) return;
            if (canBlockWithShell && (player.IsInvulnerable || player.IsTurtleShelled)) return;
            string id = ResolvePlayerId(player);
            if (string.IsNullOrEmpty(id) || eliminated.Contains(id)) return;
            if (stageManager.IsOnlineStageActive && !HasAuthority)
            {
                if (!OnlinePlayerIdentity.IsOwnedByConnection(id, onlineManager?.LocalPlayerId)) return;
                Send(EliminateRequestKind, new EliminationState { PlayerId = id });
                return;
            }
            ConfirmElimination(id, stageManager.IsOnlineStageActive);
        }

        private void ConfirmElimination(string id, bool broadcast)
        {
            ApplyElimination(id);
            if (broadcast) Send(EliminateKind, new EliminationState { PlayerId = id });
            BroadcastState(true);
        }

        private void ApplyElimination(string id)
        {
            if (string.IsNullOrEmpty(id) || !eliminated.Add(id)) return;
            PlayerController2D player = ResolvePlayer(id);
            if (player != null && !hiddenPlayers.Contains(player))
            {
                player.GetComponent<PlayerCarryController>()?.ForceDrop();
                player.ResetMotion(); player.SetControlsEnabled(false);
                hiddenPlayers.Add(player); player.gameObject.SetActive(false);
            }
            GameSfx.Play(SfxId.PlayerDeath);
        }

        private IEnumerator DefeatBoss()
        {
            if (phase == Phase.Defeated) yield break;
            phase = Phase.Defeated; SetLocalControls(false); BroadcastState(true);
            yield return PlayBossExplosionAndDecay();
            yield return new WaitForSeconds(0.65f);
            if (HasAuthority) stageManager.ClearStage();
        }

        private IEnumerator PlayBossExplosionAndDecay()
        {
            if (bossDefeatVisualStarted || bossFace == null) yield break;
            bossDefeatVisualStarted = true;

            Collider2D[] colliders = boss.GetComponentsInChildren<Collider2D>(true);
            for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = false;

            SpriteRenderer[] sprites = bossFace.GetComponentsInChildren<SpriteRenderer>(true);
            Color[] spriteColors = new Color[sprites.Length];
            for (int i = 0; i < sprites.Length; i++) spriteColors[i] = sprites[i].color;
            LineRenderer[] lines = bossFace.GetComponentsInChildren<LineRenderer>(true);
            Color[] lineStartColors = new Color[lines.Length];
            Color[] lineEndColors = new Color[lines.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                lineStartColors[i] = lines[i].startColor;
                lineEndColors[i] = lines[i].endColor;
            }

            Vector3 originalPosition = bossFace.localPosition;
            Vector3 originalScale = bossFace.localScale;
            List<BossDecayPiece> pieces = new List<BossDecayPiece>();
            const int burstCount = 15;
            const float duration = 2.25f;
            int burstIndex = 0;
            float timer = 0f;
            while (timer < duration)
            {
                timer += Time.deltaTime;
                float normalized = Mathf.Clamp01(timer / duration);
                while (burstIndex < burstCount && timer >= 0.08f + burstIndex * 0.115f)
                {
                    Vector2 localPoint = Random.insideUnitCircle;
                    localPoint = new Vector2(localPoint.x * 3.6f, localPoint.y * 3.65f);
                    Vector2 worldPoint = bossFace.TransformPoint(localPoint);
                    GameObject burst = new GameObject("15-2 Boss Crayon Burst");
                    burst.transform.position = worldPoint;
                    burst.AddComponent<BombExplosionVisual>().Configure(Random.Range(0.75f, 1.45f), false);
                    AddDisc(bossFace, "Charred Crayon Hole", localPoint, Vector2.one * Random.Range(0.45f, 1.05f), new Color(0.08f, 0.035f, 0.09f, 0.92f), 88 + burstIndex % 3);
                    SpawnBossDecayPieces(worldPoint, pieces, 2 + burstIndex % 2);
                    if (burstIndex % 2 == 0) GameSfx.PlayAt(SfxId.BombExplosion, worldPoint, 0.52f);
                    burstIndex++;
                }

                float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 1f, normalized));
                Color charred = new Color(0.075f, 0.035f, 0.085f, 1f);
                for (int i = 0; i < sprites.Length; i++)
                {
                    if (sprites[i] == null) continue;
                    Color color = Color.Lerp(spriteColors[i], charred, normalized * 0.82f);
                    color.a = spriteColors[i].a * (1f - fade);
                    sprites[i].color = color;
                }
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i] == null) continue;
                    Color start = Color.Lerp(lineStartColors[i], charred, normalized * 0.82f);
                    Color end = Color.Lerp(lineEndColors[i], charred, normalized * 0.82f);
                    start.a = lineStartColors[i].a * (1f - fade);
                    end.a = lineEndColors[i].a * (1f - fade);
                    lines[i].startColor = start;
                    lines[i].endColor = end;
                }

                float collapse = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, normalized));
                float shakeStrength = (1f - normalized) * 0.14f;
                bossFace.localPosition = originalPosition + new Vector3(
                    Random.Range(-shakeStrength, shakeStrength),
                    -1.45f * collapse + Random.Range(-shakeStrength, shakeStrength),
                    0f);
                bossFace.localScale = new Vector3(
                    originalScale.x * Mathf.Lerp(1f, 0.66f, collapse),
                    originalScale.y * Mathf.Lerp(1f, 0.12f, collapse),
                    originalScale.z);
                bossFace.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(timer * 28f) * (1f - normalized) * 5f + collapse * 8f);
                UpdateBossDecayPieces(pieces, normalized);
                yield return null;
            }

            if (bossFace != null) bossFace.gameObject.SetActive(false);
            float debrisTimer = 0f;
            while (debrisTimer < 0.55f)
            {
                debrisTimer += Time.deltaTime;
                UpdateBossDecayPieces(pieces, Mathf.Lerp(0.82f, 1f, debrisTimer / 0.55f));
                yield return null;
            }
            for (int i = 0; i < pieces.Count; i++) if (pieces[i].Transform != null) Destroy(pieces[i].Transform.gameObject);
        }

        private void SpawnBossDecayPieces(Vector2 worldPoint, List<BossDecayPiece> pieces, int count)
        {
            Color[] colors =
            {
                new Color(0.54f, 0.12f, 0.7f), new Color(0.76f, 0.24f, 0.88f),
                new Color(0.18f, 0.04f, 0.25f), new Color(0.92f, 0.34f, 0.6f)
            };
            for (int i = 0; i < count; i++)
            {
                GameObject pieceObject = new GameObject("Falling Crayon Boss Scrap");
                pieceObject.transform.SetParent(transform, true);
                pieceObject.transform.position = worldPoint + Random.insideUnitCircle * 0.35f;
                float size = Random.Range(0.28f, 0.72f);
                pieceObject.transform.localScale = new Vector3(size * Random.Range(0.7f, 1.45f), size, 1f);
                pieceObject.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(-35f, 35f));
                SpriteRenderer renderer = pieceObject.AddComponent<SpriteRenderer>();
                renderer.sprite = Random.value > 0.45f ? DoodleRuntimeAssets.CircleSprite : StageLinkedShieldSurvivalController.GetSquareSprite();
                renderer.color = colors[Random.Range(0, colors.Length)];
                renderer.sortingOrder = 94;
                Vector2 direction = ((Vector2)pieceObject.transform.position - (Vector2)boss.position).normalized;
                direction = (direction + Random.insideUnitCircle * 0.75f).normalized;
                pieces.Add(new BossDecayPiece
                {
                    Transform = pieceObject.transform,
                    Renderer = renderer,
                    Velocity = direction * Random.Range(2.4f, 5.8f) + Vector2.up * Random.Range(1.6f, 4.2f),
                    Spin = Random.Range(-260f, 260f),
                    InitialScale = pieceObject.transform.localScale,
                    InitialColor = renderer.color
                });
            }
        }

        private static void UpdateBossDecayPieces(List<BossDecayPiece> pieces, float fadeProgress)
        {
            float delta = Time.deltaTime;
            for (int i = 0; i < pieces.Count; i++)
            {
                BossDecayPiece piece = pieces[i];
                if (piece.Transform == null || piece.Renderer == null) continue;
                piece.Velocity += Vector2.down * (7.5f * delta);
                piece.Transform.position += (Vector3)(piece.Velocity * delta);
                piece.Transform.Rotate(0f, 0f, piece.Spin * delta);
                float remaining = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, fadeProgress));
                piece.Transform.localScale = piece.InitialScale * Mathf.Lerp(1f, 0.2f, 1f - remaining);
                Color color = piece.InitialColor;
                color.a *= remaining;
                piece.Renderer.color = color;
            }
        }

        private void BeginFailure()
        {
            if (phase == Phase.Failed) return;
            phase = Phase.Failed; SetLocalControls(false); BroadcastState(true);
            if (!retryStarted) { retryStarted = true; StartCoroutine(RetryAfterDelay()); }
        }

        private IEnumerator RetryAfterDelay()
        {
            yield return new WaitForSeconds(2.5f);
            if (HasAuthority && stageManager != null && stageManager.CurrentStageId == StageId) stageManager.Retry();
        }

        private void RefreshCountdown()
        {
            if (phase != Phase.Ready) { uiManager?.SetChallengeCountdown(false, string.Empty); return; }
            float remaining = Mathf.Max(0f, StartDelay - elapsed);
            string value = Mathf.CeilToInt(remaining).ToString();
            uiManager?.SetChallengeCountdown(true, value);
        }

        private void UpdateCameraAndBoss()
        {
            if (gameCamera != null)
            {
                Vector3 target = new Vector3(scrollX, 0.7f, previousCameraPosition.z);
                gameCamera.transform.position = Vector3.Lerp(gameCamera.transform.position, target, 1f - Mathf.Exp(-8f * Time.deltaTime));
            }
            if (boss != null)
            {
                boss.position = new Vector3(bossX, 0.1f + Mathf.Sin(Time.time * 2f) * 0.3f, -0.25f);
                if (bossFace != null && phase != Phase.Defeated)
                    bossFace.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 1.4f) * 2.5f);
            }
            Transform monitor = monitorMain != null ? monitorMain.transform.parent : null;
            if (monitor != null) monitor.position = new Vector3(scrollX, 7.25f, -0.45f);
        }

        private void UpdateReplicaMotion()
        {
            if (!hasReplicaTarget) return;
            float age = Mathf.Clamp(Time.unscaledTime - replicaSnapshotAt, 0f, 0.25f);
            float predictedScroll = replicaScrollTarget + replicaScrollVelocity * age;
            float predictedBoss = replicaBossTarget + replicaScrollVelocity * age;
            scrollX = Mathf.SmoothDamp(scrollX, predictedScroll, ref replicaScrollSmoothVelocity,
                0.09f, 18f, Time.deltaTime);
            bossX = Mathf.SmoothDamp(bossX, predictedBoss, ref replicaBossSmoothVelocity,
                0.08f, 20f, Time.deltaTime);
        }

        private void RefreshMonitor()
        {
            if (monitorMain == null) return;
            monitorMain.text = LocalizationManager.Format("side_boss_hp", bossHealth, MaximumHealth);
            if (monitorSub != null) monitorSub.text = string.Empty;
            float ratio = Mathf.Clamp01(bossHealth / (float)MaximumHealth);
            hpFill.localScale = new Vector3(8.8f * ratio, 0.22f, 1f);
            hpFill.localPosition = new Vector3(-4.4f + 4.4f * ratio, -0.28f, -0.03f);
        }

        private int FindBreakableFloorAhead()
        {
            List<int> candidates = new List<int>();
            for (int i = 0; i < floors.Count; i++)
                if (floors[i] != null && floors[i].transform.position.x > scrollX - 1f && floors[i].transform.position.x < scrollX + 13f) candidates.Add(i);
            return candidates.Count > 0 ? candidates[Random.Range(0, candidates.Count)] : -1;
        }

        private void HitPlayersInHorizontalBand(float lane, float halfHeight)
        {
            RefreshPlayersIfNeeded();
            for (int i = 0; i < players.Length; i++) if (IsLiving(players[i]) && Mathf.Abs(players[i].transform.position.y - lane) <= halfHeight) RequestElimination(players[i]);
        }

        private void HitPlayersInRect(Vector2 center, Vector2 halfSize)
        {
            RefreshPlayersIfNeeded();
            for (int i = 0; i < players.Length; i++)
            {
                if (!IsLiving(players[i])) continue;
                Vector2 point = players[i].transform.position;
                if (Mathf.Abs(point.x - center.x) <= halfSize.x && Mathf.Abs(point.y - center.y) <= halfSize.y)
                    RequestElimination(players[i]);
            }
        }

        private PlayerController2D RandomLivingPlayer()
        {
            RefreshPlayersIfNeeded();
            List<PlayerController2D> living = new List<PlayerController2D>();
            for (int i = 0; i < players.Length; i++) if (IsLiving(players[i])) living.Add(players[i]);
            return living.Count > 0 ? living[Random.Range(0, living.Count)] : null;
        }

        private bool IsLiving(PlayerController2D player) => player != null
            && player.gameObject.activeInHierarchy
            && !IsPlayerRedrawing(player)
            && !eliminated.Contains(ResolvePlayerId(player));

        private static bool IsPlayerRedrawing(PlayerController2D player)
        {
            PlayerRedrawStateController state = player != null ? player.GetComponent<PlayerRedrawStateController>() : null;
            return state != null && state.IsRedrawing;
        }

        private void HandleRedrawProtection()
        {
            RefreshPlayersIfNeeded();
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController2D player = players[i];
                if (player == null) continue;
                string id = ResolvePlayerId(player);
                if (string.IsNullOrEmpty(id)) continue;
                if (IsPlayerRedrawing(player))
                {
                    redrawingPlayers.Add(id);
                    continue;
                }
                if (!redrawingPlayers.Remove(id) || eliminated.Contains(id) || !CanRelocateAfterRedraw(id)) continue;
                Vector2 safe = FindSafeReturnPosition();
                player.transform.position = new Vector3(safe.x, safe.y, player.transform.position.z);
                player.ResetMotion();
                Physics2D.SyncTransforms();
            }
        }

        private bool CanRelocateAfterRedraw(string playerId)
        {
            return !stageManager.IsOnlineStageActive
                || OnlinePlayerIdentity.IsOwnedByConnection(playerId, onlineManager?.LocalPlayerId);
        }

        private Vector2 FindSafeReturnPosition()
        {
            float desiredX = scrollX - 4.5f;
            float bestDistance = float.PositiveInfinity;
            Vector2 best = new Vector2(desiredX, FloorY + 1.35f);
            for (int i = 0; i < floors.Count; i++)
            {
                StageSideBossFloor floor = floors[i];
                BoxCollider2D collider = floor != null ? floor.GetComponent<BoxCollider2D>() : null;
                if (collider == null || !collider.enabled) continue;
                Bounds bounds = collider.bounds;
                if (bounds.max.x < scrollX - 7f || bounds.min.x > scrollX + 8f) continue;
                float x = Mathf.Clamp(desiredX, bounds.min.x + 0.8f, bounds.max.x - 0.8f);
                float distance = Mathf.Abs(x - desiredX);
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = new Vector2(x, bounds.max.y + 1.1f);
            }
            return best;
        }

        private void RefreshPlayersIfNeeded() { if (Time.unscaledTime >= nextPlayerRefreshAt) RefreshPlayers(); }

        private void RefreshPlayers()
        {
            players = Object.FindObjectsByType<PlayerController2D>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            nextPlayerRefreshAt = Time.unscaledTime + 0.45f;
        }

        private void CaptureParticipants()
        {
            if (stageManager.IsOnlineStageActive)
            {
                OnlinePlayerInfo[] roster = onlineManager?.CurrentLobby?.Players;
                if (roster != null) for (int i = 0; i < roster.Length; i++) if (roster[i] != null && !string.IsNullOrEmpty(roster[i].PlayerId)) participants.Add(roster[i].PlayerId);
            }
            else for (int i = 0; i < players.Length; i++) participants.Add(ResolvePlayerId(players[i]));
        }

        private bool AreAllEliminated()
        {
            if (stageManager.IsOnlineStageActive)
                return onlineManager != null && onlineManager.AreAllCurrentLobbyPlayersIn(eliminated);
            if (participants.Count == 0) return false;
            foreach (string id in participants) if (!eliminated.Contains(id)) return false;
            return true;
        }

        private void PositionPlayersAtStart()
        {
            for (int i = 0; i < players.Length; i++)
            {
                players[i].transform.position = new Vector3(-7f + i * 1.3f, FloorY + 1.3f, -0.2f);
                players[i].ResetMotion();
                StageMirrorFinalBossController.AlignCharacterBottomToSurface(
                    players[i].transform,
                    FloorY + 0.325f);
                Rigidbody2D body = players[i].GetComponent<Rigidbody2D>();
                if (body != null) body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            }
            Physics2D.SyncTransforms();
        }

        private void StabilizePlayersOnStartFloor()
        {
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController2D candidate = players[i];
                if (candidate == null || stageManager.IsOnlineStageActive
                    && !stageManager.IsLocallyControlledPlayer(candidate)) continue;
                Rigidbody2D body = candidate.GetComponent<Rigidbody2D>();
                if (body != null) body.linearVelocity = Vector2.zero;
                StageMirrorFinalBossController.AlignCharacterBottomToSurface(
                    candidate.transform,
                    FloorY + 0.325f);
            }
            Physics2D.SyncTransforms();
        }

        private void SetLocalControls(bool value)
        {
            if (stageManager == null) return;
            IReadOnlyList<PlayerController2D> localPlayers = stageManager.LocalPlayers;
            for (int i = 0; i < localPlayers.Count; i++)
                localPlayers[i]?.SetControlsEnabled(value && !stageManager.IsDrawingMode);
        }

        private void LockCamera()
        {
            if (gameCamera == null) return;
            previousCameraPosition = gameCamera.transform.position; previousCameraSize = gameCamera.orthographicSize;
            cameraFollow = gameCamera.GetComponent<CameraFollow2D>();
            if (cameraFollow != null) { previousFollowEnabled = cameraFollow.enabled; cameraFollow.enabled = false; }
            gameCamera.orthographicSize = Mathf.Max(9f, 16.5f / Mathf.Max(0.1f, gameCamera.aspect));
        }

        private void RestoreStageState()
        {
            if (restored) return; restored = true;
            for (int i = 0; i < hiddenPlayers.Count; i++) if (hiddenPlayers[i] != null) hiddenPlayers[i].gameObject.SetActive(true);
            hiddenPlayers.Clear(); uiManager?.SetChallengeCountdown(false, string.Empty);
            if (gameCamera != null) { gameCamera.transform.position = previousCameraPosition; gameCamera.orthographicSize = previousCameraSize; }
            if (cameraFollow != null) cameraFollow.enabled = previousFollowEnabled;
        }

        private string ResolvePlayerId(PlayerController2D player) => player == null ? null : stageManager.IsOnlineStageActive ? stageManager.GetOnlinePlayerId(player) : "local_" + player.GetInstanceID();

        private PlayerController2D ResolvePlayer(string id)
        {
            if (stageManager.IsOnlineStageActive) return stageManager.GetOnlinePlayerController(id);
            PlayerController2D[] all = Object.FindObjectsByType<PlayerController2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++) if (ResolvePlayerId(all[i]) == id) return all[i];
            return null;
        }

        private bool IsHost(string id)
        {
            OnlinePlayerInfo[] roster = onlineManager?.CurrentLobby?.Players;
            if (roster == null) return false;
            for (int i = 0; i < roster.Length; i++) if (roster[i] != null && roster[i].IsHost && roster[i].PlayerId == id) return true;
            return false;
        }

        private void BroadcastState(bool force)
        {
            if (!stageManager.IsOnlineStageActive || !HasAuthority || onlineManager == null || !force && Time.unscaledTime < nextBroadcastAt) return;
            nextBroadcastAt = Time.unscaledTime + 0.1f;
            Send(StateKind, new ChaseState
            {
                Sequence = ++sequence, Phase = (int)phase, Elapsed = elapsed, ScrollX = scrollX, BossX = bossX,
                BossHealth = bossHealth, ActivatedWeapons = (bool[])activatedWeapons.Clone(), EliminatedIds = new List<string>(eliminated).ToArray()
            });
        }

        private void ApplyState(ChaseState state)
        {
            if (state == null || state.Sequence <= receivedSequence) return;
            Phase previousPhase = phase;
            int previousBossHealth = bossHealth;
            receivedSequence = state.Sequence; phase = (Phase)Mathf.Clamp(state.Phase, 0, (int)Phase.Failed);
            elapsed = state.Elapsed;
            float packetAge = hasReplicaTarget ? Mathf.Max(0.001f, Time.unscaledTime - replicaSnapshotAt) : 0.1f;
            replicaScrollVelocity = hasReplicaTarget
                ? Mathf.Clamp((state.ScrollX - replicaScrollTarget) / packetAge, 0f, 8f)
                : 2.25f;
            replicaScrollTarget = state.ScrollX;
            replicaBossTarget = state.BossX;
            replicaSnapshotAt = Time.unscaledTime;
            if (!hasReplicaTarget)
            {
                scrollX = state.ScrollX;
                bossX = state.BossX;
            }
            hasReplicaTarget = true;
            bossHealth = state.BossHealth;
            if (bossHealth < previousBossHealth) PlayBossHitFlash();
            if (activatedWeapons == null || activatedWeapons.Length != weapons.Count) activatedWeapons = new bool[weapons.Count];
            if (state.ActivatedWeapons != null)
                for (int i = 0; i < Mathf.Min(weapons.Count, state.ActivatedWeapons.Length); i++)
                    if (state.ActivatedWeapons[i] && !activatedWeapons[i])
                    {
                        activatedWeapons[i] = true;
                        weapons[i]?.Activate(boss);
                    }
            if (state.EliminatedIds != null) for (int i = 0; i < state.EliminatedIds.Length; i++) ApplyElimination(state.EliminatedIds[i]);
            if (phase == Phase.Running && !controlsReleased) { controlsReleased = true; SetLocalControls(true); }
            else if (phase == Phase.Defeated || phase == Phase.Failed) SetLocalControls(false);
            if (phase == Phase.Defeated && previousPhase != Phase.Defeated && !bossDefeatVisualStarted)
                StartCoroutine(PlayBossExplosionAndDecay());
        }

        private void HandleNetworkData(OnlineGimmickData data)
        {
            if (data == null || data.ObjectId != StageId) return;
            if (data.Kind == StateKind && !HasAuthority && IsHost(data.PlayerId)) ApplyState(JsonUtility.FromJson<ChaseState>(data.Json));
            else if (data.Kind == AttackKind && !HasAuthority && IsHost(data.PlayerId)) ApplyAttack(JsonUtility.FromJson<AttackState>(data.Json));
            else if (data.Kind == WeaponRequestKind && HasAuthority)
            {
                WeaponRequest request = JsonUtility.FromJson<WeaponRequest>(data.Json);
                if (request != null && CanAcceptWeaponRequest(data.PlayerId, request.Index))
                    ActivateCounterWeapon(request.Index);
            }
            else if (data.Kind == EliminateRequestKind && HasAuthority)
            {
                EliminationState request = JsonUtility.FromJson<EliminationState>(data.Json);
                if (request != null && request.PlayerId == data.PlayerId) ConfirmElimination(request.PlayerId, true);
            }
            else if (data.Kind == EliminateKind && !HasAuthority && IsHost(data.PlayerId))
            {
                EliminationState state = JsonUtility.FromJson<EliminationState>(data.Json); if (state != null) ApplyElimination(state.PlayerId);
            }
        }

        private bool CanAcceptWeaponRequest(string playerId, int weaponIndex)
        {
            if (phase != Phase.Running || string.IsNullOrEmpty(playerId)
                || eliminated.Contains(playerId) || weaponIndex < 0 || weaponIndex >= weapons.Count
                || activatedWeapons[weaponIndex] || weapons[weaponIndex] == null) return false;
            PlayerController2D player = ResolvePlayer(playerId);
            return IsLiving(player)
                && Vector2.Distance(player.transform.position, weapons[weaponIndex].transform.position) <= 3.5f;
        }

        private void Send(string kind, object state)
        {
            if (onlineManager != null) onlineManager.SendGimmickData(new OnlineGimmickData { ObjectId = StageId, Kind = kind, Json = JsonUtility.ToJson(state) });
        }

        private void PlayBossHitFlash()
        {
            ImpactPresentationPause.Play(boss);
            if (bossDamageFlashOverlay == null) return;
            if (bossHitFlashRoutine != null) StopCoroutine(bossHitFlashRoutine);
            bossHitFlashRoutine = StartCoroutine(BossHitFlash());
        }

        private IEnumerator BossHitFlash()
        {
            if (bossDamageFlashOverlay == null) yield break;
            for (int pulse = 0; pulse < 3; pulse++)
            {
                bossDamageFlashOverlay.color = new Color(1f, 0.035f, 0.02f, 0.82f);
                yield return new WaitForSeconds(0.075f);
                if (bossDamageFlashOverlay == null) yield break;
                bossDamageFlashOverlay.color = new Color(1f, 0.035f, 0.02f, 0f);
                yield return new WaitForSeconds(0.055f);
                if (bossDamageFlashOverlay == null) yield break;
            }
            bossHitFlashRoutine = null;
        }

        private GameObject CreateTargetMarker(Vector2 position, float radius)
        {
            GameObject root = new GameObject("Aimed Shot Target"); root.transform.SetParent(transform, false); root.transform.position = position;
            AddDisc(root.transform, "Target Ring", Vector2.zero, Vector2.one * radius * 2f, new Color(1f, 0.08f, 0.12f, 0.22f), 120);
            StageEscortController.AddLine(root.transform, Vector2.left * radius, Vector2.right * radius, 0.1f, Color.red, 122);
            StageEscortController.AddLine(root.transform, Vector2.down * radius, Vector2.up * radius, 0.1f, Color.red, 122);
            return root;
        }

        private GameObject CreateWarningRect(Vector2 position, Vector2 size, Color color)
        {
            GameObject root = new GameObject("15-2 Attack Warning"); root.transform.SetParent(transform, false); root.transform.position = position;
            StageEscortController.AddFilledRect(root.transform, "Warning Fill", Vector2.zero, size, color, 110);
            StageEscortController.AddBoxOutline(root.transform, Vector2.zero, size, new Color(1f, 0.12f, 0.08f), 112); return root;
        }

        private static SpriteRenderer AddDisc(Transform parent, string name, Vector2 position, Vector2 size, Color color, int order)
        {
            GameObject obj = new GameObject(name); obj.transform.SetParent(parent, false); obj.transform.localPosition = position; obj.transform.localScale = new Vector3(size.x, size.y, 1f);
            SpriteRenderer renderer = obj.AddComponent<SpriteRenderer>(); renderer.sprite = DoodleRuntimeAssets.CircleSprite; renderer.color = color; renderer.sortingOrder = order; return renderer;
        }
    }

    public sealed class StageSideBossProjectile : MonoBehaviour
    {
        private StageSideScrollBossChaseController owner;
        private Vector2 velocity;
        private bool authoritative;
        private float expiresAt;
        private float hitRadius;

        public static void Create(Transform parent, StageSideScrollBossChaseController owner, Vector2 position, Vector2 velocity, bool authoritative, bool fast)
        {
            GameObject root = new GameObject(fast ? "Aimed Boss Bullet" : "Boss Barrage Bullet"); root.transform.SetParent(parent, false); root.transform.position = position;
            StageSideBossProjectile projectile = root.AddComponent<StageSideBossProjectile>(); projectile.owner = owner; projectile.velocity = velocity; projectile.authoritative = authoritative; projectile.expiresAt = Time.time + 6f;
            projectile.hitRadius = fast ? 0.72f : 0.62f;
            BossAttackVisuals.AddInkBolt(root.transform, fast, 125);
        }

        private void Update()
        {
            Vector2 previous = transform.position; transform.position += (Vector3)(velocity * Time.deltaTime);
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg);
            if (authoritative && owner != null)
            {
                PlayerController2D[] players = Object.FindObjectsByType<PlayerController2D>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < players.Length; i++)
                {
                    if (!owner.CanProjectileHit(players[i])
                        || !IntersectsPlayerBody(players[i], previous, transform.position, hitRadius)) continue;
                    owner.ProjectileHit(players[i]); Destroy(gameObject); return;
                }
            }
            if (Time.time >= expiresAt) Destroy(gameObject);
        }

        private static bool IntersectsPlayerBody(
            PlayerController2D player,
            Vector2 start,
            Vector2 end,
            float radius)
        {
            if (player == null) return false;
            Collider2D[] colliders = player.GetComponentsInChildren<Collider2D>(false);
            bool foundSolidCollider = false;
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null || !collider.enabled || collider.isTrigger) continue;
                foundSolidCollider = true;
                Bounds bounds = collider.bounds;
                bounds.Expand(radius * 2f);
                if (SegmentIntersectsBounds(start, end, bounds)) return true;
            }
            return !foundSolidCollider
                && DistanceToSegment(player.transform.position, start, end) <= radius;
        }

        private static bool SegmentIntersectsBounds(Vector2 start, Vector2 end, Bounds bounds)
        {
            Vector2 delta = end - start;
            float minimumTime = 0f;
            float maximumTime = 1f;
            if (!ClipAxis(start.x, delta.x, bounds.min.x, bounds.max.x,
                    ref minimumTime, ref maximumTime)) return false;
            return ClipAxis(start.y, delta.y, bounds.min.y, bounds.max.y,
                ref minimumTime, ref maximumTime);
        }

        private static bool ClipAxis(
            float start,
            float delta,
            float minimum,
            float maximum,
            ref float minimumTime,
            ref float maximumTime)
        {
            if (Mathf.Abs(delta) < 0.00001f)
                return start >= minimum && start <= maximum;
            float inverse = 1f / delta;
            float near = (minimum - start) * inverse;
            float far = (maximum - start) * inverse;
            if (near > far) (near, far) = (far, near);
            minimumTime = Mathf.Max(minimumTime, near);
            maximumTime = Mathf.Min(maximumTime, far);
            return minimumTime <= maximumTime;
        }

        private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a; float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector2.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(point, a + ab * t);
        }
    }

    public sealed class StageSideBossFloor : MonoBehaviour
    {
        private BoxCollider2D floorCollider;
        private SpriteRenderer[] renderers;
        private Color[] originalColors;
        private Renderer[] visualRenderers;
        private bool[] originalRendererEnabledStates;
        private bool crumble;
        private bool busy;

        public void Configure(BoxCollider2D collider, bool isCrumbling)
        {
            floorCollider = collider; crumble = isCrumbling; renderers = GetComponentsInChildren<SpriteRenderer>(); originalColors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++) originalColors[i] = renderers[i].color;
            visualRenderers = GetComponentsInChildren<Renderer>(true);
            originalRendererEnabledStates = new bool[visualRenderers.Length];
            for (int i = 0; i < visualRenderers.Length; i++)
                originalRendererEnabledStates[i] = visualRenderers[i] != null && visualRenderers[i].enabled;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (!crumble || busy || collision.collider.GetComponentInParent<PlayerController2D>() == null) return;
            StartCoroutine(CrumbleAfterDelay());
        }

        private IEnumerator CrumbleAfterDelay()
        {
            busy = true; SetWarning(true); GameSfx.PlayAt(SfxId.CrumblingFloorWarning, transform.position); yield return new WaitForSeconds(0.8f); yield return BreakTemporarily(2.4f); busy = false;
        }

        public void SetWarning(bool value)
        {
            GetComponent<TitleCrayonSurface>()?.SetWarningTint(value);
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++) renderers[i].color = value ? new Color(1f, 0.18f, 0.12f, 0.85f) : originalColors[i];
        }

        public IEnumerator BreakTemporarily(float duration)
        {
            busy = true; if (floorCollider != null) floorCollider.enabled = false;
            if (visualRenderers != null)
                for (int i = 0; i < visualRenderers.Length; i++)
                    if (visualRenderers[i] != null) visualRenderers[i].enabled = false;
            GameSfx.PlayAt(SfxId.CrumblingFloorCollapse, transform.position);
            yield return new WaitForSeconds(duration);
            if (floorCollider != null) floorCollider.enabled = true;
            if (visualRenderers != null)
                for (int i = 0; i < visualRenderers.Length; i++)
                    if (visualRenderers[i] != null)
                        visualRenderers[i].enabled = originalRendererEnabledStates != null
                            && i < originalRendererEnabledStates.Length
                            && originalRendererEnabledStates[i];
            for (int i = 0; i < renderers.Length; i++) renderers[i].color = originalColors[i];
            GetComponent<TitleCrayonSurface>()?.SetWarningTint(false);
            busy = false;
        }
    }

    public sealed class StageSideBossMovingFloor : MonoBehaviour
    {
        private Vector2 origin;
        private Vector2 travel;
        private Rigidbody2D body;
        public void Configure(Vector2 start, Vector2 offset) { origin = start; travel = offset; body = GetComponent<Rigidbody2D>(); }
        private void FixedUpdate() { Vector2 target = origin + travel * (0.5f + 0.5f * Mathf.Sin(Time.time * 1.25f)); if (body != null) body.MovePosition(target); else transform.position = target; }
    }

    public sealed class StageSideBossWeapon : MonoBehaviour
    {
        private StageSideScrollBossChaseController owner;
        private int weaponIndex;
        private bool authoritative;
        private SpriteRenderer[] buttonRenderers;
        private Color[] originalColors;
        private SpriteRenderer glowRenderer;
        private Vector3 restLocalPosition;
        private Vector3 pressedLocalPosition;
        private bool activated;

        public static StageSideBossWeapon Create(
            Transform parent,
            int index,
            Vector2 position,
            StageObjectFactory factory,
            StageSideScrollBossChaseController owner,
            bool authoritative)
        {
            StageObjectData data = StageObjectFactory.CreateDefaultData(StageObjectType.Button, position);
            data.objectId = "15-2_boss_bomb_button_" + index;
            data.size = new Vector2(1.55f, 0.72f);
            data.rotation = 180f;
            data.keepSeparate = true;
            GameObject root = factory.Create(data, parent);
            if (root == null) return null;
            root.name = "Ceiling Boss Bomb Button " + (index + 1);
            StageSideBossWeapon weapon = root.AddComponent<StageSideBossWeapon>();
            weapon.owner = owner; weapon.weaponIndex = index; weapon.authoritative = authoritative;
            weapon.restLocalPosition = root.transform.localPosition;
            weapon.pressedLocalPosition = weapon.restLocalPosition + Vector3.up * 0.22f;
            weapon.buttonRenderers = root.GetComponentsInChildren<SpriteRenderer>();
            weapon.originalColors = new Color[weapon.buttonRenderers.Length];
            for (int i = 0; i < weapon.buttonRenderers.Length; i++) weapon.originalColors[i] = weapon.buttonRenderers[i].color;
            GameObject mark = new GameObject("Giant Bomb Mark"); mark.transform.SetParent(root.transform, false); mark.transform.localPosition = new Vector3(0f, -0.95f, -0.05f); mark.transform.localScale = Vector3.one * 0.72f;
            SpriteRenderer icon = mark.AddComponent<SpriteRenderer>(); icon.sprite = DoodleRuntimeAssets.CircleSprite; icon.color = new Color(0.12f, 0.12f, 0.15f); icon.sortingOrder = 28;
            StageEscortController.AddLine(mark.transform, new Vector2(0.18f, 0.32f), new Vector2(0.42f, 0.62f), 0.11f, new Color(1f, 0.5f, 0.12f), 29);
            GameObject glow = new GameObject("Unpressed Red Glow");
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, 0.12f, 0.08f);
            glow.transform.localScale = new Vector3(2.05f, 0.78f, 1f);
            weapon.glowRenderer = glow.AddComponent<SpriteRenderer>();
            weapon.glowRenderer.sprite = DoodleRuntimeAssets.CircleSprite;
            weapon.glowRenderer.color = new Color(1f, 0.025f, 0.015f, 0.28f);
            weapon.glowRenderer.sortingOrder = 2;
            return weapon;
        }

        private void Update()
        {
            transform.localPosition = Vector3.Lerp(
                transform.localPosition,
                activated ? pressedLocalPosition : restLocalPosition,
                1f - Mathf.Exp(-18f * Time.deltaTime));
            if (activated || glowRenderer == null) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6.5f + weaponIndex * 0.7f);
            glowRenderer.color = new Color(1f, 0.025f, 0.015f, Mathf.Lerp(0.18f, 0.48f, pulse));
            glowRenderer.transform.localScale = new Vector3(
                Mathf.Lerp(1.9f, 2.15f, pulse),
                Mathf.Lerp(0.68f, 0.86f, pulse),
                1f);
        }

        public void Activate(Transform boss)
        {
            if (activated) return; SetActivated(true);
            GameSfx.PlayAt(SfxId.SwitchPress, transform.position, 0.9f);
            if (boss == null) return;
            GameObject projectile = new GameObject("Falling Giant Boss Bomb");
            projectile.transform.position = boss.position + Vector3.up * 10f;
            projectile.AddComponent<StageSideBossCounterImpact>().Configure(boss, authoritative ? owner : null, weaponIndex);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            PlayerController2D player = other.GetComponentInParent<PlayerController2D>();
            if (player != null) owner?.NotifyCounterButtonTouched(weaponIndex, player);
        }

        public void SetActivated(bool value)
        {
            activated = value;
            if (glowRenderer != null)
                glowRenderer.color = value
                    ? new Color(0.08f, 0.08f, 0.09f, 0f)
                    : new Color(1f, 0.025f, 0.015f, 0.28f);
            if (buttonRenderers == null) return;
            for (int i = 0; i < buttonRenderers.Length; i++)
                if (buttonRenderers[i] != null) buttonRenderers[i].color = value ? new Color(0.16f, 0.16f, 0.18f, originalColors[i].a) : originalColors[i];
        }
    }

    public sealed class StageSideBossCounterImpact : MonoBehaviour
    {
        private Transform boss;
        private StageSideScrollBossChaseController owner;
        private int weaponIndex;
        private float fallSpeed;

        public void Configure(Transform targetBoss, StageSideScrollBossChaseController authoritativeOwner, int index)
        {
            boss = targetBoss; owner = authoritativeOwner; weaponIndex = index;
            GameObject outline = new GameObject("Bomb Outline"); outline.transform.SetParent(transform, false); outline.transform.localScale = Vector3.one * 4.2f;
            SpriteRenderer rim = outline.AddComponent<SpriteRenderer>(); rim.sprite = DoodleRuntimeAssets.CircleSprite; rim.color = new Color(0.08f, 0.05f, 0.06f); rim.sortingOrder = 143;
            GameObject body = new GameObject("Bomb Body"); body.transform.SetParent(transform, false); body.transform.localScale = Vector3.one * 3.75f;
            SpriteRenderer fill = body.AddComponent<SpriteRenderer>(); fill.sprite = DoodleRuntimeAssets.CircleSprite; fill.color = new Color(0.82f, 0.12f, 0.16f); fill.sortingOrder = 144;
            StageEscortController.AddLine(transform, new Vector2(0.75f, 1.55f), new Vector2(1.45f, 2.5f), 0.28f, new Color(0.12f, 0.08f, 0.08f), 145);
            StageEscortController.AddLine(transform, new Vector2(1.45f, 2.5f), new Vector2(1.8f, 2.9f), 0.18f, new Color(1f, 0.65f, 0.12f), 146);
        }

        private void Update()
        {
            if (boss == null) { Destroy(gameObject); return; }
            fallSpeed = Mathf.MoveTowards(fallSpeed, 18f, 22f * Time.deltaTime);
            Vector3 position = transform.position;
            position.x = Mathf.MoveTowards(position.x, boss.position.x, 8f * Time.deltaTime);
            position.y -= fallSpeed * Time.deltaTime;
            transform.position = position;
            transform.Rotate(0f, 0f, 85f * Time.deltaTime);
            if (position.y > boss.position.y + 2.2f) return;
            Vector2 impact = boss.position + Vector3.up * 1.7f;
            GameObject burst = new GameObject("Giant Bomb Boss Impact"); burst.transform.position = impact; burst.AddComponent<BombExplosionVisual>().Configure(3.6f, false);
            owner?.CounterBombLanded(weaponIndex, impact);
            Destroy(gameObject);
        }
    }
}

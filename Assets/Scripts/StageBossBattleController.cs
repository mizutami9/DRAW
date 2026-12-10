using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    [DisallowMultipleComponent]
    public sealed class StageBossBattleController : StageEliminationChallengeController
    {
        private const string StageId = "4-3";
        private const string NetworkId = "4-3_boss_system";
        private const string StateKind = "boss_state";
        private const string AttackKind = "boss_attack";
        private const string EliminateRequestKind = "boss_eliminate_request";
        private const int MaximumHealth = 100;
        private const float WaitingRoomLeftX = -8.0f;
        // Four maximum-width drawings need 7.92 world units including the same
        // 0.24 spacing used by the shared start placement. The entry and arena
        // floors overlap here, so extending the divider right keeps the whole
        // waiting area supported without crossing a wall or a floor gap.
        private const float WaitingRoomRightX = 1.0f;
        private const float WaitingRoomGateWidth = 2.0f;
        private const float LeftArenaX = -1.4f;
        private const float RightArenaX = 24.4f;
        private const float FloorY = -2.45f;
        private const float CeilingY = 11.2f;
        private const float HealthBarWidth = 15.5f;

        private enum Phase { Waiting, Intro, Fighting, Special, Defeated, Failed }
        private enum AttackType { Bombs, Beam, Enemies, SpecialOrbs, Bomber, RemoveBomber, EnemyWarning }

        [System.Serializable]
        private sealed class BossState
        {
            public int Sequence;
            public int Health;
            public int Phase;
            public Vector2 Position;
            public float Facing;
            public bool Invulnerable;
            public bool Charging;
            public bool ChargeImpactActive;
            public float ChargeRemaining;
            public string[] EliminatedIds;
            public Vector2 LastHitPoint;
            public OrbState[] Orbs;
        }

        [System.Serializable]
        private struct OrbState
        {
            public int Id;
            public Vector2Int Position;
            public Vector2Int Velocity;

            public OrbState(int id, StageBossRicochetOrb orb)
            {
                Id = id;
                Position = Vector2Int.RoundToInt((Vector2)orb.transform.position * 100f);
                Velocity = Vector2Int.RoundToInt(orb.Velocity * 100f);
            }
        }

        [System.Serializable]
        private sealed class PlayerState { public string PlayerId; }

        [System.Serializable]
        private sealed class AttackState
        {
            public int Sequence;
            public int Type;
            public Vector2 Origin;
            public Vector2 Direction;
            public int Variant;
            public string TargetId;
        }

        private StageManager stageManager;
        private OnlineManager onlineManager;
        private StageObjectFactory objectFactory;
        private StageGimmickSyncManager syncManager;
        private Transform bossRoot;
        private Rigidbody2D bossBody;
        private Collider2D bossCollider;
        private Transform bossVisual;
        private SpriteRenderer bossCore;
        private SpriteRenderer bossHead;
        private SpriteRenderer leftEye;
        private SpriteRenderer rightEye;
        private Transform auraRoot;
        private readonly LineRenderer[] auraStrokes = new LineRenderer[12];
        private Color bossBaseColor;
        private float damageUntil;
        private Vector2 lastHitPoint;
        private float defeatStartedAt;
        private bool usesStaticBossArtwork;
        private LineRenderer mouthLine;
        private LineRenderer leftBrow;
        private LineRenderer rightBrow;
        private LineRenderer leftEyeX;
        private LineRenderer rightEyeX;
        private readonly List<LineRenderer> bossFillStrokes = new List<LineRenderer>();
        private TextMesh monitorTitle;
        private TextMesh monitorStatus;
        private TextMesh monitorHealth;
        private Transform healthFill;
        private SpriteRenderer healthFillRenderer;
        private Phase phase = Phase.Waiting;
        private int health = MaximumHealth;
        private int attackIndex;
        private int spawnSequence;
        private int stateSequence;
        private int lastStateSequence;
        private int lastAttackSequence;
        private float nextAttackAt;
        private float nextStateAt;
        private float facing = -1f;
        private bool invulnerable;
        private bool usedHalfSpecial;
        private bool usedLastSpecial;
        private bool spawnedMidBomber;
        private bool spawnedLowBomber;
        private bool charging;
        private bool chargeImpactActive;
        private float chargeWarningRemaining;
        private bool failing;
        private readonly Dictionary<int, StageBossRicochetOrb> specialOrbs = new Dictionary<int, StageBossRicochetOrb>();
        private readonly List<int> staleOrbIds = new List<int>(5);
        private readonly Dictionary<string, StageBossBomber> bombers = new Dictionary<string, StageBossBomber>();
        private readonly List<GameObject> chargePlatforms = new List<GameObject>();
        private GameObject waitingRoomLeftGate;
        private GameObject waitingRoomRightGate;
        private readonly List<GameObject> waitingRoomGuides = new List<GameObject>();
        private readonly HashSet<string> eliminatedIds = new HashSet<string>();
        private readonly HashSet<string> participantIds = new HashSet<string>();
        private readonly List<PlayerController2D> hiddenPlayers = new List<PlayerController2D>();
        private Camera gameCamera;
        private CameraFollow2D cameraFollow;
        private Vector3 previousCameraPosition;
        private float previousCameraSize;
        private bool previousCameraFollowEnabled;
        private bool arenaCameraActive;
        private Vector2 remoteBossTarget;
        private Vector2 remoteBossVelocity;
        private Vector2 previousRemoteBossTarget;
        private float remoteBossTargetReceivedAt;
        private bool hasRemoteBossTarget;

        private bool IsOnline => stageManager != null && stageManager.IsOnlineStageActive;
        private bool HasAuthority => !IsOnline || stageManager.IsOnlineStageHost;
        internal int RemainingHealth => health;
        internal bool IsWaitingForParty => phase == Phase.Waiting;
        internal bool CanTakeGunDamage => phase == Phase.Fighting && !invulnerable;
        internal bool IsSpecialAttack => phase == Phase.Special;
        internal bool HasChargeEscapeRoute => charging;
        internal float ChargeWarningSeconds => chargeWarningRemaining;
        internal int ActiveOrbCount => specialOrbs.Count;

        private void Awake()
        {
            stageManager = Object.FindFirstObjectByType<StageManager>();
            onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
            syncManager = Object.FindFirstObjectByType<StageGimmickSyncManager>();
        }

        private void OnEnable()
        {
            if (onlineManager == null) onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            if (onlineManager != null) onlineManager.GimmickDataReceived += HandleNetworkData;
        }

        private void OnDisable()
        {
            if (onlineManager != null) onlineManager.GimmickDataReceived -= HandleNetworkData;
            RestoreCamera();
            RestorePlayers();
        }

        private void Start()
        {
            RuntimeStageEditor editor = Object.FindFirstObjectByType<RuntimeStageEditor>();
            if (editor != null && editor.IsEditing)
            {
                enabled = false;
                return;
            }
            BuildBoss();
            BuildMonitor();
            BuildWaitingRoomGates();
            BuildWaitingRoomGuide();
            CaptureParticipants();
            RefreshMonitor();
            UpdateWaitingStatus();
        }

        private void Update()
        {
            if (stageManager == null || stageManager.CurrentStageId != StageId || bossRoot == null) return;
            if (!HasAuthority)
            {
                UpdateRemoteBossPresentation();
                RefreshMonitor();
                return;
            }

            BroadcastState();
            if (!failing && phase != Phase.Defeated && AreAllPlayersEliminated())
            {
                StartCoroutine(FailAndRetry());
                return;
            }
            if (phase == Phase.Waiting)
            {
                UpdateWaitingStatus();
                if (AreAllPlayersInWaitingRoom()) StartCoroutine(BeginBattle());
                return;
            }
            if (phase != Phase.Fighting || charging) return;

            if (!usedHalfSpecial && health <= 50)
            {
                usedHalfSpecial = true;
                StartCoroutine(RunSpecial(1));
                return;
            }
            if (!usedLastSpecial && health <= 10)
            {
                usedLastSpecial = true;
                StartCoroutine(RunSpecial(2));
                return;
            }
            if (!spawnedMidBomber && health <= 50)
            {
                spawnedMidBomber = true;
                SpawnBomber(1);
            }
            if (!spawnedLowBomber && health <= 20)
            {
                spawnedLowBomber = true;
                SpawnBomber(2);
            }
            if (Time.time >= nextAttackAt)
            {
                nextAttackAt = Time.time + GetAttackInterval();
                RunNextAttack();
            }
        }

        public bool TryHitByBullet(Vector2 point)
        {
            if (!HasAuthority || phase != Phase.Fighting || health <= 0) return true;
            if (invulnerable)
            {
                StageBossImpactFlash.Create(transform, point, new Color(0.35f, 0.85f, 1f, 1f));
                GameSfx.PlayAt(SfxId.EnemyShellBounce, point, 0.82f);
                return true;
            }

            health--;
            ShowDamage(point, 1);
            RefreshMonitor();
            BroadcastState(true);
            if (health <= 0) StartCoroutine(DefeatBoss());
            return true;
        }

        public override void RequestElimination(PlayerController2D target)
        {
            if (target == null || phase == Phase.Defeated || failing) return;
            string id = ResolvePlayerId(target);
            if (string.IsNullOrEmpty(id) || eliminatedIds.Contains(id)) return;
#if NICO_DRAW_AI_TEST
            if (stageManager.IsLocallyControlledPlayer(target))
                Debug.LogWarning($"[4-3 ELIMINATION] {id} at {target.transform.position}");
#endif
            if (IsOnline)
            {
                if (!OnlinePlayerIdentity.IsOwnedByConnection(id, onlineManager.LocalPlayerId) && !HasAuthority) return;
                if (!HasAuthority)
                {
                    ApplyElimination(id);
                    Send(EliminateRequestKind, new PlayerState { PlayerId = id });
                    return;
                }
            }
            ApplyElimination(id);
            BroadcastState(true);
        }

        private void ApplyElimination(string id)
        {
            if (string.IsNullOrEmpty(id) || !eliminatedIds.Add(id)) return;
            PlayerController2D target = ResolvePlayer(id);
            if (target != null && !hiddenPlayers.Contains(target))
            {
                target.GetComponent<PlayerCarryController>()?.ForceDrop();
                target.ResetMotion();
                target.SetControlsEnabled(false);
                hiddenPlayers.Add(target);
                target.gameObject.SetActive(false);
            }
            GameSfx.Play(SfxId.PlayerDeath);
        }

        private IEnumerator FailAndRetry()
        {
            if (failing || phase == Phase.Defeated) yield break;
            failing = true;
            phase = Phase.Failed;
            invulnerable = true;
            ClearSpecialOrbs();
            if (monitorStatus != null) monitorStatus.text = LocalizationManager.T("boss_all_out");
            BroadcastState(true);
            yield return new WaitForSeconds(3f);
            stageManager?.Retry();
        }

        private void CaptureParticipants()
        {
            participantIds.Clear();
            if (IsOnline)
            {
                OnlinePlayerInfo[] players = onlineManager?.CurrentLobby?.Players;
                if (players == null) return;
                for (int i = 0; i < players.Length; i++)
                    if (players[i] != null && !string.IsNullOrEmpty(players[i].PlayerId))
                        participantIds.Add(players[i].PlayerId);
                return;
            }
            PlayerController2D[] local = Object.FindObjectsByType<PlayerController2D>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < local.Length; i++) participantIds.Add(ResolvePlayerId(local[i]));
        }

        private bool AreAllPlayersEliminated()
        {
            if (IsOnline)
                return onlineManager != null && onlineManager.AreAllCurrentLobbyPlayersIn(eliminatedIds);
            if (participantIds.Count == 0) return false;
            foreach (string id in participantIds)
                if (!eliminatedIds.Contains(id)) return false;
            return true;
        }

        private string ResolvePlayerId(PlayerController2D player)
        {
            if (player == null) return null;
            if (IsOnline) return stageManager != null ? stageManager.GetOnlinePlayerId(player) : null;
            return "local_" + player.GetInstanceID();
        }

        private PlayerController2D ResolvePlayer(string id)
        {
            PlayerController2D[] players = Object.FindObjectsByType<PlayerController2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && ResolvePlayerId(players[i]) == id) return players[i];
            return null;
        }

        private void RestorePlayers()
        {
            for (int i = 0; i < hiddenPlayers.Count; i++)
                if (hiddenPlayers[i] != null) hiddenPlayers[i].gameObject.SetActive(true);
            hiddenPlayers.Clear();
        }

        private IEnumerator BeginBattle()
        {
            phase = Phase.Intro;
            SetWaitingRoomGateState(true);
            RemoveWaitingRoomGuide();
            invulnerable = true;
            SetBossExpression(1);
            RefreshMonitor();
            BroadcastState(true);
            GameSfx.PlayAt(SfxId.BossCharge, bossRoot.position, 1.15f);
            yield return new WaitForSeconds(2.4f);
            SetBossFacing();
            SetBossExpression(0);
            invulnerable = false;
            phase = Phase.Fighting;
            nextAttackAt = Time.time + 1.6f;
            RefreshMonitor();
            BroadcastState(true);
        }

        private void RunNextAttack()
        {
            int pattern = attackIndex++ % 4;
            if (pattern == 0) SpawnBombVolley();
            else if (pattern == 1) SpawnBeamVolley();
            else if (pattern == 2) SpawnEnemies();
            else StartCoroutine(ChargeAcrossArena());

            // Low HP adds overlapping attacks instead of only shortening the
            // interval. This makes each phase visibly more frantic.
            if (health <= 65 && pattern != 3 && (attackIndex & 1) == 0)
                StartCoroutine(DelayedPressureAttack(0.7f, health <= 25));
            if (health <= 25 && pattern != 3)
                StartCoroutine(DelayedPressureAttack(1.25f, true));
        }

        private float GetAttackInterval()
        {
            if (health <= 10) return 1.35f;
            if (health <= 25) return 1.55f;
            if (health <= 50) return 2.05f;
            if (health <= 75) return 2.65f;
            return 3.35f;
        }

        private IEnumerator DelayedPressureAttack(float delay, bool severe)
        {
            yield return new WaitForSeconds(delay);
            if (phase != Phase.Fighting || charging || failing || health <= 0) yield break;
            if (severe && (attackIndex & 1) == 0) SpawnBeamVolley();
            else SpawnBombVolley();
        }

        private void SpawnBomber(int level)
        {
            string id = "4-3_bomber_" + level;
            SpawnAttack(new AttackState
            {
                Type = (int)AttackType.Bomber,
                TargetId = id,
                Origin = new Vector2(level == 1 ? 17.5f : 7.5f, level == 1 ? 8.4f : 7.2f),
                Direction = level == 1 ? Vector2.left : Vector2.right,
                Variant = level
            });
        }

        internal bool CanDriveBomberAttacks => HasAuthority && phase == Phase.Fighting && !charging && !failing;

        internal void DropBombFromBomber(StageBossBomber bomber, int level)
        {
            if (!CanDriveBomberAttacks || bomber == null) return;
            Vector2 origin = (Vector2)bomber.transform.position + Vector2.down * 0.75f;
            SpawnAttack(new AttackState
            {
                Type = (int)AttackType.Bombs,
                Origin = origin,
                Direction = new Vector2(level % 2 == 0 ? 0.25f : -0.25f, -1f).normalized,
                Variant = Mathf.Clamp(level, 0, 3)
            });
        }

        internal void HitBomber(StageBossBomber bomber, Vector2 point)
        {
            if (!HasAuthority || bomber == null || !bombers.ContainsKey(bomber.BomberId)) return;
            if (!bomber.ApplyBulletHit(point)) return;
            SpawnAttack(new AttackState
            {
                Type = (int)AttackType.RemoveBomber,
                TargetId = bomber.BomberId,
                Origin = bomber.transform.position
            });
        }

        private void SpawnBombVolley()
        {
            int count = health <= 35 ? 4 : health <= 70 ? 3 : 2;
            for (int i = 0; i < count; i++)
            {
                Vector2 origin = (Vector2)bossRoot.position + new Vector2(-0.8f + i * 0.55f, 2.3f + i * 0.25f);
                Vector2 direction = new Vector2(-1f, 0.55f + i * 0.2f).normalized;
                SpawnAttack(new AttackState { Type = (int)AttackType.Bombs, Origin = origin, Direction = direction, Variant = i });
            }
        }

        private void SpawnBeamVolley()
        {
            PlayerController2D target = FindNearestPlayer();
            float targetY = target != null ? Mathf.Clamp(target.transform.position.y, -1.5f, 8.8f) : 0f;
            float originX = bossRoot.position.x + facing * 1.35f;
            Vector2 direction = Vector2.right * facing;
            SpawnAttack(new AttackState
            {
                Type = (int)AttackType.Beam,
                Origin = new Vector2(originX, targetY),
                Direction = direction,
                Variant = 0
            });
            if (health <= 45)
            {
                float secondY = targetY < 3f ? targetY + 3.1f : targetY - 3.1f;
                SpawnAttack(new AttackState
                {
                    Type = (int)AttackType.Beam,
                    Origin = new Vector2(originX, secondY),
                    Direction = direction,
                    Variant = 1
                });
            }
        }

        private void SpawnEnemies()
        {
            int count = health <= 40 ? 3 : 2;
            for (int i = 0; i < count; i++)
            {
                AttackState enemy = new AttackState
                {
                    Type = (int)AttackType.Enemies,
                    Origin = new Vector2(RightArenaX - 1.6f - i * 0.8f, FloorY + 1.25f),
                    Direction = Vector2.left,
                    Variant = (attackIndex + i) % 3
                };
                SpawnAttack(new AttackState
                {
                    Type = (int)AttackType.EnemyWarning,
                    Origin = enemy.Origin,
                    Variant = enemy.Variant
                });
                StartCoroutine(SpawnEnemyAfterWarning(enemy, 0.9f));
            }
        }

        private IEnumerator SpawnEnemyAfterWarning(AttackState enemy, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (phase == Phase.Fighting && !failing && health > 0) SpawnAttack(enemy);
        }

        private IEnumerator ChargeAcrossArena()
        {
            charging = true;
            invulnerable = true;
            // Sweep through the complete arena. The old 1.8-unit inset left a
            // permanent safe pocket at the far-left edge.
            float destinationX = facing < 0f ? WaitingRoomLeftX + 0.35f : RightArenaX - 0.35f;
            if (monitorStatus != null) monitorStatus.text = LocalizationManager.T("boss_charge");
            SetBossExpression(1);
            CreateChargePlatforms();
            BroadcastState(true);
            GameSfx.PlayAt(SfxId.BossAttackWarning, bossRoot.position, 1.15f);

            // Five full seconds of unmistakable warning: the boss turns red,
            // crouches and shakes harder while temporary escape floors appear.
            for (float t = 0f; t < 5f; t += Time.deltaTime)
            {
                chargeWarningRemaining = 5f - t;
                yield return null;
            }
            chargeWarningRemaining = 0f;
            SetBossFacing();
            GameSfx.PlayAt(SfxId.BossDash, bossRoot.position, 1.3f);
            chargeImpactActive = true;
            BroadcastState(true);
            while (Mathf.Abs(bossRoot.position.x - destinationX) > 0.12f)
            {
                float x = Mathf.MoveTowards(bossRoot.position.x, destinationX, 15.5f * Time.deltaTime);
                bossRoot.position = new Vector3(x, bossRoot.position.y, bossRoot.position.z);
                if (bossBody != null) bossBody.position = bossRoot.position;
                yield return null;
            }
            facing = -facing;
            chargeImpactActive = false;
            SetBossFacing();
            invulnerable = false;
            SetBossExpression(0);
            RefreshMonitor();
            BroadcastState(true);

            // Keep the escape route for five seconds after the charge so a
            // player is never dropped immediately when the boss passes.
            yield return new WaitForSeconds(5f);
            yield return StartCoroutine(RemoveChargePlatforms());
            charging = false;
            nextAttackAt = Time.time + 1.1f;
            RefreshMonitor();
            BroadcastState(true);
        }

        private void CreateChargePlatforms()
        {
            for (int i = chargePlatforms.Count - 1; i >= 0; i--)
                if (chargePlatforms[i] != null) Destroy(chargePlatforms[i]);
            chargePlatforms.Clear();
            if (objectFactory == null) objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
            Vector2[] positions =
            {
                new Vector2(3.2f, 1.6f), new Vector2(10.7f, 4.15f), new Vector2(18.2f, 6.7f)
            };
            for (int i = 0; i < positions.Length; i++)
            {
                StageObjectData data = StageObjectFactory.CreateDefaultData(StageObjectType.OneWayPlatform, positions[i]);
                data.objectId = "4-3_charge_escape_" + i;
                data.size = new Vector2(5.2f, 0.42f);
                data.keepSeparate = true;
                GameObject platform = objectFactory?.Create(data, transform);
                if (platform == null) continue;
                platform.name = "Charge Escape Floor " + (i + 1);
                platform.transform.localScale = new Vector3(1f, 0.04f, 1f);
                foreach (SpriteRenderer renderer in platform.GetComponentsInChildren<SpriteRenderer>())
                    renderer.color = Color.Lerp(renderer.color, new Color(1f, 0.82f, 0.18f, renderer.color.a), 0.58f);
                chargePlatforms.Add(platform);
                StartCoroutine(RevealChargePlatform(platform));
                StageBossImpactFlash.Create(transform, positions[i], new Color(1f, 0.82f, 0.18f, 1f));
            }

            StageObjectData jumpData = StageObjectFactory.CreateDefaultData(
                StageObjectType.JumpPad, new Vector2(10.7f, FloorY + 0.55f));
            jumpData.objectId = "4-3_charge_escape_jump";
            jumpData.size = Vector2.one;
            // The authored arena floor is centered at -3 with thickness 0.7.
            jumpData.position.y = -2.65f + jumpData.size.y * 0.5f;
            jumpData.actionStrength = 58f;
            GameObject jumpPad = objectFactory?.Create(jumpData, transform);
            if (jumpPad != null)
            {
                JumpPad pad = jumpPad.GetComponent<JumpPad>();
                pad?.ConfigureTargetHeight(10f);
                pad?.ConfigureCeilingLimit(CeilingY, 0.4f);
                jumpPad.name = "Charge Escape Jump Pad";
                jumpPad.transform.localScale = new Vector3(1f, 0.04f, 1f);
                chargePlatforms.Add(jumpPad);
                StartCoroutine(RevealChargePlatform(jumpPad));
                StageBossImpactFlash.Create(transform, jumpData.position,
                    new Color(0.25f, 0.8f, 1f, 1f));
            }
        }

        private static IEnumerator RevealChargePlatform(GameObject platform)
        {
            float elapsed = 0f;
            while (platform != null && elapsed < 0.38f)
            {
                elapsed += Time.deltaTime;
                float y = Mathf.SmoothStep(0.04f, 1f, elapsed / 0.38f);
                platform.transform.localScale = new Vector3(1f, y, 1f);
                yield return null;
            }
            if (platform != null) platform.transform.localScale = Vector3.one;
        }

        private IEnumerator RemoveChargePlatforms()
        {
            float elapsed = 0f;
            while (elapsed < 0.42f)
            {
                elapsed += Time.deltaTime;
                float y = Mathf.SmoothStep(1f, 0.02f, elapsed / 0.42f);
                for (int i = 0; i < chargePlatforms.Count; i++)
                    if (chargePlatforms[i] != null) chargePlatforms[i].transform.localScale = new Vector3(1f, y, 1f);
                yield return null;
            }
            for (int i = chargePlatforms.Count - 1; i >= 0; i--)
                if (chargePlatforms[i] != null) Destroy(chargePlatforms[i]);
            chargePlatforms.Clear();
        }

        private IEnumerator RunSpecial(int level)
        {
            phase = Phase.Special;
            invulnerable = true;
            SetBossExpression(2);
            if (monitorStatus != null) monitorStatus.text = LocalizationManager.T("boss_special_warning");
            BroadcastState(true);
            GameSfx.PlayAt(SfxId.BombFuseStart, bossRoot.position, 1.35f);
            yield return new WaitForSeconds(1.35f);
            if (phase != Phase.Special) yield break;

            for (int i = 0; i < 5; i++)
            {
                float angle = Mathf.Lerp(155f, 245f, i / 4f) + (level - 1) * 11f;
                Vector2 direction = new Vector2(-facing * Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                SpawnAttack(new AttackState
                {
                    Type = (int)AttackType.SpecialOrbs,
                    Origin = (Vector2)bossRoot.position + new Vector2(facing * 1.8f, 1.1f) + direction * 0.72f,
                    Direction = direction,
                    Variant = level
                });
            }

            GameSfx.PlayAt(SfxId.EnemyShoot, bossRoot.position, 1.1f);
            BroadcastState(true);
            yield return new WaitForSeconds(level == 1 ? 7f : 8.5f);
            if (phase != Phase.Special) yield break;
            ClearSpecialOrbs();
            invulnerable = false;
            phase = Phase.Fighting;
            SetBossFacing();
            SetBossExpression(0);
            nextAttackAt = Time.time + 1.4f;
            RefreshMonitor();
            BroadcastState(true);
        }

        private void ClearSpecialOrbs()
        {
            foreach (StageBossRicochetOrb orb in specialOrbs.Values)
                if (orb != null) Destroy(orb.gameObject);
            specialOrbs.Clear();
        }

        private void SpawnAttack(AttackState attack, bool broadcast = true)
        {
            AttackType type = (AttackType)attack.Type;
            if (broadcast)
            {
                attack.Sequence = ++spawnSequence;
                // Generic minions use the shared host-authoritative spawn stream,
                // which also supplies periodic snapshots when a client misses the
                // first packet. Other boss attacks remain transient attack events.
                if (type != AttackType.SpecialOrbs && (type != AttackType.Enemies || syncManager == null))
                    Send(AttackKind, attack);
            }
            if (type == AttackType.Bombs)
            {
                GameSfx.PlayAt(SfxId.BossAttackWarning, attack.Origin);
                if (objectFactory == null) objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
                string id = "4-3_boss_bomb_" + attack.Sequence.ToString("D5");
                float size = 0.82f + attack.Variant * 0.08f;
                float fuse = 3.2f + attack.Variant * 0.25f;
                Vector2 launch = attack.Direction * (8.5f + attack.Variant * 0.7f);
                if (syncManager != null)
                {
                    if (HasAuthority)
                        syncManager.SpawnDropperBox(id, StageObjectType.Bomb, attack.Origin, size,
                            fuseSeconds: fuse, launchVelocity: launch);
                }
                else
                {
                    GameObject bomb = objectFactory?.CreateDroppedBox(StageObjectType.Bomb, id, attack.Origin, size, transform, fuse);
                    if (bomb != null && bomb.TryGetComponent(out Rigidbody2D body)) body.linearVelocity = launch;
                }
            }
            else if (type == AttackType.Beam)
            {
                StageBossBeam.Create(transform, attack.Origin, attack.Direction, 0.85f);
            }
            else if (type == AttackType.Enemies)
            {
                GameSfx.PlayAt(SfxId.BossAttackWarning, attack.Origin);
                if (objectFactory == null) objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
                StageObjectType enemyType = attack.Variant == 1 ? StageObjectType.EnemyJumper
                    : attack.Variant == 2 ? StageObjectType.EnemyCharger : StageObjectType.EnemyWalker;
                string enemyId = "4-3_boss_enemy_" + attack.Sequence.ToString("D5");
                if (syncManager != null)
                    syncManager.SpawnDropperEnemy(enemyId, enemyType, attack.Origin, 1.05f,
                        2.6f + attack.Variant * 0.25f, -1f, Vector2.zero);
                else
                    objectFactory?.CreateSpawnedEnemy(enemyType, enemyId,
                        attack.Origin, 1.05f, transform, 2.6f + attack.Variant * 0.25f, -1f);
                GameSfx.PlayAt(SfxId.EnemyJump, attack.Origin, 0.85f);
            }
            else if (type == AttackType.SpecialOrbs)
            {
                if (HasAuthority)
                {
                    float speed = attack.Variant >= 2 ? 9.2f : 8.1f;
                    StageBossRicochetOrb orb = StageBossRicochetOrb.Create(
                        transform, attack.Origin, attack.Direction * speed, this);
                    foreach (StageBossRicochetOrb other in specialOrbs.Values)
                        Physics2D.IgnoreCollision(orb.Shape, other.Shape);
                    specialOrbs.Add(attack.Sequence, orb);
                }
            }
            else if (type == AttackType.Bomber)
            {
                if (string.IsNullOrEmpty(attack.TargetId) || bombers.ContainsKey(attack.TargetId)) return;
                StageBossBomber bomber = StageBossBomber.Create(transform, this, attack.TargetId,
                    attack.Origin, attack.Direction.x, attack.Variant);
                if (bomber != null) bombers[attack.TargetId] = bomber;
            }
            else if (type == AttackType.RemoveBomber)
            {
                if (string.IsNullOrEmpty(attack.TargetId) || !bombers.TryGetValue(attack.TargetId, out StageBossBomber bomber)) return;
                bombers.Remove(attack.TargetId);
                if (bomber != null) bomber.ApplyDefeat();
            }
            else if (type == AttackType.EnemyWarning)
            {
                StartCoroutine(ShowEnemySpawnWarning(attack.Origin, 0.9f));
            }
        }

        private IEnumerator ShowEnemySpawnWarning(Vector2 position, float duration)
        {
            GameObject warning = StageGun.CreateSprite(transform, "Enemy Spawn Danger", position,
                new Vector2(2.1f, 0.42f), new Color(1f, 0.08f, 0.05f, 0.72f), 52);
            if (warning == null) yield break;
            SpriteRenderer renderer = warning.GetComponent<SpriteRenderer>();
            renderer.sprite = DoodleRuntimeAssets.CircleSprite;
            Vector3 size = warning.transform.localScale;
            float elapsed = 0f;
            while (warning != null && elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float pulse = 0.72f + Mathf.Abs(Mathf.Sin(elapsed * 18f)) * 0.5f;
                warning.transform.localScale = size * pulse;
                if (renderer != null)
                    renderer.color = new Color(1f, 0.06f, 0.04f, Mathf.Lerp(0.35f, 0.9f, Mathf.Abs(Mathf.Sin(elapsed * 18f))));
                yield return null;
            }
            if (warning != null) Destroy(warning);
        }

        private IEnumerator DefeatBoss()
        {
            if (phase == Phase.Defeated) yield break;
            phase = Phase.Defeated;
            defeatStartedAt = Time.time;
            invulnerable = true;
            charging = false;
            SetBossExpression(3);
            if (bossCollider != null) bossCollider.enabled = false;
            BroadcastState(true);
            RefreshMonitor();
            GameSfx.PlayAt(SfxId.BombWallBreak, bossRoot.position, 1.4f);
            for (int i = 0; i < 7; i++)
            {
                Vector2 point = (Vector2)bossRoot.position + Random.insideUnitCircle * 2.1f;
                StageBossImpactFlash.Create(transform, point, i % 2 == 0
                    ? new Color(1f, 0.35f, 0.18f, 1f) : new Color(0.25f, 0.8f, 1f, 1f));
                yield return new WaitForSeconds(0.22f);
            }
            yield return new WaitForSeconds(1.45f);
            yield return new WaitForSeconds(1.4f);
            stageManager.ClearStage();
        }

        private void ShowDamage(Vector2 point, int amount)
        {
            ImpactPresentationPause.Play(bossVisual != null ? bossVisual : bossRoot);
            lastHitPoint = point;
            damageUntil = Time.time + 0.17f;
            StageBossImpactFlash.Create(transform, point, new Color(1f, 0.41f, 0.035f, 1f), amount);
        }

        private void BuildWaitingRoomGates()
        {
            StageEditorObject[] objects = Object.FindObjectsByType<StageEditorObject>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < objects.Length; i++)
                if (objects[i] != null && objects[i].objectId == "4-3_room_divider")
                    waitingRoomRightGate = objects[i].gameObject;

            if (objectFactory == null) objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
            StageObjectData gateData = StageObjectFactory.CreateDefaultData(
                StageObjectType.Wall,
                new Vector2(WaitingRoomLeftX - (WaitingRoomGateWidth - 0.7f) * 0.5f, 4.25f));
            gateData.objectId = "4-3_waiting_room_left_gate";
            gateData.size = new Vector2(WaitingRoomGateWidth, 13.8f);
            gateData.keepSeparate = true;
            waitingRoomLeftGate = objectFactory?.Create(gateData, transform);
            if (waitingRoomLeftGate != null) waitingRoomLeftGate.name = "Waiting Room Left Gate";
            SetWaitingRoomGateState(false);
        }

        private void SetWaitingRoomGateState(bool battleStarted)
        {
            if (waitingRoomLeftGate != null && waitingRoomLeftGate.activeSelf != battleStarted)
                waitingRoomLeftGate.SetActive(battleStarted);
            if (waitingRoomRightGate != null && waitingRoomRightGate.activeSelf == battleStarted)
                waitingRoomRightGate.SetActive(!battleStarted);
        }

        private bool AreAllPlayersInWaitingRoom()
        {
            if (participantIds.Count == 0) CaptureParticipants();
            if (participantIds.Count == 0) return false;
            int activeCount = 0;
            foreach (string id in participantIds)
            {
                if (eliminatedIds.Contains(id)) continue;
                PlayerController2D player = ResolvePlayer(id);
                if (player == null || !player.gameObject.activeInHierarchy) continue;
                activeCount++;
                float x = player.transform.position.x;
                if (x <= WaitingRoomLeftX + 0.45f || x >= WaitingRoomRightX - 0.45f) return false;
            }
            return activeCount > 0;
        }

        private int CountPlayersInWaitingRoom(out int totalActive)
        {
            if (participantIds.Count == 0) CaptureParticipants();
            int inside = 0;
            totalActive = 0;
            foreach (string id in participantIds)
            {
                if (eliminatedIds.Contains(id)) continue;
                PlayerController2D player = ResolvePlayer(id);
                if (player == null || !player.gameObject.activeInHierarchy) continue;
                totalActive++;
                float x = player.transform.position.x;
                if (x > WaitingRoomLeftX + 0.45f && x < WaitingRoomRightX - 0.45f) inside++;
            }
            return inside;
        }

        private void UpdateWaitingStatus()
        {
            if (monitorStatus == null || phase != Phase.Waiting) return;
            int inside = CountPlayersInWaitingRoom(out int total);
            if (total <= 1)
                monitorStatus.text = LocalizationManager.T("boss_enter_room");
            else
                monitorStatus.text = LocalizationManager.Format("boss_waiting_count", inside, total);
        }

        private PlayerController2D FindNearestPlayer()
        {
            PlayerController2D[] players = Object.FindObjectsByType<PlayerController2D>(FindObjectsSortMode.None);
            PlayerController2D nearest = null;
            float best = float.PositiveInfinity;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] == null || !players[i].gameObject.activeInHierarchy) continue;
                float sqr = ((Vector2)players[i].transform.position - (Vector2)bossRoot.position).sqrMagnitude;
                if (sqr < best) { best = sqr; nearest = players[i]; }
            }
            return nearest;
        }

        internal void HandleBossContact(PlayerController2D player)
        {
            if (player == null || phase == Phase.Waiting || phase == Phase.Defeated) return;
            if (chargeImpactActive)
            {
                // The boss charge is the arena's unavoidable heavy attack. The
                // temporary floors/jump pad are its counterplay, so shell guard
                // deliberately cannot absorb it.
                RequestElimination(player);
                return;
            }
            if (player.IsTurtleShelled)
            {
                GameSfx.PlayAt(SfxId.EnemyShellBounce, player.transform.position, 0.9f);
                return;
            }
            stageManager?.RespawnFromHazard(player);
        }

        private void BuildBoss()
        {
            GameObject root = new GameObject("4-3 Doodle Boss");
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3(RightArenaX - 2.1f, FloorY + 2.25f, 0f);
            bossRoot = root.transform;
            bossBody = root.AddComponent<Rigidbody2D>();
            bossBody.bodyType = RigidbodyType2D.Kinematic;
            bossBody.gravityScale = 0f;
            bossCollider = root.AddComponent<CapsuleCollider2D>();
            ((CapsuleCollider2D)bossCollider).size = new Vector2(3.3f, 4.4f);
            StageBossHitbox hitbox = root.AddComponent<StageBossHitbox>();
            hitbox.Configure(this);

            GameObject visual = new GameObject("Boss Drawing");
            visual.transform.SetParent(root.transform, false);
            bossVisual = visual.transform;
            GameObject core = StageGun.CreateSprite(visual.transform, "Boss Body", new Vector2(0f, 0.1f),
                new Vector2(3.15f, 3.75f), new Color(0.46f, 0.25f, 0.56f, 0.96f), 34);
            bossCore = core.GetComponent<SpriteRenderer>();
            bossCore.sprite = DoodleRuntimeAssets.CircleSprite;
            bossHead = StageGun.CreateSprite(visual.transform, "Boss Head", new Vector2(0f, 1.95f),
                new Vector2(2.5f, 1.75f), new Color(0.58f, 0.32f, 0.68f, 0.96f), 35).GetComponent<SpriteRenderer>();
            bossHead.sprite = DoodleRuntimeAssets.CircleSprite;
            leftEye = StageGun.CreateSprite(visual.transform, "Eye Left", new Vector2(-0.48f, 2.12f),
                new Vector2(0.32f, 0.42f), new Color(1f, 0.87f, 0.18f, 1f), 39).GetComponent<SpriteRenderer>();
            rightEye = StageGun.CreateSprite(visual.transform, "Eye Right", new Vector2(0.48f, 2.12f),
                new Vector2(0.32f, 0.42f), new Color(1f, 0.87f, 0.18f, 1f), 39).GetComponent<SpriteRenderer>();
            leftEye.sprite = rightEye.sprite = DoodleRuntimeAssets.CircleSprite;
            Color outline = new Color(0.15f, 0.025f, 0.22f, 1f);
            CreateBossCrayonFill(visual.transform);
            CreateBossLine(visual.transform, "Boss Body Outline", new[]
            {
                new Vector2(-1.5f, 1.55f), new Vector2(-1.68f, 0.75f), new Vector2(-1.55f, -0.8f),
                new Vector2(-1.18f, -1.75f), new Vector2(0f, -1.9f), new Vector2(1.18f, -1.75f),
                new Vector2(1.55f, -0.8f), new Vector2(1.68f, 0.75f), new Vector2(1.5f, 1.55f)
            }, 0.16f, outline, 40);
            CreateBossLine(visual.transform, "Boss Head Outline", new[]
            {
                new Vector2(-1.22f, 2.5f), new Vector2(-0.85f, 2.86f), new Vector2(0f, 2.98f),
                new Vector2(0.85f, 2.86f), new Vector2(1.22f, 2.5f), new Vector2(1.28f, 1.78f),
                new Vector2(0.82f, 1.22f), new Vector2(0f, 1.08f), new Vector2(-0.82f, 1.22f),
                new Vector2(-1.28f, 1.78f), new Vector2(-1.22f, 2.5f)
            }, 0.15f, outline, 41);
            StageGun.AddLine(visual.transform, "Boss Horn Left", new[] { new Vector2(-0.75f, 2.7f), new Vector2(-1.25f, 3.5f), new Vector2(-0.25f, 3f) }, 0.14f, outline, 38);
            StageGun.AddLine(visual.transform, "Boss Horn Right", new[] { new Vector2(0.75f, 2.7f), new Vector2(1.25f, 3.5f), new Vector2(0.25f, 3f) }, 0.14f, outline, 38);
            mouthLine = CreateBossLine(visual.transform, "Boss Mouth", new[] { new Vector2(-0.72f, 1.55f), new Vector2(0f, 1.2f), new Vector2(0.72f, 1.55f) }, 0.13f, outline, 42);
            leftBrow = CreateBossLine(visual.transform, "Boss Brow Left", new[] { new Vector2(-0.82f, 2.55f), new Vector2(-0.25f, 2.42f) }, 0.12f, outline, 42);
            rightBrow = CreateBossLine(visual.transform, "Boss Brow Right", new[] { new Vector2(0.25f, 2.42f), new Vector2(0.82f, 2.55f) }, 0.12f, outline, 42);
            leftEyeX = CreateBossLine(visual.transform, "Boss Defeat Eye Left", new[] { new Vector2(-0.7f, 2.35f), new Vector2(-0.25f, 1.9f), new Vector2(-0.48f, 2.12f), new Vector2(-0.7f, 1.9f), new Vector2(-0.25f, 2.35f) }, 0.11f, outline, 44);
            rightEyeX = CreateBossLine(visual.transform, "Boss Defeat Eye Right", new[] { new Vector2(0.25f, 2.35f), new Vector2(0.7f, 1.9f), new Vector2(0.48f, 2.12f), new Vector2(0.25f, 1.9f), new Vector2(0.7f, 2.35f) }, 0.11f, outline, 44);
            leftEyeX.enabled = rightEyeX.enabled = false;
            StageGun.AddLine(visual.transform, "Boss Arm Left", new[] { new Vector2(-1.35f, 0.9f), new Vector2(-2.25f, 0.25f), new Vector2(-2.55f, 0.7f) }, 0.2f, outline, 36);
            StageGun.AddLine(visual.transform, "Boss Arm Right", new[] { new Vector2(1.35f, 0.9f), new Vector2(2.25f, 0.25f), new Vector2(2.55f, 0.7f) }, 0.2f, outline, 36);
            StageGun.AddLine(visual.transform, "Boss Legs", new[] { new Vector2(-0.8f, -1.45f), new Vector2(-1.05f, -2.15f), new Vector2(-0.35f, -2.15f), new Vector2(0.35f, -2.15f), new Vector2(1.05f, -2.15f), new Vector2(0.8f, -1.45f) }, 0.22f, outline, 36);
            SpriteRenderer messyBoss = NicoDrawBossArt.Apply(
                visual.transform, "boss-arena", new Vector2(4.9f, 5.7f), 38, true);
            if (messyBoss != null)
            {
                bossCore = messyBoss;
                bossHead = null;
                usesStaticBossArtwork = true;
                leftEye.enabled = false;
                rightEye.enabled = false;
                mouthLine.enabled = false;
                leftBrow.enabled = false;
                rightBrow.enabled = false;
                leftEyeX.enabled = false;
                rightEyeX.enabled = false;
            }
            BuildAura();
            SetBossFacing();
            SetBossExpression(0);
        }

        private void BuildAura()
        {
            auraRoot = new GameObject("Crayon sparks").transform;
            auraRoot.SetParent(bossRoot, false);
            for (int i = 0; i < auraStrokes.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / auraStrokes.Length;
                Vector2 radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 tangent = new Vector2(-radial.y, radial.x);
                Vector2 rim = Vector2.Scale(radial, new Vector2(2.7f, 3.05f)) + Vector2.up * 0.4f;
                auraStrokes[i] = CreateBossLine(auraRoot, "Ink spark", new[]
                {
                    rim - radial * 0.15f, rim + tangent * 0.30f + radial * 0.25f,
                    rim + tangent * 0.18f + radial * 0.52f, rim + tangent * 0.46f + radial * 0.87f
                }, 0.13f, Color.white, 37);
            }
        }

        private void AnimateBoss()
        {
            bool warning = charging && chargeWarningRemaining > 0f;
            bool special = phase == Phase.Special;
            bool defeated = phase == Phase.Defeated;
            bool active = phase == Phase.Intro || phase == Phase.Fighting || special;
            float time = Time.time;
            float urgency = warning ? 1f - Mathf.Clamp01(chargeWarningRemaining / 5f) : 0f;
            float hit = Mathf.Clamp01((damageUntil - time) / 0.17f);
            float vanish = defeated ? 1f - Mathf.SmoothStep(0f, 1f, (time - defeatStartedAt - 1.4f) / 1.45f) : 1f;

            float pulse = Mathf.Sin(time * (special ? 16f : 3.2f));
            float squash = chargeImpactActive ? 0.70f : warning ? 0.93f - urgency * 0.18f
                : (active ? 1f + pulse * (special ? 0.08f : 0.04f) : 1f);
            float lean = chargeImpactActive ? -facing * 17f : warning ? -facing * (4f + urgency * 7f)
                : special || defeated ? Mathf.Sin(time * 19f) * 5.5f : pulse * 2f;
            float shake = warning ? Mathf.Sin(time * 37f) * Mathf.Lerp(0.04f, 0.28f, urgency) : 0f;
            float recoilSide = Mathf.Sign(bossRoot.position.x - lastHitPoint.x);
            bossVisual.localPosition = new Vector3(shake + recoilSide * hit * 0.27f, (squash - 1f) * 1.4f, 0f);
            bossVisual.localRotation = Quaternion.Euler(0f, 0f, lean - recoilSide * hit * 9f);
            bossVisual.localScale = new Vector3(-facing * (1f / squash + hit * 0.16f), squash, 1f) * vanish;
            if (bossCore != null)
                bossCore.color = Color.Lerp(bossBaseColor, new Color(1f, 0.49f, 0.13f), hit * 0.95f);

            if (auraRoot == null) return;
            auraRoot.gameObject.SetActive(active);
            if (!active) return;
            bool attack = warning || chargeImpactActive || phase == Phase.Intro;
            auraRoot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(time * (attack ? 5f : 2f)) * 11f);
            auraRoot.localScale = new Vector3(chargeImpactActive ? 1.4f : 1f + urgency * 0.20f,
                chargeImpactActive ? 0.72f : 1f + pulse * 0.07f, 1f);
            Color ink = attack ? new Color(1f, 0.23f, 0.08f)
                : special ? new Color(0.73f, 0.18f, 0.95f) : new Color(0.53f, 0.23f, 0.68f);
            for (int i = 0; i < auraStrokes.Length; i++)
            {
                ink.a = Mathf.Lerp(attack || special ? 0.35f : 0.10f, attack || special ? 1f : 0.52f,
                    (1f + Mathf.Sin(time * (attack || special ? 19f : 6f) - i * 1.35f)) * 0.5f);
                auraStrokes[i].startColor = auraStrokes[i].endColor = ink;
            }
        }

        private void SetBossFacing()
        {
            if (bossVisual == null) return;
            Vector3 scale = bossVisual.localScale;
            scale.x = Mathf.Abs(scale.x) * (facing < 0f ? 1f : -1f);
            bossVisual.localScale = scale;
        }

        private static LineRenderer CreateBossLine(Transform parent, string name, Vector2[] points, float width, Color color, int order)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            LineRenderer line = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = points.Length;
            line.startWidth = width;
            line.endWidth = width;
            line.numCapVertices = 5;
            line.numCornerVertices = 5;
            line.sharedMaterial = DoodleRuntimeAssets.LineMaterial;
            line.startColor = line.endColor = color;
            line.sortingOrder = order;
            for (int i = 0; i < points.Length; i++) line.SetPosition(i, points[i]);
            return line;
        }

        private void CreateBossCrayonFill(Transform parent)
        {
            bossFillStrokes.Clear();
            Color dark = new Color(0.24f, 0.06f, 0.34f, 0.64f);
            Color light = new Color(0.72f, 0.46f, 0.78f, 0.48f);

            // Uneven, overlapping pencil strokes stay inside an elliptical body.
            // The alternating lean and color avoids the flat digital-fill look.
            const int bodyStrokeCount = 13;
            for (int i = 0; i < bodyStrokeCount; i++)
            {
                float x = Mathf.Lerp(-1.35f, 1.35f, i / (bodyStrokeCount - 1f));
                float normalized = x / 1.48f;
                float halfHeight = 1.72f * Mathf.Sqrt(Mathf.Max(0.08f, 1f - normalized * normalized));
                float lean = i % 2 == 0 ? 0.17f : -0.13f;
                LineRenderer stroke = CreateBossLine(parent, "Body Crayon Stroke " + i, new[]
                {
                    new Vector2(x - lean * 0.45f, 0.1f - halfHeight + 0.12f),
                    new Vector2(x + lean, -0.55f),
                    new Vector2(x - lean * 0.6f, 0.25f),
                    new Vector2(x + lean * 0.7f, 0.88f),
                    new Vector2(x - lean * 0.35f, 0.1f + halfHeight - 0.12f)
                }, i % 3 == 0 ? 0.16f : 0.12f, i % 2 == 0 ? dark : light, 36);
                bossFillStrokes.Add(stroke);
            }

            const int headStrokeCount = 10;
            for (int i = 0; i < headStrokeCount; i++)
            {
                float x = Mathf.Lerp(-1.05f, 1.05f, i / (headStrokeCount - 1f));
                float normalized = x / 1.18f;
                float halfHeight = 0.73f * Mathf.Sqrt(Mathf.Max(0.08f, 1f - normalized * normalized));
                float lean = i % 2 == 0 ? -0.12f : 0.15f;
                LineRenderer stroke = CreateBossLine(parent, "Head Crayon Stroke " + i, new[]
                {
                    new Vector2(x, 1.95f - halfHeight + 0.08f),
                    new Vector2(x + lean, 1.72f),
                    new Vector2(x - lean * 0.7f, 2.17f),
                    new Vector2(x + lean * 0.45f, 1.95f + halfHeight - 0.08f)
                }, i % 3 == 1 ? 0.14f : 0.105f, i % 2 == 0 ? light : dark, 37);
                bossFillStrokes.Add(stroke);
            }

            // A few horizontal passes make the fill read as hand-layered crayon,
            // not evenly spaced hatching.
            bossFillStrokes.Add(CreateBossLine(parent, "Body Crayon Cross 1", new[]
            {
                new Vector2(-1.38f, -0.92f), new Vector2(-0.55f, -0.78f), new Vector2(0.38f, -0.96f), new Vector2(1.32f, -0.74f)
            }, 0.11f, light, 36));
            bossFillStrokes.Add(CreateBossLine(parent, "Body Crayon Cross 2", new[]
            {
                new Vector2(-1.48f, 0.52f), new Vector2(-0.38f, 0.7f), new Vector2(0.52f, 0.48f), new Vector2(1.43f, 0.64f)
            }, 0.13f, dark, 36));
        }

        // 0: normal, 1: charge/angry, 2: special/grin, 3: defeated.
        private void SetBossExpression(int expression)
        {
            bool defeated = expression == 3;

            Color normalBody = new Color(0.46f, 0.25f, 0.56f, 0.96f);
            Color normalHead = new Color(0.58f, 0.32f, 0.68f, 0.96f);
            bossBaseColor = expression == 1 ? new Color(1f, 0.48f, 0.40f)
                : expression == 2 ? new Color(0.86f, 0.52f, 1f)
                : usesStaticBossArtwork ? Color.white : normalBody;
            if (bossHead != null) bossHead.color = expression == 1 ? new Color(0.88f, 0.16f, 0.18f, 1f)
                : expression == 2 ? new Color(0.68f, 0.18f, 0.8f, 1f) : normalHead;
            for (int i = 0; i < bossFillStrokes.Count; i++)
            {
                LineRenderer stroke = bossFillStrokes[i];
                if (stroke == null) continue;
                Color strokeColor = expression == 1
                    ? (i % 2 == 0 ? new Color(0.42f, 0.025f, 0.07f, 0.72f) : new Color(1f, 0.36f, 0.16f, 0.54f))
                    : expression == 2
                        ? (i % 2 == 0 ? new Color(0.28f, 0.04f, 0.5f, 0.68f) : new Color(0.82f, 0.38f, 0.92f, 0.52f))
                        : (i % 2 == 0 ? new Color(0.24f, 0.06f, 0.34f, 0.64f) : new Color(0.72f, 0.46f, 0.78f, 0.48f));
                stroke.startColor = stroke.endColor = strokeColor;
            }

            // The authored crayon image already contains its own face. Do not
            // draw code-generated eyes, brows or mouths over that artwork;
            // attacks are communicated by tint, shake, squash and aura only.
            if (usesStaticBossArtwork)
            {
                if (leftEye != null) leftEye.enabled = false;
                if (rightEye != null) rightEye.enabled = false;
                if (mouthLine != null) mouthLine.enabled = false;
                if (leftBrow != null) leftBrow.enabled = false;
                if (rightBrow != null) rightBrow.enabled = false;
                if (leftEyeX != null) leftEyeX.enabled = false;
                if (rightEyeX != null) rightEyeX.enabled = false;
                return;
            }

            if (leftEye == null || rightEye == null) return;
            leftEye.enabled = rightEye.enabled = !defeated;
            if (leftEyeX != null) leftEyeX.enabled = defeated;
            if (rightEyeX != null) rightEyeX.enabled = defeated;

            Color eyeColor = expression == 1 ? new Color(1f, 0.12f, 0.08f, 1f)
                : expression == 2 ? new Color(0.35f, 1f, 0.9f, 1f) : new Color(1f, 0.87f, 0.18f, 1f);
            leftEye.color = rightEye.color = eyeColor;
            leftEye.transform.localScale = rightEye.transform.localScale = expression == 1
                ? new Vector3(0.48f, 0.2f, 1f) : expression == 2 ? new Vector3(0.42f, 0.55f, 1f) : new Vector3(0.32f, 0.42f, 1f);
            leftEye.transform.localRotation = Quaternion.Euler(0f, 0f, expression == 1 ? -22f : 0f);
            rightEye.transform.localRotation = Quaternion.Euler(0f, 0f, expression == 1 ? 22f : 0f);

            if (leftBrow != null && rightBrow != null)
            {
                SetLinePoints(leftBrow, expression == 1
                    ? new[] { new Vector2(-0.88f, 2.64f), new Vector2(-0.22f, 2.28f) }
                    : new[] { new Vector2(-0.82f, 2.55f), new Vector2(-0.25f, 2.42f) });
                SetLinePoints(rightBrow, expression == 1
                    ? new[] { new Vector2(0.22f, 2.28f), new Vector2(0.88f, 2.64f) }
                    : new[] { new Vector2(0.25f, 2.42f), new Vector2(0.82f, 2.55f) });
            }
            if (mouthLine != null)
            {
                Vector2[] mouth = expression == 1
                    ? new[] { new Vector2(-0.78f, 1.42f), new Vector2(-0.38f, 1.7f), new Vector2(0f, 1.36f), new Vector2(0.38f, 1.7f), new Vector2(0.78f, 1.42f) }
                    : expression == 2
                        ? new[] { new Vector2(-0.82f, 1.5f), new Vector2(-0.42f, 1.18f), new Vector2(0f, 1.08f), new Vector2(0.42f, 1.18f), new Vector2(0.82f, 1.5f) }
                        : defeated
                            ? new[] { new Vector2(-0.7f, 1.3f), new Vector2(0f, 1.65f), new Vector2(0.7f, 1.3f) }
                            : new[] { new Vector2(-0.72f, 1.55f), new Vector2(0f, 1.2f), new Vector2(0.72f, 1.55f) };
                SetLinePoints(mouthLine, mouth);
            }
        }

        private static void SetLinePoints(LineRenderer line, Vector2[] points)
        {
            line.positionCount = points.Length;
            for (int i = 0; i < points.Length; i++) line.SetPosition(i, points[i]);
        }

        private void BuildMonitor()
        {
            GameObject board = new GameObject("4-3 Boss HP Monitor");
            board.transform.SetParent(transform, false);
            board.transform.position = new Vector3(10.8f, -5.15f, 0f);
            DoodleMonitorVisuals.Build(board.transform, new Vector2(18f, 2.45f), 3);
            monitorTitle = CreateText(board.transform, new Vector3(-7.75f, 0.45f, -0.04f), 0.064f,
                new Color(0.08f, 0.25f, 0.48f, 1f), 9, TextAnchor.MiddleLeft);
            monitorHealth = CreateText(board.transform, new Vector3(7.75f, 0.45f, -0.04f), 0.064f,
                new Color(0.78f, 0.39f, 0.06f, 1f), 9, TextAnchor.MiddleRight);
            monitorStatus = null;
            DoodleMonitorVisuals.AddHealthTrack(board.transform, new Vector2(0f, -0.5f),
                new Vector2(HealthBarWidth, 0.52f), 7, 9);
            GameObject fill = StageGun.CreateSprite(board.transform, "Health Fill",
                new Vector2(-HealthBarWidth * 0.5f, -0.5f), new Vector2(HealthBarWidth, 0.38f),
                DoodleMonitorVisuals.Cyan, 9);
            healthFill = fill.transform;
            healthFillRenderer = fill.GetComponent<SpriteRenderer>();
        }

        private void LateUpdate()
        {
            if (stageManager == null || stageManager.CurrentStageId != StageId || stageManager.IsChallengeReadyRoomActive
                || phase == Phase.Waiting)
            {
                RestoreCamera();
                return;
            }
            ApplyArenaCamera();
            if (bossVisual != null) AnimateBoss();
        }

        private void ApplyArenaCamera()
        {
            if (!arenaCameraActive)
            {
                gameCamera = Camera.main;
                if (gameCamera == null) return;
                cameraFollow = gameCamera.GetComponent<CameraFollow2D>();
                previousCameraPosition = gameCamera.transform.position;
                previousCameraSize = gameCamera.orthographicSize;
                previousCameraFollowEnabled = cameraFollow != null && cameraFollow.enabled;
                arenaCameraActive = true;
            }
            if (cameraFollow != null) cameraFollow.enabled = false;
            // The encounter begins when the party crosses the left entry gate
            // (x=-8). Keep its dash endpoints, roof and HP board in view, while
            // leaving the approach corridor at x=-17 outside the fixed frame.
            gameCamera.transform.position = new Vector3(8f, 3.3f, previousCameraPosition.z);
            gameCamera.orthographicSize = Mathf.Max(10.3f, 18.2f / Mathf.Max(.1f, gameCamera.aspect));
        }

        private void RestoreCamera()
        {
            if (!arenaCameraActive) return;
            arenaCameraActive = false;
            if (gameCamera != null)
            {
                gameCamera.transform.position = previousCameraPosition;
                gameCamera.orthographicSize = previousCameraSize;
            }
            if (cameraFollow != null) cameraFollow.enabled = previousCameraFollowEnabled;
        }

        private void BuildWaitingRoomGuide()
        {
            // Dashed vertical lines at the waiting room boundaries so players
            // can see the area where everyone must gather.
            Color guideColor = new Color(1f, 0.72f, 0.18f, 0.55f);
            float dashWidth = 0.12f;
            float dashLength = 0.65f;
            float gapLength = 0.45f;
            float bottomY = FloorY;
            float topY = CeilingY;

            // Left boundary guide (at WaitingRoomLeftX)
            for (float y = bottomY; y < topY; y += dashLength + gapLength)
            {
                float endY = Mathf.Min(y + dashLength, topY);
                GameObject dash = new GameObject("WR Guide L");
                dash.transform.SetParent(transform, false);
                LineRenderer line = dash.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.SetPosition(0, new Vector3(WaitingRoomLeftX, y, 0f));
                line.SetPosition(1, new Vector3(WaitingRoomLeftX, endY, 0f));
                line.startWidth = dashWidth;
                line.endWidth = dashWidth;
                line.numCapVertices = 3;
                line.sharedMaterial = DoodleRuntimeAssets.LineMaterial;
                line.startColor = line.endColor = guideColor;
                line.sortingOrder = 5;
                waitingRoomGuides.Add(dash);
            }

            // Right boundary guide (at WaitingRoomRightX = room_divider position)
            for (float y = bottomY; y < topY; y += dashLength + gapLength)
            {
                float endY = Mathf.Min(y + dashLength, topY);
                GameObject dash = new GameObject("WR Guide R");
                dash.transform.SetParent(transform, false);
                LineRenderer line = dash.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.SetPosition(0, new Vector3(WaitingRoomRightX, y, 0f));
                line.SetPosition(1, new Vector3(WaitingRoomRightX, endY, 0f));
                line.startWidth = dashWidth;
                line.endWidth = dashWidth;
                line.numCapVertices = 3;
                line.sharedMaterial = DoodleRuntimeAssets.LineMaterial;
                line.startColor = line.endColor = guideColor;
                line.sortingOrder = 5;
                waitingRoomGuides.Add(dash);
            }

            // Arrow marker on the floor pointing into the waiting room
            GameObject arrow = new GameObject("WR Arrow");
            arrow.transform.SetParent(transform, false);
            LineRenderer arrowLine = arrow.AddComponent<LineRenderer>();
            arrowLine.useWorldSpace = true;
            arrowLine.positionCount = 5;
            float arrowX = (WaitingRoomLeftX + WaitingRoomRightX) * 0.5f;
            float arrowY = FloorY + 0.55f;
            arrowLine.SetPosition(0, new Vector3(arrowX - 1.5f, arrowY, 0f));
            arrowLine.SetPosition(1, new Vector3(arrowX + 0.5f, arrowY, 0f));
            arrowLine.SetPosition(2, new Vector3(arrowX, arrowY + 0.45f, 0f));
            arrowLine.SetPosition(3, new Vector3(arrowX + 0.5f, arrowY, 0f));
            arrowLine.SetPosition(4, new Vector3(arrowX, arrowY - 0.45f, 0f));
            arrowLine.startWidth = 0.14f;
            arrowLine.endWidth = 0.14f;
            arrowLine.numCapVertices = 3;
            arrowLine.numCornerVertices = 3;
            arrowLine.sharedMaterial = DoodleRuntimeAssets.LineMaterial;
            arrowLine.startColor = arrowLine.endColor = new Color(1f, 0.85f, 0.22f, 0.72f);
            arrowLine.sortingOrder = 5;
            waitingRoomGuides.Add(arrow);
        }

        private void RemoveWaitingRoomGuide()
        {
            for (int i = waitingRoomGuides.Count - 1; i >= 0; i--)
                if (waitingRoomGuides[i] != null) Destroy(waitingRoomGuides[i]);
            waitingRoomGuides.Clear();
        }

        private void RefreshMonitor()
        {
            if (monitorTitle == null) return;
            monitorTitle.text = LocalizationManager.T("boss_name");
            monitorHealth.text = LocalizationManager.Format("boss_health", health, MaximumHealth);
            float ratio = Mathf.Clamp01(health / (float)MaximumHealth);
            if (healthFill != null)
            {
                Vector3 scale = healthFill.localScale;
                scale.x = HealthBarWidth * ratio;
                healthFill.localScale = scale;
                Vector3 position = healthFill.localPosition;
                position.x = -HealthBarWidth * 0.5f + scale.x * 0.5f;
                healthFill.localPosition = position;
            }
            if (healthFillRenderer != null)
                healthFillRenderer.color = ratio > 0.5f ? DoodleMonitorVisuals.Cyan
                    : ratio > 0.1f ? DoodleMonitorVisuals.Amber : DoodleMonitorVisuals.Rose;
            if (monitorStatus != null) monitorStatus.text = string.Empty;
        }

        private static TextMesh CreateText(Transform parent, Vector3 position, float size, Color color, int order, TextAnchor anchor)
        {
            GameObject obj = new GameObject("Monitor Text");
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            TextMesh text = obj.AddComponent<TextMesh>();
            text.anchor = anchor;
            text.alignment = anchor == TextAnchor.MiddleLeft ? TextAlignment.Left : anchor == TextAnchor.MiddleRight ? TextAlignment.Right : TextAlignment.Center;
            text.fontSize = 72;
            text.characterSize = size;
            text.color = color;
            Font font = DoodleRuntimeAssets.HandwrittenFont;
            if (font != null) { text.font = font; obj.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            obj.GetComponent<MeshRenderer>().sortingOrder = order;
            return text;
        }

        private void BroadcastState(bool force = false)
        {
            if (!IsOnline || !HasAuthority || !force && Time.time < nextStateAt) return;
            nextStateAt = Time.time + 0.1f;
            Send(StateKind, new BossState
            {
                Sequence = ++stateSequence,
                Health = health,
                Phase = (int)phase,
                Position = bossRoot != null ? (Vector2)bossRoot.position : Vector2.zero,
                Facing = facing,
                Invulnerable = invulnerable,
                Charging = charging,
                ChargeImpactActive = chargeImpactActive,
                ChargeRemaining = chargeWarningRemaining,
                EliminatedIds = new List<string>(eliminatedIds).ToArray(),
                LastHitPoint = lastHitPoint,
                Orbs = CaptureOrbStates()
            });
        }

        private void SetRemoteBossTarget(Vector2 position)
        {
            float now = Time.unscaledTime;
            if (hasRemoteBossTarget)
            {
                float elapsed = Mathf.Max(0.001f, now - remoteBossTargetReceivedAt);
                Vector2 measured = (position - previousRemoteBossTarget) / elapsed;
                remoteBossVelocity = Vector2.Lerp(remoteBossVelocity, measured, 0.65f);
            }
            else remoteBossVelocity = Vector2.zero;
            previousRemoteBossTarget = position;
            remoteBossTarget = position;
            remoteBossTargetReceivedAt = now;
            hasRemoteBossTarget = true;
        }

        private void UpdateRemoteBossPresentation()
        {
            if (!hasRemoteBossTarget || bossRoot == null) return;
            float age = Mathf.Max(0f, Time.unscaledTime - remoteBossTargetReceivedAt);
            Vector2 predicted = remoteBossTarget
                + Vector2.ClampMagnitude(remoteBossVelocity, 19f) * Mathf.Min(age, 0.08f);
            Vector2 current = bossRoot.position;
            if (Vector2.Distance(current, predicted) > 5f) current = predicted;
            else current = Vector2.Lerp(current, predicted,
                1f - Mathf.Exp(-22f * Time.unscaledDeltaTime));
            bossRoot.position = new Vector3(current.x, current.y, bossRoot.position.z);
            if (bossBody != null) bossBody.position = current;

        }

        private OrbState[] CaptureOrbStates()
        {
            if (specialOrbs.Count == 0) return System.Array.Empty<OrbState>();
            OrbState[] states = new OrbState[specialOrbs.Count];
            int index = 0;
            foreach (var entry in specialOrbs)
                if (entry.Value != null) states[index++] = new OrbState(entry.Key, entry.Value);
            if (index != states.Length) System.Array.Resize(ref states, index);
            return states;
        }

        private void ApplyOrbStates(OrbState[] states)
        {
            if (specialOrbs.Count == 0 && states != null && states.Length > 0)
                GameSfx.PlayAt(SfxId.EnemyShoot, (Vector2)states[0].Position * 0.01f, 1.1f);
            staleOrbIds.Clear();
            staleOrbIds.AddRange(specialOrbs.Keys);
            if (states != null)
            {
                foreach (OrbState state in states)
                {
                    Vector2 position = (Vector2)state.Position * 0.01f;
                    Vector2 velocity = (Vector2)state.Velocity * 0.01f;
                    if (specialOrbs.TryGetValue(state.Id, out StageBossRicochetOrb orb) && orb != null)
                        orb.ApplySnapshot(position, velocity);
                    else
                        specialOrbs[state.Id] = StageBossRicochetOrb.Create(transform, position, velocity, null);
                    staleOrbIds.Remove(state.Id);
                }
            }
            foreach (int id in staleOrbIds)
            {
                if (specialOrbs[id] != null) Destroy(specialOrbs[id].gameObject);
                specialOrbs.Remove(id);
            }
        }

        private void HandleNetworkData(OnlineGimmickData message)
        {
            if (message == null || message.ObjectId != NetworkId) return;
            if (message.Kind == EliminateRequestKind && HasAuthority)
            {
                PlayerState request = JsonUtility.FromJson<PlayerState>(message.Json);
                if (request != null && !string.IsNullOrEmpty(request.PlayerId)
                    && request.PlayerId == message.PlayerId
                    && ResolvePlayer(request.PlayerId) != null
                    && !eliminatedIds.Contains(request.PlayerId))
                {
                    ApplyElimination(request.PlayerId);
                    BroadcastState(true);
                }
                return;
            }
            if (HasAuthority || !IsHost(message.PlayerId)) return;
            if (message.Kind == StateKind)
            {
                BossState state = JsonUtility.FromJson<BossState>(message.Json);
                if (state == null || state.Sequence <= lastStateSequence) return;
                int damage = health - state.Health;
                if (lastStateSequence > 0 && damage > 0) ShowDamage(state.LastHitPoint, damage);
                lastStateSequence = state.Sequence;
                health = state.Health;
                ApplyOrbStates(state.Orbs);
                Phase previousPhase = phase;
                phase = (Phase)state.Phase;
                if (phase == Phase.Defeated && previousPhase != Phase.Defeated) defeatStartedAt = Time.time;
                SetWaitingRoomGateState(phase != Phase.Waiting);
                if (previousPhase == Phase.Waiting && phase != Phase.Waiting)
                    RemoveWaitingRoomGuide();
                facing = state.Facing;
                invulnerable = state.Invulnerable;
                bool wasCharging = charging;
                bool wasChargeImpactActive = chargeImpactActive;
                charging = state.Charging;
                chargeImpactActive = state.ChargeImpactActive;
                chargeWarningRemaining = state.ChargeRemaining;
                if (!wasCharging && charging)
                {
                    CreateChargePlatforms();
                    GameSfx.PlayAt(SfxId.BossAttackWarning, bossRoot != null ? bossRoot.position : Vector3.zero, 1.15f);
                }
                else if (wasCharging && !charging) StartCoroutine(RemoveChargePlatforms());
                if (!wasChargeImpactActive && chargeImpactActive)
                    GameSfx.PlayAt(SfxId.BossDash, bossRoot != null ? bossRoot.position : Vector3.zero, 1.3f);
                if (previousPhase != Phase.Special && phase == Phase.Special)
                    GameSfx.PlayAt(SfxId.BombFuseStart, bossRoot != null ? bossRoot.position : Vector3.zero, 1.35f);
                if (state.EliminatedIds != null)
                    for (int i = 0; i < state.EliminatedIds.Length; i++) ApplyElimination(state.EliminatedIds[i]);
                SetRemoteBossTarget(state.Position);
                SetBossFacing();
                SetBossExpression(phase == Phase.Defeated ? 3 : phase == Phase.Special ? 2
                    : phase == Phase.Intro || charging && invulnerable ? 1 : 0);
                RefreshMonitor();
            }
            else if (message.Kind == AttackKind)
            {
                AttackState attack = JsonUtility.FromJson<AttackState>(message.Json);
                if (attack == null || attack.Sequence <= lastAttackSequence) return;
                lastAttackSequence = attack.Sequence;
                SpawnAttack(attack, false);
            }
        }

        private void Send<T>(string kind, T value)
        {
            if (!IsOnline || onlineManager == null) return;
            onlineManager.SendGimmickData(new OnlineGimmickData { ObjectId = NetworkId, Kind = kind, Json = JsonUtility.ToJson(value) });
        }

        private bool IsHost(string playerId)
        {
            if (onlineManager != null && onlineManager.IsHostPlayer(playerId)) return true;
            OnlinePlayerInfo[] players = onlineManager?.CurrentLobby?.Players;
            if (players == null) return false;
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && players[i].IsHost && players[i].PlayerId == playerId) return true;
            return false;
        }
    }

    public sealed class StageBossHitbox : MonoBehaviour
    {
        private StageBossBattleController owner;
        public void Configure(StageBossBattleController value) => owner = value;
        public bool HitByBullet(Vector2 point) => owner != null && owner.TryHitByBullet(point);
        private void OnCollisionEnter2D(Collision2D collision)
        {
            PlayerController2D player = collision.collider != null ? collision.collider.GetComponentInParent<PlayerController2D>() : null;
            if (player == null && collision.otherCollider != null) player = collision.otherCollider.GetComponentInParent<PlayerController2D>();
            owner?.HandleBossContact(player);
        }
        private void OnCollisionStay2D(Collision2D collision)
        {
            PlayerController2D player = collision.collider != null ? collision.collider.GetComponentInParent<PlayerController2D>() : null;
            if (player == null && collision.otherCollider != null) player = collision.otherCollider.GetComponentInParent<PlayerController2D>();
            owner?.HandleBossContact(player);
        }
    }

    public sealed class StageBossBomber : MonoBehaviour
    {
        private StageBossBattleController owner;
        private Rigidbody2D body;
        private SpriteRenderer shell;
        private Transform propeller;
        private float direction;
        private float baseY;
        private float phase;
        private float speed;
        private float dropInterval;
        private float nextDropAt;
        private int level;
        private int health = 3;
        private bool defeated;

        public string BomberId { get; private set; }

        public static StageBossBomber Create(
            Transform parent,
            StageBossBattleController owner,
            string id,
            Vector2 position,
            float initialDirection,
            int level)
        {
            GameObject root = new GameObject(id);
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            Rigidbody2D body = root.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            CapsuleCollider2D collider = root.AddComponent<CapsuleCollider2D>();
            collider.size = new Vector2(1.65f, 1.25f);
            collider.direction = CapsuleDirection2D.Horizontal;

            GameObject balloon = StageGun.CreateSprite(root.transform, "Bomber Balloon", new Vector2(0f, 0.18f),
                new Vector2(1.65f, 1.05f), level >= 2 ? new Color(0.86f, 0.2f, 0.24f, 1f) : new Color(0.93f, 0.52f, 0.12f, 1f), 43);
            StageGun.AddLine(root.transform, "Bomber Outline", new[]
            {
                new Vector2(-0.82f, 0.18f), new Vector2(-0.62f, 0.65f), new Vector2(0f, 0.78f),
                new Vector2(0.62f, 0.65f), new Vector2(0.82f, 0.18f), new Vector2(0.6f, -0.35f),
                new Vector2(0f, -0.48f), new Vector2(-0.6f, -0.35f), new Vector2(-0.82f, 0.18f)
            }, 0.1f, new Color(0.2f, 0.04f, 0.05f, 1f), 46);
            StageGun.CreateSprite(root.transform, "Bomber Eye Left", new Vector2(-0.32f, 0.28f),
                new Vector2(0.18f, 0.22f), Color.white, 47);
            StageGun.CreateSprite(root.transform, "Bomber Eye Right", new Vector2(0.32f, 0.28f),
                new Vector2(0.18f, 0.22f), Color.white, 47);
            StageGun.AddLine(root.transform, "Bomber Angry Face", new[]
            {
                new Vector2(-0.48f, 0.52f), new Vector2(-0.18f, 0.38f),
                new Vector2(0.18f, 0.38f), new Vector2(0.48f, 0.52f),
                new Vector2(-0.35f, -0.05f), new Vector2(0f, -0.22f), new Vector2(0.35f, -0.05f)
            }, 0.075f, new Color(0.15f, 0.02f, 0.03f, 1f), 48);
            StageGun.CreateSprite(root.transform, "Bomb Mark", new Vector2(0f, -0.48f),
                new Vector2(0.42f, 0.42f), new Color(0.08f, 0.1f, 0.14f, 1f), 47);
            StageGun.AddLine(root.transform, "Bomb Fuse Mark", new[] { new Vector2(0.1f, -0.29f), new Vector2(0.26f, -0.08f) },
                0.055f, new Color(1f, 0.75f, 0.08f, 1f), 48);
            GameObject rotor = new GameObject("Bomber Propeller");
            rotor.transform.SetParent(root.transform, false);
            rotor.transform.localPosition = new Vector3(0f, 0.82f, 0f);
            StageGun.AddLine(rotor.transform, "Rotor", new[] { new Vector2(-0.8f, 0f), new Vector2(0.8f, 0f) },
                0.09f, new Color(0.12f, 0.2f, 0.28f, 1f), 48);

            SpriteRenderer messyBomber = NicoDrawBossArt.Apply(
                root.transform, "enemy-bomber", new Vector2(1.85f, 1.5f), 47);

            StageBossBomber bomber = root.AddComponent<StageBossBomber>();
            bomber.owner = owner;
            bomber.BomberId = id;
            bomber.body = body;
            bomber.shell = messyBomber != null ? messyBomber : balloon.GetComponent<SpriteRenderer>();
            bomber.propeller = rotor.transform;
            bomber.direction = Mathf.Abs(initialDirection) > 0.1f ? Mathf.Sign(initialDirection) : -1f;
            bomber.baseY = position.y;
            bomber.phase = Mathf.Abs(id.GetHashCode() % 1000) * 0.01f;
            bomber.level = Mathf.Max(1, level);
            bomber.speed = level >= 2 ? 3.8f : 2.8f;
            bomber.dropInterval = level >= 2 ? 2.05f : 3.15f;
            bomber.nextDropAt = Time.time + (level >= 2 ? 1.1f : 1.7f);
            return bomber;
        }

        private void Update()
        {
            if (defeated || body == null) return;
            float x = body.position.x + direction * speed * Time.deltaTime;
            if (x <= 1.2f) { x = 1.2f; direction = 1f; }
            else if (x >= 22.3f) { x = 22.3f; direction = -1f; }
            float y = baseY + Mathf.Sin(Time.time * 1.65f + phase) * 0.7f;
            body.position = new Vector2(x, y);
            transform.position = body.position;
            if (propeller != null)
                propeller.localRotation = Quaternion.Euler(0f, 0f, Time.time * (level >= 2 ? 900f : 680f));
            if (owner != null && owner.CanDriveBomberAttacks && Time.time >= nextDropAt)
            {
                nextDropAt = Time.time + dropInterval;
                owner.DropBombFromBomber(this, level);
                GameSfx.PlayAt(SfxId.BombFuseStart, transform.position, 0.62f);
            }
        }

        public void HitByBullet(Vector2 point) => owner?.HitBomber(this, point);

        public bool ApplyBulletHit(Vector2 point)
        {
            if (defeated) return false;
            health--;
            StageBossImpactFlash.Create(transform.parent, point, new Color(1f, 0.86f, 0.2f, 1f));
            GameSfx.PlayAt(SfxId.EnemyShellBounce, point, 0.7f);
            if (shell != null) StartCoroutine(Flash());
            return health <= 0;
        }

        public void ApplyDefeat()
        {
            if (defeated) return;
            defeated = true;
            GameSfx.PlayAt(SfxId.EnemyDefeat, transform.position, 1f);
            StageBossImpactFlash.Create(transform.parent, transform.position, new Color(1f, 0.35f, 0.12f, 1f));
            Destroy(gameObject);
        }

        private IEnumerator Flash()
        {
            if (shell == null) yield break;
            Color original = shell.color;
            shell.color = Color.white;
            yield return new WaitForSeconds(0.07f);
            if (shell != null) shell.color = original;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            PlayerController2D player = collision.collider != null ? collision.collider.GetComponentInParent<PlayerController2D>() : null;
            if (player == null && collision.otherCollider != null)
                player = collision.otherCollider.GetComponentInParent<PlayerController2D>();
            if (player == null) return;
            if (player.IsTurtleShelled)
            {
                direction = Mathf.Sign(transform.position.x - player.transform.position.x);
                if (Mathf.Abs(direction) < 0.1f) direction = -1f;
                GameSfx.PlayAt(SfxId.EnemyShellBounce, transform.position, 0.75f);
            }
            else Object.FindFirstObjectByType<StageManager>()?.RespawnFromHazard(player);
        }
    }

    public sealed class StageBossBeam : MonoBehaviour
    {
        private LineRenderer line;
        private LineRenderer glow;
        private Transform flare;
        private Vector2 origin;
        private Vector2 direction;
        private float fireAt;
        private float endAt;
        private bool fired;
        private readonly HashSet<PlayerController2D> hit = new HashSet<PlayerController2D>();
        internal bool StoppedByShell { get; private set; }
        internal Vector2 Origin => origin;
        internal float DirectionX => direction.x;

        public static StageBossBeam Create(Transform parent, Vector2 origin, Vector2 direction, float warning)
        {
            GameObject root = new GameObject("Boss Beam");
            root.transform.SetParent(parent, false);
            StageTransientObject.Register(root);
            StageBossBeam beam = root.AddComponent<StageBossBeam>();
            GameSfx.PlayAt(SfxId.BossBeamCharge, origin, 0.9f);
            beam.origin = origin;
            beam.direction = direction.sqrMagnitude > 0.01f ? direction.normalized : Vector2.left;
            beam.fireAt = Time.time + warning;
            beam.endAt = beam.fireAt + 0.42f;
            beam.glow = CreateStroke(root.transform, "Beam glow", 47);
            beam.line = CreateStroke(root.transform, "Beam core", 48);
            GameObject flare = StageGun.CreateSprite(root.transform, "Firing spark", origin,
                Vector2.one, new Color(1f, 0.45f, 0.12f, 0.8f), 49);
            flare.GetComponent<SpriteRenderer>().sprite = DoodleRuntimeAssets.CircleSprite;
            beam.flare = flare.transform;
            return beam;
        }

        private static LineRenderer CreateStroke(Transform parent, string name, int order)
        {
            GameObject layer = new GameObject(name);
            layer.transform.SetParent(parent, false);
            LineRenderer stroke = layer.AddComponent<LineRenderer>();
            stroke.useWorldSpace = true;
            stroke.positionCount = 2;
            stroke.numCapVertices = 5;
            stroke.sharedMaterial = DoodleRuntimeAssets.LineMaterial;
            stroke.sortingOrder = order;
            return stroke;
        }

        private void Update()
        {
            if (Time.time >= endAt) { Destroy(gameObject); return; }
            bool active = Time.time >= fireAt;
            if (active && !fired) { fired = true; GameSfx.PlayAt(SfxId.BeamFire, origin, 1.1f); }
            float distance = ResolveDistance(active);
            Vector2 tip = origin + direction * distance;
            float pulse = 0.5f + Mathf.Sin(Time.time * 24f) * 0.5f;
            float envelope = active ? Mathf.Clamp01((endAt - Time.time) / 0.25f) : 1f;
            SetStroke(glow, tip, active ? 0.85f * envelope : 0.16f,
                new Color(1f, 0.14f, 0.21f, active ? 0.45f * envelope : 0.20f));
            SetStroke(line, tip, active ? 0.33f * envelope : 0.065f,
                active ? new Color(1f, 0.8f, 0.55f, envelope) : new Color(0.91f, 0.28f, 0.12f, 0.55f + pulse * 0.35f));
            flare.localScale = Vector3.one * (active ? 0.86f * envelope : 0.18f + pulse * 0.26f);
        }

        private void SetStroke(LineRenderer stroke, Vector2 tip, float width, Color color)
        {
            stroke.SetPosition(0, origin);
            stroke.SetPosition(1, tip);
            stroke.startWidth = stroke.endWidth = width;
            stroke.startColor = stroke.endColor = color;
        }

        private float ResolveDistance(bool damage)
        {
            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, direction, 40f);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            float stop = 40f;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D collider = hits[i].collider;
                if (collider == null || collider.isTrigger || collider.GetComponentInParent<StageBossHitbox>() != null) continue;
                PlayerController2D player = collider.GetComponentInParent<PlayerController2D>();
                if (player != null)
                {
                    if (player.IsTurtleShelled)
                    {
                        if (damage) StoppedByShell = true;
                        stop = hits[i].distance;
                        break;
                    }
                    if (damage && hit.Add(player))
                    {
                        StageManager manager = Object.FindFirstObjectByType<StageManager>();
#if NICO_DRAW_AI_TEST
                        if (manager != null && manager.IsLocallyControlledPlayer(player))
                        {
                            foreach (PlayerController2D candidate in Object.FindObjectsByType<PlayerController2D>(FindObjectsSortMode.None))
                            {
                                if (candidate.CurrentSpecies != DrawManager.Species.Turtle) continue;
                                float shellTop = float.NegativeInfinity;
                                foreach (Collider2D shape in candidate.GetComponentsInChildren<Collider2D>())
                                    if (shape.enabled && !shape.isTrigger) shellTop = Mathf.Max(shellTop, shape.bounds.max.y);
                                Debug.Log($"[4-3 BEAM] y={origin.y:F2}, victim={player.transform.position.x:F2}, turtle={candidate.transform.position.x:F2}, shell={candidate.IsTurtleShelled}, top={shellTop:F2}");
                            }
                        }
#endif
                        manager?.RespawnFromHazard(player);
                    }
                    continue;
                }
                stop = hits[i].distance;
                break;
            }
            return stop;
        }
    }

    public sealed class StageBossRicochetOrb : MonoBehaviour
    {
        private static PhysicsMaterial2D bounceMaterial;
        private StageBossBattleController owner;
        private Rigidbody2D body;
        private float speed;
        private Vector2 target;
        private Vector2 remoteVelocity;
        private float receivedAt;

        internal Vector2 Velocity => body != null ? body.linearVelocity : remoteVelocity;
        internal CircleCollider2D Shape { get; private set; }

        public static StageBossRicochetOrb Create(Transform parent, Vector2 position, Vector2 velocity,
            StageBossBattleController owner)
        {
            GameObject root = new GameObject("Boss Ricochet Orb");
            root.transform.SetParent(parent, false);
            StageTransientObject.Register(root);
            root.transform.position = position;
            StageBossRicochetOrb orb = root.AddComponent<StageBossRicochetOrb>();
            orb.owner = owner;
            if (owner != null)
            {
                orb.body = root.AddComponent<Rigidbody2D>();
                orb.body.gravityScale = 0f;
                orb.body.mass = 20f;
                orb.body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                orb.Shape = root.AddComponent<CircleCollider2D>();
                orb.Shape.radius = 0.38f;
                if (bounceMaterial == null)
                    bounceMaterial = new PhysicsMaterial2D("Boss Orb Bounce") { bounciness = 1f, friction = 0f };
                orb.Shape.sharedMaterial = bounceMaterial;
                orb.speed = velocity.magnitude;
                orb.body.linearVelocity = velocity;
            }
            else orb.ApplySnapshot(position, velocity);

            StageGun.CreateSprite(root.transform, "Orb Ink", Vector2.zero, Vector2.one * 0.84f,
                new Color(0.92f, 0.18f, 0.62f), 49).GetComponent<SpriteRenderer>().sprite = DoodleRuntimeAssets.CircleSprite;
            StageGun.AddLine(root.transform, "Orb outline", CirclePoints(21, 0.43f), 0.09f, new Color(0.34f, 0.06f, 0.39f), 50);
            StageGun.AddLine(root.transform, "Orb shine", new[]
            {
                new Vector2(-0.30f, 0.06f), new Vector2(-0.24f, 0.18f), new Vector2(-0.11f, 0.26f), new Vector2(0.01f, 0.29f)
            }, 0.085f, new Color(1f, 0.79f, 0.72f), 50);
            TrailRenderer trail = root.AddComponent<TrailRenderer>();
            trail.sharedMaterial = DoodleRuntimeAssets.LineMaterial;
            trail.sortingOrder = 46;
            trail.startWidth = 0.33f;
            trail.endWidth = 0f;
            trail.startColor = new Color(0.87f, 0.15f, 0.54f, 0.65f);
            trail.endColor = new Color(0.87f, 0.15f, 0.54f, 0f);
            trail.time = 0.17f;
            trail.minVertexDistance = 0.08f;
            return orb;
        }

        internal void ApplySnapshot(Vector2 position, Vector2 velocity)
        {
            target = position;
            remoteVelocity = velocity;
            receivedAt = Time.unscaledTime;
            if (Vector2.Distance(transform.position, target) > 2f) transform.position = target;
        }

        private void Update()
        {
            if (owner != null) return;
            float elapsed = Mathf.Min(Time.unscaledTime - receivedAt, 0.065f);
            transform.position = Vector2.Lerp(transform.position, target + remoteVelocity * elapsed,
                1f - Mathf.Exp(-26f * Time.unscaledDeltaTime));
        }

        private void FixedUpdate()
        {
            if (body == null) return;
            if (body.linearVelocity.sqrMagnitude < 0.1f) body.linearVelocity = Vector2.left * speed;
            else body.linearVelocity = body.linearVelocity.normalized * speed;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            PlayerController2D player = collision.collider.GetComponentInParent<PlayerController2D>();
            if (player == null || owner == null) return;
            if (player.IsTurtleShelled)
            {
                Vector2 away = ((Vector2)transform.position - (Vector2)player.transform.position).normalized;
                if (away.sqrMagnitude > 0.01f) body.linearVelocity = away * speed;
                GameSfx.PlayAt(SfxId.EnemyShellBounce, transform.position, 0.85f);
            }
            else owner.RequestElimination(player);
        }

        private static Vector2[] CirclePoints(int count, float radius)
        {
            Vector2[] points = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                float angle = i / (float)(count - 1) * Mathf.PI * 2f;
                float roughness = 1f + 0.06f * Mathf.Sin(angle * 5f);
                points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (radius * roughness);
            }
            return points;
        }
    }

    public sealed class StageBossImpactFlash : MonoBehaviour
    {
        private float born;
        private TextMesh damageLabel;
        private Transform star;
        public static void Create(Transform parent, Vector2 point, Color color, int damage = 0)
        {
            GameObject root = new GameObject("Boss Impact");
            root.transform.SetParent(parent, false);
            StageTransientObject.Register(root);
            root.transform.position = point;
            GameObject star = new GameObject("Impact Star");
            star.transform.SetParent(root.transform, false);
            float scale = damage > 0 ? 1.4f : 1f;
            StageGun.AddLine(star.transform, "Impact strokes", new[]
            {
                new Vector2(-0.55f, 0f), new Vector2(0.55f, 0f), Vector2.zero,
                new Vector2(0f, -0.55f), new Vector2(0f, 0.55f), Vector2.zero,
                new Vector2(-0.4f, -0.4f), new Vector2(0.4f, 0.4f), Vector2.zero,
                new Vector2(-0.4f, 0.4f), new Vector2(0.4f, -0.4f)
            }, 0.09f * scale, color, 55);
            StageBossImpactFlash effect = root.AddComponent<StageBossImpactFlash>();
            effect.born = Time.time;
            effect.star = star.transform;
            if (damage > 0)
            {
                GameObject label = new GameObject("Damage");
                label.transform.SetParent(root.transform, false);
                effect.damageLabel = label.AddComponent<TextMesh>();
                effect.damageLabel.text = "-" + damage;
                effect.damageLabel.anchor = TextAnchor.MiddleCenter;
                effect.damageLabel.fontSize = 72;
                effect.damageLabel.characterSize = 0.14f;
                effect.damageLabel.fontStyle = FontStyle.Bold;
                Font font = DoodleRuntimeAssets.HandwrittenFont;
                MeshRenderer renderer = label.GetComponent<MeshRenderer>();
                if (font != null)
                {
                    effect.damageLabel.font = font;
                    renderer.sharedMaterial = font.material;
                }
                renderer.sortingOrder = 56;
                effect.damageLabel.color = new Color(0.62f, 0.10f, 0.035f);
            }
        }
        private void Update()
        {
            float t = (Time.time - born) / 0.28f;
            star.localScale = Vector3.one * Mathf.Lerp(0.55f, 2.4f, t);
            star.gameObject.SetActive(t < 1f);
            if (damageLabel == null)
            {
                if (t >= 1f) Destroy(gameObject);
                return;
            }
            damageLabel.transform.localPosition = Vector3.up * (0.6f + t * 0.45f);
            Color color = damageLabel.color;
            color.a = 1f - Mathf.InverseLerp(1.3f, 2.3f, t);
            damageLabel.color = color;
            if (t >= 2.3f) Destroy(gameObject);
        }
    }
}

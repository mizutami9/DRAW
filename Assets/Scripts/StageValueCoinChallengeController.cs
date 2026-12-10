using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public interface IStageValueCrateOwner
    {
        void RequestBreak(StageValueCrate crate, Vector2 hitPoint);
    }

    [DisallowMultipleComponent]
    public sealed class StageValueCoinChallengeController : MonoBehaviour, IStageValueCrateOwner
    {
        private const string StageId = "12-1";
        private const string BreakKind = "value_crate_break";
        private const string BreakRequestKind = "value_crate_break_request";
        private readonly Dictionary<string, float> pendingBreakRequests = new Dictionary<string, float>();
        private const string CollectRequestKind = "value_coin_collect_request";
        private const string CollectKind = "value_coin_collect";
        private const string SnapshotKind = "value_coin_snapshot";
        private const int TargetValue = 100;
        private const int CrateColumns = 24;
        private const int CrateRows = 7;
        private const int BaseCrateCount = CrateColumns * CrateRows;

        [System.Serializable]
        private sealed class ItemMessage
        {
            public string Id;
            public string CollectorId;
            public int Value;
            public int Total;
            public Vector2 Position;
            public string Collector;
        }

        [System.Serializable]
        private sealed class ChallengeSnapshot
        {
            public int Sequence;
            public int Total;
            public float Remaining;
            public int Phase;
            public string[] Broken;
            public Vector2[] BrokenPositions;
            public string[] Collected;
        }

        private readonly Dictionary<string, StageValueCrate> crates = new Dictionary<string, StageValueCrate>();
        private readonly Dictionary<string, int> crateValues = new Dictionary<string, int>();
        private readonly Dictionary<string, StageValueCoin> coins = new Dictionary<string, StageValueCoin>();
        private readonly Dictionary<string, Vector2> brokenPositions = new Dictionary<string, Vector2>();
        private StageCoinMotionSync coinSync;
        private readonly HashSet<string> brokenIds = new HashSet<string>();
        private readonly HashSet<string> collectedIds = new HashSet<string>();
        private readonly List<TextMesh> amountTexts = new List<TextMesh>();
        private readonly List<TextMesh> timeTexts = new List<TextMesh>();
        private readonly List<TextMesh> stateTexts = new List<TextMesh>();
        private StageManager stageManager;
        private OnlineManager onlineManager;
        private UIManager uiManager;
        private StageObjectFactory factory;
        private StageGimmickSyncManager syncManager;
        private StageBombDropper bombLauncher;
        private StageMissileLauncher missileLauncher;
        private StageOscillatingAim bombAim;
        private StageOscillatingAim missileAim;
        private float remaining = 60f;
        private float configuredTimeLimit = 60f;
        private float retryAt;
        private float nextSnapshotAt;
        private int total;
        private int phase;
        private int sequence;
        private int appliedSequence = -1;
        private float startCountdownRemaining = 3f;
        private float startFlashUntil;
        private bool startCountdownActive;

        public bool HasAuthority => stageManager == null || !stageManager.IsOnlineStageActive || stageManager.IsOnlineStageHost;
        internal int CollectedValue => total;
        internal int RequiredValue => TargetValue;
        internal int BrokenCrateCount => brokenIds.Count;

        private void Awake()
        {
            stageManager = Object.FindFirstObjectByType<StageManager>();
            onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            uiManager = Object.FindFirstObjectByType<UIManager>();
            factory = Object.FindFirstObjectByType<StageObjectFactory>();
            syncManager = GetComponent<StageGimmickSyncManager>();
        }

        private void OnEnable()
        {
            if (onlineManager == null) onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            if (onlineManager != null) onlineManager.GimmickDataReceived += HandleNetworkData;
        }

        private void OnDisable()
        {
            if (onlineManager != null) onlineManager.GimmickDataReceived -= HandleNetworkData;
            SetLocalPlayerControls(true);
            uiManager?.SetChallengeCountdown(false, string.Empty);
        }

        private void Start()
        {
            RuntimeStageEditor editor = Object.FindFirstObjectByType<RuntimeStageEditor>();
            if (editor != null && editor.IsEditing)
            {
                enabled = false;
                return;
            }

            remaining = ResolveTimeLimit();
            configuredTimeLimit = remaining;
            BuildCrateField();
            ConfigureLaunchers();
            CreateMonitors();
            BeginStartCountdown();
            RefreshMonitors();
            if (HasAuthority) BroadcastSnapshot(true);
        }

        private void Update()
        {
            if (stageManager == null || stageManager.CurrentStageId != StageId) return;
            RefreshLauncherAimClock();
            if (UpdateStartCountdown()) return;
            if (!HasAuthority) return;
            if (phase == 0)
            {
                if (!LocalMultiplayerDebugMode.NoTimeLimit)
                    remaining = Mathf.Max(0f, remaining - Time.deltaTime);
                if (!LocalMultiplayerDebugMode.NoTimeLimit && remaining <= 0f)
                {
                    phase = 1;
                    retryAt = Time.time + 5f;
                    BroadcastSnapshot(true);
                }
                else
                {
                    BroadcastSnapshot(false);
                }
                RefreshMonitors();
            }
            else if (phase == 1 && Time.time >= retryAt)
            {
                stageManager.Retry();
            }
        }

        public void RequestBreak(StageValueCrate crate, Vector2 hitPoint)
        {
            if (crate == null || phase != 0 || !HasAuthority) return;
            ApplyBreak(crate.CrateId, crate.Value, hitPoint, true);
        }

        internal void RequestBreakFromPlayer(StageValueCrate crate, Vector2 point, PlayerController2D attacker)
        {
            if (crate == null || crate.IsBroken || phase != 0) return;
            if (HasAuthority) { RequestBreak(crate, point); return; }
            if (attacker == null || stageManager.GetLocalPlayerIndex(attacker) < 0) return;
            if (pendingBreakRequests.TryGetValue(crate.CrateId, out float until) && Time.unscaledTime < until) return;
            pendingBreakRequests[crate.CrateId] = Time.unscaledTime + 0.25f;
            onlineManager?.SendGimmickData(new OnlineGimmickData {
                ObjectId = crate.CrateId, Kind = BreakRequestKind,
                Json = JsonUtility.ToJson(new ItemMessage { Id = crate.CrateId,
                    CollectorId = stageManager.GetOnlinePlayerId(attacker), Position = point }) });
        }

        private bool CanPlayerBreakCrate(string id, string crateId)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(crateId)) return false;
            PlayerController2D attacker = stageManager.GetOnlinePlayerController(id);
            if (attacker == null || stageManager.IsPlayerEliminated(attacker) || stageManager.IsPlayerRespawning(attacker)
                || !crates.TryGetValue(crateId, out StageValueCrate crate) || crate == null || crate.IsBroken) return false;
            if (attacker.CurrentSpecies != DrawManager.Species.Cat && attacker.CurrentSpecies != DrawManager.Species.Slime) return false;
            foreach (Collider2D source in attacker.GetComponentsInChildren<Collider2D>())
                foreach (Collider2D target in crate.GetComponentsInChildren<Collider2D>())
                    if (source.enabled && target.enabled && !source.isTrigger && !target.isTrigger
                        && source.Distance(target).distance <= 6f) return true;
            return false;
        }

        public void RequestCollect(string coinId, PlayerController2D collector)
        {
            if (string.IsNullOrEmpty(coinId) || phase != 0) return;
            if (!HasAuthority)
            {
                if (stageManager.GetLocalPlayerIndex(collector) < 0) return;
                onlineManager?.SendGimmickData(new OnlineGimmickData
                {
                    ObjectId = coinId,
                    Kind = CollectRequestKind,
                    Json = JsonUtility.ToJson(new ItemMessage
                    {
                        Id = coinId,
                        CollectorId = stageManager.GetOnlinePlayerId(collector)
                    })
                });
                return;
            }
            ApplyCollect(coinId, true, collector);
        }

        public static void BreakCratesInRadius(Vector2 center, float radius)
        {
            StageValueCrate[] candidates = Object.FindObjectsByType<StageValueCrate>(FindObjectsSortMode.None);
            float radiusSquared = radius * radius;
            for (int i = 0; i < candidates.Length; i++)
            {
                StageValueCrate crate = candidates[i];
                if (crate == null || crate.IsBroken) continue;
                Collider2D collider = crate.GetComponentInChildren<Collider2D>();
                Vector2 closest = collider != null ? collider.ClosestPoint(center) : (Vector2)crate.transform.position;
                if ((closest - center).sqrMagnitude <= radiusSquared) crate.Hit(closest);
            }
        }

        private void BuildCrateField()
        {
            if (factory == null) return;
            int playerCount = ResolvePlayerCount();
            int crateCount = Mathf.Max(BaseCrateCount,
                Mathf.RoundToInt(BaseCrateCount * Mathf.Pow(1.3f, playerCount - 1)));
            List<int> values = BuildGuaranteedValues(crateCount);
            Dictionary<string, GameObject> authoredCrates = new Dictionary<string, GameObject>();
            StageEditorObject[] authoredObjects = Object.FindObjectsByType<StageEditorObject>(FindObjectsSortMode.None);
            for (int i = 0; i < authoredObjects.Length; i++)
            {
                StageEditorObject marker = authoredObjects[i];
                if (marker != null && !string.IsNullOrEmpty(marker.objectId)
                    && marker.objectId.StartsWith(StageId + "_crate_", System.StringComparison.Ordinal))
                {
                    authoredCrates[marker.objectId] = marker.gameObject;
                }
            }
            StageObjectType[] shapes =
            {
                StageObjectType.WoodBox,
                StageObjectType.TriangleBox,
                StageObjectType.Ball,
                StageObjectType.Barrel,
                StageObjectType.RubberBox
            };
            const float spacingX = 1.78f;
            const float spacingY = 1.72f;
            float startX = -(CrateColumns - 1) * spacingX * 0.5f;
            float startY = -10.65f;
            for (int index = 0; index < crateCount; index++)
            {
                int layoutColumns = playerCount > 1 ? 30 : CrateColumns;
                int row = index / layoutColumns;
                int column = index % layoutColumns;
                Vector2 position;
                float size;
                if (playerCount > 1)
                {
                    int layoutRows = Mathf.CeilToInt(crateCount / (float)layoutColumns);
                    float compactSpacingX = 1.5f;
                    float compactSpacingY = layoutRows > 1 ? Mathf.Min(1.45f, 10.8f / (layoutRows - 1f)) : 1.45f;
                    position = new Vector2(
                        -(layoutColumns - 1) * compactSpacingX * 0.5f + column * compactSpacingX,
                        startY + row * compactSpacingY);
                    size = Mathf.Clamp(compactSpacingY * 0.82f, 0.72f, 1.24f);
                }
                else if (index < BaseCrateCount)
                {
                    position = new Vector2(startX + column * spacingX, startY + row * spacingY);
                    size = 1.5f + ((index * 13) % 4) * 0.06f;
                }
                else
                {
                    int extraIndex = index - BaseCrateCount;
                    const int extraColumns = 30;
                    const float extraSpacingX = 1.54f;
                    const float extraSpacingY = 1.48f;
                    int extraRow = extraIndex / extraColumns;
                    int extraColumn = extraIndex % extraColumns;
                    position = new Vector2(
                        -(extraColumns - 1) * extraSpacingX * 0.5f + extraColumn * extraSpacingX,
                        1.05f + extraRow * extraSpacingY);
                    size = 1.18f + ((index * 13) % 3) * 0.05f;
                }

                string id = StageId + "_crate_" + index.ToString("D3");
                StageObjectType shape = shapes[(index * 7 + row) % shapes.Length];
                StageObjectData data = StageObjectFactory.CreateDefaultData(shape, position);
                data.objectId = id;
                data.size = new Vector2(size, size);
                data.rotation = shape == StageObjectType.TriangleBox && (index & 1) == 1 ? 180f : 0f;
                GameObject crateObject = authoredCrates.TryGetValue(id, out GameObject authored)
                    ? authored
                    : factory.Create(data, transform);
                if (crateObject == null) continue;
                if (playerCount > 1)
                {
                    crateObject.transform.position = position;
                    crateObject.transform.localScale = new Vector3(size, size, 1f);
                }
                Rigidbody2D body = crateObject.GetComponent<Rigidbody2D>();
                if (body != null)
                {
                    body.bodyType = RigidbodyType2D.Dynamic;
                    body.gravityScale = 1f;
                    body.mass = Mathf.Max(1.4f, size * size);
                    body.collisionDetectionMode = CollisionDetectionMode2D.Discrete;
                    body.sleepMode = RigidbodySleepMode2D.StartAwake;
                    body.WakeUp();
                }
                if (crateObject.GetComponent<CarryableObject>() == null)
                    crateObject.AddComponent<CarryableObject>();
                EnsureShootCollider(crateObject);
                StageValueCrate crate = crateObject.GetComponent<StageValueCrate>();
                if (crate == null) crate = crateObject.AddComponent<StageValueCrate>();
                crate.Configure(this, id, values[index]);
                crates[id] = crate;
                crateValues[id] = values[index];
                syncManager?.RegisterRuntimeObject(crateObject.transform);
            }
        }

        private static void EnsureShootCollider(GameObject crateObject)
        {
            if (crateObject == null) return;
            Collider2D[] colliders = crateObject.GetComponentsInChildren<Collider2D>(true);
            for (int i = 0; i < colliders.Length; i++)
                if (colliders[i] != null && colliders[i].enabled && !colliders[i].isTrigger) return;
            BoxCollider2D fallback = crateObject.AddComponent<BoxCollider2D>();
            fallback.size = Vector2.one;
            fallback.isTrigger = false;
        }

        private static List<int> BuildGuaranteedValues(int count)
        {
            List<int> values = new List<int>(count);
            for (int i = 0; i < count; i++) values.Add(0);
            int cursor = 0;
            float scale = count / (float)BaseCrateCount;
            for (int i = 0; i < Mathf.RoundToInt(4 * scale) && cursor < count; i++) values[cursor++] = 10;
            for (int i = 0; i < Mathf.RoundToInt(8 * scale) && cursor < count; i++) values[cursor++] = 5;
            for (int i = 0; i < Mathf.RoundToInt(10 * scale) && cursor < count; i++) values[cursor++] = 3;
            for (int i = 0; i < Mathf.RoundToInt(20 * scale) && cursor < count; i++) values[cursor++] = 1;
            uint shuffle = 0x12C01u;
            for (int i = values.Count - 1; i > 0; i--)
            {
                shuffle = shuffle * 1664525u + 1013904223u;
                int swap = (int)(shuffle % (uint)(i + 1));
                int temporary = values[i];
                values[i] = values[swap];
                values[swap] = temporary;
            }
            return values;
        }

        private void ConfigureLaunchers()
        {
            StageEditorObject[] objects = Object.FindObjectsByType<StageEditorObject>(FindObjectsSortMode.None);
            for (int i = 0; i < objects.Length; i++)
            {
                StageEditorObject marker = objects[i];
                if (marker == null) continue;
                if (marker.objectId == "12-1_bomb_launcher")
                {
                    bombAim = marker.GetComponent<StageOscillatingAim>();
                    if (bombAim == null) bombAim = marker.gameObject.AddComponent<StageOscillatingAim>();
                    // BombDropper launches along -transform.up. A 60 degree body
                    // angle therefore aims down-right at roughly -30 degrees.
                    bombAim.Configure(60f, 20f, 1.05f);
                    bombLauncher = marker.GetComponent<StageBombDropper>();
                    bombLauncher?.SetLinkedLaunchTuning(5f, 11.5f);
                }
                else if (marker.objectId == "12-1_missile_launcher")
                {
                    missileAim = marker.GetComponent<StageOscillatingAim>();
                    if (missileAim == null) missileAim = marker.gameObject.AddComponent<StageOscillatingAim>();
                    // Missiles launch along transform.right. Keep the full sweep
                    // down-left so the launcher never points at the ceiling.
                    missileAim.Configure(-150f, 20f, 1.18f);
                    missileLauncher = marker.GetComponent<StageMissileLauncher>();
                    missileLauncher?.SetLinkCooldown(5f);
                }
            }

            StageLauncherTrajectoryPreview preview = GetComponent<StageLauncherTrajectoryPreview>();
            if (preview == null) preview = gameObject.AddComponent<StageLauncherTrajectoryPreview>();
            preview.Configure(bombLauncher, missileLauncher, 28f, -13f, 13f);
        }

        private void RefreshLauncherAimClock()
        {
            float clock = startCountdownActive
                ? Mathf.Max(0f, 3f - startCountdownRemaining)
                : 3f + Mathf.Max(0f, configuredTimeLimit - remaining);
            bombAim?.ApplyExternalClock(clock);
            missileAim?.ApplyExternalClock(clock);
        }

        private int ResolvePlayerCount()
        {
            int reported = stageManager != null ? stageManager.GetInkBudgetPlayerCount() : 1;
            int spawned = Object.FindObjectsByType<PlayerController2D>(FindObjectsSortMode.None).Length;
            return Mathf.Clamp(Mathf.Max(reported, spawned), 1, 4);
        }

        private float ResolveTimeLimit()
        {
            int players = ResolvePlayerCount();
            return players >= 4 ? 30f : players == 3 ? 45f : 60f;
        }

        private void BeginStartCountdown()
        {
            startCountdownRemaining = 3f;
            startCountdownActive = true;
            SetLocalPlayerControls(false);
            uiManager?.SetChallengeCountdown(true, "3");
        }

        private bool UpdateStartCountdown()
        {
            if (startCountdownActive)
            {
                startCountdownRemaining = Mathf.Max(0f, startCountdownRemaining - Time.unscaledDeltaTime);
                if (startCountdownRemaining > 0f)
                {
                    uiManager?.SetChallengeCountdown(true, Mathf.CeilToInt(startCountdownRemaining).ToString());
                    RefreshMonitors();
                    return true;
                }

                startCountdownActive = false;
                startFlashUntil = Time.unscaledTime + 0.65f;
                SetLocalPlayerControls(true);
                uiManager?.SetChallengeCountdown(true, LocalizationManager.T("survival_start"));
                RefreshMonitors();
            }
            if (startFlashUntil > 0f && Time.unscaledTime >= startFlashUntil)
            {
                startFlashUntil = 0f;
                uiManager?.SetChallengeCountdown(false, string.Empty);
            }
            return false;
        }

        private void SetLocalPlayerControls(bool enabled)
        {
            if (stageManager == null) return;
            IReadOnlyList<PlayerController2D> localPlayers = stageManager.LocalPlayers;
            for (int i = 0; i < localPlayers.Count; i++)
                localPlayers[i]?.SetControlsEnabled(enabled && !stageManager.IsDrawingMode);
        }

        private void ApplyBreak(string crateId, int value, Vector2 hitPoint, bool broadcast)
        {
            if (string.IsNullOrEmpty(crateId) || !brokenIds.Add(crateId)) return;
            if (crateValues.TryGetValue(crateId, out int configuredValue)) value = configuredValue;
            Vector2 coinPosition = hitPoint;
            if (crates.TryGetValue(crateId, out StageValueCrate crate) && crate != null)
            {
                if (HasAuthority) coinPosition = crate.transform.position;
                crate.ApplyBroken(hitPoint);
            }
            brokenPositions[crateId] = coinPosition;
            if (value > 0 && !collectedIds.Contains(crateId + "_coin")) SpawnCoin(crateId + "_coin", value, coinPosition);
            if (broadcast && IsOnline())
            {
                onlineManager.SendGimmickData(new OnlineGimmickData
                {
                    ObjectId = crateId,
                    Kind = BreakKind,
                    Json = JsonUtility.ToJson(new ItemMessage { Id = crateId, Value = value, Position = coinPosition })
                });
            }
        }

        private void SpawnCoin(string coinId, int value, Vector2 position)
        {
            if (coins.ContainsKey(coinId)) return;
            StageValueCoin coin = StageValueCoin.Create(transform, this, coinId, value, position + Vector2.up * 0.18f);
            coins[coinId] = coin;
            if (coinSync == null) coinSync = gameObject.AddComponent<StageCoinMotionSync>();
            coinSync.Register(coinId, coin.transform);
        }

        private void ApplyCollect(string coinId, bool broadcast, PlayerController2D collector)
        {
            if (string.IsNullOrEmpty(coinId) || !collectedIds.Add(coinId)) return;
            if (!coins.TryGetValue(coinId, out StageValueCoin coin) || coin == null)
            {
                collectedIds.Remove(coinId);
                return;
            }
            int value = coin.Value;
            Vector2 pickupPosition = coin.transform.position;
            coin.ApplyCollected(true, collector != null ? collector.transform : null);
            coins.Remove(coinId);
            total += value;
            GameSfx.PlayCoinCollect(value, coin.transform.position, 0.82f);
            if (value >= 10) stageManager?.AwardStageAchievement(SteamAchievement.RAINBOW_COIN, collector);
            if (total >= TargetValue && phase == 0)
            {
                total = Mathf.Max(total, TargetValue);
                phase = 2;
                stageManager?.ClearStage();
            }
            RefreshMonitors();
            if (broadcast && IsOnline())
            {
                onlineManager.SendGimmickData(new OnlineGimmickData
                {
                    ObjectId = coinId,
                    Kind = CollectKind,
                    Json = JsonUtility.ToJson(new ItemMessage { Id = coinId, Value = value, Total = total, Position = pickupPosition,
                        Collector = collector != null ? stageManager.GetOnlinePlayerId(collector) : null })
                });
            }
            if (HasAuthority) BroadcastSnapshot(true);
        }

        private void CreateMonitors()
        {
            float[] positions = { -17.2f, 0f, 17.2f };
            for (int i = 0; i < positions.Length; i++) CreateMonitor(positions[i]);
            float[] sideHeights = { 4.7f, 0.4f, -4.4f, -9.1f };
            for (int i = 0; i < sideHeights.Length; i++)
            {
                CreateCompactMonitor(-23.7f, sideHeights[i]);
                CreateCompactMonitor(23.7f, sideHeights[i]);
            }
        }

        private void CreateMonitor(float x)
        {
            GameObject monitor = new GameObject("12-1 Value Monitor");
            monitor.transform.SetParent(transform, false);
            monitor.transform.localPosition = new Vector3(x, 10.45f, 0.35f);
            DoodleMonitorVisuals.Build(monitor.transform, new Vector2(10.2f, 2.35f), -32);
            TextMesh amount = StageEscortController.CreateText(monitor.transform, "Amount", new Vector3(0f, 0.4f, -0.03f), 54, 0.12f, new Color(0.78f, 0.39f, 0.06f), -26);
            TextMesh time = StageEscortController.CreateText(monitor.transform, "Time", new Vector3(-2.75f, -0.42f, -0.03f), 42, 0.09f, new Color(0.04f, 0.43f, 0.58f), -26);
            TextMesh state = StageEscortController.CreateText(monitor.transform, "State", new Vector3(1.65f, -0.42f, -0.03f), 36, 0.075f, new Color(0.1f, 0.28f, 0.5f), -26);
            amountTexts.Add(amount);
            timeTexts.Add(time);
            stateTexts.Add(state);
        }

        private void CreateCompactMonitor(float x, float y)
        {
            GameObject monitor = new GameObject("12-1 Side Value Monitor");
            monitor.transform.SetParent(transform, false);
            monitor.transform.localPosition = new Vector3(x, y, 0.35f);
            DoodleMonitorVisuals.Build(monitor.transform, new Vector2(4.2f, 1.65f), -32);
            TextMesh amount = StageEscortController.CreateText(monitor.transform, "Amount", new Vector3(0f, 0.28f, -0.03f), 40, 0.085f, new Color(0.78f, 0.39f, 0.06f), -26);
            TextMesh time = StageEscortController.CreateText(monitor.transform, "Time", new Vector3(0f, -0.34f, -0.03f), 34, 0.07f, new Color(0.04f, 0.43f, 0.58f), -26);
            amountTexts.Add(amount);
            timeTexts.Add(time);
        }

        private void RefreshMonitors()
        {
            uiManager?.SetChallengeHud(phase == 0, remaining, StageObjectType.CollectibleCoin, total, TargetValue, phase == 1);
            string amount = LocalizationManager.Format("value_coin_amount", total, TargetValue);
            string time = LocalizationManager.Format("value_coin_time", Mathf.CeilToInt(remaining));
            string state = startCountdownActive
                ? Mathf.CeilToInt(startCountdownRemaining).ToString()
                : LocalizationManager.T(phase == 1 ? "game_over" : phase == 2 ? "value_coin_clear" : "value_coin_hint");
            for (int i = 0; i < amountTexts.Count; i++) amountTexts[i].text = amount;
            for (int i = 0; i < timeTexts.Count; i++) timeTexts[i].text = time;
            for (int i = 0; i < stateTexts.Count; i++) stateTexts[i].text = state;
        }

        private void BroadcastSnapshot(bool immediate)
        {
            if (!HasAuthority || !IsOnline() || !immediate && Time.time < nextSnapshotAt) return;
            nextSnapshotAt = Time.time + 0.75f;
            string[] broken = new List<string>(brokenIds).ToArray();
            Vector2[] positions = new Vector2[broken.Length];
            for (int i = 0; i < broken.Length; i++) positions[i] = brokenPositions[broken[i]];
            ChallengeSnapshot snapshot = new ChallengeSnapshot
            {
                Sequence = ++sequence,
                Total = total,
                Remaining = remaining,
                Phase = phase,
                Broken = broken,
                BrokenPositions = positions,
                Collected = new List<string>(collectedIds).ToArray()
            };
            onlineManager.SendGimmickData(new OnlineGimmickData
            {
                ObjectId = StageId,
                Kind = SnapshotKind,
                Json = JsonUtility.ToJson(snapshot)
            });
        }

        private void HandleNetworkData(OnlineGimmickData message)
        {
            if (message == null || stageManager == null || stageManager.CurrentStageId != StageId) return;
            if (message.Kind == BreakRequestKind && HasAuthority)
            {
                ItemMessage request = JsonUtility.FromJson<ItemMessage>(message.Json);
                if (request == null || request.Id != message.ObjectId || phase != 0) return;
                string attacker = OnlinePlayerIdentity.ValidateOrPrimary(request.CollectorId, message.PlayerId);
                if (CanPlayerBreakCrate(attacker, request.Id))
                    ApplyBreak(request.Id, crates[request.Id].Value, crates[request.Id].transform.position, true);
                return;
            }
            if (message.Kind == CollectRequestKind && HasAuthority)
            {
                ItemMessage request = JsonUtility.FromJson<ItemMessage>(message.Json);
                if (request == null) return;
                string collectorId = OnlinePlayerIdentity.ValidateOrPrimary(request.CollectorId, message.PlayerId);
                if (CanPlayerCollect(collectorId, request.Id))
                    ApplyCollect(request.Id, true, stageManager.GetOnlinePlayerController(collectorId));
                return;
            }
            if (HasAuthority || onlineManager == null || !onlineManager.IsHostPlayer(message.PlayerId)) return;
            if (message.Kind == BreakKind)
            {
                ItemMessage item = JsonUtility.FromJson<ItemMessage>(message.Json);
                if (item != null) ApplyBreak(item.Id, item.Value, item.Position, false);
            }
            else if (message.Kind == CollectKind)
            {
                ItemMessage item = JsonUtility.FromJson<ItemMessage>(message.Json);
                if (item != null)
                {
                    if (coins.TryGetValue(item.Id, out StageValueCoin picked) && picked != null)
                    {
                        picked.transform.position = item.Position;
                        picked.SetCollector(stageManager.GetOnlinePlayerController(item.Collector)?.transform);
                    }
                    ApplyCollectRemote(item.Id, true);
                    total = item.Total;
                    RefreshMonitors();
                }
            }
            else if (message.Kind == SnapshotKind)
            {
                ApplySnapshot(JsonUtility.FromJson<ChallengeSnapshot>(message.Json));
            }
        }

        private void ApplyCollectRemote(string coinId, bool playFeedback)
        {
            if (!collectedIds.Add(coinId)) return;
            if (coins.TryGetValue(coinId, out StageValueCoin coin) && coin != null)
            {
                Vector3 soundPosition = coin.transform.position;
                coin.ApplyCollected(playFeedback);
                if (playFeedback) GameSfx.PlayCoinCollect(coin.Value, soundPosition, 0.82f);
            }
            coins.Remove(coinId);
        }

        private bool CanPlayerCollect(string playerId, string coinId)
        {
            if (phase != 0 || stageManager == null || string.IsNullOrEmpty(playerId)
                || string.IsNullOrEmpty(coinId)
                || !coins.TryGetValue(coinId, out StageValueCoin coin)
                || coin == null || !coin.gameObject.activeInHierarchy)
                return false;
            PlayerController2D player = stageManager.GetOnlinePlayerController(playerId);
            if (player == null) return false;
            if (coinSync != null) return coinSync.WasTouching(coin.transform, player);
            Collider2D[] playerColliders = player.GetComponentsInChildren<Collider2D>(false);
            Collider2D[] coinColliders = coin.GetComponentsInChildren<Collider2D>(false);
            float closest = Vector2.Distance(player.transform.position, coin.transform.position);
            for (int i = 0; i < playerColliders.Length; i++)
            {
                Collider2D a = playerColliders[i];
                if (a == null || !a.enabled) continue;
                for (int j = 0; j < coinColliders.Length; j++)
                {
                    Collider2D b = coinColliders[j];
                    if (b == null || !b.enabled) continue;
                    closest = Mathf.Min(closest, Mathf.Max(0f, a.Distance(b).distance));
                }
            }
            Rigidbody2D body = player.GetComponent<Rigidbody2D>();
            float lagAllowance = body != null
                ? Mathf.Min(2.5f, body.linearVelocity.magnitude * 0.22f)
                : 0f;
            return closest <= 1.75f + lagAllowance;
        }

        private void ApplySnapshot(ChallengeSnapshot snapshot)
        {
            if (snapshot == null || snapshot.Sequence <= appliedSequence) return;
            appliedSequence = snapshot.Sequence;
            total = snapshot.Total;
            remaining = snapshot.Remaining;
            phase = snapshot.Phase;
            if (snapshot.Collected != null)
                for (int i = 0; i < snapshot.Collected.Length; i++) ApplyCollectRemote(snapshot.Collected[i], false);
            if (snapshot.Broken != null)
            {
                for (int i = 0; i < snapshot.Broken.Length; i++)
                {
                    string id = snapshot.Broken[i];
                    int value = crateValues.TryGetValue(id, out int knownValue) ? knownValue : 0;
                    Vector2 point = snapshot.BrokenPositions != null && i < snapshot.BrokenPositions.Length
                        ? snapshot.BrokenPositions[i] : Vector2.zero;
                    ApplyBreak(id, value, point, false);
                }
            }
            RefreshMonitors();
        }

        private bool IsOnline() => stageManager != null && stageManager.IsOnlineStageActive && onlineManager != null;
    }

    public sealed class StageValueCrate : MonoBehaviour
    {
        private IStageValueCrateOwner owner;
        private float nextImpactSfxAt;
        public string CrateId { get; private set; }
        public int Value { get; private set; }
        public bool IsBroken { get; private set; }
        internal bool IsSlimeArenaCrate => owner is StageSlimeCrateChallengeController;
        internal bool IsCoinCrusherCrate => owner is StageValueCoinChallengeController;

        public void Configure(IStageValueCrateOwner challenge, string crateId, int value)
        {
            owner = challenge;
            CrateId = crateId;
            Value = value;
        }

        public void Hit(Vector2 point, PlayerController2D attacker = null)
        {
            if (IsBroken) return;
            if (owner is StageValueCoinChallengeController challenge && attacker != null)
                challenge.RequestBreakFromPlayer(this, point, attacker);
            else owner?.RequestBreak(this, point);
        }

        public void ApplyBroken(Vector2 point)
        {
            if (IsBroken) return;
            IsBroken = true;
            StageEditorObject marker = GetComponent<StageEditorObject>();
            SlimeBoxBreakFeedback.Play(transform, point,
                marker != null ? marker.type : StageObjectType.WoodBox);
            GameSfx.Play(SfxId.CrateBreak, 1.5f);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (IsBroken || collision == null || collision.relativeVelocity.sqrMagnitude < 4.84f || Time.time < nextImpactSfxAt)
            {
                return;
            }

            nextImpactSfxAt = Time.time + 0.12f;
            Vector2 point = collision.contactCount > 0 ? collision.GetContact(0).point : (Vector2)transform.position;
            GameSfx.PlayAt(SfxId.CrateImpact, point, Mathf.Clamp(collision.relativeVelocity.magnitude / 7f, 0.7f, 1.2f));
        }
    }

    public sealed class StageValueCoin : MonoBehaviour
    {
        private StageValueCoinChallengeController owner;
        private string coinId;
        private Transform collectorTransform;
        private bool collected;
        public int Value { get; private set; }
        public bool IsCollected => collected;
        public void SetCollector(Transform collector) => collectorTransform = collector;

        public static StageValueCoin Create(Transform parent, StageValueCoinChallengeController challenge, string id, int value, Vector2 position)
        {
            GameObject root = new GameObject(id);
            root.transform.SetParent(parent, true);
            root.transform.position = position;
            root.layer = 0;
            Rigidbody2D body = root.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Dynamic;
            body.gravityScale = 1f;
            body.mass = 0.22f;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.linearDamping = 0.12f;
            body.angularDamping = 1.8f;
            CircleCollider2D solid = root.AddComponent<CircleCollider2D>();
            solid.radius = 0.36f;
            GameObject pickupArea = new GameObject("Pickup Area");
            pickupArea.transform.SetParent(root.transform, false);
            CircleCollider2D trigger = pickupArea.AddComponent<CircleCollider2D>();
            trigger.radius = 0.52f;
            trigger.isTrigger = true;
            StageValueCoin coin = root.AddComponent<StageValueCoin>();
            coin.owner = challenge;
            coin.coinId = id;
            coin.Value = value;
            coin.BuildVisual();
            return coin;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            PlayerController2D player = other != null ? other.GetComponentInParent<PlayerController2D>() : null;
            if (!collected && player != null)
            {
                collectorTransform = player.transform;
                owner?.RequestCollect(coinId, player);
            }
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (collision != null && collision.collider != null
                && collision.collider.GetComponentInParent<PlayerController2D>() is PlayerController2D player)
            {
                collectorTransform = player.transform;
                owner?.RequestCollect(coinId, player);
            }
        }

        public void ApplyCollected(bool playFeedback = true, Transform collector = null)
        {
            if (collector != null) collectorTransform = collector;
            if (collected) return;
            collected = true;
            if (!playFeedback)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }

            Color color = Value >= 10
                ? new Color(1f, 0.7f, 0.05f, 1f)
                : Value >= 5 ? new Color(0.78f, 0.86f, 0.94f, 1f)
                : Value >= 3 ? new Color(0.18f, 0.68f, 1f, 1f)
                : new Color(0.82f, 0.38f, 0.12f, 1f);
            if (CoinHudFlight.Play(transform.position, color)) { gameObject.SetActive(false); Destroy(gameObject); return; }
            CollectibleAbsorbMover.Begin(gameObject, collectorTransform, color);
        }

        private void BuildVisual()
        {
            Color color = Value >= 10
                ? new Color(1f, 0.7f, 0.05f, 1f)
                : Value >= 5 ? new Color(0.78f, 0.86f, 0.94f, 1f)
                : Value >= 3 ? new Color(0.18f, 0.68f, 1f, 1f)
                : new Color(0.82f, 0.38f, 0.12f, 1f);
            Sprite coloredPencilCoin = Resources.Load<Sprite>("StageObjects/NicoDraw/coin");
            if (coloredPencilCoin != null)
            {
                float valueScale = Value >= 10 ? 1f : Value >= 5 ? 0.88f : Value >= 3 ? 0.78f : 0.68f;
                transform.localScale = Vector3.one * valueScale;
                GameObject art = new GameObject("Colored Pencil Value Coin");
                art.transform.SetParent(transform, false);
                art.transform.localPosition = new Vector3(0f, 0f, -0.025f);
                art.transform.localScale = new Vector3(
                    1f / coloredPencilCoin.bounds.size.x,
                    1f / coloredPencilCoin.bounds.size.y,
                    1f);
                SpriteRenderer artRenderer = art.AddComponent<SpriteRenderer>();
                artRenderer.sprite = coloredPencilCoin;
                artRenderer.sortingOrder = 212;
                artRenderer.color = Value >= 10
                    ? Color.white
                    : Color.Lerp(Color.white, color, Value >= 5 ? 0.2f : 0.38f);
                return;
            }
            SpriteRenderer renderer = gameObject.AddComponent<SpriteRenderer>();
            renderer.sprite = DoodleRuntimeAssets.CircleSprite;
            renderer.color = color;
            renderer.sortingOrder = 210;
            transform.localScale = Vector3.one * (Value >= 10 ? 1f : Value >= 5 ? 0.88f : Value >= 3 ? 0.78f : 0.68f);
            Color ink = Color.Lerp(color, Color.black, 0.58f);
            AddCoinDisc("Soft Glow", Vector2.zero, 1.24f, new Color(color.r, color.g, color.b, 0.22f), 208);
            AddCoinDisc("Bright Face", Vector2.zero, 0.73f, Color.Lerp(color, Color.white, 0.3f), 211);
            StageGun.AddLine(transform, "Coin Outer Ring", BuildCircle(0.44f), 0.065f, ink, 212);
            AddCoinDot(new Vector2(-0.18f, 0.2f), 0.105f, new Color(1f, 1f, 1f, 0.86f));
            if (Value == 1)
            {
                StageGun.AddLine(transform, "Copper Leaf", new[]
                {
                    new Vector2(-0.2f, -0.13f), new Vector2(0f, 0.17f), new Vector2(0.21f, -0.13f),
                    new Vector2(0f, -0.02f), new Vector2(-0.2f, -0.13f)
                }, 0.075f, ink, 214);
            }
            else if (Value == 3)
            {
                AddCoinDot(new Vector2(-0.2f, -0.05f), 0.12f, ink);
                AddCoinDot(new Vector2(0f, 0.16f), 0.12f, ink);
                AddCoinDot(new Vector2(0.2f, -0.05f), 0.12f, ink);
            }
            else if (Value == 5)
            {
                Color jewel = new Color(0.62f, 0.3f, 0.92f, 1f);
                AddCoinDot(Vector2.zero, 0.13f, jewel);
                AddCoinDot(new Vector2(0f, 0.23f), 0.105f, jewel);
                AddCoinDot(new Vector2(0.22f, 0f), 0.105f, jewel);
                AddCoinDot(new Vector2(0f, -0.23f), 0.105f, jewel);
                AddCoinDot(new Vector2(-0.22f, 0f), 0.105f, jewel);
            }
            else
            {
                StageGun.AddLine(transform, "Gold Star", BuildStar(0.29f, 0.13f), 0.07f, ink, 214);
                AddCoinDot(Vector2.zero, 0.1f, new Color(1f, 0.94f, 0.45f, 1f));
            }
        }

        private void AddCoinDisc(string name, Vector2 position, float size, Color color, int order)
        {
            GameObject disc = new GameObject(name);
            disc.transform.SetParent(transform, false);
            disc.transform.localPosition = new Vector3(position.x, position.y, 0.015f);
            disc.transform.localScale = Vector3.one * size;
            SpriteRenderer renderer = disc.AddComponent<SpriteRenderer>();
            renderer.sprite = DoodleRuntimeAssets.CircleSprite;
            renderer.color = color;
            renderer.sortingOrder = order;
        }

        private void AddCoinDot(Vector2 position, float size, Color color)
        {
            GameObject dot = new GameObject("Coin Mark");
            dot.transform.SetParent(transform, false);
            dot.transform.localPosition = new Vector3(position.x, position.y, -0.025f);
            dot.transform.localScale = Vector3.one * size;
            SpriteRenderer renderer = dot.AddComponent<SpriteRenderer>();
            renderer.sprite = DoodleRuntimeAssets.CircleSprite;
            renderer.color = color;
            renderer.sortingOrder = 214;
        }

        private static Vector2[] BuildCircle(float radius)
        {
            const int segments = 24;
            Vector2[] points = new Vector2[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;
                points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            return points;
        }

        private static Vector2[] BuildStar(float outerRadius, float innerRadius)
        {
            Vector2[] points = new Vector2[11];
            for (int i = 0; i <= 10; i++)
            {
                float angle = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                float radius = (i & 1) == 0 ? outerRadius : innerRadius;
                points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            return points;
        }
    }

    public sealed class StageOscillatingAim : MonoBehaviour
    {
        private float centerAngle;
        private float amplitude;
        private float speed;
        private float phase;
        private bool usesExternalClock;

        public void Configure(float center, float range, float cycles)
        {
            centerAngle = center;
            amplitude = Mathf.Abs(range);
            speed = Mathf.Max(0.1f, cycles);
            phase = center > 120f ? 1.7f : 0f;
        }

        private void Update()
        {
            if (!usesExternalClock) ApplyClock(Time.time);
        }

        public void ApplyExternalClock(float clock)
        {
            usesExternalClock = true;
            ApplyClock(clock);
        }

        private void ApplyClock(float clock)
        {
            transform.rotation = Quaternion.Euler(0f, 0f, centerAngle + Mathf.Sin(clock * speed + phase) * amplitude);
        }
    }
}

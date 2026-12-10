using UnityEngine;

namespace DrawBody.Prototype
{
    [DisallowMultipleComponent]
    public sealed class StageBazooka : MonoBehaviour
    {
        private const float FireInterval = 0.9f;
        private const float RecoilVelocity = 9f;
        private const float DownwardShotVerticalRecoilMultiplier = 2.2f;
        private const float CarriedRecoilMultiplier = 1.35f;
        private PlayerCarryController holder;
        private StageBazookaSystem system;
        private float nextFireAt;

        public PlayerCarryController Holder => holder;
        public Vector2 MuzzleWorldPosition => transform.TransformPoint(new Vector2(0.58f, 0.08f));

        public static GameObject CreateObject(StageObjectData data, Transform parent, int pushableLayer)
        {
            GameObject root = new GameObject(data.objectId) { name = StageObjectType.Bazooka.ToString(), layer = pushableLayer };
            root.transform.SetParent(parent, false);
            root.transform.position = data.position;
            root.transform.rotation = Quaternion.Euler(0f, 0f, data.rotation);
            root.transform.localScale = new Vector3(Mathf.Max(0.9f, data.size.x), Mathf.Max(0.48f, data.size.y), 1f);
            Rigidbody2D body = root.AddComponent<Rigidbody2D>();
            body.mass = 2.1f;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            BoxCollider2D collider = root.AddComponent<BoxCollider2D>();
            collider.size = new Vector2(0.96f, 0.48f);
            root.AddComponent<CarryableObject>();
            root.AddComponent<StageCarryableFallRecovery>().Configure(body);

            if (!StageGun.TryCreateResourceSprite(
                root.transform,
                "StageObjects/NicoDraw/bazooka",
                "Colored Pencil Bazooka",
                // The source is a square texture whose actual drawing is already
                // 2.2:1. Keep the texture scale square so it is not stretched into
                // the extremely long silhouette seen in game.
                new Vector2(1.16f, 1.16f),
                39))
            {
            Color green = new Color(0.18f, 0.48f, 0.25f, 1f);
            Color dark = new Color(0.04f, 0.15f, 0.08f, 1f);
            StageGun.CreateSprite(root.transform, "Bazooka Tube", new Vector2(0.02f, 0.08f), new Vector2(1.18f, 0.38f), green, 35);
            StageGun.CreateSprite(root.transform, "Bazooka Muzzle", new Vector2(0.63f, 0.08f), new Vector2(0.25f, 0.58f), dark, 36);
            StageGun.CreateSprite(root.transform, "Bazooka Rear", new Vector2(-0.62f, 0.08f), new Vector2(0.24f, 0.5f), new Color(0.3f, 0.22f, 0.12f, 1f), 35);
            StageGun.CreateSprite(root.transform, "Bazooka Grip", new Vector2(-0.08f, -0.26f), new Vector2(0.22f, 0.44f), dark, 34, -10f);
            StageGun.AddLine(root.transform, "Bazooka Crayon Outline", new[]
            {
                new Vector2(-0.72f, -0.14f), new Vector2(0.72f, -0.14f), new Vector2(0.78f, 0.3f),
                new Vector2(-0.72f, 0.3f), new Vector2(-0.72f, -0.14f)
            }, 0.065f, dark, 39);
            StageGun.AddLine(root.transform, "Bazooka Highlight", new[]
            {
                new Vector2(-0.45f, 0.18f), new Vector2(-0.05f, 0.13f), new Vector2(0.38f, 0.2f)
            }, 0.055f, new Color(0.56f, 0.78f, 0.3f, 0.8f), 38);
            }

            StageBazooka bazooka = root.AddComponent<StageBazooka>();
            StageEditorObject marker = root.AddComponent<StageEditorObject>();
            marker.objectId = data.objectId;
            marker.type = data.type;
            marker.size = data.size;
            marker.actionStrength = data.actionStrength;
            marker.movementAngle = data.movementAngle;
            marker.movementSpeed = data.movementSpeed;
            marker.spawnPattern = data.spawnPattern;
            marker.spawnBoxSize = data.spawnBoxSize;
            marker.bombFuseSeconds = data.bombFuseSeconds;
            marker.linkTargetId = data.linkTargetId;
            marker.linkAction = data.linkAction;
            return root;
        }

        private void Start() => system = StageBazookaSystem.Ensure(transform);

        public void SetHolder(PlayerCarryController value)
        {
            holder = value;
            if (system == null) system = StageBazookaSystem.Ensure(transform);
        }

        public void UpdateHeldPose(Vector3 anchor, Vector2 aimWorld)
        {
            transform.position = anchor;
            Vector2 direction = aimWorld - (Vector2)anchor;
            if (direction.sqrMagnitude < 0.01f) direction = Vector2.right;
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        }

        public void TryFire(Vector2 aimWorld)
        {
            if (holder == null || Time.time < nextFireAt) return;
            Vector2 origin = MuzzleWorldPosition;
            Vector2 direction = (aimWorld - origin).normalized;
            if (direction.sqrMagnitude < 0.1f) return;
            nextFireAt = Time.time + FireInterval;
            if (system == null) system = StageBazookaSystem.Ensure(transform);
            float recoilMultiplier = holder.IsCarriedForWeaponRecoil() ? CarriedRecoilMultiplier : 1f;
            Vector2 recoil = -direction * (RecoilVelocity * recoilMultiplier);
            // A downward shot doubles as a rocket jump. Boost only the upward
            // component so diagonal shots do not throw the player sideways at
            // four times the intended speed.
            if (direction.y < 0f)
                recoil.y *= DownwardShotVerticalRecoilMultiplier;
            if (system != null && system.IsOnline)
                system.RequestFire(GetObjectId(), origin, direction, holder.GetComponent<PlayerController2D>(),
                    holder.GetWeaponRecoilTargetOnlineId(), recoil);
            else
            {
                holder.ApplyDirectWeaponRecoil(recoil, allowCarryBoost: true);
                system?.RequestFire(GetObjectId(), origin, direction, null, null, Vector2.zero);
            }
        }

        private string GetObjectId()
        {
            StageEditorObject marker = GetComponent<StageEditorObject>();
            return marker != null ? marker.objectId : gameObject.name;
        }
    }

    public sealed class StageBazookaSystem : MonoBehaviour
    {
        private const float RecoilVelocity = 9f;
        private const float DownwardShotVerticalRecoilMultiplier = 2.2f;
        private const float CarriedRecoilMultiplier = 1.35f;
        private const string SystemId = "stage_bazooka_system";
        private const string FireRequestKind = "bazooka_fire_request";
        private const string FireKind = "bazooka_fire";
        private const string FireRejectedKind = "bazooka_fire_rejected";
        private const string SnapshotKind = "bazooka_rocket_snapshot";

        [System.Serializable]
        private sealed class FireData
        {
            public int Sequence;
            public int RequestSequence;
            public string WeaponId;
            public string ShooterPlayerId;
            public Vector2 Origin;
            public Vector2 Direction;
            public string RecoilTargetId;
            public Vector2 Recoil;
        }

        [System.Serializable]
        private sealed class RocketState
        {
            public int Sequence;
            public Vector2 Position;
            public Vector2 Direction;
        }

        [System.Serializable]
        private sealed class RocketSnapshot
        {
            public RocketState[] Rockets;
        }

        private sealed class PredictedRecoil
        {
            public string PlayerId;
            public Vector2 VelocityChange;
            public float ExpiresAt;
        }

        private StageManager stageManager;
        private OnlineManager onlineManager;
        private OnlinePlayerSync playerSync;
        private int sequence;
        private int nextLocalFireRequestSequence;
        private int lastSequence;
        private float nextSnapshotAt;
        private readonly System.Collections.Generic.Dictionary<int, StageBazookaRocket> rockets =
            new System.Collections.Generic.Dictionary<int, StageBazookaRocket>();
        private readonly System.Collections.Generic.Dictionary<string, float> nextAcceptedShotAt =
            new System.Collections.Generic.Dictionary<string, float>();
        private readonly System.Collections.Generic.HashSet<int> predictedLocalFeedback =
            new System.Collections.Generic.HashSet<int>();
        private readonly System.Collections.Generic.Dictionary<int, PredictedRecoil> predictedLocalRecoil =
            new System.Collections.Generic.Dictionary<int, PredictedRecoil>();

        public bool IsOnline => stageManager != null && stageManager.IsOnlineStageActive;
        private bool HasAuthority => !IsOnline || stageManager.IsOnlineStageHost;

        public static StageBazookaSystem Ensure(Transform context)
        {
            if (context == null) return null;
            StageGimmickSyncManager sync = context.GetComponentInParent<StageGimmickSyncManager>();
            Transform root = sync != null ? sync.transform : context.root;
            StageBazookaSystem existing = root.GetComponent<StageBazookaSystem>();
            return existing != null ? existing : root.gameObject.AddComponent<StageBazookaSystem>();
        }

        private void Awake()
        {
            stageManager = Object.FindFirstObjectByType<StageManager>();
            onlineManager = Object.FindFirstObjectByType<OnlineManager>();
        }

        private void OnEnable()
        {
            if (onlineManager == null) onlineManager = Object.FindFirstObjectByType<OnlineManager>();
            if (onlineManager != null) onlineManager.GimmickDataReceived += HandleNetworkData;
        }

        private void OnDisable()
        {
            if (onlineManager != null) onlineManager.GimmickDataReceived -= HandleNetworkData;
            predictedLocalFeedback.Clear();
            predictedLocalRecoil.Clear();
        }

        private void Update()
        {
            if (IsOnline && !HasAuthority) RollbackExpiredPredictions();
            if (IsOnline && HasAuthority && Time.unscaledTime >= nextSnapshotAt)
            {
                nextSnapshotAt = Time.unscaledTime + 0.75f;
                BroadcastRocketSnapshot();
            }
        }

        public void RequestFire(string weaponId, Vector2 origin, Vector2 direction,
            PlayerController2D shooter, string recoilTargetId, Vector2 recoil)
        {
            FireData data = new FireData
            {
                RequestSequence = ++nextLocalFireRequestSequence,
                WeaponId = weaponId,
                ShooterPlayerId = shooter != null ? stageManager?.GetOnlinePlayerId(shooter) : null,
                Origin = origin,
                Direction = direction.normalized,
                RecoilTargetId = recoilTargetId,
                Recoil = recoil
            };
            if (IsOnline && !HasAuthority)
            {
                if (predictedLocalFeedback.Count > 64) predictedLocalFeedback.Clear();
                if (predictedLocalRecoil.Count > 64) RollbackAllPredictions();
                predictedLocalFeedback.Add(data.RequestSequence);
                PlayFireFeedback(data.Origin, data.Direction);
                if (!string.IsNullOrEmpty(data.RecoilTargetId)
                    && OnlinePlayerIdentity.IsOwnedByConnection(
                        data.RecoilTargetId, onlineManager?.LocalPlayerId))
                {
                    predictedLocalRecoil[data.RequestSequence] = new PredictedRecoil
                    {
                        PlayerId = data.RecoilTargetId,
                        VelocityChange = data.Recoil,
                        ExpiresAt = Time.unscaledTime + 2.5f
                    };
                    ApplyRecoilToLocalPlayer(data.RecoilTargetId, data.Recoil);
                }
                Send(FireRequestKind, data);
                return;
            }
            ConfirmFire(data);
        }

        private void ConfirmFire(FireData data)
        {
            data.Sequence = ++sequence;
            StageBazookaRocket.Create(transform, this, data.Sequence, data.Origin, data.Direction, true);
            ApplyRecoilToLocalPlayer(data.RecoilTargetId, data.Recoil);
            PlayFireFeedback(data.Origin, data.Direction);
            if (IsOnline) Send(FireKind, data);
        }

        private void HandleNetworkData(OnlineGimmickData message)
        {
            if (message == null || message.ObjectId != SystemId) return;
            if (message.Kind == FireRequestKind && HasAuthority)
            {
                FireData request = JsonUtility.FromJson<FireData>(message.Json);
                if (request != null && TryValidateFireRequest(request, message.PlayerId))
                    ConfirmFire(request);
                else if (request != null)
                {
                    request.ShooterPlayerId = message.PlayerId;
                    Send(FireRejectedKind, request);
                }
            }
            else if (message.Kind == FireKind && !HasAuthority && IsHost(message.PlayerId))
            {
                FireData data = JsonUtility.FromJson<FireData>(message.Json);
                if (data == null || data.Sequence <= lastSequence) return;
                lastSequence = data.Sequence;
                StageBazookaRocket.Create(transform, this, data.Sequence, data.Origin, data.Direction, false);
                bool ownRequest = data.RequestSequence > 0 && OnlinePlayerIdentity.IsOwnedByConnection(
                    data.ShooterPlayerId, onlineManager?.LocalPlayerId);
                bool predictedFeedback = ownRequest && predictedLocalFeedback.Remove(data.RequestSequence);
                bool recoilAlreadyApplied = false;
                if (ownRequest && predictedLocalRecoil.TryGetValue(data.RequestSequence, out PredictedRecoil prediction))
                {
                    recoilAlreadyApplied = prediction.PlayerId == data.RecoilTargetId
                        && (prediction.VelocityChange - data.Recoil).sqrMagnitude < 0.01f;
                    if (recoilAlreadyApplied) predictedLocalRecoil.Remove(data.RequestSequence);
                    else RollbackPrediction(data.RequestSequence);
                }
                if (!recoilAlreadyApplied) ApplyRecoilToLocalPlayer(data.RecoilTargetId, data.Recoil);
                if (!predictedFeedback) PlayFireFeedback(data.Origin, data.Direction);
            }
            else if (message.Kind == FireRejectedKind && !HasAuthority && IsHost(message.PlayerId))
            {
                FireData data = JsonUtility.FromJson<FireData>(message.Json);
                if (data == null || !OnlinePlayerIdentity.IsOwnedByConnection(
                        data.ShooterPlayerId, onlineManager?.LocalPlayerId)
                    || data.RequestSequence <= 0) return;
                predictedLocalFeedback.Remove(data.RequestSequence);
                RollbackPrediction(data.RequestSequence);
            }
            else if (message.Kind == SnapshotKind && !HasAuthority && IsHost(message.PlayerId))
            {
                ApplyRocketSnapshot(JsonUtility.FromJson<RocketSnapshot>(message.Json));
            }
        }

        private bool TryValidateFireRequest(FireData data, string senderPlayerId)
        {
            if (data == null || string.IsNullOrEmpty(senderPlayerId)
                || string.IsNullOrEmpty(data.WeaponId) || data.Direction.sqrMagnitude < 0.25f
                || stageManager == null) return false;
            PlayerController2D player = stageManager.GetOnlinePlayerController(senderPlayerId);
            if (player == null) return false;

            StageBazooka[] weapons = GetComponentsInChildren<StageBazooka>(true);
            StageBazooka weapon = null;
            for (int i = 0; i < weapons.Length; i++)
            {
                StageEditorObject marker = weapons[i] != null
                    ? weapons[i].GetComponent<StageEditorObject>() : null;
                if (marker != null && marker.objectId == data.WeaponId)
                {
                    weapon = weapons[i];
                    break;
                }
            }
            if (weapon == null || !weapon.gameObject.activeInHierarchy) return false;

            StageGimmickSyncManager sync = GetComponent<StageGimmickSyncManager>();
            bool owned = sync != null
                && sync.TryGetObjectOwnerPlayerId(weapon.transform, out string ownerId)
                && ownerId == senderPlayerId;
            bool held = weapon.Holder != null
                && weapon.Holder.GetComponent<PlayerController2D>() == player;
            Rigidbody2D playerBody = player.GetComponent<Rigidbody2D>();
            float lagAllowance = playerBody != null
                ? Mathf.Min(2.5f, playerBody.linearVelocity.magnitude * 0.22f)
                : 0f;
            if (!owned && !held
                && Vector2.Distance(player.transform.position, weapon.transform.position) > 2.5f + lagAllowance)
                return false;

            string cooldownKey = senderPlayerId + ":" + data.WeaponId;
            if (nextAcceptedShotAt.TryGetValue(cooldownKey, out float nextAt)
                && Time.unscaledTime < nextAt) return false;
            nextAcceptedShotAt[cooldownKey] = Time.unscaledTime + 0.82f;

            Vector2 direction = data.Direction.normalized;
            PlayerCarryController carry = player.GetComponent<PlayerCarryController>();
            string recoilTargetId = carry?.GetWeaponRecoilTargetOnlineId() ?? senderPlayerId;
            if (recoilTargetId == senderPlayerId)
            {
                if (playerSync == null) playerSync = Object.FindFirstObjectByType<OnlinePlayerSync>();
                // When both participants are guests the host has no local carry
                // joint. Resolve the pair from the carrier's current snapshot.
                recoilTargetId = playerSync?.GetRemoteCarrierId(senderPlayerId, player) ?? senderPlayerId;
            }
            float multiplier = recoilTargetId != senderPlayerId ? CarriedRecoilMultiplier : 1f;
            Vector2 recoil = -direction * (RecoilVelocity * multiplier);
            if (direction.y < 0f) recoil.y *= DownwardShotVerticalRecoilMultiplier;
            data.Origin = weapon.MuzzleWorldPosition;
            data.Direction = direction;
            data.ShooterPlayerId = senderPlayerId;
            data.RecoilTargetId = recoilTargetId;
            data.Recoil = recoil;
            return true;
        }

        private static void PlayFireFeedback(Vector2 origin, Vector2 direction)
        {
            GameSfx.PlayAt(SfxId.CannonFire, origin, 1.15f);
            GameObject flash = StageGun.CreateSprite(null, "Bazooka Muzzle Flash", Vector2.zero,
                new Vector2(0.82f, 0.42f), new Color(1f, 0.52f, 0.08f, 0.94f), 61);
            flash.transform.position = origin;
            flash.transform.rotation = Quaternion.Euler(0f, 0f,
                Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            Object.Destroy(flash, 0.1f);
        }

        internal void RegisterRocket(int rocketSequence, StageBazookaRocket rocket)
        {
            if (rocket != null) rockets[rocketSequence] = rocket;
        }

        internal void UnregisterRocket(int rocketSequence, StageBazookaRocket rocket)
        {
            if (rockets.TryGetValue(rocketSequence, out StageBazookaRocket current) && current == rocket)
                rockets.Remove(rocketSequence);
        }

        private void BroadcastRocketSnapshot()
        {
            System.Collections.Generic.List<RocketState> states =
                new System.Collections.Generic.List<RocketState>(rockets.Count);
            foreach (System.Collections.Generic.KeyValuePair<int, StageBazookaRocket> pair in rockets)
            {
                if (pair.Value == null) continue;
                states.Add(new RocketState
                {
                    Sequence = pair.Key,
                    Position = pair.Value.transform.position,
                    Direction = pair.Value.Direction
                });
            }
            Send(SnapshotKind, new RocketSnapshot { Rockets = states.ToArray() });
        }

        private void ApplyRocketSnapshot(RocketSnapshot snapshot)
        {
            if (snapshot?.Rockets == null) return;
            System.Collections.Generic.HashSet<int> active = new System.Collections.Generic.HashSet<int>();
            for (int i = 0; i < snapshot.Rockets.Length; i++)
            {
                RocketState state = snapshot.Rockets[i];
                if (state == null || state.Sequence <= 0) continue;
                active.Add(state.Sequence);
                lastSequence = Mathf.Max(lastSequence, state.Sequence);
                if (!rockets.TryGetValue(state.Sequence, out StageBazookaRocket rocket) || rocket == null)
                {
                    rocket = StageBazookaRocket.Create(
                        transform, this, state.Sequence, state.Position, state.Direction, false);
                }
                rocket?.ApplyNetworkState(state.Position, state.Direction);
            }

            System.Collections.Generic.List<StageBazookaRocket> stale =
                new System.Collections.Generic.List<StageBazookaRocket>();
            foreach (System.Collections.Generic.KeyValuePair<int, StageBazookaRocket> pair in rockets)
                if (!active.Contains(pair.Key) && pair.Value != null) stale.Add(pair.Value);
            for (int i = 0; i < stale.Count; i++) Destroy(stale[i].gameObject);
        }

        private void ApplyRecoilToLocalPlayer(string playerId, Vector2 recoil)
        {
            if (!IsOnline || string.IsNullOrEmpty(playerId) || onlineManager == null
                || !OnlinePlayerIdentity.IsOwnedByConnection(playerId, onlineManager.LocalPlayerId)
                || recoil.sqrMagnitude < 0.01f) return;
            PlayerController2D local = stageManager != null
                ? stageManager.GetOnlinePlayerController(playerId)
                : null;
            local?.GetComponent<PlayerCarryController>()?.ApplyDirectWeaponRecoil(recoil, allowCarryBoost: true);
        }

        private void RollbackPrediction(int requestSequence)
        {
            if (!predictedLocalRecoil.TryGetValue(requestSequence, out PredictedRecoil prediction)) return;
            predictedLocalRecoil.Remove(requestSequence);
            PlayerController2D local = stageManager != null
                ? stageManager.GetOnlinePlayerController(prediction.PlayerId)
                : null;
            local?.GetComponent<PlayerCarryController>()
                ?.RollbackDirectWeaponRecoil(prediction.VelocityChange);
            onlineManager?.RecordNetworkCorrection();
        }

        private void RollbackExpiredPredictions()
        {
            if (predictedLocalRecoil.Count == 0) return;
            var expired = new System.Collections.Generic.List<int>();
            foreach (System.Collections.Generic.KeyValuePair<int, PredictedRecoil> pair in predictedLocalRecoil)
                if (pair.Value == null || Time.unscaledTime >= pair.Value.ExpiresAt) expired.Add(pair.Key);
            for (int i = 0; i < expired.Count; i++)
            {
                predictedLocalFeedback.Remove(expired[i]);
                RollbackPrediction(expired[i]);
            }
        }

        private void RollbackAllPredictions()
        {
            var pending = new System.Collections.Generic.List<int>(predictedLocalRecoil.Keys);
            for (int i = 0; i < pending.Count; i++) RollbackPrediction(pending[i]);
        }

        private void Send<T>(string kind, T data)
        {
            if (onlineManager == null) return;
            onlineManager.SendGimmickData(new OnlineGimmickData { ObjectId = SystemId, Kind = kind, Json = JsonUtility.ToJson(data) });
        }

        private bool IsHost(string id)
        {
            OnlinePlayerInfo[] players = onlineManager?.CurrentLobby?.Players;
            if (players == null) return false;
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && players[i].IsHost && players[i].PlayerId == id) return true;
            return false;
        }
    }

    public sealed class StageBazookaRocket : MonoBehaviour
    {
        private const float Speed = 26f;
        private Vector2 direction;
        private bool authoritative;
        private float life;
        private int sequence;
        private StageBazookaSystem system;

        internal Vector2 Direction => direction;

        public static StageBazookaRocket Create(
            Transform parent,
            StageBazookaSystem system,
            int sequence,
            Vector2 origin,
            Vector2 direction,
            bool authoritative)
        {
            GameObject root = new GameObject("Crayon Bazooka Rocket");
            root.transform.SetParent(parent, false);
            root.transform.position = origin;
            root.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            StageGun.CreateSprite(root.transform, "Rocket Body", Vector2.zero, new Vector2(0.72f, 0.25f), new Color(0.22f, 0.5f, 0.27f, 1f), 49);
            StageGun.CreateSprite(root.transform, "Rocket Tip", new Vector2(0.38f, 0f), new Vector2(0.28f, 0.3f), new Color(0.9f, 0.2f, 0.12f, 1f), 50);
            TrailRenderer trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.28f;
            trail.startWidth = 0.24f;
            trail.endWidth = 0.02f;
            trail.sharedMaterial = DoodleRuntimeAssets.LineMaterial;
            trail.startColor = new Color(1f, 0.65f, 0.12f, 0.9f);
            trail.endColor = new Color(1f, 0.15f, 0.05f, 0f);
            trail.sortingOrder = 48;
            StageBazookaRocket rocket = root.AddComponent<StageBazookaRocket>();
            rocket.system = system;
            rocket.sequence = sequence;
            rocket.direction = direction.normalized;
            rocket.authoritative = authoritative;
            system?.RegisterRocket(sequence, rocket);
            return rocket;
        }

        internal void ApplyNetworkState(Vector2 position, Vector2 nextDirection)
        {
            if (authoritative) return;
            transform.position = position;
            if (nextDirection.sqrMagnitude > 0.01f) direction = nextDirection.normalized;
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        }

        private void Update()
        {
            float distance = Speed * Time.deltaTime;
            if (TryHit(distance)) { Destroy(gameObject); return; }
            transform.position += (Vector3)(direction * distance);
            life += Time.deltaTime;
            if (life >= 4f) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            system?.UnregisterRocket(sequence, this);
        }

        private bool TryHit(float distance)
        {
            RaycastHit2D[] hits = Physics2D.RaycastAll(transform.position, direction, distance + 0.25f);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D collider = hits[i].collider;
                if (collider == null || collider.isTrigger
                    || collider.GetComponentInParent<PlayerController2D>() != null
                    || collider.GetComponentInParent<StageBazooka>() != null) continue;
                StageBazookaExplosion.Create(transform.parent, hits[i].point, authoritative);
                return true;
            }
            return false;
        }
    }

    public sealed class StageBazookaExplosion : MonoBehaviour
    {
        private SpriteRenderer outer;
        private SpriteRenderer inner;
        private float born;

        public static void Create(Transform parent, Vector2 point, bool applyDamage)
        {
            GameObject root = new GameObject("Bazooka Explosion");
            root.transform.SetParent(parent, false);
            root.transform.position = point;
            GameObject outerObj = StageGun.CreateSprite(root.transform, "Explosion Outer", Vector2.zero, Vector2.one,
                new Color(1f, 0.28f, 0.06f, 0.8f), 54);
            outerObj.GetComponent<SpriteRenderer>().sprite = DoodleRuntimeAssets.CircleSprite;
            GameObject innerObj = StageGun.CreateSprite(root.transform, "Explosion Inner", Vector2.zero, Vector2.one,
                new Color(1f, 0.88f, 0.18f, 0.95f), 55);
            innerObj.GetComponent<SpriteRenderer>().sprite = DoodleRuntimeAssets.CircleSprite;
            StageBazookaExplosion explosion = root.AddComponent<StageBazookaExplosion>();
            explosion.outer = outerObj.GetComponent<SpriteRenderer>();
            explosion.inner = innerObj.GetComponent<SpriteRenderer>();
            explosion.born = Time.time;
            GameSfx.PlayAt(SfxId.BombExplosion, point, 0.95f);
            if (applyDamage) DamageEnemies(point, 1.8f);
        }

        private static void DamageEnemies(Vector2 point, float radius)
        {
            Collider2D[] hits = Physics2D.OverlapCircleAll(point, radius);
            for (int i = 0; i < hits.Length; i++)
            {
                StageEnemyCharacter enemy = hits[i] != null ? hits[i].GetComponentInParent<StageEnemyCharacter>() : null;
                if (enemy != null && !enemy.IsDefeated) enemy.RequestDefeat();
            }
        }

        private void Update()
        {
            float t = (Time.time - born) / 0.38f;
            transform.localScale = Vector3.one * Mathf.Lerp(0.25f, 3.4f, t);
            if (outer != null) outer.color = new Color(1f, 0.28f, 0.06f, Mathf.Lerp(0.8f, 0f, t));
            if (inner != null)
            {
                inner.transform.localScale = Vector3.one * Mathf.Lerp(0.7f, 0.2f, t);
                inner.color = new Color(1f, 0.88f, 0.18f, Mathf.Lerp(1f, 0f, t));
            }
            if (t >= 1f) Destroy(gameObject);
        }
    }
}

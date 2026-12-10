using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed class StageGimmickSyncManager : MonoBehaviour
    {
        private const string KindLinkRequest = "link_request";
        private const string KindHeldButtonRequest = "held_button_request";
        private const string KindLinkState = "link_state";
        private const string KindTransform = "transform";
        private const string KindCarryableRespawn = "key_respawn";
        private const string KindOwnershipRequest = "ownership_request";
        private const string KindOwnershipState = "ownership_state";
        private const string KindOwnershipRelease = "ownership_release";
        private const string KindCrumblingFloorRequest = "crumbling_floor_request";
        private const string KindCrumblingFloorState = "crumbling_floor_state";
        private const string KindDropperBoxSpawn = "dropper_box_spawn";
        private const string KindDropperBoxRemove = "dropper_box_remove";
        private const string KindDropperEnemySpawn = "dropper_enemy_spawn";
        private const string KindDropperEnemyRemove = "dropper_enemy_remove";
        private const string KindMissileSpawn = "missile_spawn";
        private const string KindEnemyProjectileSpawn = "enemy_projectile_spawn";
        private const string KindSnapshotRequest = "gimmick_snapshot_request";
        private const string KindBombExplosion = "bomb_explosion";
        private const string KindBombWallDamage = "bomb_wall_damage";
        private const string KindBombArmRequest = "bomb_arm_request";
        private const string KindBombArmState = "bomb_arm_state";
        private const string KindBombDetonateRequest = "bomb_detonate_request";
        private const string KindPlacedEnemyDefeatRequest = "placed_enemy_defeat_request";
        private const string KindPlacedEnemyDefeatState = "placed_enemy_defeat_state";

        [SerializeField] private OnlineManager onlineManager;
        [SerializeField] private StageManager stageManager;
        [SerializeField] private float transformSendRate = 20f;

        private readonly Dictionary<string, SyncTransformEntry> transformEntries = new Dictionary<string, SyncTransformEntry>();
        private readonly Dictionary<string, string> ownersByObjectId = new Dictionary<string, string>();
        private readonly Dictionary<string, int> lastTransformSequenceBySenderAndObject =
            new Dictionary<string, int>();
        private readonly HashSet<string> locallyHeldObjectIds = new HashSet<string>();
        private readonly Dictionary<string, OwnershipState> pendingLocalReleases =
            new Dictionary<string, OwnershipState>();
        private readonly Dictionary<string, StageCrumblingFloor> crumblingFloors =
            new Dictionary<string, StageCrumblingFloor>();
        private readonly Dictionary<string, DropperBoxSpawnState> dropperBoxStates =
            new Dictionary<string, DropperBoxSpawnState>();
        private readonly Dictionary<string, GameObject> dropperBoxes =
            new Dictionary<string, GameObject>();
        private readonly Dictionary<string, DropperEnemySpawnState> dropperEnemyStates =
            new Dictionary<string, DropperEnemySpawnState>();
        private readonly Dictionary<string, GameObject> dropperEnemies =
            new Dictionary<string, GameObject>();
        private readonly Dictionary<string, BombExplosionState> explodedPlacedBombs =
            new Dictionary<string, BombExplosionState>();
        private readonly HashSet<string> appliedBombExplosions = new HashSet<string>();
        private readonly Dictionary<string, BombWallDamageState> bombWallDamageStates =
            new Dictionary<string, BombWallDamageState>();
        private readonly HashSet<string> armedPickupBombs = new HashSet<string>();
        private readonly Dictionary<string, string> bombArmedByPlayerId = new Dictionary<string, string>();
        private readonly HashSet<string> defeatedPlacedEnemies = new HashSet<string>();
        private readonly Dictionary<string, string> heldButtonRequesters = new Dictionary<string, string>();
        private StageGimmickLinkController linkController;
        private StageObjectFactory objectFactory;
        private string trustedHostPlayerId;
        private float nextTransformSendTime;
        private float nextSnapshotTime;
        private int sequence;
        private int snapshotRequestAttempts;
        private float nextSnapshotRequestAt;

        [System.Serializable]
        private sealed class LinkActivationRequestState
        {
            public bool HasKeyPosition;
            public Vector2 KeyPosition;
        }

        [System.Serializable]
        private sealed class OwnershipState
        {
            public string OwnerPlayerId;
            public Vector2 ReleaseVelocity;
            public bool HasReleasePose;
            public Vector2 ReleasePosition;
            public float ReleaseRotation;
        }

        private sealed class IgnoredCollisionPair
        {
            public Collider2D First;
            public Collider2D Second;
        }

        [System.Serializable]
        private sealed class HeldButtonState
        {
            public bool Held;
        }

        [System.Serializable]
        private sealed class DropperBoxSpawnState
        {
            public int BoxType;
            public Vector2 Position;
            public float Size;
            public Vector2 Scale;
            public float Rotation;
            public float FuseSeconds;
            public Vector2 LaunchVelocity;
        }

        [System.Serializable]
        private sealed class DropperEnemySpawnState
        {
            public int EnemyType;
            public Vector2 Position;
            public float Size;
            public float Speed;
            public float Facing;
            public Vector2 LaunchVelocity;
        }

        [System.Serializable]
        private sealed class MissileSpawnState
        {
            public Vector2 Position;
            public Vector2 Direction;
            public float Speed;
        }

        [System.Serializable]
        private sealed class EnemyProjectileSpawnState
        {
            public Vector2 Position;
            public Vector2 Direction;
            public float Size;
        }

        [System.Serializable]
        private sealed class BombExplosionState
        {
            public Vector2 Position;
            public float Radius;
        }

        [System.Serializable]
        private sealed class BombWallDamageState
        {
            public int Hits;
            public Vector2 BlastCenter;
        }

        public bool IsOnlineActive => onlineManager != null
            && onlineManager.CurrentLobby != null
            && (onlineManager.State == OnlineConnectionState.InLobby
                || onlineManager.State == OnlineConnectionState.Matching
                || onlineManager.State == OnlineConnectionState.Playing);

        public bool IsHost => IsLocalHost();
        public bool ShouldAskHost => IsOnlineActive && !IsHost;

        private void Awake()
        {
            if (onlineManager == null)
            {
                onlineManager = FindFirstObjectByType<OnlineManager>();
            }
            if (stageManager == null) stageManager = FindFirstObjectByType<StageManager>();

            linkController = GetComponent<StageGimmickLinkController>();
            RefreshTrustedHostPlayerId();
            RebuildTransformEntries();
            RebuildCrumblingFloorEntries();
        }

        private void OnEnable()
        {
            if (onlineManager == null)
            {
                onlineManager = FindFirstObjectByType<OnlineManager>();
            }

            if (onlineManager != null)
            {
                onlineManager.GimmickDataReceived += ApplyNetworkGimmickData;
            }
        }

        private void OnDisable()
        {
            if (onlineManager != null)
            {
                onlineManager.GimmickDataReceived -= ApplyNetworkGimmickData;
            }
        }

        private void Start()
        {
            linkController = GetComponent<StageGimmickLinkController>();
            RefreshTrustedHostPlayerId();
            RebuildTransformEntries();
            RebuildCrumblingFloorEntries();
            if (ShouldAskHost)
            {
                snapshotRequestAttempts = 3;
                nextSnapshotRequestAt = Time.unscaledTime + 0.15f;
            }
        }

        private void Update()
        {
            using var boundedTiming = BoundedFrameTimings.Measure(BoundedFrameTimings.Area.GimmickUpdate);
            if (ShouldAskHost && snapshotRequestAttempts > 0
                && Time.unscaledTime >= nextSnapshotRequestAt)
            {
                snapshotRequestAttempts--;
                nextSnapshotRequestAt = Time.unscaledTime + (snapshotRequestAttempts == 1 ? 0.85f : 0.45f);
                Send(new OnlineGimmickData
                {
                    ObjectId = "stage_snapshot",
                    Kind = KindSnapshotRequest,
                    Json = "{}"
                });
            }

            if (!IsOnlineActive || Time.unscaledTime < nextTransformSendTime)
            {
                return;
            }

            nextTransformSendTime = Time.unscaledTime + 1f / Mathf.Max(1f, transformSendRate);
            SendTransformStates();
            if (IsHost && Time.unscaledTime >= nextSnapshotTime)
            {
                nextSnapshotTime = Time.unscaledTime + 1f;
                ResolveLinkController()?.BroadcastAllStates();
                BroadcastOwnershipSnapshot();
                BroadcastCrumblingFloorStates();
                BroadcastDropperBoxSnapshot();
                BroadcastDropperEnemySnapshot();
                BroadcastBombSnapshot();
                BroadcastPlacedEnemySnapshot();
            }
        }

        private void FixedUpdate()
        {
            using var boundedTiming = BoundedFrameTimings.Measure(BoundedFrameTimings.Area.GimmickFixed);
            if (!IsOnlineActive)
            {
                return;
            }

            foreach (KeyValuePair<string, SyncTransformEntry> pair in transformEntries)
            {
                SyncTransformEntry entry = pair.Value;
                ownersByObjectId.TryGetValue(pair.Key, out string ownerId);
                bool remotelyOwned = !string.IsNullOrEmpty(ownerId)
                    && !OnlinePlayerIdentity.IsOwnedByConnection(ownerId, onlineManager.LocalPlayerId);
                bool waitingForLocalReleaseConfirmation = pendingLocalReleases.ContainsKey(pair.Key);
                // On a participant machine every unheld rigidbody is driven by
                // the host. Letting the local physics simulation run between
                // snapshots made balls, boxes and launchers visibly snap or
                // occasionally settle in a different place from the host.
                bool hostDrivenReplica = ShouldAskHost
                    && entry != null
                    && !locallyHeldObjectIds.Contains(pair.Key)
                    && !waitingForLocalReleaseConfirmation;
                if (entry == null
                    || waitingForLocalReleaseConfirmation
                    || !entry.HasNetworkTarget
                    || (!remotelyOwned && !hostDrivenReplica))
                {
                    continue;
                }

                entry.ApplyNetworkTarget(Time.fixedDeltaTime);
            }
        }

        public void DetonateBomb(string objectId, Vector2 position, float radius)
        {
            if (string.IsNullOrEmpty(objectId) || IsOnlineActive && !IsHost)
            {
                return;
            }

            bool spawnedByDropper = dropperBoxStates.ContainsKey(objectId);
            BombExplosionState state = new BombExplosionState
            {
                Position = position,
                Radius = Mathf.Max(0.5f, radius)
            };
            ApplyBombExplosion(objectId, state, true);
            if (!spawnedByDropper)
            {
                explodedPlacedBombs[objectId] = state;
            }
            if (IsOnlineActive)
            {
                SendBombExplosion(objectId, state);
            }
        }

        public void RegisterBombWallDamage(StageBombBreakableWall wall, Vector2 blastCenter)
        {
            if (wall == null || IsOnlineActive && !IsHost)
            {
                return;
            }
            bombWallDamageStates[wall.ObjectId] = new BombWallDamageState
            {
                Hits = wall.CurrentHits,
                BlastCenter = blastCenter
            };
        }

        public void RequestArmBomb(string objectId)
        {
            if (string.IsNullOrEmpty(objectId))
            {
                return;
            }
            if (!IsOnlineActive || IsHost)
            {
                ApplyBombArm(objectId);
                if (IsOnlineActive)
                {
                    SendBombArmState(objectId);
                }
                return;
            }

            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindBombArmRequest,
                Json = "{}"
            });
        }

        public void RequestDetonateBomb(string objectId)
        {
            if (string.IsNullOrEmpty(objectId)) return;
            if (!IsOnlineActive || IsHost)
            {
                DetonateBombById(objectId);
                return;
            }

            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindBombDetonateRequest,
                Json = "{}"
            });
        }

        public void RequestPlacedEnemyDefeat(string objectId)
        {
            if (string.IsNullOrEmpty(objectId)) return;
            if (!IsOnlineActive || IsHost)
            {
                ApplyPlacedEnemyDefeat(objectId);
                if (IsOnlineActive) SendPlacedEnemyDefeatState(objectId);
                return;
            }
            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindPlacedEnemyDefeatRequest,
                Json = "{}"
            });
        }

        public GameObject SpawnDropperBox(
            string objectId,
            StageObjectType type,
            Vector2 position,
            float size,
            float rotation = 0f,
            float fuseSeconds = 5f,
            Vector2 launchVelocity = default)
        {
            return SpawnDropperBox(objectId, type, position, Vector2.one * size, rotation, fuseSeconds, launchVelocity);
        }

        public GameObject SpawnDropperBox(
            string objectId,
            StageObjectType type,
            Vector2 position,
            Vector2 scale,
            float rotation = 0f,
            float fuseSeconds = 5f,
            Vector2 launchVelocity = default)
        {
            if (string.IsNullOrEmpty(objectId) || (IsOnlineActive && !IsHost))
            {
                return null;
            }

            scale = new Vector2(Mathf.Clamp(scale.x, 0.5f, 3f), Mathf.Clamp(scale.y, 0.5f, 3f));

            DropperBoxSpawnState state = new DropperBoxSpawnState
            {
                BoxType = (int)type,
                Position = position,
                Size = 1f,
                Scale = scale,
                Rotation = rotation,
                FuseSeconds = Mathf.Clamp(fuseSeconds > 0f ? fuseSeconds : 5f, 1f, 15f),
                LaunchVelocity = launchVelocity
            };
            GameObject spawned = ApplyDropperBoxSpawn(objectId, state);
            if (spawned != null && IsOnlineActive)
            {
                SendDropperBoxSpawn(objectId, state);
            }
            return spawned;
        }

        public void RemoveDropperBox(string objectId)
        {
            if (string.IsNullOrEmpty(objectId) || (IsOnlineActive && !IsHost))
            {
                return;
            }

            ApplyDropperBoxRemove(objectId);
            if (IsOnlineActive)
            {
                Send(new OnlineGimmickData
                {
                    ObjectId = objectId,
                    Kind = KindDropperBoxRemove,
                    Json = "{}"
                });
            }
        }

        public GameObject SpawnDropperEnemy(
            string objectId,
            StageObjectType type,
            Vector2 position,
            float size,
            float speed,
            float facing,
            Vector2 launchVelocity)
        {
            if (string.IsNullOrEmpty(objectId) || IsOnlineActive && !IsHost)
            {
                return null;
            }

            DropperEnemySpawnState state = new DropperEnemySpawnState
            {
                EnemyType = (int)type,
                Position = position,
                Size = size,
                Speed = speed,
                Facing = facing,
                LaunchVelocity = launchVelocity
            };
            GameObject spawned = ApplyDropperEnemySpawn(objectId, state);
            if (spawned != null && IsOnlineActive)
            {
                SendDropperEnemySpawn(objectId, state);
            }
            return spawned;
        }

        public void RemoveDropperEnemy(string objectId)
        {
            if (string.IsNullOrEmpty(objectId) || IsOnlineActive && !IsHost) return;
            ApplyDropperEnemyRemove(objectId);
            if (IsOnlineActive)
            {
                Send(new OnlineGimmickData
                {
                    ObjectId = objectId,
                    Kind = KindDropperEnemyRemove,
                    Json = "{}"
                });
            }
        }

        public StageMissileProjectile SpawnMissile(
            string launchId,
            string launcherObjectId,
            Transform launcher,
            Vector2 position,
            Vector2 direction,
            float speed)
        {
            if (string.IsNullOrEmpty(launchId) || IsOnlineActive && !IsHost) return null;
            MissileSpawnState state = new MissileSpawnState
            {
                Position = position,
                Direction = direction.normalized,
                Speed = speed
            };
            StageMissileProjectile projectile = ApplyMissileSpawn(launcherObjectId, state, launcher);
            if (projectile != null && IsOnlineActive)
            {
                Send(new OnlineGimmickData
                {
                    ObjectId = launcherObjectId,
                    Kind = KindMissileSpawn,
                    Json = JsonUtility.ToJson(state)
                });
            }
            return projectile;
        }

        public void SpawnEnemyProjectile(
            string sourceObjectId,
            StageEnemyCharacter source,
            Vector2 position,
            Vector2 direction,
            float size)
        {
            if (IsOnlineActive && !IsHost) return;
            EnemyProjectileSpawnState state = new EnemyProjectileSpawnState
            {
                Position = position,
                Direction = direction.normalized,
                Size = size
            };
            ApplyEnemyProjectileSpawn(sourceObjectId, state, source);
            if (IsOnlineActive)
            {
                Send(new OnlineGimmickData
                {
                    ObjectId = sourceObjectId,
                    Kind = KindEnemyProjectileSpawn,
                    Json = JsonUtility.ToJson(state)
                });
            }
        }

        public void RequestCrumblingFloor(string objectId)
        {
            if (string.IsNullOrEmpty(objectId))
            {
                return;
            }

            if (!IsOnlineActive || IsHost)
            {
                ActivateCrumblingFloor(objectId, IsOnlineActive && IsHost);
                return;
            }

            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindCrumblingFloorRequest,
                Json = "{}"
            });
        }

        public void NotifyCrumblingFloorChanged(StageCrumblingFloor floor)
        {
            if (floor == null || !IsOnlineActive || !IsHost)
            {
                return;
            }

            BroadcastCrumblingFloorState(floor);
        }

        public void BeginLocalObjectCarry(Transform target)
        {
            if (!IsOnlineActive || !TryGetSyncId(target, out string objectId))
            {
                return;
            }

            locallyHeldObjectIds.Add(objectId);
            pendingLocalReleases.Remove(objectId);
            if (IsHost)
            {
                GrantOwnership(objectId, onlineManager.LocalPlayerId);
            }
            else
            {
                Send(new OnlineGimmickData { ObjectId = objectId, Kind = KindOwnershipRequest, Json = "{}" });
            }
        }

        public void PrepareLocalObjectPickup(Transform target)
        {
            if (!IsOnlineActive || !ShouldAskHost || !TryGetSyncId(target, out string objectId)
                || !transformEntries.TryGetValue(objectId, out SyncTransformEntry entry)
                || entry == null)
            {
                return;
            }

            ownersByObjectId.TryGetValue(objectId, out string ownerId);
            if (!string.IsNullOrEmpty(ownerId) && ownerId != onlineManager.LocalPlayerId)
            {
                return;
            }

            // The unowned object was a kinematic host-driven replica. Restore its
            // authored body type before PlayerCarryController snapshots the state,
            // so dropping it later restores Dynamic rather than Kinematic.
            entry.EndRemoteOwnership(Vector2.zero);
        }

        public void RegisterRuntimeObject(Transform target)
        {
            if (target != null && target.TryGetComponent(out StageFlashlight flashlight))
            {
                Rigidbody2D lightBody = flashlight.GetComponent<Rigidbody2D>();
                transformEntries[flashlight.NetworkId] = new SyncTransformEntry(target, lightBody, false);
                return;
            }
            StageEditorObject marker = target != null ? target.GetComponentInParent<StageEditorObject>() : null;
            if (marker == null || string.IsNullOrEmpty(marker.objectId)) return;
            UnregisterRuntimeObject(marker.transform);
            AddRigidbodiesForObject(marker);
        }

        public void UnregisterRuntimeObject(Transform target)
        {
            if (target != null && target.TryGetComponent(out StageFlashlight flashlight))
            {
                transformEntries.Remove(flashlight.NetworkId);
                ownersByObjectId.Remove(flashlight.NetworkId);
                locallyHeldObjectIds.Remove(flashlight.NetworkId);
                pendingLocalReleases.Remove(flashlight.NetworkId);
                return;
            }
            StageEditorObject marker = target != null ? target.GetComponentInParent<StageEditorObject>() : null;
            if (marker == null || string.IsNullOrEmpty(marker.objectId)) return;
            string prefix = marker.objectId + "/";
            List<string> remove = new List<string>();
            foreach (string id in transformEntries.Keys)
                if (id.StartsWith(prefix, System.StringComparison.Ordinal)) remove.Add(id);
            for (int i = 0; i < remove.Count; i++)
            {
                transformEntries.Remove(remove[i]);
                ownersByObjectId.Remove(remove[i]);
                locallyHeldObjectIds.Remove(remove[i]);
                pendingLocalReleases.Remove(remove[i]);
            }
        }

        public void EndLocalObjectCarry(Transform target, Vector2 releaseVelocity)
        {
            if (!IsOnlineActive || !TryGetSyncId(target, out string objectId))
            {
                return;
            }

            locallyHeldObjectIds.Remove(objectId);
            Rigidbody2D releaseBody = target.GetComponent<Rigidbody2D>();
            OwnershipState release = new OwnershipState
            {
                OwnerPlayerId = onlineManager.LocalPlayerId,
                ReleaseVelocity = releaseVelocity,
                HasReleasePose = true,
                ReleasePosition = releaseBody != null ? releaseBody.position : (Vector2)target.position,
                ReleaseRotation = releaseBody != null ? releaseBody.rotation : target.eulerAngles.z
            };
            if (!IsHost)
            {
                // Keep the complete release frame until the host confirms it. When
                // the carrier is walking, sending only velocity can launch the
                // host copy from an older position inside a player or the floor.
                pendingLocalReleases[objectId] = release;
            }
            if (IsHost)
            {
                ReleaseOwnership(objectId, release);
            }
            else
            {
                Send(new OnlineGimmickData
                {
                    ObjectId = objectId,
                    Kind = KindOwnershipRelease,
                    Json = JsonUtility.ToJson(release)
                });
            }
        }

        public bool TryGetObjectOwnerPlayerId(Transform target, out string playerId)
        {
            playerId = null;
            return TryGetSyncId(target, out string objectId)
                && ownersByObjectId.TryGetValue(objectId, out playerId)
                && !string.IsNullOrEmpty(playerId);
        }

        public void RequestLinkActivation(string sourceObjectId)
        {
            if (string.IsNullOrEmpty(sourceObjectId) || !IsOnlineActive)
            {
                return;
            }

            Send(new OnlineGimmickData
            {
                ObjectId = sourceObjectId,
                Kind = KindLinkRequest,
                Json = "{}"
            });
        }

        internal void BroadcastCarryableRespawn(Transform target, Vector2 position, float rotation)
        {
            if (!IsOnlineActive || !IsHost || !TryGetSyncId(target, out string objectId)) return;
            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindCarryableRespawn,
                Json = JsonUtility.ToJson(new OnlineTransformGimmickState { Position = position, Rotation = rotation, Active = true })
            });
        }

        public void RequestKeyLinkActivation(string sourceObjectId, Transform key)
        {
            if (string.IsNullOrEmpty(sourceObjectId) || !IsOnlineActive)
            {
                return;
            }

            Send(new OnlineGimmickData
            {
                ObjectId = sourceObjectId,
                Kind = KindLinkRequest,
                Json = JsonUtility.ToJson(new LinkActivationRequestState
                {
                    HasKeyPosition = key != null,
                    KeyPosition = key != null ? (Vector2)key.position : Vector2.zero
                })
            });
        }

        public void RequestHeldButtonState(string sourceObjectId, bool held)
        {
            if (string.IsNullOrEmpty(sourceObjectId) || !IsOnlineActive)
            {
                return;
            }

            Send(new OnlineGimmickData
            {
                ObjectId = sourceObjectId,
                Kind = KindHeldButtonRequest,
                Json = JsonUtility.ToJson(new HeldButtonState { Held = held })
            });
        }

        public void BroadcastLinkState(string sourceObjectId, OnlineLinkGimmickState state)
        {
            if (string.IsNullOrEmpty(sourceObjectId) || state == null || !IsOnlineActive || !IsHost)
            {
                return;
            }

            Send(new OnlineGimmickData
            {
                ObjectId = sourceObjectId,
                Kind = KindLinkState,
                Json = JsonUtility.ToJson(state)
            });
        }

        private void SendTransformStates()
        {
            using var boundedTiming = BoundedFrameTimings.Measure(BoundedFrameTimings.Area.TransformSend);
            foreach (KeyValuePair<string, SyncTransformEntry> pair in transformEntries)
            {
                SyncTransformEntry entry = pair.Value;
                if (entry == null || entry.Transform == null)
                {
                    continue;
                }

                ownersByObjectId.TryGetValue(pair.Key, out string ownerId);
                if (IsHost)
                {
                    if (!string.IsNullOrEmpty(ownerId) && ownerId != onlineManager.LocalPlayerId)
                    {
                        continue;
                    }
                }
                else if (ownerId != onlineManager.LocalPlayerId || !locallyHeldObjectIds.Contains(pair.Key))
                {
                    continue;
                }

                Rigidbody2D body = entry.Body;
                Vector2 position = body != null ? body.position : (Vector2)entry.Transform.position;
                Vector2 velocity = body != null ? body.linearVelocity : Vector2.zero;
                float rotation = body != null ? body.rotation : entry.Transform.eulerAngles.z;
                float angularVelocity = body != null ? body.angularVelocity : 0f;
                bool active = entry.Transform.gameObject.activeInHierarchy;
                bool locallyHeld = locallyHeldObjectIds.Contains(pair.Key);
                bool changed = !entry.HasSentState
                    || Vector2.SqrMagnitude(position - entry.LastPosition) > 0.0004f
                    || Vector2.SqrMagnitude(velocity - entry.LastVelocity) > 0.0025f
                    || Mathf.Abs(Mathf.DeltaAngle(rotation, entry.LastRotation)) > 0.1f
                    || Mathf.Abs(angularVelocity - entry.LastAngularVelocity) > 0.1f
                    || active != entry.LastActive;

                // A stage with many sleeping crates should not emit a packet for
                // every crate twelve times a second. Send motion, final resting
                // states, ownership-driven carries, and an occasional recovery
                // snapshot only.
                if (!locallyHeld && !changed && Time.unscaledTime - entry.LastSentTime < 2f)
                {
                    continue;
                }

                OnlineTransformGimmickState state = new OnlineTransformGimmickState
                {
                    Position = position,
                    Velocity = velocity,
                    Rotation = rotation,
                    AngularVelocity = angularVelocity,
                    Active = active
                };

                Send(new OnlineGimmickData
                {
                    ObjectId = pair.Key,
                    Kind = KindTransform,
                    Json = JsonUtility.ToJson(state)
                });
                entry.HasSentState = true;
                entry.LastPosition = position;
                entry.LastVelocity = velocity;
                entry.LastRotation = rotation;
                entry.LastAngularVelocity = angularVelocity;
                entry.LastActive = active;
                entry.LastSentTime = Time.unscaledTime;
            }
        }

        private void ApplyNetworkGimmickData(OnlineGimmickData data)
        {
            if (data == null || string.IsNullOrEmpty(data.Kind) || string.IsNullOrEmpty(data.ObjectId))
            {
                return;
            }

            if (IsObjectFromDifferentStage(data.ObjectId))
            {
                return;
            }

            if (onlineManager != null
                && OnlinePlayerIdentity.IsOwnedByConnection(data.PlayerId, onlineManager.LocalPlayerId))
            {
                return;
            }

            if (data.Kind == KindSnapshotRequest)
            {
                if (IsHost)
                {
                    ResolveLinkController()?.BroadcastAllStates();
                    BroadcastOwnershipSnapshot();
                    BroadcastCrumblingFloorStates();
                    BroadcastDropperBoxSnapshot();
                    BroadcastDropperEnemySnapshot();
                    BroadcastBombSnapshot();
                    BroadcastPlacedEnemySnapshot();
                }
                return;
            }

            if (data.Kind == KindLinkRequest)
            {
                if (IsHost && CanPlayerAffectObject(data.PlayerId, data.ObjectId, 3.5f, true))
                {
                    LinkActivationRequestState state = JsonUtility.FromJson<LinkActivationRequestState>(data.Json);
                    ResolveLinkController()?.HandleActivationRequest(
                        data.ObjectId,
                        state != null && state.HasKeyPosition ? state.KeyPosition : (Vector2?)null);
                }

                return;
            }

            if (data.Kind == KindLinkState)
            {
                if (IsHost || !IsLobbyHost(data.PlayerId)) return;
                OnlineLinkGimmickState state = JsonUtility.FromJson<OnlineLinkGimmickState>(data.Json);
                ResolveLinkController()?.ApplyNetworkState(data.ObjectId, state);
                return;
            }

            if (data.Kind == KindHeldButtonRequest)
            {
                if (IsHost)
                {
                    HeldButtonState state =
                        JsonUtility.FromJson<HeldButtonState>(data.Json);
                    bool held = state != null && state.Held;
                    bool accepted = held
                        ? CanPlayerAffectObject(data.PlayerId, data.ObjectId, 3.5f, true)
                        : heldButtonRequesters.TryGetValue(data.ObjectId, out string requester)
                            && requester == data.PlayerId;
                    if (accepted)
                    {
                        if (held) heldButtonRequesters[data.ObjectId] = data.PlayerId;
                        else heldButtonRequesters.Remove(data.ObjectId);
                        ResolveLinkController()?.HandleHeldButtonRequest(data.ObjectId, held);
                    }
                }
                return;
            }

            if (data.Kind == KindCrumblingFloorRequest)
            {
                if (IsHost && CanPlayerAffectObject(data.PlayerId, data.ObjectId, 2.75f, false))
                {
                    ActivateCrumblingFloor(data.ObjectId, true);
                }
                return;
            }

            if (data.Kind == KindCrumblingFloorState)
            {
                if (IsHost || !IsLobbyHost(data.PlayerId)) return;
                if (!crumblingFloors.TryGetValue(data.ObjectId, out StageCrumblingFloor floor))
                {
                    RebuildCrumblingFloorEntries();
                    crumblingFloors.TryGetValue(data.ObjectId, out floor);
                }
                floor?.ApplyNetworkState(JsonUtility.FromJson<OnlineCrumblingFloorState>(data.Json));
                return;
            }

            if (data.Kind == KindDropperBoxSpawn)
            {
                if (IsHost || !IsLobbyHost(data.PlayerId))
                {
                    return;
                }
                ApplyDropperBoxSpawn(
                    data.ObjectId,
                    JsonUtility.FromJson<DropperBoxSpawnState>(data.Json));
                return;
            }

            if (data.Kind == KindDropperBoxRemove)
            {
                if (IsHost || !IsLobbyHost(data.PlayerId))
                {
                    return;
                }
                ApplyDropperBoxRemove(data.ObjectId);
                return;
            }

            if (data.Kind == KindDropperEnemySpawn)
            {
                if (IsHost || !IsLobbyHost(data.PlayerId))
                {
                    return;
                }
                ApplyDropperEnemySpawn(
                    data.ObjectId,
                    JsonUtility.FromJson<DropperEnemySpawnState>(data.Json));
                return;
            }

            if (data.Kind == KindDropperEnemyRemove)
            {
                if (!IsHost && IsLobbyHost(data.PlayerId)) ApplyDropperEnemyRemove(data.ObjectId);
                return;
            }

            if (data.Kind == KindMissileSpawn)
            {
                if (!IsHost && IsLobbyHost(data.PlayerId))
                {
                    ApplyMissileSpawn(
                        data.ObjectId,
                        JsonUtility.FromJson<MissileSpawnState>(data.Json),
                        null);
                }
                return;
            }

            if (data.Kind == KindEnemyProjectileSpawn)
            {
                if (!IsHost && IsLobbyHost(data.PlayerId))
                {
                    ApplyEnemyProjectileSpawn(
                        data.ObjectId,
                        JsonUtility.FromJson<EnemyProjectileSpawnState>(data.Json),
                        null);
                }
                return;
            }

            if (data.Kind == KindBombExplosion)
            {
                if (IsHost || !IsLobbyHost(data.PlayerId))
                {
                    return;
                }
                ApplyBombExplosion(
                    data.ObjectId,
                    JsonUtility.FromJson<BombExplosionState>(data.Json),
                    true);
                return;
            }

            if (data.Kind == KindBombArmRequest)
            {
                if (IsHost && CanPlayerAffectObject(data.PlayerId, data.ObjectId, 3.5f, true))
                {
                    ApplyBombArm(data.ObjectId);
                    bombArmedByPlayerId[data.ObjectId] = data.PlayerId;
                    SendBombArmState(data.ObjectId);
                }
                return;
            }

            if (data.Kind == KindBombArmState)
            {
                if (IsHost || !IsLobbyHost(data.PlayerId))
                {
                    return;
                }
                ApplyBombArm(data.ObjectId);
                return;
            }

            if (data.Kind == KindBombDetonateRequest)
            {
                if (IsHost && bombArmedByPlayerId.TryGetValue(data.ObjectId, out string armer)
                    && armer == data.PlayerId)
                    DetonateBombById(data.ObjectId);
                return;
            }

            if (data.Kind == KindPlacedEnemyDefeatRequest)
            {
                if (IsHost && CanPlayerAffectObject(data.PlayerId, data.ObjectId, 8f, false))
                {
                    ApplyPlacedEnemyDefeat(data.ObjectId);
                    SendPlacedEnemyDefeatState(data.ObjectId);
                }
                return;
            }

            if (data.Kind == KindPlacedEnemyDefeatState)
            {
                if (!IsHost && IsLobbyHost(data.PlayerId)) ApplyPlacedEnemyDefeat(data.ObjectId);
                return;
            }

            if (data.Kind == KindBombWallDamage)
            {
                if (IsHost || !IsLobbyHost(data.PlayerId))
                {
                    return;
                }
                BombWallDamageState state = JsonUtility.FromJson<BombWallDamageState>(data.Json);
                ApplyBombWallDamage(data.ObjectId, state);
                return;
            }

            if (data.Kind == KindCarryableRespawn)
            {
                ApplyCarryableRespawn(data);
                return;
            }

            if (data.Kind == KindTransform)
            {
                OnlineTransformGimmickState transform = JsonUtility.FromJson<OnlineTransformGimmickState>(data.Json);
                if (transform == null
                    || !OnlineManager.IsSaneVector(transform.Position, 10000f)
                    || !OnlineManager.IsSaneVector(transform.Velocity, 1000f)
                    || !(Mathf.Abs(transform.Rotation) <= 100000f)
                    || !(Mathf.Abs(transform.AngularVelocity) <= 100000f))
                {
                    return;
                }

                string transformSequenceKey = (data.PlayerId ?? string.Empty) + "|" + (data.ObjectId ?? string.Empty);
                if (data.Sequence > 0
                    && lastTransformSequenceBySenderAndObject.TryGetValue(transformSequenceKey, out int lastSequence)
                    && data.Sequence <= lastSequence)
                {
                    return;
                }
                if (IsHost)
                {
                    ownersByObjectId.TryGetValue(data.ObjectId, out string ownerId);
                    if (ownerId != data.PlayerId)
                    {
                        return;
                    }
                }
                else if (!IsLobbyHost(data.PlayerId))
                {
                    // A participant may only drive an object while the host's
                    // confirmed ownership state names that participant. This also
                    // rejects delayed unreliable transforms after a throw/release.
                    ownersByObjectId.TryGetValue(data.ObjectId, out string confirmedOwnerId);
                    if (confirmedOwnerId != data.PlayerId)
                    {
                        return;
                    }
                }

                if (data.Sequence > 0)
                {
                    lastTransformSequenceBySenderAndObject[transformSequenceKey] = data.Sequence;
                }
                ApplyTransformState(data.ObjectId, transform);
                return;
            }

            if (data.Kind == KindOwnershipRequest)
            {
                if (IsHost
                    && (!ownersByObjectId.TryGetValue(data.ObjectId, out string currentOwner)
                        || string.IsNullOrEmpty(currentOwner))
                    && CanGrantOwnership(data.ObjectId, data.PlayerId))
                {
                    GrantOwnership(data.ObjectId, data.PlayerId);
                }
                else if (IsHost)
                {
                    ownersByObjectId.TryGetValue(data.ObjectId, out string owner);
                    BroadcastOwnership(data.ObjectId, owner, Vector2.zero);
                }
                return;
            }

            if (data.Kind == KindOwnershipRelease)
            {
                if (IsHost)
                {
                    OwnershipState release = JsonUtility.FromJson<OwnershipState>(data.Json);
                    if (ownersByObjectId.TryGetValue(data.ObjectId, out string ownerId) && ownerId == data.PlayerId)
                    {
                        // The sender id validated by the host is authoritative.
                        // Do not trust a player id copied from the JSON payload.
                        if (!IsSaneOwnershipState(release)) return;
                        release.OwnerPlayerId = data.PlayerId;
                        ReleaseOwnership(data.ObjectId, release);
                    }
                }
                return;
            }

            if (data.Kind == KindOwnershipState)
            {
                if (IsHost || !IsLobbyHost(data.PlayerId)) return;
                OwnershipState state = JsonUtility.FromJson<OwnershipState>(data.Json);
                if (IsSaneOwnershipState(state)) ApplyOwnershipState(data.ObjectId, state);
            }
        }

        private static bool IsSaneOwnershipState(OwnershipState state)
        {
            return state != null
                && OnlineManager.IsSaneVector(state.ReleaseVelocity, 1000f)
                && (!state.HasReleasePose
                    || (OnlineManager.IsSaneVector(state.ReleasePosition, 10000f)
                        && Mathf.Abs(state.ReleaseRotation) <= 100000f));
        }

        private bool CanPlayerAffectObject(
            string playerId,
            string objectId,
            float allowedDistance,
            bool allowOwnedObject)
        {
            if (stageManager == null) stageManager = FindFirstObjectByType<StageManager>();
            PlayerController2D player = stageManager != null
                ? stageManager.GetOnlinePlayerController(playerId)
                : null;
            if (player == null || string.IsNullOrEmpty(objectId)) return false;

            if (allowOwnedObject)
            {
                string prefix = objectId + "/";
                foreach (KeyValuePair<string, string> pair in ownersByObjectId)
                    if (pair.Value == playerId
                        && (pair.Key == objectId
                            || pair.Key.StartsWith(prefix, System.StringComparison.Ordinal)))
                        return true;
            }

            Transform target = FindInteractionTarget(objectId);
            if (target == null) return false;
            Collider2D[] playerColliders = player.GetComponentsInChildren<Collider2D>(false);
            Collider2D[] targetColliders = target.GetComponentsInChildren<Collider2D>(false);
            float closest = Vector2.Distance(player.transform.position, target.position);
            for (int i = 0; i < playerColliders.Length; i++)
            {
                Collider2D a = playerColliders[i];
                if (a == null || !a.enabled || a.isTrigger) continue;
                for (int j = 0; j < targetColliders.Length; j++)
                {
                    Collider2D b = targetColliders[j];
                    if (b == null || !b.enabled) continue;
                    closest = Mathf.Min(closest, Mathf.Max(0f, a.Distance(b).distance));
                }
            }
            Rigidbody2D playerBody = player.GetComponent<Rigidbody2D>();
            float lagAllowance = playerBody != null
                ? Mathf.Min(2.5f, playerBody.linearVelocity.magnitude * 0.22f)
                : 0f;
            return closest <= allowedDistance + lagAllowance;
        }

        private Transform FindInteractionTarget(string objectId)
        {
            StageEditorObject[] objects = GetComponentsInChildren<StageEditorObject>(true);
            for (int i = 0; i < objects.Length; i++)
                if (objects[i] != null && objects[i].objectId == objectId)
                    return objects[i].transform;
            if (crumblingFloors.TryGetValue(objectId, out StageCrumblingFloor floor) && floor != null)
                return floor.transform;
            StageBomb[] bombs = Object.FindObjectsByType<StageBomb>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < bombs.Length; i++)
                if (bombs[i] != null && bombs[i].ObjectId == objectId) return bombs[i].transform;
            StageEnemyCharacter[] enemies = Object.FindObjectsByType<StageEnemyCharacter>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < enemies.Length; i++)
                if (enemies[i] != null && enemies[i].ObjectId == objectId) return enemies[i].transform;
            return null;
        }

        private bool IsObjectFromDifferentStage(string objectId)
        {
            if (string.IsNullOrEmpty(objectId) || objectId == "stage_snapshot") return false;
            if (stageManager == null) stageManager = FindFirstObjectByType<StageManager>();
            string currentStage = stageManager != null ? stageManager.CurrentStageId : null;
            if (string.IsNullOrEmpty(currentStage)) return false;

            int separator = objectId.IndexOf('_');
            if (separator <= 0) return false;
            string prefix = objectId.Substring(0, separator);
            int dash = prefix.IndexOf('-');
            if (dash <= 0 || dash >= prefix.Length - 1) return false;
            if (!int.TryParse(prefix.Substring(0, dash), out _)
                || !int.TryParse(prefix.Substring(dash + 1), out _)) return false;
            return prefix != currentStage && prefix != StageProgressStore.GetContentStageId(currentStage);
        }

        private void GrantOwnership(string objectId, string ownerPlayerId)
        {
            if (string.IsNullOrEmpty(objectId) || string.IsNullOrEmpty(ownerPlayerId) || !transformEntries.ContainsKey(objectId))
            {
                return;
            }

            ownersByObjectId[objectId] = ownerPlayerId;
            if (transformEntries.TryGetValue(objectId, out SyncTransformEntry entry) && entry != null)
            {
                if (ownerPlayerId != onlineManager.LocalPlayerId) entry.BeginRemoteOwnership();
                else entry.EndRemoteOwnership(Vector2.zero);
            }
            BroadcastOwnership(objectId, ownerPlayerId, Vector2.zero);
        }

        private bool CanGrantOwnership(string objectId, string playerId)
        {
            if (!transformEntries.TryGetValue(objectId, out SyncTransformEntry entry)
                || entry?.Transform == null)
            {
                return false;
            }

            StageManager stageManager = Object.FindFirstObjectByType<StageManager>();
            PlayerController2D player = stageManager != null ? stageManager.GetOnlinePlayerController(playerId) : null;
            if (player == null)
            {
                return false;
            }

            Collider2D[] playerColliders = player.GetComponentsInChildren<Collider2D>(false);
            Collider2D[] objectColliders = entry.Transform.GetComponentsInChildren<Collider2D>(false);
            float closest = float.PositiveInfinity;
            for (int i = 0; i < playerColliders.Length; i++)
            {
                Collider2D playerCollider = playerColliders[i];
                if (playerCollider == null || playerCollider.isTrigger)
                {
                    continue;
                }
                for (int j = 0; j < objectColliders.Length; j++)
                {
                    Collider2D objectCollider = objectColliders[j];
                    if (objectCollider == null || objectCollider.isTrigger)
                    {
                        continue;
                    }
                    closest = Mathf.Min(closest, Mathf.Max(0f, playerCollider.Distance(objectCollider).distance));
                }
            }

            float allowedDistance = entry.Transform.GetComponentInParent<StageGun>() != null ? 1.75f : 1.15f;
            return closest <= allowedDistance;
        }

        private void ReleaseOwnership(string objectId, OwnershipState release)
        {
            if (release == null)
            {
                release = new OwnershipState();
            }

            if (transformEntries.TryGetValue(objectId, out SyncTransformEntry entry) && entry != null)
            {
                IgnoreReleaseCollisionWithThrower(entry, release.OwnerPlayerId);
                ApplyReleasePose(entry, release);
                entry.EndRemoteOwnership(release.ReleaseVelocity);
            }

            ownersByObjectId.Remove(objectId);
            BroadcastOwnership(
                objectId,
                string.Empty,
                release.ReleaseVelocity,
                release.HasReleasePose,
                release.ReleasePosition,
                release.ReleaseRotation);
        }

        private void IgnoreReleaseCollisionWithThrower(SyncTransformEntry entry, string throwerPlayerId)
        {
            if (entry?.Transform == null || stageManager == null || string.IsNullOrEmpty(throwerPlayerId))
            {
                return;
            }

            PlayerController2D thrower = stageManager.GetOnlinePlayerController(throwerPlayerId);
            if (thrower == null) return;

            Collider2D[] objectColliders = entry.Transform.GetComponentsInChildren<Collider2D>(true);
            Collider2D[] throwerColliders = thrower.GetComponentsInChildren<Collider2D>(true);
            List<IgnoredCollisionPair> changedPairs = new List<IgnoredCollisionPair>();
            for (int i = 0; i < objectColliders.Length; i++)
            {
                Collider2D item = objectColliders[i];
                if (item == null || item.isTrigger) continue;
                for (int j = 0; j < throwerColliders.Length; j++)
                {
                    Collider2D playerCollider = throwerColliders[j];
                    if (playerCollider == null || playerCollider.isTrigger
                        || Physics2D.GetIgnoreCollision(item, playerCollider))
                    {
                        continue;
                    }

                    Physics2D.IgnoreCollision(item, playerCollider, true);
                    changedPairs.Add(new IgnoredCollisionPair
                    {
                        First = item,
                        Second = playerCollider
                    });
                }
            }

            if (changedPairs.Count > 0)
            {
                StartCoroutine(RestoreReleaseCollisionPairs(changedPairs));
            }
        }

        private static IEnumerator RestoreReleaseCollisionPairs(List<IgnoredCollisionPair> pairs)
        {
            float minimumRestoreAt = Time.time + 0.22f;
            float restoreDeadline = Time.time + 1.2f;
            while (Time.time < minimumRestoreAt
                || Time.time < restoreDeadline && AnyReleaseCollisionPairOverlaps(pairs))
            {
                yield return new WaitForFixedUpdate();
            }

            for (int i = 0; i < pairs.Count; i++)
            {
                IgnoredCollisionPair pair = pairs[i];
                if (pair?.First != null && pair.Second != null)
                {
                    Physics2D.IgnoreCollision(pair.First, pair.Second, false);
                }
            }
        }

        private static bool AnyReleaseCollisionPairOverlaps(List<IgnoredCollisionPair> pairs)
        {
            for (int i = 0; i < pairs.Count; i++)
            {
                IgnoredCollisionPair pair = pairs[i];
                if (pair?.First == null || pair.Second == null
                    || !pair.First.enabled || !pair.Second.enabled)
                {
                    continue;
                }

                if (pair.First.Distance(pair.Second).isOverlapped) return true;
            }
            return false;
        }

        private static void ApplyReleasePose(SyncTransformEntry entry, OwnershipState release)
        {
            if (entry == null || entry.Transform == null || release == null || !release.HasReleasePose)
            {
                return;
            }

            if (entry.Body != null)
            {
                entry.Body.position = release.ReleasePosition;
                entry.Body.rotation = release.ReleaseRotation;
            }
            else
            {
                entry.Transform.position = release.ReleasePosition;
                entry.Transform.rotation = Quaternion.Euler(0f, 0f, release.ReleaseRotation);
            }
            Physics2D.SyncTransforms();
        }

        private void BroadcastOwnership(
            string objectId,
            string ownerPlayerId,
            Vector2 releaseVelocity,
            bool hasReleasePose = false,
            Vector2 releasePosition = default,
            float releaseRotation = 0f)
        {
            if (!IsHost)
            {
                return;
            }

            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindOwnershipState,
                Json = JsonUtility.ToJson(new OwnershipState
                {
                    OwnerPlayerId = ownerPlayerId,
                    ReleaseVelocity = releaseVelocity,
                    HasReleasePose = hasReleasePose,
                    ReleasePosition = releasePosition,
                    ReleaseRotation = releaseRotation
                })
            });
        }

        private void BroadcastOwnershipSnapshot()
        {
            HashSet<string> lobbyPlayers = new HashSet<string>();
            OnlinePlayerInfo[] players = onlineManager?.CurrentLobby?.Players;
            if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] != null && !string.IsNullOrEmpty(players[i].PlayerId))
                    {
                        lobbyPlayers.Add(players[i].PlayerId);
                    }
                }
            }

            List<string> abandoned = new List<string>();
            foreach (KeyValuePair<string, string> pair in ownersByObjectId)
            {
                if (!lobbyPlayers.Contains(pair.Value))
                {
                    abandoned.Add(pair.Key);
                }
            }
            for (int i = 0; i < abandoned.Count; i++)
            {
                ReleaseOwnership(abandoned[i], new OwnershipState());
            }

            foreach (KeyValuePair<string, string> pair in ownersByObjectId)
            {
                BroadcastOwnership(pair.Key, pair.Value, Vector2.zero);
            }
        }

        private void ApplyOwnershipState(string objectId, OwnershipState state)
        {
            if (state == null || string.IsNullOrEmpty(state.OwnerPlayerId))
            {
                ownersByObjectId.Remove(objectId);
                pendingLocalReleases.Remove(objectId);
                ReleaseDeniedLocalCarry(objectId);
                if (transformEntries.TryGetValue(objectId, out SyncTransformEntry released) && released?.Body != null)
                {
                    ApplyReleasePose(released, state);
                    released.EndRemoteOwnership(state != null ? state.ReleaseVelocity : Vector2.zero);
                }
                return;
            }

            ownersByObjectId[objectId] = state.OwnerPlayerId;
            if (transformEntries.TryGetValue(objectId, out SyncTransformEntry entry) && entry != null)
            {
                if (state.OwnerPlayerId != onlineManager.LocalPlayerId)
                {
                    pendingLocalReleases.Remove(objectId);
                    entry.BeginRemoteOwnership();
                }
                else if (!locallyHeldObjectIds.Contains(objectId)
                    && pendingLocalReleases.TryGetValue(objectId, out OwnershipState pendingRelease))
                {
                    // The participant already threw before the host's ownership
                    // grant arrived. Preserve the throw locally and immediately
                    // repeat the release against the now-confirmed ownership.
                    entry.EndRemoteOwnership(pendingRelease.ReleaseVelocity);
                    Send(new OnlineGimmickData
                    {
                        ObjectId = objectId,
                        Kind = KindOwnershipRelease,
                        Json = JsonUtility.ToJson(pendingRelease)
                    });
                }
                else
                {
                    entry.EndRemoteOwnership(Vector2.zero);
                }
            }
            if (state.OwnerPlayerId != onlineManager.LocalPlayerId && locallyHeldObjectIds.Contains(objectId))
            {
                ReleaseDeniedLocalCarry(objectId);
            }
        }

        private void ReleaseDeniedLocalCarry(string objectId)
        {
            if (!locallyHeldObjectIds.Remove(objectId)
                || !transformEntries.TryGetValue(objectId, out SyncTransformEntry denied)
                || denied?.Transform == null)
            {
                return;
            }

            PlayerCarryController[] carriers = Object.FindObjectsByType<PlayerCarryController>(FindObjectsSortMode.None);
            for (int i = 0; i < carriers.Length; i++)
            {
                carriers[i]?.ReleaseIfHolding(denied.Transform);
            }
        }

        private void ApplyCarryableRespawn(OnlineGimmickData data)
        {
            if (IsHost || !IsLobbyHost(data.PlayerId)
                || locallyHeldObjectIds.Contains(data.ObjectId) || pendingLocalReleases.ContainsKey(data.ObjectId)
                || !transformEntries.TryGetValue(data.ObjectId, out SyncTransformEntry entry) || entry?.Transform == null)
                return;

            string sequenceKey = data.PlayerId + "|" + data.ObjectId;
            if (lastTransformSequenceBySenderAndObject.TryGetValue(sequenceKey, out int lastSequence)
                && data.Sequence <= lastSequence) return;

            var state = JsonUtility.FromJson<OnlineTransformGimmickState>(data.Json);
            var recovery = entry.Transform.GetComponent<StageCarryableFallRecovery>();
            if (state == null || recovery == null || !recovery.SnapTo(state.Position, state.Rotation)) return;
            entry.HasNetworkTarget = false;
            lastTransformSequenceBySenderAndObject[sequenceKey] = data.Sequence;
        }

        private void ApplyTransformState(string objectId, OnlineTransformGimmickState state)
        {
            if (state == null)
            {
                return;
            }

            if (!transformEntries.TryGetValue(objectId, out SyncTransformEntry entry) || entry == null || entry.Transform == null)
            {
                RebuildTransformEntries();
                if (!transformEntries.TryGetValue(objectId, out entry) || entry == null || entry.Transform == null)
                {
                    return;
                }
            }

            // While a participant is holding an object, or waiting for the host
            // to acknowledge its throw, host snapshots describe an older frame.
            // Applying them here cancels the carried position or release speed.
            if (locallyHeldObjectIds.Contains(objectId)
                || pendingLocalReleases.ContainsKey(objectId))
            {
                return;
            }

            entry.Transform.gameObject.SetActive(state.Active);
            ownersByObjectId.TryGetValue(objectId, out string ownerId);
            bool remotelyOwned = !string.IsNullOrEmpty(ownerId)
                && ownerId != onlineManager.LocalPlayerId;
            if (remotelyOwned)
            {
                entry.BeginRemoteOwnership();
                entry.SetNetworkTarget(state);
                return;
            }
            if (ShouldAskHost)
            {
                // Host snapshots are authoritative for every object that is not
                // currently controlled by this participant. Switch its body to
                // a kinematic display proxy and interpolate instead of applying
                // teleport corrections to a second local physics simulation.
                // An unowned weapon must keep its collider so this participant's
                // pickup query can find it. Colliders are disabled only after an
                // actual remote owner has been confirmed.
                entry.BeginRemoteOwnership(false);
                entry.SetNetworkTarget(state);
                return;
            }

            if (entry.Body != null)
            {
                entry.Body.position = state.Position;
                entry.Body.rotation = state.Rotation;
                entry.Body.linearVelocity = state.Velocity;
                entry.Body.angularVelocity = state.AngularVelocity;
            }
            else
            {
                entry.Transform.position = state.Position;
                entry.Transform.rotation = Quaternion.Euler(0f, 0f, state.Rotation);
            }
        }

        private StageGimmickLinkController ResolveLinkController()
        {
            if (linkController == null)
            {
                linkController = GetComponent<StageGimmickLinkController>();
            }

            return linkController;
        }

        private void Send(OnlineGimmickData data)
        {
            if (onlineManager == null || data == null)
            {
                return;
            }

            data.Sequence = ++sequence;
            onlineManager.SendGimmickData(data);
        }

        private void RebuildTransformEntries()
        {
            transformEntries.Clear();
            StageEditorObject[] objects = GetComponentsInChildren<StageEditorObject>(true);
            for (int i = 0; i < objects.Length; i++)
            {
                StageEditorObject stageObject = objects[i];
                if (stageObject == null || string.IsNullOrEmpty(stageObject.objectId))
                {
                    continue;
                }

                AddRigidbodiesForObject(stageObject);
            }
            foreach (StageFlashlight flashlight in GetComponentsInChildren<StageFlashlight>(true))
                RegisterRuntimeObject(flashlight.transform);
        }

        private void RebuildCrumblingFloorEntries()
        {
            crumblingFloors.Clear();
            StageCrumblingFloor[] floors = GetComponentsInChildren<StageCrumblingFloor>(true);
            for (int i = 0; i < floors.Length; i++)
            {
                StageCrumblingFloor floor = floors[i];
                if (floor != null && !string.IsNullOrEmpty(floor.ObjectId))
                {
                    crumblingFloors[floor.ObjectId] = floor;
                }
            }
        }

        private void ActivateCrumblingFloor(string objectId, bool broadcast)
        {
            if (!crumblingFloors.TryGetValue(objectId, out StageCrumblingFloor floor) || floor == null)
            {
                RebuildCrumblingFloorEntries();
                if (!crumblingFloors.TryGetValue(objectId, out floor) || floor == null)
                {
                    return;
                }
            }

            floor.TriggerAuthoritatively();
            if (broadcast)
            {
                BroadcastCrumblingFloorState(floor);
            }
        }

        private void BroadcastCrumblingFloorStates()
        {
            foreach (StageCrumblingFloor floor in crumblingFloors.Values)
            {
                if (floor != null)
                {
                    BroadcastCrumblingFloorState(floor);
                }
            }
        }

        private void BroadcastCrumblingFloorState(StageCrumblingFloor floor)
        {
            if (floor == null || !IsOnlineActive || !IsHost)
            {
                return;
            }

            Send(new OnlineGimmickData
            {
                ObjectId = floor.ObjectId,
                Kind = KindCrumblingFloorState,
                Json = JsonUtility.ToJson(floor.CreateNetworkState())
            });
        }

        private GameObject ApplyDropperBoxSpawn(string objectId, DropperBoxSpawnState state)
        {
            if (state == null || string.IsNullOrEmpty(objectId))
            {
                return null;
            }

            if (dropperBoxes.TryGetValue(objectId, out GameObject existing) && existing != null)
            {
                dropperBoxStates[objectId] = state;
                return existing;
            }

            if (objectFactory == null)
            {
                objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
            }
            if (objectFactory == null)
            {
                return null;
            }

            StageObjectType type = (StageObjectType)state.BoxType;
            GameObject spawned = objectFactory.CreateDroppedBox(
                type,
                objectId,
                state.Position,
                state.Size,
                transform,
                state.FuseSeconds > 0f ? state.FuseSeconds : 5f);
            if (spawned == null)
            {
                return null;
            }

            spawned.transform.rotation = Quaternion.Euler(0f, 0f, state.Rotation);
            Vector2 scale = state.Scale.x > 0f && state.Scale.y > 0f
                ? state.Scale
                : Vector2.one * Mathf.Max(0.5f, state.Size);
            spawned.transform.localScale = new Vector3(scale.x, scale.y, 1f);
            Rigidbody2D spawnedBody = spawned.GetComponent<Rigidbody2D>();
            if (spawnedBody != null)
            {
                spawnedBody.linearVelocity = state.LaunchVelocity;
            }

            dropperBoxes[objectId] = spawned;
            dropperBoxStates[objectId] = state;
            StageEditorObject marker = spawned.GetComponent<StageEditorObject>();
            if (marker != null)
            {
                AddRigidbodiesForObject(marker);
            }
            return spawned;
        }

        private void ApplyDropperBoxRemove(string objectId)
        {
            dropperBoxStates.Remove(objectId);
            if (dropperBoxes.TryGetValue(objectId, out GameObject spawned) && spawned != null)
            {
                Destroy(spawned);
            }
            dropperBoxes.Remove(objectId);

            string prefix = objectId + "/";
            List<string> transformIds = new List<string>();
            foreach (string transformId in transformEntries.Keys)
            {
                if (transformId.StartsWith(prefix, System.StringComparison.Ordinal))
                {
                    transformIds.Add(transformId);
                }
            }
            for (int i = 0; i < transformIds.Count; i++)
            {
                transformEntries.Remove(transformIds[i]);
                ownersByObjectId.Remove(transformIds[i]);
                locallyHeldObjectIds.Remove(transformIds[i]);
            }
        }

        private void BroadcastDropperBoxSnapshot()
        {
            if (!IsOnlineActive || !IsHost)
            {
                return;
            }

            foreach (KeyValuePair<string, DropperBoxSpawnState> pair in dropperBoxStates)
            {
                if (dropperBoxes.TryGetValue(pair.Key, out GameObject spawned) && spawned != null)
                {
                    SendDropperBoxSpawn(pair.Key, pair.Value);
                }
            }
        }

        private void SendDropperBoxSpawn(string objectId, DropperBoxSpawnState state)
        {
            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindDropperBoxSpawn,
                Json = JsonUtility.ToJson(state)
            });
        }

        private GameObject ApplyDropperEnemySpawn(string objectId, DropperEnemySpawnState state)
        {
            if (state == null || string.IsNullOrEmpty(objectId)) return null;
            if (dropperEnemies.TryGetValue(objectId, out GameObject existing) && existing != null)
            {
                dropperEnemyStates[objectId] = state;
                return existing;
            }
            if (defeatedPlacedEnemies.Contains(objectId)) return null;
            if (objectFactory == null) objectFactory = Object.FindFirstObjectByType<StageObjectFactory>();
            if (objectFactory == null) return null;

            GameObject spawned = objectFactory.CreateSpawnedEnemy(
                (StageObjectType)state.EnemyType,
                objectId,
                state.Position,
                state.Size,
                transform,
                state.Speed,
                state.Facing);
            if (spawned == null) return null;
            Rigidbody2D body = spawned.GetComponent<Rigidbody2D>();
            if (body != null) body.linearVelocity = state.LaunchVelocity;
            dropperEnemies[objectId] = spawned;
            dropperEnemyStates[objectId] = state;
            StageEditorObject marker = spawned.GetComponent<StageEditorObject>();
            if (marker != null) AddRigidbodiesForObject(marker);
            return spawned;
        }

        private void BroadcastDropperEnemySnapshot()
        {
            if (!IsOnlineActive || !IsHost) return;
            foreach (KeyValuePair<string, DropperEnemySpawnState> pair in dropperEnemyStates)
            {
                if (dropperEnemies.TryGetValue(pair.Key, out GameObject spawned)
                    && spawned != null
                    && spawned.activeInHierarchy)
                {
                    SendDropperEnemySpawn(pair.Key, pair.Value);
                }
            }
        }

        private void ApplyDropperEnemyRemove(string objectId)
        {
            dropperEnemyStates.Remove(objectId);
            if (dropperEnemies.TryGetValue(objectId, out GameObject spawned) && spawned != null)
            {
                Destroy(spawned);
            }
            dropperEnemies.Remove(objectId);
            transformEntries.Remove(objectId + "/.");
            ownersByObjectId.Remove(objectId + "/.");
            locallyHeldObjectIds.Remove(objectId + "/.");
        }

        private void SendDropperEnemySpawn(string objectId, DropperEnemySpawnState state)
        {
            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindDropperEnemySpawn,
                Json = JsonUtility.ToJson(state)
            });
        }

        private StageMissileProjectile ApplyMissileSpawn(
            string launcherObjectId,
            MissileSpawnState state,
            Transform knownLauncher)
        {
            if (state == null) return null;
            Transform launcher = knownLauncher;
            if (launcher == null && !string.IsNullOrEmpty(launcherObjectId))
            {
                StageEditorObject[] markers = Object.FindObjectsByType<StageEditorObject>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                for (int i = 0; i < markers.Length; i++)
                {
                    if (markers[i] != null && markers[i].objectId == launcherObjectId)
                    {
                        launcher = markers[i].transform;
                        break;
                    }
                }
            }
            StageMissileProjectile projectile = StageMissileProjectile.Create(
                transform,
                launcher,
                state.Position,
                state.Direction,
                state.Speed);
            if (projectile != null) GameSfx.PlayAt(SfxId.MissileLaunch, state.Position, 1.05f);
            return projectile;
        }

        private void ApplyEnemyProjectileSpawn(
            string sourceObjectId,
            EnemyProjectileSpawnState state,
            StageEnemyCharacter knownSource)
        {
            if (state == null) return;
            StageEnemyCharacter source = knownSource;
            if (source == null)
            {
                StageEnemyCharacter[] enemies = Object.FindObjectsByType<StageEnemyCharacter>(
                    FindObjectsInactive.Exclude,
                    FindObjectsSortMode.None);
                for (int i = 0; i < enemies.Length; i++)
                {
                    if (enemies[i] != null && enemies[i].ObjectId == sourceObjectId)
                    {
                        source = enemies[i];
                        break;
                    }
                }
            }
            StageEnemyProjectile.Create(transform, source, state.Position, state.Direction, state.Size);
        }

        private void ApplyBombExplosion(string objectId, BombExplosionState state, bool applyGameplay)
        {
            if (state == null || string.IsNullOrEmpty(objectId) || !appliedBombExplosions.Add(objectId))
            {
                return;
            }

            StageBomb[] bombs = Object.FindObjectsByType<StageBomb>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < bombs.Length; i++)
            {
                if (bombs[i] != null && bombs[i].ObjectId == objectId)
                {
                    bombs[i].ApplyNetworkExplosion(state.Position, state.Radius, applyGameplay);
                    break;
                }
            }

            dropperBoxStates.Remove(objectId);
            dropperBoxes.Remove(objectId);
            armedPickupBombs.Remove(objectId);
            bombArmedByPlayerId.Remove(objectId);
        }

        private void ApplyBombArm(string objectId)
        {
            if (string.IsNullOrEmpty(objectId))
            {
                return;
            }
            armedPickupBombs.Add(objectId);
            StageBomb[] bombs = Object.FindObjectsByType<StageBomb>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < bombs.Length; i++)
            {
                if (bombs[i] != null && bombs[i].ObjectId == objectId)
                {
                    bombs[i].ArmFromNetwork();
                    return;
                }
            }
        }

        private void DetonateBombById(string objectId)
        {
            if (string.IsNullOrEmpty(objectId)) return;
            StageBomb[] bombs = Object.FindObjectsByType<StageBomb>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < bombs.Length; i++)
            {
                StageBomb bomb = bombs[i];
                if (bomb == null || bomb.HasExploded || bomb.ObjectId != objectId) continue;
                DetonateBomb(objectId, bomb.transform.position, bomb.BlastRadius);
                return;
            }
        }

        private void ApplyBombWallDamage(string objectId, BombWallDamageState state)
        {
            if (state == null)
            {
                return;
            }
            StageBombBreakableWall[] walls = Object.FindObjectsByType<StageBombBreakableWall>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < walls.Length; i++)
            {
                if (walls[i] != null && walls[i].ObjectId == objectId)
                {
                    walls[i].ApplyNetworkDamage(state.Hits, state.BlastCenter);
                    return;
                }
            }
        }

        private void BroadcastBombSnapshot()
        {
            if (!IsOnlineActive || !IsHost)
            {
                return;
            }

            foreach (KeyValuePair<string, BombExplosionState> pair in explodedPlacedBombs)
            {
                SendBombExplosion(pair.Key, pair.Value);
            }
            foreach (KeyValuePair<string, BombWallDamageState> pair in bombWallDamageStates)
            {
                Send(new OnlineGimmickData
                {
                    ObjectId = pair.Key,
                    Kind = KindBombWallDamage,
                    Json = JsonUtility.ToJson(pair.Value)
                });
            }
            foreach (string objectId in armedPickupBombs)
            {
                SendBombArmState(objectId);
            }
        }

        private void SendBombExplosion(string objectId, BombExplosionState state)
        {
            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindBombExplosion,
                Json = JsonUtility.ToJson(state)
            });
        }

        private void SendBombArmState(string objectId)
        {
            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindBombArmState,
                Json = "{}"
            });
        }

        private bool TryGetSyncId(Transform target, out string id)
        {
            id = null;
            if (target == null)
            {
                return false;
            }
            if (target.TryGetComponent(out StageFlashlight flashlight))
            {
                id = flashlight.NetworkId;
                return transformEntries.ContainsKey(id);
            }

            StageEditorObject stageObject = target.GetComponentInParent<StageEditorObject>();
            Rigidbody2D body = target.GetComponent<Rigidbody2D>();
            if (stageObject == null || body == null || string.IsNullOrEmpty(stageObject.objectId))
            {
                return false;
            }

            id = stageObject.objectId + "/" + GetRelativePath(stageObject.transform, body.transform);
            return transformEntries.ContainsKey(id);
        }

        private void AddRigidbodiesForObject(StageEditorObject stageObject)
        {
            Rigidbody2D[] bodies = stageObject.GetComponentsInChildren<Rigidbody2D>(true);
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody2D body = bodies[i];
                if (body == null)
                {
                    continue;
                }

                string id = stageObject.objectId + "/" + GetRelativePath(stageObject.transform, body.transform);
                bool hostDrivenPlatform = stageObject.type == StageObjectType.MovingPlatform
                    || stageObject.type == StageObjectType.MovingOneWayPlatform
                    || stageObject.type == StageObjectType.Elevator
                    || IsPlacedEnemyType(stageObject.type);
                transformEntries[id] = new SyncTransformEntry(body.transform, body, hostDrivenPlatform);
            }
        }

        private static bool IsPlacedEnemyType(StageObjectType type)
        {
            return type == StageObjectType.EnemyWalker
                || type == StageObjectType.EnemyJumper
                || type == StageObjectType.EnemyCharger
                || type == StageObjectType.EnemyFlyer
                || type == StageObjectType.EnemyShooter
                || type == StageObjectType.EnemyFlyerZigzag
                || type == StageObjectType.EnemyFlyerOrbit
                || type == StageObjectType.EnemyBomber;
        }

        private void ApplyPlacedEnemyDefeat(string objectId)
        {
            if (string.IsNullOrEmpty(objectId)) return;
            defeatedPlacedEnemies.Add(objectId);
            StageEnemyCharacter[] enemies = Object.FindObjectsByType<StageEnemyCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] != null && enemies[i].ObjectId == objectId)
                {
                    enemies[i].ApplyDefeated();
                    return;
                }
            }
        }

        private void SendPlacedEnemyDefeatState(string objectId)
        {
            Send(new OnlineGimmickData
            {
                ObjectId = objectId,
                Kind = KindPlacedEnemyDefeatState,
                Json = "{}"
            });
        }

        private void BroadcastPlacedEnemySnapshot()
        {
            foreach (string objectId in defeatedPlacedEnemies) SendPlacedEnemyDefeatState(objectId);
        }

        private static string GetRelativePath(Transform root, Transform target)
        {
            if (root == null || target == null || root == target)
            {
                return ".";
            }

            Stack<string> names = new Stack<string>();
            Transform current = target;
            while (current != null && current != root)
            {
                names.Push(current.name);
                current = current.parent;
            }

            return names.Count == 0 ? "." : string.Join("/", names.ToArray());
        }

        private bool IsLocalHost()
        {
            if (onlineManager == null || onlineManager.CurrentLobby == null || onlineManager.CurrentLobby.Players == null)
            {
                return false;
            }

            string localId = onlineManager.LocalPlayerId;
            OnlinePlayerInfo[] players = onlineManager.CurrentLobby.Players;
            for (int i = 0; i < players.Length; i++)
            {
                OnlinePlayerInfo player = players[i];
                if (player != null && player.IsHost && player.PlayerId == localId)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsLobbyHost(string playerId)
        {
            if (onlineManager != null && onlineManager.IsHostPlayer(playerId))
            {
                trustedHostPlayerId = playerId;
                return true;
            }
            OnlinePlayerInfo[] players = onlineManager?.CurrentLobby?.Players;
            if (string.IsNullOrEmpty(playerId))
            {
                return false;
            }

            if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] == null || !players[i].IsHost
                        || string.IsNullOrEmpty(players[i].PlayerId)) continue;
                    trustedHostPlayerId = players[i].PlayerId;
                    break;
                }
            }
            return playerId == trustedHostPlayerId;
        }

        private void RefreshTrustedHostPlayerId()
        {
            OnlinePlayerInfo[] players = onlineManager?.CurrentLobby?.Players;
            if (players == null) return;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null && players[i].IsHost
                    && !string.IsNullOrEmpty(players[i].PlayerId))
                {
                    trustedHostPlayerId = players[i].PlayerId;
                    return;
                }
            }
        }

        private sealed class SyncTransformEntry
        {
            public readonly Transform Transform;
            public readonly Rigidbody2D Body;
            public readonly bool IsHostDrivenPlatform;
            public bool HasSentState;
            public Vector2 LastPosition;
            public Vector2 LastVelocity;
            public float LastRotation;
            public float LastAngularVelocity;
            public bool LastActive;
            public float LastSentTime;
            public bool HasNetworkTarget;
            private Vector2 networkPosition;
            private Vector2 networkVelocity;
            private float networkRotation;
            private float networkAngularVelocity;
            private float networkReceivedAt;
            private bool remoteOwnershipActive;
            private bool remoteWeaponCollidersDisabled;
            private RigidbodyType2D bodyTypeBeforeRemoteOwnership;
            private float gravityBeforeRemoteOwnership;
            private bool freezeRotationBeforeRemoteOwnership;
            private readonly bool isDenseChallengeCrate;
            private readonly Collider2D[] remoteWeaponColliders;
            private readonly bool[] remoteWeaponColliderStates;

            public SyncTransformEntry(Transform transform, Rigidbody2D body, bool isHostDrivenPlatform)
            {
                Transform = transform;
                Body = body;
                IsHostDrivenPlatform = isHostDrivenPlatform;
                isDenseChallengeCrate = transform != null && transform.TryGetComponent(out StageValueCrate crate)
                    && (crate.IsSlimeArenaCrate || crate.IsCoinCrusherCrate);
                bool collisionlessWeapon = transform != null
                    && (transform.GetComponentInParent<StageGun>() != null
                        || transform.GetComponentInParent<StageBazooka>() != null
                        || transform.GetComponentInParent<StageFlashlight>() != null);
                remoteWeaponColliders = collisionlessWeapon
                    ? transform.GetComponentsInChildren<Collider2D>(true)
                    : new Collider2D[0];
                remoteWeaponColliderStates = new bool[remoteWeaponColliders.Length];
            }

            public void SetNetworkTarget(OnlineTransformGimmickState state)
            {
                networkPosition = state.Position;
                networkVelocity = state.Velocity;
                networkRotation = state.Rotation;
                networkAngularVelocity = state.AngularVelocity;
                networkReceivedAt = Time.unscaledTime;
                HasNetworkTarget = true;
            }

            public void BeginRemoteOwnership(bool disableWeaponColliders = true)
            {
                if (Body == null)
                {
                    return;
                }

                if (!remoteOwnershipActive)
                {
                    remoteOwnershipActive = true;
                    bodyTypeBeforeRemoteOwnership = Body.bodyType;
                    gravityBeforeRemoteOwnership = Body.gravityScale;
                    freezeRotationBeforeRemoteOwnership = Body.freezeRotation;
                    Body.bodyType = RigidbodyType2D.Kinematic;
                    Body.gravityScale = 0f;
                    Body.linearVelocity = Vector2.zero;
                    Body.angularVelocity = 0f;
                }
                // The owning client disables a held weapon's colliders. Mirror
                // that state on every replica; a kinematic bazooka collider can
                // otherwise push the carrier chain or strike the jump pad first.
                if (disableWeaponColliders && !remoteWeaponCollidersDisabled)
                {
                    for (int i = 0; i < remoteWeaponColliders.Length; i++)
                    {
                        Collider2D collider = remoteWeaponColliders[i];
                        remoteWeaponColliderStates[i] = collider != null && collider.enabled;
                        if (collider != null) collider.enabled = false;
                    }
                    remoteWeaponCollidersDisabled = true;
                }
            }

            public void EndRemoteOwnership(Vector2 releaseVelocity)
            {
                if (Body == null)
                {
                    HasNetworkTarget = false;
                    return;
                }

                if (remoteOwnershipActive)
                {
                    Body.bodyType = bodyTypeBeforeRemoteOwnership;
                    Body.gravityScale = gravityBeforeRemoteOwnership;
                    Body.freezeRotation = freezeRotationBeforeRemoteOwnership;
                    if (remoteWeaponCollidersDisabled)
                    {
                        for (int i = 0; i < remoteWeaponColliders.Length; i++)
                            if (remoteWeaponColliders[i] != null)
                                remoteWeaponColliders[i].enabled = remoteWeaponColliderStates[i];
                        remoteWeaponCollidersDisabled = false;
                    }
                    remoteOwnershipActive = false;
                }
                Body.linearVelocity = releaseVelocity;
                Body.angularVelocity = 0f;
                HasNetworkTarget = false;
            }

            public void ApplyNetworkTarget(float deltaTime)
            {
                if (Transform == null)
                {
                    return;
                }

                float age = Mathf.Clamp(Time.unscaledTime - networkReceivedAt, 0f, 0.12f);
                Vector2 predictedPosition = networkPosition + networkVelocity * age;
                float predictedRotation = networkRotation + networkAngularVelocity * age;
                Vector2 currentPosition = Body != null ? Body.position : (Vector2)Transform.position;
                float currentRotation = Body != null ? Body.rotation : Transform.eulerAngles.z;
                float positionError = Vector2.Distance(currentPosition, predictedPosition);
                float blend = positionError > 3f
                    ? 1f
                    : 1f - Mathf.Exp(-22f * Mathf.Max(0.001f, deltaTime));
                Vector2 nextPosition = Vector2.Lerp(currentPosition, predictedPosition, blend);
                float nextRotation = Mathf.LerpAngle(currentRotation, predictedRotation, blend);

                if (Body != null)
                {
                    // Dense moving crate piles retain collision on guests. A
                    // large snapshot correction in one step can launch a player
                    // that happens to touch the kinematic crate.
                    if (isDenseChallengeCrate)
                    {
                        nextPosition = Vector2.MoveTowards(currentPosition, nextPosition, 62f * deltaTime);
                        nextRotation = Mathf.MoveTowardsAngle(currentRotation, nextRotation, 960f * deltaTime);
                    }
                    Body.MovePosition(nextPosition);
                    Body.MoveRotation(nextRotation);
                }
                else
                {
                    Transform.position = nextPosition;
                    Transform.rotation = Quaternion.Euler(0f, 0f, nextRotation);
                }
            }
        }
    }
}

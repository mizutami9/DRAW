#if !EOS_DISABLE
using System;
using System.Collections.Generic;
using System.Text;
using Epic.OnlineServices;
using Epic.OnlineServices.Connect;
using Epic.OnlineServices.Lobby;
using Epic.OnlineServices.P2P;
using PlayEveryWare.EpicOnlineServices;
using UnityEngine;

namespace DrawBody.Prototype
{
    internal sealed class EosOnlineBackend : IOnlineBackend
    {
        private const string SocketName = "drawbody";
        private const string MessageReady = "ready";
        private const string MessageStart = "start";
        private const string MessageState = "state";
        private const string MessageBody = "body";
        private const string MessageBodyChunk = "body_chunk";
        private const string MessageFragment = "fragment";
        private const string MessageCarry = "carry";
        private const string MessageStageSelect = "stage_select";
        private const string MessageSessionSync = "session_sync";
        private const string MessageSessionSyncRequest = "session_sync_request";
        private const string MessageGimmick = "gimmick";
        private const string MessageJoinProof = "join_proof";
        private const string RoomCodeAttributeKey = "roomCodeHash";
        private const string BuildFingerprintAttributeKey = "buildFingerprint";
        private const string RandomMatchAttributeKey = "matchType";
        private const string RandomMatchAttributeValue = "drawbody-random-v1";
        private const string RoomCodeAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        private const int RoomCodeMaxCreateAttempts = 5;
        private const int RoomCreateTransientRetries = 4;
        private const int RandomMatchSearchRetries = 3;
        private const int BodyChunkRawBytes = 700;
        private const int MaxP2PPacketBytes = 1170;
        private const int FragmentRawBytes = 780;
        private const int MaxFragmentCount = 2048;
        private const int MaxReassembledBytes = FragmentRawBytes * MaxFragmentCount;
        private const byte ReliableChannel = 0;
        private const byte RealtimeStateChannel = 1;
        private const byte RealtimeGimmickChannel = 2;
        private const byte BodyChannel = 3;
        private const byte ReliableGimmickChannel = 4;
        private const float LobbyRefreshInterval = 1.5f;
        private const float SessionSyncInterval = 0.75f;
        private const float HostSilenceRecoverySeconds = 6f;
        private const float HostRecoveryRetrySeconds = 8f;
        private const int SessionModeLobby = 0;
        private const int SessionModeStageSelect = 1;
        private const int SessionModePlaying = 2;

        private readonly List<ProductUserId> peers = new List<ProductUserId>();
        private readonly Queue<Action> mainThreadActions = new Queue<Action>();
        private readonly Dictionary<string, bool> readyByPlayerId = new Dictionary<string, bool>();
        private readonly Dictionary<string, float> lastPeerPacketAt = new Dictionary<string, float>();
        private readonly Dictionary<string, BodyChunkAssembly> bodyChunkAssemblies = new Dictionary<string, BodyChunkAssembly>();
        private readonly Dictionary<string, FragmentAssembly> fragmentAssemblies = new Dictionary<string, FragmentAssembly>();
        private readonly Dictionary<string, int> playerSlotsById = new Dictionary<string, int>();
        private readonly HashSet<string> verifiedPrivatePeers = new HashSet<string>(StringComparer.Ordinal);
        private int nextBodyTransferId;
        private int nextFragmentTransferId;

        private sealed class BodyChunkAssembly
        {
            public byte[][] Chunks;
            public int Received;
        }

        private sealed class FragmentAssembly
        {
            public byte[][] Chunks;
            public int Received;
            public int ReceivedBytes;
            public float CreatedAt;
        }

        [Serializable]
        private sealed class SessionSyncPayload
        {
            public int Mode;
            public string StageId;
            public int StageRevision;
            public int RetryRevision;
            public OnlinePlayerInfo[] Players;
        }

        // EOS P2P packets are limited to 1170 bytes. OnlinePlayerState is sent
        // many times per second and its descriptive JSON field names pushed a
        // normal two-player snapshot beyond that limit. Keep the public model
        // readable, but use compact field names only on the realtime wire.
        [Serializable]
        private sealed class RealtimePlayerStatePayload
        {
            public string a, b, d, e, f, i, m, n, al, am, an, ar;
            public int c, g, h, j, k, l, r, z, aa, ai, aj, ap, as_;
            public Vector2 o, p, ad, ao;
            public float q, ae, af, ag, ah, ak;
            public bool s, t, u, v, w, x, y, ab, ac, aq;

            public static RealtimePlayerStatePayload FromState(OnlinePlayerState state)
            {
                return new RealtimePlayerStatePayload
                {
                    a = state.PlayerId,
                    b = state.ConnectionId,
                    c = state.LocalPlayerIndex,
                    d = state.InputDevice,
                    e = state.ContentFingerprint,
                    f = state.StageId,
                    g = state.StageRevision,
                    h = state.RetryRevision,
                    i = state.DisplayName,
                    j = state.Sequence,
                    k = state.PlayerSlot,
                    l = state.BodyRevision,
                    m = state.BodyHash,
                    n = state.BodySpecies,
                    o = state.Position,
                    p = state.Velocity,
                    q = state.Rotation,
                    r = state.FacingDirection,
                    s = state.Redrawing,
                    t = state.Respawning,
                    u = state.Eliminated,
                    v = state.TurtleShelled,
                    w = state.Grounded,
                    x = state.WallSticking,
                    y = state.Gliding,
                    z = state.JumpSequence,
                    aa = state.LandingSequence,
                    ab = state.HardLanding,
                    ac = state.AimingWeapon,
                    ad = state.AimDirection,
                    ae = state.SpeedBoostMultiplier,
                    af = state.SpeedBoostRemaining,
                    ag = state.RespawnRemaining,
                    ah = state.RespawnGraceRemaining,
                    ai = state.EmoteId,
                    aj = state.EmoteSequence,
                    ak = state.EmoteRemaining,
                    al = state.SlimeAttachedToPlayerId,
                    am = state.CarriedPlayerId,
                    an = state.CarryAction,
                    ao = state.CarryOffset,
                    ap = state.CarryEventSequence,
                    aq = state.HumanCarryStruggling,
                    ar = state.LastAppliedThrowCarrierId,
                    as_ = state.LastAppliedThrowSequence
                };
            }

            public OnlinePlayerState ToState()
            {
                return new OnlinePlayerState
                {
                    PlayerId = a,
                    ConnectionId = b,
                    LocalPlayerIndex = c,
                    InputDevice = d,
                    ContentFingerprint = e,
                    StageId = f,
                    StageRevision = g,
                    RetryRevision = h,
                    DisplayName = i,
                    Sequence = j,
                    PlayerSlot = k,
                    BodyRevision = l,
                    BodyHash = m,
                    BodySpecies = n,
                    Position = o,
                    Velocity = p,
                    Rotation = q,
                    FacingDirection = r,
                    Redrawing = s,
                    Respawning = t,
                    Eliminated = u,
                    TurtleShelled = v,
                    Grounded = w,
                    WallSticking = x,
                    Gliding = y,
                    JumpSequence = z,
                    LandingSequence = aa,
                    HardLanding = ab,
                    AimingWeapon = ac,
                    AimDirection = ad,
                    SpeedBoostMultiplier = ae,
                    SpeedBoostRemaining = af,
                    RespawnRemaining = ag,
                    RespawnGraceRemaining = ah,
                    EmoteId = ai,
                    EmoteSequence = aj,
                    EmoteRemaining = ak,
                    SlimeAttachedToPlayerId = al,
                    CarriedPlayerId = am,
                    CarryAction = an,
                    CarryOffset = ao,
                    CarryEventSequence = ap,
                    HumanCarryStruggling = aq,
                    LastAppliedThrowCarrierId = ar,
                    LastAppliedThrowSequence = as_
                };
            }
        }
        private LobbyInterface lobbyInterface;
        private P2PInterface p2pInterface;
        private ConnectInterface connectInterface;
        private ProductUserId localUserId;
        private ProductUserId hostPeer;
        private string lobbyId;
        private bool isHost;
        private bool triedCreateDeviceId;
        private bool loggingInWithSteam;
        private bool shuttingDown;
        private bool roomRequiresProof;
        private bool hadRemoteHost;
        private string hostRoomCode;
        private ulong lobbyMemberStatusNotificationId;
        private ulong lobbyUpdateNotificationId;
        private ulong p2pConnectionRequestNotificationId;
        private ulong connectAuthExpirationNotificationId;
        private SocketId socketId;
        private float nextLobbyRefreshAt;
        private float nextSessionSyncAt;
        private float nextHostP2PRecoveryAt;
        private float nextSendFailureLogAt;
        private int sessionMode;
        private int stageRevision;
        private int retryRevision;
        private int lastAppliedSessionMode = -1;
        private int lastAppliedStageRevision = -1;
        private int lastAppliedRetryRevision = -1;
        private int randomMatchOperation;
        private int roomJoinOperation;
        private int roomCreateOperation;
        private int scheduledRoomCreateOperation;
        private int scheduledRoomCreateRetries;
        private string scheduledRoomCreateName;
        private int scheduledRoomCreateMaxPlayers;
        private bool scheduledRoomCreatePrivate;
        private float scheduledRoomCreateAt = -1f;
        private int scheduledRandomSearchOperation;
        private int scheduledRandomSearchRetries;
        private float scheduledRandomSearchAt = -1f;
        private int authenticationRecoveryAttempts;
        private int localMembershipMissingRefreshes;
        private Action pendingAuthenticationRecovery;
        private bool connectLoginInProgress;
        private bool preserveSessionDuringAuthentication;
        private int proactiveAuthenticationAttempts;
        private float nextAuthenticationRetryAt = -1f;

        public event Action<OnlineConnectionState, OnlineLobbyInfo, string> StateChanged;
        public event Action<OnlinePlayerState> PlayerStateReceived;
        public event Action<OnlineBodyData> BodyDataReceived;
        public event Action<OnlineCarryData> CarryDataReceived;
        public event Action<OnlineGimmickData> GimmickDataReceived;
        public OnlineConnectionState State { get; private set; }
        public OnlineLobbyInfo CurrentLobby { get; private set; }
        public string LocalPlayerId => localUserId != null ? localUserId.ToString() : "eos-local";

        public void Initialize()
        {
            shuttingDown = false;
            socketId = new SocketId { SocketName = SocketName };
            EnsureEosManager();
            SetState(OnlineConnectionState.Offline, null, LocalizationManager.T("online_eos_initialized"));
        }

        public void Login()
        {
            BeginAuthentication(false);
        }

        private void BeginAuthentication(bool preserveSession)
        {
            if (shuttingDown || connectLoginInProgress)
            {
                return;
            }

            EnsureEosManager();
            preserveSessionDuringAuthentication = preserveSession;
            if (!preserveSession)
            {
                SetState(OnlineConnectionState.LoggingIn, null, LocalizationManager.T("online_eos_login"));
            }

            try
            {
                triedCreateDeviceId = false;
                connectInterface = EOSManager.Instance.GetEOSConnectInterface();
                if (connectInterface == null)
                {
                    HandleAuthenticationFailure(
                        LocalizationManager.T("online_eos_connect_not_ready"));
                    return;
                }

                connectLoginInProgress = true;
#if NICO_DRAW_STEAM && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
                if (SteamPlatformAuth.IsAvailable)
                {
                    LoginWithSteam();
                }
                else
                {
                    HandleAuthenticationFailure(
                        LocalizationManager.T("online_steam_not_running"));
                }
#else
                LoginWithDeviceId();
#endif
            }
            catch (Exception ex)
            {
                HandleAuthenticationFailure(ex.Message);
            }
        }

        public void Tick()
        {
            if (shuttingDown)
            {
                return;
            }

            lock (mainThreadActions)
            {
                while (mainThreadActions.Count > 0)
                {
                    mainThreadActions.Dequeue()?.Invoke();
                }
            }

            PumpP2P();
            if (!connectLoginInProgress
                && nextAuthenticationRetryAt >= 0f
                && Time.unscaledTime >= nextAuthenticationRetryAt)
            {
                nextAuthenticationRetryAt = -1f;
                BeginProactiveAuthenticationRefresh(localUserId);
            }
            TickSessionRecovery();
            TickRandomMatchSearch();
            TickRoomCreateRetry();
        }

        public void Shutdown()
        {
            shuttingDown = true;
            RemoveNotifications();
            CloseP2PConnections();

            if (lobbyInterface != null && localUserId != null && !string.IsNullOrEmpty(lobbyId))
            {
                try
                {
                    LeaveLobbyOptions options = new LeaveLobbyOptions { LocalUserId = localUserId, LobbyId = lobbyId };
                    lobbyInterface.LeaveLobby(ref options, null, (ref LeaveLobbyCallbackInfo data) => { });
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("EOS lobby cleanup failed: " + ex.Message);
                }
            }

            lock (mainThreadActions)
            {
                mainThreadActions.Clear();
            }

            peers.Clear();
            readyByPlayerId.Clear();
            lastPeerPacketAt.Clear();
            bodyChunkAssemblies.Clear();
            playerSlotsById.Clear();
            lobbyId = null;
            CurrentLobby = null;
            localUserId = null;
            pendingAuthenticationRecovery = null;
            authenticationRecoveryAttempts = 0;
            localMembershipMissingRefreshes = 0;
            connectLoginInProgress = false;
            preserveSessionDuringAuthentication = false;
            proactiveAuthenticationAttempts = 0;
            nextAuthenticationRetryAt = -1f;
            hostPeer = null;
            lobbyInterface = null;
            p2pInterface = null;
            connectInterface = null;
            isHost = false;
            ResetSessionTracking();
            triedCreateDeviceId = false;
            loggingInWithSteam = false;
            State = OnlineConnectionState.Offline;
        }

        public void StartRandomMatch()
        {
            if (!RequireLoggedIn()) return;

            int operation = ++randomMatchOperation;
            roomCreateOperation++;
            CancelScheduledRoomCreate();
            CancelScheduledRandomSearch();
            ResetLobbyConnectionForJoin(false);
            SetState(OnlineConnectionState.Matching, null, LocalizationManager.T("multi_matching"));
            FindRandomMatchLobby(operation, RandomMatchSearchRetries);
        }

        private void TickRandomMatchSearch()
        {
            if (scheduledRandomSearchAt < 0f || Time.unscaledTime < scheduledRandomSearchAt) return;

            int operation = scheduledRandomSearchOperation;
            int retries = scheduledRandomSearchRetries;
            CancelScheduledRandomSearch();
            if (operation != randomMatchOperation || State != OnlineConnectionState.Matching) return;
            FindRandomMatchLobby(operation, retries);
        }

        private void ScheduleRandomMatchSearch(int operation, int retries)
        {
            if (operation != randomMatchOperation) return;
            scheduledRandomSearchOperation = operation;
            scheduledRandomSearchRetries = Mathf.Max(0, retries);
            scheduledRandomSearchAt = Time.unscaledTime + UnityEngine.Random.Range(0.28f, 0.82f);
        }

        private void CancelScheduledRandomSearch()
        {
            scheduledRandomSearchAt = -1f;
            scheduledRandomSearchOperation = 0;
            scheduledRandomSearchRetries = 0;
        }

        private void FindRandomMatchLobby(int operation, int retriesRemaining)
        {
            if (operation != randomMatchOperation || !RequireLoggedIn()) return;

            CreateLobbySearchOptions searchOptions = new CreateLobbySearchOptions { MaxResults = 20 };
            Result createResult = lobbyInterface.CreateLobbySearch(ref searchOptions, out LobbySearch search);
            if (createResult != Result.Success || search == null)
            {
                SetState(OnlineConnectionState.Error, null,
                    LocalizationManager.Format("online_eos_room_code_search_failed", createResult));
                return;
            }

            AttributeData parameter = new AttributeData
            {
                Key = RandomMatchAttributeKey,
                Value = RandomMatchAttributeValue
            };
            LobbySearchSetParameterOptions parameterOptions = new LobbySearchSetParameterOptions
            {
                Parameter = parameter,
                ComparisonOp = ComparisonOp.Equal
            };
            Result parameterResult = search.SetParameter(ref parameterOptions);
            if (parameterResult != Result.Success)
            {
                search.Release();
                SetState(OnlineConnectionState.Error, null,
                    LocalizationManager.Format("online_eos_room_code_search_failed", parameterResult));
                return;
            }

            AttributeData buildParameter = new AttributeData
            {
                Key = BuildFingerprintAttributeKey,
                Value = ContentIntegrityVerifier.Fingerprint
            };
            LobbySearchSetParameterOptions buildParameterOptions = new LobbySearchSetParameterOptions
            {
                Parameter = buildParameter,
                ComparisonOp = ComparisonOp.Equal
            };
            Result buildParameterResult = search.SetParameter(ref buildParameterOptions);
            if (buildParameterResult != Result.Success)
            {
                search.Release();
                SetState(OnlineConnectionState.Error, null,
                    LocalizationManager.Format("online_eos_room_code_search_failed", buildParameterResult));
                return;
            }

            LobbySearchFindOptions findOptions = new LobbySearchFindOptions { LocalUserId = localUserId };
            search.Find(ref findOptions, null, (ref LobbySearchFindCallbackInfo data) =>
            {
                Result searchResult = data.ResultCode;
                Enqueue(() =>
                {
                    if (operation != randomMatchOperation)
                    {
                        search.Release();
                        return;
                    }

                    if (searchResult != Result.Success && searchResult != Result.NotFound)
                    {
                        search.Release();
                        SetState(OnlineConnectionState.Error, null,
                            LocalizationManager.Format("online_eos_room_code_search_failed", searchResult));
                        return;
                    }

                    string bestLobbyId = string.Empty;
                    int bestMaxPlayers = 4;
                    int bestMemberCount = -1;
                    LobbySearchGetSearchResultCountOptions countOptions = new LobbySearchGetSearchResultCountOptions();
                    uint count = searchResult == Result.Success ? search.GetSearchResultCount(ref countOptions) : 0;
                    for (uint i = 0; i < count; i++)
                    {
                        LobbySearchCopySearchResultByIndexOptions copyOptions = new LobbySearchCopySearchResultByIndexOptions
                        {
                            LobbyIndex = i
                        };
                        Result copyResult = search.CopySearchResultByIndex(ref copyOptions, out LobbyDetails details);
                        if (copyResult != Result.Success || details == null) continue;

                        LobbyDetailsCopyInfoOptions infoOptions = new LobbyDetailsCopyInfoOptions();
                        Result infoResult = details.CopyInfo(ref infoOptions, out LobbyDetailsInfo? info);
                        details.Release();
                        if (infoResult != Result.Success || info == null
                            || info.Value.AvailableSlots == 0
                            || string.IsNullOrEmpty(info.Value.LobbyId))
                        {
                            continue;
                        }

                        int maxPlayers = Mathf.Max(2, (int)info.Value.MaxMembers);
                        int memberCount = Mathf.Max(0, maxPlayers - (int)info.Value.AvailableSlots);
                        if (memberCount <= bestMemberCount) continue;
                        bestMemberCount = memberCount;
                        bestMaxPlayers = maxPlayers;
                        bestLobbyId = info.Value.LobbyId;
                    }
                    search.Release();

                    if (!string.IsNullOrEmpty(bestLobbyId))
                    {
                        JoinRandomMatchLobby(bestLobbyId, bestMaxPlayers, operation, retriesRemaining);
                    }
                    else if (retriesRemaining > 0)
                    {
                        ScheduleRandomMatchSearch(operation, retriesRemaining - 1);
                    }
                    else
                    {
                        CreateRandomMatchLobby(operation);
                    }
                });
            });
        }

        private void JoinRandomMatchLobby(string targetLobbyId, int maxPlayers, int operation, int retriesRemaining)
        {
            if (operation != randomMatchOperation) return;
            ResetLobbyConnectionForJoin(false);

            JoinLobbyByIdOptions options = new JoinLobbyByIdOptions
            {
                LobbyId = targetLobbyId,
                LocalUserId = localUserId,
                PresenceEnabled = true
            };
            lobbyInterface.JoinLobbyById(ref options, null, (ref JoinLobbyByIdCallbackInfo data) =>
            {
                Result resultCode = data.ResultCode;
                string joinedLobbyId = data.LobbyId;
                Enqueue(() =>
                {
                    if (operation != randomMatchOperation) return;
                    if (resultCode != Result.Success)
                    {
                        if (resultCode == Result.LobbyTooManyPlayers
                            || resultCode == Result.LobbySessionInProgress
                            || resultCode == Result.LobbyInvalidSession
                            || resultCode == Result.LobbyNoPermission
                            || resultCode == Result.NotFound)
                        {
                            ScheduleRandomMatchSearch(operation, Mathf.Max(1, retriesRemaining));
                            return;
                        }

                        SetState(OnlineConnectionState.Error, null,
                            LocalizationManager.Format("online_eos_join_lobby_failed", resultCode));
                        return;
                    }

                    lobbyId = joinedLobbyId;
                    CurrentLobby = CreateLobbyInfo(lobbyId, LocalizationManager.T("multi_random_match"), maxPlayers,
                        string.Empty, OnlineLobbyMode.Random);
                    CurrentLobby.Players = new[]
                    {
                        CreatePlayer(LocalPlayerId, PlayerNameSettings.CurrentName, false, false)
                    };
                    SetState(OnlineConnectionState.Matching, CurrentLobby, LocalizationManager.T("multi_searching_players"));
                    RefreshLobbyMembers(LocalizationManager.T("multi_searching_players"));
                    SendToHost(MessageReady, "0");
                });
            });
        }

        private void CreateRandomMatchLobby(int operation)
        {
            if (operation != randomMatchOperation) return;
            ResetLobbyConnectionForJoin(true);

            CreateLobbyOptions options = new CreateLobbyOptions
            {
                LocalUserId = localUserId,
                MaxLobbyMembers = 4,
                PermissionLevel = LobbyPermissionLevel.Publicadvertised,
                PresenceEnabled = true,
                AllowInvites = true,
                BucketId = "drawbody-room",
                DisableHostMigration = true,
                EnableJoinById = true
            };
            lobbyInterface.CreateLobby(ref options, null, (ref CreateLobbyCallbackInfo data) =>
            {
                Result resultCode = data.ResultCode;
                string createdLobbyId = data.LobbyId;
                Enqueue(() =>
                {
                    if (operation != randomMatchOperation) return;
                    if (resultCode != Result.Success)
                    {
                        SetState(OnlineConnectionState.Error, null,
                            LocalizationManager.Format("online_eos_create_lobby_failed", resultCode));
                        return;
                    }

                    lobbyId = createdLobbyId;
                    CurrentLobby = CreateLobbyInfo(lobbyId, LocalizationManager.T("multi_random_match"), 4,
                        string.Empty, OnlineLobbyMode.Random);
                    CurrentLobby.Players = new[]
                    {
                        CreatePlayer(LocalPlayerId, PlayerNameSettings.CurrentName, true, false)
                    };
                    SetState(OnlineConnectionState.Matching, CurrentLobby, LocalizationManager.T("multi_searching_players"));
                    AddLobbyAttribute(lobbyId, BuildFingerprintAttributeKey, ContentIntegrityVerifier.Fingerprint,
                        () => AddLobbyAttribute(lobbyId, RandomMatchAttributeKey, RandomMatchAttributeValue,
                            () => RefreshLobbyMembers(LocalizationManager.T("multi_searching_players"))));
                });
            });
        }

        private void ResetLobbyConnectionForJoin(bool host)
        {
            CloseP2PConnections();
            isHost = host;
            hostPeer = null;
            peers.Clear();
            readyByPlayerId.Clear();
            lastPeerPacketAt.Clear();
            bodyChunkAssemblies.Clear();
            playerSlotsById.Clear();
            verifiedPrivatePeers.Clear();
            roomRequiresProof = false;
            hadRemoteHost = false;
            localMembershipMissingRefreshes = 0;
            hostRoomCode = string.Empty;
            lobbyId = null;
            CurrentLobby = null;
            pendingAuthenticationRecovery = null;
            ResetSessionTracking();
        }

        public void CreateRoom(string roomName, int maxPlayers, bool isPrivate)
        {
            if (!RequireLoggedIn())
            {
                return;
            }

            randomMatchOperation++;
            roomJoinOperation++;
            int operation = ++roomCreateOperation;
            authenticationRecoveryAttempts = 0;
            pendingAuthenticationRecovery = null;
            CancelScheduledRandomSearch();
            CancelScheduledRoomCreate();
            CloseP2PConnections();
            isHost = true;
            hostPeer = null;
            peers.Clear();
            readyByPlayerId.Clear();
            lastPeerPacketAt.Clear();
            bodyChunkAssemblies.Clear();
            playerSlotsById.Clear();
            verifiedPrivatePeers.Clear();
            roomRequiresProof = false;
            hadRemoteHost = false;
            localMembershipMissingRefreshes = 0;
            hostRoomCode = string.Empty;
            ResetSessionTracking();
            SetState(OnlineConnectionState.Matching, null, LocalizationManager.T("multi_connecting"));
            TryCreateRoomWithUniqueCode(
                roomName, maxPlayers, isPrivate, RoomCodeMaxCreateAttempts,
                operation, RoomCreateTransientRetries);
        }

        private void TryCreateRoomWithUniqueCode(
            string roomName,
            int maxPlayers,
            bool isPrivate,
            int attemptsRemaining,
            int operation,
            int transientRetriesRemaining)
        {
            if (operation != roomCreateOperation || shuttingDown) return;
            string roomCode = GenerateRoomCode();

            FindLobbyIdByRoomCode(roomCode, (searchResult, existingLobbyId) =>
            {
                if (operation != roomCreateOperation || shuttingDown) return;
                if (searchResult == Result.Success && !string.IsNullOrEmpty(existingLobbyId) && attemptsRemaining > 1)
                {
                    TryCreateRoomWithUniqueCode(
                        roomName, maxPlayers, isPrivate, attemptsRemaining - 1,
                        operation, transientRetriesRemaining);
                    return;
                }

                if (searchResult == Result.Success && !string.IsNullOrEmpty(existingLobbyId))
                {
                    SetState(OnlineConnectionState.Error, null, LocalizationManager.T("online_eos_room_code_collision"));
                    return;
                }

                if (searchResult != Result.Success)
                {
                    if (TryRecoverAuthentication(searchResult, () =>
                        TryCreateRoomWithUniqueCode(
                            roomName, maxPlayers, isPrivate, RoomCodeMaxCreateAttempts,
                            operation, transientRetriesRemaining)))
                    {
                        return;
                    }
                    if (transientRetriesRemaining > 0)
                    {
                        ScheduleRoomCreateRetry(
                            roomName, maxPlayers, isPrivate, operation,
                            transientRetriesRemaining - 1);
                        return;
                    }
                    SetState(OnlineConnectionState.Error, null, LocalizationManager.Format("online_eos_room_code_search_failed", searchResult));
                    return;
                }

                CreateLobbyOptions options = new CreateLobbyOptions
                {
                    LocalUserId = localUserId,
                    MaxLobbyMembers = (uint)Mathf.Clamp(maxPlayers, 2, 4),
                    PermissionLevel = LobbyPermissionLevel.Publicadvertised,
                    PresenceEnabled = true,
                    AllowInvites = true,
                    BucketId = "drawbody-room",
                    DisableHostMigration = true,
                    EnableJoinById = true
                };

                lobbyInterface.CreateLobby(ref options, null, (ref CreateLobbyCallbackInfo data) =>
                {
                    Result resultCode = data.ResultCode;
                    string createdLobbyId = data.LobbyId;
                    Enqueue(() =>
                    {
                        if (operation != roomCreateOperation || shuttingDown)
                        {
                            if (resultCode == Result.Success && !string.IsNullOrEmpty(createdLobbyId))
                            {
                                LeaveLobbyOptions staleLeave = new LeaveLobbyOptions
                                {
                                    LocalUserId = localUserId,
                                    LobbyId = createdLobbyId
                                };
                                lobbyInterface.LeaveLobby(ref staleLeave, null, (ref LeaveLobbyCallbackInfo _) => { });
                            }
                            return;
                        }
                        if (resultCode != Result.Success)
                        {
                            if (TryRecoverAuthentication(resultCode, () =>
                                TryCreateRoomWithUniqueCode(
                                    roomName, maxPlayers, isPrivate, RoomCodeMaxCreateAttempts,
                                    operation, transientRetriesRemaining)))
                            {
                                return;
                            }
                            if (transientRetriesRemaining > 0)
                            {
                                ScheduleRoomCreateRetry(
                                    roomName, maxPlayers, isPrivate, operation,
                                    transientRetriesRemaining - 1);
                                return;
                            }
                            SetState(OnlineConnectionState.Error, null, LocalizationManager.Format("online_eos_create_lobby_failed", resultCode));
                            return;
                        }

                        lobbyId = createdLobbyId;
                        roomRequiresProof = isPrivate;
                        hostRoomCode = roomCode;
                        CurrentLobby = CreateLobbyInfo(lobbyId, string.IsNullOrEmpty(roomName) ? LocalizationManager.T("multi_default_room_name") : roomName, Mathf.Clamp(maxPlayers, 2, 4), roomCode);
                        CurrentLobby.Players = new[] { CreatePlayer(LocalPlayerId, PlayerNameSettings.CurrentName, true, false) };
                        AddLobbyAttribute(lobbyId, BuildFingerprintAttributeKey, ContentIntegrityVerifier.Fingerprint,
                            () => AddRoomCodeAttribute(lobbyId, roomCode,
                                () =>
                                {
                                    authenticationRecoveryAttempts = 0;
                                    RefreshLobbyMembers(LocalizationManager.T("online_eos_room_created"));
                                }));
                    });
                });
            });
        }

        private void ScheduleRoomCreateRetry(
            string roomName,
            int maxPlayers,
            bool isPrivate,
            int operation,
            int retriesRemaining)
        {
            if (operation != roomCreateOperation) return;
            int completedRetries = RoomCreateTransientRetries - retriesRemaining;
            float delay = Mathf.Min(6f, Mathf.Pow(2f, Mathf.Max(0, completedRetries - 1)));
            scheduledRoomCreateOperation = operation;
            scheduledRoomCreateRetries = retriesRemaining;
            scheduledRoomCreateName = roomName;
            scheduledRoomCreateMaxPlayers = maxPlayers;
            scheduledRoomCreatePrivate = isPrivate;
            scheduledRoomCreateAt = Time.unscaledTime + delay;
            SetState(
                OnlineConnectionState.Matching,
                null,
                LocalizationManager.Format(
                    "online_eos_room_create_retry",
                    Mathf.CeilToInt(delay),
                    retriesRemaining + 1));
        }

        private void TickRoomCreateRetry()
        {
            if (scheduledRoomCreateAt < 0f || Time.unscaledTime < scheduledRoomCreateAt) return;
            int operation = scheduledRoomCreateOperation;
            int retriesRemaining = scheduledRoomCreateRetries;
            string roomName = scheduledRoomCreateName;
            int maxPlayers = scheduledRoomCreateMaxPlayers;
            bool isPrivate = scheduledRoomCreatePrivate;
            CancelScheduledRoomCreate();
            if (operation != roomCreateOperation || shuttingDown) return;
            TryCreateRoomWithUniqueCode(
                roomName, maxPlayers, isPrivate, RoomCodeMaxCreateAttempts,
                operation, retriesRemaining);
        }

        private void CancelScheduledRoomCreate()
        {
            scheduledRoomCreateAt = -1f;
            scheduledRoomCreateOperation = 0;
            scheduledRoomCreateRetries = 0;
            scheduledRoomCreateName = null;
        }

        public void JoinRoom(string roomId)
        {
            if (!RequireLoggedIn())
            {
                return;
            }

            randomMatchOperation++;
            roomCreateOperation++;
            CancelScheduledRoomCreate();
            int operation = ++roomJoinOperation;
            authenticationRecoveryAttempts = 0;
            CancelScheduledRandomSearch();
            string id = string.IsNullOrWhiteSpace(roomId) ? string.Empty : roomId.Trim();
            if (string.IsNullOrEmpty(id))
            {
                SetState(OnlineConnectionState.Error, null, LocalizationManager.T("online_eos_enter_room_code"));
                return;
            }

            id = id.ToUpperInvariant();
            if (IsRoomCode(id))
            {
                JoinRoomByCode(id, operation);
                return;
            }

            JoinLobbyById(id, string.Empty, operation);
        }

        private void JoinLobbyById(string id, string roomCode, int operation)
        {
            if (operation != roomJoinOperation) return;
            ResetLobbyConnectionForJoin(false);
            JoinLobbyByIdOptions options = new JoinLobbyByIdOptions
            {
                LobbyId = id,
                LocalUserId = localUserId,
                PresenceEnabled = true
            };

            lobbyInterface.JoinLobbyById(ref options, null, (ref JoinLobbyByIdCallbackInfo data) =>
            {
                Result resultCode = data.ResultCode;
                string joinedLobbyId = data.LobbyId;
                Enqueue(() =>
                {
                    if (operation != roomJoinOperation)
                    {
                        if (resultCode == Result.Success && !string.IsNullOrEmpty(joinedLobbyId))
                        {
                            LeaveLobbyOptions staleLeave = new LeaveLobbyOptions
                            {
                                LocalUserId = localUserId,
                                LobbyId = joinedLobbyId
                            };
                            lobbyInterface.LeaveLobby(ref staleLeave, null, (ref LeaveLobbyCallbackInfo _) => { });
                        }
                        return;
                    }

                    if (resultCode != Result.Success)
                    {
                        SetState(OnlineConnectionState.Error, null, LocalizationManager.Format("online_eos_join_lobby_failed", resultCode));
                        return;
                    }

                    lobbyId = joinedLobbyId;
                    CurrentLobby = CreateLobbyInfo(lobbyId, LocalizationManager.T("multi_friend_room_name"), 4, roomCode);
                    RefreshLobbyMembers(LocalizationManager.T("online_eos_joined_room"));
                    SendToHost(MessageJoinProof, CreateRoomProof(roomCode, joinedLobbyId));
                    SendToHost(MessageReady, "0");
                });
            });
        }

        public void LeaveLobby()
        {
            randomMatchOperation++;
            roomJoinOperation++;
            roomCreateOperation++;
            CancelScheduledRandomSearch();
            CancelScheduledRoomCreate();
            if (lobbyInterface != null && localUserId != null && !string.IsNullOrEmpty(lobbyId))
            {
                LeaveLobbyOptions options = new LeaveLobbyOptions { LocalUserId = localUserId, LobbyId = lobbyId };
                lobbyInterface.LeaveLobby(ref options, null, (ref LeaveLobbyCallbackInfo data) => { });
            }

            // Reliable packets from the previous room must not be accepted by a
            // later P2P session (especially old stage-start/session-sync data).
            CloseP2PConnections();
            peers.Clear();
            readyByPlayerId.Clear();
            lastPeerPacketAt.Clear();
            bodyChunkAssemblies.Clear();
            playerSlotsById.Clear();
            verifiedPrivatePeers.Clear();
            roomRequiresProof = false;
            hadRemoteHost = false;
            localMembershipMissingRefreshes = 0;
            hostRoomCode = string.Empty;
            lobbyId = null;
            hostPeer = null;
            CurrentLobby = null;
            ResetSessionTracking();
            SetState(OnlineConnectionState.Online, null, LocalizationManager.T("online_eos_left_lobby"));
        }

        public void SetReady(bool ready)
        {
            if (CurrentLobby == null)
            {
                return;
            }

            SetLocalReady(ready);
            if (isHost)
            {
                Broadcast(MessageReady, LocalPlayerId + "|" + (ready ? "1" : "0"));
                SetState(State, CurrentLobby, ready ? LocalizationManager.T("online_ready_on") : LocalizationManager.T("online_ready_off"));
            }
            else
            {
                SendToHost(MessageReady, LocalPlayerId + "|" + (ready ? "1" : "0"));
            }
        }

        public void StartGame(string stageId)
        {
            if (!isHost)
            {
                SetState(State, CurrentLobby, LocalizationManager.T("multi_host_only_start"));
                return;
            }

            if (CurrentLobby == null)
            {
                return;
            }

            CurrentLobby.StageId = string.IsNullOrEmpty(stageId) ? "1-1" : stageId;
            sessionMode = SessionModePlaying;
            stageRevision++;
            CurrentLobby.StageRevision = stageRevision;
            CurrentLobby.RetryRevision = retryRevision;
            BroadcastSessionSync();
            SetState(OnlineConnectionState.Playing, CurrentLobby, LocalizationManager.Format("online_starting_stage", CurrentLobby.StageId));
        }

        public void OpenStageSelect()
        {
            if (!isHost || CurrentLobby == null)
            {
                return;
            }

            if (CurrentLobby.Mode == OnlineLobbyMode.Random)
            {
                CloseRandomMatchAdvertising();
            }
            sessionMode = SessionModeStageSelect;
            BroadcastSessionSync();
            SetState(State, CurrentLobby, LocalizationManager.T("online_stage_select_opened"));
        }

        private void CloseRandomMatchAdvertising()
        {
            if (lobbyInterface == null || localUserId == null || string.IsNullOrEmpty(lobbyId)) return;

            UpdateLobbyModificationOptions modificationOptions = new UpdateLobbyModificationOptions
            {
                LocalUserId = localUserId,
                LobbyId = lobbyId
            };
            Result result = lobbyInterface.UpdateLobbyModification(ref modificationOptions,
                out LobbyModification modification);
            if (result != Result.Success || modification == null) return;

            LobbyModificationRemoveAttributeOptions removeOptions = new LobbyModificationRemoveAttributeOptions
            {
                Key = RandomMatchAttributeKey
            };
            modification.RemoveAttribute(ref removeOptions);
            LobbyModificationSetPermissionLevelOptions permissionOptions = new LobbyModificationSetPermissionLevelOptions
            {
                PermissionLevel = LobbyPermissionLevel.Inviteonly
            };
            modification.SetPermissionLevel(ref permissionOptions);

            UpdateLobbyOptions updateOptions = new UpdateLobbyOptions { LobbyModificationHandle = modification };
            lobbyInterface.UpdateLobby(ref updateOptions, null, (ref UpdateLobbyCallbackInfo data) =>
            {
                Enqueue(() => modification.Release());
            });
        }

        public void CloseStageSelect()
        {
            if (!isHost || CurrentLobby == null)
            {
                return;
            }

            sessionMode = SessionModeLobby;
            BroadcastSessionSync();
            SetState(OnlineConnectionState.InLobby, CurrentLobby, LocalizationManager.T("online_stage_select_closed"));
        }

        public void SendBodyData(OnlineBodyData bodyData)
        {
            if (bodyData == null || State == OnlineConnectionState.Offline)
            {
                return;
            }

            if (string.IsNullOrEmpty(bodyData.PlayerId) || bodyData.PlayerId == "local") bodyData.PlayerId = LocalPlayerId;
            string payload = JsonUtility.ToJson(bodyData);
            if (isHost)
            {
                BroadcastBody(payload);
            }
            else
            {
                SendBodyToHost(payload);
            }
        }

        public void SendInput(OnlineInputData inputData)
        {
        }

        public void SendPlayerState(OnlinePlayerState playerState)
        {
            if (playerState == null || State == OnlineConnectionState.Offline)
            {
                return;
            }

            if (string.IsNullOrEmpty(playerState.PlayerId) || playerState.PlayerId == "local") playerState.PlayerId = LocalPlayerId;
            string payload = SerializeRealtimeState(playerState);
            if (isHost)
            {
                BroadcastRealtimeState(payload);
            }
            else
            {
                SendRealtimeStateToHost(payload);
            }
        }

        public void SendCarryData(OnlineCarryData carryData)
        {
            if (carryData == null || State == OnlineConnectionState.Offline)
            {
                return;
            }

            if (string.IsNullOrEmpty(carryData.CarrierPlayerId) || carryData.CarrierPlayerId == "local") carryData.CarrierPlayerId = LocalPlayerId;
            string payload = JsonUtility.ToJson(carryData);
            if (isHost)
            {
                Broadcast(MessageCarry, payload);
            }
            else
            {
                SendToHost(MessageCarry, payload);
            }
        }

        public void SendGimmickData(OnlineGimmickData gimmickData)
        {
            if (gimmickData == null || State == OnlineConnectionState.Offline)
            {
                return;
            }

            if (string.IsNullOrEmpty(gimmickData.PlayerId) || gimmickData.PlayerId == "local") gimmickData.PlayerId = LocalPlayerId;
            if (isHost && gimmickData.Kind == "stage_retry")
            {
                // Deliver the retry itself over the reliable gimmick channel as
                // well as advancing the periodically repeated session snapshot.
                // The snapshot is recovery for a reconnect/missed packet; the
                // direct message makes every connected participant leave the
                // GAME OVER screen at the same time as the host.
                string retryPayload = JsonUtility.ToJson(gimmickData);
                retryRevision++;
                if (CurrentLobby != null) CurrentLobby.RetryRevision = retryRevision;
                sessionMode = SessionModePlaying;
                BroadcastReliableGimmick(retryPayload);
                BroadcastSessionSync();
                return;
            }
            string payload = JsonUtility.ToJson(gimmickData);
            bool realtimeGimmick = IsRealtimeGimmickKind(gimmickData.Kind);
            if (isHost && realtimeGimmick)
            {
                BroadcastRealtimeGimmick(payload);
            }
            else if (!isHost && realtimeGimmick)
            {
                SendRealtimeGimmickToHost(payload);
            }
            else if (isHost)
            {
                BroadcastReliableGimmick(payload);
            }
            else
            {
                SendReliableGimmickToHost(payload);
            }
        }

        private static bool IsRealtimeGimmickKind(string kind)
        {
            return kind == "coin_motion"
                || kind == "transform"
                || kind == "mirror_brawl_state"
                || kind == "mirror_brawl_fakes"
                || kind == "cosmic_mimic_state"
                || kind == "flying_boss_state"
                || kind == "flying_boss_pad"
                || kind == "ricochet_breaker_state"
                || kind == "ricochet_enemy_state"
                || kind == "gun_bullet_snapshot"
                || kind == "balloon_gallery_state"
                || kind == "cat_escape_state"
                || kind == "pose_rooms_state"
                || kind == "ice_race_state"
                || kind == "escort_state"
                || kind == "timed_goal_state"
                || kind == "tower_defense_state"
                || kind == "tower_defense_enemy_state"
                || kind == "umbrella_rain_state"
                || kind == "side_boss_state"
                || kind == "boss_state"
                || kind == "jump_rope_state"
                || kind == "pillar_survival_state"
                || kind == "slime_missile_state"
                || kind == "coin_descent_state"
                || kind == "survival_state"
                || kind == "block_breaker_state"
                || kind == "human_circuit_state"
                || kind == "icicle_seesaw_state"
                || kind == "stage31_updraft_state"
                || kind == "aquarium_seal_state"
                || kind == "aquarium_seal_contact"
                || kind == "grain_rain_state"
                || kind == "grain_rain_carry_state"
                || kind == "tilt_board_state"
                || kind == "tilt_board_magnet_input"
                || kind == "laser_relay_state"
                || kind == "laser_relay_reflection_request";
        }

        private static bool ShouldRelayParticipantGimmick(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return false;
            // These two requests deliberately target another participant and
            // therefore still pass through the host. Every other *_request is a
            // host command whose confirmed result is sent separately.
            if (kind == "species_swap_request" || kind == "body_resync_request") return true;
            return !kind.EndsWith("_request", StringComparison.Ordinal)
                && kind != "tilt_board_magnet_input";
        }

        private void LoginWithDeviceId()
        {
            loggingInWithSteam = false;
            Credentials credentials = new Credentials
            {
                Type = ExternalCredentialType.DeviceidAccessToken
            };
            UserLoginInfo userLoginInfo = new UserLoginInfo
            {
                // Never transmit the Windows device/computer name as player data.
                DisplayName = PlayerNameSettings.CurrentName
            };
            LoginOptions options = new LoginOptions
            {
                Credentials = credentials,
                UserLoginInfo = userLoginInfo
            };

            connectInterface.Login(ref options, null, OnConnectLogin);
        }

#if NICO_DRAW_STEAM && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
        private void LoginWithSteam()
        {
            loggingInWithSteam = true;
            SteamPlatformAuth.RequestEosTicket((success, token, error) =>
            {
                if (shuttingDown) return;
                if (!success || string.IsNullOrEmpty(token))
                {
                    HandleAuthenticationFailure(
                        LocalizationManager.Format("online_steam_ticket_failed", error));
                    return;
                }

                Credentials credentials = new Credentials
                {
                    Type = ExternalCredentialType.SteamSessionTicket,
                    Token = token
                };
                LoginOptions options = new LoginOptions
                {
                    // EOS rejects UserLoginInfo.DisplayName for Steam credentials.
                    // The in-game display name is synchronized separately in lobby data.
                    Credentials = credentials
                };
                connectInterface.Login(ref options, null, OnConnectLogin);
            });
        }
#endif

        private void CreateDeviceId()
        {
            CreateDeviceIdOptions options = new CreateDeviceIdOptions
            {
                DeviceModel = "Windows PC"
            };
            connectInterface.CreateDeviceId(ref options, null, (ref CreateDeviceIdCallbackInfo data) =>
            {
                Result resultCode = data.ResultCode;
                Enqueue(() =>
                {
                    if (resultCode != Result.Success && resultCode != Result.DuplicateNotAllowed)
                    {
                        SetState(OnlineConnectionState.Error, null, LocalizationManager.Format("online_eos_device_create_failed", resultCode));
                        return;
                    }

                    LoginWithDeviceId();
                });
            });
        }

        private void AddRoomCodeAttribute(string targetLobbyId, string roomCode, Action onComplete)
        {
            // The actual six-letter code is a bearer secret. Only publish its
            // one-way lookup hash; private rooms additionally prove knowledge
            // of the original code over P2P before the host accepts gameplay.
            AddLobbyAttribute(targetLobbyId, RoomCodeAttributeKey,
                ContentIntegrityVerifier.HashString(roomCode), onComplete);
        }

        private void AddLobbyAttribute(string targetLobbyId, string key, string value, Action onComplete)
        {
            UpdateLobbyModificationOptions modificationOptions = new UpdateLobbyModificationOptions
            {
                LocalUserId = localUserId,
                LobbyId = targetLobbyId
            };

            Result modificationResult = lobbyInterface.UpdateLobbyModification(ref modificationOptions, out LobbyModification modification);
            if (modificationResult != Result.Success || modification == null)
            {
                if (TryRecoverAuthentication(modificationResult, () =>
                    AddLobbyAttribute(targetLobbyId, key, value, onComplete)))
                {
                    return;
                }
                SetState(OnlineConnectionState.Error, CurrentLobby, LocalizationManager.Format("online_eos_room_code_failed", modificationResult));
                return;
            }

            AttributeData data = new AttributeData
            {
                Key = key,
                Value = value
            };
            LobbyModificationAddAttributeOptions attributeOptions = new LobbyModificationAddAttributeOptions
            {
                Attribute = data,
                Visibility = LobbyAttributeVisibility.Public
            };

            Result attributeResult = modification.AddAttribute(ref attributeOptions);
            if (attributeResult != Result.Success)
            {
                modification.Release();
                if (TryRecoverAuthentication(attributeResult, () =>
                    AddLobbyAttribute(targetLobbyId, key, value, onComplete)))
                {
                    return;
                }
                SetState(OnlineConnectionState.Error, CurrentLobby, LocalizationManager.Format("online_eos_room_code_failed", attributeResult));
                return;
            }

            UpdateLobbyOptions updateOptions = new UpdateLobbyOptions { LobbyModificationHandle = modification };
            lobbyInterface.UpdateLobby(ref updateOptions, null, (ref UpdateLobbyCallbackInfo data) =>
            {
                Result resultCode = data.ResultCode;
                Enqueue(() =>
                {
                    modification.Release();
                    if (resultCode != Result.Success)
                    {
                        if (TryRecoverAuthentication(resultCode, () =>
                            AddLobbyAttribute(targetLobbyId, key, value, onComplete)))
                        {
                            return;
                        }
                        SetState(OnlineConnectionState.Error, CurrentLobby, LocalizationManager.Format("online_eos_room_code_failed", resultCode));
                        return;
                    }

                    onComplete?.Invoke();
                });
            });
        }

        private void JoinRoomByCode(string roomCode, int operation)
        {
            FindLobbyIdByRoomCode(roomCode, (resultCode, foundLobbyId) =>
            {
                if (operation != roomJoinOperation) return;
                if (resultCode != Result.Success)
                {
                    if (TryRecoverAuthentication(resultCode, () =>
                    {
                        int retryOperation = ++roomJoinOperation;
                        JoinRoomByCode(roomCode, retryOperation);
                    }))
                    {
                        return;
                    }
                    SetState(OnlineConnectionState.Error, null, LocalizationManager.Format("online_eos_room_code_search_failed", resultCode));
                    return;
                }

                if (string.IsNullOrEmpty(foundLobbyId))
                {
                    SetState(OnlineConnectionState.Error, null, LocalizationManager.Format("online_eos_room_code_not_found", roomCode));
                    return;
                }

                JoinLobbyById(foundLobbyId, roomCode, operation);
            });
        }

        private void FindLobbyIdByRoomCode(string roomCode, Action<Result, string> completed)
        {
            CreateLobbySearchOptions searchOptions = new CreateLobbySearchOptions { MaxResults = 10 };
            Result createSearchResult = lobbyInterface.CreateLobbySearch(ref searchOptions, out LobbySearch search);
            if (createSearchResult != Result.Success || search == null)
            {
                completed?.Invoke(createSearchResult, string.Empty);
                return;
            }

            AttributeData parameter = new AttributeData
            {
                Key = RoomCodeAttributeKey,
                Value = ContentIntegrityVerifier.HashString(roomCode)
            };
            LobbySearchSetParameterOptions parameterOptions = new LobbySearchSetParameterOptions
            {
                Parameter = parameter,
                ComparisonOp = ComparisonOp.Equal
            };

            Result parameterResult = search.SetParameter(ref parameterOptions);
            if (parameterResult != Result.Success)
            {
                search.Release();
                completed?.Invoke(parameterResult, string.Empty);
                return;
            }

            AttributeData buildParameter = new AttributeData
            {
                Key = BuildFingerprintAttributeKey,
                Value = ContentIntegrityVerifier.Fingerprint
            };
            LobbySearchSetParameterOptions buildOptions = new LobbySearchSetParameterOptions
            {
                Parameter = buildParameter,
                ComparisonOp = ComparisonOp.Equal
            };
            Result buildResult = search.SetParameter(ref buildOptions);
            if (buildResult != Result.Success)
            {
                search.Release();
                completed?.Invoke(buildResult, string.Empty);
                return;
            }

            LobbySearchFindOptions findOptions = new LobbySearchFindOptions { LocalUserId = localUserId };
            search.Find(ref findOptions, null, (ref LobbySearchFindCallbackInfo data) =>
            {
                Result resultCode = data.ResultCode;
                Enqueue(() =>
                {
                    if (resultCode != Result.Success)
                    {
                        search.Release();
                        completed?.Invoke(resultCode, string.Empty);
                        return;
                    }

                    LobbySearchGetSearchResultCountOptions countOptions = new LobbySearchGetSearchResultCountOptions();
                    uint count = search.GetSearchResultCount(ref countOptions);
                    if (count == 0)
                    {
                        search.Release();
                        completed?.Invoke(Result.Success, string.Empty);
                        return;
                    }

                    LobbySearchCopySearchResultByIndexOptions copyOptions = new LobbySearchCopySearchResultByIndexOptions { LobbyIndex = 0 };
                    Result copyResult = search.CopySearchResultByIndex(ref copyOptions, out LobbyDetails details);
                    if (copyResult != Result.Success || details == null)
                    {
                        search.Release();
                        completed?.Invoke(copyResult, string.Empty);
                        return;
                    }

                    LobbyDetailsCopyInfoOptions infoOptions = new LobbyDetailsCopyInfoOptions();
                    Result infoResult = details.CopyInfo(ref infoOptions, out LobbyDetailsInfo? info);
                    details.Release();
                    search.Release();

                    if (infoResult != Result.Success || info == null || string.IsNullOrEmpty(info.Value.LobbyId))
                    {
                        completed?.Invoke(infoResult, string.Empty);
                        return;
                    }

                    completed?.Invoke(Result.Success, info.Value.LobbyId);
                });
            });
        }

        private void OnConnectLogin(ref LoginCallbackInfo data)
        {
            Result resultCode = data.ResultCode;
            ProductUserId loggedInUserId = data.LocalUserId;
            ContinuanceToken continuanceToken = data.ContinuanceToken;
            Enqueue(() =>
            {
                if (loggingInWithSteam && resultCode == Result.InvalidUser && continuanceToken != null)
                {
                    CreateUserOptions createOptions = new CreateUserOptions
                    {
                        ContinuanceToken = continuanceToken
                    };
                    connectInterface.CreateUser(ref createOptions, null, OnSteamUserCreated);
                    return;
                }

                if (resultCode != Result.Success)
                {
                    if (!loggingInWithSteam && !triedCreateDeviceId)
                    {
                        triedCreateDeviceId = true;
                        if (!preserveSessionDuringAuthentication)
                        {
                            SetState(OnlineConnectionState.LoggingIn, null,
                                LocalizationManager.T("online_eos_creating_device_id"));
                        }
                        CreateDeviceId();
                        return;
                    }

                    HandleAuthenticationFailure(
                        LocalizationManager.Format("online_eos_device_login_failed", resultCode));
                    return;
                }

                CompleteConnectLogin(loggedInUserId);
            });
        }

        private void OnSteamUserCreated(ref Epic.OnlineServices.Connect.CreateUserCallbackInfo data)
        {
            Result resultCode = data.ResultCode;
            ProductUserId createdUserId = data.LocalUserId;
            Enqueue(() =>
            {
                if (resultCode != Result.Success)
                {
                    HandleAuthenticationFailure(
                        LocalizationManager.Format("online_eos_login_failed", resultCode));
                    return;
                }
                CompleteConnectLogin(createdUserId);
            });
        }

        private void CompleteConnectLogin(ProductUserId userId)
        {
            bool preservedSession = preserveSessionDuringAuthentication;
            connectLoginInProgress = false;
            preserveSessionDuringAuthentication = false;
            proactiveAuthenticationAttempts = 0;
            nextAuthenticationRetryAt = -1f;
#if NICO_DRAW_STEAM && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
            if (loggingInWithSteam) SteamPlatformAuth.ReleaseTicket();
#endif
            localUserId = userId;
            lobbyInterface = EOSManager.Instance.GetEOSLobbyInterface();
            p2pInterface = EOSManager.Instance.GetEOSP2PInterface();
            RegisterNotifications();
            if (!preservedSession)
            {
                SetState(OnlineConnectionState.Online, null,
                    LocalizationManager.Format("online_eos_online_as", LocalPlayerId));
            }
            else
            {
                Debug.Log("[PICO ONLINE] EOS authentication refreshed without leaving the active session.");
            }
            Action recovery = pendingAuthenticationRecovery;
            pendingAuthenticationRecovery = null;
            recovery?.Invoke();
        }

        private void HandleAuthenticationFailure(string message)
        {
            bool canRetryWithoutDroppingSession = preserveSessionDuringAuthentication
                && !shuttingDown
                && proactiveAuthenticationAttempts < 3;
            connectLoginInProgress = false;
            preserveSessionDuringAuthentication = false;
#if NICO_DRAW_STEAM && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
            if (loggingInWithSteam) SteamPlatformAuth.ReleaseTicket();
#endif
            if (canRetryWithoutDroppingSession)
            {
                float retryDelay = Mathf.Pow(2f, proactiveAuthenticationAttempts);
                nextAuthenticationRetryAt = Time.unscaledTime + retryDelay;
                Debug.LogWarning($"[PICO ONLINE] EOS authentication refresh failed; retrying in {retryDelay:0}s. {message}");
                return;
            }

            nextAuthenticationRetryAt = -1f;
            SetState(OnlineConnectionState.Error, CurrentLobby,
                string.IsNullOrEmpty(message)
                    ? LocalizationManager.T("online_session_disconnected")
                    : message);
        }

        private void BeginProactiveAuthenticationRefresh(ProductUserId expiringUserId)
        {
            if (shuttingDown || connectLoginInProgress
                || localUserId == null || expiringUserId == null
                || expiringUserId.ToString() != localUserId.ToString())
            {
                return;
            }

            proactiveAuthenticationAttempts++;
            nextAuthenticationRetryAt = -1f;
            Debug.Log("[PICO ONLINE] EOS authentication is expiring; requesting a fresh platform ticket.");
            BeginAuthentication(true);
        }

        private bool TryRecoverAuthentication(Result result, Action retry)
        {
            if (result != Result.InvalidAuth || authenticationRecoveryAttempts >= 1 || retry == null)
            {
                return false;
            }

            authenticationRecoveryAttempts++;
            pendingAuthenticationRecovery = retry;
            RemoveNotifications();
            Login();
            return true;
        }

        private void RegisterNotifications()
        {
            if (connectInterface != null && connectAuthExpirationNotificationId == 0)
            {
                AddNotifyAuthExpirationOptions expirationOptions = new AddNotifyAuthExpirationOptions();
                connectAuthExpirationNotificationId = connectInterface.AddNotifyAuthExpiration(
                    ref expirationOptions,
                    null,
                    (ref AuthExpirationCallbackInfo data) =>
                    {
                        ProductUserId expiringUserId = data.LocalUserId;
                        Enqueue(() => BeginProactiveAuthenticationRefresh(expiringUserId));
                    });
            }

            if (lobbyInterface != null && lobbyMemberStatusNotificationId == 0)
            {
                AddNotifyLobbyMemberStatusReceivedOptions memberOptions = new AddNotifyLobbyMemberStatusReceivedOptions();
                lobbyMemberStatusNotificationId = lobbyInterface.AddNotifyLobbyMemberStatusReceived(ref memberOptions, null, (ref LobbyMemberStatusReceivedCallbackInfo data) =>
                {
                    string targetId = data.TargetUserId != null ? data.TargetUserId.ToString() : string.Empty;
                    LobbyMemberStatus status = data.CurrentStatus;
                    Enqueue(() =>
                    {
                        bool localMembershipLost = targetId == LocalPlayerId
                            && (status == LobbyMemberStatus.Left || status == LobbyMemberStatus.Disconnected
                                || status == LobbyMemberStatus.Kicked || status == LobbyMemberStatus.Closed);
                        if (localMembershipLost)
                        {
                            HandleLocalLobbyDisconnected();
                            return;
                        }
                        bool hostWasLost = !isHost && hostPeer != null && targetId == hostPeer.ToString()
                            && (status == LobbyMemberStatus.Left || status == LobbyMemberStatus.Disconnected
                                || status == LobbyMemberStatus.Closed);
                        if (hostWasLost) HandleHostDisconnected();
                        else RefreshLobbyMembers(LocalizationManager.T("online_lobby_members_updated"));
                    });
                });

            }

            if (lobbyInterface != null && lobbyUpdateNotificationId == 0)
            {
                AddNotifyLobbyUpdateReceivedOptions updateOptions = new AddNotifyLobbyUpdateReceivedOptions();
                lobbyUpdateNotificationId = lobbyInterface.AddNotifyLobbyUpdateReceived(ref updateOptions, null, (ref LobbyUpdateReceivedCallbackInfo data) =>
                {
                    Enqueue(() => RefreshLobbyMembers(LocalizationManager.T("online_lobby_members_updated")));
                });
            }

            if (p2pInterface != null && p2pConnectionRequestNotificationId == 0)
            {
                AddNotifyPeerConnectionRequestOptions requestOptions = new AddNotifyPeerConnectionRequestOptions
                {
                    LocalUserId = localUserId,
                    SocketId = socketId
                };
                p2pConnectionRequestNotificationId = p2pInterface.AddNotifyPeerConnectionRequest(ref requestOptions, null, (ref OnIncomingConnectionRequestInfo data) =>
                {
                    ProductUserId remoteUserId = data.RemoteUserId;
                    Enqueue(() =>
                    {
                        AcceptConnectionOptions accept = new AcceptConnectionOptions
                        {
                            LocalUserId = localUserId,
                            RemoteUserId = remoteUserId,
                            SocketId = socketId
                        };
                        p2pInterface.AcceptConnection(ref accept);
                    });
                });
            }
        }

        private void RemoveNotifications()
        {
            if (connectInterface != null && connectAuthExpirationNotificationId != 0)
            {
                try
                {
                    connectInterface.RemoveNotifyAuthExpiration(connectAuthExpirationNotificationId);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("EOS authentication notification cleanup failed: " + ex.Message);
                }

                connectAuthExpirationNotificationId = 0;
            }

            if (lobbyInterface != null && lobbyMemberStatusNotificationId != 0)
            {
                try
                {
                    lobbyInterface.RemoveNotifyLobbyMemberStatusReceived(lobbyMemberStatusNotificationId);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("EOS lobby notification cleanup failed: " + ex.Message);
                }

                lobbyMemberStatusNotificationId = 0;
            }

            if (lobbyInterface != null && lobbyUpdateNotificationId != 0)
            {
                try
                {
                    lobbyInterface.RemoveNotifyLobbyUpdateReceived(lobbyUpdateNotificationId);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("EOS lobby update notification cleanup failed: " + ex.Message);
                }

                lobbyUpdateNotificationId = 0;
            }

            if (p2pInterface != null && p2pConnectionRequestNotificationId != 0)
            {
                try
                {
                    p2pInterface.RemoveNotifyPeerConnectionRequest(p2pConnectionRequestNotificationId);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("EOS P2P notification cleanup failed: " + ex.Message);
                }

                p2pConnectionRequestNotificationId = 0;
            }
        }

        private void CloseP2PConnections()
        {
            if (p2pInterface == null || localUserId == null)
            {
                return;
            }

            try
            {
                CloseConnectionsOptions options = new CloseConnectionsOptions
                {
                    LocalUserId = localUserId,
                    SocketId = socketId
                };
                p2pInterface.CloseConnections(ref options);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("EOS P2P cleanup failed: " + ex.Message);
            }
        }

        private void RefreshLobbyMembers(string message)
        {
            if (lobbyInterface == null || localUserId == null || string.IsNullOrEmpty(lobbyId))
            {
                return;
            }

            CopyLobbyDetailsHandleOptions options = new CopyLobbyDetailsHandleOptions
            {
                LobbyId = lobbyId,
                LocalUserId = localUserId
            };

            Result result = lobbyInterface.CopyLobbyDetailsHandle(ref options, out LobbyDetails details);
            if (result != Result.Success || details == null)
            {
                SetState(State, CurrentLobby, message);
                return;
            }

            LobbyDetailsGetMemberCountOptions countOptions = new LobbyDetailsGetMemberCountOptions();
            uint count = details.GetMemberCount(ref countOptions);
            LobbyDetailsGetLobbyOwnerOptions ownerOptions = new LobbyDetailsGetLobbyOwnerOptions();
            ProductUserId owner = details.GetLobbyOwner(ref ownerOptions);
            string ownerId = owner != null ? owner.ToString() : string.Empty;
            List<OnlinePlayerInfo> players = new List<OnlinePlayerInfo>();
            List<ProductUserId> previousPeers = new List<ProductUserId>(peers);
            bool localMemberFound = false;
            peers.Clear();
            hostPeer = null;

            for (uint i = 0; i < count; i++)
            {
                LobbyDetailsGetMemberByIndexOptions memberOptions = new LobbyDetailsGetMemberByIndexOptions { MemberIndex = i };
                ProductUserId member = details.GetMemberByIndex(ref memberOptions);
                if (member == null)
                {
                    continue;
                }

                string memberId = member.ToString();
                bool local = memberId == LocalPlayerId;
                if (local) localMemberFound = true;
                bool host = !string.IsNullOrEmpty(ownerId) ? memberId == ownerId : i == 0;
                if (host && !local)
                {
                    hostPeer = member;
                }
                if (isHost && roomRequiresProof && !local && !verifiedPrivatePeers.Contains(memberId))
                {
                    AcceptPeer(member);
                    continue;
                }
                if (!local)
                {
                    peers.Add(member);
                    AcceptPeer(member);
                }

                bool ready = readyByPlayerId.TryGetValue(memberId, out bool rememberedReady)
                    && rememberedReady;
                string displayName = local ? PlayerNameSettings.CurrentName : null;
                OnlinePlayerInfo previousPlayer = null;
                OnlinePlayerInfo[] oldPlayers = CurrentLobby?.Players;
                if (oldPlayers != null)
                    for (int oldIndex = 0; oldIndex < oldPlayers.Length; oldIndex++)
                        if (oldPlayers[oldIndex] != null && oldPlayers[oldIndex].PlayerId == memberId)
                        {
                            previousPlayer = oldPlayers[oldIndex];
                            if (!local) displayName = previousPlayer.DisplayName;
                            break;
                        }
                if (string.IsNullOrEmpty(displayName)) displayName = LocalizationManager.Format("online_player_number", i + 1);
                OnlinePlayerInfo refreshedPlayer = CreateRefreshedLobbyPlayer(memberId, displayName, host, ready, previousPlayer);
                players.Add(refreshedPlayer);
            }

            if (!localMemberFound)
            {
                details.Release();
                localMembershipMissingRefreshes++;
                if (localMembershipMissingRefreshes >= 2)
                    HandleLocalLobbyDisconnected();
                return;
            }
            localMembershipMissingRefreshes = 0;

            if (isHost && CurrentLobby?.Players != null)
            {
                for (int i = 0; i < previousPeers.Count; i++)
                {
                    ProductUserId previousPeer = previousPeers[i];
                    string previousId = previousPeer != null ? previousPeer.ToString() : string.Empty;
                    if (string.IsNullOrEmpty(previousId)
                        || (roomRequiresProof && !verifiedPrivatePeers.Contains(previousId))
                        || !lastPeerPacketAt.TryGetValue(previousId, out float heardAt)
                        || Time.unscaledTime - heardAt > 4f)
                    {
                        continue;
                    }

                    bool alreadyListed = false;
                    for (int p = 0; p < players.Count; p++)
                    {
                        if (players[p] != null && players[p].PlayerId == previousId)
                        {
                            alreadyListed = true;
                            break;
                        }
                    }
                    if (alreadyListed)
                    {
                        continue;
                    }

                    peers.Add(previousPeer);
                    for (int p = 0; p < CurrentLobby.Players.Length; p++)
                    {
                        OnlinePlayerInfo previousPlayer = CurrentLobby.Players[p];
                        if (previousPlayer != null && previousPlayer.PlayerId == previousId)
                        {
                            players.Add(previousPlayer);
                            break;
                        }
                    }
                }
            }

            if (CurrentLobby == null)
            {
                CurrentLobby = CreateLobbyInfo(lobbyId, isHost ? LocalizationManager.T("multi_default_room_name") : LocalizationManager.T("multi_friend_room_name"), 4);
            }

            CurrentLobby.Players = players.ToArray();
            if (isHost) AssignStablePlayerSlots(CurrentLobby.Players);
            if (!isHost)
            {
                if (hostPeer != null) hadRemoteHost = true;
                else if (hadRemoteHost)
                {
                    details.Release();
                    HandleHostDisconnected();
                    return;
                }
            }
            OnlineConnectionState refreshedState = sessionMode == SessionModePlaying
                ? OnlineConnectionState.Playing
                : State == OnlineConnectionState.Matching
                    ? OnlineConnectionState.Matching
                    : OnlineConnectionState.InLobby;
            SetState(refreshedState, CurrentLobby, message);
            if (isHost)
            {
                for (int i = 0; i < CurrentLobby.Players.Length; i++)
                {
                    OnlinePlayerInfo player = CurrentLobby.Players[i];
                    Broadcast(MessageReady, player.PlayerId + "|" + (player.IsReady ? "1" : "0"));
                }
                BroadcastSessionSync();
            }
            else if (hostPeer != null)
            {
                SendToHost(MessageReady, LocalPlayerId + "|" + (IsLocalReady() ? "1" : "0"));
                SendToHost(MessageSessionSyncRequest, string.Empty);
            }
            details.Release();
        }

        private void TickSessionRecovery()
        {
            if (string.IsNullOrEmpty(lobbyId) || CurrentLobby == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            RecoverSilentHostConnection(now);
            if (now >= nextLobbyRefreshAt)
            {
                nextLobbyRefreshAt = now + LobbyRefreshInterval;
                RefreshLobbyMembers(LocalizationManager.T("online_lobby_members_updated"));
            }

            if (now < nextSessionSyncAt)
            {
                return;
            }

            nextSessionSyncAt = now + SessionSyncInterval;
            if (isHost)
            {
                BroadcastSessionSync();
                if (CurrentLobby.Players != null)
                {
                    for (int i = 0; i < CurrentLobby.Players.Length; i++)
                    {
                        OnlinePlayerInfo player = CurrentLobby.Players[i];
                        if (player != null)
                        {
                            Broadcast(MessageReady, player.PlayerId + "|" + (player.IsReady ? "1" : "0"));
                        }
                    }
                }
            }
            else if (hostPeer != null)
            {
                SendPendingRoomProof();
                SendToHost(MessageReady, LocalPlayerId + "|" + (IsLocalReady() ? "1" : "0"));
            }
        }

        private void SendPendingRoomProof()
        {
            // Joining the EOS lobby can finish before the P2P connection is
            // usable (or before its previous asynchronous close completes).
            // The initial proof can then be lost. The host excludes unverified
            // members from session sync, so repeat the proof until that sync
            // acknowledges admission. Keep the room-code check on the host.
            if (isHost || hostPeer == null || lastAppliedSessionMode >= 0
                || string.IsNullOrEmpty(CurrentLobby?.RoomCode)
                || string.IsNullOrEmpty(lobbyId)) return;
            SendToHost(MessageJoinProof, CreateRoomProof(CurrentLobby.RoomCode, lobbyId));
        }

        private void RecoverSilentHostConnection(float now)
        {
            if (isHost || hostPeer == null || p2pInterface == null || localUserId == null)
            {
                return;
            }

            string hostId = hostPeer.ToString();
            if (!lastPeerPacketAt.TryGetValue(hostId, out float heardAt))
            {
                lastPeerPacketAt[hostId] = now;
                return;
            }
            if (now - heardAt < HostSilenceRecoverySeconds || now < nextHostP2PRecoveryAt)
            {
                return;
            }

            nextHostP2PRecoveryAt = now + HostRecoveryRetrySeconds;
            Debug.LogWarning($"[PICO ONLINE] host_silence seconds={now - heardAt:0.0} state={State}; rebuilding P2P connection");
            try
            {
                CloseConnectionOptions closeOptions = new CloseConnectionOptions
                {
                    LocalUserId = localUserId,
                    RemoteUserId = hostPeer,
                    SocketId = socketId
                };
                p2pInterface.CloseConnection(ref closeOptions);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[PICO ONLINE] host P2P reset failed: " + ex.Message);
            }

            AcceptPeer(hostPeer);
            SendPendingRoomProof();
            SendToHost(MessageReady, LocalPlayerId + "|" + (IsLocalReady() ? "1" : "0"));
        }

        private void BroadcastSessionSync()
        {
            if (!isHost || CurrentLobby == null)
            {
                return;
            }

            SessionSyncPayload payload = new SessionSyncPayload
            {
                Mode = sessionMode,
                StageId = string.IsNullOrEmpty(CurrentLobby.StageId) ? "1-1" : CurrentLobby.StageId,
                StageRevision = stageRevision,
                RetryRevision = retryRevision,
                Players = CurrentLobby.Players
            };
            Broadcast(MessageSessionSync, JsonUtility.ToJson(payload));
        }

        private void SendSessionSync(ProductUserId peer)
        {
            if (!isHost || peer == null || CurrentLobby == null) return;
            SessionSyncPayload payload = new SessionSyncPayload
            {
                Mode = sessionMode,
                StageId = string.IsNullOrEmpty(CurrentLobby.StageId) ? "1-1" : CurrentLobby.StageId,
                StageRevision = stageRevision,
                RetryRevision = retryRevision,
                Players = CurrentLobby.Players
            };
            Send(peer, MessageSessionSync, JsonUtility.ToJson(payload));
        }

        private void ApplySessionSync(ProductUserId peer, string json)
        {
            SessionSyncPayload payload = JsonUtility.FromJson<SessionSyncPayload>(json);
            if (payload == null)
            {
                return;
            }

            if (CurrentLobby == null)
            {
                CurrentLobby = CreateLobbyInfo(lobbyId, LocalizationManager.T("multi_friend_room_name"), 4);
            }
            CurrentLobby.StageId = string.IsNullOrEmpty(payload.StageId) ? "1-1" : payload.StageId;
            CurrentLobby.StageRevision = payload.StageRevision;
            CurrentLobby.RetryRevision = payload.RetryRevision;
            string previousRoster = BuildSessionRosterSignature(CurrentLobby.Players);
            if (!isHost && payload.Players != null && payload.Players.Length > 0)
            {
                CurrentLobby.Players = payload.Players;
            }
            bool rosterChanged = previousRoster != BuildSessionRosterSignature(CurrentLobby.Players);

            bool wasPlaying = State == OnlineConnectionState.Playing;
            bool modeChanged = payload.Mode != lastAppliedSessionMode;
            bool stageChanged = payload.StageRevision > lastAppliedStageRevision;
            bool retryChanged = payload.RetryRevision > lastAppliedRetryRevision
                && (lastAppliedRetryRevision >= 0 || (wasPlaying && payload.RetryRevision > 0));
            lastAppliedSessionMode = payload.Mode;
            lastAppliedStageRevision = Mathf.Max(lastAppliedStageRevision, payload.StageRevision);
            lastAppliedRetryRevision = Mathf.Max(lastAppliedRetryRevision, payload.RetryRevision);
            sessionMode = payload.Mode;
            stageRevision = Mathf.Max(stageRevision, payload.StageRevision);
            retryRevision = Mathf.Max(retryRevision, payload.RetryRevision);

            if (payload.Mode == SessionModePlaying && (modeChanged || stageChanged || State != OnlineConnectionState.Playing))
            {
                SetState(OnlineConnectionState.Playing, CurrentLobby, LocalizationManager.Format("online_starting_stage", CurrentLobby.StageId));
            }
            else if (payload.Mode == SessionModeStageSelect && modeChanged)
            {
                SetState(OnlineConnectionState.InLobby, CurrentLobby, LocalizationManager.T("online_stage_select_opened"));
            }
            else if (payload.Mode == SessionModeLobby && modeChanged)
            {
                SetState(OnlineConnectionState.InLobby, CurrentLobby, LocalizationManager.T("online_stage_select_closed"));
            }
            else if (rosterChanged)
            {
                // A late join does not change the session mode or stage revision.
                // Still notify gameplay systems so the new avatar is created and
                // every existing peer republishes its current body to the joiner.
                SetState(State, CurrentLobby, LocalizationManager.T("online_lobby_members_updated"));
            }

            if (retryChanged)
            {
                GimmickDataReceived?.Invoke(new OnlineGimmickData
                {
                    PlayerId = peer != null ? peer.ToString() : GetHostPlayerId(),
                    StageId = CurrentLobby.StageId,
                    StageRevision = CurrentLobby.StageRevision,
                    RetryRevision = CurrentLobby.RetryRevision - 1,
                    ContentFingerprint = ContentIntegrityVerifier.Fingerprint,
                    ObjectId = CurrentLobby.StageId,
                    Kind = "stage_retry",
                    Json = "{}"
                });
            }
        }

        private static string BuildSessionRosterSignature(OnlinePlayerInfo[] players)
        {
            if (players == null || players.Length == 0) return string.Empty;
            List<string> entries = new List<string>(players.Length);
            for (int i = 0; i < players.Length; i++)
            {
                OnlinePlayerInfo player = players[i];
                if (player == null || string.IsNullOrEmpty(player.PlayerId)) continue;
                entries.Add(player.PlayerId + ":" + player.PlayerSlot + ":" + (player.IsHost ? "1" : "0"));
            }
            entries.Sort(StringComparer.Ordinal);
            return string.Join("|", entries);
        }

        private string GetHostPlayerId()
        {
            if (CurrentLobby?.Players != null)
            {
                for (int i = 0; i < CurrentLobby.Players.Length; i++)
                {
                    if (CurrentLobby.Players[i] != null && CurrentLobby.Players[i].IsHost)
                    {
                        return CurrentLobby.Players[i].PlayerId;
                    }
                }
            }
            return hostPeer != null ? hostPeer.ToString() : "eos-host";
        }

        private void ResetSessionTracking()
        {
            nextLobbyRefreshAt = 0f;
            nextSessionSyncAt = 0f;
            nextHostP2PRecoveryAt = 0f;
            nextSendFailureLogAt = 0f;
            sessionMode = SessionModeLobby;
            stageRevision = 0;
            retryRevision = 0;
            lastAppliedSessionMode = -1;
            lastAppliedStageRevision = -1;
            lastAppliedRetryRevision = -1;
            bodyChunkAssemblies.Clear();
            fragmentAssemblies.Clear();
        }

        private void PumpP2P()
        {
            if (p2pInterface == null || localUserId == null)
            {
                return;
            }

            // Carried objects add transform traffic. Drain a generous number of
            // packets so movement snapshots never accumulate behind that traffic.
            for (int i = 0; i < 64; i++)
            {
                GetNextReceivedPacketSizeOptions sizeOptions = new GetNextReceivedPacketSizeOptions { LocalUserId = localUserId };
                Result sizeResult = p2pInterface.GetNextReceivedPacketSize(ref sizeOptions, out uint size);
                if (sizeResult != Result.Success || size == 0)
                {
                    return;
                }

                byte[] buffer = new byte[size];
                ProductUserId peer = null;
                SocketId receivedSocket = SocketId.Empty;
                ReceivePacketOptions receiveOptions = new ReceivePacketOptions
                {
                    LocalUserId = localUserId,
                    MaxDataSizeBytes = size
                };

                Result receiveResult = p2pInterface.ReceivePacket(ref receiveOptions, ref peer, ref receivedSocket, out byte channel, new ArraySegment<byte>(buffer), out uint written);
                if (receiveResult != Result.Success)
                {
                    return;
                }

                string line = Encoding.UTF8.GetString(buffer, 0, (int)written);
                HandleMessage(peer, line);
            }
        }

        private void HandleMessage(ProductUserId peer, string line)
        {
            // CloseConnections is asynchronous. Packets queued by the old room
            // may still be readable after LeaveLobby; accepting a late session
            // sync would recreate CurrentLobby and put the client back in Playing.
            if (string.IsNullOrEmpty(lobbyId) || CurrentLobby == null)
            {
                return;
            }

            if (peer != null)
            {
                if (!isHost && hostPeer != null && peer.ToString() == hostPeer.ToString()
                    && lastPeerPacketAt.TryGetValue(peer.ToString(), out float previousPacketAt)
                    && Time.unscaledTime - previousPacketAt >= HostSilenceRecoverySeconds)
                {
                    Debug.Log($"[PICO ONLINE] host_connection_recovered silence={Time.unscaledTime - previousPacketAt:0.0}s");
                }
                lastPeerPacketAt[peer.ToString()] = Time.unscaledTime;
            }
            int split = line.IndexOf('\t');
            if (split <= 0)
            {
                return;
            }

            string type = line.Substring(0, split);
            string payload = line.Substring(split + 1);
            if (isHost && roomRequiresProof && peer != null
                && !verifiedPrivatePeers.Contains(peer.ToString()))
            {
                if (type == MessageJoinProof) VerifyPrivateRoomPeer(peer, payload);
                return;
            }
            if (type == MessageFragment)
            {
                HandleFragment(peer, payload);
                return;
            }
            if (type == MessageReady)
            {
                string[] parts = payload.Split('|');
                if (parts.Length == 2)
                {
                    if (isHost && peer != null)
                    {
                        EnsureSessionPeer(peer);
                    }
                    string readyPlayerId = isHost && peer != null ? peer.ToString() : parts[0];
                    bool ready = parts[1] == "1";
                    SetPlayerReady(readyPlayerId, ready);
                    SetState(State, CurrentLobby, LocalizationManager.T("online_ready_changed"));
                    if (isHost)
                    {
                        Broadcast(MessageReady, readyPlayerId + "|" + (ready ? "1" : "0"), peer);
                    }
                }
            }
            else if (type == MessageStart)
            {
                if (CurrentLobby == null)
                {
                    CurrentLobby = CreateLobbyInfo(lobbyId, LocalizationManager.T("multi_friend_room_name"), 4);
                }

                CurrentLobby.StageId = string.IsNullOrEmpty(payload) ? "1-1" : payload;
                SetState(OnlineConnectionState.Playing, CurrentLobby, LocalizationManager.Format("online_starting_stage", CurrentLobby.StageId));
            }
            else if (type == MessageStageSelect)
            {
                string message = payload == "close"
                    ? LocalizationManager.T("online_stage_select_closed")
                    : LocalizationManager.T("online_stage_select_opened");
                SetState(OnlineConnectionState.InLobby, CurrentLobby, message);
            }
            else if (type == MessageSessionSync)
            {
                ApplySessionSync(peer, payload);
            }
            else if (type == MessageSessionSyncRequest && isHost && peer != null)
            {
                EnsureSessionPeer(peer);
                SendSessionSync(peer);
            }
            else if (type == MessageState)
            {
                OnlinePlayerState state = DeserializeRealtimeState(payload);
                if (isHost && peer != null && state != null)
                {
                    EnsureSessionPeer(peer);
                    string connectionId = peer.ToString();
                    state.PlayerId = OnlinePlayerIdentity.ValidateOrPrimary(state.PlayerId, connectionId);
                    state.ConnectionId = connectionId;
                    state.PlayerSlot = PlayerColorPalette.GetLobbyPlayerSlot(CurrentLobby, state.PlayerId);
                    payload = SerializeRealtimeState(state);
                }
                PlayerStateReceived?.Invoke(state);
                if (isHost)
                {
                    BroadcastRealtimeState(payload, peer);
                }
            }
            else if (type == MessageBody)
            {
                HandleBodyPayload(peer, payload);
            }
            else if (type == MessageBodyChunk)
            {
                HandleBodyChunk(peer, payload);
            }
            else if (type == MessageCarry)
            {
                OnlineCarryData carryData = JsonUtility.FromJson<OnlineCarryData>(payload);
                if (isHost && peer != null && carryData != null)
                {
                    carryData.CarrierPlayerId = OnlinePlayerIdentity.ValidateOrPrimary(carryData.CarrierPlayerId, peer.ToString());
                    payload = JsonUtility.ToJson(carryData);
                }
                CarryDataReceived?.Invoke(carryData);
                if (isHost)
                {
                    Broadcast(type, payload, peer);
                }
            }
            else if (type == MessageGimmick)
            {
                OnlineGimmickData gimmickData = JsonUtility.FromJson<OnlineGimmickData>(payload);
                if (isHost && peer != null && gimmickData != null)
                {
                    EnsureSessionPeer(peer);
                    gimmickData.PlayerId = OnlinePlayerIdentity.ValidateOrPrimary(gimmickData.PlayerId, peer.ToString());
                    payload = JsonUtility.ToJson(gimmickData);
                }
                GimmickDataReceived?.Invoke(gimmickData);
                if (isHost && gimmickData != null && ShouldRelayParticipantGimmick(gimmickData.Kind))
                {
                    if (IsRealtimeGimmickKind(gimmickData.Kind))
                    {
                        BroadcastRealtimeGimmick(payload, peer);
                    }
                    else
                    {
                        BroadcastReliableGimmick(payload, peer);
                    }
                }
            }
        }

        private void VerifyPrivateRoomPeer(ProductUserId peer, string suppliedProof)
        {
            if (peer == null) return;
            string expected = CreateRoomProof(hostRoomCode, lobbyId);
            if (!FixedTimeEquals(expected, suppliedProof))
            {
                KickLobbyMember(peer);
                return;
            }

            verifiedPrivatePeers.Add(peer.ToString());
            Debug.Log("[PICO ONLINE] private_room_peer_verified");
            EnsureSessionPeer(peer);
            RefreshLobbyMembers(LocalizationManager.T("online_lobby_members_updated"));
        }

        private void KickLobbyMember(ProductUserId peer)
        {
            if (lobbyInterface == null || localUserId == null || peer == null || string.IsNullOrEmpty(lobbyId)) return;
            KickMemberOptions options = new KickMemberOptions
            {
                LobbyId = lobbyId,
                LocalUserId = localUserId,
                TargetUserId = peer
            };
            lobbyInterface.KickMember(ref options, null, (ref KickMemberCallbackInfo data) => { });
        }

        private static string CreateRoomProof(string roomCode, string targetLobbyId)
        {
            if (string.IsNullOrEmpty(roomCode) || string.IsNullOrEmpty(targetLobbyId)) return string.Empty;
            return ContentIntegrityVerifier.HashString(roomCode + "|" + targetLobbyId);
        }

        private static bool FixedTimeEquals(string expected, string actual)
        {
            if (expected == null || actual == null || expected.Length != actual.Length) return false;
            int difference = 0;
            for (int i = 0; i < expected.Length; i++) difference |= expected[i] ^ actual[i];
            return difference == 0;
        }

        private void HandleHostDisconnected()
        {
            LeaveLobby();
            SetState(OnlineConnectionState.Error, null, LocalizationManager.T("online_host_disconnected"));
        }

        private void HandleLocalLobbyDisconnected()
        {
            if (string.IsNullOrEmpty(lobbyId) && CurrentLobby == null) return;
            randomMatchOperation++;
            roomJoinOperation++;
            CancelScheduledRandomSearch();
            CloseP2PConnections();
            peers.Clear();
            readyByPlayerId.Clear();
            lastPeerPacketAt.Clear();
            bodyChunkAssemblies.Clear();
            playerSlotsById.Clear();
            verifiedPrivatePeers.Clear();
            roomRequiresProof = false;
            hadRemoteHost = false;
            localMembershipMissingRefreshes = 0;
            hostRoomCode = string.Empty;
            lobbyId = null;
            hostPeer = null;
            CurrentLobby = null;
            isHost = false;
            ResetSessionTracking();
            SetState(OnlineConnectionState.Error, null,
                LocalizationManager.T("online_session_disconnected"));
        }

        private void Broadcast(string type, string payload, ProductUserId except = null)
        {
            for (int i = 0; i < peers.Count; i++)
            {
                if (except != null && peers[i].ToString() == except.ToString())
                {
                    continue;
                }

                Send(peers[i], type, payload);
            }
        }

        private void EnsureSessionPeer(ProductUserId peer)
        {
            if (peer == null || peer.ToString() == LocalPlayerId)
            {
                return;
            }

            lastPeerPacketAt[peer.ToString()] = Time.unscaledTime;

            bool listedPeer = false;
            for (int i = 0; i < peers.Count; i++)
            {
                if (peers[i] != null && peers[i].ToString() == peer.ToString())
                {
                    listedPeer = true;
                    break;
                }
            }
            if (!listedPeer)
            {
                peers.Add(peer);
                AcceptPeer(peer);
            }

            if (CurrentLobby == null)
            {
                return;
            }

            List<OnlinePlayerInfo> players = new List<OnlinePlayerInfo>(CurrentLobby.Players ?? Array.Empty<OnlinePlayerInfo>());
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != null && players[i].PlayerId == peer.ToString())
                {
                    return;
                }
            }

            if (players.Count >= Mathf.Max(2, CurrentLobby.MaxPlayers))
            {
                return;
            }

            bool ready = readyByPlayerId.TryGetValue(peer.ToString(), out bool rememberedReady) && rememberedReady;
            players.Add(CreatePlayer(
                peer.ToString(),
                LocalizationManager.Format("online_player_number", players.Count + 1),
                false,
                ready));
            CurrentLobby.Players = players.ToArray();
        }

        private void BroadcastRealtimeState(string payload, ProductUserId except = null)
        {
            for (int i = 0; i < peers.Count; i++)
            {
                if (except != null && peers[i].ToString() == except.ToString()) continue;
                SendRealtimeState(peers[i], payload);
            }
        }

        private void SendRealtimeStateToHost(string payload)
        {
            if (hostPeer == null) return;
            SendRealtimeState(hostPeer, payload);
        }

        private void SendRealtimeState(ProductUserId remote, string payload)
        {
            Send(remote, MessageState, payload, RealtimeStateChannel, PacketReliability.UnreliableUnordered);
        }

        private static string SerializeRealtimeState(OnlinePlayerState state)
        {
            return JsonUtility.ToJson(RealtimePlayerStatePayload.FromState(state));
        }

        private static OnlinePlayerState DeserializeRealtimeState(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return null;
            // Accept the previous verbose representation so local development
            // builds fail gracefully while both peers are being updated.
            if (payload.IndexOf("\"PlayerId\"", StringComparison.Ordinal) >= 0)
                return JsonUtility.FromJson<OnlinePlayerState>(payload);
            RealtimePlayerStatePayload compact =
                JsonUtility.FromJson<RealtimePlayerStatePayload>(payload);
            return compact?.ToState();
        }

        private void BroadcastRealtimeGimmick(string payload, ProductUserId except = null)
        {
            for (int i = 0; i < peers.Count; i++)
            {
                if (except != null && peers[i].ToString() == except.ToString()) continue;
                Send(peers[i], MessageGimmick, payload, RealtimeGimmickChannel, PacketReliability.UnreliableUnordered);
            }
        }

        private void SendRealtimeGimmickToHost(string payload)
        {
            if (hostPeer == null) return;
            Send(hostPeer, MessageGimmick, payload, RealtimeGimmickChannel, PacketReliability.UnreliableUnordered);
        }

        private void BroadcastReliableGimmick(string payload, ProductUserId except = null)
        {
            for (int i = 0; i < peers.Count; i++)
            {
                if (except != null && peers[i].ToString() == except.ToString()) continue;
                Send(peers[i], MessageGimmick, payload, ReliableGimmickChannel, PacketReliability.ReliableOrdered);
            }
        }

        private void SendReliableGimmickToHost(string payload)
        {
            if (hostPeer == null) return;
            Send(hostPeer, MessageGimmick, payload, ReliableGimmickChannel, PacketReliability.ReliableOrdered);
        }

        private void BroadcastBody(string payload, ProductUserId except = null)
        {
            for (int i = 0; i < peers.Count; i++)
            {
                if (except != null && peers[i].ToString() == except.ToString()) continue;
                SendBodyPayload(peers[i], payload);
            }
        }

        private void SendBodyToHost(string payload)
        {
            if (hostPeer == null) return;
            SendBodyPayload(hostPeer, payload);
        }

        private void SendBodyPayload(ProductUserId remote, string payload)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(payload ?? string.Empty);
            if (bytes.Length <= BodyChunkRawBytes)
            {
                Send(remote, MessageBody, payload, BodyChannel, PacketReliability.ReliableOrdered);
                return;
            }

            string transferId = LocalPlayerId + "-" + (++nextBodyTransferId).ToString("X8");
            int chunkCount = Mathf.CeilToInt(bytes.Length / (float)BodyChunkRawBytes);
            for (int i = 0; i < chunkCount; i++)
            {
                int offset = i * BodyChunkRawBytes;
                int length = Mathf.Min(BodyChunkRawBytes, bytes.Length - offset);
                string encoded = Convert.ToBase64String(bytes, offset, length);
                Send(
                    remote,
                    MessageBodyChunk,
                    transferId + "|" + i + "|" + chunkCount + "|" + encoded,
                    BodyChannel,
                    PacketReliability.ReliableOrdered);
            }
        }

        private void HandleBodyChunk(ProductUserId peer, string payload)
        {
            string[] parts = payload.Split(new[] { '|' }, 4);
            if (parts.Length != 4
                || !int.TryParse(parts[1], out int index)
                || !int.TryParse(parts[2], out int count)
                || count <= 0 || count > 2048 || index < 0 || index >= count)
            {
                return;
            }
            byte[] chunk;
            try { chunk = Convert.FromBase64String(parts[3]); }
            catch (FormatException) { return; }

            string peerId = peer != null ? peer.ToString() : "unknown";
            string key = peerId + "|" + parts[0];
            if (!bodyChunkAssemblies.TryGetValue(key, out BodyChunkAssembly assembly)
                || assembly.Chunks.Length != count)
            {
                assembly = new BodyChunkAssembly { Chunks = new byte[count][] };
                bodyChunkAssemblies[key] = assembly;
            }
            if (assembly.Chunks[index] == null)
            {
                assembly.Chunks[index] = chunk;
                assembly.Received++;
            }
            if (assembly.Received != count) return;

            int totalLength = 0;
            for (int i = 0; i < count; i++) totalLength += assembly.Chunks[i].Length;
            byte[] combined = new byte[totalLength];
            int writeOffset = 0;
            for (int i = 0; i < count; i++)
            {
                Buffer.BlockCopy(assembly.Chunks[i], 0, combined, writeOffset, assembly.Chunks[i].Length);
                writeOffset += assembly.Chunks[i].Length;
            }
            bodyChunkAssemblies.Remove(key);
            HandleBodyPayload(peer, Encoding.UTF8.GetString(combined));
        }

        private void HandleBodyPayload(ProductUserId peer, string payload)
        {
            OnlineBodyData bodyData = JsonUtility.FromJson<OnlineBodyData>(payload);
            if (bodyData == null || string.IsNullOrEmpty(bodyData.PlayerId)) return;
            if (isHost && peer != null)
            {
                string connectionId = peer.ToString();
                bodyData.PlayerId = OnlinePlayerIdentity.ValidateOrPrimary(bodyData.PlayerId, connectionId);
                bodyData.ConnectionId = connectionId;
                payload = JsonUtility.ToJson(bodyData);
            }
            BodyDataReceived?.Invoke(bodyData);
            if (isHost) BroadcastBody(payload, peer);
        }

        private void AssignStablePlayerSlots(OnlinePlayerInfo[] players)
        {
            if (players == null) return;

            HashSet<string> activeIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && !string.IsNullOrEmpty(players[i].PlayerId))
                    activeIds.Add(players[i].PlayerId);
            List<string> staleIds = new List<string>();
            foreach (string rememberedId in playerSlotsById.Keys)
                if (!activeIds.Contains(rememberedId)) staleIds.Add(rememberedId);
            for (int i = 0; i < staleIds.Count; i++) playerSlotsById.Remove(staleIds[i]);

            for (int i = 0; i < players.Length; i++)
            {
                OnlinePlayerInfo host = players[i];
                if (host == null || !host.IsHost || string.IsNullOrEmpty(host.PlayerId)) continue;
                if (!playerSlotsById.ContainsKey(host.PlayerId)) playerSlotsById[host.PlayerId] = 0;
                host.PlayerSlot = playerSlotsById[host.PlayerId];
                break;
            }

            for (int i = 0; i < players.Length; i++)
            {
                OnlinePlayerInfo player = players[i];
                if (player == null || string.IsNullOrEmpty(player.PlayerId)) continue;
                if (playerSlotsById.TryGetValue(player.PlayerId, out int remembered))
                {
                    player.PlayerSlot = remembered;
                    continue;
                }

                bool[] used = new bool[4];
                foreach (int slot in playerSlotsById.Values)
                    if (slot >= 0 && slot < used.Length) used[slot] = true;
                int assigned = player.IsHost ? 0 : -1;
                if (assigned >= 0 && used[assigned]) assigned = -1;
                for (int slot = 0; assigned < 0 && slot < used.Length; slot++)
                    if (!used[slot]) assigned = slot;
                if (assigned < 0) assigned = (player.PlayerId.GetHashCode() & int.MaxValue) % 4;
                playerSlotsById[player.PlayerId] = assigned;
                player.PlayerSlot = assigned;
            }
        }

        private void SendToHost(string type, string payload)
        {
            if (hostPeer == null) return;
            Send(hostPeer, type, payload);
        }

        private void Send(ProductUserId remote, string type, string payload)
        {
            Send(remote, type, payload, ReliableChannel, PacketReliability.ReliableOrdered);
        }

        private void Send(ProductUserId remote, string type, string payload, byte channel, PacketReliability reliability)
        {
            if (p2pInterface == null || localUserId == null || remote == null)
            {
                return;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(type + "\t" + (payload ?? string.Empty));
            if (bytes.Length > MaxP2PPacketBytes && type != MessageFragment)
            {
                SendFragmented(remote, bytes, channel, reliability);
                return;
            }
            SendPacketBytes(remote, type, bytes, channel, reliability);
        }

        private void SendFragmented(
            ProductUserId remote,
            byte[] messageBytes,
            byte channel,
            PacketReliability reliability)
        {
            if (messageBytes.Length > MaxReassembledBytes)
            {
                Debug.LogWarning("[PICO ONLINE] Fragmented message exceeds the reassembly limit.");
                return;
            }

            string transferId = (++nextFragmentTransferId).ToString("X8");
            int count = Mathf.CeilToInt(messageBytes.Length / (float)FragmentRawBytes);
            for (int i = 0; i < count; i++)
            {
                int offset = i * FragmentRawBytes;
                int length = Mathf.Min(FragmentRawBytes, messageBytes.Length - offset);
                string payload = transferId + "|" + i + "|" + count + "|"
                    + Convert.ToBase64String(messageBytes, offset, length);
                byte[] fragmentBytes = Encoding.UTF8.GetBytes(MessageFragment + "\t" + payload);
                SendPacketBytes(remote, MessageFragment, fragmentBytes, channel, reliability);
            }
        }

        private void SendPacketBytes(
            ProductUserId remote,
            string messageType,
            byte[] bytes,
            byte channel,
            PacketReliability reliability)
        {
            // Final invariant at the only production EOS SendPacket call site.
            // Even if a future message path accidentally bypasses Send's normal
            // fragmentation check, never hand an oversized packet to EOS.
            if (bytes == null || bytes.Length > MaxP2PPacketBytes)
            {
                Debug.LogError(
                    $"[PICO ONLINE] oversized_packet_blocked bytes={bytes?.Length ?? 0} "
                    + $"limit={MaxP2PPacketBytes} type={messageType} channel={channel}");
                return;
            }
            SendPacketOptions options = new SendPacketOptions
            {
                LocalUserId = localUserId,
                RemoteUserId = remote,
                SocketId = socketId,
                Channel = channel,
                Data = new ArraySegment<byte>(bytes),
                // Realtime snapshots are superseded by the next packet and must
                // not be queued during a connection interruption. Reliable
                // controls/body data still wait for delivery as before.
                AllowDelayedDelivery = reliability != PacketReliability.UnreliableUnordered,
                Reliability = reliability,
                DisableAutoAcceptConnection = false
            };
            Result result = p2pInterface.SendPacket(ref options);
            if (result != Result.Success && Time.unscaledTime >= nextSendFailureLogAt)
            {
                nextSendFailureLogAt = Time.unscaledTime + 2f;
                Debug.LogWarning($"[PICO ONLINE] send_failed result={result} type={messageType} channel={channel} remote={remote}");
            }
        }

        private void HandleFragment(ProductUserId peer, string payload)
        {
            string[] parts = payload.Split(new[] { '|' }, 4);
            if (parts.Length != 4
                || !int.TryParse(parts[1], out int index)
                || !int.TryParse(parts[2], out int count)
                || count <= 0 || count > MaxFragmentCount || index < 0 || index >= count
                || parts[0].Length != 8
                || parts[3].Length > ((FragmentRawBytes + 2) / 3) * 4)
            {
                return;
            }

            byte[] chunk;
            try { chunk = Convert.FromBase64String(parts[3]); }
            catch (FormatException) { return; }
            if (chunk.Length == 0 || chunk.Length > FragmentRawBytes
                || (index < count - 1 && chunk.Length != FragmentRawBytes)) return;

            float now = Time.unscaledTime;
            if (fragmentAssemblies.Count > 128)
            {
                List<string> stale = new List<string>();
                foreach (KeyValuePair<string, FragmentAssembly> pair in fragmentAssemblies)
                    if (now - pair.Value.CreatedAt > 5f) stale.Add(pair.Key);
                for (int i = 0; i < stale.Count; i++) fragmentAssemblies.Remove(stale[i]);
                if (fragmentAssemblies.Count > 128) fragmentAssemblies.Clear();
            }

            string peerId = peer != null ? peer.ToString() : "unknown";
            string key = peerId + "|" + parts[0];
            if (!fragmentAssemblies.TryGetValue(key, out FragmentAssembly assembly)
                || now - assembly.CreatedAt > 5f)
            {
                assembly = new FragmentAssembly
                {
                    Chunks = new byte[count][],
                    CreatedAt = now
                };
                fragmentAssemblies[key] = assembly;
            }
            if (assembly.Chunks.Length != count) return;
            if (assembly.Chunks[index] == null)
            {
                if (assembly.ReceivedBytes > MaxReassembledBytes - chunk.Length)
                {
                    fragmentAssemblies.Remove(key);
                    return;
                }
                assembly.Chunks[index] = chunk;
                assembly.Received++;
                assembly.ReceivedBytes += chunk.Length;
            }
            if (assembly.Received != count) return;

            byte[] combined = new byte[assembly.ReceivedBytes];
            int writeOffset = 0;
            for (int i = 0; i < count; i++)
            {
                Buffer.BlockCopy(assembly.Chunks[i], 0, combined, writeOffset, assembly.Chunks[i].Length);
                writeOffset += assembly.Chunks[i].Length;
            }
            fragmentAssemblies.Remove(key);
            string message = Encoding.UTF8.GetString(combined);
            if (!message.StartsWith(MessageFragment + "\t", StringComparison.Ordinal))
                HandleMessage(peer, message);
        }

        private void AcceptPeer(ProductUserId peer)
        {
            if (p2pInterface == null || peer == null)
            {
                return;
            }

            AcceptConnectionOptions options = new AcceptConnectionOptions
            {
                LocalUserId = localUserId,
                RemoteUserId = peer,
                SocketId = socketId
            };
            p2pInterface.AcceptConnection(ref options);
        }

        private bool RequireLoggedIn()
        {
            if (localUserId == null || lobbyInterface == null || p2pInterface == null)
            {
                SetState(OnlineConnectionState.Error, CurrentLobby, LocalizationManager.T("online_eos_not_logged_in"));
                return false;
            }

            return true;
        }

        private bool IsLocalReady()
        {
            if (CurrentLobby?.Players == null)
            {
                return false;
            }

            for (int i = 0; i < CurrentLobby.Players.Length; i++)
            {
                if (CurrentLobby.Players[i].PlayerId == LocalPlayerId)
                {
                    return CurrentLobby.Players[i].IsReady;
                }
            }

            return false;
        }

        private void SetLocalReady(bool ready)
        {
            SetPlayerReady(LocalPlayerId, ready);
        }

        private void SetPlayerReady(string playerId, bool ready)
        {
            if (string.IsNullOrEmpty(playerId))
            {
                return;
            }
            readyByPlayerId[playerId] = ready;
            if (CurrentLobby?.Players == null)
            {
                return;
            }

            for (int i = 0; i < CurrentLobby.Players.Length; i++)
            {
                if (CurrentLobby.Players[i].PlayerId == playerId)
                {
                    CurrentLobby.Players[i].IsReady = ready;
                    return;
                }
            }
        }

        private void SetState(OnlineConnectionState state, OnlineLobbyInfo lobby, string message)
        {
            State = state;
            StateChanged?.Invoke(state, lobby, message);
        }

        private void Enqueue(Action action)
        {
            if (shuttingDown)
            {
                return;
            }

            lock (mainThreadActions)
            {
                mainThreadActions.Enqueue(action);
            }
        }

        private static void EnsureEosManager()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EOSManager>() == null)
            {
                new GameObject("EOSManager").AddComponent<EOSManager>();
            }
        }

        private static OnlineLobbyInfo CreateLobbyInfo(string id, string name, int maxPlayers)
        {
            return CreateLobbyInfo(id, name, maxPlayers, string.Empty);
        }

        private static OnlineLobbyInfo CreateLobbyInfo(string id, string name, int maxPlayers, string roomCode)
        {
            return CreateLobbyInfo(id, name, maxPlayers, roomCode, OnlineLobbyMode.Room);
        }

        private static OnlineLobbyInfo CreateLobbyInfo(string id, string name, int maxPlayers, string roomCode,
            OnlineLobbyMode mode)
        {
            return new OnlineLobbyInfo
            {
                LobbyId = id,
                RoomCode = roomCode,
                RoomName = name,
                MaxPlayers = maxPlayers,
                StageId = "1-1",
                Mode = mode,
                Players = Array.Empty<OnlinePlayerInfo>()
            };
        }

        private static string GenerateRoomCode()
        {
            StringBuilder builder = new StringBuilder(6);
            for (int i = 0; i < 6; i++)
            {
                builder.Append(RoomCodeAlphabet[UnityEngine.Random.Range(0, RoomCodeAlphabet.Length)]);
            }

            return builder.ToString();
        }

        private static bool IsRoomCode(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 6)
            {
                return false;
            }

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c < 'A' || c > 'Z')
                {
                    return false;
                }
            }

            return true;
        }

        private static OnlinePlayerInfo CreateRefreshedLobbyPlayer(string playerId, string displayName,
            bool host, bool ready, OnlinePlayerInfo previous)
        {
            OnlinePlayerInfo refreshed = CreatePlayer(playerId, displayName, host, ready);
            // EOS membership does not contain the device/seat metadata delivered
            // by player snapshots. An unchanged member must retain that data.
            if (previous != null && previous.PlayerId == playerId)
            {
                refreshed.ConnectionId = previous.ConnectionId;
                refreshed.LocalPlayerIndex = previous.LocalPlayerIndex;
                refreshed.InputDevice = previous.InputDevice;
                refreshed.PlayerSlot = previous.PlayerSlot;
            }
            return refreshed;
        }

        private static OnlinePlayerInfo CreatePlayer(string playerId, string displayName, bool host, bool ready)
        {
            return new OnlinePlayerInfo
            {
                PlayerId = playerId,
                DisplayName = displayName,
                IsHost = host,
                IsReady = ready
            };
        }
    }
}
#else
using System;

namespace DrawBody.Prototype
{
    internal sealed class EosOnlineBackend : IOnlineBackend
    {
        public event Action<OnlineConnectionState, OnlineLobbyInfo, string> StateChanged;
        public event Action<OnlinePlayerState> PlayerStateReceived;
        public event Action<OnlineBodyData> BodyDataReceived;
        public event Action<OnlineCarryData> CarryDataReceived;
        public event Action<OnlineGimmickData> GimmickDataReceived;
        public OnlineConnectionState State { get; private set; }
        public OnlineLobbyInfo CurrentLobby { get; private set; }
        public string LocalPlayerId => "eos-disabled";
        public void Initialize() => SetState(OnlineConnectionState.Error, null, LocalizationManager.T("online_eos_disabled"));
        public void Login() => SetState(OnlineConnectionState.Error, null, LocalizationManager.T("online_eos_disabled"));
        public void Tick() { }
        public void Shutdown() { CurrentLobby = null; State = OnlineConnectionState.Offline; }
        public void StartRandomMatch() { }
        public void CreateRoom(string roomName, int maxPlayers, bool isPrivate) { }
        public void JoinRoom(string roomId) { }
        public void LeaveLobby() { }
        public void SetReady(bool ready) { }
        public void OpenStageSelect() { }
        public void CloseStageSelect() { }
        public void StartGame(string stageId) { }
        public void SendBodyData(OnlineBodyData bodyData) { }
        public void SendInput(OnlineInputData inputData) { }
        public void SendPlayerState(OnlinePlayerState playerState) { }
        public void SendCarryData(OnlineCarryData carryData) { }
        public void SendGimmickData(OnlineGimmickData gimmickData) { }
        private void SetState(OnlineConnectionState state, OnlineLobbyInfo lobby, string message)
        {
            State = state;
            StateChanged?.Invoke(state, lobby, message);
        }
    }
}
#endif

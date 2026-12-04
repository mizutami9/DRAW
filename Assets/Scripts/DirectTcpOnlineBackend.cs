using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace DrawBody.Prototype
{
    internal sealed class DirectTcpOnlineBackend : IOnlineBackend
    {
        private const string MessageHello = "hello";
        private const string MessageLobby = "lobby";
        private const string MessageReady = "ready";
        private const string MessageStart = "start";
        private const string MessageState = "state";
        private const string MessageBody = "body";
        private const string MessageCarry = "carry";
        private const string MessageStageSelect = "stage_select";
        private const string MessageGimmick = "gimmick";
        private const int MaximumBroadcastBufferBytes = 64 * 1024;

        private readonly int port;
        private readonly string localPlayerId;
        private readonly ConcurrentQueue<Action> mainThreadActions = new ConcurrentQueue<Action>();
        private readonly List<ClientPeer> peers = new List<ClientPeer>();
        private TcpListener listener;
        private TcpClient client;
        private Thread acceptThread;
        private bool isHost;
        private volatile bool running;
        private int stageRevision;

        public DirectTcpOnlineBackend(int port)
        {
            this.port = Mathf.Clamp(port, 1024, 65535);
            localPlayerId = "p-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        public event Action<OnlineConnectionState, OnlineLobbyInfo, string> StateChanged;
        public event Action<OnlinePlayerState> PlayerStateReceived;
        public event Action<OnlineBodyData> BodyDataReceived;
        public event Action<OnlineCarryData> CarryDataReceived;
        public event Action<OnlineGimmickData> GimmickDataReceived;
        public OnlineConnectionState State { get; private set; }
        public OnlineLobbyInfo CurrentLobby { get; private set; }
        public string LocalPlayerId => localPlayerId;

        public void Initialize()
        {
            SetState(OnlineConnectionState.Offline, null, LocalizationManager.T("online_direct_initialized"));
        }

        public void Login()
        {
            SetState(OnlineConnectionState.Online, null, LocalizationManager.T("online_ready"));
        }

        public void Tick()
        {
            using var boundedTiming = BoundedFrameTimings.Measure(BoundedFrameTimings.Area.TcpDispatch);
            // Also drain anything queued after the previous LateUpdate.
            FlushOutgoingBroadcasts();
            while (mainThreadActions.TryDequeue(out Action action))
            {
                action?.Invoke();
            }
        }

        public void Shutdown()
        {
            CloseSockets();
            CurrentLobby = null;
            State = OnlineConnectionState.Offline;
            while (mainThreadActions.TryDequeue(out _))
            {
            }
        }

        public void StartRandomMatch()
        {
            CreateRoom(LocalizationManager.T("multi_random_match"), 4, false);
        }

        public void CreateRoom(string roomName, int maxPlayers, bool isPrivate)
        {
            CloseSockets();
            isHost = true;
            running = true;

            CurrentLobby = new OnlineLobbyInfo
            {
                LobbyId = GetRoomAddress(),
                RoomName = string.IsNullOrEmpty(roomName) ? LocalizationManager.T("multi_default_room_name") : roomName,
                StageId = "1-1",
                MaxPlayers = Mathf.Clamp(maxPlayers, 2, 4),
                Mode = OnlineLobbyMode.Room,
                Players = new[] { CreatePlayer(localPlayerId, PlayerNameSettings.CurrentName, true, false, 0) }
            };

            try
            {
                listener = new TcpListener(IPAddress.Any, port);
                listener.Start();
                acceptThread = new Thread(AcceptLoop) { IsBackground = true };
                acceptThread.Start();
                SetState(OnlineConnectionState.InLobby, CurrentLobby, LocalizationManager.T("online_room_created"));
            }
            catch (Exception ex)
            {
                CloseSockets();
                SetState(OnlineConnectionState.Error, CurrentLobby, LocalizationManager.Format("online_failed_to_host", ex.Message));
            }
        }

        public void JoinRoom(string roomId)
        {
            CloseSockets();
            isHost = false;
            running = true;

            string address = NormalizeAddress(roomId);
            string[] parts = address.Split(':');
            if (parts.Length != 2 || !int.TryParse(parts[1], out int remotePort))
            {
                SetState(OnlineConnectionState.Error, null, LocalizationManager.T("online_room_id_format"));
                return;
            }

            try
            {
                client = new TcpClient { NoDelay = true };
                client.Connect(parts[0], remotePort);
                StartReadLoop(client, false);
                Send(client, MessageHello, JsonUtility.ToJson(CreatePlayer(localPlayerId, PlayerNameSettings.CurrentName, false, false)));

                CurrentLobby = new OnlineLobbyInfo
                {
                    LobbyId = address,
                    RoomName = LocalizationManager.T("multi_friend_room_name"),
                    StageId = "1-1",
                    MaxPlayers = 4,
                    Mode = OnlineLobbyMode.Room,
                    Players = new[] { CreatePlayer(localPlayerId, PlayerNameSettings.CurrentName, false, false) }
                };
                SetState(OnlineConnectionState.InLobby, CurrentLobby, LocalizationManager.T("online_joining_room"));
            }
            catch (Exception ex)
            {
                CloseSockets();
                SetState(OnlineConnectionState.Error, null, LocalizationManager.Format("online_failed_to_join", ex.Message));
            }
        }

        public void LeaveLobby()
        {
            Debug.Log($"[PICO DIRECT] LeaveLobby state={State} host={isHost} " +
                $"players={CurrentLobby?.Players?.Length ?? 0}");
            CloseSockets();
            CurrentLobby = null;
            SetState(OnlineConnectionState.Online, null, LocalizationManager.T("online_left_lobby"));
        }

        public void SetReady(bool ready)
        {
            if (CurrentLobby == null)
            {
                return;
            }

            if (isHost)
            {
                SetPlayerReady(localPlayerId, ready);
                BroadcastLobby(LocalizationManager.T("online_ready_changed"));
            }
            else
            {
                Send(client, MessageReady, JsonUtility.ToJson(new ReadyPayload { PlayerId = localPlayerId, Ready = ready }));
            }
        }

        public void StartGame(string stageId)
        {
            if (CurrentLobby == null)
            {
                return;
            }

            if (!isHost)
            {
                SetState(State, CurrentLobby, LocalizationManager.T("multi_host_only_start"));
                return;
            }

            CurrentLobby.StageId = string.IsNullOrEmpty(stageId) ? "1-1" : stageId;
            CurrentLobby.StageRevision = ++stageRevision;
            Broadcast(MessageStart, CurrentLobby.StageId);
            SetState(OnlineConnectionState.Playing, CurrentLobby, LocalizationManager.Format("online_starting_stage", CurrentLobby.StageId));
        }

        public void OpenStageSelect()
        {
            if (!isHost || CurrentLobby == null)
            {
                return;
            }

            Broadcast(MessageStageSelect, "open");
            SetState(State, CurrentLobby, LocalizationManager.T("online_stage_select_opened"));
        }

        public void CloseStageSelect()
        {
            if (!isHost || CurrentLobby == null)
            {
                return;
            }

            Broadcast(MessageStageSelect, "close");
            SetState(State, CurrentLobby, LocalizationManager.T("online_stage_select_closed"));
        }

        public void SendBodyData(OnlineBodyData bodyData)
        {
            if (bodyData == null || CurrentLobby == null || State == OnlineConnectionState.Offline)
            {
                return;
            }

            if (string.IsNullOrEmpty(bodyData.PlayerId) || bodyData.PlayerId == "local") bodyData.PlayerId = localPlayerId;
            string payload = JsonUtility.ToJson(bodyData);
            if (isHost)
            {
                Broadcast(MessageBody, payload);
            }
            else
            {
                Send(client, MessageBody, payload);
            }
        }

        public void SendInput(OnlineInputData inputData)
        {
        }

        public void SendPlayerState(OnlinePlayerState playerState)
        {
            if (playerState == null || CurrentLobby == null || State == OnlineConnectionState.Offline)
            {
                return;
            }

            if (string.IsNullOrEmpty(playerState.PlayerId) || playerState.PlayerId == "local") playerState.PlayerId = localPlayerId;
            string payload = JsonUtility.ToJson(playerState);
            if (isHost)
            {
                Broadcast(MessageState, payload);
            }
            else
            {
                Send(client, MessageState, payload);
            }
        }

        public void SendCarryData(OnlineCarryData carryData)
        {
            if (carryData == null || CurrentLobby == null || State == OnlineConnectionState.Offline)
            {
                return;
            }

            carryData.CarrierPlayerId = OnlinePlayerIdentity.ValidateOrPrimary(
                carryData.CarrierPlayerId, localPlayerId);
            string payload = JsonUtility.ToJson(carryData);
            if (isHost)
            {
                Broadcast(MessageCarry, payload);
            }
            else
            {
                Send(client, MessageCarry, payload);
            }
        }

        public void SendGimmickData(OnlineGimmickData gimmickData)
        {
            if (gimmickData == null || CurrentLobby == null || State == OnlineConnectionState.Offline)
            {
                return;
            }

            if (string.IsNullOrEmpty(gimmickData.PlayerId) || gimmickData.PlayerId == "local")
                gimmickData.PlayerId = localPlayerId;
            if (isHost && gimmickData.Kind == "stage_retry" && CurrentLobby != null)
            {
                CurrentLobby.RetryRevision++;
            }
            string payload = JsonUtility.ToJson(gimmickData);
            if (isHost)
            {
                Broadcast(MessageGimmick, payload);
            }
            else
            {
                Send(client, MessageGimmick, payload);
            }
        }

        private void AcceptLoop()
        {
            while (running && listener != null)
            {
                try
                {
                    TcpClient accepted = listener.AcceptTcpClient();
                    accepted.NoDelay = true;
                    lock (peers)
                    {
                        peers.Add(new ClientPeer { Client = accepted });
                    }

                    StartReadLoop(accepted, true);
                }
                catch
                {
                    if (running)
                    {
                        Enqueue(() => SetState(OnlineConnectionState.Error, CurrentLobby, LocalizationManager.T("online_accept_failed")));
                    }
                }
            }
        }

        private void StartReadLoop(TcpClient tcpClient, bool readerIsHost)
        {
            // Capture the role for this socket. The backend instance can leave a
            // room and immediately create/join another one before an old read
            // thread exits; consulting the mutable isHost field at that point
            // can route the old disconnect down the wrong path.
            Thread thread = new Thread(() => ReadLoop(tcpClient, readerIsHost)) { IsBackground = true };
            thread.Start();
        }

        private void ReadLoop(TcpClient tcpClient, bool readerIsHost)
        {
            string readError = null;
            try
            {
                using (StreamReader reader = new StreamReader(tcpClient.GetStream(), Encoding.UTF8))
                {
                    while (running && tcpClient.Connected)
                    {
                        string line = reader.ReadLine();
                        if (line == null)
                        {
                            break;
                        }

                        HandleLine(tcpClient, line);
                    }
                }
            }
            catch (Exception ex)
            {
                readError = ex.Message;
            }

            if (!string.IsNullOrEmpty(readError))
            {
                string capturedError = readError;
                Enqueue(() => Debug.LogWarning($"[PICO DIRECT] Read loop ended: {capturedError}"));
            }

            if (readerIsHost)
            {
                string reason = string.IsNullOrEmpty(readError)
                    ? "host_read_eof"
                    : "host_read_error: " + readError;
                Enqueue(() => RemovePeer(tcpClient, reason));
            }
            else
            {
                // A participant's read loop ending means the authoritative host
                // connection was lost. Intentional LeaveLobby/Shutdown sets
                // running=false before closing the socket, so the main-thread
                // guard below keeps those paths from being reported as errors.
                Enqueue(() => HandleServerDisconnected(tcpClient));
            }
        }

        private void HandleServerDisconnected(TcpClient disconnectedClient)
        {
            if (!running || isHost || disconnectedClient == null
                || !ReferenceEquals(client, disconnectedClient))
            {
                return;
            }

            Debug.LogWarning($"[PICO DIRECT] Host connection ended while state={State}.");
            running = false;
            try { disconnectedClient.Close(); } catch { }
            client = null;
            CurrentLobby = null;
            SetState(OnlineConnectionState.Error, null,
                LocalizationManager.T("online_host_disconnected"));
        }

        private void HandleLine(TcpClient tcpClient, string line)
        {
            int split = line.IndexOf('\t');
            if (split <= 0)
            {
                return;
            }

            string type = line.Substring(0, split);
            string payload = line.Substring(split + 1);
            Enqueue(() => HandleMessage(tcpClient, type, payload));
        }

        private void HandleMessage(TcpClient tcpClient, string type, string payload)
        {
            if (isHost)
            {
                HandleHostMessage(tcpClient, type, payload);
            }
            else
            {
                HandleClientMessage(type, payload);
            }
        }

        private void HandleHostMessage(TcpClient tcpClient, string type, string payload)
        {
            if (type == MessageHello)
            {
                OnlinePlayerInfo player = JsonUtility.FromJson<OnlinePlayerInfo>(payload);
                if (player == null || string.IsNullOrEmpty(player.PlayerId))
                {
                    return;
                }

                player.IsHost = false;
                player.IsReady = false;
                int existingSlot = FindPlayerSlot(player.PlayerId);
                player.PlayerSlot = existingSlot >= 0 ? existingSlot : FindAvailablePlayerSlot();
                if (player.PlayerSlot < 0)
                {
                    RemovePeer(tcpClient, "lobby_full");
                    return;
                }
                // The socket may already have failed while this Hello was queued
                // for the main thread. Never create a roster member without a
                // live peer behind it.
                if (!MarkPeerPlayer(tcpClient, player.PlayerId)) return;
                AddOrReplacePlayer(player);
                BroadcastLobby(LocalizationManager.Format("online_player_joined", player.DisplayName));
            }
            else if (type == MessageReady)
            {
                ReadyPayload ready = JsonUtility.FromJson<ReadyPayload>(payload);
                SetPlayerReady(ready.PlayerId, ready.Ready);
                BroadcastLobby(LocalizationManager.T("online_ready_changed"));
            }
            else if (type == MessageState)
            {
                OnlinePlayerState state = JsonUtility.FromJson<OnlinePlayerState>(payload);
                string peerPlayerId = GetPeerPlayerId(tcpClient);
                if (state != null && !string.IsNullOrEmpty(peerPlayerId))
                {
                    state.PlayerId = OnlinePlayerIdentity.ValidateOrPrimary(state.PlayerId, peerPlayerId);
                    state.ConnectionId = peerPlayerId;
                    state.PlayerSlot = PlayerColorPalette.GetLobbyPlayerSlot(CurrentLobby, peerPlayerId);
                    payload = JsonUtility.ToJson(state);
                }
                PlayerStateReceived?.Invoke(state);
                Broadcast(MessageState, payload);
            }
            else if (type == MessageBody)
            {
                OnlineBodyData bodyData = JsonUtility.FromJson<OnlineBodyData>(payload);
                string peerPlayerId = GetPeerPlayerId(tcpClient);
                if (bodyData != null && !string.IsNullOrEmpty(peerPlayerId))
                {
                    bodyData.PlayerId = OnlinePlayerIdentity.ValidateOrPrimary(bodyData.PlayerId, peerPlayerId);
                    bodyData.ConnectionId = peerPlayerId;
                    payload = JsonUtility.ToJson(bodyData);
                }
                BodyDataReceived?.Invoke(bodyData);
                Broadcast(MessageBody, payload);
            }
            else if (type == MessageStageSelect)
            {
                Broadcast(MessageStageSelect, payload);
                string message = payload == "close"
                    ? LocalizationManager.T("online_stage_select_closed")
                    : LocalizationManager.T("online_stage_select_opened");
                SetState(OnlineConnectionState.InLobby, CurrentLobby, message);
            }
            else if (type == MessageCarry)
            {
                OnlineCarryData carryData = JsonUtility.FromJson<OnlineCarryData>(payload);
                string peerPlayerId = GetPeerPlayerId(tcpClient);
                if (carryData != null && !string.IsNullOrEmpty(peerPlayerId))
                {
                    carryData.CarrierPlayerId = OnlinePlayerIdentity.ValidateOrPrimary(carryData.CarrierPlayerId, peerPlayerId);
                    payload = JsonUtility.ToJson(carryData);
                }
                CarryDataReceived?.Invoke(carryData);
                Broadcast(MessageCarry, payload);
            }
            else if (type == MessageGimmick)
            {
                OnlineGimmickData gimmickData = JsonUtility.FromJson<OnlineGimmickData>(payload);
                string peerPlayerId = GetPeerPlayerId(tcpClient);
                if (gimmickData != null && !string.IsNullOrEmpty(peerPlayerId))
                {
                    gimmickData.PlayerId = OnlinePlayerIdentity.ValidateOrPrimary(gimmickData.PlayerId, peerPlayerId);
                    payload = JsonUtility.ToJson(gimmickData);
                }
                GimmickDataReceived?.Invoke(gimmickData);
                // Host-only commands are consumed above and their authoritative
                // result is broadcast separately. Relaying the original request
                // made DirectTcp behave differently from EOS and could replay a
                // participant request on every other client.
                if (gimmickData != null && ShouldRelayParticipantGimmick(gimmickData.Kind))
                    Broadcast(MessageGimmick, payload);
            }
        }

        private static bool ShouldRelayParticipantGimmick(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return false;
            if (kind == "species_swap_request" || kind == "body_resync_request") return true;
            return !kind.EndsWith("_request", StringComparison.Ordinal)
                && kind != "tilt_board_magnet_input";
        }

        private void HandleClientMessage(string type, string payload)
        {
            if (type == MessageLobby)
            {
                CurrentLobby = JsonUtility.FromJson<OnlineLobbyInfo>(payload);
                if (CurrentLobby != null) stageRevision = Mathf.Max(stageRevision, CurrentLobby.StageRevision);
                // Ready/member updates can arrive while a stage is already in
                // progress (notably when several local test clients join or one
                // disconnects).  They update the roster, but must not demote the
                // client out of Playing: gameplay HUDs key off that state.
                OnlineConnectionState nextState = State == OnlineConnectionState.Playing
                    || CurrentLobby != null && CurrentLobby.StageRevision > 0
                    ? OnlineConnectionState.Playing
                    : OnlineConnectionState.InLobby;
                SetState(nextState, CurrentLobby, LocalizationManager.T("online_lobby_updated"));
            }
            else if (type == MessageStart)
            {
                if (CurrentLobby == null)
                {
                    CurrentLobby = new OnlineLobbyInfo();
                }

                CurrentLobby.StageId = string.IsNullOrEmpty(payload) ? "1-1" : payload;
                CurrentLobby.StageRevision = ++stageRevision;
                SetState(OnlineConnectionState.Playing, CurrentLobby, LocalizationManager.Format("online_starting_stage", CurrentLobby.StageId));
            }
            else if (type == MessageState)
            {
                OnlinePlayerState state = JsonUtility.FromJson<OnlinePlayerState>(payload);
                PlayerStateReceived?.Invoke(state);
            }
            else if (type == MessageBody)
            {
                OnlineBodyData bodyData = JsonUtility.FromJson<OnlineBodyData>(payload);
                BodyDataReceived?.Invoke(bodyData);
            }
            else if (type == MessageStageSelect)
            {
                string message = payload == "close"
                    ? LocalizationManager.T("online_stage_select_closed")
                    : LocalizationManager.T("online_stage_select_opened");
                SetState(OnlineConnectionState.InLobby, CurrentLobby, message);
            }
            else if (type == MessageCarry)
            {
                OnlineCarryData carryData = JsonUtility.FromJson<OnlineCarryData>(payload);
                CarryDataReceived?.Invoke(carryData);
            }
            else if (type == MessageGimmick)
            {
                OnlineGimmickData gimmickData = JsonUtility.FromJson<OnlineGimmickData>(payload);
                if (gimmickData != null && gimmickData.Kind == "stage_retry" && CurrentLobby != null)
                {
                    CurrentLobby.RetryRevision++;
                }
                GimmickDataReceived?.Invoke(gimmickData);
            }
        }

        private void BroadcastLobby(string message)
        {
            EnsureUniquePlayerSlots();
            Broadcast(MessageLobby, JsonUtility.ToJson(CurrentLobby));
            OnlineConnectionState nextState = State == OnlineConnectionState.Playing
                ? OnlineConnectionState.Playing
                : OnlineConnectionState.InLobby;
            SetState(nextState, CurrentLobby, message);
        }

        private void Broadcast(string type, string payload)
        {
            using var boundedTiming = BoundedFrameTimings.Measure(BoundedFrameTimings.Area.TcpBroadcast);
            List<TcpClient> failedClients = null;
            byte[] bytes = null;
            lock (peers)
            {
                for (int i = peers.Count - 1; i >= 0; i--)
                {
                    // Do not stream gameplay to a newly accepted socket before
                    // its Hello has been consumed. If that unregistered send
                    // fails, the queued Hello could otherwise add a ghost player.
                    if (string.IsNullOrEmpty(peers[i].PlayerId)) continue;
                    bytes ??= Encoding.UTF8.GetBytes(type + "\t" + (payload ?? string.Empty) + "\n");
                    if (!QueueBroadcast(peers[i], bytes))
                    {
                        // Do not remove the peer here. RemovePeer also owns the
                        // player-id/roster cleanup; deleting only this list entry
                        // first leaves a disconnected avatar in CurrentLobby.
                        failedClients ??= new List<TcpClient>();
                        failedClients.Add(peers[i].Client);
                    }
                }
            }

            if (failedClients == null) return;
            for (int i = 0; i < failedClients.Count; i++)
                RemovePeer(failedClients[i], "broadcast_send_failed");
        }

        private static bool QueueBroadcast(ClientPeer peer, byte[] bytes)
        {
            if (peer.Client == null || !peer.Client.Connected) return false;
            if (peer.Pending != null && peer.Pending.Length + bytes.Length > MaximumBroadcastBufferBytes
                && !FlushPeer(peer)) return false;
            // Preserve arbitrarily sized existing messages without allowing a
            // connection's reusable buffer to grow beyond 64 KiB.
            if (bytes.Length > MaximumBroadcastBufferBytes)
                return WriteBytes(peer.Client, bytes, bytes.Length, "large_broadcast");
            peer.Pending ??= new MemoryStream(8 * 1024);
            peer.Pending.Write(bytes, 0, bytes.Length);
            return true;
        }

        private static bool FlushPeer(ClientPeer peer)
        {
            if (peer.Pending == null || peer.Pending.Length == 0) return true;
            bool sent = WriteBytes(peer.Client, peer.Pending.GetBuffer(), (int)peer.Pending.Length, "broadcast_batch");
            peer.Pending.SetLength(0);
            return sent;
        }

        internal void FlushOutgoingBroadcasts()
        {
            if (!running || !isHost) return;
            List<TcpClient> failedClients = null;
            lock (peers)
            {
                for (int i = 0; i < peers.Count; i++)
                {
                    if (FlushPeer(peers[i])) continue;
                    failedClients ??= new List<TcpClient>();
                    failedClients.Add(peers[i].Client);
                }
            }
            if (failedClients == null) return;
            for (int i = 0; i < failedClients.Count; i++)
                RemovePeer(failedClients[i], "broadcast_flush_failed");
        }

        private static bool Send(TcpClient tcpClient, string type, string payload)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(type + "\t" + (payload ?? string.Empty) + "\n");
            return WriteBytes(tcpClient, bytes, bytes.Length, type);
        }

        private static bool WriteBytes(TcpClient tcpClient, byte[] bytes, int count, string type)
        {
            using var boundedTiming = BoundedFrameTimings.Measure(BoundedFrameTimings.Area.TcpWrite);
            if (tcpClient == null || !tcpClient.Connected)
            {
                Debug.LogWarning($"[PICO DIRECT] Send rejected type={type}: socket is not connected.");
                return false;
            }

            try
            {
                tcpClient.GetStream().Write(bytes, 0, count);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PICO DIRECT] Send failed type={type}: {ex.Message}");
                return false;
            }
        }

        private void AddOrReplacePlayer(OnlinePlayerInfo player)
        {
            List<OnlinePlayerInfo> players = new List<OnlinePlayerInfo>(CurrentLobby.Players ?? Array.Empty<OnlinePlayerInfo>());
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].PlayerId == player.PlayerId)
                {
                    players[i] = player;
                    CurrentLobby.Players = players.ToArray();
                    return;
                }
            }

            if (players.Count < CurrentLobby.MaxPlayers)
            {
                players.Add(player);
                CurrentLobby.Players = players.ToArray();
            }
        }

        private int FindPlayerSlot(string playerId)
        {
            if (CurrentLobby?.Players == null || string.IsNullOrEmpty(playerId)) return -1;
            for (int i = 0; i < CurrentLobby.Players.Length; i++)
            {
                OnlinePlayerInfo player = CurrentLobby.Players[i];
                if (player != null && player.PlayerId == playerId) return player.PlayerSlot;
            }
            return -1;
        }

        private int FindAvailablePlayerSlot()
        {
            bool[] used = new bool[4];
            if (CurrentLobby?.Players != null)
            {
                for (int i = 0; i < CurrentLobby.Players.Length; i++)
                {
                    int assigned = CurrentLobby.Players[i]?.PlayerSlot ?? -1;
                    if (assigned >= 0 && assigned < used.Length) used[assigned] = true;
                }
            }
            for (int slot = 0; slot < used.Length; slot++)
                if (!used[slot]) return slot;
            return -1;
        }

        private void EnsureUniquePlayerSlots()
        {
            if (!isHost || CurrentLobby?.Players == null) return;
            bool[] used = new bool[4];
            for (int i = 0; i < CurrentLobby.Players.Length; i++)
            {
                OnlinePlayerInfo player = CurrentLobby.Players[i];
                if (player == null || !player.IsHost) continue;
                player.PlayerSlot = 0;
                used[0] = true;
                break;
            }
            for (int i = 0; i < CurrentLobby.Players.Length; i++)
            {
                OnlinePlayerInfo player = CurrentLobby.Players[i];
                if (player == null || player.IsHost) continue;
                int assigned = player.PlayerSlot;
                if (assigned < 0 || assigned >= used.Length || used[assigned])
                {
                    assigned = -1;
                    for (int candidate = 0; candidate < used.Length; candidate++)
                    {
                        if (used[candidate]) continue;
                        assigned = candidate;
                        break;
                    }
                }
                player.PlayerSlot = assigned;
                if (assigned >= 0) used[assigned] = true;
            }
        }

        private void SetPlayerReady(string playerId, bool ready)
        {
            if (CurrentLobby == null || CurrentLobby.Players == null)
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

        private bool MarkPeerPlayer(TcpClient tcpClient, string playerId)
        {
            lock (peers)
            {
                for (int i = 0; i < peers.Count; i++)
                {
                    if (peers[i].Client == tcpClient)
                    {
                        peers[i].PlayerId = playerId;
                        return true;
                    }
                }
            }
            return false;
        }

        private string GetPeerPlayerId(TcpClient tcpClient)
        {
            lock (peers)
            {
                for (int i = 0; i < peers.Count; i++)
                {
                    if (peers[i].Client == tcpClient)
                    {
                        return peers[i].PlayerId;
                    }
                }
            }

            return null;
        }

        private void RemovePeer(TcpClient tcpClient, string reason = "unspecified")
        {
            string playerId = null;
            lock (peers)
            {
                for (int i = peers.Count - 1; i >= 0; i--)
                {
                    if (peers[i].Client == tcpClient)
                    {
                        playerId = peers[i].PlayerId;
                        peers[i].Pending?.Dispose();
                        peers.RemoveAt(i);
                        break;
                    }
                }
            }

            Debug.LogWarning($"[PICO DIRECT] RemovePeer reason={reason} " +
                $"player={playerId ?? "unregistered"} remainingPeers={peers.Count}.");
            try { tcpClient?.Close(); } catch { }

            if (!string.IsNullOrEmpty(playerId) && CurrentLobby != null && CurrentLobby.Players != null)
            {
                List<OnlinePlayerInfo> players = new List<OnlinePlayerInfo>(CurrentLobby.Players);
                players.RemoveAll(p => p.PlayerId == playerId);
                CurrentLobby.Players = players.ToArray();
                BroadcastLobby("Player left.");
            }
        }

        private void CloseSockets()
        {
            running = false;
            try { listener?.Stop(); } catch { }
            try { client?.Close(); } catch { }
            listener = null;
            client = null;

            lock (peers)
            {
                for (int i = 0; i < peers.Count; i++)
                {
                    try { peers[i].Client?.Close(); } catch { }
                    peers[i].Pending?.Dispose();
                }

                peers.Clear();
            }
        }

        private void SetState(OnlineConnectionState state, OnlineLobbyInfo lobby, string message)
        {
            State = state;
            StateChanged?.Invoke(state, lobby, message);
        }

        private void Enqueue(Action action)
        {
            mainThreadActions.Enqueue(action);
        }

        private string GetRoomAddress()
        {
            return GetLocalIPv4() + ":" + port;
        }

        private static string GetLocalIPv4()
        {
            try
            {
                IPHostEntry host = Dns.GetHostEntry(Dns.GetHostName());
                for (int i = 0; i < host.AddressList.Length; i++)
                {
                    IPAddress address = host.AddressList[i];
                    if (address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
                    {
                        return address.ToString();
                    }
                }
            }
            catch
            {
            }

            return "127.0.0.1";
        }

        private static string NormalizeAddress(string roomId)
        {
            string address = string.IsNullOrWhiteSpace(roomId) ? string.Empty : roomId.Trim();
            if (string.IsNullOrEmpty(address) || address == "ABC123")
            {
                address = "127.0.0.1:7777";
            }

            if (!address.Contains(":"))
            {
                address += ":7777";
            }

            return address;
        }

        private static OnlinePlayerInfo CreatePlayer(
            string playerId, string displayName, bool host, bool ready, int playerSlot = -1)
        {
            return new OnlinePlayerInfo
            {
                PlayerId = playerId,
                DisplayName = displayName,
                IsHost = host,
                IsReady = ready,
                PlayerSlot = playerSlot
            };
        }

        [Serializable]
        private sealed class ReadyPayload
        {
            public string PlayerId;
            public bool Ready;
        }

        private sealed class ClientPeer
        {
            public TcpClient Client;
            public string PlayerId;
            public MemoryStream Pending;
        }
    }
}

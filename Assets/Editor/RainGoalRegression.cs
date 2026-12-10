using System;
using System.Collections.Generic;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    // In-process multiplayer regression: real goal/controller/message handlers,
    // serialized packets, with a transport stub (not an EOS connectivity test).
    public static class RainGoalRegression
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static int assertions;

        public static void RunChecks()
        {
            StageData data = JsonUtility.FromJson<StageData>(Resources.Load<TextAsset>("Stages/14-3").text);
            Check(data.ruleMode == StageRuleMode.Survival, "test the shipped survival rule, not a normal-stage fixture");
            for (int count = 1; count <= 4; count++)
                for (int deadMask = 0; deadMask < (1 << count); deadMask++)
                    for (int order = 0; order < 2; order++)
                    {
                        CheckCase(data, count, deadMask, order == 1, false);
                        if (count >= 2) CheckCase(data, count, deadMask, order == 1, true);
                    }
            Debug.Log("[RAIN GOAL REGRESSION] PASS " + assertions + " assertions");
        }

        public static void RunConveyorGoalChecks()
        {
            assertions = 0;
            StageData data = JsonUtility.FromJson<StageData>(Resources.Load<TextAsset>("Stages/2-1").text);
            CheckConveyorGoal(data, delayedSnapshot: false, guestLeaves: false);
            CheckConveyorGoal(data, delayedSnapshot: true, guestLeaves: false);
            CheckConveyorGoal(data, delayedSnapshot: true, guestLeaves: true);
            Debug.Log("[CONVEYOR GOAL REGRESSION] PASS " + assertions + " assertions");
        }

        private static void CheckConveyorGoal(StageData data, bool delayedSnapshot, bool guestLeaves)
        {
            GameObject root = new GameObject("Conveyor Goal Regression");
            try
            {
                StageManager host = MakeManager(root, data);
                StageManager guest = MakeManager(root, data);
                var lobby = new OnlineLobbyInfo
                {
                    StageId = data.id,
                    Players = new[]
                    {
                        new OnlinePlayerInfo { PlayerId = "host", IsHost = true },
                        new OnlinePlayerInfo { PlayerId = "guest" }
                    }
                };
                Connect(root, host, "host", lobby).Deliver = message => Call(guest, "HandleOnlineGimmickData", message);
                Connect(root, guest, "guest", lobby).Deliver = message => Call(host, "HandleOnlineGimmickData", message);

                StageObjectData door = Array.Find(data.objects, item => item.type == StageObjectType.Goal);
                Goal goal = root.AddComponent<StageObjectFactory>().Create(door, root.transform).GetComponent<Goal>();
                Vector2 left = door.position + new Vector2(-3.2f, -1.25f);
                Vector2 right = door.position + new Vector2(3.2f, -1.25f);
                Vector2 away = door.position + Vector2.right * 20f;
                PlayerController2D hostActor = MakeActor(root, left);
                PlayerController2D guestActor = MakeActor(root, right);
                PlayerController2D hostReplica = MakeActor(root, delayedSnapshot ? away : right);
                ((List<PlayerController2D>)Get(host, "localPlayers")).Add(hostActor);
                ((List<PlayerController2D>)Get(guest, "localPlayers")).Add(guestActor);
                ((Dictionary<string, PlayerController2D>)Get(host, "onlineRemotePlayers"))["guest"] = hostReplica;

                Physics2D.SyncTransforms();
                Collider2D guestCollider = guestActor.GetComponent<Collider2D>();
                Check(Vector2.Distance(right, door.position) > 2.5f
                    && goal.GetComponent<Collider2D>().Distance(guestCollider).isOverlapped,
                    "2-1 doorway edge is inside the trigger but outside the old center-distance check");
                Set(goal, "stageManager", host);
                Call(goal, "OnTriggerEnter2D", hostActor.GetComponent<Collider2D>());
                Check(!(bool)Get(host, "cleared"), "host alone does not clear 2-1");

                Set(goal, "stageManager", guest);
                Call(goal, "OnTriggerEnter2D", guestCollider);
                if (delayedSnapshot)
                {
                    Call(host, "RetryPendingOnlineGoalEntries");
                    Check(!(bool)Get(host, "cleared"), "the guest must be near the door on the host");
                    if (guestLeaves) Call(goal, "OnTriggerExit2D", guestCollider);
                    hostReplica.transform.position = right;
                    Physics2D.SyncTransforms();
                    Call(host, "RetryPendingOnlineGoalEntries");
                }

                Check((bool)Get(host, "cleared") == !guestLeaves, "2-1 host uses the current arrival state");
                Check((bool)Get(guest, "cleared") == !guestLeaves, "2-1 guest receives the host's result");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static PlayerController2D MakeActor(GameObject root, Vector2 position)
        {
            GameObject actor = new GameObject("Goal Regression Actor");
            actor.transform.SetParent(root.transform);
            actor.transform.position = position;
            actor.AddComponent<Rigidbody2D>().gravityScale = 0f;
            actor.AddComponent<BoxCollider2D>().size = Vector2.one * 0.6f;
            PlayerController2D controller = actor.AddComponent<PlayerController2D>();
            Call(controller, "Awake");
            return controller;
        }

        private static void CheckCase(StageData data, int count, int deadMask, bool deathAfterArrival, bool online)
        {
            GameObject root = new GameObject("Rain Goal Regression");
            StageManager host = MakeManager(root, data);
            StageManager peer = online ? MakeManager(root, data) : null;
            int hostCount = online ? Mathf.Max(1, count - 2) : count;
            var actors = new PlayerController2D[count];
            var ids = new string[count];
            var lobbyPlayers = new OnlinePlayerInfo[count];
            for (int i = 0; i < count; i++)
            {
                StageManager owner = i < hostCount ? host : peer;
                actors[i] = MakeActor(root, new Vector2(80f + i * 1.2f, -2.7f));
                Set(actors[i], "stageManager", owner);
                ((List<PlayerController2D>)Get(owner, "localPlayers")).Add(actors[i]);
                ids[i] = online ? OnlinePlayerIdentity.Compose(i < hostCount ? "host" : "peer",
                    i < hostCount ? i : i - hostCount) : "local_" + actors[i].GetInstanceID();
                lobbyPlayers[i] = new OnlinePlayerInfo { PlayerId = ids[i], IsHost = i == 0 };
            }

            GameObject rainObj = new GameObject("Rain Controller");
            rainObj.transform.SetParent(root.transform);
            StageUmbrellaRainController rain = rainObj.AddComponent<StageUmbrellaRainController>();
            Set(rain, "stageManager", host);
            foreach (string id in ids) ((HashSet<string>)Get(rain, "participantIds")).Add(id);
            if (online)
            {
                var lobby = new OnlineLobbyInfo { StageId = "14-3", Players = lobbyPlayers };
                TestBackend hostBackend = Connect(root, host, "host", lobby);
                TestBackend peerBackend = Connect(root, peer, "peer", lobby);
                Set(rain, "onlineManager", Get(host, "onlineManager"));
                for (int i = 0; i < count; i++)
                    ((Dictionary<string, PlayerController2D>)Get(i < hostCount ? peer : host, "onlineRemotePlayers"))[ids[i]] = actors[i];
                hostBackend.Deliver = message => Call(peer, "HandleOnlineGimmickData", message);
                peerBackend.Deliver = message => Call(host, "HandleOnlineGimmickData", message);
            }

            StageObjectFactory factory = root.AddComponent<StageObjectFactory>();
            StageObjectData door = Array.Find(data.objects, item => item.objectId == "14-2_goal");
            GameObject doorObject = factory.Create(door, root.transform);
            Goal goal = doorObject.GetComponent<Goal>();
            Physics2D.SyncTransforms();
            Action kill = () =>
            {
                for (int i = 0; i < count; i++)
                    if ((deadMask & (1 << i)) != 0) Call(rain, "ConfirmElimination", ids[i], online);
            };
            if (!deathAfterArrival) kill();
            for (int i = 0; i < count; i++)
            {
                if ((deadMask & (1 << i)) != 0) continue;
                Check(goal.GetComponent<Collider2D>().Distance(actors[i].GetComponent<Collider2D>()).isOverlapped,
                    "actual door collider includes the player's floor position");
                Set(goal, "stageManager", i < hostCount ? host : peer);
                Call(goal, "OnTriggerEnter2D", actors[i].GetComponent<Collider2D>());
            }
            if (deathAfterArrival) kill();
            bool survivors = deadMask != (1 << count) - 1;
            Check((bool)Get(host, "cleared") == survivors,
                $"host clear: count={count}, dead={deadMask}, lateDeath={deathAfterArrival}, online={online}");
            if (online) Check((bool)Get(peer, "cleared") == survivors, "host clear reaches participant");
            if (!survivors) Check((bool)Get(rain, "failed"), "total wipe fails instead of clearing");
            Set(host, "stageStarted", false);
            if (peer != null) Set(peer, "stageStarted", false);
            Object.DestroyImmediate(root);
        }

        private static StageManager MakeManager(GameObject root, StageData data)
        {
            GameObject obj = new GameObject("Inactive Test StageManager");
            obj.transform.SetParent(root.transform);
            obj.SetActive(false);
            StageManager manager = obj.AddComponent<StageManager>();
            Set(manager, "currentStageId", data.id);
            Set(manager, "stageRuleMode", data.ruleMode);
            Set(manager, "stageStarted", true);
            Set(manager, "challengeRunStarted", true);
            Set(manager, "titleMode", false);
            Set(manager, "testingEditedStage", true); // Never modify the user's clear records.
            return manager;
        }

        private static TestBackend Connect(GameObject root, StageManager manager, string id, OnlineLobbyInfo lobby)
        {
            GameObject obj = new GameObject("Inactive Test OnlineManager");
            obj.transform.SetParent(root.transform);
            obj.SetActive(false);
            OnlineManager online = obj.AddComponent<OnlineManager>();
            var backend = new TestBackend { LocalPlayerId = id, CurrentLobby = lobby };
            Set(online, "backend", backend);
            Set(manager, "onlineManager", online);
            return backend;
        }

        private static object Get(object target, string name) => target.GetType().GetField(name, Flags).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Flags).SetValue(target, value);
        private static void Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Flags).Invoke(target, args);
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("[RAIN GOAL REGRESSION] " + message);
            assertions++;
        }

        internal sealed class TestBackend : IOnlineBackend
        {
            public OnlineConnectionState State { get; set; } = OnlineConnectionState.Playing;
            public OnlineLobbyInfo CurrentLobby { get; set; }
            public string LocalPlayerId { get; set; }
            public Action<OnlineGimmickData> Deliver;
            public event Action<OnlineConnectionState, OnlineLobbyInfo, string> StateChanged { add { } remove { } }
            public event Action<OnlinePlayerState> PlayerStateReceived { add { } remove { } }
            public event Action<OnlineBodyData> BodyDataReceived { add { } remove { } }
            public event Action<OnlineCarryData> CarryDataReceived { add { } remove { } }
            public event Action<OnlineGimmickData> GimmickDataReceived { add { } remove { } }
            public void SendGimmickData(OnlineGimmickData data)
            {
                if (string.IsNullOrEmpty(data.PlayerId)) data.PlayerId = LocalPlayerId;
                Deliver?.Invoke(JsonUtility.FromJson<OnlineGimmickData>(JsonUtility.ToJson(data)));
            }
            public void Initialize() { }
            public void Login() { }
            public void Tick() { }
            public void Shutdown() { }
            public void StartRandomMatch() { }
            public void CreateRoom(string name, int max, bool priv) { }
            public void JoinRoom(string id) { }
            public void LeaveLobby() { }
            public void SetReady(bool ready) { }
            public void OpenStageSelect() { }
            public void CloseStageSelect() { }
            public void StartGame(string stage) { }
            public void SendBodyData(OnlineBodyData data) { }
            public void SendInput(OnlineInputData data) { }
            public void SendPlayerState(OnlinePlayerState data) { }
            public void SendCarryData(OnlineCarryData data) { }
        }
    }
}

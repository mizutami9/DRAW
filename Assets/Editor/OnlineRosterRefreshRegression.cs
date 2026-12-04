using System;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;

namespace DrawBody.EditorTools
{
    public static class OnlineRosterRefreshRegression
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static
            | BindingFlags.NonPublic | BindingFlags.Public;
        private static int checks;
        public static void Run()
        {
            CheckMemberMetadata();
            CheckUnchangedColorAllocations();
            CheckRosterNotifications();
            Debug.Log($"[ONLINE ROSTER REGRESSION] PASS checks={checks}");
        }

        public static void BuildProductAfterChecks()
        {
            Run();
            WindowsBuildMenu.BuildWindowsSteamProduct();
        }

        private static void CheckMemberMetadata()
        {
            Type backend = typeof(OnlineManager).Assembly.GetType("DrawBody.Prototype.EosOnlineBackend", true);
            MethodInfo refresh = backend.GetMethod("CreateRefreshedLobbyPlayer", Flags);
            Require(refresh != null, "EOS member refresh helper exists");
            var previous = new OnlinePlayerInfo { PlayerId = "peer", ConnectionId = "peer",
                InputDevice = "Keyboard + Mouse", PlayerSlot = 2, IsReady = false };
            for (int i = 0; i < 100; i++)
            {
                previous = (OnlinePlayerInfo)refresh.Invoke(null, new object[] { "peer", "Updated name", false, true, previous });
                Require(previous.InputDevice == "Keyboard + Mouse" && previous.ConnectionId == "peer"
                    && previous.PlayerSlot == 2, "repeated membership refresh preserves device and slot");
            }
            Require(previous.DisplayName == "Updated name" && previous.IsReady && !previous.IsHost,
                "authoritative name/ready/host flags still update");
            var fresh = (OnlinePlayerInfo)refresh.Invoke(null, new object[] { "different-peer", "New", false, false, previous });
            Require(string.IsNullOrEmpty(fresh.InputDevice) && fresh.PlayerSlot == -1,
                "a new member does not inherit a previous member's metadata");
        }

        private static void CheckUnchangedColorAllocations()
        {
            var root = new GameObject("Color refresh regression");
            root.SetActive(false);
            try
            {
                var builder = root.AddComponent<BodyBuilder>();
                var body = new GameObject("Body"); body.transform.SetParent(root.transform);
                var line = body.AddComponent<LineRenderer>();
                for (int i = 1; i < 256; i++)
                {
                    var stroke = new GameObject("Stroke"); stroke.transform.SetParent(body.transform);
                    stroke.AddComponent<LineRenderer>();
                }
                typeof(BodyBuilder).GetField("bodyRoot", Flags).SetValue(builder, body.transform);
                builder.SetPlayerColor(Color.magenta);
                Require(line.startColor == Color.magenta, "changed color updates body artwork");
                builder.SetPlayerColor(Color.magenta);
                var previousColorUpdate = (Action)Delegate.CreateDelegate(typeof(Action), builder,
                    typeof(BodyBuilder).GetMethod("ApplyPlayerColor", Flags));
                previousColorUpdate();
                long baselineStart = GC.GetAllocatedBytesForCurrentThread();
                long baselineTime = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int i = 0; i < 1000; i++) previousColorUpdate();
                double baselineMs = (System.Diagnostics.Stopwatch.GetTimestamp() - baselineTime)
                    * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                long baselineAllocated = GC.GetAllocatedBytesForCurrentThread() - baselineStart;
                line.startColor = Color.yellow;
                long start = GC.GetAllocatedBytesForCurrentThread();
                long optimizedTime = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int i = 0; i < 1000; i++) builder.SetPlayerColor(Color.magenta);
                double optimizedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - optimizedTime)
                    * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
                Require(line.startColor == Color.yellow,
                    "unchanged palette updates do not traverse and overwrite the body renderers");
                // Some Unity Mono versions do not account native-created arrays
                // in this counter. Never interpret an unmeasurable baseline as
                // proof of zero allocations.
                if (baselineAllocated > 0)
                    Require(allocated < baselineAllocated, "unchanged color updates reduce measured allocations");
                builder.SetPlayerColor(Color.cyan);
                Require(line.startColor == Color.cyan && line.endColor == Color.cyan,
                    "a later palette change is still applied");
                Debug.Log(FormattableString.Invariant($"[ONLINE ROSTER REGRESSION] strokes=256 calls=1000 allocationCounterMeasuredBaseline={baselineAllocated > 0} oldAllocatedBytes={baselineAllocated} newAllocatedBytes={allocated} oldMs={baselineMs:F3} newMs={optimizedMs:F3}"));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void CheckRosterNotifications()
        {
            var root = new GameObject("Roster event regression");
            root.SetActive(false);
            try
            {
                var online = root.AddComponent<OnlineManager>();
                Type fake = typeof(OnlineManager).Assembly.GetType("DrawBody.Prototype.FakeOnlineBackend", true);
                typeof(OnlineManager).GetField("backend", Flags).SetValue(online, Activator.CreateInstance(fake, true));
                var stage = root.AddComponent<StageManager>();
                var draw = root.AddComponent<DrawManager>();
                typeof(StageManager).GetField("drawManager", Flags).SetValue(stage, draw);
                var sync = root.AddComponent<OnlinePlayerSync>();
                typeof(OnlinePlayerSync).GetField("onlineManager", Flags).SetValue(sync, online);
                typeof(OnlinePlayerSync).GetField("stageManager", Flags).SetValue(sync, stage);
                MethodInfo handle = typeof(OnlinePlayerSync).GetMethod("HandleOnlineStateChanged", Flags);
                int refreshes = 0;
                draw.SpeciesAvailabilityChanged += () => refreshes++;
                var member = new OnlinePlayerInfo { PlayerId = "local", IsHost = true };
                var lobby = new OnlineLobbyInfo { LobbyId = "room-a", Players = new[] { member } };
                void Notify() => handle.Invoke(sync, new object[] { OnlineConnectionState.InLobby, lobby, "metadata" });
                Notify();
                Require(refreshes == 1, "initial roster synchronizes avatars/drawing availability");
                for (int i = 0; i < 100; i++)
                {
                    member.InputDevice = i % 2 == 0 ? "Keyboard" : "Gamepad";
                    member.IsReady = i % 2 == 0;
                    Notify();
                }
                Require(refreshes == 1, "100 metadata/ready notifications do not resynchronize unchanged avatars");
                lobby.Players = new[] { member, new OnlinePlayerInfo { PlayerId = OnlinePlayerIdentity.Compose("local", 1) } };
                Notify();
                Require(refreshes == 2, "adding a seat still synchronizes the roster");
                lobby.Players = new[] { member }; Notify();
                Require(refreshes == 3, "removing a seat still synchronizes the roster");
                lobby.LobbyId = "room-b"; Notify();
                Require(refreshes == 4, "a different room with the same members still synchronizes");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            checks++;
        }
    }
}

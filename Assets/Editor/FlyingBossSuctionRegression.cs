using System;
using System.Collections.Generic;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;

namespace DrawBody.EditorTools
{
    public static class FlyingBossSuctionRegression
    {
        private const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static int checks;
        private static void Put(object o, string key, object value) => o.GetType().GetField(key, F).SetValue(o, value);
        private static T Get<T>(object o, string key) => (T)o.GetType().GetField(key, F).GetValue(o);
        private static void Need(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); checks++; }

        public static void Run()
        {
            checks = 0;
            CheckConnection(false);
            CheckConnection(true);
            Debug.Log($"[FLYING SUCTION REGRESSION] PASS checks={checks}");
        }

        public static void BuildAiAfterChecks() { Run(); WindowsBuildMenu.BuildWindowsAiOnlineTest(); }

        private static void CheckConnection(bool client)
        {
            var root = new GameObject("Flight suction ownership check"); root.SetActive(false);
            try
            {
                var online = root.AddComponent<OnlineManager>();
                Type fakeType = typeof(OnlineManager).Assembly.GetType("DrawBody.Prototype.FakeOnlineBackend", true);
                object fake = Activator.CreateInstance(fakeType, true);
                fakeType.GetMethod(client ? "JoinRoom" : "CreateRoom", F).Invoke(fake,
                    client ? new object[] { "flight" } : new object[] { "flight", 2, true });
                fakeType.GetMethod("StartGame", F).Invoke(fake, new object[] { "15-1" });
                Put(online, "backend", fake);
                var stage = root.AddComponent<StageManager>(); Put(stage, "onlineManager", online);
                var controller = root.AddComponent<StageFlyingPlatformBossController>();
                Put(controller, "stageManager", stage); Put(controller, "onlineManager", online);
                Put(controller, "playerCount", 2); Put(controller, "bossPosition", new Vector2(10f, 0f));
                string[] ids = Get<string[]>(controller, "roomPlayerIds");
                int owned = client ? 1 : 0;
                ids[owned] = "local"; ids[1 - owned] = "remote";
                var pads = Get<StageFlyingPlayerPad[]>(controller, "pads");
                for (int i = 0; i < 2; i++)
                {
                    var go = new GameObject("Pad " + i); go.transform.SetParent(root.transform);
                    pads[i] = go.AddComponent<StageFlyingPlayerPad>(); pads[i].SetPosition(Vector2.left);
                }
                pads[1 - owned].SetNetworkTarget(new Vector2(3f, 0f));
                MethodInfo step = typeof(StageFlyingPlatformBossController).GetMethod("ApplySuctionStep", F);
                step.Invoke(controller, new object[] { 0.25f });
                Need(Mathf.Abs(pads[owned].Position.x - 0.95f) < 0.001f, "each owner receives the same 7.8 unit/sec pull");
                Need(pads[1 - owned].Position == Vector2.left, "remote replicas are not pulled a second time");
                Need(Get<bool>(pads[1 - owned], "hasNetworkTarget"), "suction preserves replica interpolation targets");
                Get<HashSet<string>>(controller, "eliminated").Add("local");
                step.Invoke(controller, new object[] { 0.25f });
                Need(Mathf.Abs(pads[owned].Position.x - 0.95f) < 0.001f, "eliminated craft is not moved by suction");
                Get<HashSet<string>>(controller, "eliminated").Clear();
                Put(stage, "onlineManager", null);
                step.Invoke(controller, new object[] { 0.25f });
                Need(Mathf.Abs(pads[0].Position.x - (owned == 0 ? 2.9f : 0.95f)) < 0.001f
                    && Mathf.Abs(pads[1].Position.x - (owned == 1 ? 2.9f : 0.95f)) < 0.001f,
                    "offline play still pulls all locally simulated craft");
                Put(stage, "onlineManager", online);
                CheckHoming(controller, root, client);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void CheckHoming(StageFlyingPlatformBossController controller, GameObject root, bool client)
        {
            FieldInfo phase = typeof(StageFlyingPlatformBossController).GetField("phase", F);
            phase.SetValue(controller, Enum.Parse(phase.FieldType, "Fighting"));
            MethodInfo choose = typeof(StageFlyingPlatformBossController).GetMethod("TryChooseSingleHomingTarget", F);
            object[] args = { -1 };
            if (client)
            {
                Need(!(bool)choose.Invoke(controller, args), "participants never choose a homing target independently");
                return;
            }
            var dead = Get<HashSet<string>>(controller, "eliminated");
            dead.Add("remote");
            for (int i = 0; i < 50; i++)
            {
                args[0] = -1;
                Need((bool)choose.Invoke(controller, args) && (int)args[0] == 0, "only the surviving room is eligible");
            }
            Put(controller, "homingLaunchPending", true);
            Need(!(bool)choose.Invoke(controller, args), "a pending launch blocks a second volley");
            Put(controller, "homingLaunchPending", false);
            var missileObject = new GameObject("Existing homing missile"); missileObject.transform.SetParent(root.transform);
            var missile = missileObject.AddComponent<StageFlyingHomingHazard>();
            Put(controller, "activeHomingMissile", missile);
            Need(!(bool)choose.Invoke(controller, args), "an active missile blocks another launch");
            Put(controller, "activeHomingMissile", null);
            dead.Add("local");
            Need(!(bool)choose.Invoke(controller, args), "no missile is launched when everyone is eliminated");
            Type stateType = typeof(StageFlyingPlatformBossController).GetNestedType("HomingVolleyState", BindingFlags.NonPublic);
            object state = Activator.CreateInstance(stateType, true);
            Put(state, "Sequence", 12); Put(state, "TargetRoom", 1); Put(state, "WarningSeconds", 0.75f);
            string json = JsonUtility.ToJson(state);
            object restored = JsonUtility.FromJson(json, stateType);
            Need(Get<int>(restored, "TargetRoom") == 1 && Get<float>(restored, "WarningSeconds") == 0.75f,
                "serialized launch preserves the host-selected target and timing");
            Need(System.Text.Encoding.UTF8.GetByteCount(json) < 300, "single-missile payload stays small");
        }
    }
}

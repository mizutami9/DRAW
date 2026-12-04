using System;
using System.Collections;
using System.Reflection;
using System.Text;
using DrawBody.Prototype;
using UnityEngine;

namespace DrawBody.EditorTools
{
    public static class RemoteThrowSmoothingRegression
    {
        private const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Type TargetType = typeof(OnlinePlayerSync).GetNestedType("RemoteTarget", F);
        private static int checks;
        private static void Need(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); checks++; }
        private static void Put(object obj, string field, object value) => obj.GetType().GetField(field, F).SetValue(obj, value);
        private static T Read<T>(object obj, string field) => (T)obj.GetType().GetField(field, F).GetValue(obj);
        private static object Call(object obj, string method, params object[] args) => obj.GetType().GetMethod(method, F).Invoke(obj, args);
        private static object Target(Vector2 position, Vector2 velocity, float time)
        {
            object value = Activator.CreateInstance(TargetType, true);
            Put(value, "Position", position); Put(value, "Velocity", velocity); Put(value, "ReceivedAt", time);
            return value;
        }

        public static void Run()
        {
            checks = 0;
            var root = new GameObject("Remote throw regression"); root.SetActive(false);
            try
            {
                var sync = root.AddComponent<OnlinePlayerSync>();
                CheckPrediction(sync);
                CheckReconciliation(sync);
                CheckJitteredFlight(sync);
                CheckHostPathAndThrowAck(root, sync);
                CheckPacketBudget(sync);
                Debug.Log($"[REMOTE THROW REGRESSION] PASS checks={checks}");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void BuildProductAfterChecks() { Run(); WindowsBuildMenu.BuildWindowsSteamProduct(); }

        private static void CheckPrediction(OnlinePlayerSync sync)
        {
            object target = Target(new Vector2(0f, 20f), new Vector2(60f, 40f), 0f);
            Put(target, "PredictingThrow", true); Put(target, "ThrowGravity", new Vector2(0f, -92.4f));
            foreach (float age in new[] { 0f, 0.12f, 0.2f, 0.4f, 0.6f })
            {
                object[] args = { target, age, Vector2.zero, Vector2.zero };
                Need((bool)Call(sync, "TryGetPredictedThrowPose", args), "throw prediction is active");
                float t = Mathf.Min(age, 0.4f);
                Vector2 expected = new Vector2(60f * t, 20f + 40f * t - 46.2f * t * t);
                Need(Vector2.Distance((Vector2)args[2], expected) < 0.001f, "prediction follows gravity and stays time bounded");
            }
        }

        private static void CheckReconciliation(OnlinePlayerSync sync)
        {
            object target = Target(Vector2.zero, new Vector2(60f, 0f), 0f);
            Put(target, "BeginThrowReconciliation", true); Put(target, "ThrowReconciliationOrigin", new Vector2(10f, 0f));
            Vector2 first = (Vector2)Call(sync, "ReconcileThrownPose", target, new Vector2(5f, 0f), false, 0f);
            Need(Vector2.Distance(first, new Vector2(10f, 0f)) < 0.001f, "first owner acknowledgement does not snap backward");
            float previous = first.x;
            for (int frame = 1; frame <= 30; frame++)
            {
                float now = frame / 60f;
                Vector2 pose = (Vector2)Call(sync, "ReconcileThrownPose", target, new Vector2(5f + 60f * now, 0f), false, now);
                Need(pose.x >= previous - 0.001f && pose.x - previous <= 1.01f, "reconciliation has no reverse step or extra jump");
                previous = pose.x;
            }
            Need(Mathf.Abs(previous - 35f) < 0.001f, "reconciliation converges to the owner's trajectory");
            Put(target, "BeginThrowReconciliation", true); Put(target, "ThrowReconciliationOrigin", new Vector2(0f, -5f));
            Vector2 ground = (Vector2)Call(sync, "ReconcileThrownPose", target, Vector2.zero, true, 1f);
            Need(ground.y >= 0f, "ground correction never places an avatar below the authoritative floor");
            Put(target, "BeginThrowReconciliation", true); Put(target, "ThrowReconciliationOrigin", new Vector2(1000f, 0f));
            Need((Vector2)Call(sync, "ReconcileThrownPose", target, Vector2.zero, false, 2f) == Vector2.zero,
                "large teleports are not blended through the level");
        }

        private static void CheckJitteredFlight(OnlinePlayerSync sync)
        {
            foreach (float speed in new[] { 20f, 60f, 120f })
            {
                object target = Target(Vector2.zero, new Vector2(speed, 0f), 0f);
                int packet = 0; float previous = 0f; float maxStep = 0f;
                for (int frame = 0; frame < 180; frame++)
                {
                    float now = frame / 60f;
                    while (packet / 30f + 0.1f + (packet % 3 == 1 ? 0.012f : 0f) <= now)
                    {
                        float sent = packet / 30f;
                        if (packet % 20 != 19)
                        {
                            Put(target, "Position", new Vector2(speed * sent, 10f));
                            Put(target, "ReceivedAt", sent + 0.1f + (packet % 3 == 1 ? 0.012f : 0f));
                            Call(sync, "AppendRemoteSnapshot", target);
                        }
                        packet++;
                    }
                    object[] args = { target, now, Vector2.zero, Vector2.zero, 0f, false };
                    if (!(bool)Call(sync, "TryGetBufferedPoseAtTime", args)) continue;
                    float x = ((Vector2)args[2]).x;
                    if (now > 0.3f)
                    {
                        Need(x >= previous - 0.01f, "jitter and isolated packet loss do not reverse the flight");
                        maxStep = Mathf.Max(maxStep, x - previous);
                    }
                    previous = x;
                }
                Need(maxStep < speed / 30f + 0.1f, "60 Hz rendering avoids 30 Hz high-speed snap steps");
                Debug.Log(FormattableString.Invariant($"[REMOTE THROW REGRESSION] speed={speed} maxRenderStep={maxStep:F3} normal60HzStep={speed / 60f:F3}"));
                Put(target, "Position", new Vector2(1000f, 10f)); Put(target, "ReceivedAt", 4f);
                Put(target, "ReconcilingThrow", true); Call(sync, "AppendRemoteSnapshot", target);
                Need(((IList)TargetType.GetField("Snapshots", F).GetValue(target)).Count == 1
                    && !Read<bool>(target, "ReconcilingThrow"), "real teleports reset interpolation and corrections");
            }
        }

        private static void CheckHostPathAndThrowAck(GameObject root, OnlinePlayerSync sync)
        {
            var online = root.AddComponent<OnlineManager>();
            Type fakeType = typeof(OnlineManager).Assembly.GetType("DrawBody.Prototype.FakeOnlineBackend", true);
            object fake = Activator.CreateInstance(fakeType, true);
            Call(fake, "JoinRoom", "throw-test"); Call(fake, "StartGame", "1-1");
            Put(online, "backend", fake);
            var stage = root.AddComponent<StageManager>(); Put(stage, "onlineManager", online);
            Put(sync, "onlineManager", online); Put(sync, "stageManager", stage);
            var avatar = new GameObject("Host replica"); avatar.transform.SetParent(root.transform);
            avatar.AddComponent<BoxCollider2D>();
            var body = avatar.AddComponent<Rigidbody2D>();
            var player = avatar.AddComponent<PlayerController2D>(); Put(player, "rb", body);
            // Native Rigidbody2D position writes are ignored on inactive objects.
            root.SetActive(true);
            Physics2D.SyncTransforms();
            ((IDictionary)typeof(StageManager).GetField("onlineRemotePlayers", F).GetValue(stage)).Add("host", player);
            IDictionary targets = (IDictionary)typeof(OnlinePlayerSync).GetField("remoteTargets", F).GetValue(sync);
            float now = Time.unscaledTime;
            object flight = Target(new Vector2(0f, 10f), new Vector2(60f, 0f), now - 0.2f);
            Call(sync, "AppendRemoteSnapshot", flight);
            Put(flight, "Position", new Vector2(4f, 10f)); Put(flight, "ReceivedAt", now - 1f / 30f);
            Call(sync, "AppendRemoteSnapshot", flight); targets["host"] = flight;
            Call(sync, "ApplyRemoteTarget");
            Debug.Log($"[REMOTE THROW REGRESSION] hostPath x={body.position.x} active={stage.IsOnlineStageActive} host={stage.IsOnlineStageHost} snapshots={((IList)TargetType.GetField("Snapshots", F).GetValue(flight)).Count}");
            Need(body.position.x > 0f && body.position.x < 4.01f,
                "participants actually interpolate the host, rather than snapping to its extrapolated position");

            var data = new OnlineCarryData { CarrierPlayerId = "local", TargetPlayerId = "host", Action = "throw",
                EventSequence = 7, StageRevision = 1, ReleasePosition = new Vector2(0f, 10f), ReleaseVelocity = new Vector2(60f, 30f) };
            Call(sync, "PredictRemoteThrow", data);
            object predicted = targets["host"];
            Call(sync, "PredictRemoteThrow", data);
            Need(ReferenceEquals(predicted, targets["host"]), "echoed throw events do not restart prediction");
            Call(sync, "ApplyRemoteState", new OnlinePlayerState { PlayerId = "host", Sequence = 1, StageRevision = 1, Position = new Vector2(-1f, 10f) });
            Need(Read<bool>(predicted, "PredictingThrow") && Read<Vector2>(predicted, "Position").x == 0f,
                "pre-throw owner snapshots cannot undo the predicted release");
            body.position = new Vector2(6f, 10f);
            Call(sync, "ApplyRemoteState", new OnlinePlayerState { PlayerId = "host", Sequence = 2, StageRevision = 1,
                Position = new Vector2(1f, 10f), Velocity = new Vector2(60f, 30f), LastAppliedThrowCarrierId = "local", LastAppliedThrowSequence = 7 });
            Need(!Read<bool>(predicted, "PredictingThrow") && Read<bool>(predicted, "BeginThrowReconciliation"),
                "owner acknowledgement transitions from prediction to smooth reconciliation");
        }

        private static void CheckPacketBudget(OnlinePlayerSync sync)
        {
            Need(Read<float>(sync, "sendRate") == 30f, "normal send rate remains 30 Hz");
            Type eos = typeof(OnlineManager).Assembly.GetType("DrawBody.Prototype.EosOnlineBackend", true);
            Need((int)eos.GetField("MaxP2PPacketBytes", F).GetRawConstantValue() == 1170
                && (int)eos.GetField("FragmentRawBytes", F).GetRawConstantValue() == 780, "EOS packet and fragmentation bounds are unchanged");
            var state = new OnlinePlayerState { PlayerId = new string('a', 32), ConnectionId = new string('a', 32),
                ContentFingerprint = new string('b', 64), BodyHash = new string('c', 64), BodySpecies = "Human",
                StageId = "1-1", DisplayName = "\u691c\u8a3c\u30d7\u30ec\u30a4\u30e4\u30fc", InputDevice = "Keyboard + Mouse",
                Position = new Vector2(200f, 100f), Velocity = new Vector2(120f, 80f), LastAppliedThrowCarrierId = new string('d', 32), LastAppliedThrowSequence = 7 };
            string encoded = (string)eos.GetMethod("SerializeRealtimeState", F).Invoke(null, new object[] { state });
            int bytes = Encoding.UTF8.GetByteCount("state\t" + encoded);
            Need(bytes <= 1170, "representative high-speed state fits the UTF-8 packet bound");
            var carry = new OnlineCarryData { CarrierPlayerId = state.PlayerId, TargetPlayerId = new string('d', 32),
                ContentFingerprint = state.ContentFingerprint, StageId = "1-1", Action = "throw", EventSequence = 7, ReleaseVelocity = state.Velocity };
            int carryBytes = Encoding.UTF8.GetByteCount("carry\t" + JsonUtility.ToJson(carry));
            Need(carryBytes <= 1170, "representative throw event fits the packet bound");
            Debug.Log($"[REMOTE THROW REGRESSION] statePacketBytes={bytes} carryPacketBytes={carryBytes} sendRate=30Hz limit=1170");
        }
    }
}

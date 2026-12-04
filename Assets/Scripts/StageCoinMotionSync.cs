using System;
using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    // Coins are simulated by the host only. Compact, bounded batches avoid
    // sending hundreds of independent transforms or oversized EOS packets.
    public sealed class StageCoinMotionSync : MonoBehaviour
    {
        private const string Kind = "coin_motion";
        private const int BatchSize = 40;
        private const int EntryBytes = 10;
        private const float Interval = 0.1f;
        [Serializable] private sealed class Packet { public int Sequence; public float Clock; public string Data; }
        private sealed class Entry
        {
            public uint Key;
            public string Id;
            public Transform Target;
            public StageCollectible Collectible;
            public StageValueCoin ValueCoin;
            public Vector2 From, To;
            public float Received;
            public int Sequence;
            public bool HasState;
[NonSerialized] public bool HasRendered;
            [NonSerialized] public Vector2 LastRendered;
            [NonSerialized] public int LastVerifiedSequence;
            public readonly Vector2[] History = new Vector2[5];
            public readonly float[] Times = new float[5];
            public int HistoryCount, HistoryNext;
            public bool Active => Target != null && Target.gameObject.activeInHierarchy
                && (Collectible == null || !Collectible.IsCollected)
                && (ValueCoin == null || !ValueCoin.IsCollected);
        }
        private readonly Dictionary<uint, Entry> entries = new();
        private readonly byte[] buffer = new byte[BatchSize * EntryBytes];
        private OnlineManager online;
        private StageManager stage;
        private float nextSend;
        private int sequence;
        private int clockSequence;
        public bool IsRemote => stage != null && stage.IsOnlineStageActive && !stage.IsOnlineStageHost;
        internal int ReceivedEntries { get; private set; }
        internal int SentEntries { get; private set; }
        internal int RenderChecks { get; private set; }
        internal int RenderFailures { get; private set; }

        // Validate against host history, never a position supplied by a client.
        // Remote coins are rendered one snapshot behind, so test the recent
        // swept path as well as the present position. Do not bridge wave resets.
        internal bool WasTouching(Transform coin, PlayerController2D player)
        {
            if (coin == null || player == null) return false;
            Entry found = null;
            foreach (Entry entry in entries.Values)
                if (entry.Target == coin) { found = entry; break; }
            if (found == null || !found.Active) return false;
            Vector2 end = coin.position;
            Collider2D[] colliders = player.GetComponentsInChildren<Collider2D>();
            float radius = 0.3f;
            if (found.ValueCoin != null) radius = 0.52f;
            float allowance = 0.25f;
            Rigidbody2D body = player.GetComponent<Rigidbody2D>();
            if (body != null) allowance += Mathf.Min(0.75f, body.linearVelocity.magnitude * 0.08f);
            for (int sample = -1; sample < found.HistoryCount; sample++)
            {
                int index = (found.HistoryNext - 1 - sample + found.History.Length) % found.History.Length;
                if (sample >= 0 && Time.unscaledTime - found.Times[index] > 0.35f) break;
                Vector2 start = sample < 0 ? end : found.History[index];
                if (Vector2.Distance(start, end) > 8f) end = start;
                foreach (Collider2D collider in colliders)
                {
                    if (!collider.enabled || collider.isTrigger) continue;
                    Vector2 segment = end - start;
                    float t = segment.sqrMagnitude > 0.0001f
                        ? Mathf.Clamp01(Vector2.Dot((Vector2)collider.bounds.center - start, segment) / segment.sqrMagnitude) : 0f;
                    Vector2 point = start + segment * t;
                    if (Vector2.Distance(collider.ClosestPoint(point), point) <= radius + allowance) return true;
                }
                end = start;
            }
            return false;
        }

        private void Awake()
        {
            stage = FindFirstObjectByType<StageManager>();
            online = FindFirstObjectByType<OnlineManager>();
            if (online != null) online.GimmickDataReceived += Receive;
        }
        private void OnDestroy()
        {
            if (online != null) online.GimmickDataReceived -= Receive;
        }
        public void Register(string id, Transform target)
        {
            uint key = 2166136261;
            foreach (char c in id) { key ^= c; key = unchecked(key * 16777619); }
            if (entries.TryGetValue(key, out Entry previous))
            {
                if (previous.Id != id) throw new InvalidOperationException("Coin sync ID collision");
                return;
            }
            entries.Add(key, new Entry { Key = key, Id = id, Target = target,
                Collectible = target.GetComponent<StageCollectible>(), ValueCoin = target.GetComponent<StageValueCoin>() });
            if (IsRemote && target.TryGetComponent(out Rigidbody2D body))
            {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
                body.bodyType = RigidbodyType2D.Kinematic;
                body.gravityScale = 0f;
                body.interpolation = RigidbodyInterpolation2D.None;
                foreach (Collider2D collider in target.GetComponentsInChildren<Collider2D>())
                    if (!collider.isTrigger) collider.enabled = false;
            }
        }
        private void LateUpdate()
        {
            if (stage == null || !stage.IsOnlineStageActive || online == null) return;
            if (IsRemote)
            {
                foreach (Entry entry in entries.Values)
                {
                    if (!entry.Active || !entry.HasState) continue;
#if NICO_DRAW_AI_TEST
                    // Catch other movement/physics code overwriting a remote
                    // coin between renders, which a score-only test misses.
                    if (entry.HasRendered)
                    {
                        RenderChecks++;
                        if (Vector2.Distance(entry.Target.position, entry.LastRendered) > 0.02f) RenderFailures++;
                    }
#endif
                    float t = Mathf.Clamp01((Time.unscaledTime - entry.Received) / Interval);
                    Vector2 point = Vector2.Lerp(entry.From, entry.To, t);
                    entry.Target.position = new Vector3(point.x, point.y, entry.Target.position.z);
#if NICO_DRAW_AI_TEST
                    entry.LastRendered = entry.Target.position;
                    entry.HasRendered = true;
                    if (t >= 1f && entry.Sequence % 10 == 0 && entry.Key % 13 == 0
                        && entry.LastVerifiedSequence != entry.Sequence)
                    {
                        entry.LastVerifiedSequence = entry.Sequence;
                        Debug.Log(FormattableString.Invariant($"[PICO COIN MOTION RENDER] sequence={entry.Sequence} key={entry.Key} x={entry.Target.position.x:F2} y={entry.Target.position.y:F2}"));
                    }
#endif
                }
                return;
            }
            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + Interval;
            int count = 0;
            int current = ++sequence;
            foreach (Entry entry in entries.Values)
            {
                if (!entry.Active) continue;
                entry.History[entry.HistoryNext] = entry.Target.position;
                entry.Times[entry.HistoryNext] = Time.unscaledTime;
                entry.HistoryNext = (entry.HistoryNext + 1) % entry.History.Length;
                entry.HistoryCount = Mathf.Min(entry.History.Length, entry.HistoryCount + 1);
                int offset = count * EntryBytes;
                uint key = entry.Key;
                for (int i = 0; i < 4; i++) buffer[offset + i] = (byte)(key >> (i * 8));
                WriteShort(buffer, offset + 4, entry.Target.position.x * 100f);
                WriteShort(buffer, offset + 6, entry.Target.position.y * 100f);
                WriteShort(buffer, offset + 8, Mathf.DeltaAngle(0f, entry.Target.eulerAngles.z) * 100f);
                SentEntries++;
                if (++count == BatchSize) { Send(count, current); count = 0; }
            }
            if (count > 0) Send(count, current);
        }
        private static void WriteShort(byte[] bytes, int offset, float value)
        {
            short number = (short)Mathf.Clamp(Mathf.RoundToInt(value), short.MinValue, short.MaxValue);
            bytes[offset] = (byte)number; bytes[offset + 1] = (byte)(number >> 8);
        }
        private static short ReadShort(byte[] bytes, int offset) => (short)(bytes[offset] | bytes[offset + 1] << 8);
        private void Send(int count, int current)
        {
            string encoded = Convert.ToBase64String(buffer, 0, count * EntryBytes);
#if NICO_DRAW_AI_TEST
            if (current % 10 == 0) Debug.Log($"[PICO COIN MOTION SEND] sequence={current} data={encoded}");
#endif
            online.SendGimmickData(new OnlineGimmickData { ObjectId = stage.CurrentStageId, Kind = Kind,
                Json = JsonUtility.ToJson(new Packet { Sequence = current,
                    Clock = GetComponent<StageMovingCoinChallengeController>()?.MotionClock ?? 0f,
                    Data = encoded }) });
        }
        private void Receive(OnlineGimmickData message)
        {
            if (!IsRemote || message == null || message.Kind != Kind
                || message.ObjectId != stage.CurrentStageId || !online.IsHostPlayer(message.PlayerId)) return;
            Packet packet = JsonUtility.FromJson<Packet>(message.Json);
            if (packet == null || string.IsNullOrEmpty(packet.Data) || packet.Data.Length > 536) return;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(packet.Data); } catch (FormatException) { return; }
            if (bytes.Length > BatchSize * EntryBytes || bytes.Length % EntryBytes != 0) return;
            if (packet.Sequence > clockSequence && !float.IsNaN(packet.Clock) && !float.IsInfinity(packet.Clock))
            {
                clockSequence = packet.Sequence;
                GetComponent<StageMovingCoinChallengeController>()?.ApplyMotionClock(packet.Clock);
            }
#if NICO_DRAW_AI_TEST
            if (packet.Sequence % 10 == 0) Debug.Log($"[PICO COIN MOTION RECEIVE] sequence={packet.Sequence} data={packet.Data}");
#endif
            for (int offset = 0; offset < bytes.Length; offset += EntryBytes)
            {
                uint key = (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
                if (!entries.TryGetValue(key, out Entry entry) || !entry.Active || packet.Sequence <= entry.Sequence) continue;
                Vector2 target = new Vector2(ReadShort(bytes, offset + 4), ReadShort(bytes, offset + 6)) * 0.01f;
                entry.From = entry.Target.position;
                entry.To = target;
                if (!entry.HasState || Vector2.Distance(entry.From, target) > 8f) entry.From = target;
                entry.Received = Time.unscaledTime;
                entry.Sequence = packet.Sequence;
                entry.HasState = true;
                entry.Target.rotation = Quaternion.Euler(0f, 0f, ReadShort(bytes, offset + 8) * 0.01f);
                ReceivedEntries++;
            }
        }
    }
}

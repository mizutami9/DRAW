using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DrawBody.Prototype
{
    // Drafts are deliberately separate from OnlineBodyData: they must never change
    // collisions, abilities, ink accounting, saved drawings, or body revisions.
    public sealed class StageDrawPreviewSync : MonoBehaviour
    {
        internal const string MessageKind = "draw_live_preview";
        [Serializable] public sealed class Stroke
        {
            public Vector2[] Points;
            public float Width;
        }
        [Serializable] public sealed class Frame
        {
            public bool Active;
            public Stroke[] Strokes;
        }
        [Serializable] private sealed class WireFrame
        {
            public bool Active;
            public string Data;
        }
        private sealed class RemoteDraft
        {
            public int Sequence;
            public float ReceivedAt;
            public Frame Frame;
            public StageDrawPreviewVisual Visual;
        }
        private readonly Dictionary<string, RemoteDraft> remote = new Dictionary<string, RemoteDraft>();
        private readonly Dictionary<PlayerController2D, StageDrawPreviewVisual> local =
            new Dictionary<PlayerController2D, StageDrawPreviewVisual>();
        private readonly Dictionary<string, int> sequences = new Dictionary<string, int>();
        private StageManager stage;
        private OnlineManager online;
        private string stageId;
        private int stageRevision, retryRevision;

        private void Start()
        {
            stage = GetComponent<StageManager>();
            stageId = stage != null ? stage.CurrentStageId : null;
            online = FindFirstObjectByType<OnlineManager>();
            if (online != null) online.GimmickDataReceived += Receive;
        }

        public static Frame Capture(DrawManager drawing)
        {
            BodyBuilder builder = drawing.EditingPlayer != null
                ? drawing.EditingPlayer.GetComponent<BodyBuilder>() : null;
            float units = builder != null ? Mathf.Max(1f, builder.DrawingPixelsPerWorldUnit) : 200f;
            List<Stroke> strokes = new List<Stroke>();
            foreach (DrawManager.BodyPart part in drawing.GetCurrentParts())
            {
                IReadOnlyList<Vector2> points = drawing.GetBodyPoints(part);
                IReadOnlyList<float> widths = drawing.GetBodyStrokeWidths(part);
                List<Vector2> run = new List<Vector2>();
                int strokeIndex = 0;
                for (int i = 0; i <= points.Count; i++)
                {
                    bool end = i == points.Count || !Finite(points[i].x) || !Finite(points[i].y);
                    if (!end) run.Add(points[i] / units);
                    if (!end || run.Count == 0) continue;
                    float width = strokeIndex < widths.Count ? widths[strokeIndex] : DrawManager.DefaultBrushWidth;
                    strokes.Add(new Stroke { Points = run.ToArray(), Width = builder != null
                        ? builder.GetRuntimeStrokeWidthInDrawingUnits(width) / units : width * 0.01f });
                    strokeIndex++;
                    run.Clear();
                }
            }
            return new Frame { Active = true, Strokes = strokes.ToArray() };
        }

        public Bounds ShowLocal(PlayerController2D player, Frame frame)
        {
            if (!local.TryGetValue(player, out StageDrawPreviewVisual visual) || visual == null)
            {
                visual = StageDrawPreviewVisual.Create(player, true);
                local[player] = visual;
            }
            visual.Apply(frame);
            return visual.WorldBounds;
        }

        public void Publish(PlayerController2D player, Frame frame)
        {
            if (stage == null) stage = GetComponent<StageManager>();
            if (online == null || online.CurrentLobby == null || player == null || !Valid(frame)) return;
            string id = stage.GetOnlinePlayerId(player);
            if (string.IsNullOrEmpty(id) || !OnlinePlayerIdentity.IsOwnedByConnection(id, online.LocalPlayerId)) return;
            sequences.TryGetValue(id, out int sequence);
            sequences[id] = ++sequence;
            // EOS's existing reliable-message fragmentation keeps every physical
            // packet <=1170 bytes, including large/many-stroke drawing snapshots.
            online.SendGimmickData(new OnlineGimmickData { Kind = MessageKind,
                PlayerId = id, ObjectId = id, Sequence = sequence, Json = EncodeFrame(frame) });
        }

        // Quantized world points cost four bytes each instead of repeated JSON x/y
        // keys and decimal strings. Error is <0.6 drawing pixels at the normal scale.
        // The ordinary confirmed-body format remains lossless and unchanged.
        public static string EncodeFrame(Frame frame)
        {
            if (!Valid(frame)) throw new ArgumentException("Invalid drawing preview");
            if (!frame.Active) return JsonUtility.ToJson(new WireFrame());
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write((byte)1);
                writer.Write((ushort)frame.Strokes.Length);
                foreach (Stroke stroke in frame.Strokes)
                {
                    writer.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(stroke.Width * 1000f), 1, 1000));
                    writer.Write((ushort)stroke.Points.Length);
                    foreach (Vector2 point in stroke.Points)
                    {
                        writer.Write((short)Mathf.RoundToInt(point.x * 256f));
                        writer.Write((short)Mathf.RoundToInt(point.y * 256f));
                    }
                }
                return JsonUtility.ToJson(new WireFrame { Active = true, Data = Convert.ToBase64String(stream.ToArray()) });
            }
        }

        public static Frame DecodeFrame(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > 32 * 1024) return null;
            try
            {
                WireFrame wire = JsonUtility.FromJson<WireFrame>(json);
                if (wire == null) return null;
                if (!wire.Active) return new Frame { Active = false };
                if (string.IsNullOrEmpty(wire.Data)) return null;
                byte[] bytes = Convert.FromBase64String(wire.Data);
                using (MemoryStream stream = new MemoryStream(bytes))
                using (BinaryReader reader = new BinaryReader(stream))
                {
                    if (reader.ReadByte() != 1) return null;
                    int count = reader.ReadUInt16();
                    if (count > 512) return null;
                    Stroke[] strokes = new Stroke[count];
                    int total = 0;
                    for (int i = 0; i < count; i++)
                    {
                        float width = reader.ReadUInt16() / 1000f;
                        int points = reader.ReadUInt16();
                        total += points;
                        if (total > 4096 || points * 4 > stream.Length - stream.Position) return null;
                        Vector2[] positions = new Vector2[points];
                        for (int j = 0; j < points; j++)
                            positions[j] = new Vector2(reader.ReadInt16() / 256f, reader.ReadInt16() / 256f);
                        strokes[i] = new Stroke { Width = width, Points = positions };
                    }
                    Frame result = new Frame { Active = true, Strokes = strokes };
                    return stream.Position == stream.Length && Valid(result) ? result : null;
                }
            }
            catch (Exception exception) when (exception is ArgumentException || exception is FormatException
                || exception is EndOfStreamException) { return null; }
        }

        public void EndLocal(PlayerController2D player)
        {
            if (player == null) return;
            if (local.TryGetValue(player, out StageDrawPreviewVisual visual) && visual != null)
                visual.Dispose();
            local.Remove(player);
            Publish(player, new Frame { Active = false });
        }

        internal void Receive(OnlineGimmickData data)
        {
            if (data == null || data.Kind != MessageKind || string.IsNullOrEmpty(data.PlayerId)
                || data.PlayerId != data.ObjectId || data.Sequence <= 0
                || data.Json == null || data.Json.Length > 128 * 1024
                || online != null && OnlinePlayerIdentity.IsOwnedByConnection(data.PlayerId, online.LocalPlayerId)) return;
            RefreshSession();
            if (remote.TryGetValue(data.PlayerId, out RemoteDraft previous) && data.Sequence <= previous.Sequence) return;
            Frame frame;
            try { frame = DecodeFrame(data.Json); }
            catch (ArgumentException) { return; }
            if (!Valid(frame)) return;
            RemoteDraft draft = previous ?? new RemoteDraft();
            remote[data.PlayerId] = draft;
            draft.Sequence = data.Sequence;
            draft.ReceivedAt = Time.unscaledTime;
            draft.Frame = frame;
            if (!frame.Active && draft.Visual != null) { draft.Visual.Dispose(); draft.Visual = null; }
            if (frame.Active) ApplyRemote(data.PlayerId, draft);
        }

        internal static bool Valid(Frame frame)
        {
            if (frame == null) return false;
            if (!frame.Active) return true;
            if (frame.Strokes == null || frame.Strokes.Length > 512) return false;
            int points = 0;
            foreach (Stroke stroke in frame.Strokes)
            {
                if (stroke == null || stroke.Points == null || !Finite(stroke.Width)
                    || stroke.Width <= 0f || stroke.Width > 1f) return false;
                points += stroke.Points.Length;
                if (points > 4096) return false;
                foreach (Vector2 point in stroke.Points)
                    if (!Finite(point.x) || !Finite(point.y) || Mathf.Abs(point.x) > 100f
                        || Mathf.Abs(point.y) > 100f) return false;
            }
            return true;
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private void ApplyRemote(string id, RemoteDraft draft)
        {
            if (stage == null) return;
            PlayerController2D player = stage.GetOnlinePlayerController(id);
            if (player == null || !player.gameObject.activeInHierarchy) return;
            if (draft.Visual == null) draft.Visual = StageDrawPreviewVisual.Create(player);
            draft.Visual.Apply(draft.Frame);
        }

        private void Update()
        {
            if (stage == null) return;
            RefreshSession();
            foreach (KeyValuePair<string, RemoteDraft> pair in remote)
            {
                RemoteDraft draft = pair.Value;
                if (Time.unscaledTime - draft.ReceivedAt > 3f)
                {
                    if (draft.Visual != null) { draft.Visual.Dispose(); draft.Visual = null; }
                    draft.Frame = null;
                }
                else if (draft.Visual == null && draft.Frame != null && draft.Frame.Active) ApplyRemote(pair.Key, draft);
            }
        }

        private void RefreshSession()
        {
            if (stage == null) return;
            int nextStageRevision = online?.CurrentLobby?.StageRevision ?? 0;
            int nextRetryRevision = online?.CurrentLobby?.RetryRevision ?? 0;
            if (stageId != stage.CurrentStageId || stage.IsTitleMode
                || stageRevision != nextStageRevision || retryRevision != nextRetryRevision)
            {
                ClearRemote(); stageId = stage.CurrentStageId;
                stageRevision = nextStageRevision; retryRevision = nextRetryRevision;
            }
        }

        private void ClearRemote()
        {
            foreach (RemoteDraft draft in remote.Values) if (draft.Visual != null) draft.Visual.Dispose();
            remote.Clear();
        }
        private void OnDestroy()
        {
            if (online != null) online.GimmickDataReceived -= Receive;
            ClearRemote();
            foreach (StageDrawPreviewVisual visual in local.Values) if (visual != null) visual.Dispose();
            local.Clear();
        }
    }

    public sealed class StageDrawPreviewVisual : MonoBehaviour
    {
        private PlayerController2D player;
        private readonly List<LineRenderer> lines = new List<LineRenderer>();
        private readonly Dictionary<Renderer, bool> hidden = new Dictionary<Renderer, bool>();
        private Material material;
        private Bounds bounds;
        private bool hideStatus;
        public Bounds WorldBounds => new Bounds((player != null ? player.transform.position : Vector3.zero)
            + bounds.center, bounds.size);

        public static StageDrawPreviewVisual Create(PlayerController2D target, bool hideLocalStatus = false)
        {
            GameObject root = new GameObject("Live Drawing (visual only)");
            StageDrawPreviewVisual visual = root.AddComponent<StageDrawPreviewVisual>();
            visual.player = target;
            visual.hideStatus = hideLocalStatus;
            visual.material = new Material(Shader.Find("Sprites/Default"));
            return visual;
        }

        public void Apply(StageDrawPreviewSync.Frame frame)
        {
            if (player == null || frame.Strokes == null) return;
            Color color = player.GetComponent<BodyBuilder>()?.PlayerColor ?? Color.red;
            bool first = true;
            for (int i = 0; i < frame.Strokes.Length; i++)
            {
                if (lines.Count <= i)
                {
                    GameObject obj = new GameObject("Draft stroke");
                    obj.transform.SetParent(transform, false);
                    LineRenderer line = obj.AddComponent<LineRenderer>();
                    line.sharedMaterial = material;
                    line.useWorldSpace = false;
                    line.sortingOrder = 40;
                    line.numCapVertices = 4;
                    line.numCornerVertices = 3;
                    lines.Add(line);
                }
                LineRenderer renderer = lines[i];
                StageDrawPreviewSync.Stroke stroke = frame.Strokes[i];
                renderer.enabled = true;
                renderer.startColor = renderer.endColor = color;
                renderer.startWidth = renderer.endWidth = stroke.Width;
                renderer.positionCount = stroke.Points.Length;
                for (int j = 0; j < stroke.Points.Length; j++)
                {
                    Vector3 point = stroke.Points[j];
                    renderer.SetPosition(j, point);
                    if (first) { bounds = new Bounds(point, Vector3.zero); first = false; }
                    else bounds.Encapsulate(point);
                }
            }
            if (first) bounds = new Bounds(Vector3.zero, Vector3.one);
            for (int i = frame.Strokes.Length; i < lines.Count; i++) lines[i].enabled = false;
            LateUpdate();
        }

        private void LateUpdate()
        {
            if (player == null || !player.gameObject.activeInHierarchy) { Dispose(); return; }
            transform.position = player.transform.position;
            // Only hide body strokes/sprites. Keep YOU and the redraw status label.
            foreach (Renderer renderer in player.GetComponentsInChildren<Renderer>(true))
            {
                bool status = false;
                for (Transform ancestor = renderer.transform; ancestor != null && ancestor != player.transform; ancestor = ancestor.parent)
                    if (ancestor.name == "Redrawing Status") { status = true; break; }
                if (status && !hideStatus) continue;
                if (!status && !(renderer is LineRenderer) && !(renderer is SpriteRenderer)) continue;
                if (renderer.transform.GetComponentInParent<PlayerRedrawStateController>() == null) continue;
                if (!hidden.ContainsKey(renderer)) hidden[renderer] = renderer.forceRenderingOff;
                renderer.forceRenderingOff = true;
            }
        }
        private void Restore()
        {
            foreach (KeyValuePair<Renderer, bool> pair in hidden)
                if (pair.Key != null) pair.Key.forceRenderingOff = pair.Value;
            hidden.Clear();
        }
        public void Dispose()
        {
            Restore();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
        private void OnDisable() { Restore(); }
        private void OnDestroy() { Restore(); if (material != null) Destroy(material); }
    }
}

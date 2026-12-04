using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    /// <summary>
    /// Draws miniature copies of the participating characters inside the clear
    /// popup. It never moves or enables the gameplay-side player objects.
    /// </summary>
    public sealed class ClearScreenCharacterParade : MonoBehaviour
    {
        private const float WalkSpeed = 0.12f;
        private const float ArriveDistance = 0.012f;
        private const float StageFloorTopY = -77f;

        private static readonly Vector2[][] Routes =
        {
            new[]
            {
                new Vector2(0.10f, 0f), new Vector2(0.32f, 0f),
                new Vector2(0.58f, 0f), new Vector2(0.88f, 0f)
            },
            new[]
            {
                new Vector2(0.88f, 0f), new Vector2(0.68f, 0f),
                new Vector2(0.42f, 0f), new Vector2(0.12f, 0f)
            },
            new[]
            {
                new Vector2(0.18f, 0f), new Vector2(0.38f, 0f),
                new Vector2(0.64f, 0f), new Vector2(0.82f, 0f)
            },
            new[]
            {
                new Vector2(0.80f, 0f), new Vector2(0.61f, 0f),
                new Vector2(0.36f, 0f), new Vector2(0.20f, 0f)
            }
        };

        private sealed class Walker
        {
            public RectTransform Rect;
            public ClearCharacterGraphic Graphic;
            public Vector2 Position;
            public int RouteIndex;
            public int WaypointIndex = 1;
            public int RouteDirection = 1;
            public int Facing = 1;
            public float PauseRemaining;
            public float LookBackAt;
            public bool LookedBack;
            public float SpeedScale;
            public float WalkPhase;
            public float BobPhase;
        }

        private readonly List<PlayerController2D> players = new List<PlayerController2D>(4);
        private readonly List<Walker> walkers = new List<Walker>(4);
        private RectTransform popup;
        private RectTransform layer;
        private bool active;
        internal int WalkerCountForTest => walkers.Count;

        public void Begin(StageManager stageManager, RectTransform popupRoot)
        {
            End();
            if (stageManager == null || popupRoot == null)
            {
                return;
            }

            popup = popupRoot;
            GameObject layerObject = new GameObject(
                "ClearCharacterParadeLayer",
                typeof(RectTransform),
                typeof(RectMask2D));
            layerObject.transform.SetParent(popup, false);
            layer = layerObject.GetComponent<RectTransform>();
            Stretch(layer);
            layer.SetAsFirstSibling();
            CreateDanceFloor(layer);

            stageManager.GetClearCelebrationPlayers(players);
            int visibleCount = Mathf.Min(4, players.Count);
            for (int i = 0; i < visibleCount; i++)
            {
                PlayerController2D player = players[i];
                BodyBuilder builder = player != null ? player.GetComponent<BodyBuilder>() : null;
                if (builder == null || builder.CelebrationVisualRoot == null)
                {
                    continue;
                }

                GameObject characterObject = new GameObject(
                    "ClearCharacter" + (i + 1),
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(ClearCharacterGraphic));
                characterObject.transform.SetParent(layer, false);
                RectTransform characterRect = characterObject.GetComponent<RectTransform>();
                characterRect.anchorMin = characterRect.anchorMax = new Vector2(0.5f, 0.5f);
                characterRect.pivot = new Vector2(0.5f, 0.5f);
                characterRect.sizeDelta = new Vector2(150f, 150f);

                ClearCharacterGraphic graphic = characterObject.GetComponent<ClearCharacterGraphic>();
                graphic.raycastTarget = false;
                Color playerColor = stageManager.GetClearCelebrationPlayerColor(player, i);
                if (!graphic.Capture(builder, playerColor))
                {
                    Destroy(characterObject);
                    continue;
                }

                walkers.Add(new Walker
                {
                    Rect = characterRect,
                    Graphic = graphic,
                    Position = Routes[i % Routes.Length][0],
                    RouteIndex = i % Routes.Length,
                    Facing = i % 2 == 0 ? 1 : -1,
                    PauseRemaining = 0.3f + i * 0.18f,
                    LookBackAt = 0.16f,
                    SpeedScale = 0.88f + i * 0.08f,
                    BobPhase = i * 1.73f
                });
            }

            active = walkers.Count > 0;
            PlaceWalkers();
        }

        public void End()
        {
            active = false;
            walkers.Clear();
            players.Clear();
            popup = null;
            if (layer != null)
            {
                Destroy(layer.gameObject);
                layer = null;
            }
        }

        private void OnDisable()
        {
            End();
        }

        private void LateUpdate()
        {
            if (!active || popup == null)
            {
                return;
            }

            float deltaTime = Time.unscaledDeltaTime;
            for (int i = 0; i < walkers.Count; i++)
            {
                UpdateWalker(walkers[i], deltaTime, i);
            }
            PlaceWalkers();
        }

        private static void UpdateWalker(Walker walker, float deltaTime, int walkerIndex)
        {
            bool walking = walker.PauseRemaining <= 0f;
            if (!walking)
            {
                walker.PauseRemaining -= deltaTime;
                if (!walker.LookedBack && walker.PauseRemaining <= walker.LookBackAt)
                {
                    walker.Facing *= -1;
                    walker.LookedBack = true;
                }
                walker.Graphic.SetMotion(false, walker.WalkPhase, walker.Facing);
                return;
            }

            Vector2[] route = Routes[walker.RouteIndex];
            Vector2 target = route[walker.WaypointIndex];
            Vector2 previous = walker.Position;
            walker.Position = Vector2.MoveTowards(
                previous,
                target,
                WalkSpeed * walker.SpeedScale * deltaTime);
            Vector2 movement = walker.Position - previous;
            if (Mathf.Abs(movement.x) > 0.00001f)
            {
                walker.Facing = movement.x < 0f ? -1 : 1;
            }

            walker.WalkPhase += deltaTime * (7.5f + walkerIndex * 0.45f);
            walker.Graphic.SetMotion(true, walker.WalkPhase, walker.Facing);
            if (Vector2.Distance(walker.Position, target) > ArriveDistance)
            {
                return;
            }

            if (walker.WaypointIndex == route.Length - 1)
            {
                walker.RouteDirection = -1;
            }
            else if (walker.WaypointIndex == 0)
            {
                walker.RouteDirection = 1;
            }
            walker.WaypointIndex += walker.RouteDirection;

            float rhythm = Mathf.Abs(Mathf.Sin(
                (walker.WaypointIndex + 1) * 1.91f + walkerIndex * 0.83f));
            walker.PauseRemaining = Mathf.Lerp(0.55f, 1.65f, rhythm);
            walker.LookBackAt = walker.PauseRemaining * (0.32f + walkerIndex * 0.06f);
            walker.LookedBack = false;
            walker.Graphic.SetMotion(false, walker.WalkPhase, walker.Facing);
        }

        private void PlaceWalkers()
        {
            if (popup == null)
            {
                return;
            }

            float width = popup.rect.width;
            float height = popup.rect.height;
            float characterSize = Mathf.Clamp(Mathf.Min(width * 0.125f, height * 0.22f), 84f, 104f);
            for (int i = 0; i < walkers.Count; i++)
            {
                Walker walker = walkers[i];
                if (walker.Rect == null)
                {
                    continue;
                }

                walker.Rect.sizeDelta = Vector2.one * characterSize;
                bool walking = walker.PauseRemaining <= 0f;
                float dancePhase = Time.unscaledTime * 5.4f + walker.BobPhase;
                float bob = walking
                    ? Mathf.Abs(Mathf.Sin(walker.WalkPhase * 2f + walker.BobPhase)) * 2.5f
                    : Mathf.Abs(Mathf.Sin(dancePhase)) * 6f;
                walker.Rect.anchoredPosition = new Vector2(
                    (walker.Position.x - 0.5f) * width,
                    StageFloorTopY + characterSize * 0.4f + bob);
                float lean = walking
                    ? Mathf.Sin(walker.WalkPhase) * 1.4f
                    : Mathf.Sin(dancePhase * 0.5f) * 5f;
                walker.Rect.localRotation = Quaternion.Euler(0f, 0f, lean);
            }
        }

        private static void CreateDanceFloor(Transform parent)
        {
            GameObject floor = new GameObject(
                "ClearCharacterDanceFloor",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            floor.transform.SetParent(parent, false);
            RectTransform floorRect = floor.GetComponent<RectTransform>();
            floorRect.anchorMin = floorRect.anchorMax = new Vector2(0.5f, 0.5f);
            floorRect.pivot = new Vector2(0.5f, 1f);
            floorRect.anchoredPosition = new Vector2(0f, StageFloorTopY);
            floorRect.sizeDelta = new Vector2(650f, 20f);

            Image paper = floor.GetComponent<Image>();
            paper.raycastTarget = false;
            paper.color = new Color(0.92f, 0.84f, 0.61f, 0.72f);
            Outline outline = floor.AddComponent<Outline>();
            outline.effectColor = new Color(0.19f, 0.15f, 0.1f, 0.78f);
            outline.effectDistance = new Vector2(2f, -2f);

            Color[] crayons =
            {
                new Color(0.16f, 0.66f, 0.9f, 0.56f),
                new Color(0.95f, 0.3f, 0.25f, 0.5f),
                new Color(1f, 0.72f, 0.12f, 0.54f),
                new Color(0.15f, 0.66f, 0.38f, 0.48f)
            };
            for (int i = 0; i < 13; i++)
            {
                float x = -292f + i * 49f + Mathf.Sin(i * 2.17f) * 7f;
                float y = -5f - Mathf.Abs(Mathf.Sin(i * 1.43f)) * 7f;
                CreateFloorStroke(floorRect, "Crayon Floor Stroke " + i,
                    new Vector2(x, y), new Vector2(40f + i % 3 * 8f, 2.5f),
                    crayons[i % crayons.Length], -3f + i % 5 * 1.6f);
            }
            CreateFloorStroke(floorRect, "Hand Drawn Floor Edge", new Vector2(0f, -1f),
                new Vector2(646f, 3.5f), new Color(0.16f, 0.12f, 0.08f, 0.88f), -0.25f);
        }

        private static void CreateFloorStroke(
            Transform parent, string name, Vector2 position, Vector2 size, Color color, float angle)
        {
            GameObject stroke = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            stroke.transform.SetParent(parent, false);
            RectTransform rect = stroke.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.Euler(0f, 0f, angle);
            Image image = stroke.GetComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }

    /// <summary>UI mesh snapshot of a BodyBuilder's visible pencil lines.</summary>
    public sealed class ClearCharacterGraphic : MaskableGraphic
    {
        private struct Stroke
        {
            public Vector2 Start;
            public Vector2 End;
            public Vector2 Pivot;
            public float Width;
            public int MotionSign;
        }

        private sealed class PendingStroke
        {
            public Vector2 Start;
            public Vector2 End;
            public float Width;
            public string Part;
        }

        private readonly List<Stroke> strokes = new List<Stroke>();
        private Vector2 drawingCenter;
        private Vector2 drawingSize = Vector2.one;
        private bool walking;
        private float walkPhase;
        private int facing = 1;

        public bool Capture(BodyBuilder builder, Color playerColor)
        {
            strokes.Clear();
            Transform root = builder != null ? builder.CelebrationVisualRoot : null;
            if (root == null)
            {
                return false;
            }

            LineRenderer[] lines = root.GetComponentsInChildren<LineRenderer>(true);
            // Elimination challenges hide a defeated character by disabling all
            // of its renderers. The clear parade is a data snapshot rather than
            // a copy of current visibility, so fall back to those disabled body
            // strokes when no drawable line remains. This keeps every lobby
            // participant in the celebration without enabling gameplay objects.
            bool hasEnabledLine = false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] != null && lines[i].enabled && lines[i].positionCount >= 2)
                {
                    hasEnabledLine = true;
                    break;
                }
            }
            List<PendingStroke> pending = new List<PendingStroke>();
            Bounds bounds = default;
            bool hasBounds = false;
            for (int i = 0; i < lines.Length; i++)
            {
                LineRenderer line = lines[i];
                if (line == null || line.positionCount < 2 || (!line.enabled && hasEnabledLine))
                {
                    continue;
                }

                string part = line.gameObject.name.Replace("Segment", string.Empty);
                for (int point = 1; point < line.positionCount; point++)
                {
                    Vector3 from = line.GetPosition(point - 1);
                    Vector3 to = line.GetPosition(point);
                    Vector2 start = root.InverseTransformPoint(line.useWorldSpace ? from : line.transform.TransformPoint(from));
                    Vector2 end = root.InverseTransformPoint(line.useWorldSpace ? to : line.transform.TransformPoint(to));
                    if ((end - start).sqrMagnitude < 0.00000001f) continue;
                    pending.Add(new PendingStroke
                    {
                        Start = start,
                        End = end,
                        Width = Mathf.Max(line.startWidth, line.endWidth),
                        Part = part
                    });
                    if (!hasBounds)
                    {
                        bounds = new Bounds(start, Vector3.zero);
                        hasBounds = true;
                    }
                    bounds.Encapsulate(start);
                    bounds.Encapsulate(end);
                }
            }

            if (!hasBounds || pending.Count == 0)
            {
                return false;
            }

            drawingCenter = bounds.center;
            drawingSize = new Vector2(
                Mathf.Max(0.01f, bounds.size.x),
                Mathf.Max(0.01f, bounds.size.y));

            Dictionary<string, Vector2> pivots = FindPartPivots(pending, drawingCenter);
            for (int i = 0; i < pending.Count; i++)
            {
                PendingStroke source = pending[i];
                strokes.Add(new Stroke
                {
                    Start = source.Start,
                    End = source.End,
                    Pivot = pivots[source.Part],
                    Width = source.Width,
                    MotionSign = GetMotionSign(source.Part)
                });
            }

            color = playerColor;
            SetVerticesDirty();
            return true;
        }

        public void SetMotion(bool isWalking, float phase, int direction)
        {
            walking = isWalking;
            walkPhase = phase;
            facing = direction < 0 ? -1 : 1;
            SetVerticesDirty();
        }

        internal void GetEndingVerticalExtents(out float bottom, out float top)
        {
            if (strokes.Count == 0)
            {
                bottom = -35f;
                top = 29f;
                return;
            }
            float extent = drawingSize.y * GetDrawingScale() * 0.5f;
            bottom = -extent;
            top = extent;
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            if (strokes.Count == 0)
            {
                return;
            }

            float scale = GetDrawingScale();
            for (int i = 0; i < strokes.Count; i++)
            {
                Stroke stroke = strokes[i];
                Vector2 start = AnimatePoint(stroke.Start, stroke.Pivot, stroke.MotionSign);
                Vector2 end = AnimatePoint(stroke.End, stroke.Pivot, stroke.MotionSign);
                start = (start - drawingCenter) * scale;
                end = (end - drawingCenter) * scale;
                start.x *= facing;
                end.x *= facing;
                AddLine(vertexHelper, start, end, Mathf.Clamp(stroke.Width * scale, 2.2f, 5.5f));
            }
        }

        private float GetDrawingScale()
        {
            Rect area = rectTransform.rect;
            return Mathf.Min(area.width * 0.78f / drawingSize.x, area.height * 0.82f / drawingSize.y);
        }

        internal Texture2D BakeEndingPose(float phase, bool isWalking)
        {
            const int resolution = 128;
            var pixels = new Color32[resolution * resolution];
            float scale = GetDrawingScale() * (resolution / rectTransform.rect.height);
            walking = isWalking;
            walkPhase = phase;
            var center = Vector2.one * (resolution * .5f);
            Color32 ink = color;
            foreach (Stroke stroke in strokes)
            {
                Vector2 from = center + (AnimatePoint(stroke.Start, stroke.Pivot, stroke.MotionSign) - drawingCenter) * scale;
                Vector2 to = center + (AnimatePoint(stroke.End, stroke.Pivot, stroke.MotionSign) - drawingCenter) * scale;
                float radius = Mathf.Clamp(stroke.Width * scale * .5f, 1.45f, 4.25f);
                int xMin = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(from.x, to.x) - radius - 1));
                int xMax = Mathf.Min(resolution - 1, Mathf.CeilToInt(Mathf.Max(from.x, to.x) + radius + 1));
                int yMin = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(from.y, to.y) - radius - 1));
                int yMax = Mathf.Min(resolution - 1, Mathf.CeilToInt(Mathf.Max(from.y, to.y) + radius + 1));
                Vector2 axis = to - from;
                float lengthSquared = Mathf.Max(axis.sqrMagnitude, 0.0001f);
                for (int y = yMin; y <= yMax; y++)
                    for (int x = xMin; x <= xMax; x++)
                    {
                        Vector2 p = new Vector2(x + .5f, y + .5f) - from;
                        float distance = (p - axis * Mathf.Clamp01(Vector2.Dot(p, axis) / lengthSquared)).magnitude;
                        byte alpha = (byte)(255f * Mathf.Clamp01(radius + .5f - distance));
                        int index = y * resolution + x;
                        if (alpha > pixels[index].a) pixels[index] = new Color32(ink.r, ink.g, ink.b, alpha);
                    }
            }
            var texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false) { name = "Ending Character Pose" };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private Vector2 AnimatePoint(Vector2 point, Vector2 pivot, int motionSign)
        {
            if (!walking || motionSign == 0)
            {
                return point;
            }

            float angle = Mathf.Sin(walkPhase) * motionSign * 10f * Mathf.Deg2Rad;
            Vector2 offset = point - pivot;
            float sine = Mathf.Sin(angle);
            float cosine = Mathf.Cos(angle);
            return pivot + new Vector2(
                offset.x * cosine - offset.y * sine,
                offset.x * sine + offset.y * cosine);
        }

        private void AddLine(VertexHelper helper, Vector2 start, Vector2 end, float width)
        {
            Vector2 direction = end - start;
            if (direction.sqrMagnitude < 0.0001f)
            {
                return;
            }

            Vector2 normal = new Vector2(-direction.y, direction.x).normalized * width * 0.5f;
            int index = helper.currentVertCount;
            UIVertex vertex = UIVertex.simpleVert;
            vertex.color = color;
            vertex.position = start - normal;
            helper.AddVert(vertex);
            vertex.position = start + normal;
            helper.AddVert(vertex);
            vertex.position = end + normal;
            helper.AddVert(vertex);
            vertex.position = end - normal;
            helper.AddVert(vertex);
            helper.AddTriangle(index, index + 1, index + 2);
            helper.AddTriangle(index, index + 2, index + 3);
        }

        private static Dictionary<string, Vector2> FindPartPivots(
            List<PendingStroke> pending,
            Vector2 bodyCenter)
        {
            Dictionary<string, Vector2> pivots = new Dictionary<string, Vector2>();
            Dictionary<string, float> distances = new Dictionary<string, float>();
            for (int i = 0; i < pending.Count; i++)
            {
                PendingStroke stroke = pending[i];
                ConsiderPivot(stroke.Part, stroke.Start, bodyCenter, pivots, distances);
                ConsiderPivot(stroke.Part, stroke.End, bodyCenter, pivots, distances);
            }
            return pivots;
        }

        private static void ConsiderPivot(
            string part,
            Vector2 point,
            Vector2 bodyCenter,
            Dictionary<string, Vector2> pivots,
            Dictionary<string, float> distances)
        {
            float distance = (point - bodyCenter).sqrMagnitude;
            if (!distances.TryGetValue(part, out float best) || distance < best)
            {
                distances[part] = distance;
                pivots[part] = point;
            }
        }

        private static int GetMotionSign(string part)
        {
            bool limb = part.Contains("Arm")
                || part.Contains("Leg")
                || part.Contains("Wing")
                || part.Contains("Tail");
            if (!limb)
            {
                return 0;
            }

            int side = part.Contains("Left") ? 1 : part.Contains("Right") ? -1 : 1;
            if (part.Contains("Arm") || part.Contains("Wing"))
            {
                side *= -1;
            }
            return side;
        }
    }
}

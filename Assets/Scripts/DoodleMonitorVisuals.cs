using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DrawBody.Prototype
{
    internal static class DoodleMonitorVisuals
    {
        private const int WorldMonitorSortingOrder = 5;
        internal static readonly Color Cyan = new Color32(112, 238, 250, 255);
        internal static readonly Color Amber = new Color32(255, 224, 144, 255);
        internal static readonly Color Rose = new Color32(255, 142, 143, 255);
        private static readonly Color32 Screen = new Color32(10, 26, 38, 255);
        private static readonly Dictionary<int, Sprite> Casings = new Dictionary<int, Sprite>();

        internal static void Build(Transform parent, Vector2 size, int backOrder)
        {
            if (parent == null) return;
            KeepBehindPlayers(parent);

            Transform casing = parent.Find("Blue Pencil Monitor");
            if (casing == null)
            {
                casing = new GameObject("Blue Pencil Monitor").transform;
                casing.SetParent(parent, false);
                casing.localPosition = new Vector3(0f, 0f, 0.04f);
                casing.gameObject.AddComponent<SpriteRenderer>();
            }

            int aspect = Mathf.Clamp(Mathf.RoundToInt(size.x / Mathf.Max(0.1f, size.y) * 2f), 2, 32);
            if (!Casings.TryGetValue(aspect, out Sprite sprite) || sprite == null)
            {
                sprite = CreateCasing(aspect);
                Casings[aspect] = sprite;
            }

            SpriteRenderer renderer = casing.GetComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = backOrder;
            casing.localScale = new Vector3(size.x / sprite.bounds.size.x, size.y / sprite.bounds.size.y, 1f);

            DoodleMonitorTextReadability readability = parent.GetComponent<DoodleMonitorTextReadability>();
            if (readability == null) readability = parent.gameObject.AddComponent<DoodleMonitorTextReadability>();
            readability.Configure(size);
        }

        internal static Rect GetContentRect(Vector2 size)
        {
            int aspect = Mathf.Clamp(Mathf.RoundToInt(size.x / Mathf.Max(.1f, size.y) * 2f), 2, 32);
            float referenceWidth = 48f * aspect;
            // Match the generated glass inset (9/13px horizontally, 15/12px
            // vertically in the 96px reference) plus a small writing margin.
            return Rect.MinMaxRect(size.x * (-.5f + 10f / referenceWidth), size.y * (-.5f + 16f / 96f),
                size.x * (.5f - 14f / referenceWidth), size.y * (.5f - 13f / 96f));
        }

        private static Sprite CreateCasing(int aspect)
        {
            const int height = 384;
            int width = height * aspect / 2;
            float referenceWidth = 96f * aspect / 2f;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float px = x * (96f / height), py = y * (96f / height);
                    float caseEdge = Mathf.Min(Mathf.Min(px - 1, referenceWidth - px - 5), Mathf.Min(py - 5, 96 - py - 2));
                    float glassEdge = Mathf.Min(Mathf.Min(px - 9, referenceWidth - px - 13), Mathf.Min(py - 15, 96 - py - 12));
                    Color32 color = default;
                    if (caseEdge < 0)
                    {
                        if (px >= 4 && px < referenceWidth && py < 96 - 5)
                            color = new Color32(43, 56, 62, 86);
                    }
                    else if (caseEdge < .5f)
                    {
                        color = new Color32(136, 175, 190, 255);
                    }
                    else if (caseEdge < 3)
                    {
                        color = new Color32(49, 86, 109, 255);
                    }
                    else if (glassEdge >= 0f && glassEdge < .5f)
                    {
                        color = new Color32(117, 157, 172, 255);
                    }
                    else if (glassEdge > 0)
                    {
                        color = new Vector2(px % 4 - 2f, py % 4 - 2f).sqrMagnitude < .08f
                            ? new Color32(20, 39, 51, 255) : Screen;
                    }
                    else
                    {
                        int grain = (x * 17 ^ y * 31 ^ (x * y)) & 7;
                        bool hatch = (px + py * 2) % 13 < .45f
                            || (py + px * 2) % 13 < .35f && (px < 10 || px > referenceWidth - 14);
                        color = hatch
                            ? new Color32((byte)(70 + grain), (byte)(108 + grain), (byte)(133 + grain), 255)
                            : new Color32((byte)(24 + grain), (byte)(49 + grain), (byte)(68 + grain), 255);
                        float screwX = Mathf.Min(Mathf.Abs(px - 5), Mathf.Abs(px - (referenceWidth - 9)));
                        float screwY = Mathf.Min(Mathf.Abs(py - 9), Mathf.Abs(py - (96 - 7)));
                        if (screwX + screwY <= 2.2f && Mathf.Abs(screwX - screwY) < .4f)
                            color = new Color32(137, 174, 190, 255);
                    }
                    pixels[y * width + x] = color;
                }
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Blue Pencil Monitor Casing",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, width, height),
                new Vector2(0.5f, 0.5f), height, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static Sprite barDividers;

        internal static void AddHealthTrack(Transform parent, Vector2 center, Vector2 size, int order, int fillOrder)
        {
            StageEscortController.AddFilledRect(parent, "HP Track Rim", center, size, new Color32(77, 126, 139, 255), order);
            StageEscortController.AddFilledRect(parent, "HP Track", center, size - new Vector2(0f, 0.07f), Screen, order + 1);

            if (barDividers == null)
            {
                const int width = 192;
                var texture = new Texture2D(width, 1, TextureFormat.RGBA32, false)
                {
                    name = "Monitor HP Cell Dividers",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                var pixels = new Color32[width];
                for (int x = 7; x < width - 1; x += 8) pixels[x] = Screen;
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                barDividers = Sprite.Create(texture, new Rect(0, 0, width, 1),
                    new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect);
                barDividers.hideFlags = HideFlags.HideAndDontSave;
            }

            Transform cells = new GameObject("HP Cell Dividers").transform;
            cells.SetParent(parent, false);
            cells.localPosition = new Vector3(center.x, center.y, -0.09f);
            cells.localScale = new Vector3(size.x / barDividers.bounds.size.x, size.y - 0.08f, 1f);
            SpriteRenderer renderer = cells.gameObject.AddComponent<SpriteRenderer>();
            renderer.sprite = barDividers;
            renderer.sortingOrder = fillOrder + 1;
        }

        private static void KeepBehindPlayers(Transform parent)
        {
            if (parent.GetComponent<StageCameraMonitorBounds>() == null)
                parent.gameObject.AddComponent<StageCameraMonitorBounds>();
            SortingGroup group = parent.GetComponent<SortingGroup>();
            if (group == null) group = parent.gameObject.AddComponent<SortingGroup>();
            group.sortingOrder = WorldMonitorSortingOrder;
            group.sortAtRoot = true;
        }
    }

    [DisallowMultipleComponent]
    internal sealed class DoodleMonitorTextReadability : MonoBehaviour
    {
        private readonly List<MonitorLabel> labels = new List<MonitorLabel>();
        private Vector2 monitorSize;
        private bool refreshLabels;
        private bool refreshFonts = true;

        private void OnEnable()
        {
            LocalizationManager.LanguageChanged += HandleLanguageChanged;
            refreshFonts = true;
        }

        private void OnDisable() => LocalizationManager.LanguageChanged -= HandleLanguageChanged;
        private void HandleLanguageChanged() => refreshFonts = true;

        internal void Configure(Vector2 size)
        {
            monitorSize = size;
            refreshLabels = true;
        }

        private void OnTransformChildrenChanged()
        {
            refreshLabels = true;
        }

        private void LateUpdate()
        {
            if (refreshLabels)
            {
                RefreshLabels();
                refreshLabels = false;
            }

            for (int i = 0; i < labels.Count; i++)
            {
                if (refreshFonts) labels[i].RefreshFont();
                labels[i].Refresh(monitorSize);
            }
            refreshFonts = false;
        }

        private void RefreshLabels()
        {
            for (int i = labels.Count - 1; i >= 0; i--)
            {
                if (labels[i].Source != null && labels[i].Source.transform.IsChildOf(transform)) continue;
                labels[i].Dispose();
                labels.RemoveAt(i);
            }

            foreach (TextMesh text in GetComponentsInChildren<TextMesh>(true))
            {
                if (text.name == "Clock Shadow") continue;
                if (text.GetComponentInParent<DoodleMonitorTextReadability>() != this) continue;
                if (!labels.Exists(label => label.Source == text)) labels.Add(new MonitorLabel(text, transform));
            }
        }

        private void OnDestroy()
        {
            foreach (MonitorLabel label in labels) label.Dispose();
        }

        private sealed class MonitorLabel
        {
            private readonly MeshRenderer sourceRenderer;
            private readonly Transform monitor;
            private readonly Font authoredFont;
            private MeshRenderer ledRenderer;
            private Transform ledTransform;
            private Mesh mesh;
            private string lastValue;
            private string appliedValue;
            private string lastLanguage;
            private Color authoredColor;
            private Color lastColor;
            private Color lastLedTint;
            private float preferredSize;
            private float lastPreferredSize;
            private float lastSize;
            private Vector2 lastMonitorSize;
            private Vector3 lastPosition;
            private Vector3 lastScale;
            private Font lastFont;
            private FontStyle lastStyle;
            private int lastFontSize;
            private TextAnchor lastAnchor;
            private TextAlignment lastAlignment;
            private float lastLineSpacing;
            private bool isLed;
            private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

            internal TextMesh Source { get; }

            internal MonitorLabel(TextMesh source, Transform monitor)
            {
                Source = source;
                this.monitor = monitor;
                sourceRenderer = source.GetComponent<MeshRenderer>();
                authoredColor = lastColor = source.color;
                preferredSize = lastSize = source.characterSize;
                authoredFont = source.font;
                RefreshFont();
            }

            internal void RefreshFont()
            {
                if (Source == null) return;
                Font font = LocalizationManager.LoadCurrentFont(authoredFont);
                if (font == null || Source.font == font) return;
                Source.font = font;
                sourceRenderer.sharedMaterial = font.material;
            }

            internal void Refresh(Vector2 size)
            {
                if (Source == null) return;
                bool active = Source.gameObject.activeInHierarchy && sourceRenderer.enabled;
                if (ledRenderer != null)
                {
                    ledRenderer.enabled = active && isLed;
                    ledRenderer.sortingOrder = sourceRenderer.sortingOrder;
                    ledRenderer.sortingLayerID = sourceRenderer.sortingLayerID;
                }
                if (!active) return;

                if (Source.color != lastColor) authoredColor = Source.color;
                Color tint = GetTint(authoredColor);
                if (!Mathf.Approximately(Source.characterSize, lastSize)) preferredSize = Source.characterSize;

                string value = Source.text == appliedValue ? lastValue : Source.text;
                Vector3 position = Source.transform.parent == monitor
                    ? Source.transform.localPosition
                    : monitor.InverseTransformPoint(Source.transform.position);
                Vector3 scale = Source.transform.localScale;
                bool contentChanged = value != lastValue || Source.anchor != lastAnchor || Source.alignment != lastAlignment;
                if (contentChanged || !Mathf.Approximately(preferredSize, lastPreferredSize) || position != lastPosition
                    || size != lastMonitorSize || scale != lastScale || Source.font != lastFont || Source.fontSize != lastFontSize
                    || lastLanguage != LocalizationManager.CurrentLanguageCode
                    || Source.fontStyle != lastStyle || !Mathf.Approximately(Source.lineSpacing, lastLineSpacing))
                {
                    Rect content = DoodleMonitorVisuals.GetContentRect(size);
                    GetAvailableSpace(position, Source.anchor, content, out float availableWidth, out float availableHeight);
                    string displayValue = DoodleMonitorTextLayout.Prepare(Source, value, availableWidth, preferredSize);
                    bool displayChanged = displayValue != appliedValue || Source.anchor != lastAnchor || Source.alignment != lastAlignment;
                    isLed = CanUseLed(displayValue);

                    if (isLed)
                    {
                        EnsureLed();
                        if (displayChanged || mesh.vertexCount == 0) DoodleMonitorGlyphs.SetText(mesh, displayValue, Source.anchor, Source.alignment);
                        float cellSize = Mathf.Min(preferredSize * Mathf.Max(32, Source.fontSize) * 0.056f / 7f,
                            availableWidth / Mathf.Max(1f, mesh.bounds.size.x * Mathf.Abs(scale.x)),
                            availableHeight / Mathf.Max(1f, mesh.bounds.size.y * Mathf.Abs(scale.y)));
                        ledTransform.localScale = new Vector3(cellSize, cellSize, 1f);
                    }
                    else
                    {
                        Source.text = displayValue;
                        Vector2 measured = DoodleMonitorTextLayout.Measure(Source, displayValue, preferredSize);
                        float fit = Mathf.Min(1f,
                            availableWidth / Mathf.Max(0.01f, measured.x * Mathf.Abs(scale.x)),
                            availableHeight / Mathf.Max(0.01f, measured.y * Mathf.Abs(scale.y)));
                        Source.characterSize = preferredSize * fit * .98f;
                    }

                    lastSize = Source.characterSize;
                    lastPreferredSize = preferredSize;
                    lastValue = value;
                    appliedValue = displayValue;
                    Source.text = displayValue;
                    lastLanguage = LocalizationManager.CurrentLanguageCode;
                    lastAnchor = Source.anchor;
                    lastAlignment = Source.alignment;
                    lastPosition = position;
                    lastScale = scale;
                    lastFont = Source.font;
                    lastStyle = Source.fontStyle;
                    lastFontSize = Source.fontSize;
                    lastLineSpacing = Source.lineSpacing;
                    lastMonitorSize = size;
                    sourceRenderer.forceRenderingOff = isLed;
                    if (ledRenderer != null) ledRenderer.enabled = isLed;
                }

                // Controllers can restore their authored size/text every frame.
                // Reapply the cached layout without repeating shaping or wrapping.
                if (!Mathf.Approximately(Source.characterSize, lastSize)) Source.characterSize = lastSize;
                if (isLed)
                {
                    if (lastLedTint != tint)
                    {
                        DoodleMonitorGlyphs.SetColor(ledRenderer, properties, tint);
                        lastLedTint = tint;
                    }
                }
                else
                {
                    if (Source.text != appliedValue) Source.text = appliedValue;
                    if (Source.color != tint) Source.color = tint;
                }
                lastColor = Source.color;
            }

            private static bool CanUseLed(string value)
            {
                if (string.IsNullOrWhiteSpace(value)) return false;
                foreach (char character in value)
                    if (!DoodleMonitorGlyphs.Supports(character)) return false;
                return true;
            }

            private static void GetAvailableSpace(Vector3 position, TextAnchor anchor, Rect content, out float width, out float height)
            {
                int horizontal = (int)anchor % 3;
                width = horizontal == 0 ? content.xMax - position.x
                    : horizontal == 2 ? position.x - content.xMin
                    : 2f * Mathf.Min(position.x - content.xMin, content.xMax - position.x);
                int vertical = (int)anchor / 3;
                height = vertical == 0 ? position.y - content.yMin
                    : vertical == 2 ? content.yMax - position.y
                    : 2f * Mathf.Min(position.y - content.yMin, content.yMax - position.y);
                width = Mathf.Max(.12f, width);
                height = Mathf.Max(.12f, height);
            }

            private Color GetTint(Color color)
            {
                string name = Source.name;
                bool timer = name == "Clock Digits" || name == "Remaining Time" || name == "Timer" || name == "Time";
                Color tint;
                if (color.r > color.g * 1.25f && color.g < 0.35f) tint = DoodleMonitorVisuals.Rose;
                else if (timer || color.r > color.b * 1.25f) tint = DoodleMonitorVisuals.Amber;
                else tint = DoodleMonitorVisuals.Cyan;
                tint.a = color.a;
                return tint;
            }

            private void EnsureLed()
            {
                if (ledRenderer != null) return;
                ledTransform = new GameObject("LED Dot Text").transform;
                ledTransform.SetParent(Source.transform, false);
                ledTransform.localPosition = new Vector3(0f, 0f, -0.005f);
                mesh = new Mesh { name = "Monitor LED Text" };
                mesh.MarkDynamic();
                ledTransform.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                ledRenderer = ledTransform.gameObject.AddComponent<MeshRenderer>();
                ledRenderer.sharedMaterial = DoodleMonitorGlyphs.Material;
                ledRenderer.sortingLayerID = sourceRenderer.sortingLayerID;
                ledRenderer.sortingOrder = sourceRenderer.sortingOrder;
            }

            internal void Dispose()
            {
                if (sourceRenderer != null) sourceRenderer.forceRenderingOff = false;
                if (ledTransform != null)
                {
                    if (Application.isPlaying) Object.Destroy(ledTransform.gameObject);
                    else Object.DestroyImmediate(ledTransform.gameObject);
                }
                if (mesh != null)
                {
                    if (Application.isPlaying) Object.Destroy(mesh);
                    else Object.DestroyImmediate(mesh);
                }
            }
        }
    }
}

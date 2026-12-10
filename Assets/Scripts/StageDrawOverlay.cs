using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    [DefaultExecutionOrder(10000)]
    public sealed class StageDrawOverlay : MonoBehaviour
    {
        private static readonly string[] HistoryActions =
            { "ToolClearButton", "ToolUndoButton", "ToolMirrorButton", "FullResetButton" };
        private sealed class RectState
        {
            public RectTransform Rect;
            public Vector2 Min, Max, Pivot, Position, Size;
            public Vector3 Scale;
            public Quaternion Rotation;
            public void Restore()
            {
                if (Rect == null) return;
                Rect.anchorMin = Min; Rect.anchorMax = Max; Rect.pivot = Pivot;
                Rect.anchoredPosition = Position; Rect.sizeDelta = Size;
                Rect.localScale = Scale; Rect.localRotation = Rotation;
            }
        }
        private static readonly HashSet<StageDrawOverlay> sessions = new HashSet<StageDrawOverlay>();
        private readonly Dictionary<string, RectState> rects = new Dictionary<string, RectState>();
        private readonly Dictionary<GameObject, bool> hidden = new Dictionary<GameObject, bool>();
        private readonly Dictionary<Graphic, bool> surfaces = new Dictionary<Graphic, bool>();
        private DrawManager drawing;
        private RectTransform panel;
        private StageManager stage;
        private PlayerController2D player;
        private CanvasGroup group;
        private float savedAlpha;
        private bool savedInteractable, savedRaycasts;
        private StageDrawPreviewSync sync;
        private StageDrawCameraFocus cameraFocus;
        private bool opening;
        private bool running;
        private float progress;
        private float nextPreviewAt, nextSendAt;
        private string previousJson;
        private string lastSentJson;
        private float lastSentAt;
        private Bounds previewBounds;
        private string stageId;
        private Text brushHeaderLabel;

        public static bool BlocksMovement(PlayerController2D target)
        {
            foreach (StageDrawOverlay session in sessions)
                if (session != null && session.running && session.player == target) return true;
            return false;
        }

        public void Open(DrawManager manager, RectTransform root, StageManager owner)
        {
            if (running && opening) return;
            if (running) Finish();
            drawing = manager; panel = root; stage = owner; player = manager.EditingPlayer;
            if (player == null || panel == null) return;
            stageId = stage.CurrentStageId;
            sync = stage.GetComponent<StageDrawPreviewSync>();
            group = panel.GetComponent<CanvasGroup>();
            if (group == null) group = panel.gameObject.AddComponent<CanvasGroup>();
            savedAlpha = group.alpha; savedInteractable = group.interactable; savedRaycasts = group.blocksRaycasts;
            string[] names = { "DrawToolPanel", "DrawSpeciesPanel", "PartButtonBar", "DrawArea",
                "SpeciesAbilityCard", "PenToolButton", "EraserToolButton", "BrushSizeChip",
                "InkStatusCard", "HistoryCard", "DrawingPresetCard", "DecideButton", "CancelDrawButton",
                "ConnectionMessageText", "DrawStartPointHint", "DrawValidationBanner",
                "ToolClearButton", "ToolUndoButton", "ToolMirrorButton", "FullResetButton" };
            foreach (string name in names)
            {
                RectTransform rect = Find(root, name);
                if (rect == null) continue;
                rects[name] = new RectState { Rect = rect, Min = rect.anchorMin, Max = rect.anchorMax,
                    Pivot = rect.pivot, Position = rect.anchoredPosition, Size = rect.sizeDelta,
                    Scale = rect.localScale, Rotation = rect.localRotation };
            }
            string[] hide = { "DrawScrapbookFrame", "DrawBackdrop", "DrawCornerDoodles", "DrawTitle",
                "DrawTitleGraphic", "DrawTitlePaintStroke", "PreviewArea", "PreviewTitle", "PreviewTitlePaper", "DrawHelp" };
            foreach (string name in hide)
            {
                RectTransform rect = Find(root, name);
                if (rect != null) hidden[rect.gameObject] = rect.gameObject.activeSelf;
            }
            foreach (Graphic graphic in root.GetComponents<Graphic>()) surfaces[graphic] = graphic.enabled;
            Camera camera = ResolveCamera(player);
            if (camera != null)
            {
                cameraFocus = camera.GetComponent<StageDrawCameraFocus>();
                if (cameraFocus == null) cameraFocus = camera.gameObject.AddComponent<StageDrawCameraFocus>();
                cameraFocus.Focus(player);
            }
            previewBounds = new Bounds(player.transform.position, new Vector3(2f, 3f, 0f));
            progress = 0f; opening = true; running = true;
            nextPreviewAt = nextSendAt = 0f; previousJson = lastSentJson = null;
            sessions.Add(this);
            if(!SketchbookUiPilot.Available(SketchbookUiPilot.Screen.Drawing)||panel.rect.height>=420)
            {PrepareTool("PenToolButton", "pen");PrepareTool("EraserToolButton", "eraser");}
            RectTransform brushHeader = Find(panel, "BrushSectionHeader");
            brushHeaderLabel = brushHeader != null ? brushHeader.GetComponent<Text>() : null;
            Layout();
            GameSfx.Play(SfxId.DrawZoomIn);
        }

        public bool Close()
        {
            if (!running) return false;
            if (opening)
            {
                opening = false;
                sync?.EndLocal(player);
                cameraFocus?.Release();
                GameSfx.Play(SfxId.DrawZoomOut);
            }
            return true;
        }

        private static Camera ResolveCamera(PlayerController2D target)
        {
            foreach (Camera camera in Camera.allCameras)
            {
                if (camera.GetComponent<CameraFollow2D>()?.Target == target.transform) return camera;
            }
            return Camera.main;
        }

        private void LateUpdate()
        {
            if (!running) return;
            if (panel == null || player == null || !player.gameObject.activeInHierarchy
                || stage == null || stage.IsTitleMode || stage.CurrentStageId != stageId)
            { Finish(); return; }
            if (opening && !drawing.IsActive) Close();
            progress = Mathf.MoveTowards(progress, opening ? 1f : 0f, Time.unscaledDeltaTime / 0.32f);
            if (!opening && progress <= 0f) { Finish(); return; }
            Layout();
            if (opening && Time.unscaledTime >= nextPreviewAt)
            {
                nextPreviewAt = Time.unscaledTime + 0.08f;
                StageDrawPreviewSync.Frame frame = StageDrawPreviewSync.Capture(drawing);
                string json = JsonUtility.ToJson(frame);
                bool changed = previousJson != json;
                if (changed && sync != null) previewBounds = sync.ShowLocal(player, frame);
                if (Time.unscaledTime >= nextSendAt && (json != lastSentJson || Time.unscaledTime - lastSentAt >= .8f))
                {
                    sync?.Publish(player, frame);
                    nextSendAt = Time.unscaledTime + .18f;
                    lastSentAt = Time.unscaledTime;
                    lastSentJson = json;
                }
                previousJson = json;
            }
            if (opening && cameraFocus != null) cameraFocus.SetBounds(previewBounds);
        }

        private void Layout()
        {
            // The pilot owns presentation geometry; keep the established fade,
            // movement lock, live preview and network synchronization above.
            if(SketchbookUiPilot.Available(SketchbookUiPilot.Screen.Drawing)
                &&panel.GetComponent<SketchbookUiPilot>()!=null&&panel.rect.height<420)
            {
                group.alpha=Mathf.SmoothStep(0f,1f,progress);
                group.interactable=opening&&progress>=.95f;
                group.blocksRaycasts=drawing.PointerInputEnabled;
                return;
            }
            // Validation/preset UI can ask the normal polisher to reflow the
            // controls. Reassert the in-stage tool label geometry afterwards.
            PrepareTool("PenToolButton", "pen");
            PrepareTool("EraserToolButton", "eraser");
            Localize(brushHeaderLabel, "draw_pen_size");
            foreach (GameObject obj in hidden.Keys) if (obj != null) obj.SetActive(false);
            foreach (Graphic graphic in surfaces.Keys) if (graphic != null) graphic.enabled = false;
            float eased = Mathf.SmoothStep(0f, 1f, progress);
            group.alpha = eased;
            group.interactable = opening && progress >= 0.95f;
            group.blocksRaycasts = drawing.PointerInputEnabled;
            RectTransform toolPanel = Get("DrawToolPanel");
            if (toolPanel != null)
            {
                toolPanel.anchorMin = Vector2.zero; toolPanel.anchorMax = Vector2.one;
                toolPanel.pivot = Vector2.one * 0.5f; toolPanel.anchoredPosition = Vector2.zero;
                toolPanel.sizeDelta = Vector2.zero; toolPanel.localScale = Vector3.one;
            }
            float scale = Mathf.Min(panel.rect.width / 1280f, panel.rect.height / 720f);
            scale = Mathf.Max(0.2f, scale);
            RectTransform warning = Get("DrawValidationBanner");
            bool warningVisible = warning != null && warning.gameObject.activeSelf;
            Place("PartButtonBar", .53f, warningVisible ? .88f : .93f, 900f, 70f, scale, eased);
            Place("DrawValidationBanner", .5f, .965f, 960f, 38f, scale, eased);
            Place("DrawSpeciesPanel", .031f, .53f, 72f, 330f, scale, eased);
            Place("PenToolButton", .135f, .76f, 172f, 74f, scale, eased);
            Place("EraserToolButton", .135f, .61f, 172f, 74f, scale, eased);
            Place("BrushSizeChip", .15f, .43f, 270f, 130f, scale * .78f, eased);
            Place("HistoryCard", .15f, .205f, 172f, 171f, scale * 1.15f, eased);
            // Keep full-size actions in the live overlay; the title DRAW uses a
            // compact four-row footer in the same card.
            for (int i = 0; i < HistoryActions.Length; i++)
            {
                RectTransform action = Get(HistoryActions[i]);
                if (action == null) continue;
                action.anchorMin = action.anchorMax = Vector2.zero;action.pivot = Vector2.zero;
                action.anchoredPosition = new Vector2(7,130-i*41);action.sizeDelta = new Vector2(158,34);
            }
            Place("DrawArea", .37f, .52f, 300f, 300f, scale * 1.10f, eased);
            Place("SpeciesAbilityCard", .867f, .64f, 280f, 250f, scale, eased);
            Place("InkStatusCard", .867f, .335f, 292f, 130f, scale, eased);
            Place("DrawingPresetCard", .37f, .12f, 280f, 62f, scale, eased);
            Place("DecideButton", .72f, .105f, 190f, 68f, scale, eased);
            Place("CancelDrawButton", .90f, .105f, 170f, 68f, scale, eased);
            Place("DrawStartPointHint", .37f, .24f, 340f, 36f, scale, eased);
            Place("ConnectionMessageText", .50f, .035f, 760f, 28f, scale, eased);
        }

        private void Place(string name, float x, float y, float width, float height, float scale, float eased)
        {
            RectTransform rect = Get(name);
            if (rect == null) return;
            rect.anchorMin = rect.anchorMax = new Vector2(x, y);
            rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(width, height);
            Vector2 outward = new Vector2(x < .25f ? -42f : x > .75f ? 42f : 0f,
                y > .85f ? 38f : y < .2f ? -38f : 0f);
            rect.anchoredPosition = outward * (1f - eased) * scale;
            // Keep the drawing coordinates and validation messages stationary.
            // Only tool cards drift, without rotation or cumulative position error.
            if (name != "DrawArea" && name != "DrawStartPointHint"
                && name != "ConnectionMessageText" && name != "DrawValidationBanner")
            {
                int seed = 0;
                foreach (char character in name) seed = (seed * 31 + character) & 0x7fff;
                float phase = seed * .013f;
                float time = Time.unscaledTime;
                Vector2 drift = new Vector2(Mathf.Sin(time * .73f + phase) * .85f,
                    Mathf.Sin(time * 1.08f + phase * 1.7f) * 2.2f);
                rect.anchoredPosition += drift * scale * eased;
            }
            rect.localScale = Vector3.one * scale;
            rect.localRotation = Quaternion.identity;
        }
        private RectTransform Get(string name) => rects.TryGetValue(name, out RectState state) ? state.Rect : null;
        internal void RegisterValidationBanner(RectTransform rect)
        {
            if (running && rect != null) Remember("DrawValidationBanner", rect);
        }
        private void PrepareTool(string name, string key)
        {
            RectTransform tool = Get(name);
            if (tool == null) return;
            Text label = tool.Find("Label")?.GetComponent<Text>();
            RectTransform icon = Find(tool, "ScrapbookToolIcon");
            if (label != null)
            {
                Remember(name + "Label", label.rectTransform);
                label.rectTransform.anchorMin = new Vector2(.35f, 0f);
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = new Vector2(0f, 7f);
                label.rectTransform.offsetMax = new Vector2(-8f, -7f);
                label.fontSize = 21; label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 12; label.resizeTextMaxSize = 21;
                label.alignment = TextAnchor.MiddleCenter;
                Localize(label, key);
            }
            if (icon != null)
            {
                Remember(name + "Icon", icon);
                icon.anchorMin = icon.anchorMax = new Vector2(.20f, .5f);
                icon.anchoredPosition = Vector2.zero; icon.sizeDelta = Vector2.one * 35f;
            }
        }
        private void Remember(string name, RectTransform rect)
        {
            if (rects.ContainsKey(name)) return;
            rects[name] = new RectState { Rect = rect, Min = rect.anchorMin, Max = rect.anchorMax,
                Pivot = rect.pivot, Position = rect.anchoredPosition, Size = rect.sizeDelta,
                Scale = rect.localScale, Rotation = rect.localRotation };
        }
        private static void Localize(Text label, string key)
        {
            if (label == null) return;
            LocalizedText localized = label.GetComponent<LocalizedText>();
            bool created = localized == null;
            if (created) localized = label.gameObject.AddComponent<LocalizedText>();
            if (created || label.text != LocalizationManager.T(key)) localized.SetKey(key);
        }
        private static RectTransform Find(Transform parent, string name)
        {
            if (parent.name == name) return parent as RectTransform;
            foreach (Transform child in parent)
            {
                RectTransform match = Find(child, name);
                if (match != null) return match;
            }
            return null;
        }
        private void Finish()
        {
            if (!running) return;
            running = opening = false;
            sessions.Remove(this);
            sync?.EndLocal(player);
            cameraFocus?.ResetImmediately();
            foreach (RectState rect in rects.Values) rect.Restore();
            foreach (KeyValuePair<GameObject, bool> pair in hidden) if (pair.Key != null) pair.Key.SetActive(pair.Value);
            foreach (KeyValuePair<Graphic, bool> pair in surfaces) if (pair.Key != null) pair.Key.enabled = pair.Value;
            if (group != null)
            {
                group.alpha = savedAlpha; group.interactable = savedInteractable; group.blocksRaycasts = savedRaycasts;
            }
            if (panel != null && (drawing == null || !drawing.IsActive)) panel.gameObject.SetActive(false);
            rects.Clear(); hidden.Clear(); surfaces.Clear();
        }
        private void OnDisable() { Finish(); }
        private void OnDestroy() { Finish(); sessions.Remove(this); }
    }

    // Restore the normal camera before gameplay camera scripts run each frame;
    // apply the close-up after them. This avoids feeding DRAW zoom into split-screen
    // camera sizes, stage scrolling, or the next camera-follow interpolation.
    [DefaultExecutionOrder(11000)]
    public sealed class StageDrawCameraFocus : MonoBehaviour
    {
        private Camera cameraComponent;
        private PlayerController2D player;
        private Vector3 normalPosition;
        private float normalSize;
        private bool applied;
        private bool focusing;
        private float blend;
        private Bounds bounds;
        private Vector3 focusPosition;
        private float focusSize;
        private bool hasFocusPose;
        public void Focus(PlayerController2D target)
        {
            cameraComponent = GetComponent<Camera>(); player = target; focusing = true;
            bounds = new Bounds(target.transform.position, new Vector3(2f, 3f, 0f));
        }
        public void SetBounds(Bounds value) { bounds = value; }
        public void Release() { focusing = false; }
        private void Update() { Restore(); }
        private void LateUpdate()
        {
            if (cameraComponent == null || !cameraComponent.enabled) return;
            blend = Mathf.MoveTowards(blend, focusing && player != null ? 1f : 0f, Time.unscaledDeltaTime / .32f);
            if (blend <= 0f) return;
            normalPosition = transform.position; normalSize = cameraComponent.orthographicSize;
            float aspect = Mathf.Max(.2f, cameraComponent.aspect);
            float size = Mathf.Clamp(Mathf.Max(bounds.size.y / 1.04f,
                bounds.size.x / (2f * aspect * .23f)), 2f, 18f);
            Vector3 center = bounds.center;
            // Leave the stage character visible between the drawing sheet and stats.
            center.x -= (.62f - .5f) * 2f * size * aspect;
            center.y -= (.50f - .5f) * 2f * size;
            center.z = normalPosition.z;
            if (!hasFocusPose)
            { focusPosition = center; focusSize = size; hasFocusPose = true; }
            float follow = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
            focusPosition = Vector3.Lerp(focusPosition, center, follow);
            focusSize = Mathf.Lerp(focusSize, size, follow);
            float eased = Mathf.SmoothStep(0f, 1f, blend);
            transform.position = Vector3.Lerp(normalPosition, focusPosition, eased);
            cameraComponent.orthographicSize = Mathf.Lerp(normalSize, focusSize, eased);
            applied = true;
        }
        private void Restore()
        {
            if (!applied || cameraComponent == null) return;
            transform.position = normalPosition; cameraComponent.orthographicSize = normalSize; applied = false;
        }
        public void ResetImmediately() { Restore(); focusing = false; blend = 0f; player = null; hasFocusPose = false; }
        private void OnDisable() { ResetImmediately(); }
    }
}

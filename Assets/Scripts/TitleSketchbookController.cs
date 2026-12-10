using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DrawBody.Prototype
{
    [DefaultExecutionOrder(2000)]
    public sealed class TitleSketchbookController : MonoBehaviour
    {
        public static TitleSketchbookController Active { get; private set; }
        public bool MenuFocused { get; private set; }
        public static bool OwnsTitleInput => Active != null && Active.stage != null
            && Active.stage.IsTitleMode && !Active.stage.IsDrawingMode
            && (Active.ui == null || !Active.ui.IsTitleSubmenuShowing);
        public bool BlocksPlay => MenuFocused || ui != null && ui.IsTitleExitConfirmationShowing;
        public bool PrimaryUsesController
        {
            get
            {
                var b = PrimaryBinding;
                return b != null && (b.Kind == LocalPlayerInputBinding.DeviceKind.Gamepad
                    || b.Kind == LocalPlayerInputBinding.DeviceKind.LegacyJoystick || b.HasUsableGamepad);
            }
        }
        private LocalPlayerInputBinding PrimaryBinding => stage != null && stage.LocalPlayers.Count > 0
            ? stage.LocalPlayers[0].InputBinding : null;
        private RectTransform panel, content;
        private StageManager stage;
        private UIManager ui;
        private readonly List<Button> buttons = new List<Button>();
        private Text hint;
        private Vector2 lastSize;
        private int selected, lastRosterHash = int.MinValue;
        private float nextMove, joinLockUntil;
        private bool modalLastFrame, cameraApplied;
        private Camera cameraView;
        private Vector3 priorCameraPosition;
        private float priorCameraSize;
        private RectTransform roster;
        private Vector2 rosterAnchorMin, rosterAnchorMax, rosterPivot, rosterPosition, rosterSize;
        private Color rosterColor;
        private Quaternion rosterRotation;
        private bool rosterOutline;
        private string hintKey;
        private Material paperMaterial;
        private float priorPencilStrength;
        private bool paperApplied;
        private bool layoutNeeded;

        public static void Ensure(RectTransform titlePanel)
        {
            var owner = titlePanel.GetComponent<TitleSketchbookController>();
            if (owner == null) owner = titlePanel.gameObject.AddComponent<TitleSketchbookController>();
            owner.RefreshLayout();
        }
        private void Awake()
        {
            panel = GetComponent<RectTransform>();
            stage = FindFirstObjectByType<StageManager>();
            ui = FindFirstObjectByType<UIManager>();
        }
        private void OnEnable()
        {
            Active = this; MenuFocused = false; lastRosterHash = int.MinValue; layoutNeeded = true;
            LocalizationManager.LanguageChanged += LanguageChanged;
        }
        private void OnDisable()
        {
            LocalizationManager.LanguageChanged -= LanguageChanged;
            if (Active == this) Active = null;
            MenuFocused = false; if (stage != null) stage.SetTitleTextInputActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
            RestoreRoster();
            if (paperApplied && paperMaterial != null) paperMaterial.SetFloat("_PencilStrength", priorPencilStrength);
            paperApplied = false;
            if (cameraApplied && cameraView != null
                && (stage == null || stage.CurrentStageId == "title"))
            {
                cameraView.transform.position = priorCameraPosition;
                cameraView.orthographicSize = priorCameraSize;
            }
            cameraApplied = false;
        }
        private void LanguageChanged() { RefreshLayout(); hintKey = null; }

        public void RefreshLayout()
        {
            if (panel == null) panel = GetComponent<RectTransform>();
            if (panel == null) return;
            Hide("TitleBackdrop"); Hide("TitleScrapbookDecorations"); Hide("TitleLogoMount");
            Hide("TitleTagline"); Hide("TitleTaglineMarkerHighlight");
            foreach (Transform t in panel.GetComponentsInChildren<Transform>(true))
                if (t.name == "TitleDebugClearButton" || t.name == "TitleDebugButton" || t.name == "TrailerDebugOverlay")
                    t.gameObject.SetActive(false);

            RectTransform paper = EnsureRect("SketchbookLeftPaper", panel, true);
            paper.anchorMin = Vector2.zero; paper.anchorMax = new Vector2(.425f, 1f);
            paper.offsetMin = paper.offsetMax = Vector2.zero;
            Image paperImage = paper.GetComponent<Image>();
            paperImage.color = new Color32(251, 248, 237, 255); paperImage.raycastTarget = false;
            paper.SetAsFirstSibling();
            // Rules are straight notebook layout, not an imitation of hand-drawn line art.
            float paperOrtho = Mathf.Max(6.5f, 14.25f / Mathf.Max(1f, Camera.main != null ? Camera.main.aspect : 16f / 9f));
            float ruleOffset = 0;
            Color ruleColor = new Color(.48f,.64f,.64f,.12f);
            float ruleWidth = .65f;
            foreach (LineRenderer line in FindObjectsByType<LineRenderer>(FindObjectsSortMode.None))
                if (line.name.StartsWith("Notebook Rule") && line.positionCount >= 2)
                {
                    Vector3 point = line.useWorldSpace ? line.GetPosition(0) : line.transform.TransformPoint(line.GetPosition(0));
                    ruleOffset = Mathf.Repeat(point.y, .6f); ruleColor = line.startColor;
                    ruleWidth = line.startWidth * panel.rect.height / (paperOrtho * 2f);
                    break;
                }
            for (int i = 0; i < 34; i++)
            {
                var rule = EnsureRect("Rule " + i, paper, true);
                rule.anchorMin = new Vector2(0f, .5f + (-10.2f + i * .6f + ruleOffset) / (paperOrtho * 2f));
                rule.anchorMax = new Vector2(1f, .5f + (-10.2f + i * .6f + ruleOffset) / (paperOrtho * 2f));
                rule.sizeDelta = new Vector2(0f, ruleWidth); rule.anchoredPosition = Vector2.zero;
                rule.GetComponent<Image>().color = ruleColor;
                rule.GetComponent<Image>().raycastTarget = false;
            }
            Hide("SketchbookPageEdges");
            RectTransform binding = EnsureRect("SketchbookBinding", panel, true);
            binding.anchorMin = binding.anchorMax = new Vector2(0, 1); binding.pivot = new Vector2(0, 1);
            binding.anchoredPosition = new Vector2(20, -5); binding.sizeDelta = new Vector2(350, 50);
            binding.GetComponent<Image>().enabled = false;
            for (int i = 0; i < 7; i++)
            {
                RectTransform ring = EnsureRect("Loop " + i, binding, true);
                ring.anchorMin = ring.anchorMax = new Vector2(0,1); ring.pivot = new Vector2(.5f,1);
                ring.anchoredPosition = new Vector2(20 + i * 50, 0); ring.sizeDelta = new Vector2(20,48);
                ring.GetComponent<Image>().sprite = TitleSketchbookAssets.Binding;
                ring.GetComponent<Image>().preserveAspect = true; ring.GetComponent<Image>().raycastTarget = false;
            }
            RectTransform pencil = EnsureRect("SketchbookCornerPencil", panel, true);
            pencil.anchorMin = pencil.anchorMax = new Vector2(1,1); pencil.pivot = Vector2.one * .5f;
            pencil.anchoredPosition = new Vector2(-20,-25); pencil.sizeDelta = new Vector2(125,125);
            pencil.GetComponent<Image>().sprite = Resources.Load<Sprite>("StageDecorations/CrayonSet/pencil");
            pencil.GetComponent<Image>().preserveAspect = true; pencil.GetComponent<Image>().raycastTarget = false;
            pencil.GetComponent<Image>().color = new Color(1,1,1,.8f);
            content = EnsureRect("SketchbookMenuContent", panel, false);
            content.anchorMin = content.anchorMax = new Vector2(.2075f, .5f);
            content.anchoredPosition = Vector2.zero; content.sizeDelta = new Vector2(760, 1080);
            float scale = Mathf.Min(panel.rect.height / 1080f, panel.rect.width * .415f / 780f);
            content.localScale = Vector3.one * Mathf.Max(.1f, scale);
            content.SetAsLastSibling();
            RectTransform menu = Find(panel, "TitleMenuBar");
            if (menu != null)
            {
                menu.SetParent(content, false); Stretch(menu);
                var background = menu.GetComponent<Image>(); if (background != null) background.enabled = false;
                foreach (Shadow effect in menu.GetComponents<Shadow>()) effect.enabled = false;
                foreach (Transform t in menu)
                    if (t.GetComponent<Button>() == null) t.gameObject.SetActive(false);
            }
            RectTransform logo = Find(panel, "TitleNicoDrowLogo");
            if (logo != null)
            {
                logo.SetParent(content, false);
                Place(logo, 54, -88, 652, 346);
                Image image = logo.GetComponent<Image>();
                image.sprite = TitleSketchbookAssets.Logo(image.sprite);
                image.preserveAspect = true; image.color = Color.white; image.raycastTarget = false;
                logo.localScale = Vector3.one; logo.localRotation = Quaternion.identity;
            }
            Hide("SketchbookTagline");
            buttons.Clear();
            ConfigureButton("TitleSingleButton", "title_menu_local", 1, new Color(.79f, .94f, .73f), 68, -496, 624, 99, 38);
            ConfigureButton("TitleMultiButton", "title_menu_online", 5, new Color(.73f, .89f, 1f), 68, -610, 624, 99, 38);
            ConfigureButton("TitleDrawButton", "title_menu_draw", 2, new Color(1f, .96f, .74f), 68, -724, 624, 99, 38);
            ConfigureButton("TitleOptionButton", "title_menu_settings", 3, new Color(.985f, .98f, .95f), 80, -858, 292, 72, 28);
            ConfigureButton("TitleExitButton", "title_menu_exit", 4, new Color(.985f, .98f, .95f), 392, -858, 292, 72, 28);
            hint = EnsureText("SketchbookPlayHint", panel, "title_play_keyboard", 16);
            hint.rectTransform.anchorMin = new Vector2(.455f, .065f);
            hint.rectTransform.anchorMax = new Vector2(.965f, .065f);
            hint.rectTransform.pivot = new Vector2(.5f, .5f);
            hint.rectTransform.anchoredPosition = Vector2.zero; hint.rectTransform.sizeDelta = new Vector2(0, 48);
            hint.color = new Color(.23f, .3f, .29f, .9f);
            TitleSketchbookAmbient.Ensure(panel);
            lastSize = panel.rect.size; hintKey = null;
        }
        private void ConfigureButton(string name, string key, int icon, Color tint, float x, float y, float width, float height, int fontSize)
        {
            RectTransform rect = Find(panel, name); if (rect == null) return;
            Place(rect, x, y, width, height); rect.localRotation = Quaternion.identity; rect.localScale = Vector3.one;
            var button = rect.GetComponent<Button>(); buttons.Add(button);
            StageCardHover oldHover = rect.GetComponent<StageCardHover>(); if (oldHover != null) oldHover.enabled = false;
            foreach (Transform t in rect)
                if (t.GetComponent<Text>() == null && t.name != "TitleButtonIcon") t.gameObject.SetActive(false);
            var feedback = rect.GetComponent<TitleMenuButtonFeedback>();
            if (feedback == null) feedback = rect.gameObject.AddComponent<TitleMenuButtonFeedback>();
            feedback.Configure(tint);
            Text text = rect.GetComponentInChildren<Text>(true);
            if (text != null)
            {
                text.gameObject.SetActive(true);
                var localized = text.GetComponent<LocalizedText>(); if (localized != null) localized.SetKey(key);
                else text.text = LocalizationManager.T(key);
                text.font = LocalizationManager.LoadCurrentFont(DoodleRuntimeAssets.HandwrittenFont);
                text.fontSize = fontSize; text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 19; text.resizeTextMaxSize = fontSize;
                text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
                text.fontStyle = FontStyle.Bold; text.alignment = TextAnchor.MiddleCenter;
                text.color = new Color(.12f, .17f, .16f); text.raycastTarget = false;
                Stretch(text.rectTransform); text.rectTransform.offsetMin = new Vector2(height * .92f, 10);
                text.rectTransform.offsetMax = new Vector2(-20, -10);
                LocalizedUiTextPresenter.Bind(text);
            }
            RectTransform imageRect = EnsureRect("TitleButtonIcon", rect, true);
            imageRect.anchorMin = imageRect.anchorMax = new Vector2(0, .5f); imageRect.pivot = Vector2.one * .5f;
            imageRect.anchoredPosition = new Vector2(height * .52f, 0); imageRect.sizeDelta = Vector2.one * height * .43f;
            Image image = imageRect.GetComponent<Image>();
            image.sprite = DoodleRuntimeAssets.GetTitleMenuIconSprite(icon); image.preserveAspect = true;
            image.color = new Color(.17f, .25f, .21f); image.raycastTarget = false;
        }
        private void Update()
        {
            if (!OwnsTitleInput) return;
            LocalPlayerInputBinding binding = PrimaryBinding;
            int rosterHash = stage.LocalPlayers.Count * 37 + (binding != null ? (int)binding.Kind * 71 + binding.GamepadDeviceId * 7 : 0);
            if (lastRosterHash != rosterHash)
            {
                lastRosterHash = rosterHash; joinLockUntil = Time.unscaledTime + .3f;
                if (buttons.Count > 2) buttons[2].interactable = stage.LocalPlayers.Count < 2;
                if (MenuFocused) SetMenuFocus(false);
            }
            bool modal = ui != null && ui.IsTitleExitConfirmationShowing;
            // Escape has no action on the plain title. Keep modal cancellation and
            // controller Start; keyboard-only users can enter menu focus with Enter.
            if(EscapePressed()){if(modal)ui.TryHandleTitleGamepadBack();return;}
            if (!modal && Time.unscaledTime >= joinLockUntil
                && (binding != null && binding.MenuPressed() || !MenuFocused && EnterPressed()))
            {
                if (modal) ui.TryHandleTitleGamepadBack();
                else SetMenuFocus(!MenuFocused);
                return;
            }
            if (modal && !modalLastFrame) { selected = 1; SelectCurrent(true); }
            modalLastFrame = modal;
            if (!MenuFocused && !modal) return;
            if (Time.unscaledTime < joinLockUntil) return;
            if (binding != null && binding.CancelPressed())
            {
                if (modal) ui.TryHandleTitleGamepadBack(); else SetMenuFocus(false);
                return;
            }
            List<Button> choices = GetChoices(modal);
            float axis = binding != null ? binding.ReadUiCursor(false).y + binding.ReadMenuDirection().y : 0f;
            int step = DownPressed() ? 1 : UpPressed() ? -1 : 0;
            if (Mathf.Abs(axis) > .5f && Time.unscaledTime >= nextMove) { step = axis < 0 ? 1 : -1; nextMove = Time.unscaledTime + .22f; }
            if (Mathf.Abs(axis) < .4f) nextMove = 0;
            if (step != 0 && choices.Count > 0)
            {
                selected = (selected + step + choices.Count) % choices.Count;
                for (int i = 0; i < choices.Count && !choices[selected].IsInteractable(); i++)
                    selected = (selected + step + choices.Count) % choices.Count;
                SelectCurrent(modal);
            }
            if ((EnterPressed() || binding != null && binding.ConfirmPressed()) && choices.Count > 0)
            {
                Button target = choices[Mathf.Clamp(selected, 0, choices.Count - 1)];
                if (target != null && target.IsInteractable()) target.onClick.Invoke();
            }
        }
        public void SetMenuFocus(bool focused)
        {
            MenuFocused = focused; selected = 0; stage?.SetTitleTextInputActive(focused);
            if (focused) SelectCurrent(false);
            else EventSystem.current?.SetSelectedGameObject(null);
        }
        private List<Button> GetChoices(bool modal)
        {
            if (!modal) return buttons;
            var list = new List<Button>();
            if (ui != null && ui.TitleExitDialog != null)
                foreach (Button button in ui.TitleExitDialog.GetComponentsInChildren<Button>())
                    if (button.isActiveAndEnabled) list.Add(button);
            return list;
        }
        private void SelectCurrent(bool modal)
        {
            var choices = GetChoices(modal);
            if (choices.Count > 0) EventSystem.current?.SetSelectedGameObject(choices[Mathf.Clamp(selected, 0, choices.Count - 1)].gameObject);
        }
        private void LateUpdate()
        {
            if (!OwnsTitleInput) return;
            if (layoutNeeded || panel.rect.size != lastSize) { RefreshLayout(); layoutNeeded = false; }
            string key = BlocksPlay ? "title_menu_keys" : PrimaryUsesController ? "title_play_controller" : "title_play_keyboard";
            if (hint != null && key != hintKey)
            {
                string value = LocalizationManager.T(key);
                if (PrimaryBinding != null && PrimaryBinding.UsesPlayStationGlyphs)
                    value = value.Replace(" A:", " ×:").Replace(" X:", " □:")
                        .Replace("/ A:", "/ ×:").Replace("/ B:", "/ ○:").Replace("START:", "OPTIONS:");
                hint.text = value; hintKey = key;
            }
            LayoutRoster();
            if (!paperApplied)
            {
                GameObject paperObject = GameObject.Find("Notebook Paper");
                SpriteRenderer renderer = paperObject != null ? paperObject.GetComponent<SpriteRenderer>() : null;
                paperMaterial = renderer != null ? renderer.sharedMaterial : null;
                if (paperMaterial != null && paperMaterial.HasProperty("_PencilStrength"))
                {
                    priorPencilStrength = paperMaterial.GetFloat("_PencilStrength");
                    paperMaterial.SetFloat("_PencilStrength", .08f); paperApplied = true;
                }
            }
            cameraView = Camera.main;
            if (cameraView != null)
            {
                if (!cameraApplied) { priorCameraPosition = cameraView.transform.position; priorCameraSize = cameraView.orthographicSize; cameraApplied = true; }
                float aspect = Mathf.Max(1f, cameraView.aspect);
                cameraView.orthographicSize = Mathf.Max(6.5f, 14.25f / aspect);
                float halfWidth = cameraView.orthographicSize * aspect;
                cameraView.transform.position = new Vector3(-.415f * halfWidth, 0, -10);
            }
        }
        private void LayoutRoster()
        {
            if (ui == null) return;
            if (roster == null)
            {
                roster = Find(ui.transform, "Local Join Status");
                if (roster == null) return;
                rosterAnchorMin = roster.anchorMin; rosterAnchorMax = roster.anchorMax; rosterPivot = roster.pivot;
                rosterPosition = roster.anchoredPosition; rosterSize = roster.sizeDelta; rosterRotation = roster.localRotation;
                rosterColor = roster.GetComponent<Image>().color; rosterOutline = roster.GetComponent<Outline>().enabled;
            }
            roster.anchorMin = roster.anchorMax = new Vector2(.47f, 1);
            roster.pivot = new Vector2(0, 1); roster.anchoredPosition = new Vector2(0, -48);
            roster.sizeDelta = new Vector2(304, 50); roster.localRotation = Quaternion.identity;
            roster.GetComponent<Image>().color = Color.clear; roster.GetComponent<Outline>().enabled = false;
            var heading = roster.Find("Local Heading"); if (heading != null) heading.gameObject.SetActive(false);
        }
        private void RestoreRoster()
        {
            if (roster == null) return;
            roster.anchorMin = rosterAnchorMin; roster.anchorMax = rosterAnchorMax; roster.pivot = rosterPivot;
            roster.anchoredPosition = rosterPosition; roster.sizeDelta = rosterSize; roster.localRotation = rosterRotation;
            roster.GetComponent<Image>().color = rosterColor; roster.GetComponent<Outline>().enabled = rosterOutline;
            var heading = roster.Find("Local Heading"); if (heading != null) heading.gameObject.SetActive(true);
            roster = null;
        }
        private void Hide(string name) { var t = Find(panel, name); if (t != null) t.gameObject.SetActive(false); }
        internal static RectTransform Find(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t as RectTransform;
            return null;
        }
        private static RectTransform EnsureRect(string name, Transform parent, bool image)
        {
            Transform found = parent.Find(name);
            if (found != null) return found as RectTransform;
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            if (image) go.AddComponent<Image>();
            return go.GetComponent<RectTransform>();
        }
        private static Text EnsureText(string name, Transform parent, string key, int size)
        {
            RectTransform rect = EnsureRect(name, parent, false);
            Text text = rect.GetComponent<Text>(); if (text == null) text = rect.gameObject.AddComponent<Text>();
            text.text = LocalizationManager.T(key); text.font = LocalizationManager.LoadCurrentFont(DoodleRuntimeAssets.HandwrittenFont);
            text.fontSize = size; text.alignment = TextAnchor.MiddleCenter; text.color = new Color(.17f, .22f, .2f);
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 11; text.resizeTextMaxSize = size;
            text.raycastTarget = false; LocalizedUiTextPresenter.Bind(text);
            return text;
        }
        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = Vector2.one * .5f;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        internal static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(w, h);
        }
        private static bool EscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null) return Keyboard.current.escapeKey.wasPressedThisFrame;
#endif
            return Input.GetKeyDown(KeyCode.Escape);
        }
        private static bool EnterPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null) return Keyboard.current.enterKey.wasPressedThisFrame;
#endif
            return Input.GetKeyDown(KeyCode.Return);
        }
        private static bool DownPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null) return Keyboard.current.downArrowKey.wasPressedThisFrame;
#endif
            return Input.GetKeyDown(KeyCode.DownArrow);
        }
        private static bool UpPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null) return Keyboard.current.upArrowKey.wasPressedThisFrame;
#endif
            return Input.GetKeyDown(KeyCode.UpArrow);
        }
    }
}

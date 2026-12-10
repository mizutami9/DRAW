using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed class DrawManager : MonoBehaviour
    {
        public const float IndividualInkLimit = 800f;
        public const float TeamInkBaseLimit = 800f;
        public const float TeamInkPerAdditionalPlayer = 400f;
        private const float TurtleGameplayCoordinateScale = 3f;
        private const float SlimeGameplayCoordinateScale = 5f;
        private const float ValidationAlarmDisplaySeconds = 3f;
        private const float StartPointHintDisplaySeconds = 2f;
        public const int BodyCoordinateVersion = 3;

        public enum BodyPart
        {
            Head,
            Torso,
            LeftArm,
            RightArm,
            LeftLeg,
            RightLeg,
            LeftFrontLeg,
            RightFrontLeg,
            LeftBackLeg,
            RightBackLeg,
            Tail,
            LeftWing,
            RightWing,
            TailFeather,
            SlimeBody
        }

        public enum Species
        {
            Human,
            Cat,
            Bird,
            Turtle,
            Slime
        }

        private enum ToolMode
        {
            Pen,
            Eraser
        }

        private enum UiSegmentStyle
        {
            Ink,
            GameplayPreview,
            EraserCursor
        }

        private sealed class PartDrawing
        {
            public readonly List<Vector2> Points = new List<Vector2>();
            public readonly List<float> StrokeWidths = new List<float>();
            public readonly List<GameObject> LineSegments = new List<GameObject>();
            public readonly List<GameObject> PreviewSegments = new List<GameObject>();
            public float UsedInk;
        }

        public sealed class DrawingState
        {
            public Species Species;
            public BodyPart Part;
            public readonly Dictionary<Species, bool> Mirrored = new Dictionary<Species, bool>();
            public readonly Dictionary<Species, Dictionary<BodyPart, List<Vector2>>> Points =
                new Dictionary<Species, Dictionary<BodyPart, List<Vector2>>>();
            public readonly Dictionary<Species, Dictionary<BodyPart, List<float>>> StrokeWidths =
                new Dictionary<Species, Dictionary<BodyPart, List<float>>>();
        }

        [SerializeField] private StageManager stageManager;
        private readonly Dictionary<Species, bool> mirroredSpecies = new Dictionary<Species, bool>();
        private DrawingState achievementDefaultDrawing;
        private Dictionary<Species, bool> editMirrorSnapshot;
        private DrawingState mirrorUndoState;
        private string mirrorUndoJson;
        public bool IsCharacterMirrored => mirroredSpecies.TryGetValue(currentSpecies, out bool mirrored) && mirrored;
        [SerializeField] private OnlineManager onlineManager;
        [SerializeField] private BodyBuilder bodyBuilder;
        [SerializeField] private PlayerAbilityController abilityController;
        [SerializeField] private GameObject drawPanel;
        [SerializeField] private RectTransform drawArea;
        [SerializeField] private RectTransform lineRoot;
        [SerializeField] private RectTransform previewRoot;
        [SerializeField] private Text inkText;
        [SerializeField] private Image inkGaugeFill;
        private Text personalInkValueText;
        private Text teamInkValueText;
        private Text personalInkLabelText;
        private Text teamInkLabelText;
        private Text teamInkBreakdownText;
        private Image teamInkGaugeFill;
        private Text abilityTitleText;
        private Text abilityEffectText;
        private Text abilityInkText;
        private Text abilityLowText;
        private Text abilityHighText;
        private Text abilityHintText;
        private Image abilityGaugeFill;
        private Image humanArmGaugeFill;
        private Text humanJumpGaugeLabel;
        private Text humanArmGaugeLabel;
        private Image abilityHeaderImage;
        [SerializeField] private Text partText;
        [SerializeField] private Text messageText;
        private Text startPointHintText;
        private GameObject validationBanner;
        private Text validationBannerText;
        private Button decideButton;
        [SerializeField] private Text abilityText;
        [SerializeField] private DrawFeedbackController feedback;
        [SerializeField] private float maxInk = IndividualInkLimit;
        [SerializeField] private float pixelsPerInk = 5f;
        [SerializeField] private float minPointDistance = 8f;
        public Rect DrawingCanvasBounds => drawArea != null ? drawArea.rect : new Rect(-150, -150, 300, 300);
        public const float DefaultBrushWidth = 6f;
        [SerializeField] private float lineWidth = DefaultBrushWidth;
        [SerializeField] private float eraserRadius = 18f;
        [SerializeField] private float previewScale = 0.7f;
        [SerializeField] private float previewLineWidth = 5f;
        [SerializeField] private float drawAreaSquareSize = 300f;
        [SerializeField] private float previewSquareSize = 300f;
        [SerializeField] private float startPointSnapRadius = 42f;

        private readonly Dictionary<BodyPart, PartDrawing> drawings = new Dictionary<BodyPart, PartDrawing>();
        private readonly Dictionary<Species, Dictionary<BodyPart, PartDrawing>> speciesDrawings = new Dictionary<Species, Dictionary<BodyPart, PartDrawing>>();
        private static readonly Vector2 StrokeBreak = new Vector2(float.NaN, float.NaN);
        private GameObject connectionMarker;
        private bool active;
        private bool drawingVisualsNeedRebuild;
        private bool drawing;
        private bool independentLocalSession;
        private PlayerController2D localSessionPlayer;
        private bool ownsDrawPanel;
        private float lastValidDrawPointTime;
        private bool initialized;
        private Species currentSpecies = Species.Human;
        private StageSpeciesMask allowedSpecies = StageSpeciesMask.All;
        private BodyPart currentPart = BodyPart.Torso;
        private bool previewDirty;
        private bool hasEditSnapshot;
        private Species snapshotSpecies;
        private BodyPart snapshotPart;
        private Dictionary<Species, Dictionary<BodyPart, List<Vector2>>> editSnapshot;
        private Dictionary<Species, Dictionary<BodyPart, List<float>>> editWidthSnapshot;
        private ToolMode toolMode = ToolMode.Pen;
        private readonly float[] brushSizes = { 3f, 5f, 6f, 8f, 10f };
        private int brushSizeIndex = 2;
        private GameObject previewHighlight;
        private float previewContentScale = 1f;
        private Vector2 previewContentOffset;
        [SerializeField] private Button penToolButton;
        [SerializeField] private Button eraserToolButton;
        private GameObject eraserCursor;
        private float eraserCursorRadius = -1f;
        private RectTransform gamepadCursor;
        private Vector2 gamepadCursorPosition;
        private bool gamepadCursorInitialized;
        private bool gamepadPointerActive;
        private Vector2 lastHardwarePointerPosition;
        [SerializeField] private float gamepadCursorSpeed = 360f;
        private readonly List<RaycastResult> gamepadUiRaycasts = new List<RaycastResult>(16);
        private PointerEventData gamepadPointerData;
        private readonly List<Vector2> clearedPartUndoPoints = new List<Vector2>();
        private readonly List<float> clearedPartUndoStrokeWidths = new List<float>();
        private Species clearedPartUndoSpecies;
        private BodyPart clearedPartUndoPart;
        private bool hasClearedPartUndo;
        private int onlineBodyRevision;
        private bool lastUniqueSpeciesConfirmAllowed = true;
        private float validationAlarmUntil;
        private float startPointHintUntil;
        private CanvasGroup pointerInputCanvasGroup;
        private readonly Dictionary<Graphic, bool> pointerGraphicRaycastDefaults =
            new Dictionary<Graphic, bool>();
        private float nextEraseAt;
        private float nextSharedInkRefreshAt;
        private Rect localViewport = new Rect(0f, 0f, 1f, 1f);
        private bool useWideLocalSplitLayout;
        private bool pointerInputEnabled = true;
        private StageDrawOverlay stageOverlay;
        internal bool PointerInputEnabled => pointerInputEnabled;

        public PlayerController2D EditingPlayer => independentLocalSession ? localSessionPlayer
            : stageManager != null ? stageManager.ActivePlayerController : null;
        public bool UsesStageOverlay => active && stageManager != null && !stageManager.IsTitleMode
            && (stageManager.IsDrawingMode || independentLocalSession);

        public event System.Action<BodyPart> CurrentPartChanged;
        public event System.Action<Species> CurrentSpeciesChanged;
        public event System.Action SpeciesAvailabilityChanged;
        public float UsedInk => GetTotalInk();
        public bool IsActive => active;
        internal bool IsEraserToolSelected => toolMode == ToolMode.Eraser;
        internal float SelectedBrushWidth => lineWidth;
        public bool UsesGamepadInput
        {
            get
            {
                LocalPlayerInputBinding binding = independentLocalSession && localSessionPlayer != null
                    ? localSessionPlayer.InputBinding
                    : stageManager != null && stageManager.ActivePlayerController != null
                        ? stageManager.ActivePlayerController.InputBinding
                        : null;
                return binding != null && binding.HasUsableGamepad;
            }
        }
        public BodyPart CurrentPart => currentPart;
        public Species CurrentSpecies => currentSpecies;
        public StageSpeciesMask AllowedSpecies => allowedSpecies;

        public static float CalculateTeamInkLimit(int playerCount)
        {
            int participants = Mathf.Clamp(playerCount, 1, 4);
            return TeamInkBaseLimit + (participants - 1) * TeamInkPerAdditionalPlayer;
        }

        public bool IsSpeciesAllowed(Species species)
        {
            return StageSpeciesRules.IsAllowed(allowedSpecies, species);
        }

        public bool CanConfirmCurrentSpecies()
        {
            return stageManager == null || stageManager.CanConfirmSpeciesForPlayer(
                independentLocalSession ? localSessionPlayer : stageManager.ActivePlayerController,
                currentSpecies);
        }

        public bool OwnsScreenPoint(Vector2 screenPoint)
        {
            RectTransform panel = drawPanel != null ? drawPanel.transform as RectTransform : null;
            if (panel == null) return false;
            Canvas canvas = drawPanel.GetComponentInParent<Canvas>();
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;
            return RectTransformUtility.RectangleContainsScreenPoint(panel, screenPoint, camera);
        }

        public void RefreshUniqueSpeciesAvailability()
        {
            lastUniqueSpeciesConfirmAllowed = CanConfirmCurrentSpecies();
            SpeciesAvailabilityChanged?.Invoke();
            RefreshConnectionMessage();
        }

        public void ShowSpeciesSwapPending()
        {
            SetMessage(LocalizationManager.T("draw_species_swap_pending"), true);
        }

        public void ShowSpeciesSwapResult(bool accepted)
        {
            SetMessage(LocalizationManager.T(accepted
                ? "draw_species_swap_accepted"
                : "draw_species_swap_rejected"),
                !accepted);
            GameSfx.Play(accepted ? SfxId.DrawConfirm : SfxId.UiToggleOff);
        }

        public void ShowSpeciesSwapUnavailable()
        {
            SetMessage(LocalizationManager.T("draw_species_swap_unavailable"), true);
            GameSfx.Play(SfxId.UiToggleOff);
        }

        public void ShowStageFitError()
        {
            SetMessage(LocalizationManager.T("msg_body_too_large_for_spawn"), true);
            GameSfx.Play(SfxId.DrawInkWarning);
        }

        public void ShowReadyRoomFitError()
        {
            SetMessage(LocalizationManager.T("msg_body_too_large_for_ready_room"), true);
            GameSfx.Play(SfxId.DrawInkWarning);
        }

        public void ShowDrawingSaveError()
        {
            SetMessage(LocalizationManager.T("draw_save_failed"), true);
            GameSfx.Play(SfxId.UiToggleOff);
        }

        public void SetAllowedSpecies(StageSpeciesMask availability)
        {
            StageSpeciesMask next = availability == StageSpeciesMask.None ? StageSpeciesMask.All : availability;
            if (allowedSpecies == next)
            {
                return;
            }

            allowedSpecies = next;
            SpeciesAvailabilityChanged?.Invoke();
            if (!IsSpeciesAllowed(currentSpecies))
            {
                SetSpecies(StageSpeciesRules.GetFirstAllowed(allowedSpecies));
            }
        }

        private void Awake()
        {
            maxInk = IndividualInkLimit;
            drawAreaSquareSize = 300f;
            previewSquareSize = 300f;
            EnsureInitialized();
            NormalizeDrawLayout();

            if (stageManager == null)
            {
                stageManager = FindFirstObjectByType<StageManager>();
            }

            if (onlineManager == null)
            {
                onlineManager = FindFirstObjectByType<OnlineManager>();
            }

            if (bodyBuilder == null)
            {
                bodyBuilder = FindFirstObjectByType<BodyBuilder>();
            }

            if (abilityController == null)
            {
                abilityController = FindFirstObjectByType<PlayerAbilityController>();
            }

            SetActive(false);
            RefreshInkText();
            SetPartSegmentVisibility();
        }

        private void NormalizeDrawLayout()
        {
            DrawScreenVisualPolisher polisher = drawPanel != null ? drawPanel.GetComponent<DrawScreenVisualPolisher>() : null;
            if (polisher == null && drawPanel != null)
            {
                polisher = drawPanel.AddComponent<DrawScreenVisualPolisher>();
            }

            if (drawArea != null)
            {
                drawArea.anchorMin = new Vector2(0.5f, 0.5f);
                drawArea.anchorMax = new Vector2(0.5f, 0.5f);
                drawArea.pivot = new Vector2(0.5f, 0.5f);
                drawArea.anchoredPosition = new Vector2(-230f, 0f);
                drawArea.sizeDelta = Vector2.one * drawAreaSquareSize;
                EnsureRectMask(drawArea.gameObject);
            }

            if (lineRoot != null)
            {
                lineRoot.anchorMin = Vector2.zero;
                lineRoot.anchorMax = Vector2.one;
                lineRoot.offsetMin = Vector2.zero;
                lineRoot.offsetMax = Vector2.zero;
            }

            if (previewRoot != null)
            {
                RectTransform previewArea = previewRoot.parent as RectTransform;
                if (previewArea != null)
                {
                    previewArea.anchorMin = new Vector2(0.5f, 0.5f);
                    previewArea.anchorMax = new Vector2(0.5f, 0.5f);
                    previewArea.pivot = new Vector2(0.5f, 0.5f);
                    previewArea.anchoredPosition = new Vector2(415f, 0f);
                    previewArea.sizeDelta = Vector2.one * previewSquareSize;
                    EnsureRectMask(previewArea.gameObject);
                    MovePreviewTitleOutside(previewArea);
                }

                previewRoot.anchoredPosition = new Vector2(0f, -8f);
                previewRoot.localScale = Vector3.one * 0.6f;
                previewRoot.sizeDelta = Vector2.one * (previewSquareSize - 34f);
            }

            RectTransform toolPanel = FindRect("DrawToolPanel");
            if (toolPanel != null)
            {
                toolPanel.anchorMin = new Vector2(0.5f, 0f);
                toolPanel.anchorMax = new Vector2(0.5f, 0f);
                toolPanel.pivot = new Vector2(0.5f, 0f);
                // Keep this in sync with DrawScreenVisualPolisher.RebuildToolLayout.
                // DrawManager can run after the visual polisher's Awake pass, so restoring
                // the legacy compact rectangle here would clip the roomier tool cards.
                toolPanel.anchoredPosition = new Vector2(-108f, 10f);
                toolPanel.sizeDelta = new Vector2(1044f, 146f);
            }

            if (inkText != null)
            {
                inkText.gameObject.SetActive(false);
            }

            if (messageText != null)
            {
                messageText.rectTransform.anchorMin = new Vector2(0.5f, 0f);
                messageText.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                messageText.rectTransform.pivot = new Vector2(0.5f, 0f);
                messageText.rectTransform.anchoredPosition = new Vector2(90f, 536f);
                messageText.rectTransform.sizeDelta = new Vector2(780f, 34f);
            }

            RectTransform speciesPanel = FindRect("DrawSpeciesPanel");
            if (speciesPanel != null)
            {
                speciesPanel.anchorMin = new Vector2(0f, 0f);
                speciesPanel.anchorMax = new Vector2(0f, 0f);
                speciesPanel.pivot = new Vector2(0f, 0f);
                speciesPanel.anchoredPosition = new Vector2(20f, 146f);
                speciesPanel.sizeDelta = new Vector2(72f, 330f);
                LayoutDrawSpeciesButtons(speciesPanel);
            }

            polisher?.Polish();
            EnsureStartPointHint();
            ApplyResponsiveWorkspaceLayout();
            ResolveInkUi();
        }

        private void ApplyResponsiveWorkspaceLayout()
        {
            SketchbookUiPilot.RefreshDrawing(drawPanel,this);
            RectTransform panelRect = drawPanel != null ? drawPanel.transform as RectTransform : null;
            if (panelRect == null)
            {
                return;
            }

            DrawScreenVisualPolisher polisher = drawPanel.GetComponent<DrawScreenVisualPolisher>();
            polisher?.ApplyViewportLayout(useWideLocalSplitLayout);
            if (useWideLocalSplitLayout)
            {
                LayoutWideSplitTransientUi(panelRect);
                ResolveInkUi();
                RefreshInkText();
                return;
            }

            // The canvas scales from its width. On wide Game views the usable UI height can
            // therefore be much shorter than 720, making the square workspaces overlap both
            // the part bar above and the tool dock below. Preserve drawing coordinates by
            // scaling the workspace transforms instead of changing their RectTransform sizes.
            const float topControlsDepth = 110f;
            // The refreshed tool dock reaches 158px from the lower canvas edge. Reserve
            // a little paper gap above it so short/wide windows never overlap the drawing
            // workspace or the character rail with localized tool labels.
            const float bottomControlsHeight = 174f;
            const float workspaceGap = 12f;
            float panelHeight = panelRect.rect.height;
            float availableHeight = panelHeight
                - topControlsDepth
                - bottomControlsHeight
                - workspaceGap * 2f;
            float workspaceScale = Mathf.Clamp(availableHeight / drawAreaSquareSize, 0.78f, 1.08f);
            float usableBottom = bottomControlsHeight + workspaceGap;
            float usableTop = panelHeight - topControlsDepth - workspaceGap;
            float workspaceCenterY = (usableBottom + usableTop) * 0.5f - panelHeight * 0.5f;

            if (drawArea != null)
            {
                drawArea.anchoredPosition = new Vector2(-230f, workspaceCenterY);
                drawArea.localScale = Vector3.one * workspaceScale;
            }

            LayoutStartPointHint(-230f, workspaceCenterY, drawAreaSquareSize * workspaceScale);

            if (previewRoot != null && previewRoot.parent is RectTransform previewArea)
            {
                previewArea.anchoredPosition = new Vector2(415f, workspaceCenterY);
                previewArea.localScale = Vector3.one * workspaceScale;
            }

            RectTransform speciesPanel = FindRect("DrawSpeciesPanel");
            if (speciesPanel != null)
            {
                speciesPanel.anchoredPosition = new Vector2(20f, usableBottom);
            }

            float workspaceLeft = -230f - drawAreaSquareSize * workspaceScale * 0.5f;
            float workspaceRight = 415f + previewSquareSize * workspaceScale * 0.5f;
            float headerCenterX = (workspaceLeft + workspaceRight) * 0.5f;
            float headerWidth = workspaceRight - workspaceLeft;

            RectTransform partBar = FindRect("PartButtonBar");
            if (partBar != null)
            {
                partBar.anchorMin = new Vector2(0.5f, 1f);
                partBar.anchorMax = new Vector2(0.5f, 1f);
                partBar.pivot = new Vector2(0.5f, 1f);
                partBar.anchoredPosition = new Vector2(headerCenterX, -24f);
                partBar.sizeDelta = new Vector2(headerWidth, 70f);
            }

            if (validationBanner != null)
            {
                RectTransform bannerRect = validationBanner.transform as RectTransform;
                if (bannerRect != null)
                {
                    bannerRect.anchoredPosition = new Vector2(headerCenterX, -4f);
                    bannerRect.sizeDelta = new Vector2(headerWidth, 42f);
                }
            }

            ResolveInkUi();
            RefreshInkText();

        }

        private void LayoutWideSplitTransientUi(RectTransform panelRect)
        {
            if (panelRect == null) return;
            if (messageText != null)
            {
                messageText.rectTransform.anchorMin = new Vector2(0.5f, 1f);
                messageText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                messageText.rectTransform.pivot = new Vector2(0.5f, 1f);
                messageText.rectTransform.anchoredPosition = new Vector2(0f, -4f);
                messageText.rectTransform.sizeDelta = new Vector2(
                    Mathf.Min(760f, panelRect.rect.width * 0.64f), 48f);
                messageText.alignment = TextAnchor.MiddleCenter;
                messageText.horizontalOverflow = HorizontalWrapMode.Wrap;
                messageText.verticalOverflow = VerticalWrapMode.Overflow;
                messageText.resizeTextForBestFit = true;
                messageText.resizeTextMinSize = 8;
                messageText.resizeTextMaxSize = 16;
            }
            if (validationBanner != null)
            {
                RectTransform banner = validationBanner.transform as RectTransform;
                if (banner != null)
                {
                    banner.anchorMin = new Vector2(0.5f, 1f);
                    banner.anchorMax = new Vector2(0.5f, 1f);
                    banner.pivot = new Vector2(0.5f, 1f);
                    banner.anchoredPosition = new Vector2(0f, -2f);
                    banner.sizeDelta = new Vector2(
                        Mathf.Min(820f, panelRect.rect.width * 0.68f), 58f);
                }
                if (validationBannerText != null)
                {
                    validationBannerText.horizontalOverflow = HorizontalWrapMode.Wrap;
                    validationBannerText.verticalOverflow = VerticalWrapMode.Overflow;
                    validationBannerText.resizeTextForBestFit = true;
                    validationBannerText.resizeTextMinSize = 10;
                    validationBannerText.resizeTextMaxSize = 17;
                    validationBannerText.alignment = TextAnchor.MiddleCenter;
                }
            }
            if (drawArea != null)
            {
                LayoutStartPointHint(
                    drawArea.anchoredPosition.x,
                    drawArea.anchoredPosition.y,
                    drawArea.rect.height * Mathf.Abs(drawArea.localScale.y));
            }
        }

        private static void EnsureRectMask(GameObject target)
        {
            if (target != null && target.GetComponent<RectMask2D>() == null)
            {
                target.AddComponent<RectMask2D>();
            }
        }

        private void ResolveInkUi()
        {
            RectTransform personalValue = FindRect("PersonalInkValue");
            RectTransform teamValue = FindRect("TeamInkValue");
            RectTransform personalLabel = FindRect("PersonalInkLabel");
            RectTransform teamLabel = FindRect("TeamInkLabel");
            RectTransform teamFill = FindRect("TeamInkGaugeFill");
            personalInkValueText = personalValue != null ? personalValue.GetComponent<Text>() : null;
            teamInkValueText = teamValue != null ? teamValue.GetComponent<Text>() : null;
            personalInkLabelText = personalLabel != null ? personalLabel.GetComponent<Text>() : null;
            teamInkLabelText = teamLabel != null ? teamLabel.GetComponent<Text>() : null;
            teamInkBreakdownText = FindRect("TeamInkBreakdown")?.GetComponent<Text>();
            teamInkGaugeFill = teamFill != null ? teamFill.GetComponent<Image>() : null;
            abilityTitleText = FindRect("AbilityTitleText")?.GetComponent<Text>();
            abilityEffectText = FindRect("AbilityEffectText")?.GetComponent<Text>();
            abilityInkText = FindRect("AbilityInkText")?.GetComponent<Text>();
            abilityLowText = FindRect("AbilityLowText")?.GetComponent<Text>();
            abilityHighText = FindRect("AbilityHighText")?.GetComponent<Text>();
            abilityHintText = FindRect("AbilityHintText")?.GetComponent<Text>();
            abilityGaugeFill = FindRect("AbilityGaugeFill")?.GetComponent<Image>();
            humanArmGaugeFill = FindRect("HumanArmGaugeFill")?.GetComponent<Image>();
            humanJumpGaugeLabel = FindRect("HumanJumpGaugeLabel")?.GetComponent<Text>();
            humanArmGaugeLabel = FindRect("HumanArmGaugeLabel")?.GetComponent<Text>();
            abilityHeaderImage = FindRect("AbilityHeaderBand")?.GetComponent<Image>();
        }

        private void MovePreviewTitleOutside(RectTransform previewArea)
        {
            RectTransform title = FindRect("PreviewTitle");
            if (title == null || drawPanel == null)
            {
                return;
            }

            title.SetParent(drawPanel.transform, false);
            title.anchorMin = new Vector2(0.5f, 0.5f);
            title.anchorMax = new Vector2(0.5f, 0.5f);
            title.pivot = new Vector2(0.5f, 0.5f);
            title.anchoredPosition = previewArea.anchoredPosition + new Vector2(0f, previewSquareSize * 0.5f + 11f);
            title.sizeDelta = new Vector2(previewSquareSize, 18f);
        }

        private void LayoutDrawSpeciesButtons(RectTransform speciesPanel)
        {
            Species[] species =
            {
                Species.Human,
                Species.Cat,
                Species.Bird,
                Species.Turtle,
                Species.Slime
            };

            for (int i = 0; i < species.Length; i++)
            {
                string prefix = species[i].ToString();
                RectTransform button = FindRect(prefix + "DrawSpeciesButton");
                if (button != null)
                {
                    button.SetParent(speciesPanel, false);
                    button.anchorMin = new Vector2(0.5f, 1f);
                    button.anchorMax = new Vector2(0.5f, 1f);
                    button.pivot = new Vector2(0.5f, 1f);
                    button.anchoredPosition = new Vector2(0f, -40f - i * 55f);
                    button.sizeDelta = new Vector2(50f, 50f);
                }

                HideChild(prefix + "DrawSpeciesLabel");
            }
        }

        private void HideChild(string name)
        {
            Transform child = FindDeep(drawPanel != null ? drawPanel.transform : transform, name);
            if (child != null)
            {
                child.gameObject.SetActive(false);
            }
        }

        private RectTransform FindRect(string name)
        {
            Transform child = FindDeep(drawPanel != null ? drawPanel.transform : transform, name);
            return child != null ? child as RectTransform : null;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null)
            {
                return null;
            }

            if (root.name == name)
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private void Start()
        {
            EnsureInitialized();
            RebuildAllVisuals();
            SetPartSegmentVisibility();
            RefreshInkText();
            ApplyDrawing();
        }

        private void OnEnable()
        {
            LocalizationManager.LanguageChanged += RefreshLocalizedText;
            // The draw screen may have been inactive while the language changed.
            RefreshLocalizedText();
            if (onlineManager != null)
            {
                onlineManager.BodyDataReceived += HandleInkBudgetChanged;
                onlineManager.StateChanged += HandleOnlineStateChanged;
            }
        }

        private void OnDisable()
        {
            LocalizationManager.LanguageChanged -= RefreshLocalizedText;
            if (onlineManager != null)
            {
                onlineManager.BodyDataReceived -= HandleInkBudgetChanged;
                onlineManager.StateChanged -= HandleOnlineStateChanged;
            }
        }

        private void OnDestroy()
        {
            if (ownsDrawPanel && drawPanel != null) Destroy(drawPanel);
        }

        private void HandleInkBudgetChanged(OnlineBodyData bodyData)
        {
            RefreshInkText();
            if (active) RefreshConnectionMessage();
        }

        private void HandleOnlineStateChanged(OnlineConnectionState state, OnlineLobbyInfo lobby, string message)
        {
            RefreshInkText();
            if (active) RefreshConnectionMessage();
        }

        private void Update()
        {
            if (!active)
            {
                return;
            }

            if (validationAlarmUntil > 0f && Time.unscaledTime >= validationAlarmUntil)
            {
                validationAlarmUntil = 0f;
                RefreshConnectionMessage();
            }

            if (independentLocalSession && Time.unscaledTime >= nextSharedInkRefreshAt)
            {
                nextSharedInkRefreshAt = Time.unscaledTime + 0.08f;
                RefreshInkText();
            }

            if (startPointHintUntil > 0f && Time.unscaledTime >= startPointHintUntil)
            {
                HideStartPointHint();
            }

            if (validationBanner != null && validationBanner.activeSelf)
            {
                validationBanner.transform.SetAsLastSibling();
            }

            bool canConfirmSpecies = CanConfirmCurrentSpecies();
            if (canConfirmSpecies != lastUniqueSpeciesConfirmAllowed)
            {
                lastUniqueSpeciesConfirmAllowed = canConfirmSpecies;
                RefreshConnectionMessage();
            }

            PlayerController2D inputPlayer = independentLocalSession
                ? localSessionPlayer
                : stageManager != null ? stageManager.ActivePlayerController : null;
            LocalPlayerInputBinding inputBinding = inputPlayer != null ? inputPlayer.InputBinding : null;
            RefreshGamepadPointerMode(inputBinding);

            bool usesKeyboard = inputBinding == null || inputBinding.UsesLegacyKeyboardMouse;
            if (usesKeyboard && Input.GetKeyDown(KeyCode.C))
            {
                ClearDrawing();
            }

            if (usesKeyboard && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
            {
                ConfirmDrawing();
            }

            UpdateEraserCursor();
            if (inputBinding == null || inputBinding.UsesLegacyKeyboardMouse)
            {
                HandleMouseInput();
            }
            HandleGamepadInput(inputBinding);
        }

        public void SetActive(bool value)
        {
            if(value&&stageManager!=null&&!stageManager.IsTitleMode)SketchbookUiPilot.PrepareForLegacyDrawing(drawPanel);
            active = value;
            drawing = false;
            gamepadCursorInitialized = false;
            gamepadPointerActive = value && HasAssignedDrawingGamepad(ResolveDrawingInputBinding());
            lastHardwarePointerPosition = ReadHardwarePointerPosition();
            lastUniqueSpeciesConfirmAllowed = CanConfirmCurrentSpecies();

            if (drawPanel != null)
            {
                bool animateClose = !value && stageOverlay != null && stageOverlay.Close();
                drawPanel.SetActive(value || animateClose);
            }

            feedback?.SetActive(value);
            UpdateToolButtons();
            UpdateEraserCursor();
            UpdateGamepadCursorVisibility();
            RefreshInkText();
            if (value)
            {
                // Anchors can retain the previous stage's full/split geometry
                // until the end of the frame. Rebuild from the actual viewport
                // before sizing the wide DRAW controls, otherwise P1 can keep
                // the one-player pen/eraser scale while P2 uses the split scale.
                Canvas.ForceUpdateCanvases();
                RectTransform panelRect = drawPanel != null
                    ? drawPanel.transform as RectTransform
                    : null;
                if (panelRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
                ApplyResponsiveWorkspaceLayout();
                bool refreshSpecies = drawingVisualsNeedRebuild;
                if (refreshSpecies) RebuildAllVisuals();
                CaptureEditSnapshot();
                RefreshConnectionMessage();
                SetPartSegmentVisibility();
                UpdateConnectionMarker();
                UpdatePreviewHighlight();
                if (refreshSpecies) CurrentSpeciesChanged?.Invoke(currentSpecies);
                CurrentPartChanged?.Invoke(currentPart);
                if (UsesStageOverlay)
                {
                    if (stageOverlay == null) stageOverlay = gameObject.AddComponent<StageDrawOverlay>();
                    stageOverlay.Open(this, drawPanel.GetComponent<RectTransform>(), stageManager);
                }
            }
            else
            {
                validationAlarmUntil = 0f;
                HideStartPointHint();
                UpdateConnectionMarker();
                SetMessage(string.Empty);
            }
        }

        public bool IsPanelVisible => drawPanel != null && drawPanel.activeInHierarchy;

        public void RestoreActivePanelVisibility()
        {
            if (!active || drawPanel == null || drawPanel.activeSelf) return;
            drawPanel.SetActive(true);
            feedback?.SetActive(true);
            UpdateGamepadCursorVisibility();
        }

        public void CancelEditing()
        {
            FinishStroke();
            RestoreEditSnapshot();
            ApplyDrawing();
        }

        public void ClearDrawing()
        {
            FinishStroke();
            PartDrawing current = drawings[currentPart];
            if (current.Points.Count == 0)
            {
                return;
            }

            clearedPartUndoPoints.Clear();
            clearedPartUndoPoints.AddRange(current.Points);
            clearedPartUndoStrokeWidths.Clear();
            clearedPartUndoStrokeWidths.AddRange(current.StrokeWidths);
            clearedPartUndoSpecies = currentSpecies;
            clearedPartUndoPart = currentPart;
            hasClearedPartUndo = true;
            current.Points.Clear();
            current.StrokeWidths.Clear();
            current.UsedInk = 0f;
            drawing = false;

            for (int i = 0; i < current.LineSegments.Count; i++)
            {
                DestroyUnityObject(current.LineSegments[i]);
            }

            for (int i = 0; i < current.PreviewSegments.Count; i++)
            {
                DestroyUnityObject(current.PreviewSegments[i]);
            }

            current.LineSegments.Clear();
            current.PreviewSegments.Clear();
            RebuildAllVisuals();
            SetPartSegmentVisibility();
            RefreshInkText();
            RefreshConnectionMessage();
            UpdateConnectionMarker();
            feedback?.ButtonPress();
        }

        public void ResetAllToDefault()
        {
            EnsureInitialized();
            FinishStroke();

            currentSpecies = StageSpeciesRules.GetFirstAllowed(allowedSpecies);
            currentPart = BodyPart.Torso;
            InitializeDrawings();
            UseSpeciesDrawings(currentSpecies);
            toolMode = ToolMode.Pen;
            hasClearedPartUndo = false;
            clearedPartUndoPoints.Clear();
            clearedPartUndoStrokeWidths.Clear();
            drawing = false;

            RebuildAllVisuals();
            SetPartSegmentVisibility();
            RefreshInkText();
            RefreshConnectionMessage();
            UpdateConnectionMarker();
            UpdatePreviewHighlight();
            UpdateToolButtons();
            CurrentSpeciesChanged?.Invoke(currentSpecies);
            CurrentPartChanged?.Invoke(currentPart);
            if (!UsesStageOverlay) CharacterDrawingPresetStore.SaveAuto(CreateState());
            feedback?.ButtonPress();
        }

        public void RefreshInkBudgetDisplay()
        {
            RefreshInkText();
        }

        private void CaptureEditSnapshot()
        {
            EnsureInitialized();
            FinishStroke();

            snapshotSpecies = currentSpecies;
            snapshotPart = currentPart;
            editMirrorSnapshot = new Dictionary<Species, bool>(mirroredSpecies);
            mirrorUndoState = null;
            editSnapshot = new Dictionary<Species, Dictionary<BodyPart, List<Vector2>>>();
            editWidthSnapshot = new Dictionary<Species, Dictionary<BodyPart, List<float>>>();

            foreach (KeyValuePair<Species, Dictionary<BodyPart, PartDrawing>> speciesPair in speciesDrawings)
            {
                Dictionary<BodyPart, List<Vector2>> partSnapshot = new Dictionary<BodyPart, List<Vector2>>();
                Dictionary<BodyPart, List<float>> widthSnapshot = new Dictionary<BodyPart, List<float>>();
                foreach (KeyValuePair<BodyPart, PartDrawing> partPair in speciesPair.Value)
                {
                    partSnapshot[partPair.Key] = new List<Vector2>(partPair.Value.Points);
                    widthSnapshot[partPair.Key] = new List<float>(partPair.Value.StrokeWidths);
                }

                editSnapshot[speciesPair.Key] = partSnapshot;
                editWidthSnapshot[speciesPair.Key] = widthSnapshot;
            }

            hasEditSnapshot = true;
        }

        private void RestoreEditSnapshot()
        {
            if (!hasEditSnapshot || editSnapshot == null)
            {
                return;
            }

            foreach (KeyValuePair<Species, Dictionary<BodyPart, List<Vector2>>> speciesPair in editSnapshot)
            {
                if (!speciesDrawings.TryGetValue(speciesPair.Key, out Dictionary<BodyPart, PartDrawing> targetSpecies))
                {
                    continue;
                }

                foreach (KeyValuePair<BodyPart, List<Vector2>> partPair in speciesPair.Value)
                {
                    if (!targetSpecies.TryGetValue(partPair.Key, out PartDrawing targetPart))
                    {
                        continue;
                    }

                    targetPart.Points.Clear();
                    targetPart.Points.AddRange(partPair.Value);
                    targetPart.StrokeWidths.Clear();
                    if (editWidthSnapshot != null
                        && editWidthSnapshot.TryGetValue(speciesPair.Key, out Dictionary<BodyPart, List<float>> speciesWidths)
                        && speciesWidths.TryGetValue(partPair.Key, out List<float> savedWidths))
                    {
                        targetPart.StrokeWidths.AddRange(savedWidths);
                    }
                    NormalizeStrokeWidths(targetPart, DefaultBrushWidth);
                    targetPart.UsedInk = CalculateInk(targetPart.Points);
                }
            }

            mirroredSpecies.Clear();
            if (editMirrorSnapshot != null)
                foreach (var pair in editMirrorSnapshot) mirroredSpecies[pair.Key] = pair.Value;
            mirrorUndoState = null;
            currentSpecies = IsSpeciesAllowed(snapshotSpecies)
                ? snapshotSpecies
                : StageSpeciesRules.GetFirstAllowed(allowedSpecies);
            UseSpeciesDrawings(currentSpecies);
            currentPart = IsPartActive(snapshotPart) ? snapshotPart : GetCurrentParts()[0];
            RebuildAllVisuals();
            SetPartSegmentVisibility();
            RefreshInkText();
            RefreshConnectionMessage();
            UpdateConnectionMarker();
            feedback?.ButtonPress();
            CurrentSpeciesChanged?.Invoke(currentSpecies);
            CurrentPartChanged?.Invoke(currentPart);
            hasEditSnapshot = false;
        }

        public void UndoLastStroke()
        {
            FinishStroke();
            if (mirrorUndoState != null)
            {
                DrawingState previous = mirrorUndoState;
                bool unchanged = mirrorUndoJson == ExportCurrentBodyJson();
                mirrorUndoState = null;
                if (unchanged) { LoadState(previous, false); feedback?.ButtonPress(); return; }
            }
            PartDrawing current = drawings[currentPart];
            if (hasClearedPartUndo
                && clearedPartUndoSpecies == currentSpecies
                && clearedPartUndoPart == currentPart)
            {
                current.Points.Clear();
                current.Points.AddRange(clearedPartUndoPoints);
                current.StrokeWidths.Clear();
                current.StrokeWidths.AddRange(clearedPartUndoStrokeWidths);
                current.UsedInk = CalculateInk(current.Points);
                clearedPartUndoPoints.Clear();
                clearedPartUndoStrokeWidths.Clear();
                hasClearedPartUndo = false;
                RebuildAllVisuals();
                SetPartSegmentVisibility();
                RefreshInkText();
                RefreshConnectionMessage();
                UpdateConnectionMarker();
                feedback?.ButtonPress();
                return;
            }

            if (current.Points.Count == 0)
            {
                return;
            }

            int removeStart = current.Points.Count - 1;
            while (removeStart > 0 && !IsBreakPoint(current.Points[removeStart - 1]))
            {
                removeStart--;
            }

            current.Points.RemoveRange(removeStart, current.Points.Count - removeStart);
            if (current.Points.Count > 0 && IsBreakPoint(current.Points[current.Points.Count - 1]))
            {
                current.Points.RemoveAt(current.Points.Count - 1);
            }
            if (current.StrokeWidths.Count > 0)
            {
                current.StrokeWidths.RemoveAt(current.StrokeWidths.Count - 1);
            }

            current.UsedInk = CalculateInk(current.Points);
            RebuildAllVisuals();
            SetPartSegmentVisibility();
            RefreshInkText();
            RefreshConnectionMessage();
            UpdateConnectionMarker();
        }

        public void MirrorCharacter()
        {
            EnsureInitialized();
            FinishStroke();
            mirrorUndoState = CreateState();
            // Undo this avatar only. Edits to another species made after this
            // flip must not be rolled back when the user returns to this one.
            foreach (Species species in System.Enum.GetValues(typeof(Species)))
                if (species != currentSpecies)
                {
                    mirrorUndoState.Points.Remove(species);
                    mirrorUndoState.StrokeWidths.Remove(species);
                    mirrorUndoState.Mirrored.Remove(species);
                }
            foreach (BodyPart part in GetCurrentParts())
            {
                List<Vector2> points = drawings[part].Points;
                for (int i = 0; i < points.Count; i++)
                    if (!IsBreakPoint(points[i])) points[i] = new Vector2(-points[i].x, points[i].y);
            }
            // Keep anatomical left/right labels and their animation pivots on
            // their new sides. Move brush widths with the corresponding strokes.
            SwapMirroredParts(BodyPart.LeftArm, BodyPart.RightArm);
            SwapMirroredParts(BodyPart.LeftLeg, BodyPart.RightLeg);
            SwapMirroredParts(BodyPart.LeftWing, BodyPart.RightWing);
            SwapMirroredParts(BodyPart.LeftFrontLeg, BodyPart.RightFrontLeg);
            SwapMirroredParts(BodyPart.LeftBackLeg, BodyPart.RightBackLeg);
            mirroredSpecies[currentSpecies] = !IsCharacterMirrored;
            hasClearedPartUndo = false;
            RebuildAllVisuals(); SetPartSegmentVisibility(); RefreshInkText();
            RefreshConnectionMessage(); UpdateConnectionMarker(); UpdatePreviewHighlight();
            mirrorUndoJson = ExportCurrentBodyJson();
            feedback?.ButtonPress();
            GameSfx.Play(SfxId.UiToggleOn);
        }

        private void SwapMirroredParts(BodyPart left, BodyPart right)
        {
            if (!IsPartActive(left) || !IsPartActive(right)) return;
            // Swap contents rather than PartDrawing instances: their existing
            // visual GameObjects belong to the named part and are rebuilt below.
            PartDrawing a = drawings[left], b = drawings[right];
            var points = new List<Vector2>(a.Points);var widths = new List<float>(a.StrokeWidths);
            a.Points.Clear();a.Points.AddRange(b.Points);a.StrokeWidths.Clear();a.StrokeWidths.AddRange(b.StrokeWidths);
            b.Points.Clear();b.Points.AddRange(points);b.StrokeWidths.Clear();b.StrokeWidths.AddRange(widths);
            a.UsedInk = CalculateInk(a.Points);b.UsedInk = CalculateInk(b.Points);
        }

        public void SetBrushSize(int index)
        {
            FinishStroke();
            brushSizeIndex = Mathf.Clamp(index, 0, brushSizes.Length - 1);
            lineWidth = brushSizes[brushSizeIndex];
            eraserRadius = Mathf.Max(8f, lineWidth * 3.2f);
            UpdateEraserCursor();
            feedback?.ButtonPress();
        }

        public void SetBrushSizePixels(float pixels)
        {
            FinishStroke();
            lineWidth = Mathf.Clamp(pixels, 1f, 30f);
            eraserRadius = Mathf.Max(8f, lineWidth * 3.2f);
            UpdateEraserCursor();
            feedback?.ButtonPress();
        }

        public void SetToolMode(int mode)
        {
            FinishStroke();
            toolMode = mode == 1 ? ToolMode.Eraser : ToolMode.Pen;
            UpdateToolButtons();
            UpdateEraserCursor();
            feedback?.ButtonPress();
        }

        public void SetToolButtons(Button penButton, Button eraserButton)
        {
            penToolButton = penButton;
            eraserToolButton = eraserButton;
            UpdateToolButtons();
        }

        public void SetCurrentPart(BodyPart part)
        {
            if (!IsPartActive(part))
            {
                return;
            }

            if (currentPart == part)
            {
                return;
            }

            FinishStroke();
            currentPart = part;
            RefreshInkText();
            RefreshConnectionMessage();
            SetPartSegmentVisibility();
            UpdateConnectionMarker();
            UpdatePreviewHighlight();
            GameSfx.Play(SfxId.DrawPartChange);
            CurrentPartChanged?.Invoke(currentPart);
        }

        public void SetSpecies(Species species)
        {
            if (!IsSpeciesAllowed(species))
            {
                SetMessage(LocalizationManager.Format(
                    "draw_species_locked",
                    LocalizationManager.T(StageSpeciesRules.GetSpeciesLocalizationKey(species))),
                    true);
                GameSfx.Play(SfxId.UiToggleOff);
                return;
            }

            if (currentSpecies == species)
            {
                return;
            }

            if (!active
                && stageManager != null
                && !stageManager.CanConfirmSpeciesForActivePlayer(species))
            {
                if (!stageManager.PromptSpeciesSwapRequest(species))
                {
                    SetMessage(LocalizationManager.T("draw_species_swap_unavailable"), true);
                    GameSfx.Play(SfxId.UiToggleOff);
                }
                return;
            }

            EnsureInitialized();
            bool targetExceedsInkBudget = !ValidateInkBudget(
                GetTotalInk(species),
                out string targetInkError);
            if (targetExceedsInkBudget && !active)
            {
                // An immediate gameplay switch must not publish an over-budget
                // stored body. Open DRAW so it can be reduced before confirmation.
                stageManager?.EnterDrawingMode();
                if (!active)
                {
                    GameSfx.Play(SfxId.DrawInkOver);
                    return;
                }
            }

            FinishStroke();
            currentSpecies = species;
            UseSpeciesDrawings(species);
            SnapSpeciesConnectionStarts();
            currentPart = GetCurrentParts()[0];
            RebuildAllVisuals();
            SetPartSegmentVisibility();
            RefreshInkText();
            RefreshConnectionMessage();
            if (targetExceedsInkBudget)
            {
                SetMessage(targetInkError, true);
                GameSfx.Play(SfxId.DrawInkOver);
            }
            UpdateConnectionMarker();
            if (!UsesStageOverlay) ApplyDrawing();
            if (!active)
            {
                stageManager?.RecordActivePlayerDrawingState();
                CharacterDrawingPresetStore.SaveAuto(CreateState());
                SendCurrentBodyData();
            }
            UpdatePreviewHighlight();
            GameSfx.Play(SfxId.DrawSpeciesChange);
            CurrentSpeciesChanged?.Invoke(currentSpecies);
            CurrentPartChanged?.Invoke(currentPart);
        }

        private void SnapSpeciesConnectionStarts()
        {
            if (currentSpecies == Species.Slime)
            {
                return;
            }

            foreach (BodyPart part in GetCurrentParts())
            {
                if (part == BodyPart.Torso)
                {
                    continue;
                }

                PartDrawing drawing = drawings[part];
                for (int i = 0; i < drawing.Points.Count; i++)
                {
                    if (IsBreakPoint(drawing.Points[i]))
                    {
                        continue;
                    }

                    drawing.Points[i] = GetRequiredLocalStartPoint(part);
                    NormalizeDefaultCatLeg(part, drawing.Points);
                    drawing.UsedInk = CalculateInk(drawing.Points);
                    break;
                }
            }
        }

        private void NormalizeDefaultCatLeg(BodyPart part, List<Vector2> points)
        {
            if (currentSpecies != Species.Cat || !IsCatLeg(part))
            {
                return;
            }

            if (CountDrawablePoints(points) != 2)
            {
                return;
            }

            int first = -1;
            int second = -1;
            for (int i = 0; i < points.Count; i++)
            {
                if (IsBreakPoint(points[i]))
                {
                    continue;
                }

                if (first < 0)
                {
                    first = i;
                }
                else
                {
                    second = i;
                    break;
                }
            }

            if (first < 0 || second < 0)
            {
                return;
            }

            float length = Mathf.Max(80f, Mathf.Abs(points[first].y - points[second].y));
            points[second] = new Vector2(points[first].x, points[first].y - length);
        }

        private static bool IsCatLeg(BodyPart part)
        {
            return part == BodyPart.LeftFrontLeg
                || part == BodyPart.RightFrontLeg
                || part == BodyPart.LeftBackLeg
                || part == BodyPart.RightBackLeg;
        }

        public bool IsPartActive(BodyPart part)
        {
            BodyPart[] parts = GetCurrentParts();
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == part)
                {
                    return true;
                }
            }

            return false;
        }

        public BodyPart[] GetCurrentParts()
        {
            return GetPartsForSpecies(currentSpecies);
        }

        private void CyclePart(int direction)
        {
            BodyPart[] parts = GetCurrentParts();
            if (parts == null || parts.Length == 0) return;
            int index = System.Array.IndexOf(parts, currentPart);
            if (index < 0) index = 0;
            SetCurrentPart(parts[(index + direction + parts.Length) % parts.Length]);
        }

        private void CycleSpecies(int direction)
        {
            Species[] values = (Species[])System.Enum.GetValues(typeof(Species));
            int start = System.Array.IndexOf(values, currentSpecies);
            for (int offset = 1; offset <= values.Length; offset++)
            {
                int index = (start + direction * offset) % values.Length;
                if (index < 0) index += values.Length;
                if (!IsSpeciesAllowed(values[index])) continue;
                SetSpecies(values[index]);
                return;
            }
        }

        public void ConfirmDrawing()
        {
            if (!active) return;
            if (independentLocalSession)
            {
                // Keep the pre-edit snapshot until StageManager verifies that
                // the rebuilt colliders fit the assigned room/return point.
                if (!TryApplyDrawing(true)) return;
                stageManager?.RequestIndependentLocalRedrawCommit(localSessionPlayer, this);
                return;
            }

            bool deferCommit = stageManager != null && stageManager.IsDrawingMode;
            if (TryApplyDrawing(deferCommit))
            {
                GameSfx.Play(SfxId.DrawConfirm);
                if (stageManager != null)
                {
                    // Keep the pre-edit snapshot until the stage-side fit check succeeds.
                    // If it fails, Back must restore the old valid body instead of carrying
                    // the rejected body into the ready room or stage.
                    stageManager.ConfirmDrawingMode(true);
                }
                else
                {
                    CommitEditing();
                }
            }
        }

        public void CommitEditing()
        {
            if (hasEditSnapshot && SteamAchievements.Enabled
                && (stageManager == null || !stageManager.IsTestingEditedStage)
                && InspectAchievementDrawing(out _))
                SteamAchievements.Earn(SteamAchievement.FIRST_DRAW);
            CharacterDrawingPresetStore.SaveAuto(CreateState());
            hasEditSnapshot = false;
            editSnapshot = null;
            editWidthSnapshot = null;
            editMirrorSnapshot = null;
            mirrorUndoState = null;
        }

        public bool TryApplyDrawing(bool deferCommit = false)
        {
            if (!CanConfirmCurrentSpecies())
            {
                if (stageManager != null && stageManager.PromptSpeciesSwapRequest(
                    currentSpecies,
                    independentLocalSession ? localSessionPlayer : stageManager.ActivePlayerController))
                {
                    return false;
                }

                SetMessage(LocalizationManager.T("draw_species_swap_unavailable"), true);
                GameSfx.Play(SfxId.UiToggleOff);
                return false;
            }

            if (!ValidateConnections(out string errorMessage))
            {
                SetMessage(errorMessage, true);
                return false;
            }

            if (!ValidateInkBudget(out errorMessage))
            {
                SetMessage(errorMessage, true);
                GameSfx.Play(SfxId.DrawInkOver);
                return false;
            }

            SetMessage(string.Empty);
            ApplyDrawing();
            if (!deferCommit)
            {
                CharacterDrawingPresetStore.SaveAuto(CreateState());
                SendCurrentBodyData();
            }
            return true;
        }

        public void SendCurrentBodyData()
        {
            if (!ValidateInkBudget(out string inkError))
            {
                // No over-budget body may become the confirmed/networked body,
                // including automatic species assignment and gameplay shortcuts.
                if (!active) stageManager?.EnterDrawingMode();
                RefreshInkText();
                SetMessage(inkError, true);
                GameSfx.Play(SfxId.DrawInkOver);
                return;
            }

            int localIndex = independentLocalSession && stageManager != null
                ? stageManager.GetLocalPlayerIndex(localSessionPlayer)
                : 0;
            string connectionId = onlineManager != null ? onlineManager.LocalPlayerId : "local";
            onlineManager?.SendBodyData(new OnlineBodyData
            {
                PlayerId = OnlinePlayerIdentity.Compose(connectionId, localIndex),
                ConnectionId = connectionId,
                LocalPlayerIndex = localIndex,
                Revision = ++onlineBodyRevision,
                Json = ExportCurrentBodyJson()
            });
        }

        public void ApplyDrawingWithoutValidation()
        {
            SetMessage(string.Empty);
            ApplyDrawing();
        }

        public void InitializeForScene(BodyBuilder builder, PlayerAbilityController abilities, StageManager manager)
        {
            EnsureInitialized();
            bodyBuilder = builder;
            abilityController = abilities;
            stageManager = manager;
            RebuildAllVisuals();
            SetPartSegmentVisibility();
            RefreshInkText();
            ApplyDrawing();
        }

        public void SetBuildTarget(BodyBuilder builder, PlayerAbilityController abilities)
        {
            bool builderChanged = bodyBuilder != builder;
            bodyBuilder = builder;
            abilityController = abilities;
            if (builderChanged && active && previewRoot != null)
            {
                RebuildPreviewVisuals();
            }
        }

        public void ConfigureIndependentLocalSession(PlayerController2D targetPlayer, bool enabled)
        {
            independentLocalSession = enabled;
            localSessionPlayer = enabled ? targetPlayer : null;
            if (targetPlayer != null)
                SetBuildTarget(targetPlayer.GetComponent<BodyBuilder>(), targetPlayer.GetComponent<PlayerAbilityController>());
        }

        public DrawManager CreateIndependentLocalClone(PlayerController2D targetPlayer, DrawingState initialState)
        {
            if (drawPanel == null) return null;
            GameObject managerObject = new GameObject($"Local Draw Manager {targetPlayer?.name}");
            managerObject.transform.SetParent(transform, false);
            DrawManager cloneManager = managerObject.AddComponent<DrawManager>();
            GameObject clonedPanel = Instantiate(drawPanel, drawPanel.transform.parent);
            clonedPanel.name = $"DrawPanel {targetPlayer?.name}";

            cloneManager.stageManager = stageManager;
            cloneManager.onlineManager = onlineManager;
            cloneManager.drawPanel = clonedPanel;
            cloneManager.ownsDrawPanel = true;
            cloneManager.drawArea = FindClonedComponent<RectTransform>(clonedPanel.transform, drawPanel.transform, drawArea);
            cloneManager.lineRoot = FindClonedComponent<RectTransform>(clonedPanel.transform, drawPanel.transform, lineRoot);
            cloneManager.previewRoot = FindClonedComponent<RectTransform>(clonedPanel.transform, drawPanel.transform, previewRoot);
            cloneManager.inkText = FindClonedComponent<Text>(clonedPanel.transform, drawPanel.transform, inkText);
            cloneManager.inkGaugeFill = FindClonedComponent<Image>(clonedPanel.transform, drawPanel.transform, inkGaugeFill);
            cloneManager.partText = FindClonedComponent<Text>(clonedPanel.transform, drawPanel.transform, partText);
            cloneManager.messageText = FindClonedComponent<Text>(clonedPanel.transform, drawPanel.transform, messageText);
            cloneManager.abilityText = FindClonedComponent<Text>(clonedPanel.transform, drawPanel.transform, abilityText);
            cloneManager.feedback = FindClonedComponent<DrawFeedbackController>(clonedPanel.transform, drawPanel.transform, feedback);
            cloneManager.penToolButton = FindClonedComponent<Button>(clonedPanel.transform, drawPanel.transform, penToolButton);
            cloneManager.eraserToolButton = FindClonedComponent<Button>(clonedPanel.transform, drawPanel.transform, eraserToolButton);
            cloneManager.ConfigureIndependentLocalSession(targetPlayer, true);
            SketchbookUiPilot.PrepareForLegacyDrawing(clonedPanel);
            BindClonedDrawUi(clonedPanel, cloneManager);
            cloneManager.NormalizeDrawLayout();
            if (initialState != null) cloneManager.LoadState(initialState, true);
            cloneManager.SetActive(false);
            return cloneManager;
        }

        private static void BindClonedDrawUi(GameObject clonedPanel, DrawManager cloneManager)
        {
            if (clonedPanel == null || cloneManager == null) return;
            DrawButtonCommand[] commands = clonedPanel.GetComponentsInChildren<DrawButtonCommand>(true);
            for (int i = 0; i < commands.Length; i++) commands[i]?.RebindForClonedSession(cloneManager);
            BrushSizeSliderCommand[] sliders = clonedPanel.GetComponentsInChildren<BrushSizeSliderCommand>(true);
            for (int i = 0; i < sliders.Length; i++) sliders[i]?.RebindForClonedSession(cloneManager);
            PartButtonCommand[] parts = clonedPanel.GetComponentsInChildren<PartButtonCommand>(true);
            for (int i = 0; i < parts.Length; i++) parts[i]?.RebindForClonedSession(cloneManager);
            SpeciesButtonCommand[] species = clonedPanel.GetComponentsInChildren<SpeciesButtonCommand>(true);
            for (int i = 0; i < species.Length; i++) species[i]?.RebindForClonedSession(cloneManager);
            DrawScreenVisualPolisher polisher = clonedPanel.GetComponent<DrawScreenVisualPolisher>();
            if (polisher != null)
            {
                polisher.BindDrawManager(cloneManager);
                polisher.Polish();
            }
        }

        public void SetLocalViewport(Rect viewport)
        {
            if(viewport.height<.99f&&!SketchbookUiPilot.Available(SketchbookUiPilot.Screen.Drawing))SketchbookUiPilot.PrepareForLegacyDrawing(drawPanel);
            if (drawPanel == null) return;
            RectTransform panelRect = drawPanel.GetComponent<RectTransform>();
            if (panelRect == null || drawPanel.transform.parent as RectTransform == null) return;
            bool changed = localViewport != viewport;
            localViewport = viewport;
            useWideLocalSplitLayout = viewport.width > 0.75f && viewport.height < 0.75f;
            panelRect.anchorMin = new Vector2(viewport.xMin, viewport.yMin);
            panelRect.anchorMax = new Vector2(viewport.xMax, viewport.yMax);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            panelRect.sizeDelta = Vector2.zero;
            panelRect.localScale = Vector3.one;
            RectMask2D viewportMask = drawPanel.GetComponent<RectMask2D>();
            if (viewportMask == null) viewportMask = drawPanel.AddComponent<RectMask2D>();
            viewportMask.enabled = useWideLocalSplitLayout;
            if (changed)
            {
                Canvas.ForceUpdateCanvases();
                ApplyResponsiveWorkspaceLayout();
            }
        }

        public void SetPointerInputEnabled(bool enabled)
        {
            pointerInputEnabled = enabled;
            if (drawPanel == null) return;
            if (pointerInputCanvasGroup == null)
            {
                pointerInputCanvasGroup = drawPanel.GetComponent<CanvasGroup>();
                if (pointerInputCanvasGroup == null)
                    pointerInputCanvasGroup = drawPanel.AddComponent<CanvasGroup>();
            }
            pointerInputCanvasGroup.interactable = true;
            // A controller cursor resolves buttons inside its own panel directly.
            // Disabling EventSystem raycasts here prevents the hardware mouse from
            // operating another local player's DRAW viewport.
            pointerInputCanvasGroup.blocksRaycasts = enabled;
            Graphic[] graphics = drawPanel.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                Graphic graphic = graphics[i];
                if (graphic == null) continue;
                if (!pointerGraphicRaycastDefaults.ContainsKey(graphic))
                    pointerGraphicRaycastDefaults[graphic] = graphic.raycastTarget;
                graphic.raycastTarget = enabled && pointerGraphicRaycastDefaults[graphic];
            }
        }

        private static T FindClonedComponent<T>(Transform cloneRoot, Transform sourceRoot, T source)
            where T : Component
        {
            if (source == null) return null;
            string path = GetRelativePath(sourceRoot, source.transform);
            Transform target = string.IsNullOrEmpty(path) ? cloneRoot : cloneRoot.Find(path);
            return target != null ? target.GetComponent<T>() : null;
        }

        private static string GetRelativePath(Transform root, Transform target)
        {
            if (root == target) return string.Empty;
            List<string> parts = new List<string>();
            Transform current = target;
            while (current != null && current != root)
            {
                parts.Add(current.name);
                current = current.parent;
            }
            if (current != root) return string.Empty;
            parts.Reverse();
            return string.Join("/", parts);
        }

        // Build fresh data without changing the active drawing, tool state,
        // undo history, saved presets or the current build target.
        public DrawingState CreateDefaultState(Species species)
        {
            EnsureInitialized();
            var state = new DrawingState { Species = species, Part = GetPartsForSpecies(species)[0] };
            foreach (Species kind in System.Enum.GetValues(typeof(Species)))
            {
                var defaults = CreateDrawingSet(kind);
                var points = new Dictionary<BodyPart, List<Vector2>>();
                var widths = new Dictionary<BodyPart, List<float>>();
                foreach (var part in defaults)
                {
                    points[part.Key] = new List<Vector2>(part.Value.Points);
                    widths[part.Key] = new List<float>(part.Value.StrokeWidths);
                }
                state.Points[kind] = points;
                state.StrokeWidths[kind] = widths;
                state.Mirrored[kind] = false;
            }
            return state;
        }

        public float GetStateInk(DrawingState state)
        {
            if (state == null || !state.Points.TryGetValue(state.Species, out var parts)) return 0f;
            float ink = 0f;
            foreach (BodyPart part in GetPartsForSpecies(state.Species))
                if (parts.TryGetValue(part, out var points)) ink += CalculateInk(points);
            return ink;
        }

        public DrawingState CreateState()
        {
            EnsureInitialized();
            FinishStroke();

            DrawingState state = new DrawingState
            {
                Species = currentSpecies,
                Part = currentPart
            };

            foreach (KeyValuePair<Species, Dictionary<BodyPart, PartDrawing>> speciesPair in speciesDrawings)
            {
                Dictionary<BodyPart, List<Vector2>> partPoints = new Dictionary<BodyPart, List<Vector2>>();
                Dictionary<BodyPart, List<float>> partWidths = new Dictionary<BodyPart, List<float>>();
                foreach (KeyValuePair<BodyPart, PartDrawing> partPair in speciesPair.Value)
                {
                    partPoints[partPair.Key] = new List<Vector2>(partPair.Value.Points);
                    partWidths[partPair.Key] = new List<float>(partPair.Value.StrokeWidths);
                }

                state.Points[speciesPair.Key] = partPoints;
                state.Mirrored[speciesPair.Key] = mirroredSpecies.TryGetValue(speciesPair.Key, out bool mirrored) && mirrored;
                state.StrokeWidths[speciesPair.Key] = partWidths;
            }

            return state;
        }

        public void LoadState(DrawingState state, bool applyDrawing)
        {
            LoadState(state, applyDrawing, false);
        }

        internal void LoadStateForGameplaySwitch(DrawingState state)
        {
            LoadState(state, false, true);
        }

        private void LoadState(DrawingState state, bool applyDrawing, bool deferInactiveVisuals)
        {
            if (state == null)
            {
                return;
            }

            EnsureInitialized();
            FinishStroke();

            foreach (KeyValuePair<Species, Dictionary<BodyPart, List<Vector2>>> speciesPair in state.Points)
            {
                mirroredSpecies[speciesPair.Key] = state.Mirrored.TryGetValue(speciesPair.Key, out bool mirrored) && mirrored;
                mirrorUndoState = null;
                if (!speciesDrawings.TryGetValue(speciesPair.Key, out Dictionary<BodyPart, PartDrawing> targetSpecies))
                {
                    continue;
                }

                foreach (KeyValuePair<BodyPart, List<Vector2>> partPair in speciesPair.Value)
                {
                    if (!targetSpecies.TryGetValue(partPair.Key, out PartDrawing targetPart))
                    {
                        continue;
                    }

                    targetPart.Points.Clear();
                    targetPart.Points.AddRange(partPair.Value);
                    targetPart.StrokeWidths.Clear();
                    if (state.StrokeWidths.TryGetValue(speciesPair.Key, out Dictionary<BodyPart, List<float>> speciesWidths)
                        && speciesWidths.TryGetValue(partPair.Key, out List<float> loadedWidths))
                    {
                        targetPart.StrokeWidths.AddRange(loadedWidths);
                    }
                    NormalizeStrokeWidths(targetPart, DefaultBrushWidth);
                    targetPart.UsedInk = CalculateInk(targetPart.Points);
                }
            }

            currentSpecies = IsSpeciesAllowed(state.Species)
                ? state.Species
                : StageSpeciesRules.GetFirstAllowed(allowedSpecies);
            UseSpeciesDrawings(currentSpecies);
            currentPart = IsPartActive(state.Part) ? state.Part : GetCurrentParts()[0];
            if (deferInactiveVisuals && !active)
            {
                drawingVisualsNeedRebuild = true;
                return;
            }
            RebuildAllVisuals();
            SetPartSegmentVisibility();
            RefreshInkText();
            RefreshConnectionMessage();
            UpdateConnectionMarker();
            UpdatePreviewHighlight();
            CurrentSpeciesChanged?.Invoke(currentSpecies);
            CurrentPartChanged?.Invoke(currentPart);

            if (applyDrawing && !UsesStageOverlay)
            {
                ApplyDrawing();
            }
        }

        private void ApplyDrawing()
        {
            bodyBuilder?.BuildFromDrawing(this);
            abilityController?.ApplyFromDrawing(this);
        }

        internal bool InspectAchievementDrawing(out bool hasSingleStroke)
        {
            hasSingleStroke = false;
            if (achievementDefaultDrawing == null
                || !achievementDefaultDrawing.Points.TryGetValue(currentSpecies, out var defaults))
                return false;

            bool custom = false;
            foreach (BodyPart part in GetCurrentParts())
            {
                PartDrawing drawing = drawings[part];
                List<Vector2> points = drawing.Points;
                List<Vector2> baseline = defaults[part];
                bool changed = points.Count != baseline.Count;
                // The editor snaps the first point of connected parts when switching species.
                int firstShapePoint = part == BodyPart.Torso || currentSpecies == Species.Slime ? 0 : 1;
                for (int i = firstShapePoint; !changed && i < points.Count; i++)
                {
                    if (i == 1 && points.Count == 2 && currentSpecies == Species.Cat && IsCatLeg(part))
                    {
                        Vector2 fitted = new Vector2(points[0].x,
                            points[0].y - Mathf.Max(80f, Mathf.Abs(points[0].y - baseline[1].y)));
                        if ((points[1] - fitted).sqrMagnitude <= 0.0001f) continue;
                    }
                    changed = IsBreakPoint(points[i])
                        ? !IsBreakPoint(baseline[i])
                        : IsBreakPoint(baseline[i]) || (points[i] - baseline[i]).sqrMagnitude > 0.0001f;
                }
                if (!changed) continue;
                custom = true;
                hasSingleStroke |= points.Count >= 2 && drawing.StrokeWidths.Count == 1;
            }
            return custom;
        }

        public IReadOnlyList<Vector2> GetPoints(BodyPart part)
        {
            EnsureInitialized();
            return drawings[part].Points;
        }

        public IReadOnlyList<Vector2> GetBodyPoints(BodyPart part)
        {
            EnsureInitialized();
            return GetUnscaledBodyPoints(part);
        }

        public IReadOnlyList<float> GetBodyStrokeWidths(BodyPart part)
        {
            EnsureInitialized();
            NormalizeStrokeWidths(drawings[part], DefaultBrushWidth);
            return drawings[part].StrokeWidths;
        }

        private List<Vector2> GetUnscaledBodyPoints(BodyPart part)
        {
            List<Vector2> result = new List<Vector2>();
            IReadOnlyList<Vector2> source = drawings[part].Points;
            Vector2 offset = GetBodyAnchorOffset();
            float coordinateScale = GetGameplayCoordinateScale(currentSpecies);

            for (int i = 0; i < source.Count; i++)
            {
                result.Add(IsBreakPoint(source[i])
                    ? StrokeBreak
                    : (GetRawAssembledPoint(part, source[i]) + offset) * coordinateScale);
            }

            return result;
        }

        private Vector2 GetBodyAnchorOffset()
        {
            if (currentSpecies != Species.Slime && TryGetRawPartBounds(BodyPart.Torso, out Rect torsoBounds))
            {
                return -torsoBounds.center;
            }

            return TryGetRawAssemblyBounds(out Rect bounds) ? -bounds.center : Vector2.zero;
        }

        public float GetInk(BodyPart part)
        {
            EnsureInitialized();
            return drawings[part].UsedInk;
        }

        public string ExportCurrentBodyJson()
        {
            EnsureInitialized();
            BodyPart[] activeParts = GetCurrentParts();
            SerializableBodyDrawing body = new SerializableBodyDrawing
            {
                Species = currentSpecies.ToString(),
                Mirrored = IsCharacterMirrored,
                CoordinateVersion = BodyCoordinateVersion,
                Parts = new SerializableBodyPartDrawing[activeParts.Length]
            };

            for (int i = 0; i < activeParts.Length; i++)
            {
                BodyPart part = activeParts[i];
                PartDrawing drawing = drawings[part];
                body.Parts[i] = new SerializableBodyPartDrawing
                {
                    Part = part.ToString(),
                    Points = drawing.Points.ToArray(),
                    StrokeWidths = drawing.StrokeWidths.ToArray(),
                    Ink = drawing.UsedInk
                };
            }

            return JsonUtility.ToJson(body);
        }

        public DrawingState CreateStateFromBodyJson(string json)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            SerializableBodyDrawing body = JsonUtility.FromJson<SerializableBodyDrawing>(json);
            if (body == null)
            {
                return null;
            }

            Species species = Species.Human;
            if (!string.IsNullOrEmpty(body.Species))
            {
                if (string.Equals(body.Species, "Snake", System.StringComparison.OrdinalIgnoreCase))
                {
                    species = Species.Turtle;
                }
                else
                {
                    System.Enum.TryParse(body.Species, true, out species);
                }
            }
            if (!IsSpeciesAllowed(species))
            {
                species = StageSpeciesRules.GetFirstAllowed(allowedSpecies);
            }

            DrawingState state = new DrawingState
            {
                Species = species,
                Part = GetPartsForSpecies(species)[0]
            };
            state.Mirrored[species] = body.Mirrored;

            foreach (Species entrySpecies in System.Enum.GetValues(typeof(Species)))
            {
                Dictionary<BodyPart, List<Vector2>> partPoints = new Dictionary<BodyPart, List<Vector2>>();
                Dictionary<BodyPart, List<float>> partWidths = new Dictionary<BodyPart, List<float>>();
                foreach (BodyPart part in GetAllParts())
                {
                    partPoints[part] = new List<Vector2>();
                    partWidths[part] = new List<float>();
                }

                state.Points[entrySpecies] = partPoints;
                state.StrokeWidths[entrySpecies] = partWidths;
            }

            if (body.Parts != null)
            {
                for (int i = 0; i < body.Parts.Length; i++)
                {
                    SerializableBodyPartDrawing partDrawing = body.Parts[i];
                    if (partDrawing == null || string.IsNullOrEmpty(partDrawing.Part))
                    {
                        continue;
                    }

                    if (!System.Enum.TryParse(partDrawing.Part, out BodyPart part))
                    {
                        continue;
                    }

                    List<Vector2> loadedPoints = partDrawing.Points != null
                        ? new List<Vector2>(partDrawing.Points)
                        : new List<Vector2>();
                    if (species == Species.Turtle && body.CoordinateVersion < 2)
                    {
                        ScaleDrawablePoints(loadedPoints, 1f / TurtleGameplayCoordinateScale);
                    }
                    if (species == Species.Slime && body.CoordinateVersion < 3)
                    {
                        ScaleDrawablePoints(loadedPoints, 1f / SlimeGameplayCoordinateScale);
                    }
                    state.Points[species][part] = loadedPoints;
                    state.StrokeWidths[species][part] = partDrawing.StrokeWidths != null
                        ? new List<float>(partDrawing.StrokeWidths)
                        : new List<float>();
                }
            }

            return state;
        }

        public static BodyPart[] GetAllParts()
        {
            return new[]
            {
                BodyPart.Head,
                BodyPart.Torso,
                BodyPart.LeftArm,
                BodyPart.RightArm,
                BodyPart.LeftLeg,
                BodyPart.RightLeg,
                BodyPart.LeftFrontLeg,
                BodyPart.RightFrontLeg,
                BodyPart.LeftBackLeg,
                BodyPart.RightBackLeg,
                BodyPart.Tail,
                BodyPart.LeftWing,
                BodyPart.RightWing,
                BodyPart.TailFeather,
                BodyPart.SlimeBody
            };
        }

        public static BodyPart[] GetPartsForSpecies(Species species)
        {
            switch (species)
            {
                case Species.Cat:
                    return new[]
                    {
                        BodyPart.Head,
                        BodyPart.Torso,
                        BodyPart.LeftFrontLeg,
                        BodyPart.RightFrontLeg,
                        BodyPart.LeftBackLeg,
                        BodyPart.RightBackLeg,
                        BodyPart.Tail
                    };
                case Species.Bird:
                    return new[]
                    {
                        BodyPart.Head,
                        BodyPart.Torso,
                        BodyPart.LeftWing,
                        BodyPart.RightWing
                    };
                case Species.Turtle:
                    return new[]
                    {
                        BodyPart.Head,
                        BodyPart.Torso
                    };
                case Species.Slime:
                    return new[]
                    {
                        BodyPart.SlimeBody
                    };
                default:
                    return new[]
                    {
                        BodyPart.Head,
                        BodyPart.Torso,
                        BodyPart.LeftArm,
                        BodyPart.RightArm,
                        BodyPart.LeftLeg,
                        BodyPart.RightLeg
                    };
            }
        }

        private void HandleMouseInput()
        {
            if (Input.GetMouseButtonDown(0))
            {
                if (toolMode == ToolMode.Eraser)
                {
                    if (TryGetDrawPoint(out Vector2 erasePoint) && EraseAt(erasePoint))
                    {
                        feedback?.Erase(erasePoint);
                    }

                    drawing = false;
                    return;
                }

                drawing = TryGetDrawPoint(out Vector2 point) && BeginStrokeAt(point);
            }

            if (Input.GetMouseButton(0) && toolMode == ToolMode.Eraser)
            {
                if (TryGetDrawPoint(out Vector2 erasePoint) && EraseAt(erasePoint))
                {
                    feedback?.Erase(erasePoint);
                }

                return;
            }

            if (Input.GetMouseButton(0) && drawing && TryGetDrawPoint(out Vector2 currentPoint))
            {
                lastValidDrawPointTime = Time.unscaledTime;
                TryAddPoint(currentPoint);
            }
            else if (Input.GetMouseButton(0) && drawing)
            {
                // A layout refresh or a single slow multiplayer frame can make
                // ScreenPointToLocalPoint fail once even though the cursor never
                // left the canvas. Keep the stroke alive briefly; mouse-up remains
                // the authoritative end of a normal stroke.
                if (Time.unscaledTime - lastValidDrawPointTime > 0.15f)
                {
                    FinishStroke();
                }
            }

            if (Input.GetMouseButtonUp(0))
            {
                FinishStroke();
            }
        }

        private bool BeginStrokeAt(Vector2 point)
        {
            PartDrawing current = drawings[currentPart];
            lastValidDrawPointTime = Time.unscaledTime;
            if (!CanStartStroke(point, out Vector2 startPoint))
            {
                ShowStartPointHint();
                RefreshConnectionMessage();
                return false;
            }

            if (current.Points.Count > 0) current.Points.Add(StrokeBreak);
            hasClearedPartUndo = false;
            clearedPartUndoPoints.Clear();
            clearedPartUndoStrokeWidths.Clear();
            current.StrokeWidths.Add(lineWidth);
            current.Points.Add(startPoint);
            feedback?.BeginStroke(startPoint, GetPartColor());
            RefreshInkText();
            RefreshConnectionMessage();
            return true;
        }

        private LocalPlayerInputBinding ResolveDrawingInputBinding()
        {
            PlayerController2D player = independentLocalSession ? localSessionPlayer
                : stageManager != null ? stageManager.ActivePlayerController : null;
            return player != null ? player.InputBinding : null;
        }

        private bool HasAssignedDrawingGamepad(LocalPlayerInputBinding binding)
        {
            if (binding == null || !binding.HasUsableGamepad) return false;
            if (!binding.UsesLegacyKeyboardMouse) return true;
            if (binding.Kind != LocalPlayerInputBinding.DeviceKind.AutoPrimary
                || stageManager == null || stageManager.LocalPlayers.Count == 0) return false;
            LocalPlayerInputBinding primary = stageManager.LocalPlayers[0]?.InputBinding;
            return primary != null && primary != binding && !primary.UsesLegacyKeyboardMouse;
        }

        private static Vector2 ReadHardwarePointerPosition()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Mouse.current != null)
                return UnityEngine.InputSystem.Mouse.current.position.ReadValue();
#endif
            return Input.mousePosition;
        }

        private void RefreshGamepadPointerMode(LocalPlayerInputBinding binding)
        {
            Vector2 mouse = ReadHardwarePointerPosition();
            bool mouseActivity = (mouse - lastHardwarePointerPosition).sqrMagnitude > 4f
                || Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
#if ENABLE_INPUT_SYSTEM
            var hardwareMouse = UnityEngine.InputSystem.Mouse.current;
            mouseActivity |= hardwareMouse != null && (hardwareMouse.leftButton.wasPressedThisFrame
                || hardwareMouse.rightButton.wasPressedThisFrame || hardwareMouse.scroll.ReadValue().sqrMagnitude > .01f);
            mouseActivity |= UnityEngine.InputSystem.Keyboard.current != null
                && UnityEngine.InputSystem.Keyboard.current.anyKey.wasPressedThisFrame;
#endif
            lastHardwarePointerPosition = mouse;
            bool previous = gamepadPointerActive;
            if (!active || binding == null || !binding.HasUsableGamepad)
                gamepadPointerActive = false;
            else if (HasAssignedDrawingGamepad(binding))
                gamepadPointerActive = true;
            else
            {
                // An unclaimed connected controller is available to AutoPrimary,
                // but connection alone must not enable its drawing cursor.
                bool padActivity = binding.ReadDrawCursor().sqrMagnitude > .0001f
                    || binding.DrawPrimaryHeld() || binding.DrawEraseHeld()
                    || binding.ConfirmPressed() || binding.ClearPressed()
                    || binding.PreviousPartPressed() || binding.NextPartPressed();
                if (padActivity) gamepadPointerActive = true;
                else if (mouseActivity) gamepadPointerActive = false;
            }
            if (previous && !gamepadPointerActive && drawing) FinishStroke();
            UpdateGamepadCursorVisibility();
        }

        private void HandleGamepadInput(LocalPlayerInputBinding binding)
        {
            RectTransform panelRect = drawPanel != null ? drawPanel.transform as RectTransform : null;
            bool available = active && gamepadPointerActive && binding != null && binding.HasUsableGamepad
                && drawArea != null && panelRect != null;
            if (!available)
            {
                if (gamepadCursor != null) gamepadCursor.gameObject.SetActive(false);
                return;
            }

            EnsureGamepadCursor();
            if (!gamepadCursorInitialized)
            {
                Vector3 drawCenterWorld = drawArea.TransformPoint(drawArea.rect.center);
                gamepadCursorPosition = panelRect.InverseTransformPoint(drawCenterWorld);
                gamepadCursorInitialized = true;
            }

            Vector2 input = binding.ReadDrawCursor();
            float panelScale = Mathf.Max(0.1f, Mathf.Abs(panelRect.localScale.x));
            gamepadCursorPosition += input
                * (gamepadCursorSpeed / panelScale * Time.unscaledDeltaTime);
            Rect bounds = panelRect.rect;
            const float margin = 12f;
            gamepadCursorPosition.x = Mathf.Clamp(gamepadCursorPosition.x, bounds.xMin + margin, bounds.xMax - margin);
            gamepadCursorPosition.y = Mathf.Clamp(gamepadCursorPosition.y, bounds.yMin + margin, bounds.yMax - margin);
            gamepadCursor.anchoredPosition = gamepadCursorPosition;
            gamepadCursor.localScale = Vector3.one / panelScale;
            gamepadCursor.gameObject.SetActive(true);
            gamepadCursor.SetAsLastSibling();

            Canvas ownerCanvas = drawPanel.GetComponentInParent<Canvas>();
            Camera uiCamera = ownerCanvas != null
                && ownerCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? ownerCanvas.worldCamera
                    : null;
            Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(
                uiCamera, panelRect.TransformPoint(gamepadCursorPosition));
            Vector2 drawPoint = Vector2.zero;
            bool insideDrawArea = RectTransformUtility.RectangleContainsScreenPoint(
                drawArea, screenPoint, uiCamera)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    drawArea, screenPoint, uiCamera, out drawPoint)
                && drawArea.rect.Contains(drawPoint);

            bool erase = binding.DrawEraseHeld()
                || toolMode == ToolMode.Eraser && binding.DrawPrimaryHeld();
            if (erase && insideDrawArea)
            {
                if (drawing) FinishStroke();
                if (EraseAt(drawPoint)) feedback?.Erase(drawPoint);
                return;
            }

            if (binding.DrawPrimaryPressed())
            {
                if (insideDrawArea) drawing = BeginStrokeAt(drawPoint);
                else TryClickGamepadUi(screenPoint);
            }
            if (binding.DrawPrimaryHeld() && drawing)
            {
                if (insideDrawArea)
                {
                    lastValidDrawPointTime = Time.unscaledTime;
                    TryAddPoint(drawPoint);
                }
                else
                {
                    FinishStroke();
                }
            }
            if (binding.DrawPrimaryReleased()) FinishStroke();
        }

        private bool TryClickGamepadUi(Vector2 screenPoint)
        {
            if (EventSystem.current == null || drawPanel == null) return false;
            gamepadPointerData = new PointerEventData(EventSystem.current);
            gamepadPointerData.Reset();
            gamepadPointerData.position = screenPoint;
            gamepadPointerData.button = PointerEventData.InputButton.Left;

            Canvas ownerCanvas = drawPanel.GetComponentInParent<Canvas>();
            Camera uiCamera = ownerCanvas != null
                && ownerCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? ownerCanvas.worldCamera
                    : null;
            Button[] buttons = drawPanel.GetComponentsInChildren<Button>(true);
            Button target = null;
            for (int i = 0; i < buttons.Length; i++)
            {
                Button candidate = buttons[i];
                RectTransform rect = candidate != null ? candidate.transform as RectTransform : null;
                if (rect == null || !candidate.gameObject.activeInHierarchy
                    || !candidate.IsActive() || !candidate.IsInteractable()
                    || !RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, uiCamera))
                    continue;
                // GetComponentsInChildren follows hierarchy/render order, so the
                // last matching control is the visible top-most button.
                target = candidate;
            }
            if (target == null) return false;
            ExecuteEvents.Execute(target.gameObject, gamepadPointerData, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(target.gameObject, gamepadPointerData, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(target.gameObject, gamepadPointerData, ExecuteEvents.pointerClickHandler);
            return true;
        }

        private void EnsureGamepadCursor()
        {
            if (gamepadCursor != null) return;
            GameObject cursorObject = new GameObject("GamepadDrawCursor", typeof(RectTransform), typeof(Image), typeof(Outline));
            cursorObject.transform.SetParent(drawPanel.transform, false);
            gamepadCursor = cursorObject.GetComponent<RectTransform>();
            gamepadCursor.anchorMin = new Vector2(0.5f, 0.5f);
            gamepadCursor.anchorMax = new Vector2(0.5f, 0.5f);
            gamepadCursor.pivot = new Vector2(0.5f, 0.5f);
            gamepadCursor.sizeDelta = new Vector2(15f, 15f);
            gamepadCursor.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Image image = cursorObject.GetComponent<Image>();
            image.color = new Color(1f, 0.78f, 0.12f, 0.92f);
            image.raycastTarget = false;
            Outline outline = cursorObject.GetComponent<Outline>();
            outline.effectColor = new Color(0.08f, 0.12f, 0.16f, 0.95f);
            outline.effectDistance = new Vector2(2f, -2f);
        }

        private void UpdateGamepadCursorVisibility()
        {
            if (gamepadCursor != null) gamepadCursor.gameObject.SetActive(active
                && gamepadPointerActive && gamepadCursorInitialized
                && ResolveDrawingInputBinding()?.HasUsableGamepad == true);
        }

        private bool EraseAt(Vector2 point)
        {
            if (Time.unscaledTime < nextEraseAt) return false;
            nextEraseAt = Time.unscaledTime + 1f / 30f;
            PartDrawing current = drawings[currentPart];
            NormalizeStrokeWidths(current, DefaultBrushWidth);
            if (!EraseCircle(current.Points, current.StrokeWidths, point, eraserRadius))
            {
                return false;
            }

            current.UsedInk = CalculateInk(current.Points);
            RebuildPartVisuals(currentPart);
            SetPartSegmentVisibility();
            RefreshInkText();
            RefreshConnectionMessage();
            UpdateConnectionMarker();
            return true;
        }

        private static bool EraseCircle(
            List<Vector2> points,
            List<float> strokeWidths,
            Vector2 center,
            float radius)
        {
            if (points == null || points.Count == 0)
            {
                return false;
            }

            List<Vector2> rebuilt = new List<Vector2>();
            List<float> rebuiltWidths = new List<float>();
            bool changed = false;
            bool hasPrevious = false;
            Vector2 previous = Vector2.zero;
            int strokeIndex = 0;

            for (int i = 0; i < points.Count; i++)
            {
                Vector2 current = points[i];
                if (IsBreakPoint(current))
                {
                    AppendBreak(rebuilt);
                    hasPrevious = false;
                    strokeIndex++;
                    continue;
                }

                float strokeWidth = strokeIndex < strokeWidths.Count
                    ? strokeWidths[strokeIndex]
                    : DefaultBrushWidth;

                if (!hasPrevious)
                {
                    previous = current;
                    hasPrevious = true;
                    if (i == points.Count - 1 || IsBreakPoint(points[i + 1]))
                    {
                        if (Vector2.Distance(current, center) > radius)
                        {
                            AppendPiece(rebuilt, rebuiltWidths, current, current, strokeWidth);
                        }
                        else
                        {
                            changed = true;
                        }
                    }

                    continue;
                }

                int pieceCount = GetOutsidePieces(previous, current, center, radius, out Vector2 a0, out Vector2 a1, out Vector2 b0, out Vector2 b1);
                if (pieceCount == 0)
                {
                    changed = true;
                }
                else
                {
                    if (pieceCount >= 1)
                    {
                        AppendPiece(rebuilt, rebuiltWidths, a0, a1, strokeWidth);
                    }

                    if (pieceCount >= 2)
                    {
                        AppendPiece(rebuilt, rebuiltWidths, b0, b1, strokeWidth);
                    }

                    if (pieceCount != 1 || a0 != previous || a1 != current)
                    {
                        changed = true;
                    }
                }

                previous = current;
            }

            CleanupBreaks(rebuilt);
            if (!changed)
            {
                return false;
            }

            points.Clear();
            points.AddRange(rebuilt);
            strokeWidths.Clear();
            strokeWidths.AddRange(rebuiltWidths);
            return true;
        }

        private static int GetOutsidePieces(
            Vector2 start,
            Vector2 end,
            Vector2 center,
            float radius,
            out Vector2 a0,
            out Vector2 a1,
            out Vector2 b0,
            out Vector2 b1)
        {
            a0 = a1 = b0 = b1 = Vector2.zero;
            Vector2 delta = end - start;
            float lengthSquared = delta.sqrMagnitude;
            if (lengthSquared <= Mathf.Epsilon)
            {
                if (Vector2.Distance(start, center) <= radius)
                {
                    return 0;
                }

                a0 = start;
                a1 = end;
                return 1;
            }

            float radiusSquared = radius * radius;
            Vector2 fromCenter = start - center;
            float qa = lengthSquared;
            float qb = 2f * Vector2.Dot(fromCenter, delta);
            float qc = fromCenter.sqrMagnitude - radiusSquared;
            float discriminant = qb * qb - 4f * qa * qc;

            if (discriminant <= 0f)
            {
                if (DistancePointToSegment(center, start, end) <= radius)
                {
                    return 0;
                }

                a0 = start;
                a1 = end;
                return 1;
            }

            float sqrt = Mathf.Sqrt(discriminant);
            float rawT0 = (-qb - sqrt) / (2f * qa);
            float rawT1 = (-qb + sqrt) / (2f * qa);
            if (rawT1 < rawT0)
            {
                float temp = rawT0;
                rawT0 = rawT1;
                rawT1 = temp;
            }

            if (rawT1 <= 0f || rawT0 >= 1f)
            {
                if (Vector2.Distance((start + end) * 0.5f, center) <= radius)
                {
                    return 0;
                }

                a0 = start;
                a1 = end;
                return 1;
            }

            float t0 = Mathf.Clamp01(rawT0);
            float t1 = Mathf.Clamp01(rawT1);
            int count = 0;
            AddOutsideInterval(start, delta, 0f, t0, center, radius, ref count, ref a0, ref a1, ref b0, ref b1);
            AddOutsideInterval(start, delta, t1, 1f, center, radius, ref count, ref a0, ref a1, ref b0, ref b1);
            return count;
        }

        private static void AddOutsideInterval(
            Vector2 start,
            Vector2 delta,
            float from,
            float to,
            Vector2 center,
            float radius,
            ref int count,
            ref Vector2 a0,
            ref Vector2 a1,
            ref Vector2 b0,
            ref Vector2 b1)
        {
            const float MinInterval = 0.002f;
            if (to - from <= MinInterval)
            {
                return;
            }

            float mid = (from + to) * 0.5f;
            if (Vector2.Distance(start + delta * mid, center) <= radius)
            {
                return;
            }

            Vector2 p0 = start + delta * from;
            Vector2 p1 = start + delta * to;
            if (count == 0)
            {
                a0 = p0;
                a1 = p1;
            }
            else
            {
                b0 = p0;
                b1 = p1;
            }

            count++;
        }

        private static void AppendPiece(
            List<Vector2> points,
            List<float> strokeWidths,
            Vector2 start,
            Vector2 end,
            float width)
        {
            bool startsStroke = points.Count == 0 || IsBreakPoint(points[points.Count - 1]);
            if (Vector2.Distance(start, end) <= Mathf.Epsilon)
            {
                if (startsStroke) strokeWidths.Add(width);
                AppendPoint(points, start);
                return;
            }

            if (points.Count > 0 && !IsBreakPoint(points[points.Count - 1]) && Vector2.Distance(points[points.Count - 1], start) > 0.01f)
            {
                AppendBreak(points);
                startsStroke = true;
            }

            if (startsStroke) strokeWidths.Add(width);
            AppendPoint(points, start);
            AppendPoint(points, end);
        }

        private static void AppendPoint(List<Vector2> points, Vector2 point)
        {
            if (points.Count > 0 && !IsBreakPoint(points[points.Count - 1]) && Vector2.Distance(points[points.Count - 1], point) <= 0.01f)
            {
                return;
            }

            points.Add(point);
        }

        private static void AppendBreak(List<Vector2> points)
        {
            if (points.Count == 0 || IsBreakPoint(points[points.Count - 1]))
            {
                return;
            }

            points.Add(StrokeBreak);
        }

        private static void CleanupBreaks(List<Vector2> points)
        {
            while (points.Count > 0 && IsBreakPoint(points[0]))
            {
                points.RemoveAt(0);
            }

            while (points.Count > 0 && IsBreakPoint(points[points.Count - 1]))
            {
                points.RemoveAt(points.Count - 1);
            }

            for (int i = points.Count - 2; i >= 0; i--)
            {
                if (IsBreakPoint(points[i]) && IsBreakPoint(points[i + 1]))
                {
                    points.RemoveAt(i + 1);
                }
            }
        }

        private static float DistancePointToSegment(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 segment = end - start;
            float lengthSquared = segment.sqrMagnitude;
            if (lengthSquared <= Mathf.Epsilon)
            {
                return Vector2.Distance(point, start);
            }

            float t = Mathf.Clamp01(Vector2.Dot(point - start, segment) / lengthSquared);
            Vector2 nearest = start + segment * t;
            return Vector2.Distance(point, nearest);
        }

        private void FinishStroke()
        {
            if (previewDirty)
            {
                RebuildPreviewVisuals();
                previewDirty = false;
            }

            drawing = false;
            feedback?.EndStroke();
        }

        private bool TryGetDrawPoint(out Vector2 point)
        {
            point = Vector2.zero;

            if (drawArea == null)
            {
                return false;
            }

            bool inside = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                drawArea,
                Input.mousePosition,
                null,
                out point);

            if (!inside || !drawArea.rect.Contains(point))
            {
                return false;
            }

            return true;
        }

        private void TryAddPoint(Vector2 point)
        {
            PartDrawing current = drawings[currentPart];

            if (current.Points.Count == 0)
            {
                current.StrokeWidths.Add(lineWidth);
                current.Points.Add(point);
                return;
            }

            Vector2 previous = current.Points[current.Points.Count - 1];
            if (IsBreakPoint(previous))
            {
                current.StrokeWidths.Add(lineWidth);
                current.Points.Add(point);
                return;
            }

            float pixelLength = Vector2.Distance(previous, point);
            float effectiveMinPointDistance = Mathf.Max(8f, minPointDistance);
            if (pixelLength < effectiveMinPointDistance)
            {
                return;
            }

            float inkCost = pixelLength / pixelsPerInk;
            float currentInk = GetTotalInk();
            float personalRemainingInk = maxInk - currentInk;
            float teamRemainingInk = CalculateTeamInkLimit(ResolveInkBudgetPlayerCount())
                - ResolveOtherConfirmedInk()
                - currentInk;
            float remainingInk = Mathf.Min(personalRemainingInk, teamRemainingInk);
            if (remainingInk <= 0f)
            {
                FinishStroke();
                RefreshInkText();
                RefreshConnectionMessage();
                GameSfx.Play(SfxId.DrawInkOver);
                return;
            }

            if (inkCost > remainingInk)
            {
                float allowedPixels = remainingInk * pixelsPerInk;
                point = previous + (point - previous).normalized * allowedPixels;
                inkCost = remainingInk;
            }

            current.Points.Add(point);
            current.UsedInk += inkCost;
            CreateSegment(current, currentPart, previous, point, GetLastStrokeWidth(current));
            feedback?.DrawSegment(previous, point, GetPartColor());
            previewDirty = true;
            RefreshInkText();
            RefreshConnectionMessage();
            UpdateConnectionMarker();

            if (inkCost >= remainingInk)
            {
                FinishStroke();
                GameSfx.Play(SfxId.DrawInkWarning);
            }
        }

        private void ClearCurrentPart()
        {
            FinishStroke();
            PartDrawing current = drawings[currentPart];
            current.Points.Clear();
            current.StrokeWidths.Clear();
            current.UsedInk = 0f;
            ClearVisuals(current);
        }

        private void CreateSegment(
            PartDrawing partDrawing,
            BodyPart part,
            Vector2 start,
            Vector2 end,
            float width)
        {
            if (lineRoot == null)
            {
                return;
            }

            float safeWidth = Mathf.Clamp(width, 1f, 30f);
            GameObject segment = CreateUiSegment(UiSegmentStyle.Ink, lineRoot, start, end, safeWidth, GetPartColor());
            segment.SetActive(part == currentPart);
            partDrawing.LineSegments.Add(segment);

            if (previewRoot != null)
            {
                partDrawing.PreviewSegments.Add(CreatePreviewSegment(part, start, end, safeWidth));
            }
        }

        private GameObject CreatePreviewSegment(
            BodyPart part,
            Vector2 start,
            Vector2 end,
            float sourceWidth)
        {
            return CreateUiSegment(
                UiSegmentStyle.GameplayPreview,
                previewRoot,
                ToPreviewPoint(part, start),
                ToPreviewPoint(part, end),
                GetGameplayPreviewStrokeWidth(sourceWidth),
                GetPartColor());
        }

        private void RefreshInkText()
        {
            float totalInk = GetTotalInk();
            int playerCount = ResolveInkBudgetPlayerCount();
            float otherConfirmedInk = ResolveOtherConfirmedInk();
            float teamInk = otherConfirmedInk + totalInk;
            float teamLimit = CalculateTeamInkLimit(playerCount);
            bool personalOver = totalInk > maxInk;
            bool teamOver = teamInk > teamLimit;

            if (personalInkValueText == null || teamInkValueText == null || teamInkGaugeFill == null)
            {
                ResolveInkUi();
            }

            Color normalText = new Color(0.12f, 0.1f, 0.08f, 1f);
            Color warningText = new Color(0.82f, 0.16f, 0.12f, 1f);
            if (personalInkLabelText != null)
            {
                personalInkLabelText.text = LocalizationManager.T("ink_personal_cap");
            }
            if (teamInkLabelText != null)
            {
                teamInkLabelText.text = LocalizationManager.Format("ink_team_formula", playerCount);
            }
            if (personalInkValueText != null)
            {
                personalInkValueText.text = $"{totalInk:0.#} / {maxInk:0}";
                personalInkValueText.color = personalOver ? warningText : normalText;
            }

            if (teamInkValueText != null)
            {
                teamInkValueText.text = $"{teamInk:0.#} / {teamLimit:0}";
                teamInkValueText.color = teamOver ? warningText : normalText;
            }
            if (teamInkBreakdownText != null)
            {
                teamInkBreakdownText.text = stageManager != null
                    ? stageManager.GetInkUsageBreakdown(totalInk,
                        independentLocalSession ? localSessionPlayer : stageManager.ActivePlayerController)
                    : string.Empty;
                teamInkBreakdownText.color = teamOver ? warningText : normalText;
            }

            if (inkText != null)
            {
                inkText.gameObject.SetActive(false);
            }

            SetInkGauge(inkGaugeFill, maxInk <= 0f ? 0f : totalInk / maxInk, personalOver);
            SetInkGauge(teamInkGaugeFill, teamLimit <= 0f ? 0f : teamInk / teamLimit, teamOver);
            ResolveDecideButton();
            if (decideButton != null)
            {
                decideButton.interactable = !personalOver && !teamOver;
            }

            if (partText != null)
            {
                partText.text = $"{LocalizationManager.T("part")}: {GetPartLabel(currentPart)}";
            }

            PlayerAbilityController.AbilityProfile profile = PlayerAbilityController.CalculateProfile(this);
            RefreshAbilityCard(profile);
        }

        private void RefreshAbilityCard(PlayerAbilityController.AbilityProfile profile)
        {
            float progress;
            float secondaryProgress = 0f;
            string title;
            string effect;
            string hint;
            Color accent;

            switch (profile.Species)
            {
                case Species.Cat:
                    progress = Mathf.Clamp01(profile.CatBackLegInk / 240f);
                    secondaryProgress = Mathf.Clamp01(profile.CatFrontLegInk / 240f);
                    title = LocalizationManager.T("ability_card_cat");
                    effect = LocalizationManager.T("ability_description_cat");
                    hint = LocalizationManager.T("ability_control_cat");
                    accent = new Color(0.94f, 0.54f, 0.18f, 1f);
                    break;
                case Species.Bird:
                    progress = Mathf.Clamp01(profile.WingInk / 700f);
                    title = LocalizationManager.T("ability_card_bird");
                    effect = LocalizationManager.T("ability_description_bird");
                    hint = LocalizationManager.T("ability_control_bird");
                    accent = new Color(0.16f, 0.64f, 0.9f, 1f);
                    break;
                case Species.Turtle:
                    progress = 1f;
                    title = LocalizationManager.T("ability_card_turtle");
                    effect = LocalizationManager.T("ability_description_turtle");
                    hint = LocalizationManager.T("ability_control_turtle");
                    accent = new Color(0.24f, 0.62f, 0.34f, 1f);
                    break;
                case Species.Slime:
                    progress = Mathf.Clamp01(profile.SlimeInk / PlayerController2D.MaximumSlimeAbilityInk);
                    title = LocalizationManager.T("ability_card_slime");
                    effect = LocalizationManager.T("ability_description_slime");
                    hint = LocalizationManager.T("ability_control_slime");
                    accent = new Color(0.68f, 0.38f, 0.86f, 1f);
                    break;
                default:
                    progress = Mathf.Clamp01(profile.LegInk / 160f);
                    secondaryProgress = Mathf.Clamp01(profile.ArmInk / 280f);
                    title = LocalizationManager.T("ability_card_human");
                    effect = LocalizationManager.T("ability_description_human");
                    hint = LocalizationManager.T("ability_control_human");
                    accent = new Color(0.2f, 0.48f, 0.86f, 1f);
                    break;
            }

            if (abilityText != null)
            {
                abilityText.text = string.Empty;
                abilityText.gameObject.SetActive(false);
            }
            if (abilityTitleText != null) abilityTitleText.text = title;
            if (abilityEffectText != null) abilityEffectText.text = effect;
            if (abilityInkText != null)
            {
                abilityInkText.text = string.Empty;
                abilityInkText.gameObject.SetActive(false);
            }
            if (abilityLowText != null)
            {
                abilityLowText.gameObject.SetActive(false);
            }
            if (abilityHighText != null)
            {
                abilityHighText.gameObject.SetActive(false);
            }
            if (abilityHintText != null)
            {
                abilityHintText.text = hint;
            }
            if (abilityHeaderImage != null) abilityHeaderImage.color = accent;
            SetAbilityGaugeLayout(profile.Species);
            SetInkGauge(abilityGaugeFill, progress, false);
            if (abilityGaugeFill != null) abilityGaugeFill.color = accent;
            SetInkGauge(humanArmGaugeFill, secondaryProgress, false);
            if (humanArmGaugeFill != null) humanArmGaugeFill.color = new Color(0.94f, 0.42f, 0.2f, 1f);
        }

        private void SetAbilityGaugeLayout(Species species)
        {
            bool human = species == Species.Human;
            bool cat = species == Species.Cat;
            bool dual = human || cat;
            bool showPrimaryGauge = true;
            if (humanJumpGaugeLabel != null)
            {
                humanJumpGaugeLabel.gameObject.SetActive(showPrimaryGauge);
                string primaryGaugeKey = cat
                    ? "ability_cat_back_leg_gauge"
                    : human
                        ? "ability_human_jump_gauge"
                        : species == Species.Bird
                            ? "ability_bird_gauge"
                            : species == Species.Turtle
                                ? "ability_turtle_gauge"
                                : "ability_slime_ink_gauge";
                humanJumpGaugeLabel.text = LocalizationManager.T(primaryGaugeKey);
            }
            if (humanArmGaugeLabel != null)
            {
                humanArmGaugeLabel.gameObject.SetActive(dual);
                humanArmGaugeLabel.text = LocalizationManager.T(cat
                    ? "ability_cat_front_leg_gauge"
                    : "ability_human_arm_gauge");
            }
            if (humanArmGaugeFill != null) humanArmGaugeFill.transform.parent.gameObject.SetActive(dual);

            RectTransform gauge = abilityGaugeFill != null ? abilityGaugeFill.transform.parent as RectTransform : null;
            if (gauge == null)
            {
                return;
            }
            gauge.gameObject.SetActive(showPrimaryGauge);

            gauge.anchorMin = new Vector2(0f, 1f);
            gauge.anchorMax = new Vector2(0f, 1f);
            gauge.pivot = new Vector2(0f, 1f);
            gauge.anchoredPosition = new Vector2(68f, -73f);
            gauge.sizeDelta = new Vector2(194f, 14f);

            if (humanJumpGaugeLabel != null)
                humanJumpGaugeLabel.rectTransform.anchoredPosition = new Vector2(12f, -71f);
            if (humanArmGaugeLabel != null)
                humanArmGaugeLabel.rectTransform.anchoredPosition = new Vector2(12f, -97f);
            if (humanArmGaugeFill != null && humanArmGaugeFill.transform.parent is RectTransform secondaryGauge)
                secondaryGauge.anchoredPosition = new Vector2(68f, -99f);
        }

        private static void SetInkGauge(Image fill, float amount, bool over)
        {
            if (fill == null)
            {
                return;
            }

            float normalized = Mathf.Clamp01(amount);
            fill.color = over
                ? new Color(0.94f, 0.25f, 0.18f, 1f)
                : new Color(0.12f, 0.72f, 0.48f, 1f);
            fill.type = Image.Type.Simple;
            fill.fillAmount = 1f;
            RectTransform gaugeRect = fill.rectTransform;
            gaugeRect.anchorMin = Vector2.zero;
            gaugeRect.anchorMax = new Vector2(normalized, 1f);
            gaugeRect.pivot = new Vector2(0f, 0.5f);
            gaugeRect.offsetMin = Vector2.zero;
            gaugeRect.offsetMax = Vector2.zero;
        }

        private void UpdateToolButtons()
        {
            ResolveToolButtons();
            SetToolButtonVisual(penToolButton, toolMode == ToolMode.Pen, new Color(0.73f, 0.94f, 0.67f, 0.96f));
            SetToolButtonVisual(eraserToolButton, toolMode == ToolMode.Eraser, new Color(0.98f, 0.82f, 0.68f, 0.96f));
        }

        private void ResolveToolButtons()
        {
            if (drawPanel == null || (penToolButton != null && eraserToolButton != null))
            {
                return;
            }

            Button[] buttons = drawPanel.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (penToolButton == null && buttons[i].name == "PenToolButton")
                {
                    penToolButton = buttons[i];
                }
                else if (eraserToolButton == null && buttons[i].name == "EraserToolButton")
                {
                    eraserToolButton = buttons[i];
                }
            }
        }

        private static void SetToolButtonVisual(Button button, bool selected, Color baseColor)
        {
            if (button == null)
            {
                return;
            }

            Image image = button.GetComponent<Image>();
            Color shownColor = selected ? baseColor : new Color(0.92f, 0.91f, 0.87f, 1f);
            if (image != null)
            {
                DoodlePaperUi.Apply(image, shownColor);
            }

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.88f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.selectedColor = colors.highlightedColor;
            button.colors = colors;

            Outline outline = button.GetComponent<Outline>();
            if (outline == null)
            {
                outline = button.gameObject.AddComponent<Outline>();
                outline.effectDistance = new Vector2(2.5f, -2.5f);
            }

            if (DoodlePaperUi.IsApplied(image))
            {
                outline.enabled = false;
            }
            else
            {
                outline.enabled = true;
                outline.effectDistance = selected ? new Vector2(4f, -4f) : new Vector2(1f, -1f);
                outline.effectColor = selected
                    ? new Color(0.04f, 0.12f, 0.16f, 1f)
                    : new Color(0.2f, 0.18f, 0.14f, 0.42f);
            }

            Transform selectionBadge = button.transform.Find("SelectionBadge");
            if (selectionBadge != null)
            {
                selectionBadge.gameObject.SetActive(selected);
                selectionBadge.SetAsLastSibling();
            }

            Text label = button.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.fontStyle = FontStyle.Bold;
                label.color = new Color(0.12f, 0.1f, 0.08f, 1f);
            }
        }

        private void UpdateEraserCursor()
        {
            if (!active || toolMode != ToolMode.Eraser || drawArea == null || !TryGetDrawPoint(out Vector2 point))
            {
                if (eraserCursor != null)
                {
                    eraserCursor.SetActive(false);
                }

                return;
            }

            EnsureEraserCursor();
            RectTransform rect = eraserCursor.GetComponent<RectTransform>();
            rect.anchoredPosition = point;
            eraserCursor.SetActive(true);
            eraserCursor.transform.SetAsLastSibling();

            if (!Mathf.Approximately(eraserCursorRadius, eraserRadius))
            {
                eraserCursorRadius = eraserRadius;
                RebuildEraserCursorGeometry();
            }
        }

        private void EnsureEraserCursor()
        {
            if (eraserCursor != null)
            {
                return;
            }

            eraserCursor = new GameObject("EraserCursor");
            eraserCursor.transform.SetParent(drawArea, false);
            RectTransform rect = eraserCursor.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = Vector2.zero;
            eraserCursorRadius = -1f;
            RebuildEraserCursorGeometry();
        }

        private void RebuildEraserCursorGeometry()
        {
            if (eraserCursor == null)
            {
                return;
            }

            ClearRootChildren(eraserCursor.transform);
            const int segments = 36;
            Color color = new Color(0.08f, 0.08f, 0.08f, 0.78f);
            RectTransform cursorRoot = eraserCursor.GetComponent<RectTransform>();
            for (int i = 0; i < segments; i++)
            {
                float a0 = Mathf.PI * 2f * i / segments;
                float a1 = Mathf.PI * 2f * (i + 1) / segments;
                Vector2 p0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * eraserRadius;
                Vector2 p1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * eraserRadius;
                CreateUiSegment(UiSegmentStyle.EraserCursor, cursorRoot, p0, p1, 2.2f, color);
            }
        }

        private bool ValidateConnections(out string errorMessage)
        {
            errorMessage = string.Empty;

            if (currentSpecies != Species.Slime
                && (!TryGetBounds(BodyPart.Torso, out _) || CountDrawablePoints(drawings[BodyPart.Torso].Points) < 2))
            {
                errorMessage = LocalizationManager.T("msg_torso_needed");
                return false;
            }

            foreach (BodyPart part in GetCurrentParts())
            {
                IReadOnlyList<Vector2> rawPartPoints = drawings[part].Points;
                if (CountDrawablePoints(rawPartPoints) < 2)
                {
                    errorMessage = LocalizationManager.Format("msg_part_required", GetPartLabel(part));
                    return false;
                }

                if (part == BodyPart.Torso || currentSpecies == Species.Slime)
                {
                    continue;
                }

                if (!TryGetFirstDrawablePoint(rawPartPoints, out Vector2 startPoint))
                {
                    continue;
                }

                if (!IsCloseToRequiredStart(part, startPoint))
                {
                    errorMessage = LocalizationManager.Format("msg_part_must_start", GetPartLabel(part));
                    return false;
                }

                if (!TryGetPartConnectionPoint(part, rawPartPoints, out _))
                {
                    errorMessage = LocalizationManager.Format("msg_part_must_start", GetPartLabel(part));
                    return false;
                }
            }

            return true;
        }

        private bool ValidateInkBudget(out string errorMessage)
        {
            return ValidateInkBudget(GetTotalInk(), out errorMessage);
        }

        private bool ValidateInkBudget(float localInk, out string errorMessage)
        {
            if (localInk > maxInk + 0.01f)
            {
                errorMessage = LocalizationManager.Format("msg_personal_ink_over", localInk, maxInk, Mathf.Ceil(localInk - maxInk));
                return false;
            }

            int playerCount = ResolveInkBudgetPlayerCount();
            float otherConfirmedInk = ResolveOtherConfirmedInk();
            float teamLimit = CalculateTeamInkLimit(playerCount);
            float projectedTeamInk = otherConfirmedInk + localInk;
            if (projectedTeamInk > teamLimit + 0.01f)
            {
                errorMessage = LocalizationManager.Format("msg_team_ink_over", projectedTeamInk, teamLimit, Mathf.Ceil(projectedTeamInk - teamLimit));
                return false;
            }

            errorMessage = string.Empty;
            return true;
        }

        private void ResolveDecideButton()
        {
            if (decideButton != null) return;
            decideButton = FindRect("DecideButton")?.GetComponent<Button>();
        }

        private int ResolveInkBudgetPlayerCount()
        {
            if (stageManager != null)
            {
                return stageManager.GetInkBudgetPlayerCount();
            }
            return onlineManager != null ? onlineManager.GetInkBudgetPlayerCount() : 1;
        }

        private float ResolveOtherConfirmedInk()
        {
            if (stageManager != null)
            {
                return stageManager.GetConfirmedInkExcludingActivePlayer(
                    independentLocalSession ? localSessionPlayer : stageManager.ActivePlayerController);
            }
            return onlineManager != null ? onlineManager.GetConfirmedInkExcludingLocal() : 0f;
        }

        private void RefreshConnectionMessage()
        {
            if (!active)
            {
                return;
            }

            if (!CanConfirmCurrentSpecies())
            {
                SetMessage(LocalizationManager.Format(
                    "draw_species_swap_hint",
                    LocalizationManager.T(StageSpeciesRules.GetSpeciesLocalizationKey(currentSpecies))),
                    true);
                return;
            }

            if (!ValidateInkBudget(out string inkError))
            {
                SetMessage(inkError, true);
                return;
            }

            if (currentPart == BodyPart.Torso || currentSpecies == Species.Slime)
            {
                SetMessage(string.Empty);
                return;
            }

            IReadOnlyList<Vector2> current = drawings[currentPart].Points;
            if (!TryGetFirstDrawablePoint(current, out Vector2 currentStart))
            {
                SetMessage(LocalizationManager.Format("msg_start_near", GetPartLabel(currentPart)));
                return;
            }

            if (currentSpecies != Species.Slime
                && (!TryGetBounds(BodyPart.Torso, out _) || CountDrawablePoints(drawings[BodyPart.Torso].Points) < 2))
            {
                SetMessage(LocalizationManager.T("msg_draw_torso_first"));
                return;
            }

            bool connected = IsCloseToRequiredStart(currentPart, currentStart);
            SetMessage(connected
                ? LocalizationManager.Format("msg_connected", GetPartLabel(currentPart))
                : LocalizationManager.Format("msg_not_connected", GetPartLabel(currentPart)));
        }

        private void SetMessage(string message, bool alarm = false)
        {
            bool showAlarm = active && alarm && !string.IsNullOrEmpty(message);
            if (showAlarm)
            {
                // Validation failures used to be replaced immediately by the
                // normal connection hint that runs after the same button input.
                // Keep the actionable warning readable even while offline play
                // is paused; unscaled time also behaves consistently online.
                validationAlarmUntil = Time.unscaledTime + ValidationAlarmDisplaySeconds;
            }
            else if (active && validationAlarmUntil > Time.unscaledTime)
            {
                return;
            }
            else
            {
                validationAlarmUntil = 0f;
            }

            EnsureValidationBanner();
            if (messageText != null)
            {
                messageText.text = message;
                messageText.color = alarm ? new Color(0.82f, 0.12f, 0.08f) : Color.black;
                messageText.fontStyle = alarm ? FontStyle.Bold : FontStyle.Normal;
                // Alarm text belongs in the dedicated banner. Keeping the legacy
                // lower label visible duplicates the same warning below the box.
                messageText.gameObject.SetActive(showAlarm && validationBanner == null);
            }

            if (validationBannerText != null)
            {
                validationBannerText.text = showAlarm ? message : string.Empty;
            }
            if (validationBanner != null)
            {
                validationBanner.SetActive(showAlarm);
                if (showAlarm) validationBanner.transform.SetAsLastSibling();
            }
        }

        private void EnsureStartPointHint()
        {
            if (startPointHintText != null || drawPanel == null)
            {
                return;
            }

            Transform existing = drawPanel.transform.Find("DrawStartPointHint");
            if (existing != null)
            {
                startPointHintText = existing.GetComponent<Text>();
            }

            if (startPointHintText == null)
            {
                GameObject hintObject = new GameObject(
                    "DrawStartPointHint",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Text));
                hintObject.transform.SetParent(drawPanel.transform, false);
                startPointHintText = hintObject.GetComponent<Text>();
            }

            Text template = messageText != null ? messageText : drawPanel.GetComponentInChildren<Text>(true);
            startPointHintText.font = template != null
                ? template.font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            startPointHintText.fontSize = 14;
            startPointHintText.alignment = TextAnchor.MiddleCenter;
            startPointHintText.color = new Color(0.45f, 0.23f, 0.12f, 0.95f);
            startPointHintText.horizontalOverflow = HorizontalWrapMode.Wrap;
            startPointHintText.verticalOverflow = VerticalWrapMode.Truncate;
            startPointHintText.resizeTextForBestFit = true;
            startPointHintText.resizeTextMinSize = 10;
            startPointHintText.resizeTextMaxSize = 14;
            startPointHintText.raycastTarget = false;
            startPointHintText.gameObject.SetActive(false);
        }

        private void LayoutStartPointHint(
            float workspaceCenterX,
            float workspaceCenterY,
            float visibleWorkspaceSize)
        {
            EnsureStartPointHint();
            if (startPointHintText == null)
            {
                return;
            }

            RectTransform rect = startPointHintText.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(
                workspaceCenterX,
                workspaceCenterY - visibleWorkspaceSize * 0.5f - 4f);
            rect.sizeDelta = new Vector2(Mathf.Max(180f, visibleWorkspaceSize + 20f), 24f);
        }

        private void ShowStartPointHint()
        {
            EnsureStartPointHint();
            if (startPointHintText == null)
            {
                return;
            }

            startPointHintText.text = LocalizationManager.Format("msg_start_at_marker", GetPartLabel(currentPart));
            startPointHintText.gameObject.SetActive(true);
            startPointHintText.transform.SetAsLastSibling();
            startPointHintUntil = Time.unscaledTime + StartPointHintDisplaySeconds;
        }

        private void HideStartPointHint()
        {
            startPointHintUntil = 0f;
            if (startPointHintText != null)
            {
                startPointHintText.gameObject.SetActive(false);
            }
        }

        private void EnsureValidationBanner()
        {
            if (validationBanner != null || drawPanel == null) return;
            Transform existing = drawPanel.transform.Find("DrawValidationBanner");
            if (existing != null)
            {
                validationBanner = existing.gameObject;
                validationBannerText = existing.GetComponentInChildren<Text>(true);
                Image existingBackground = existing.GetComponent<Image>();
                if (existingBackground != null) existingBackground.raycastTarget = false;
                if (validationBannerText != null) validationBannerText.raycastTarget = false;
                return;
            }

            validationBanner = new GameObject(
                "DrawValidationBanner",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            validationBanner.transform.SetParent(drawPanel.transform, false);
            RectTransform bannerRect = validationBanner.GetComponent<RectTransform>();
            bannerRect.anchorMin = new Vector2(0.5f, 1f);
            bannerRect.anchorMax = new Vector2(0.5f, 1f);
            bannerRect.pivot = new Vector2(0.5f, 1f);
            bannerRect.anchoredPosition = new Vector2(0f, -4f);
            bannerRect.sizeDelta = new Vector2(760f, 42f);

            Image background = validationBanner.GetComponent<Image>();
            DoodlePaperUi.Apply(background, new Color(1f, 0.88f, 0.82f, 0.98f));
            background.raycastTarget = false;
            Outline backgroundOutline = validationBanner.AddComponent<Outline>();
            backgroundOutline.enabled = false;

            GameObject textObject = new GameObject(
                "ValidationMessage",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Text));
            textObject.transform.SetParent(validationBanner.transform, false);
            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(16f, 3f);
            textRect.offsetMax = new Vector2(-16f, -3f);
            validationBannerText = textObject.GetComponent<Text>();
            validationBannerText.font = messageText != null && messageText.font != null
                ? messageText.font
                : DoodleRuntimeAssets.HandwrittenFont;
            validationBannerText.fontSize = 17;
            validationBannerText.fontStyle = FontStyle.Bold;
            validationBannerText.alignment = TextAnchor.MiddleCenter;
            validationBannerText.horizontalOverflow = HorizontalWrapMode.Wrap;
            validationBannerText.verticalOverflow = VerticalWrapMode.Truncate;
            validationBannerText.color = new Color(0.68f, 0.06f, 0.06f);
            validationBannerText.raycastTarget = false;
            Outline textOutline = textObject.AddComponent<Outline>();
            textOutline.effectColor = new Color(1f, 1f, 1f, 0.75f);
            textOutline.effectDistance = new Vector2(1f, -1f);
            validationBanner.SetActive(false);
            ApplyResponsiveWorkspaceLayout();
            stageOverlay?.RegisterValidationBanner(validationBanner.transform as RectTransform);
        }

        private void SetPartSegmentVisibility()
        {
            foreach (KeyValuePair<BodyPart, PartDrawing> pair in drawings)
            {
                bool visible = pair.Key == currentPart;
                for (int i = 0; i < pair.Value.LineSegments.Count; i++)
                {
                    if (pair.Value.LineSegments[i] != null)
                    {
                        pair.Value.LineSegments[i].SetActive(visible);
                    }
                }
            }
        }

        private void UpdateConnectionMarker()
        {
            if (drawArea == null)
            {
                return;
            }

            EnsureConnectionMarker();
            bool show = active && currentSpecies != Species.Slime && currentPart != BodyPart.Torso;
            connectionMarker.SetActive(show);

            if (!show)
            {
                return;
            }

            RectTransform rect = connectionMarker.GetComponent<RectTransform>();
            rect.anchoredPosition = GetRequiredLocalStartPoint(currentPart);

            Image image = connectionMarker.GetComponent<Image>();
            image.color = GetPartColor();
        }

        private void EnsureConnectionMarker()
        {
            if (connectionMarker != null)
            {
                return;
            }

            connectionMarker = new GameObject("ConnectionStartMarker");
            connectionMarker.transform.SetParent(drawArea, false);

            Image image = connectionMarker.AddComponent<Image>();
            image.color = Color.white;
            image.raycastTarget = false;

            RectTransform rect = image.rectTransform;
            rect.sizeDelta = new Vector2(22f, 22f);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        private static Vector2[] Segment(Vector2 start, Vector2 end)
        {
            return new[] { start, end };
        }

        public static bool IsBreakPoint(Vector2 point)
        {
            return float.IsNaN(point.x) || float.IsNaN(point.y);
        }

        private static bool TryGetFirstDrawablePoint(IReadOnlyList<Vector2> points, out Vector2 point)
        {
            for (int i = 0; i < points.Count; i++)
            {
                if (!IsBreakPoint(points[i]))
                {
                    point = points[i];
                    return true;
                }
            }

            point = Vector2.zero;
            return false;
        }

        private static int CountDrawablePoints(IReadOnlyList<Vector2> points)
        {
            int count = 0;
            for (int i = 0; i < points.Count; i++)
            {
                if (!IsBreakPoint(points[i]))
                {
                    count++;
                }
            }

            return count;
        }

        private bool TryGetBounds(BodyPart part, out Rect bounds)
        {
            return TryGetBounds(drawings[part].Points, out bounds);
        }

        private static bool TryGetBounds(IReadOnlyList<Vector2> points, out Rect bounds)
        {
            bool found = false;
            float minX = 0f;
            float maxX = 0f;
            float minY = 0f;
            float maxY = 0f;

            for (int i = 0; i < points.Count; i++)
            {
                Vector2 point = points[i];
                if (IsBreakPoint(point))
                {
                    continue;
                }

                if (!found)
                {
                    minX = maxX = point.x;
                    minY = maxY = point.y;
                    found = true;
                }
                else
                {
                    minX = Mathf.Min(minX, point.x);
                    maxX = Mathf.Max(maxX, point.x);
                    minY = Mathf.Min(minY, point.y);
                    maxY = Mathf.Max(maxY, point.y);
                }
            }

            bounds = found ? Rect.MinMaxRect(minX, minY, maxX, maxY) : new Rect();
            return found;
        }

        private bool TryGetTorsoConnectionPoint(BodyPart part, out Vector2 point)
        {
            point = Vector2.zero;
            if (!TryGetBounds(BodyPart.Torso, out Rect torso))
            {
                return false;
            }

            float centerX = (torso.xMin + torso.xMax) * 0.5f;
            float centerY = (torso.yMin + torso.yMax) * 0.5f;
            float lowerLeftX = Mathf.Lerp(torso.xMin, torso.xMax, 0.25f);
            float lowerRightX = Mathf.Lerp(torso.xMin, torso.xMax, 0.75f);

            if (currentSpecies == Species.Cat)
            {
                float frontX = Mathf.Lerp(torso.xMin, torso.xMax, IsCharacterMirrored ? 0.28f : 0.72f);
                float backX = Mathf.Lerp(torso.xMin, torso.xMax, IsCharacterMirrored ? 0.72f : 0.28f);
                switch (part)
                {
                    case BodyPart.Head:
                        point = new Vector2(IsCharacterMirrored ? torso.xMin : torso.xMax, centerY);
                        return true;
                    case BodyPart.Tail:
                        point = new Vector2(IsCharacterMirrored ? torso.xMax : torso.xMin, centerY);
                        return true;
                    case BodyPart.LeftFrontLeg:
                        point = new Vector2(frontX - 14f, torso.yMin);
                        return true;
                    case BodyPart.RightFrontLeg:
                        point = new Vector2(frontX + 14f, torso.yMin);
                        return true;
                    case BodyPart.LeftBackLeg:
                        point = new Vector2(backX - 14f, torso.yMin);
                        return true;
                    case BodyPart.RightBackLeg:
                        point = new Vector2(backX + 14f, torso.yMin);
                        return true;
                }
            }

            if (currentSpecies == Species.Turtle && part == BodyPart.Head)
            {
                point = new Vector2(IsCharacterMirrored ? torso.xMin : torso.xMax, centerY);
                return true;
            }

            switch (part)
            {
                case BodyPart.Head:
                    point = new Vector2(centerX, torso.yMax);
                    return true;
                case BodyPart.LeftArm:
                case BodyPart.LeftFrontLeg:
                case BodyPart.LeftWing:
                    point = new Vector2(torso.xMin, centerY);
                    return true;
                case BodyPart.RightArm:
                case BodyPart.RightFrontLeg:
                case BodyPart.RightWing:
                    point = new Vector2(torso.xMax, centerY);
                    return true;
                case BodyPart.LeftLeg:
                case BodyPart.LeftBackLeg:
                    point = new Vector2(lowerLeftX, torso.yMin);
                    return true;
                case BodyPart.RightLeg:
                case BodyPart.RightBackLeg:
                    point = new Vector2(lowerRightX, torso.yMin);
                    return true;
                case BodyPart.Tail:
                case BodyPart.TailFeather:
                    point = new Vector2(centerX, torso.yMin);
                    return true;
                default:
                    return false;
            }
        }

        private bool TryGetPartConnectionPoint(BodyPart part, IReadOnlyList<Vector2> points, out Vector2 point)
        {
            point = Vector2.zero;
            if (!TryGetBounds(points, out Rect bounds))
            {
                return false;
            }

            if (currentSpecies == Species.Cat)
            {
                switch (part)
                {
                    case BodyPart.Head:
                        return TryGetEdgeCenter(points, IsCharacterMirrored ? PartEdge.Right : PartEdge.Left, out point);
                    case BodyPart.Tail:
                        return TryGetEdgeCenter(points, IsCharacterMirrored ? PartEdge.Left : PartEdge.Right, out point);
                    case BodyPart.LeftFrontLeg:
                    case BodyPart.RightFrontLeg:
                    case BodyPart.LeftBackLeg:
                    case BodyPart.RightBackLeg:
                        return TryGetEdgeCenter(points, PartEdge.Top, out point);
                }
            }

            if (currentSpecies == Species.Turtle && part == BodyPart.Head)
            {
                return TryGetEdgeCenter(points, IsCharacterMirrored ? PartEdge.Right : PartEdge.Left, out point);
            }

            switch (part)
            {
                case BodyPart.Head:
                    return TryGetEdgeCenter(points, PartEdge.Bottom, out point);
                case BodyPart.LeftArm:
                case BodyPart.LeftWing:
                    return TryGetEdgeCenter(points, PartEdge.Right, out point);
                case BodyPart.RightArm:
                case BodyPart.RightWing:
                    return TryGetEdgeCenter(points, PartEdge.Left, out point);
                case BodyPart.LeftLeg:
                case BodyPart.RightLeg:
                case BodyPart.LeftFrontLeg:
                case BodyPart.RightFrontLeg:
                case BodyPart.LeftBackLeg:
                case BodyPart.RightBackLeg:
                case BodyPart.Tail:
                case BodyPart.TailFeather:
                    return TryGetEdgeCenter(points, PartEdge.Top, out point);
                default:
                    return TryGetFirstDrawablePoint(points, out point);
            }
        }

        private enum PartEdge
        {
            Left,
            Right,
            Top,
            Bottom
        }

        private static bool TryGetEdgeCenter(IReadOnlyList<Vector2> points, PartEdge edge, out Vector2 center)
        {
            center = Vector2.zero;
            if (!TryGetBounds(points, out Rect bounds))
            {
                return false;
            }

            float target = edge switch
            {
                PartEdge.Left => bounds.xMin,
                PartEdge.Right => bounds.xMax,
                PartEdge.Top => bounds.yMax,
                PartEdge.Bottom => bounds.yMin,
                _ => 0f
            };
            float tolerance = Mathf.Max(2f, Mathf.Max(bounds.width, bounds.height) * 0.08f);
            Vector2 sum = Vector2.zero;
            int count = 0;

            for (int i = 0; i < points.Count; i++)
            {
                Vector2 candidate = points[i];
                if (IsBreakPoint(candidate))
                {
                    continue;
                }

                float value = edge == PartEdge.Left || edge == PartEdge.Right ? candidate.x : candidate.y;
                if (Mathf.Abs(value - target) <= tolerance)
                {
                    sum += candidate;
                    count++;
                }
            }

            if (count > 0)
            {
                center = sum / count;
                return true;
            }

            switch (edge)
            {
                case PartEdge.Left:
                    center = new Vector2(bounds.xMin, bounds.center.y);
                    return true;
                case PartEdge.Right:
                    center = new Vector2(bounds.xMax, bounds.center.y);
                    return true;
                case PartEdge.Top:
                    center = new Vector2(bounds.center.x, bounds.yMax);
                    return true;
                case PartEdge.Bottom:
                    center = new Vector2(bounds.center.x, bounds.yMin);
                    return true;
                default:
                    return false;
            }
        }

        private Vector2 ToPreviewPoint(BodyPart part, Vector2 drawPoint)
        {
            if (IsBreakPoint(drawPoint))
            {
                return drawPoint;
            }

            Vector2 point = (GetRawAssembledPoint(part, drawPoint) + GetBodyAnchorOffset())
                * GetGameplayCoordinateScale(currentSpecies)
                * previewScale;
            return point * previewContentScale + previewContentOffset;
        }

        private void UpdatePreviewFit()
        {
            previewContentScale = 1f;
            previewContentOffset = Vector2.zero;
            if (previewRoot == null)
            {
                return;
            }

            bool found = false;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            Vector2 bodyOffset = GetBodyAnchorOffset();
            float speciesScale = GetGameplayCoordinateScale(currentSpecies) * previewScale;
            foreach (BodyPart part in GetCurrentParts())
            {
                IReadOnlyList<Vector2> points = drawings[part].Points;
                for (int i = 0; i < points.Count; i++)
                {
                    if (IsBreakPoint(points[i]))
                    {
                        continue;
                    }

                    Vector2 point = (GetRawAssembledPoint(part, points[i]) + bodyOffset) * speciesScale;
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                    found = true;
                }
            }

            if (!found)
            {
                return;
            }

            Vector2 contentSize = max - min;
            const float safePadding = 24f;
            float availableWidth = Mathf.Max(1f, previewRoot.rect.width - safePadding * 2f);
            float availableHeight = Mathf.Max(1f, previewRoot.rect.height - safePadding * 2f);
            float fitX = contentSize.x > 0.01f ? availableWidth / contentSize.x : 1f;
            float fitY = contentSize.y > 0.01f ? availableHeight / contentSize.y : 1f;
            previewContentScale = Mathf.Min(1f, fitX, fitY);
            previewContentOffset = -(min + max) * 0.5f * previewContentScale;
        }

        private static float GetGameplayCoordinateScale(Species species)
        {
            return species == Species.Turtle
                ? TurtleGameplayCoordinateScale
                : species == Species.Slime
                    ? SlimeGameplayCoordinateScale
                    : 1f;
        }

        private Vector2 GetRawAssembledPoint(BodyPart part, Vector2 drawPoint)
        {
            if (IsBreakPoint(drawPoint))
            {
                return drawPoint;
            }

            if (currentSpecies != Species.Slime
                && part != BodyPart.Torso
                && TryGetPartConnectionPoint(part, drawings[part].Points, out Vector2 sourceConnection)
                && TryGetTorsoConnectionPoint(part, out Vector2 targetConnection))
            {
                return drawPoint + targetConnection - sourceConnection;
            }

            return drawPoint;
        }

        private bool TryGetRawAssemblyBounds(out Rect bounds)
        {
            bool found = false;
            float minX = 0f;
            float maxX = 0f;
            float minY = 0f;
            float maxY = 0f;

            foreach (BodyPart part in GetCurrentParts())
            {
                IReadOnlyList<Vector2> points = drawings[part].Points;
                for (int i = 0; i < points.Count; i++)
                {
                    if (IsBreakPoint(points[i]))
                    {
                        continue;
                    }

                    Vector2 point = GetRawAssembledPoint(part, points[i]);
                    if (!found)
                    {
                        minX = maxX = point.x;
                        minY = maxY = point.y;
                        found = true;
                    }
                    else
                    {
                        minX = Mathf.Min(minX, point.x);
                        maxX = Mathf.Max(maxX, point.x);
                        minY = Mathf.Min(minY, point.y);
                        maxY = Mathf.Max(maxY, point.y);
                    }
                }
            }

            bounds = found ? Rect.MinMaxRect(minX, minY, maxX, maxY) : new Rect();
            return found;
        }

        private bool TryGetRawPartBounds(BodyPart part, out Rect bounds)
        {
            bool found = false;
            float minX = 0f;
            float maxX = 0f;
            float minY = 0f;
            float maxY = 0f;

            if (!drawings.TryGetValue(part, out PartDrawing drawing))
            {
                bounds = new Rect();
                return false;
            }

            for (int i = 0; i < drawing.Points.Count; i++)
            {
                if (IsBreakPoint(drawing.Points[i]))
                {
                    continue;
                }

                Vector2 point = GetRawAssembledPoint(part, drawing.Points[i]);
                if (!found)
                {
                    minX = maxX = point.x;
                    minY = maxY = point.y;
                    found = true;
                }
                else
                {
                    minX = Mathf.Min(minX, point.x);
                    maxX = Mathf.Max(maxX, point.x);
                    minY = Mathf.Min(minY, point.y);
                    maxY = Mathf.Max(maxY, point.y);
                }
            }

            bounds = found ? Rect.MinMaxRect(minX, minY, maxX, maxY) : new Rect();
            return found;
        }

        private bool CanStartStroke(Vector2 point, out Vector2 startPoint)
        {
            startPoint = point;
            if (currentSpecies == Species.Slime || currentPart == BodyPart.Torso || CountDrawablePoints(drawings[currentPart].Points) > 0)
            {
                return true;
            }

            Vector2 required = GetRequiredLocalStartPoint(currentPart);
            if (Vector2.Distance(point, required) > startPointSnapRadius)
            {
                return false;
            }

            startPoint = required;
            return true;
        }

        private bool IsCloseToRequiredStart(BodyPart part, Vector2 point)
        {
            return Vector2.Distance(point, GetRequiredLocalStartPoint(part)) <= startPointSnapRadius;
        }

        private Vector2 GetRequiredLocalStartPoint(BodyPart part)
        {
            switch (part)
            {
                case BodyPart.Head:
                    return currentSpecies == Species.Cat || currentSpecies == Species.Turtle
                        ? new Vector2((IsCharacterMirrored ? 115f : -115f) / GetGameplayCoordinateScale(currentSpecies), 0f)
                        : new Vector2(0f, -70f);
                case BodyPart.LeftArm:
                case BodyPart.LeftWing:
                    return new Vector2(115f, 0f);
                case BodyPart.RightArm:
                case BodyPart.RightWing:
                    return new Vector2(-115f, 0f);
                case BodyPart.LeftLeg:
                case BodyPart.RightLeg:
                case BodyPart.LeftFrontLeg:
                case BodyPart.RightFrontLeg:
                case BodyPart.LeftBackLeg:
                case BodyPart.RightBackLeg:
                    return new Vector2(0f, 70f);
                case BodyPart.Tail:
                    return currentSpecies == Species.Cat ? new Vector2(IsCharacterMirrored ? -115f : 115f, 0f) : new Vector2(0f, 70f);
                case BodyPart.TailFeather:
                    return new Vector2(0f, 70f);
                default:
                    return Vector2.zero;
            }
        }

        private static GameObject CreateUiSegment(
            UiSegmentStyle style,
            RectTransform parent,
            Vector2 start,
            Vector2 end,
            float width,
            Color color)
        {
            string name = style switch
            {
                UiSegmentStyle.Ink => "InkSegment",
                UiSegmentStyle.GameplayPreview => "PreviewSegment",
                UiSegmentStyle.EraserCursor => "EraserCursorRing",
                _ => "UiSegment"
            };
            GameObject segment = new GameObject(name);
            segment.transform.SetParent(parent, false);

            Image image = segment.AddComponent<Image>();
            image.raycastTarget = false;

            RectTransform rect = image.rectTransform;
            Vector2 delta = end - start;
            float noise = Hash01(start.x * 12.1f + start.y * 7.7f + end.x * 3.9f + end.y * 5.1f);
            bool pencilStroke = style == UiSegmentStyle.Ink;
            bool gameplayPreviewStroke = style == UiSegmentStyle.GameplayPreview;
            float widthJitter = Mathf.Lerp(0.72f, 1.08f, noise);
            Vector2 normal = delta.sqrMagnitude > 0.001f ? new Vector2(-delta.y, delta.x).normalized : Vector2.up;
            Color jitteredColor = color;
            jitteredColor.a *= pencilStroke
                ? Mathf.Lerp(0.42f, 0.68f, noise)
                : gameplayPreviewStroke ? 1f : Mathf.Lerp(0.82f, 1f, noise);
            image.color = jitteredColor;
            float baseWidth = pencilStroke ? width * 0.5f : width;
            float lengthScale = gameplayPreviewStroke ? 1f : Mathf.Lerp(0.98f, 1.01f, noise);
            float appliedWidthJitter = gameplayPreviewStroke ? 1f : widthJitter;
            float normalOffset = gameplayPreviewStroke ? 0f : Mathf.Lerp(-0.8f, 0.8f, noise);
            rect.sizeDelta = new Vector2(delta.magnitude * lengthScale, baseWidth * appliedWidthJitter);
            rect.anchoredPosition = (start + end) * 0.5f + normal * normalOffset;
            rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);

            if (pencilStroke && delta.magnitude > 8f)
            {
                const int fibers = 5;
                for (int i = 0; i < fibers; i++)
                {
                    float fiberNoise = Hash01(noise * 97f + i * 13.37f);
                    GameObject fiber = new GameObject("PencilFiber");
                    fiber.transform.SetParent(segment.transform, false);
                    Image fiberImage = fiber.AddComponent<Image>();
                    fiberImage.raycastTarget = false;
                    Color fiberColor = color;
                    fiberColor.a *= Mathf.Lerp(0.16f, 0.34f, fiberNoise);
                    fiberImage.color = fiberColor;
                    RectTransform fiberRect = fiberImage.rectTransform;
                    fiberRect.anchorMin = new Vector2(0.5f, 0.5f);
                    fiberRect.anchorMax = new Vector2(0.5f, 0.5f);
                    fiberRect.pivot = new Vector2(0.5f, 0.5f);
                    fiberRect.anchoredPosition = new Vector2(
                        Mathf.Lerp(-1.2f, 1.2f, Hash01(fiberNoise * 23f)),
                        Mathf.Lerp(-width * 0.38f, width * 0.38f, fiberNoise));
                    fiberRect.sizeDelta = new Vector2(delta.magnitude * Mathf.Lerp(0.72f, 1.02f, fiberNoise), Mathf.Max(0.7f, width * Mathf.Lerp(0.1f, 0.2f, fiberNoise)));
                    fiberRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-1.8f, 1.8f, Hash01(fiberNoise * 47f)));
                }
            }

            if (!pencilStroke && !gameplayPreviewStroke && delta.magnitude > 12f)
            {
                GameObject ghost = new GameObject("HandDrawnGhost");
                ghost.transform.SetParent(segment.transform, false);
                Image ghostImage = ghost.AddComponent<Image>();
                ghostImage.raycastTarget = false;
                Color ghostColor = color;
                ghostColor.a *= 0.24f;
                ghostImage.color = ghostColor;
                RectTransform ghostRect = ghostImage.rectTransform;
                ghostRect.anchorMin = new Vector2(0.5f, 0.5f);
                ghostRect.anchorMax = new Vector2(0.5f, 0.5f);
                ghostRect.pivot = new Vector2(0.5f, 0.5f);
                ghostRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-1.4f, 1.4f, Hash01(noise * 41f)));
                ghostRect.sizeDelta = new Vector2(delta.magnitude * 0.98f, Mathf.Max(1f, width * 0.38f));
            }

            return segment;
        }

        private static float Hash01(float value)
        {
            return Mathf.Repeat(Mathf.Sin(value) * 43758.5453f, 1f);
        }

        private Color GetPartColor()
        {
            if (bodyBuilder != null)
            {
                return bodyBuilder.PlayerColor;
            }

            return PlayerColorPalette.GetColor(0);
        }

        private float GetGameplayPreviewStrokeWidth(float sourceStrokeWidth)
        {
            float fitScale = previewScale * previewContentScale;
            if (bodyBuilder != null)
            {
                return bodyBuilder.GetRuntimeStrokeWidthInDrawingUnits(sourceStrokeWidth)
                    * fitScale;
            }

            // Scene initialization can briefly build the UI before the gameplay
            // BodyBuilder reference is assigned. Keep that pass proportional too.
            return previewLineWidth * sourceStrokeWidth / DefaultBrushWidth
                * previewContentScale;
        }

        private void InitializeDrawings()
        {
            mirroredSpecies.Clear();
            mirrorUndoState = null;
            drawings.Clear();
            speciesDrawings.Clear();

            foreach (Species species in System.Enum.GetValues(typeof(Species)))
            {
                speciesDrawings.Add(species, CreateDrawingSet(species));
            }

            UseSpeciesDrawings(currentSpecies);
        }

        private Dictionary<BodyPart, PartDrawing> CreateDrawingSet(Species species)
        {
            Dictionary<BodyPart, PartDrawing> set = new Dictionary<BodyPart, PartDrawing>();
            foreach (BodyPart part in GetAllParts())
            {
                set.Add(part, new PartDrawing());
            }

            Dictionary<BodyPart, PartDrawing> previous = new Dictionary<BodyPart, PartDrawing>(drawings);
            drawings.Clear();
            foreach (KeyValuePair<BodyPart, PartDrawing> pair in set)
            {
                drawings.Add(pair.Key, pair.Value);
            }

            BuildDefaultBody(species);

            drawings.Clear();
            foreach (KeyValuePair<BodyPart, PartDrawing> pair in previous)
            {
                drawings.Add(pair.Key, pair.Value);
            }

            return set;
        }

        private void UseSpeciesDrawings(Species species)
        {
            drawings.Clear();
            Dictionary<BodyPart, PartDrawing> set = speciesDrawings[species];
            foreach (KeyValuePair<BodyPart, PartDrawing> pair in set)
            {
                drawings.Add(pair.Key, pair.Value);
            }
        }

        private void EnsureInitialized()
        {
            if (initialized)
            {
                return;
            }

            InitializeDrawings();
            initialized = true;
            if (SteamAchievements.Enabled) achievementDefaultDrawing = CreateState();
            SnapSpeciesConnectionStarts();
            RebuildAllVisuals();
            DrawingState autoSave = CharacterDrawingPresetStore.LoadAuto();
            if (autoSave != null)
            {
                LoadState(autoSave, false);
            }
        }

        private void BuildDefaultBody(Species species)
        {
            if (species == Species.Slime)
            {
                SetDefaultPart(BodyPart.SlimeBody, new[]
                {
                    new Vector2(-88f, 0f),
                    new Vector2(-72f, 34f),
                    new Vector2(-35f, 56f),
                    new Vector2(22f, 58f),
                    new Vector2(68f, 35f),
                    new Vector2(92f, 0f),
                    new Vector2(72f, -35f),
                    new Vector2(25f, -56f),
                    new Vector2(-35f, -54f),
                    new Vector2(-76f, -32f),
                    new Vector2(-88f, 0f)
                }, 1f / SlimeGameplayCoordinateScale);
                return;
            }

            if (species == Species.Cat)
            {
                SetDefaultPart(BodyPart.Torso, new[]
                {
                    new Vector2(-85f, 40f),
                    new Vector2(85f, 40f),
                    new Vector2(85f, -35f),
                    new Vector2(-85f, -35f),
                    new Vector2(-85f, 40f)
                });
                SetDefaultPart(BodyPart.Head, new[]
                {
                    new Vector2(-115f, 0f),
                    new Vector2(-95f, 18f),
                    new Vector2(-72f, 48f),
                    new Vector2(-55f, 22f),
                    new Vector2(-12f, 28f),
                    new Vector2(22f, 24f),
                    new Vector2(42f, 50f),
                    new Vector2(52f, 16f),
                    new Vector2(48f, -6f),
                    new Vector2(30f, -28f),
                    new Vector2(-18f, -32f),
                    new Vector2(-70f, -24f),
                    new Vector2(-100f, -12f),
                    new Vector2(-115f, 0f)
                });
                SetDefaultPart(BodyPart.LeftFrontLeg, new[] { new Vector2(0f, 70f), new Vector2(0f, -58f) });
                SetDefaultPart(BodyPart.RightFrontLeg, new[] { new Vector2(0f, 70f), new Vector2(0f, -58f) });
                SetDefaultPart(BodyPart.LeftBackLeg, new[] { new Vector2(0f, 70f), new Vector2(0f, -62f) });
                SetDefaultPart(BodyPart.RightBackLeg, new[] { new Vector2(0f, 70f), new Vector2(0f, -62f) });
                SetDefaultPart(BodyPart.Tail, new[] { new Vector2(115f, 0f), new Vector2(45f, 60f), new Vector2(-55f, 40f), new Vector2(-70f, 15f) });
                return;
            }

            if (species == Species.Turtle)
            {
                SetDefaultPart(BodyPart.Torso, new[]
                {
                    new Vector2(-105f, 0f),
                    new Vector2(-78f, 52f),
                    new Vector2(35f, 68f),
                    new Vector2(100f, 28f),
                    new Vector2(105f, -18f),
                    new Vector2(35f, -62f),
                    new Vector2(-78f, -48f),
                    new Vector2(-105f, 0f),
                    new Vector2(100f, 28f),
                    new Vector2(-78f, -48f),
                    new Vector2(35f, 68f),
                    new Vector2(35f, -62f)
                }, 1f / TurtleGameplayCoordinateScale);
                SetDefaultPart(BodyPart.Head, new[]
                {
                    new Vector2(-115f, 0f), new Vector2(-82f, 30f),
                    new Vector2(-36f, 22f), new Vector2(-22f, 0f),
                    new Vector2(-36f, -22f), new Vector2(-82f, -30f),
                    new Vector2(-115f, 0f)
                }, 1f / TurtleGameplayCoordinateScale);
                return;
            }

            SetDefaultPart(BodyPart.Torso, new[]
            {
                new Vector2(0f, 70f),
                new Vector2(-35f, 70f),
                new Vector2(-35f, -70f),
                new Vector2(35f, -70f),
                new Vector2(35f, 70f),
                new Vector2(0f, 70f)
            });

            SetDefaultPart(BodyPart.Head, new[]
            {
                new Vector2(0f, -70f),
                new Vector2(-55f, -70f),
                new Vector2(-55f, 25f),
                new Vector2(55f, 25f),
                new Vector2(55f, -70f),
                new Vector2(0f, -70f)
            });

            SetDefaultPart(BodyPart.LeftArm, new[]
            {
                new Vector2(115f, 0f),
                new Vector2(20f, -24f)
            });

            SetDefaultPart(BodyPart.RightArm, new[]
            {
                new Vector2(-115f, 0f),
                new Vector2(-20f, -24f)
            });

            SetDefaultPart(BodyPart.LeftLeg, new[]
            {
                new Vector2(0f, 70f),
                new Vector2(-45f, -55f)
            });

            SetDefaultPart(BodyPart.RightLeg, new[]
            {
                new Vector2(0f, 70f),
                new Vector2(45f, -55f)
            });

            if (species == Species.Bird)
            {
                SetDefaultPart(BodyPart.LeftWing, new[] { new Vector2(115f, 0f), new Vector2(-95f, 20f), new Vector2(-45f, -35f) });
                SetDefaultPart(BodyPart.RightWing, new[] { new Vector2(-115f, 0f), new Vector2(95f, 20f), new Vector2(45f, -35f) });
            }
        }

        private void SetDefaultPart(BodyPart part, Vector2[] points, float coordinateScale = 1f)
        {
            PartDrawing drawing = drawings[part];
            drawing.Points.Clear();
            drawing.StrokeWidths.Clear();
            for (int i = 0; i < points.Length; i++)
            {
                drawing.Points.Add(IsBreakPoint(points[i]) ? StrokeBreak : points[i] * coordinateScale);
            }
            NormalizeStrokeWidths(drawing, DefaultBrushWidth);
            drawing.UsedInk = CalculateInk(drawing.Points);
        }

        private static int CountStrokes(IReadOnlyList<Vector2> points)
        {
            int count = 0;
            bool insideStroke = false;
            for (int i = 0; i < points.Count; i++)
            {
                if (IsBreakPoint(points[i]))
                {
                    insideStroke = false;
                }
                else if (!insideStroke)
                {
                    count++;
                    insideStroke = true;
                }
            }
            return count;
        }

        private static void NormalizeStrokeWidths(PartDrawing drawing, float fallbackWidth)
        {
            int strokeCount = CountStrokes(drawing.Points);
            if (drawing.StrokeWidths.Count > strokeCount)
            {
                drawing.StrokeWidths.RemoveRange(strokeCount, drawing.StrokeWidths.Count - strokeCount);
            }
            while (drawing.StrokeWidths.Count < strokeCount)
            {
                drawing.StrokeWidths.Add(fallbackWidth);
            }
            for (int i = 0; i < drawing.StrokeWidths.Count; i++)
            {
                drawing.StrokeWidths[i] = Mathf.Clamp(
                    drawing.StrokeWidths[i] > 0f ? drawing.StrokeWidths[i] : fallbackWidth,
                    1f,
                    30f);
            }
        }

        private static float GetLastStrokeWidth(PartDrawing drawing)
        {
            return drawing.StrokeWidths.Count > 0
                ? drawing.StrokeWidths[drawing.StrokeWidths.Count - 1]
                : DefaultBrushWidth;
        }

        private static void ScaleDrawablePoints(List<Vector2> points, float scale)
        {
            for (int i = 0; i < points.Count; i++)
            {
                if (!IsBreakPoint(points[i]))
                {
                    points[i] *= scale;
                }
            }
        }

        private float CalculateInk(IReadOnlyList<Vector2> points)
        {
            float ink = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                if (IsBreakPoint(points[i - 1]) || IsBreakPoint(points[i]))
                {
                    continue;
                }

                ink += Vector2.Distance(points[i - 1], points[i]) / pixelsPerInk;
            }

            return ink;
        }

        private void RebuildAllVisuals()
        {
            drawingVisualsNeedRebuild = false;
            ClearRootChildren(lineRoot);
            ClearRootChildren(previewRoot);
            previewHighlight = null;
            UpdatePreviewFit();

            foreach (KeyValuePair<BodyPart, PartDrawing> pair in drawings)
            {
                pair.Value.LineSegments.Clear();
                pair.Value.PreviewSegments.Clear();
            }

            foreach (BodyPart part in GetCurrentParts())
            {
                PartDrawing drawing = drawings[part];
                NormalizeStrokeWidths(drawing, DefaultBrushWidth);
                IReadOnlyList<Vector2> points = drawing.Points;
                int strokeIndex = 0;
                for (int i = 1; i < points.Count; i++)
                {
                    if (IsBreakPoint(points[i - 1]))
                    {
                        strokeIndex++;
                        continue;
                    }
                    if (IsBreakPoint(points[i]))
                    {
                        continue;
                    }

                    float width = strokeIndex < drawing.StrokeWidths.Count
                        ? drawing.StrokeWidths[strokeIndex]
                        : DefaultBrushWidth;
                    CreateSegment(drawing, part, points[i - 1], points[i], width);
                }
            }

            UpdatePreviewHighlight();
        }

        private void RebuildPartVisuals(BodyPart part)
        {
            if (!drawings.TryGetValue(part, out PartDrawing partDrawing)) return;

            for (int i = 0; i < partDrawing.LineSegments.Count; i++)
                if (partDrawing.LineSegments[i] != null) Destroy(partDrawing.LineSegments[i]);
            for (int i = 0; i < partDrawing.PreviewSegments.Count; i++)
                if (partDrawing.PreviewSegments[i] != null) Destroy(partDrawing.PreviewSegments[i]);
            partDrawing.LineSegments.Clear();
            partDrawing.PreviewSegments.Clear();

            NormalizeStrokeWidths(partDrawing, DefaultBrushWidth);
            int strokeIndex = 0;
            for (int i = 1; i < partDrawing.Points.Count; i++)
            {
                if (IsBreakPoint(partDrawing.Points[i - 1]))
                {
                    strokeIndex++;
                    continue;
                }
                if (IsBreakPoint(partDrawing.Points[i])) continue;
                float width = strokeIndex < partDrawing.StrokeWidths.Count
                    ? partDrawing.StrokeWidths[strokeIndex]
                    : DefaultBrushWidth;
                CreateSegment(partDrawing, part, partDrawing.Points[i - 1],
                    partDrawing.Points[i], width);
            }
            UpdatePreviewHighlight();
        }

        private void RebuildPreviewVisuals()
        {
            ClearRootChildren(previewRoot);
            previewHighlight = null;
            UpdatePreviewFit();

            foreach (KeyValuePair<BodyPart, PartDrawing> pair in drawings)
            {
                pair.Value.PreviewSegments.Clear();
            }

            foreach (BodyPart part in GetCurrentParts())
            {
                PartDrawing drawing = drawings[part];
                NormalizeStrokeWidths(drawing, DefaultBrushWidth);
                IReadOnlyList<Vector2> points = drawing.Points;
                int strokeIndex = 0;
                for (int i = 1; i < points.Count; i++)
                {
                    if (IsBreakPoint(points[i - 1]))
                    {
                        strokeIndex++;
                        continue;
                    }
                    if (IsBreakPoint(points[i]))
                    {
                        continue;
                    }

                    float width = strokeIndex < drawing.StrokeWidths.Count
                        ? drawing.StrokeWidths[strokeIndex]
                        : DefaultBrushWidth;

                    drawing.PreviewSegments.Add(
                        CreatePreviewSegment(part, points[i - 1], points[i], width));
                }
            }

            UpdatePreviewHighlight();
        }

        private void UpdatePreviewHighlight()
        {
            if (previewRoot == null || !active)
            {
                if (previewHighlight != null)
                {
                    previewHighlight.SetActive(false);
                }

                return;
            }

            EnsurePreviewHighlight();
            if (!TryGetCurrentPreviewBounds(out Vector2 center, out Vector2 size))
            {
                previewHighlight.SetActive(false);
                return;
            }

            RectTransform rect = previewHighlight.GetComponent<RectTransform>();
            rect.anchoredPosition = center;
            rect.sizeDelta = size + new Vector2(22f, 22f);
            previewHighlight.SetActive(true);
            previewHighlight.transform.SetAsLastSibling();
        }

        private void EnsurePreviewHighlight()
        {
            if (previewHighlight != null)
            {
                return;
            }

            previewHighlight = new GameObject("CurrentPartPreviewHighlight");
            previewHighlight.transform.SetParent(previewRoot, false);
            Image image = previewHighlight.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = new Color(1f, 0.84f, 0.18f, 0.08f);
            Outline outline = previewHighlight.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.72f, 0.05f, 0.88f);
            outline.effectDistance = new Vector2(2.5f, -2.5f);
            RectTransform rect = image.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        private bool TryGetCurrentPreviewBounds(out Vector2 center, out Vector2 size)
        {
            center = Vector2.zero;
            size = Vector2.zero;

            if (!drawings.TryGetValue(currentPart, out PartDrawing drawing) || drawing.Points.Count == 0)
            {
                Vector2 anchor = ToPreviewPoint(currentPart, Vector2.zero);
                center = anchor;
                size = new Vector2(42f, 42f);
                return true;
            }

            bool found = false;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            IReadOnlyList<Vector2> points = drawing.Points;
            for (int i = 0; i < points.Count; i++)
            {
                if (IsBreakPoint(points[i]))
                {
                    continue;
                }

                Vector2 previewPoint = ToPreviewPoint(currentPart, points[i]);
                min = Vector2.Min(min, previewPoint);
                max = Vector2.Max(max, previewPoint);
                found = true;
            }

            if (!found)
            {
                return false;
            }

            center = (min + max) * 0.5f;
            size = new Vector2(Mathf.Max(34f, max.x - min.x), Mathf.Max(34f, max.y - min.y));
            return true;
        }

        private void ClearVisuals(PartDrawing drawing)
        {
            for (int i = 0; i < drawing.LineSegments.Count; i++)
            {
                DestroyUnityObject(drawing.LineSegments[i]);
            }

            for (int i = 0; i < drawing.PreviewSegments.Count; i++)
            {
                DestroyUnityObject(drawing.PreviewSegments[i]);
            }

            drawing.LineSegments.Clear();
            drawing.PreviewSegments.Clear();
        }

        private static void ClearRootChildren(Transform root)
        {
            if (root == null)
            {
                return;
            }

            for (int i = root.childCount - 1; i >= 0; i--)
            {
                DestroyUnityObject(root.GetChild(i).gameObject);
            }
        }

        private static void DestroyUnityObject(Object target)
        {
            if (target == null)
            {
                return;
            }

            if (target is GameObject gameObject)
            {
                gameObject.SetActive(false);
            }

            if (Application.isPlaying)
            {
                Destroy(target);
            }
            else
            {
                DestroyImmediate(target);
            }
        }

        private float GetTotalInk()
        {
            float total = 0f;
            foreach (BodyPart part in GetCurrentParts())
            {
                if (drawings.TryGetValue(part, out PartDrawing drawing) && drawing != null)
                    total += drawing.UsedInk;
            }

            return total;
        }

        private float GetTotalInk(Species species)
        {
            if (!speciesDrawings.TryGetValue(
                species,
                out Dictionary<BodyPart, PartDrawing> speciesParts))
            {
                return 0f;
            }

            float total = 0f;
            BodyPart[] activeParts = GetPartsForSpecies(species);
            for (int i = 0; i < activeParts.Length; i++)
            {
                if (speciesParts.TryGetValue(activeParts[i], out PartDrawing drawing)
                    && drawing != null)
                {
                    total += drawing.UsedInk;
                }
            }
            return total;
        }

        public static string GetPartLabel(BodyPart part)
        {
            return LocalizationManager.GetPartLabel(part);
        }

        private void RefreshLocalizedText()
        {
            RefreshInkText();
            RefreshConnectionMessage();
            if (startPointHintText != null && startPointHintText.gameObject.activeSelf)
            {
                startPointHintText.text = LocalizationManager.Format("msg_start_at_marker", GetPartLabel(currentPart));
            }
        }
    }
}

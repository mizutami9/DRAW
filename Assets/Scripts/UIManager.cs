using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed class UIManager : MonoBehaviour
    {
        [SerializeField] private GameObject drawingHintPanel;
        [SerializeField] private GameObject clearPanel;
        [SerializeField] private GameObject gameplayHudPanel;
        [SerializeField] private GameplayHudDrawer gameplayHudDrawer;
        [SerializeField] private GameObject menuPanel;
        [SerializeField] private SlidingMenuPanel menuDrawer;
        [SerializeField] private GameObject titlePanel;
        [SerializeField] private GameObject multiPanel;
        [SerializeField] private GameObject optionPanel;
        [SerializeField] private GameObject stageSelectPanel;
        [SerializeField] private GameObject stageEditorPanel;
        [SerializeField] private Text statusText;

        private StageManager stageManager;
        private Text clearTitleText;
        private Text clearStageText;
        private Text clearNextLabel;
        private Text clearBackLabel;
        private GameObject stageSelectLockedPanel;
        private Text stageSelectLockedText;
        private Text stageSelectLeaveLabel;
        private GameObject leaveSessionConfirmPanel;
        private GameObject titleExitConfirmationPanel;
        private Text titleExitConfirmationMessage;
        private Text titleExitConfirmationYesLabel;
        private Text titleExitConfirmationNoLabel;
        private GameObject gameplayActionConfirmPanel;
        private GameplayButtonCommand.Command pendingGameplayAction;
        private GameObject speciesSwapConfirmPanel;
        private string speciesSwapRequesterName;
        private DrawManager.Species speciesSwapRequestedSpecies;
        private DrawManager.Species speciesSwapOfferedSpecies;
        private bool speciesSwapWaitingForResponse;
        private bool speciesSwapConfirmingOutgoing;
        private Button clearNextButton;
        private Button clearBackButton;
        private Button editorTestReturnButton;
        private Button gameplayLeaveSessionButton;
        private Text editorTestReturnLabel;
        private RectTransform clearStamp;
        private Image clearStampImage;
        private Outline clearStampOutline;
        private readonly Image[] clearBurstLines = new Image[16];
        private readonly RectTransform[] clearPetals = new RectTransform[24];
        private int clearCelebrationVariant;
        private bool drawing;
        private bool cleared;
        private bool titleShowing;
        private bool multiShowing;
        private bool optionShowing;
        private bool stageSelecting;
        private bool stageEditing;
        private bool stageSelectLocked;
        private bool titleVisibleBeforeDrawing;
        private bool multiVisibleBeforeDrawing;
        private bool optionVisibleBeforeDrawing;
        private bool optionReturnToGameplayMenu;
        private float clearAnimTime;
        private string clearStageId;
        private string clearNextStageId;
        private GameObject challengeHud;
        private Text challengeTimerText;
        private Text challengeProgressText;
        private Image coinProgressFill;
        private bool localPlayNoticeShowing;
        internal RectTransform CoinPickupTarget => challengeHud != null && challengeHud.activeInHierarchy
            && coinProgressFill != null ? coinProgressFill.transform.parent as RectTransform : null;
        private GameObject challengeCountdownOverlay;
        private Text challengeCountdownText;
        private GameObject gameplayNotice;
        private Text gameplayNoticeText;
        private Coroutine gameplayNoticeRoutine;
        private Coroutine clearCelebrationSfxRoutine;
        private ClearScreenCharacterParade clearCharacterParade;
        private PlaytestFeedbackController playtestFeedback;

        public bool ShouldShowLocalRoster => (titleShowing && !IsTitleSubmenuShowing && !drawing) || stageSelecting;

        private void Awake()
        {
            stageManager = FindFirstObjectByType<StageManager>();
            ResolveGameplayDrawer();
            ResolveMenuDrawer();
            EnsureClearPanel();
            EnsureGameplayControlHint();
            EnsurePlaytestFeedback();
            clearCharacterParade = GetComponent<ClearScreenCharacterParade>();
            if (clearCharacterParade == null)
            {
                clearCharacterParade = gameObject.AddComponent<ClearScreenCharacterParade>();
            }
            EnsureEditorTestReturnButton();
            RefreshGameplayMenu();
            DoodleUiDirector uiDirector = GetComponent<DoodleUiDirector>();
            if (uiDirector == null)
            {
                uiDirector = gameObject.AddComponent<DoodleUiDirector>();
            }

            uiDirector.ApplyTheme();
        }

        public void SetChallengeHud(
            bool visible,
            float remainingSeconds,
            StageObjectType targetType,
            int collected,
            int required,
            bool failed)
        {
            EnsureChallengeHud();
            bool show = visible && targetType == StageObjectType.CollectibleCoin
                && !titleShowing && !multiShowing && !optionShowing && !stageSelecting
                && !stageEditing && !drawing && !cleared && stageManager != null
                && stageManager.IsGameplayActive && !stageManager.IsChallengeReadyRoomActive;
            challengeHud.SetActive(show);
            if (!show) return;
            float progress = Mathf.Clamp01(collected / (float)Mathf.Max(1, required));
            Color ink = progress < 0.75f
                ? Color.Lerp(new Color(0.16f, 0.35f, 0.58f), new Color(0.65f, 0.4f, 0.08f), progress / 0.75f)
                : Color.Lerp(new Color(0.65f, 0.4f, 0.08f), new Color(0.12f, 0.55f, 0.28f), (progress - 0.75f) / 0.25f);
            challengeProgressText.text = collected.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "/" + Mathf.Max(1, required).ToString(System.Globalization.CultureInfo.InvariantCulture);
            challengeProgressText.color = ink;
            coinProgressFill.color = ink;
            coinProgressFill.rectTransform.anchorMax = new Vector2(progress, 1f);
        }

        public void SetChallengeCountdown(bool visible, string value)
        {
            EnsureChallengeCountdownOverlay();
            // A challenge controller may finish its current Update after the
            // player has already left gameplay. Never allow that late update
            // to revive the countdown over stage select/title/editor screens.
            visible = visible
                && !titleShowing
                && !multiShowing
                && !optionShowing
                && !stageSelecting
                && !stageEditing
                && !drawing
                && !cleared
                && stageManager != null
                && stageManager.IsGameplayActive;
            challengeCountdownOverlay.SetActive(visible);
            if (!visible)
            {
                if (challengeCountdownText != null)
                {
                    challengeCountdownText.text = string.Empty;
                }
                return;
            }

            challengeCountdownText.text = value ?? string.Empty;
            bool timeUp = string.Equals(value, LocalizationManager.T("challenge_time_up"), System.StringComparison.Ordinal)
                || !string.IsNullOrEmpty(value)
                    && value.StartsWith(LocalizationManager.T("game_over"), System.StringComparison.Ordinal);
            bool start = string.Equals(value, LocalizationManager.T("survival_start"), System.StringComparison.Ordinal);
            challengeCountdownText.color = timeUp
                ? new Color(1f, 0.2f, 0.12f, 1f)
                : start
                    ? new Color(0.16f, 0.86f, 1f, 1f)
                    : new Color(1f, 0.76f, 0.08f, 1f);
            challengeCountdownOverlay.transform.SetAsLastSibling();
        }

        public void ShowGameplayNotice(string message, float seconds = 2.4f)
        {
            EnsureGameplayNotice();
            if (gameplayNoticeRoutine != null) StopCoroutine(gameplayNoticeRoutine);
            bool titleNotice = TitleSketchbookController.OwnsTitleInput;
            RectTransform noticeLayout = gameplayNotice.GetComponent<RectTransform>();
            noticeLayout.anchorMin = new Vector2(titleNotice ? .47f : .07f, 1f);
            noticeLayout.anchorMax = new Vector2(titleNotice ? .97f : .93f, 1f);
            noticeLayout.pivot = new Vector2(.5f, 1f);
            noticeLayout.anchoredPosition = new Vector2(0, titleNotice ? -104f : -34f);
            gameplayNoticeText.fontSize = titleNotice ? 18 : 25;
            gameplayNoticeText.text = message ?? string.Empty;
            gameplayNotice.SetActive(true);
            gameplayNotice.transform.SetAsLastSibling();
            Canvas.ForceUpdateCanvases();
            RectTransform noticeRect = gameplayNotice.transform as RectTransform;
            if (noticeRect != null)
            {
                // Localized notices must wrap instead of losing their final
                // words. Size the paper from the actual rendered language.
                float requiredHeight = Mathf.Max(titleNotice ? 48f : 68f, gameplayNoticeText.preferredHeight + 22f);
                noticeRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, requiredHeight);
            }
            gameplayNoticeRoutine = StartCoroutine(HideGameplayNoticeAfter(Mathf.Max(0.5f, seconds)));
        }

        public void HideGameplayNotice()
        {
            if (gameplayNoticeRoutine != null)
            {
                StopCoroutine(gameplayNoticeRoutine);
                gameplayNoticeRoutine = null;
            }
            if (gameplayNotice != null) gameplayNotice.SetActive(false);
        }

        private IEnumerator HideGameplayNoticeAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (gameplayNotice != null) gameplayNotice.SetActive(false);
            gameplayNoticeRoutine = null;
        }

        private void EnsureGameplayNotice()
        {
            if (gameplayNotice != null) return;
            gameplayNotice = new GameObject("Gameplay Notice", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            gameplayNotice.transform.SetParent(transform, false);
            RectTransform root = gameplayNotice.GetComponent<RectTransform>();
            root.anchorMin = new Vector2(0.07f, 1f);
            root.anchorMax = new Vector2(0.93f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.anchoredPosition = new Vector2(0f, -34f);
            root.sizeDelta = new Vector2(0f, 68f);
            Image paper = gameplayNotice.GetComponent<Image>();
            DoodlePaperUi.Apply(paper, new Color(1f, 0.91f, 0.72f, 0.97f));
            Outline outline = gameplayNotice.AddComponent<Outline>();
            outline.enabled = false;
            Shadow shadow = gameplayNotice.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.1f, 0.08f, 0.05f, 0.22f);
            shadow.effectDistance = new Vector2(6f, -6f);

            GameObject label = new GameObject("Message", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            label.transform.SetParent(root, false);
            RectTransform labelRect = label.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(22f, 8f);
            labelRect.offsetMax = new Vector2(-22f, -8f);
            gameplayNoticeText = label.GetComponent<Text>();
            gameplayNoticeText.font = statusText != null && statusText.font != null
                ? statusText.font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            gameplayNoticeText.fontSize = 25;
            gameplayNoticeText.fontStyle = FontStyle.Bold;
            gameplayNoticeText.alignment = TextAnchor.MiddleCenter;
            gameplayNoticeText.horizontalOverflow = HorizontalWrapMode.Wrap;
            gameplayNoticeText.verticalOverflow = VerticalWrapMode.Overflow;
            gameplayNoticeText.resizeTextForBestFit = false;
            gameplayNoticeText.color = new Color(0.25f, 0.12f, 0.08f, 1f);
            gameplayNoticeText.raycastTarget = false;
            gameplayNotice.SetActive(false);
        }

        private void EnsureChallengeCountdownOverlay()
        {
            if (challengeCountdownOverlay != null)
            {
                return;
            }

            challengeCountdownOverlay = new GameObject(
                "ChallengeCountdownOverlay",
                typeof(RectTransform),
                typeof(CanvasRenderer));
            challengeCountdownOverlay.transform.SetParent(transform, false);
            RectTransform root = challengeCountdownOverlay.GetComponent<RectTransform>();
            root.anchorMin = new Vector2(0.5f, 0.5f);
            root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.anchoredPosition = new Vector2(0f, 36f);
            root.sizeDelta = new Vector2(720f, 240f);

            GameObject textObject = new GameObject(
                "CountdownText",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Text));
            textObject.transform.SetParent(root, false);
            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            challengeCountdownText = textObject.GetComponent<Text>();
            challengeCountdownText.font = statusText != null && statusText.font != null
                ? statusText.font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            challengeCountdownText.fontSize = 132;
            challengeCountdownText.fontStyle = FontStyle.Bold;
            challengeCountdownText.alignment = TextAnchor.MiddleCenter;
            challengeCountdownText.resizeTextForBestFit = true;
            challengeCountdownText.resizeTextMinSize = 72;
            challengeCountdownText.resizeTextMaxSize = 132;
            challengeCountdownText.raycastTarget = false;
            Outline outline = textObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.035f, 0.08f, 0.13f, 0.92f);
            outline.effectDistance = new Vector2(5f, -5f);
            Shadow shadow = textObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.38f);
            shadow.effectDistance = new Vector2(8f, -9f);
            challengeCountdownOverlay.SetActive(false);
        }

        private void EnsureChallengeHud()
        {
            if (challengeHud != null)
            {
                return;
            }

            challengeHud = new GameObject("ChallengeHud", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            challengeHud.transform.SetParent(transform, false);
            RectTransform rect = challengeHud.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-260f, -18f);
            rect.sizeDelta = new Vector2(246f, 58f);
            Image background = challengeHud.GetComponent<Image>();
            DoodlePaperUi.Apply(background, new Color(1f, 0.97f, 0.78f, 0.96f));
            Outline outline = challengeHud.AddComponent<Outline>();
            outline.enabled = false;

            Font font = statusText != null && statusText.font != null
                ? statusText.font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            challengeTimerText = CreateChallengeText("Timer", rect, font, 27, new Vector2(0f, -6f), new Vector2(370f, 38f));
            challengeTimerText.fontStyle = FontStyle.Bold;
            challengeProgressText = CreateChallengeText("Progress", rect, font, 19, new Vector2(0f, -7f), new Vector2(286f, 30f));
            challengeTimerText.gameObject.SetActive(false);
            challengeProgressText.rectTransform.anchoredPosition = new Vector2(22f, -7f);
            challengeProgressText.rectTransform.sizeDelta = new Vector2(178f, 38f);
            challengeProgressText.fontSize = 28;
            challengeProgressText.fontStyle = FontStyle.Bold;
            challengeProgressText.raycastTarget = false;
            GameObject icon = new GameObject("Coin Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            icon.transform.SetParent(rect, false);
            Image coin = icon.GetComponent<Image>();
            coin.sprite = Resources.Load<Sprite>("StageObjects/NicoDraw/coin");
            coin.preserveAspect = true;
            coin.raycastTarget = false;
            coin.rectTransform.anchorMin = coin.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            coin.rectTransform.anchoredPosition = new Vector2(29f, 3f);
            coin.rectTransform.sizeDelta = new Vector2(34f, 34f);
            GameObject track = new GameObject("Progress Track", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            track.transform.SetParent(rect, false);
            Image trackImage = track.GetComponent<Image>();
            trackImage.color = new Color(0.3f, 0.3f, 0.25f, 0.15f);
            trackImage.raycastTarget = false;
            trackImage.rectTransform.anchorMin = new Vector2(0f, 0f);
            trackImage.rectTransform.anchorMax = new Vector2(1f, 0f);
            trackImage.rectTransform.offsetMin = new Vector2(14f, 7f);
            trackImage.rectTransform.offsetMax = new Vector2(-14f, 11f);
            GameObject fill = new GameObject("Progress Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fill.transform.SetParent(track.transform, false);
            coinProgressFill = fill.GetComponent<Image>();
            coinProgressFill.raycastTarget = false;
            coinProgressFill.rectTransform.anchorMin = Vector2.zero;
            coinProgressFill.rectTransform.anchorMax = Vector2.one;
            coinProgressFill.rectTransform.offsetMin = coinProgressFill.rectTransform.offsetMax = Vector2.zero;
            challengeHud.SetActive(false);
        }

        private static Text CreateChallengeText(
            string name,
            Transform parent,
            Font font,
            int fontSize,
            Vector2 position,
            Vector2 size)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Text text = obj.GetComponent<Text>();
            LocalizedUiTextPresenter.Bind(text);
            text.font = font;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(0.05f, 0.16f, 0.25f, 1f);
            return text;
        }

        private void OnEnable()
        {
            LocalizationManager.LanguageChanged += RefreshText;
            // Re-apply the selected language after returning from a screen on
            // which this manager was inactive.
            RefreshText();
        }

        private void OnDisable()
        {
            LocalizationManager.LanguageChanged -= RefreshText;
        }

        private void Update()
        {
            if (challengeHud != null && (titleShowing || multiShowing || optionShowing || stageSelecting
                || stageEditing || drawing || cleared || stageManager == null || !stageManager.IsGameplayActive
                || stageManager.IsChallengeReadyRoomActive)) challengeHud.SetActive(false);
            if (!cleared || clearStamp == null)
            {
                return;
            }

            clearAnimTime += Time.unscaledDeltaTime;
            AnimateClearStamp();
            AnimateClearPetals();

            for (int i = 0; i < clearBurstLines.Length; i++)
            {
                Image line = clearBurstLines[i];
                if (line == null)
                {
                    continue;
                }

                float angle = (360f / clearBurstLines.Length) * i + Mathf.Sin(clearAnimTime * 2f + i) * 4f;
                line.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        private void AnimateClearStamp()
        {
            float restingAngle = clearCelebrationVariant == 1 ? -2.4f : clearCelebrationVariant == 2 ? 1.8f : -0.8f;
            float scale;
            float angle;
            if (clearAnimTime < 0.16f)
            {
                float t = 1f - Mathf.Pow(1f - clearAnimTime / 0.16f, 3f);
                scale = Mathf.Lerp(2.35f, 0.88f, t);
                angle = Mathf.Lerp(restingAngle - 13f, restingAngle, t);
            }
            else if (clearAnimTime < 0.3f)
            {
                float t = (clearAnimTime - 0.16f) / 0.14f;
                scale = Mathf.Lerp(0.88f, 1.08f, t);
                angle = restingAngle;
            }
            else if (clearAnimTime < 0.46f)
            {
                float t = (clearAnimTime - 0.3f) / 0.16f;
                scale = Mathf.Lerp(1.08f, 1f, t);
                angle = restingAngle;
            }
            else
            {
                scale = 1f + Mathf.Sin(clearAnimTime * 2.8f) * 0.009f;
                angle = restingAngle + Mathf.Sin(clearAnimTime * 1.7f) * 0.22f;
            }

            clearStamp.localScale = Vector3.one * scale;
            clearStamp.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        private void AnimateClearPetals()
        {
            for (int i = 0; i < clearPetals.Length; i++)
            {
                RectTransform petal = clearPetals[i];
                if (petal == null) continue;

                float seed = Mathf.Repeat(i * 0.6180339f, 1f);
                float speed = clearCelebrationVariant == 1 ? 0.075f : clearCelebrationVariant == 2 ? 0.105f : 0.13f;
                float travel = Mathf.Repeat(clearAnimTime * speed + seed, 1f);
                float x;
                float y;
                if (clearCelebrationVariant == 1)
                {
                    x = Mathf.Lerp(-410f, 410f, seed) + Mathf.Sin(clearAnimTime * 1.5f + i) * 42f;
                    y = Mathf.Lerp(225f, -225f, travel);
                }
                else if (clearCelebrationVariant == 2)
                {
                    float orbit = clearAnimTime * 1.15f + i * 0.72f;
                    x = Mathf.Sin(orbit) * Mathf.Lerp(120f, 405f, seed);
                    y = Mathf.Lerp(220f, -220f, travel) + Mathf.Cos(orbit * 0.7f) * 24f;
                }
                else
                {
                    float side = i % 2 == 0 ? -1f : 1f;
                    x = side * Mathf.Lerp(70f, 410f, travel) + Mathf.Sin(i * 2.1f) * 55f;
                    y = 120f - travel * 340f + Mathf.Sin(travel * Mathf.PI) * 145f;
                }

                petal.anchoredPosition = new Vector2(x, y);
                petal.localRotation = Quaternion.Euler(0f, 0f, clearAnimTime * (70f + i % 5 * 19f) + i * 31f);
                float flutter = 0.68f + Mathf.Sin(clearAnimTime * 5f + i) * 0.25f;
                petal.localScale = new Vector3(flutter, 1f, 1f);
                Image image = petal.GetComponent<Image>();
                if (image != null)
                {
                    Color color = image.color;
                    color.a = Mathf.Clamp01(Mathf.Sin(travel * Mathf.PI) * 0.86f);
                    image.color = color;
                }
            }
        }

        public void SetDrawing(bool drawing)
        {
            if (this.drawing == drawing)
            {
                return;
            }

            if (drawing)
            {
                titleVisibleBeforeDrawing = titleShowing;
                multiVisibleBeforeDrawing = multiShowing;
                optionVisibleBeforeDrawing = optionShowing;
                SetPanelActive(titlePanel, false);
                SetPanelActive(multiPanel, false);
                SetPanelActive(optionPanel, false);
            }

            this.drawing = drawing;
            if (drawingHintPanel != null)
            {
                // P1's independent local DRAW session reuses this original panel.
                // A shared UI refresh must not hide it while P1/P2 are concurrently
                // editing, otherwise only the screen disappears and the player
                // remains stuck in the redraw state.
                LocalCoopSessionManager localCoop = FindFirstObjectByType<LocalCoopSessionManager>();
                bool independentLocalDrawing = !drawing
                    && localCoop != null && localCoop.HasActiveDrawingSessions;
                if (!independentLocalDrawing) drawingHintPanel.SetActive(drawing);
            }

            // The full theme pass walks every UI element and is already applied
            // during Awake/Start and language changes. Re-running it on every
            // redraw click made opening the DRAW screen noticeably stall.

            if (!drawing)
            {
                SetPanelActive(titlePanel, titleVisibleBeforeDrawing && !multiVisibleBeforeDrawing && !optionVisibleBeforeDrawing);
                SetPanelActive(multiPanel, multiVisibleBeforeDrawing);
                SetPanelActive(optionPanel, optionVisibleBeforeDrawing);
            }

            RefreshHudVisibility();
            RefreshText();
        }

        public void ToggleMenu()
        {
            if (stageSelecting || titleShowing)
            {
                return;
            }

            if (menuPanel == null)
            {
                return;
            }

            ResolveMenuDrawer();
            ConfigureMenuForLocalPlayers();
            bool menuOpen = menuDrawer != null ? menuDrawer.IsOpen : menuPanel.activeSelf;
            if (menuOpen)
            {
                if (menuDrawer != null)
                {
                    menuDrawer.Close();
                }
                else
                {
                    menuPanel.SetActive(false);
                }
            }
            else
            {
                RefreshGameplayMenu();
                gameplayHudDrawer?.Close();
                if (menuDrawer != null)
                {
                    menuDrawer.Open();
                }
                else
                {
                    menuPanel.SetActive(true);
                }
            }

            ResolveStageManager()?.SetGameplayMenuOverlayActive(!menuOpen);
            RefreshHudVisibility();
        }

        /// <summary>
        /// Opens and closes the gameplay menu with the same left-edge slide used
        /// by the TAB drawer, while keeping the logical state responsive to ESC.
        /// </summary>
        public void ToggleMenuFromEscape()
        {
            if (stageSelecting || titleShowing || menuPanel == null)
            {
                return;
            }

            ResolveMenuDrawer();
            ConfigureMenuForLocalPlayers();
            bool menuOpen = menuDrawer != null
                ? menuDrawer.IsOpen
                : menuPanel.activeSelf;
            GameSfx.Play(menuOpen ? SfxId.UiButtonBack : SfxId.UiTabChange);
            if (menuOpen)
            {
                HideGameplayActionConfirm();
                if (menuDrawer != null)
                {
                    menuDrawer.Close();
                }
                else
                {
                    menuPanel.SetActive(false);
                }
                ResolveStageManager()?.SetGameplayMenuOverlayActive(false);
                RefreshHudVisibility();
                return;
            }

            RefreshGameplayMenu();
            gameplayHudDrawer?.Close();
            if (menuDrawer != null)
            {
                menuDrawer.Open();
            }
            else
            {
                menuPanel.SetActive(true);
                menuPanel.transform.SetAsLastSibling();
            }

            ResolveStageManager()?.SetGameplayMenuOverlayActive(true);
            RefreshHudVisibility();
        }

        private void RefreshGameplayMenu()
        {
            if (menuPanel == null)
            {
                return;
            }

            ConfigureMenuForLocalPlayers();

            bool online = ResolveStageManager() != null && ResolveStageManager().IsOnlineStageActive;
            bool host = online && ResolveStageManager().IsOnlineStageHost;
            Transform exit = menuPanel.transform.Find("MenuExitButton");
            if (exit != null)
            {
                exit.gameObject.SetActive(false);
            }

            Transform destination = menuPanel.transform.Find("MenuTitleButton");
            if (destination != null)
            {
                destination.gameObject.SetActive(!online || host);
                GameplayButtonCommand command = destination.GetComponent<GameplayButtonCommand>();
                command?.Configure(GameplayButtonCommand.Command.StageSelect);
                Text label = destination.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = LocalizationManager.T("menu_stage_select");
                }
            }

            EnsureGameplayLeaveSessionButton();
            if (gameplayLeaveSessionButton != null)
            {
                gameplayLeaveSessionButton.gameObject.SetActive(online);
                Text label = gameplayLeaveSessionButton.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = LocalizationManager.T("menu_leave_session");
                }
            }

            Transform retry = menuPanel.transform.Find("MenuRetryButton");
            if (retry != null)
            {
                retry.gameObject.SetActive(!online || host);
                Text label = retry.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = LocalizationManager.T(online ? "menu_restart_stage" : "retry");
                }
            }
        }

        private void EnsureGameplayLeaveSessionButton()
        {
            if (gameplayLeaveSessionButton != null || menuPanel == null)
            {
                return;
            }

            Transform existing = menuPanel.transform.Find("MenuLeaveSessionButton");
            if (existing != null)
            {
                gameplayLeaveSessionButton = existing.GetComponent<Button>();
            }

            if (gameplayLeaveSessionButton == null)
            {
                Font font = statusText != null && statusText.font != null
                    ? statusText.font
                    : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                gameplayLeaveSessionButton = CreateClearButton(
                    "MenuLeaveSessionButton",
                    menuPanel.transform,
                    font,
                    new Vector2(0f, 58f),
                    new Vector2(250f, 48f),
                    new Color(1f, 0.72f, 0.66f, 0.94f));
                RectTransform rect = gameplayLeaveSessionButton.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0f);
                rect.anchorMax = new Vector2(0.5f, 0f);
                rect.pivot = new Vector2(0.5f, 0f);
                Text label = gameplayLeaveSessionButton.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.fontSize = 22;
                }
            }

            GameplayButtonCommand command = gameplayLeaveSessionButton.GetComponent<GameplayButtonCommand>();
            if (command == null)
            {
                command = gameplayLeaveSessionButton.gameObject.AddComponent<GameplayButtonCommand>();
            }
            command.Configure(GameplayButtonCommand.Command.LeaveSession);
        }

        public void ShowLeaveSessionConfirm(bool host)
        {
            EnsureLeaveSessionConfirmPanel();
            if (leaveSessionConfirmPanel == null)
            {
                return;
            }

            Text message = leaveSessionConfirmPanel.transform.Find("LeaveSessionMessage")?.GetComponent<Text>();
            if (message != null)
            {
                message.text = LocalizationManager.T(host
                    ? "menu_leave_session_host_confirm"
                    : "menu_leave_session_confirm");
            }
            leaveSessionConfirmPanel.SetActive(true);
            leaveSessionConfirmPanel.transform.SetAsLastSibling();
        }

        public void ShowGameplayActionConfirm(GameplayButtonCommand.Command command)
        {
            if (command != GameplayButtonCommand.Command.Retry
                && command != GameplayButtonCommand.Command.StageSelect
                && command != GameplayButtonCommand.Command.CloseDrawing) return;
            EnsureGameplayActionConfirmPanel();
            if (gameplayActionConfirmPanel == null) return;
            pendingGameplayAction = command;
            RefreshGameplayActionConfirmText();
            gameplayActionConfirmPanel.SetActive(true);
            gameplayActionConfirmPanel.transform.SetAsLastSibling();
            GameSfx.Play(SfxId.UiButtonPress);
        }

        public void ShowTitleExitConfirmation()
        {
            localPlayNoticeShowing = false;
            EnsureTitleExitConfirmationPanel();
            RefreshTitleExitConfirmationText();
            if (titleExitConfirmationPanel == null) return;
            titleExitConfirmationPanel.SetActive(true);
            titleExitConfirmationPanel.transform.SetAsLastSibling();
            GameSfx.Play(SfxId.UiButtonPress);
        }

        public void ShowLocalPlayNotice()
        {
            EnsureTitleExitConfirmationPanel();
            localPlayNoticeShowing = true;
            RefreshTitleExitConfirmationText();
            titleExitConfirmationPanel.SetActive(true);
            titleExitConfirmationPanel.transform.SetAsLastSibling();
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(titleExitConfirmationYesLabel.GetComponentInParent<Button>(true).gameObject);
            GameSfx.Play(SfxId.UiButtonPress);
        }

        private void EnsureTitleExitConfirmationPanel()
        {
            if (titleExitConfirmationPanel != null) return;

            Font font = GetComponentInChildren<Text>(true)?.font;
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            titleExitConfirmationPanel = new GameObject(
                "TitleExitConfirmationPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            titleExitConfirmationPanel.transform.SetParent(transform, false);
            Stretch(titleExitConfirmationPanel.GetComponent<RectTransform>());
            Image blocker = titleExitConfirmationPanel.GetComponent<Image>();
            blocker.color = new Color(0.025f, 0.04f, 0.055f, 0.68f);

            GameObject card = new GameObject(
                "TitleExitConfirmationCard", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(Outline), typeof(Shadow));
            card.transform.SetParent(titleExitConfirmationPanel.transform, false);
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = cardRect.anchorMax = cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(590f, 270f);
            DoodlePaperUi.Apply(card.GetComponent<Image>(), new Color(0.99f, 0.965f, 0.84f, 1f));
            card.GetComponent<Outline>().enabled = false;
            Shadow shadow = card.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.28f);
            shadow.effectDistance = new Vector2(10f, -11f);

            CreateClearPaintStroke(card.transform, "ExitConfirmationHighlight", new Vector2(0f, 74f),
                new Vector2(475f, 54f), new Color(1f, 0.36f, 0.25f, 0.18f));
            titleExitConfirmationMessage = CreateClearText(
                "TitleExitConfirmationMessage", card.transform, font, 27, TextAnchor.MiddleCenter,
                new Vector2(0f, 60f), new Vector2(515f, 94f));
            titleExitConfirmationMessage.fontStyle = FontStyle.Bold;
            titleExitConfirmationMessage.color = new Color(0.16f, 0.08f, 0.06f, 1f);
            titleExitConfirmationMessage.resizeTextForBestFit = true;
            titleExitConfirmationMessage.resizeTextMinSize = 17;
            titleExitConfirmationMessage.resizeTextMaxSize = 27;

            Button exit = CreateClearButton(
                "TitleExitConfirmationYes", card.transform, font, new Vector2(-122f, -70f),
                new Vector2(210f, 64f), new Color(1f, 0.42f, 0.32f, 1f));
            titleExitConfirmationYesLabel = exit.GetComponentInChildren<Text>(true);
            exit.onClick.AddListener(ConfirmTitleExit);

            Button cancel = CreateClearButton(
                "TitleExitConfirmationNo", card.transform, font, new Vector2(122f, -70f),
                new Vector2(210f, 64f), new Color(0.72f, 0.88f, 0.96f, 1f));
            titleExitConfirmationNoLabel = cancel.GetComponentInChildren<Text>(true);
            cancel.onClick.AddListener(HideTitleExitConfirmation);

            RefreshTitleExitConfirmationText();
            titleExitConfirmationPanel.SetActive(false);
        }

        private void ConfirmTitleExit()
        {
            if (localPlayNoticeShowing)
            {
                localPlayNoticeShowing = false;
                HideTitleExitConfirmation();
                ResolveStageManager()?.OpenSingleMenu();
                return;
            }
            HideTitleExitConfirmation();
            ResolveStageManager()?.ExitGame();
        }

        private void HideTitleExitConfirmation()
        {
            if (titleExitConfirmationPanel != null)
                titleExitConfirmationPanel.SetActive(false);
        }

        private void RefreshTitleExitConfirmationText()
        {
            Font font = LocalizationManager.LoadCurrentFont(
                titleExitConfirmationMessage != null ? titleExitConfirmationMessage.font : null);
            if (titleExitConfirmationMessage != null)
            {
                titleExitConfirmationMessage.text = LocalizationManager.T(localPlayNoticeShowing ? "local_play_coop_notice" : "title_exit_confirm");
                titleExitConfirmationMessage.font = font;
                var messageRect = titleExitConfirmationMessage.rectTransform;
                messageRect.anchoredPosition = localPlayNoticeShowing ? new Vector2(0, 42) : new Vector2(0, 60);
                messageRect.sizeDelta = localPlayNoticeShowing ? new Vector2(600, 162) : new Vector2(515, 94);
                if (messageRect.parent is RectTransform card) card.sizeDelta = localPlayNoticeShowing ? new Vector2(680, 330) : new Vector2(590, 270);
            }
            if (titleExitConfirmationYesLabel != null)
            {
                titleExitConfirmationYesLabel.text = LocalizationManager.T(localPlayNoticeShowing ? "single_recommend_ok" : "title_exit");
                titleExitConfirmationYesLabel.font = font;
                var button = titleExitConfirmationYesLabel.GetComponentInParent<Button>(true);
                if (button != null)
                {
                    button.name = localPlayNoticeShowing ? "LocalPlayNoticeOk" : "TitleExitConfirmationYes";
                    button.GetComponent<RectTransform>().anchoredPosition = localPlayNoticeShowing ? new Vector2(0, -100) : new Vector2(-122, -70);
                    if (button.targetGraphic != null) button.targetGraphic.color = localPlayNoticeShowing ? new Color(.75f,.92f,.64f) : new Color(1,.42f,.32f);
                }
            }
            if (titleExitConfirmationNoLabel != null)
            {
                titleExitConfirmationNoLabel.text = LocalizationManager.T("cancel");
                titleExitConfirmationNoLabel.font = font;
                var button = titleExitConfirmationNoLabel.GetComponentInParent<Button>(true);
                if (button != null) button.gameObject.SetActive(!localPlayNoticeShowing);
            }
        }

        public void HideGameplayActionConfirm()
        {
            if (gameplayActionConfirmPanel != null)
                gameplayActionConfirmPanel.SetActive(false);
        }

        private void ConfirmGameplayAction()
        {
            GameplayButtonCommand.Command action = pendingGameplayAction;
            HideGameplayActionConfirm();
            StageManager manager = ResolveStageManager();
            if (manager == null) return;
            HideMenu();
            if (action == GameplayButtonCommand.Command.Retry)
            {
                manager.Retry();
            }
            else if (action == GameplayButtonCommand.Command.StageSelect)
            {
                if (manager.IsOnlineStageActive) manager.OpenStageSelectFromMultiLobby();
                else manager.OpenStageSelect();
            }
            else if (action == GameplayButtonCommand.Command.CloseDrawing)
            {
                manager.CancelDrawingMode();
            }
        }

        private void EnsureGameplayActionConfirmPanel()
        {
            if (gameplayActionConfirmPanel != null) return;
            Font font = statusText != null && statusText.font != null
                ? statusText.font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            gameplayActionConfirmPanel = new GameObject(
                "GameplayActionConfirmPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            gameplayActionConfirmPanel.transform.SetParent(transform, false);
            RectTransform rect = gameplayActionConfirmPanel.GetComponent<RectTransform>();
            Stretch(rect);
            Image blocker = gameplayActionConfirmPanel.GetComponent<Image>();
            blocker.color = new Color(0.04f, 0.07f, 0.11f, 0.34f);

            GameObject card = new GameObject(
                "GameplayActionConfirmCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            card.transform.SetParent(gameplayActionConfirmPanel.transform, false);
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = cardRect.anchorMax = cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(540f, 260f);
            Image paper = card.GetComponent<Image>();
            DoodlePaperUi.Apply(paper, new Color(1f, 0.965f, 0.78f, 1f));
            Outline outline = card.AddComponent<Outline>();
            outline.enabled = false;

            Text message = CreateClearText(
                "GameplayActionConfirmMessage", card.transform, font, 26,
                TextAnchor.MiddleCenter, new Vector2(0f, 52f), new Vector2(470f, 100f));
            message.color = new Color(0.04f, 0.07f, 0.11f, 1f);
            message.fontStyle = FontStyle.Bold;

            Button confirm = CreateClearButton(
                "GameplayActionConfirmButton", card.transform, font,
                new Vector2(-125f, -70f), new Vector2(220f, 66f),
                new Color(1f, 0.58f, 0.28f, 1f));
            confirm.onClick.AddListener(ConfirmGameplayAction);

            Button cancel = CreateClearButton(
                "GameplayActionCancelButton", card.transform, font,
                new Vector2(125f, -70f), new Vector2(190f, 66f),
                new Color(0.72f, 0.88f, 0.96f, 1f));
            cancel.onClick.AddListener(HideGameplayActionConfirm);
            gameplayActionConfirmPanel.SetActive(false);
        }

        private void RefreshGameplayActionConfirmText()
        {
            if (gameplayActionConfirmPanel == null) return;
            bool retry = pendingGameplayAction == GameplayButtonCommand.Command.Retry;
            bool closeDrawing = pendingGameplayAction == GameplayButtonCommand.Command.CloseDrawing;
            Transform card = gameplayActionConfirmPanel.transform.Find("GameplayActionConfirmCard");
            if (card == null) return;
            Text message = card.Find("GameplayActionConfirmMessage")?.GetComponent<Text>();
            if (message != null)
                message.text = LocalizationManager.T(closeDrawing
                    ? "draw_cancel_confirm_message"
                    : retry
                        ? "menu_retry_confirm_message"
                        : "menu_stage_select_confirm_message");
            Text confirm = card.Find("GameplayActionConfirmButton")?.GetComponentInChildren<Text>(true);
            if (confirm != null)
                confirm.text = LocalizationManager.T(closeDrawing
                    ? "draw_cancel_confirm_yes"
                    : retry
                        ? "menu_retry_confirm_yes"
                        : "menu_stage_select_confirm_yes");
            Text cancel = card.Find("GameplayActionCancelButton")?.GetComponentInChildren<Text>(true);
            if (cancel != null) cancel.text = LocalizationManager.T("cancel");
        }

        public void ShowSpeciesSwapConfirm(
            string requesterName,
            DrawManager.Species requestedSpecies,
            DrawManager.Species offeredSpecies)
        {
            EnsureSpeciesSwapConfirmPanel();
            if (speciesSwapConfirmPanel == null)
            {
                return;
            }

            speciesSwapRequesterName = requesterName;
            speciesSwapRequestedSpecies = requestedSpecies;
            speciesSwapOfferedSpecies = offeredSpecies;
            speciesSwapWaitingForResponse = false;
            speciesSwapConfirmingOutgoing = false;
            RefreshSpeciesSwapText();
            speciesSwapConfirmPanel.SetActive(true);
            speciesSwapConfirmPanel.transform.SetAsLastSibling();
        }

        public void ShowSpeciesSwapPending(
            string targetName,
            DrawManager.Species requestedSpecies,
            DrawManager.Species offeredSpecies)
        {
            EnsureSpeciesSwapConfirmPanel();
            if (speciesSwapConfirmPanel == null)
            {
                return;
            }

            speciesSwapRequesterName = targetName;
            speciesSwapRequestedSpecies = requestedSpecies;
            speciesSwapOfferedSpecies = offeredSpecies;
            speciesSwapWaitingForResponse = true;
            speciesSwapConfirmingOutgoing = false;
            RefreshSpeciesSwapText();
            speciesSwapConfirmPanel.SetActive(true);
            speciesSwapConfirmPanel.transform.SetAsLastSibling();
        }

        public void ShowOutgoingSpeciesSwapConfirm(
            string targetName,
            DrawManager.Species requestedSpecies,
            DrawManager.Species offeredSpecies)
        {
            EnsureSpeciesSwapConfirmPanel();
            if (speciesSwapConfirmPanel == null)
            {
                return;
            }

            speciesSwapRequesterName = targetName;
            speciesSwapRequestedSpecies = requestedSpecies;
            speciesSwapOfferedSpecies = offeredSpecies;
            speciesSwapWaitingForResponse = false;
            speciesSwapConfirmingOutgoing = true;
            RefreshSpeciesSwapText();
            speciesSwapConfirmPanel.SetActive(true);
            speciesSwapConfirmPanel.transform.SetAsLastSibling();
        }

        public void HideSpeciesSwapConfirm()
        {
            if (speciesSwapConfirmPanel != null)
            {
                speciesSwapConfirmPanel.SetActive(false);
            }
        }

        private void EnsureSpeciesSwapConfirmPanel()
        {
            if (speciesSwapConfirmPanel != null)
            {
                return;
            }

            Font font = statusText != null && statusText.font != null
                ? statusText.font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            speciesSwapConfirmPanel = new GameObject(
                "SpeciesSwapConfirmPanel",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            speciesSwapConfirmPanel.transform.SetParent(transform, false);
            RectTransform rect = speciesSwapConfirmPanel.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(600f, 280f);
            Image paper = speciesSwapConfirmPanel.GetComponent<Image>();
            DoodlePaperUi.Apply(paper, new Color(1f, 0.965f, 0.78f, 1f));
            Outline outline = speciesSwapConfirmPanel.AddComponent<Outline>();
            outline.enabled = false;

            Text title = CreateClearText(
                "SpeciesSwapTitle",
                speciesSwapConfirmPanel.transform,
                font,
                30,
                TextAnchor.MiddleCenter,
                new Vector2(0f, 92f),
                new Vector2(540f, 48f));
            title.text = LocalizationManager.T("draw_species_swap_title");
            title.fontStyle = FontStyle.Bold;
            title.color = new Color(0.12f, 0.16f, 0.2f, 1f);

            Text message = CreateClearText(
                "SpeciesSwapMessage",
                speciesSwapConfirmPanel.transform,
                font,
                23,
                TextAnchor.MiddleCenter,
                new Vector2(0f, 28f),
                new Vector2(530f, 82f));
            message.color = new Color(0.04f, 0.07f, 0.11f, 1f);

            Button accept = CreateClearButton(
                "SpeciesSwapAcceptButton",
                speciesSwapConfirmPanel.transform,
                font,
                new Vector2(-125f, -82f),
                new Vector2(220f, 66f),
                new Color(0.3f, 0.78f, 0.42f, 1f));
            accept.GetComponentInChildren<Text>().text = LocalizationManager.T("draw_species_swap_accept");
            accept.onClick.AddListener(ConfirmSpeciesSwapDialog);

            Button reject = CreateClearButton(
                "SpeciesSwapRejectButton",
                speciesSwapConfirmPanel.transform,
                font,
                new Vector2(125f, -82f),
                new Vector2(220f, 66f),
                new Color(0.94f, 0.46f, 0.36f, 1f));
            reject.GetComponentInChildren<Text>().text = LocalizationManager.T("draw_species_swap_reject");
            reject.onClick.AddListener(CancelSpeciesSwapDialog);
            speciesSwapConfirmPanel.SetActive(false);
        }

        private void ConfirmSpeciesSwapDialog()
        {
            StageManager manager = ResolveStageManager();
            if (speciesSwapConfirmingOutgoing)
            {
                manager?.ConfirmOutgoingSpeciesSwapRequest();
            }
            else
            {
                manager?.AcceptSpeciesSwapRequest();
            }
        }

        private void CancelSpeciesSwapDialog()
        {
            StageManager manager = ResolveStageManager();
            if (speciesSwapConfirmingOutgoing)
            {
                manager?.CancelOutgoingSpeciesSwapRequest();
            }
            else
            {
                manager?.RejectSpeciesSwapRequest();
            }
        }

        private void RefreshSpeciesSwapText()
        {
            if (speciesSwapConfirmPanel == null)
            {
                return;
            }

            Text title = speciesSwapConfirmPanel.transform.Find("SpeciesSwapTitle")?.GetComponent<Text>();
            if (title != null)
            {
                title.text = LocalizationManager.T(speciesSwapWaitingForResponse
                    ? "draw_species_swap_pending_title"
                    : "draw_species_swap_title");
                title.color = new Color(0.12f, 0.16f, 0.2f, 1f);
            }
            Text message = speciesSwapConfirmPanel.transform.Find("SpeciesSwapMessage")?.GetComponent<Text>();
            if (message != null)
            {
                message.text = LocalizationManager.Format(
                    speciesSwapWaitingForResponse
                        ? "draw_species_swap_pending_detail"
                        : speciesSwapConfirmingOutgoing
                            ? "draw_species_swap_outgoing_confirm"
                            : "draw_species_swap_request",
                    speciesSwapRequesterName,
                    LocalizationManager.T(StageSpeciesRules.GetSpeciesLocalizationKey(speciesSwapRequestedSpecies)),
                    LocalizationManager.T(StageSpeciesRules.GetSpeciesLocalizationKey(speciesSwapOfferedSpecies)));
                message.color = new Color(0.04f, 0.07f, 0.11f, 1f);
            }
            Transform acceptButton = speciesSwapConfirmPanel.transform.Find("SpeciesSwapAcceptButton");
            Transform rejectButton = speciesSwapConfirmPanel.transform.Find("SpeciesSwapRejectButton");
            if (acceptButton != null) acceptButton.gameObject.SetActive(!speciesSwapWaitingForResponse);
            if (rejectButton != null) rejectButton.gameObject.SetActive(!speciesSwapWaitingForResponse);
            Text accept = acceptButton?.Find("SpeciesSwapAcceptButtonLabel")?.GetComponent<Text>();
            if (accept != null) accept.text = LocalizationManager.T(speciesSwapConfirmingOutgoing
                ? "draw_species_swap_send"
                : "draw_species_swap_accept");
            Text reject = rejectButton?.Find("SpeciesSwapRejectButtonLabel")?.GetComponent<Text>();
            if (reject != null) reject.text = LocalizationManager.T(speciesSwapConfirmingOutgoing
                ? "cancel"
                : "draw_species_swap_reject");
        }

        public void HideLeaveSessionConfirm()
        {
            if (leaveSessionConfirmPanel != null)
            {
                leaveSessionConfirmPanel.SetActive(false);
            }
        }

        private void EnsureLeaveSessionConfirmPanel()
        {
            if (leaveSessionConfirmPanel != null)
            {
                return;
            }

            Font font = statusText != null && statusText.font != null
                ? statusText.font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            leaveSessionConfirmPanel = new GameObject("LeaveSessionConfirmPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            leaveSessionConfirmPanel.transform.SetParent(transform, false);
            RectTransform rect = leaveSessionConfirmPanel.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(520f, 250f);
            Image paper = leaveSessionConfirmPanel.GetComponent<Image>();
            DoodlePaperUi.Apply(paper, new Color(0.985f, 0.975f, 0.925f, 1f));
            Outline outline = leaveSessionConfirmPanel.AddComponent<Outline>();
            outline.enabled = false;

            Text message = CreateClearText(
                "LeaveSessionMessage",
                leaveSessionConfirmPanel.transform,
                font,
                24,
                TextAnchor.MiddleCenter,
                new Vector2(0f, 48f),
                new Vector2(450f, 90f));
            message.color = new Color(0.04f, 0.07f, 0.11f, 1f);
            message.fontStyle = FontStyle.Bold;

            Button leave = CreateClearButton(
                "LeaveSessionConfirmButton",
                leaveSessionConfirmPanel.transform,
                font,
                new Vector2(-120f, -66f),
                new Vector2(210f, 64f),
                new Color(1f, 0.42f, 0.32f, 1f));
            leave.GetComponentInChildren<Text>().text = LocalizationManager.T("menu_leave_session_yes");
            leave.onClick.AddListener(() => ResolveStageManager()?.ConfirmLeaveSession());

            Button cancel = CreateClearButton(
                "LeaveSessionCancelButton",
                leaveSessionConfirmPanel.transform,
                font,
                new Vector2(120f, -66f),
                new Vector2(180f, 64f),
                new Color(0.72f, 0.88f, 0.96f, 1f));
            cancel.GetComponentInChildren<Text>().text = LocalizationManager.T("cancel");
            cancel.onClick.AddListener(HideLeaveSessionConfirm);
            leaveSessionConfirmPanel.SetActive(false);
        }

        public void HideMenu()
        {
            HideGameplayActionConfirm();
            if (menuPanel != null)
            {
                ResolveMenuDrawer();
                if (menuDrawer != null)
                {
                    menuDrawer.CloseImmediate();
                }
                else
                {
                    menuPanel.SetActive(false);
                }
            }

            ResolveStageManager()?.SetGameplayMenuOverlayActive(false);
            RefreshHudVisibility();
        }

        public void ToggleGameplayHudDrawer()
        {
            if (gameplayHudPanel == null || !gameplayHudPanel.activeSelf)
            {
                return;
            }

            ResolveMenuDrawer();
            // SlidingMenuPanel stays active while its close animation finishes.
            // Its logical IsOpen flag changes immediately, so using activeSelf
            // here used to discard TAB presses during that short transition.
            bool menuShowing = menuPanel != null
                && (menuDrawer != null ? menuDrawer.IsOpen : menuPanel.activeSelf);
            if (menuShowing)
            {
                return;
            }

            ResolveGameplayDrawer();
            GameSfx.Play(SfxId.UiTabChange);
            gameplayHudDrawer?.Toggle();
        }

        public bool IsGameplayDrawerShowing => gameplayHudDrawer != null && gameplayHudDrawer.IsOpen;
        public void CloseGameplayHudDrawer() => gameplayHudDrawer?.Close();

        public void SetStageSelect(bool selecting)
        {
            stageSelecting = selecting;
            if (stageSelectPanel != null)
            {
                stageSelectPanel.SetActive(selecting);
                if (selecting)
                {
                    StageSelectVisualPolisher polisher = stageSelectPanel.GetComponent<StageSelectVisualPolisher>();
                    if (polisher == null)
                    {
                        polisher = stageSelectPanel.AddComponent<StageSelectVisualPolisher>();
                    }

                    polisher.Polish();
                    ApplyModernTheme();
                    ApplyStageSelectLockedState();
                    // ApplyModernTheme also touches panel Images. Restore the
                    // per-world paper colors after it, including the first frame
                    // entered from the title screen.
                    polisher.RefreshWorldCardColors();
                }
            }

            if (selecting)
            {
                SetTitle(false);
            }

            if (menuPanel != null && selecting)
            {
                menuPanel.SetActive(false);
            }

            RefreshHudVisibility();
        }

        public void SetStageSelectLocked(bool locked)
        {
            stageSelectLocked = locked;
            ApplyStageSelectLockedState();
        }

        private void ApplyStageSelectLockedState()
        {
            if (stageSelectPanel == null)
            {
                return;
            }

            Button[] buttons = stageSelectPanel.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] != null && buttons[i].name != "StageSelectPreviousPageButton"
                    && buttons[i].name != "StageSelectNextPageButton")
                {
                    buttons[i].interactable = !stageSelectLocked
                        || buttons[i].name == "StageSelectLeaveSessionButton";
                }
            }

            EnsureStageSelectLockedPanel();
            if (stageSelectLockedPanel != null)
            {
                stageSelectLockedPanel.SetActive(stageSelectLocked && stageSelectPanel.activeInHierarchy);
            }

            DemoAccessPolicy.ApplyStageSelectRestrictions(stageSelectPanel, stageSelectLocked);
            stageSelectPanel.GetComponent<StageSelectVisualPolisher>()?.SetChoicesLocked(stageSelectLocked);
        }

        private void EnsureStageSelectLockedPanel()
        {
            if (stageSelectLockedPanel != null || stageSelectPanel == null)
            {
                return;
            }

            Font font = statusText != null && statusText.font != null
                ? statusText.font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            stageSelectLockedPanel = new GameObject("StageSelectLockedPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            stageSelectLockedPanel.transform.SetParent(stageSelectPanel.transform, false);
            RectTransform rect = stageSelectLockedPanel.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, 84f);
            rect.sizeDelta = new Vector2(760f, 78f);
            DoodlePaperUi.Apply(stageSelectLockedPanel.GetComponent<Image>(),
                new Color(0.96f, 0.93f, 0.82f, 0.92f));

            GameObject textObject = new GameObject("StageSelectLockedText", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            textObject.transform.SetParent(stageSelectLockedPanel.transform, false);
            Text text = textObject.GetComponent<Text>();
            LocalizedUiTextPresenter.Bind(text);
            stageSelectLockedText = text;
            text.font = font;
            text.text = LocalizationManager.T("multi_host_selecting_stage");
            text.fontSize = 24;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.black;
            RectTransform textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(18f, 0f);
            textRect.offsetMax = new Vector2(-250f, 0f);

            Button leave = CreateClearButton(
                "StageSelectLeaveSessionButton",
                stageSelectLockedPanel.transform,
                font,
                new Vector2(255f, 0f),
                new Vector2(210f, 54f),
                new Color(1f, 0.62f, 0.54f, 0.98f));
            stageSelectLeaveLabel = leave.GetComponentInChildren<Text>(true);
            if (stageSelectLeaveLabel != null)
            {
                stageSelectLeaveLabel.text = LocalizationManager.T("menu_leave_session");
                stageSelectLeaveLabel.fontSize = 19;
            }
            leave.onClick.AddListener(() => ResolveStageManager()?.RequestLeaveSession());
            stageSelectLockedPanel.SetActive(false);
        }

        public void SetTitle(bool showing)
        {
            titleShowing = showing;
            // Every route back to the title (including a remote host ending the
            // session) must discard the gameplay drawer state.  Otherwise the
            // drawer survives beside the title UI because it lives on the same
            // persistent canvas.
            if (showing)
            {
                SetMulti(false);
                SetOption(false);
                HideMenu();
                HideLeaveSessionConfirm();
                HideGameplayActionConfirm();
                HideSpeciesSwapConfirm();
                HideTitleExitConfirmation();
            }
            if (titlePanel != null)
            {
                titlePanel.SetActive(showing);
            }

            if (showing)
            {
                ApplyModernTheme();
            }

            if (!showing)
            {
                SetMulti(false);
                SetOption(false);
            }

            RefreshHudVisibility();
        }

        public void SetMulti(bool showing)
        {
            multiShowing = showing;
            if (multiPanel != null)
            {
                multiPanel.SetActive(showing);
            }

            if (titlePanel != null && titleShowing)
            {
                titlePanel.SetActive(!multiShowing && !optionShowing);
            }

            if (showing)
            {
                SetOption(false);
                ApplyModernTheme();
            }

            RefreshHudVisibility();
        }

        public void SetOption(bool showing)
        {
            optionShowing = showing;
            ResolveStageManager()?.SetOptionOverlayActive(showing);
            if (optionPanel != null)
            {
                optionPanel.SetActive(showing);
            }

            if (titlePanel != null && titleShowing)
            {
                titlePanel.SetActive(!multiShowing && !optionShowing);
            }

            if (showing)
            {
                SetMulti(false);
                ApplyModernTheme();
            }

            RefreshHudVisibility();
        }

        public void OpenOption(bool returnToGameplayMenu)
        {
            optionReturnToGameplayMenu = returnToGameplayMenu;
            SetOption(true);
        }

        public void CloseOption()
        {
            OptionSettingsController settings = optionPanel != null
                ? optionPanel.GetComponent<OptionSettingsController>()
                : null;
            if (settings != null && !settings.CommitSettings()) return;
            bool reopenGameplayMenu = optionShowing && optionReturnToGameplayMenu;
            optionReturnToGameplayMenu = false;
            SetOption(false);
            if (reopenGameplayMenu)
            {
                ToggleMenu();
            }
        }

        public bool TryCloseOptionPopup()
        {
            OptionSettingsController settings = optionPanel != null
                ? optionPanel.GetComponent<OptionSettingsController>()
                : null;
            return settings != null && settings.TryClosePopup();
        }

        public bool TryHandleTitleGamepadBack()
        {
            if (titleExitConfirmationPanel != null && titleExitConfirmationPanel.activeInHierarchy)
            {
                if (localPlayNoticeShowing) return true;
                HideTitleExitConfirmation();
                return true;
            }
            return TryCloseOptionPopup();
        }

        public bool IsTitleExitConfirmationShowing => titleExitConfirmationPanel != null && titleExitConfirmationPanel.activeInHierarchy;
        public Transform TitleExitDialog => titleExitConfirmationPanel != null ? titleExitConfirmationPanel.transform : null;
        public bool IsTitleSubmenuShowing =>
            multiShowing && multiPanel != null && multiPanel.activeInHierarchy
            || optionShowing && optionPanel != null && optionPanel.activeInHierarchy;
        public bool IsOptionShowing => optionShowing && optionPanel != null && optionPanel.activeInHierarchy;
        public bool IsGameplayMenuShowing => menuPanel != null
            && (menuDrawer != null ? menuDrawer.IsOpen : menuPanel.activeInHierarchy);
        public bool IsGameplayOverlayShowing => drawing
            || optionShowing
            || IsGameplayMenuShowing
            || gameplayHudDrawer != null && gameplayHudDrawer.IsOpen;

        private void ConfigureMenuForLocalPlayers()
        {
            ResolveMenuDrawer();
            StageManager manager = ResolveStageManager();
            bool split = manager != null && manager.ShouldUseLocalSplitScreen
                && manager.LocalPlayers.Count > 1;
            menuDrawer?.SetLocalSplitLayout(split);
        }

        public void SetStageEditor(bool editing)
        {
            stageEditing = editing;
            if (stageEditorPanel != null)
            {
                stageEditorPanel.SetActive(editing);
            }

            if (menuPanel != null && editing)
            {
                menuPanel.SetActive(false);
            }

            RefreshHudVisibility();
        }

        public void SetEditorTestMode(bool testing)
        {
            EnsureEditorTestReturnButton();
            if (editorTestReturnButton != null)
            {
                editorTestReturnButton.gameObject.SetActive(testing);
                if (testing)
                {
                    editorTestReturnButton.transform.SetAsLastSibling();
                }
            }

            if (clearNextButton != null)
            {
                clearNextButton.gameObject.SetActive(!testing);
            }

            if (clearBackButton != null)
            {
                RectTransform backRect = clearBackButton.GetComponent<RectTransform>();
                if (backRect != null)
                {
                    backRect.anchoredPosition = testing ? new Vector2(0f, -142f) : new Vector2(155f, -142f);
                }
            }

            RefreshClearPanelText();
            RefreshText();
        }

        public void SetCleared(bool cleared, string stageId = null, string nextStageId = null)
        {
            bool wasCleared = this.cleared;
            this.cleared = cleared;
            clearStageId = stageId;
            clearNextStageId = nextStageId;
            EnsureClearPanel();
            playtestFeedback?.SetClearContext(cleared, nextStageId);
            if (clearPanel != null)
            {
                clearPanel.SetActive(cleared);
                if (cleared)
                {
                    clearPanel.transform.SetAsLastSibling();
                    if (editorTestReturnButton != null && editorTestReturnButton.gameObject.activeSelf)
                    {
                        editorTestReturnButton.transform.SetAsLastSibling();
                    }
                    clearAnimTime = 0f;
                    ConfigureClearCelebrationVariant();
                    RefreshClearPanelText();
                    RefreshClearAuthority();
                    ApplyModernTheme();
                    SketchbookUiPilot.StyleClearActions(clearPanel);
                    RectTransform popup = clearPanel.transform.Find("StageClearResult") as RectTransform;
                    clearCharacterParade?.Begin(ResolveStageManager(), popup);
                    playtestFeedback?.BringClearButtonForward();
                    if (!wasCleared)
                    {
                        if (clearCelebrationSfxRoutine != null) StopCoroutine(clearCelebrationSfxRoutine);
                        clearCelebrationSfxRoutine = StartCoroutine(PlayClearCelebrationSfx());
                    }
                }
            }

            if (!cleared && clearCelebrationSfxRoutine != null)
            {
                StopCoroutine(clearCelebrationSfxRoutine);
                clearCelebrationSfxRoutine = null;
            }

            if (!cleared)
            {
                clearCharacterParade?.End();
            }

            RefreshHudVisibility();
            RefreshText();
        }

        private IEnumerator PlayClearCelebrationSfx()
        {
            yield return new WaitForSecondsRealtime(0.12f);
            if (!cleared) yield break;
            GameSfx.Play(SfxId.ClearStampImpact);
            yield return new WaitForSecondsRealtime(0.17f);
            if (!cleared) yield break;
            GameSfx.Play(SfxId.ClearCelebrationChime, clearCelebrationVariant == 3 ? 1.12f : 1f);
            clearCelebrationSfxRoutine = null;
        }

        private void RefreshHudVisibility()
        {
            ResolveGameplayDrawer();
            ResolveMenuDrawer();
            if (gameplayHudPanel != null)
            {
                bool menuShowing = menuDrawer != null ? menuDrawer.IsOpen : menuPanel != null && menuPanel.activeSelf;
                bool visible = !titleShowing && !multiShowing && !optionShowing && !stageSelecting && !stageEditing && !drawing && !cleared;
                gameplayHudPanel.SetActive(visible);
                if (!visible || menuShowing)
                {
                    gameplayHudDrawer?.Close();
                }
            }
        }

        private void ResolveGameplayDrawer()
        {
            if (gameplayHudDrawer == null && gameplayHudPanel != null)
            {
                gameplayHudDrawer = gameplayHudPanel.GetComponentInChildren<GameplayHudDrawer>(true);
            }
        }

        private void EnsureGameplayControlHint()
        {
            if (gameplayHudPanel == null
                || gameplayHudPanel.transform.Find("GameplayControlHint") != null)
            {
                return;
            }

            Font font = GetComponentInChildren<Text>(true)?.font;
            GameObject root = new GameObject("GameplayControlHint", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image));
            root.transform.SetParent(gameplayHudPanel.transform, false);
            RectTransform rect = root.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(14f, -14f);
            rect.sizeDelta = new Vector2(300f, 64f);
            Image paper = root.GetComponent<Image>();
            DoodlePaperUi.Apply(paper, new Color(0.99f, 0.97f, 0.86f, 0.78f));
            paper.raycastTarget = false;
            Outline outline = root.AddComponent<Outline>();
            outline.enabled = false;

            GameObject textObject = new GameObject("Text", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Text));
            textObject.transform.SetParent(root.transform, false);
            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(10f, 4f);
            textRect.offsetMax = new Vector2(-10f, -4f);
            Text text = textObject.GetComponent<Text>();
            LocalizedUiTextPresenter.Bind(text);
            text.font = font;
            text.fontSize = 15;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleLeft;
            text.color = new Color(0.12f, 0.1f, 0.08f, 0.92f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;

            GameplayControlHintPresenter presenter = root.AddComponent<GameplayControlHintPresenter>();
            presenter.Configure(text, ResolveStageManager());
            root.transform.SetAsFirstSibling();
        }

        private void EnsurePlaytestFeedback()
        {
            playtestFeedback = GetComponent<PlaytestFeedbackController>();
            if (playtestFeedback == null)
            {
                playtestFeedback = gameObject.AddComponent<PlaytestFeedbackController>();
            }
            playtestFeedback.Configure(titlePanel, clearPanel);
        }

        private void ResolveMenuDrawer()
        {
            if (menuDrawer == null && menuPanel != null)
            {
                menuDrawer = menuPanel.GetComponent<SlidingMenuPanel>();
                if (menuDrawer == null)
                {
                    menuDrawer = menuPanel.AddComponent<SlidingMenuPanel>();
                }
            }
        }

        private static void SetPanelActive(GameObject panel, bool active)
        {
            if (panel != null)
            {
                panel.SetActive(active);
            }
        }

        private void ApplyModernTheme()
        {
            DoodleUiDirector director = GetComponent<DoodleUiDirector>();
            director?.RefreshDynamicTheme();
        }

        private void EnsureClearPanel()
        {
            if (clearPanel == null)
            {
                clearPanel = new GameObject("ClearPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                clearPanel.transform.SetParent(transform, false);
                clearPanel.SetActive(false);
            }

            Image dim = clearPanel.GetComponent<Image>();
            if (dim != null)
            {
                dim.color = new Color(0.025f, 0.055f, 0.08f, 0.68f);
            }

            Stretch(clearPanel.GetComponent<RectTransform>());

            Transform existing = clearPanel.transform.Find("StageClearResult");
            if (existing != null)
            {
                return;
            }

            for (int i = 0; i < clearPanel.transform.childCount; i++)
            {
                clearPanel.transform.GetChild(i).gameObject.SetActive(false);
            }

            Font font = GetComponentInChildren<Text>(true)?.font;
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }

            GameObject result = new GameObject("StageClearResult", typeof(RectTransform));
            result.transform.SetParent(clearPanel.transform, false);
            RectTransform resultRect = result.GetComponent<RectTransform>();
            resultRect.anchorMin = new Vector2(0.5f, 0.5f);
            resultRect.anchorMax = new Vector2(0.5f, 0.5f);
            resultRect.pivot = new Vector2(0.5f, 0.5f);
            resultRect.anchoredPosition = Vector2.zero;
            resultRect.sizeDelta = new Vector2(820f, 460f);

            Image paper = result.AddComponent<Image>();
            DoodlePaperUi.Apply(paper, new Color(0.99f, 0.975f, 0.89f, 1f));
            Outline paperOutline = result.AddComponent<Outline>();
            paperOutline.enabled = false;
            Shadow paperShadow = result.AddComponent<Shadow>();
            paperShadow.effectColor = new Color(0f, 0f, 0f, 0.26f);
            paperShadow.effectDistance = new Vector2(11f, -12f);

            CreateClearPaintStroke(result.transform, "ClearStampPaint", new Vector2(0f, 94f),
                new Vector2(650f, 112f), new Color(1f, 0.76f, 0.08f, 0.28f));
            CreateDynamicClearPetals(result.transform);

            GameObject stageTicket = new GameObject("ClearStageTicket", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            stageTicket.transform.SetParent(result.transform, false);
            RectTransform ticketRect = stageTicket.GetComponent<RectTransform>();
            ticketRect.anchorMin = ticketRect.anchorMax = new Vector2(0.5f, 0.5f);
            ticketRect.pivot = new Vector2(0.5f, 0.5f);
            ticketRect.anchoredPosition = new Vector2(0f, 92f);
            ticketRect.sizeDelta = new Vector2(590f, 132f);
            clearStamp = ticketRect;
            clearStampImage = stageTicket.GetComponent<Image>();
            DoodlePaperUi.Apply(clearStampImage, new Color(1f, 0.96f, 0.78f, 0.96f));
            clearStampOutline = stageTicket.AddComponent<Outline>();
            clearStampOutline.enabled = false;
            Shadow stampShadow = stageTicket.AddComponent<Shadow>();
            stampShadow.effectColor = new Color(0f, 0f, 0f, 0.2f);
            stampShadow.effectDistance = new Vector2(7f, -8f);

            CreateClearStamp(result.transform);

            clearStageText = CreateClearText("ClearStage", stageTicket.transform, font, 39, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(540f, 102f));
            clearStageText.fontStyle = FontStyle.Bold;
            clearStageText.color = new Color(0.58f, 0.09f, 0.07f, 1f);
            clearStageText.lineSpacing = 0.9f;

            Button next = CreateClearButton("NextStageButton", result.transform, font, new Vector2(-155f, -142f), new Vector2(270f, 82f), new Color(0.38f, 0.86f, 0.38f, 1f));
            clearNextButton = next;
            clearNextLabel = next.GetComponentInChildren<Text>();
            next.onClick.AddListener(() => ResolveStageManager()?.GoToNextStage());

            Button back = CreateClearButton("BackToStageSelectButton", result.transform, font, new Vector2(155f, -142f), new Vector2(270f, 82f), new Color(0.25f, 0.76f, 0.9f, 1f));
            clearBackButton = back;
            clearBackLabel = back.GetComponentInChildren<Text>();
            back.onClick.AddListener(HandleClearBack);

            RefreshClearPanelText();
        }

        private StageManager ResolveStageManager()
        {
            if (stageManager == null)
            {
                stageManager = FindFirstObjectByType<StageManager>();
            }

            return stageManager;
        }

        private void HandleClearBack()
        {
            StageManager manager = ResolveStageManager();
            if (manager != null && manager.IsOnlineStageActive && !manager.IsOnlineStageHost)
            {
                return;
            }

            if (editorTestReturnButton != null && editorTestReturnButton.gameObject.activeSelf)
            {
                manager?.ReturnToStageEditor();
                return;
            }

            if (manager != null && manager.IsOnlineStageActive)
                manager.OpenStageSelectFromMultiLobby();
            else
                manager?.OpenStageSelect();
        }

        private void EnsureEditorTestReturnButton()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || NICO_DRAW_AI_TEST
            if (editorTestReturnButton != null)
            {
                return;
            }

            Transform existing = transform.Find("EditorTestReturnButton");
            if (existing != null)
            {
                editorTestReturnButton = existing.GetComponent<Button>();
                editorTestReturnLabel = existing.GetComponentInChildren<Text>(true);
                return;
            }

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }

            editorTestReturnButton = CreateClearButton(
                "EditorTestReturnButton",
                transform,
                font,
                Vector2.zero,
                new Vector2(260f, 62f),
                new Color(1f, 0.82f, 0.24f, 0.98f));
            RectTransform rect = editorTestReturnButton.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-28f, -24f);
            editorTestReturnLabel = editorTestReturnButton.GetComponentInChildren<Text>();
            editorTestReturnButton.onClick.AddListener(() => ResolveStageManager()?.ReturnToStageEditor());
            editorTestReturnButton.gameObject.SetActive(false);
#endif
        }

        private RectTransform CreateClearStamp(Transform parent)
        {
            GameObject stamp = new GameObject("ClearCelebrationDoodle", typeof(RectTransform));
            stamp.transform.SetParent(parent, false);
            RectTransform rect = stamp.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(-338f, 154f);
            rect.sizeDelta = new Vector2(72f, 72f);

            Color yellow = new Color(1f, 0.72f, 0.04f, 0.92f);
            CreateDoodleStar(stamp.transform, Vector2.zero, yellow);
            CreateBurstLines(rect);

            CreateDoodleStar(parent, new Vector2(340f, 148f), new Color(1f, 0.34f, 0.24f, 0.82f));
            CreateClearConfetti(parent);
            return rect;
        }

        private static void CreateClearCardFrame(Transform parent, Vector2 size)
        {
            Color graphite = new Color(0.16f, 0.13f, 0.09f, 0.72f);
            float x = size.x * 0.5f - 10f;
            float y = size.y * 0.5f - 10f;
            Image top = CreateClearBlock("PencilFrameTop", parent, new Vector2(0f, y), new Vector2(size.x - 24f, 3f), graphite);
            top.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -0.35f);
            Image bottom = CreateClearBlock("PencilFrameBottom", parent, new Vector2(0f, -y), new Vector2(size.x - 24f, 3f), graphite);
            bottom.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 0.25f);
            Image left = CreateClearBlock("PencilFrameLeft", parent, new Vector2(-x, 0f), new Vector2(3f, size.y - 24f), graphite);
            left.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 0.2f);
            Image right = CreateClearBlock("PencilFrameRight", parent, new Vector2(x, 0f), new Vector2(3f, size.y - 24f), graphite);
            right.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -0.25f);
        }

        private static void CreateClearPaintStroke(
            Transform parent,
            string name,
            Vector2 position,
            Vector2 size,
            Color color)
        {
            GameObject root = new GameObject(name, typeof(RectTransform));
            root.transform.SetParent(parent, false);
            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.anchoredPosition = position;
            rootRect.sizeDelta = size;
            for (int i = 0; i < 5; i++)
            {
                float t = i / 4f;
                Color stripeColor = new Color(color.r, color.g, color.b, color.a * (0.64f + t * 0.09f));
                Image stripe = CreateClearBlock("CrayonStripe" + i, root.transform,
                    new Vector2((i - 2f) * 3f, Mathf.Lerp(-size.y * 0.28f, size.y * 0.28f, t)),
                    new Vector2(size.x - Mathf.Abs(i - 2f) * 22f, Mathf.Max(7f, size.y * 0.2f)), stripeColor);
                stripe.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -1.2f + i * 0.55f);
            }
        }

        private static void CreateClearConfetti(Transform parent)
        {
            Vector2[] positions =
            {
                new Vector2(-350f, 76f), new Vector2(-312f, 44f), new Vector2(-365f, -18f),
                new Vector2(350f, 72f), new Vector2(315f, 42f), new Vector2(365f, -12f)
            };
            Color[] colors =
            {
                new Color(0.12f, 0.7f, 0.86f, 0.75f),
                new Color(1f, 0.72f, 0.05f, 0.78f),
                new Color(1f, 0.32f, 0.25f, 0.72f)
            };
            for (int i = 0; i < positions.Length; i++)
            {
                Image piece = CreateClearBlock("CrayonConfetti" + i, parent, positions[i],
                    new Vector2(i % 2 == 0 ? 22f : 14f, 5f), colors[i % colors.Length]);
                piece.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -38f + i * 17f);
            }
        }

        private void CreateDynamicClearPetals(Transform parent)
        {
            Color[] colors =
            {
                new Color(1f, 0.46f, 0.58f, 0.8f),
                new Color(1f, 0.72f, 0.14f, 0.8f),
                new Color(0.18f, 0.72f, 0.88f, 0.8f),
                new Color(0.48f, 0.82f, 0.34f, 0.8f)
            };

            for (int i = 0; i < clearPetals.Length; i++)
            {
                Image petal = CreateClearBlock("ClearPetal" + i, parent, Vector2.zero,
                    new Vector2(i % 3 == 0 ? 9f : 7f, i % 3 == 0 ? 22f : 17f), colors[i % colors.Length]);
                petal.raycastTarget = false;
                clearPetals[i] = petal.rectTransform;
            }
        }

        private void ConfigureClearCelebrationVariant()
        {
            clearCelebrationVariant = !string.IsNullOrEmpty(clearStageId) && clearStageId.EndsWith("-1", System.StringComparison.Ordinal)
                ? 1
                : !string.IsNullOrEmpty(clearStageId) && clearStageId.EndsWith("-2", System.StringComparison.Ordinal)
                    ? 2
                    : 3;

            Color paperColor;
            Color inkColor;
            Color[] petalColors;
            if (clearCelebrationVariant == 1)
            {
                paperColor = new Color(1f, 0.94f, 0.92f, 0.97f);
                inkColor = new Color(0.82f, 0.12f, 0.27f, 0.94f);
                petalColors = new[]
                {
                    new Color(1f, 0.46f, 0.58f, 0.82f),
                    new Color(1f, 0.68f, 0.76f, 0.78f),
                    new Color(0.94f, 0.28f, 0.48f, 0.76f)
                };
            }
            else if (clearCelebrationVariant == 2)
            {
                paperColor = new Color(0.91f, 0.98f, 1f, 0.97f);
                inkColor = new Color(0.04f, 0.48f, 0.72f, 0.94f);
                petalColors = new[]
                {
                    new Color(0.12f, 0.72f, 0.88f, 0.82f),
                    new Color(1f, 0.72f, 0.08f, 0.8f),
                    new Color(0.42f, 0.82f, 0.34f, 0.78f)
                };
            }
            else
            {
                paperColor = new Color(1f, 0.965f, 0.78f, 0.97f);
                inkColor = new Color(0.88f, 0.31f, 0.08f, 0.95f);
                petalColors = new[]
                {
                    new Color(1f, 0.65f, 0.04f, 0.84f),
                    new Color(1f, 0.3f, 0.2f, 0.8f),
                    new Color(0.55f, 0.32f, 0.88f, 0.78f)
                };
            }

            if (clearStampImage != null) clearStampImage.color = paperColor;
            if (clearStampOutline != null) clearStampOutline.effectColor = inkColor;
            if (clearStageText != null) clearStageText.color = new Color(inkColor.r * 0.72f, inkColor.g * 0.72f, inkColor.b * 0.72f, 1f);
            for (int i = 0; i < clearPetals.Length; i++)
            {
                RectTransform petal = clearPetals[i];
                if (petal == null) continue;
                Image image = petal.GetComponent<Image>();
                if (image != null) image.color = petalColors[i % petalColors.Length];
            }
        }

        private static Image CreateClearBlock(string name, Transform parent, Vector2 position, Vector2 size, Color color)
        {
            GameObject block = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            block.transform.SetParent(parent, false);
            RectTransform rect = block.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = block.GetComponent<Image>();
            image.color = color;
            return image;
        }

        private void CreateBurstLines(RectTransform root)
        {
            for (int i = 0; i < clearBurstLines.Length; i++)
            {
                GameObject line = new GameObject($"ClearBurst{i:00}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                line.transform.SetParent(root, false);
                RectTransform rect = line.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = new Vector2(i % 2 == 0 ? 25f : 17f, 3.5f);
                rect.localRotation = Quaternion.Euler(0f, 0f, (360f / clearBurstLines.Length) * i);
                Image image = line.GetComponent<Image>();
                image.color = i % 3 == 0 ? new Color(0.96f, 0.22f, 0.18f, 0.62f) : new Color(0.12f, 0.47f, 1f, 0.54f);
                clearBurstLines[i] = image;
            }
        }

        private Text CreateClearText(string name, Transform parent, Font font, int size, TextAnchor anchor, Vector2 position, Vector2 sizeDelta)
        {
            GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            textObject.transform.SetParent(parent, false);
            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = sizeDelta;
            Text text = textObject.GetComponent<Text>();
            LocalizedUiTextPresenter.Bind(text);
            text.font = font;
            text.fontSize = size;
            text.alignment = anchor;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 14;
            text.resizeTextMaxSize = size;
            return text;
        }

        private Button CreateClearButton(string name, Transform parent, Font font, Vector2 position, Vector2 size, Color color)
        {
            GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            RectTransform rect = buttonObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = buttonObject.GetComponent<Image>();
            DoodlePaperUi.Apply(image, color);
            Outline outline = buttonObject.AddComponent<Outline>();
            outline.enabled = false;
            Shadow shadow = buttonObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.2f);
            shadow.effectDistance = new Vector2(7f, -7f);
            Button button = buttonObject.GetComponent<Button>();
            ColorBlock colors = button.colors;
            colors.highlightedColor = Color.Lerp(color, Color.white, 0.25f);
            colors.pressedColor = Color.Lerp(color, Color.black, 0.12f);
            colors.disabledColor = new Color(0.65f, 0.63f, 0.56f, 0.55f);
            button.colors = colors;

            CreateClearBlock($"{name}CrayonHighlight", buttonObject.transform,
                new Vector2(0f, size.y * 0.5f - 8f), new Vector2(size.x - 14f, 5f),
                new Color(1f, 1f, 1f, 0.22f));

            Text label = CreateClearText($"{name}Label", buttonObject.transform, font, 24, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(size.x - 28f, size.y - 16f));
            label.fontStyle = FontStyle.Bold;
            label.color = new Color(0.08f, 0.07f, 0.06f, 1f);
            return button;
        }

        private void CreateDoodleStar(Transform parent, Vector2 position, Color color)
        {
            CreateDoodleLine(parent, position, new Vector2(44f, 5f), color);
            CreateDoodleLine(parent, position, new Vector2(44f, 5f), color).transform.localRotation = Quaternion.Euler(0f, 0f, 60f);
            CreateDoodleLine(parent, position, new Vector2(44f, 5f), color).transform.localRotation = Quaternion.Euler(0f, 0f, 120f);
        }

        private static GameObject CreateDoodleLine(Transform parent, Vector2 position, Vector2 size, Color color)
        {
            GameObject line = new GameObject("ClearDoodleLine", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            line.transform.SetParent(parent, false);
            RectTransform rect = line.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.Euler(0f, 0f, -8f);
            line.GetComponent<Image>().color = color;
            return line;
        }

        private void RefreshClearPanelText()
        {
            if (clearTitleText != null)
            {
                clearTitleText.text = LocalizationManager.T("stage_clear_title");
            }

            if (clearStageText != null)
            {
                string body = string.IsNullOrEmpty(clearStageId)
                    ? LocalizationManager.T("stage_clear_body_generic")
                    : LocalizationManager.Format("stage_clear_body", clearStageId);
                StageManager manager = ResolveStageManager();
                bool waitingForHost = manager != null
                    && manager.IsOnlineStageActive
                    && !manager.IsOnlineStageHost;
                clearStageText.text = waitingForHost
                    ? body + "\n" + LocalizationManager.T("multi_host_selecting_stage")
                    : body;
            }

            if (clearNextLabel != null)
            {
                clearNextLabel.text = string.IsNullOrEmpty(clearNextStageId)
                    ? LocalizationManager.T("stage_clear_all_done")
                    : LocalizationManager.Format("stage_clear_next", clearNextStageId);
            }

            if (clearBackLabel != null)
            {
                clearBackLabel.text = editorTestReturnButton != null && editorTestReturnButton.gameObject.activeSelf
                    ? LocalizationManager.T("stage_editor_return")
                    : LocalizationManager.T("stage_clear_back");
            }

            if (clearNextButton != null)
            {
                clearNextButton.gameObject.SetActive(!string.IsNullOrEmpty(clearNextStageId));
                clearNextButton.interactable = true;
            }

            RefreshClearAuthority();
        }

        private void RefreshClearAuthority()
        {
            StageManager manager = ResolveStageManager();
            bool canChooseDestination = manager == null
                || !manager.IsOnlineStageActive
                || manager.IsOnlineStageHost;
            if (clearNextButton != null)
                clearNextButton.gameObject.SetActive(canChooseDestination
                    && !string.IsNullOrEmpty(clearNextStageId));
            if (clearBackButton != null) clearBackButton.gameObject.SetActive(canChooseDestination);
        }

        private static void Stretch(RectTransform rect)
        {
            if (rect == null)
            {
                return;
            }

            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private void RefreshText()
        {
            RefreshGameplayMenu();
            RefreshGameplayActionConfirmText();
            RefreshTitleExitConfirmationText();
            RefreshSpeciesSwapText();
            if (stageSelectLockedText != null)
                stageSelectLockedText.text = LocalizationManager.T("multi_host_selecting_stage");
            if (stageSelectLeaveLabel != null)
                stageSelectLeaveLabel.text = LocalizationManager.T("menu_leave_session");
            if (editorTestReturnLabel != null)
            {
                editorTestReturnLabel.text = LocalizationManager.T("stage_editor_return_esc");
            }

            RefreshClearPanelText();
            if (statusText == null)
            {
                return;
            }

            if (cleared)
            {
                statusText.text = string.Empty;
            }
            else if (drawing)
            {
                statusText.text = LocalizationManager.T("status_draw");
            }
            else
            {
                statusText.text = LocalizationManager.T("status_play");
            }
        }
    }
}

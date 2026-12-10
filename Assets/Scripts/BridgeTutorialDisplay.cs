using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.Video;

namespace DrawBody.Prototype
{
    // Local presentation only. No stage-object IDs, physics or network state.
    // Two silent, text-free films share native, localized input overlays.
    public sealed class BridgeTutorialDisplay : MonoBehaviour
    {
        [SerializeField] Vector3 screenPosition = new Vector3(3.3f, 4.2f, 2f);
        [SerializeField] float worldWidth = 8.45f;
        StageManager manager;
        LocalCoopSessionManager localCoop;
        VideoPlayer movie;
        RenderTexture texture;
        Canvas screen;
        RawImage picture;
        Image keyCard, pencil, cursor;
        Text keyText;
        CanvasGroup cueGroup;
        bool cooperative, loaded, failed;
        string labelCache, languageCache;
        float nextModeCheck;

        public bool Cooperative => cooperative;
        public bool Prepared => movie != null && movie.isPrepared;
        public string VisiblePrompt => keyText != null ? keyText.text : "";
        public VideoPlayer Movie => movie;
        public Canvas Screen => screen;

        public static BridgeTutorialDisplay Install(Transform stageRoot)
        {
            var existing = stageRoot.GetComponentInChildren<BridgeTutorialDisplay>(true);
            if (existing != null) return existing;
            var owner = new GameObject("1-1 bridge tutorial projection");
            owner.transform.SetParent(stageRoot, false);
            return owner.AddComponent<BridgeTutorialDisplay>();
        }

        void Awake()
        {
            manager = FindFirstObjectByType<StageManager>();
            localCoop = manager != null ? manager.GetComponent<LocalCoopSessionManager>() : null;
            BuildScreen();
            texture = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32)
                { name = "Local bridge tutorial film" };
            texture.Create(); picture.texture = texture;
            movie = gameObject.AddComponent<VideoPlayer>();
            movie.playOnAwake = false; movie.isLooping = true;
            movie.audioOutputMode = VideoAudioOutputMode.None;
            movie.renderMode = VideoRenderMode.RenderTexture; movie.targetTexture = texture;
            movie.timeReference = VideoTimeReference.Freerun;
            movie.waitForFirstFrame = true; movie.skipOnDrop = false;
            movie.prepareCompleted += OnPrepared;
            movie.errorReceived += OnVideoError;
        }
        void OnEnable()
        {
            Camera.onPreCull += BeforeCamera;
            RenderPipelineManager.beginCameraRendering += BeforePipelineCamera;
            if (movie != null && loaded) { loaded = false; nextModeCheck = 0; }
        }
        void OnDisable()
        {
            Camera.onPreCull -= BeforeCamera;
            RenderPipelineManager.beginCameraRendering -= BeforePipelineCamera;
            if (movie != null) movie.Stop();
        }
        void OnDestroy()
        {
            if (movie != null) { movie.prepareCompleted -= OnPrepared; movie.errorReceived -= OnVideoError; movie.targetTexture = null; }
            if (texture != null) { texture.Release(); Destroy(texture); }
        }
        void OnPrepared(VideoPlayer player) { picture.enabled = true; player.Play(); }
        void OnVideoError(VideoPlayer player, string message)
        {
            failed = true; picture.enabled = false; cueGroup.alpha = 0;
            Debug.LogWarning("[Bridge tutorial] Video unavailable: " + message);
        }
        void Update()
        {
            if (manager == null || failed) return;
            if (Time.unscaledTime >= nextModeCheck)
            {
                nextModeCheck = Time.unscaledTime + .25f;
                bool next = manager.IsOnlineStageActive || manager.ShouldUseLocalSplitScreen;
                if (!loaded || next != cooperative)
                {
                    cooperative = next; loaded = true; picture.enabled = false; cueGroup.alpha = 0;
                    movie.Stop();
                    movie.url = Path.Combine(Application.streamingAssetsPath, "Tutorials", cooperative ? "bridge-multi.mp4" : "bridge-single.mp4");
                    movie.Prepare();
                }
            }
            if (!movie.isPrepared || !manager.IsGameplayActive) { cueGroup.alpha = 0; return; }
            RefreshCue((float)movie.time, cooperative, manager.ActivePlayerController?.InputBinding);
        }
        void BeforePipelineCamera(ScriptableRenderContext context, Camera camera) => BeforeCamera(camera);
        void BeforeCamera(Camera camera)
        {
            if (screen == null) return;
            var actor = localCoop != null ? localCoop.GetLocalPlayerForCamera(camera)
                : camera == Camera.main ? manager?.ActivePlayerController : null;
            screen.enabled = actor != null && manager != null && manager.IsGameplayActive && !failed;
            if (screen.enabled && movie.isPrepared)
            {
                string previous = labelCache;
                RefreshCue((float)movie.time, cooperative, actor.InputBinding);
                // A split-screen viewport may use a different controller family.
                if (previous != labelCache) Canvas.ForceUpdateCanvases();
            }
        }

        public struct Cue
        {
            public string Kind;
            public Vector2 World;
            public float Appear, Press, Vanish;
            public Cue(string kind, float x, float appear, float press, float vanish)
            { Kind = kind; World = new Vector2(x, 3.55f); Appear = appear; Press = press; Vanish = vanish; }
        }
        public static Cue CueAt(float t, bool coop)
        {
            float lead = coop ? 3.3f : 5.3f;
            if (t >= .45f && t < 2f) return new Cue("OPEN", -3.25f, .45f, 1.35f, 2f);
            if (!coop && t >= 2.1f && t < 3.35f) return new Cue("ADD", -2.6f, 2.1f, 3.1f, 3.35f);
            if (t >= (coop ? 2f : 4.1f) && t < lead)
                return new Cue("DRAW", -3.25f, coop ? 2f : 4.1f, coop ? 2.65f : 4.65f, lead);
            if (t >= lead + 4f && t < lead + 5.35f) return new Cue("F", -2.7f, lead + 4f, lead + 4.7f, lead + 5.35f);
            if (t >= lead + 6.85f && t < lead + 8.15f) return new Cue("F", -1.5f, lead + 6.85f, lead + 7.55f, lead + 8.15f);
            if (!coop && t >= 15.4f && t < 17.25f) return new Cue("Q", 2.85f, 15.4f, 16.3f, 17.25f);
            if (!coop && t >= 19.816667f && t < 21.166667f) return new Cue("Q", 3.8f, 19.816667f, 20.466667f, 21.166667f);
            return default;
        }
        public void RefreshCue(float time, bool coop, LocalPlayerInputBinding binding)
        {
            Cue cue = CueAt(time, coop);
            if (string.IsNullOrEmpty(cue.Kind)) { cueGroup.alpha = 0; return; }
            bool pad = binding != null && binding.HasUsableGamepad;
            bool ps = pad && binding.UsesPlayStationGlyphs;
            string confirm = ps ? "×" : "A";
            string view = ps ? "SHARE" : "VIEW";
            string logical = cue.Kind == "ADD" ? "+ " + LocalizationManager.T("character_add") + (pad ? "  [" + confirm + "]" : "")
                : cue.Kind == "OPEN" ? (pad ? coop ? view : (ps ? "L1 + " : "LB + ") + view : "TAB")
                : cue.Kind == "F" ? (pad ? ps ? "□" : "X" : "F")
                : cue.Kind == "Q" ? (pad ? ps ? "△" : "Y" : "Q")
                : (pad && !coop ? view : "");
            bool drawing = cue.Kind == "DRAW";
            float width = cue.Kind == "ADD" ? 560 : cue.Kind == "OPEN" && pad && !coop ? 360 : drawing && logical.Length > 0 ? 310 : drawing ? 130 : 200;
            keyCard.rectTransform.sizeDelta = new Vector2(width, 120);
            keyText.rectTransform.sizeDelta = new Vector2(width - 30, 96);
            if (logical != labelCache || languageCache != LocalizationManager.CurrentLanguageCode)
            {
                labelCache = logical; languageCache = LocalizationManager.CurrentLanguageCode;
                keyText.font = LocalizationManager.LoadFontForText(logical, LocalizationManager.LoadCurrentFont());
                keyText.text = LocalizedDisplayText.PrepareUi(keyText, logical);
            }
            keyText.resizeTextMaxSize = cue.Kind == "ADD" ? 46 : logical.Length > 5 ? 48 : 65;
            pencil.gameObject.SetActive(drawing);
            pencil.rectTransform.anchoredPosition = logical.Length > 0 ? new Vector2(-108, 0) : Vector2.zero;
            keyText.rectTransform.anchoredPosition = drawing && logical.Length > 0 ? new Vector2(42, 0) : Vector2.zero;
            keyText.rectTransform.sizeDelta = new Vector2(width - (drawing && logical.Length > 0 ? 120 : 30), 96);
            cueGroup.alpha = Mathf.Min(Mathf.Clamp01((time - cue.Appear) / .22f), Mathf.Clamp01((cue.Vanish - time) / .22f));
            bool pushed = time >= cue.Press && time < cue.Press + .23f;
            keyCard.color = pushed ? new Color(1, .84f, .42f) : cue.Kind == "ADD" ? new Color(.86f, .94f, .7f) : new Color(1, .99f, .94f);
            keyCard.rectTransform.localScale = Vector3.one * (pushed ? .89f : 1);
            keyCard.rectTransform.anchoredPosition = new Vector2(cue.World.x / (8.2f * 16f / 9f) * 1920, (cue.World.y - 1.4f) / 8.2f * 1080);
            cursor.gameObject.SetActive(time >= cue.Appear + .2f && time < cue.Press + .27f);
            float approach = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(cue.Appear + .2f, cue.Press - .1f, time));
            cursor.rectTransform.anchoredPosition = keyCard.rectTransform.anchoredPosition + Vector2.Lerp(new Vector2(130, -105), new Vector2(25, -15), approach);
        }

        void BuildScreen()
        {
            var root = new GameObject("Taped projection sheet", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(transform, false);
            root.transform.localPosition = screenPosition;
            root.transform.localScale = Vector3.one * (worldWidth / 1920);
            screen = root.GetComponent<Canvas>(); screen.renderMode = RenderMode.WorldSpace;
            screen.overrideSorting = true; screen.sortingOrder = -1;
            ((RectTransform)root.transform).sizeDelta = new Vector2(2080, 1240);
            var shadow = ImageAt("Paper shadow", root.transform, new Vector2(16, -18), new Vector2(2070, 1230), new Color(.18f, .24f, .2f, .14f));
            var paper = ImageAt("Paper border", root.transform, Vector2.zero, new Vector2(2080, 1240), new Color(.93f, .91f, .81f));
            picture = new GameObject("Silent film", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage)).GetComponent<RawImage>();
            picture.transform.SetParent(root.transform, false); picture.rectTransform.sizeDelta = new Vector2(1920, 1080);
            picture.raycastTarget = false; picture.enabled = false;
            for (int i = 0; i < 2; i++)
            {
                var tape = ImageAt("Masking tape", root.transform, new Vector2(i == 0 ? -875 : 875, 568), new Vector2(320, 95), new Color(.98f, .83f, .47f, .74f));
                tape.rectTransform.localRotation = Quaternion.Euler(0, 0, i == 0 ? 12 : -9);
            }
            var cues = new GameObject("Local translated input cues", typeof(RectTransform), typeof(CanvasGroup));
            cues.transform.SetParent(root.transform, false); ((RectTransform)cues.transform).sizeDelta = new Vector2(1920, 1080);
            cueGroup = cues.GetComponent<CanvasGroup>(); cueGroup.blocksRaycasts = false; cueGroup.interactable = false;
            keyCard = ImageAt("Action button", cues.transform, Vector2.zero, new Vector2(200, 120), Color.white);
            keyText = new GameObject("Localized action", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
            keyText.transform.SetParent(keyCard.transform, false); keyText.rectTransform.sizeDelta = new Vector2(530, 96);
            keyText.color = new Color(.14f, .21f, .25f); keyText.alignment = TextAnchor.MiddleCenter;
            keyText.resizeTextForBestFit = true; keyText.resizeTextMinSize = 24; keyText.resizeTextMaxSize = 46;
            keyText.horizontalOverflow = HorizontalWrapMode.Wrap; keyText.verticalOverflow = VerticalWrapMode.Truncate;
            keyText.supportRichText = false; keyText.raycastTarget = false;
            pencil = ImageAt("Draw icon", keyCard.transform, Vector2.zero, new Vector2(80, 80), new Color(.22f, .3f, .26f));
            pencil.sprite = DoodleRuntimeAssets.GetTitleMenuIconSprite(2); pencil.type = Image.Type.Simple;
            cursor = ImageAt("Demonstration press", cues.transform, Vector2.zero, new Vector2(68, 68), new Color(.95f, .53f, .04f));
            cursor.sprite = pencil.sprite; cursor.type = Image.Type.Simple; cursor.rectTransform.pivot = Vector2.zero;
            cueGroup.alpha = 0;
        }
        static Image ImageAt(string name, Transform parent, Vector2 position, Vector2 size, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false); image.rectTransform.anchoredPosition = position; image.rectTransform.sizeDelta = size;
            image.sprite = DoodleRuntimeAssets.PaperCardSprite; image.type = Image.Type.Sliced;
            image.color = color; image.raycastTarget = false; return image;
        }
    }
}

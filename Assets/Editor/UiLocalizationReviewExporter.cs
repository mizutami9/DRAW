using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class UiLocalizationReviewExporter
    {
        private const string Pending = "PICO.UiLocalizationReview.Pending";
        static UiLocalizationReviewExporter() => EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            new GameObject("UI language review").AddComponent<UiLocalizationReviewRunner>();
        };
        public static void Run()
        {
            StageCameraPolishRegression.RunAll();
            UiLocaleRegression.Run();
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true); EditorApplication.EnterPlaymode();
        }
    }

    public sealed class UiLocalizationReviewRunner : MonoBehaviour
    {
        private const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        [Serializable] private sealed class Label
        {
            public string path, text, font, issues;
            public int fontSize, visibleCharacters, expectedCharacters, vertexCount;
            public float preferredHeight, availableHeight;
        }
        [Serializable] private sealed class Shot
        {
            public string language, screen, image;
            public Label[] labels;
        }
        [Serializable] private sealed class Report
        {
            public List<Shot> shots = new List<Shot>();
        }
        private readonly Report report = new Report();
        private readonly TextGenerator measure = new TextGenerator();
        private StageManager manager;
        private UIManager ui;
        private DrawManager draw;
        private MultiMenuController multi;
        private Camera view;
        private RenderTexture render;
        private string output;
        private bool failed;
        private void OnEnable() => Application.logMessageReceived += ObserveFailure;
        private void OnDisable() => Application.logMessageReceived -= ObserveFailure;
        private void ObserveFailure(string message, string stack, LogType type)
        {
            if (type != LogType.Exception || failed) return;
            failed = true; EditorApplication.delayCall += () => EditorApplication.Exit(1);
        }

        private IEnumerator Start()
        {
            output = Arg("-ui-review-output") ?? "Artifacts/UiLocalizationReview"; Directory.CreateDirectory(output);
            yield return null; yield return null;
            manager = Object.FindFirstObjectByType<StageManager>(); ui = Object.FindFirstObjectByType<UIManager>();
            draw = Object.FindFirstObjectByType<DrawManager>(FindObjectsInactive.Include); multi = Object.FindFirstObjectByType<MultiMenuController>(FindObjectsInactive.Include);
            view = Camera.main;
            render = new RenderTexture(1600, 900, 24); render.Create(); view.targetTexture = render; view.aspect = 16f / 9f;
            Physics2D.simulationMode = SimulationMode2D.Script;
            string[] languages = (Arg("-ui-review-languages") ?? string.Join(",", LocalizationManager.SupportedLanguages.Select(l => l.code))).Split(',');
            bool lobbyOnly = Arg("-ui-review-lobby-only") == "1";
            bool drawOnly = Arg("-ui-review-draw-only") == "1";
            if ((lobbyOnly || drawOnly) && File.Exists(Path.Combine(output, "ui-review.json")))
            {
                var previous = JsonUtility.FromJson<Report>(File.ReadAllText(Path.Combine(output, "ui-review.json")));
                report.shots.AddRange(previous.shots.Where(s => !languages.Contains(s.language, StringComparer.OrdinalIgnoreCase)
                    || s.screen != "multi-lobby" && (!drawOnly || !s.screen.StartsWith("draw-"))));
            }
            foreach (string language in languages)
            {
                if (lobbyOnly)
                {
                    manager.EnterTitle(); LocalizationManager.SetLanguage(language); manager.OpenMultiMenu(); multi.ShowLobby();
                    yield return Capture("multi-lobby", language, PaintReviewRoster); Save(); continue;
                }
                if (drawOnly)
                {
                    manager.EnterTitle(); LocalizationManager.SetLanguage(language); manager.OpenMultiMenu(); multi.ShowLobby();
                    yield return Capture("multi-lobby", language, PaintReviewRoster);
                    manager.EnterTitle(); manager.EnterDrawingMode();
                    foreach (DrawManager.Species species in Enum.GetValues(typeof(DrawManager.Species)))
                    { draw.SetSpecies(species); yield return Capture("draw-" + species.ToString().ToLowerInvariant(), language); }
                    var polisherOnly = Object.FindFirstObjectByType<DrawScreenVisualPolisher>();
                    Call(polisherOnly, "OpenDrawingPresetPopup"); yield return Capture("draw-presets", language); Call(polisherOnly, "CloseDrawingPresetPopup");
                    Call(polisherOnly, "OpenFullResetConfirmDialog"); yield return Capture("draw-reset-confirm", language); Call(polisherOnly, "CloseFullResetConfirmDialog");
                    manager.CancelDrawingMode(); Save(); continue;
                }
                try { manager.EnterTitle(); LocalizationManager.SetLanguage(language); }
                catch (Exception e) { Fail(e); yield break; }
                yield return Capture("title", language);
                ui.ShowTitleExitConfirmation(); yield return Capture("title-exit-confirm", language); Call(ui, "HideTitleExitConfirmation");
                manager.OpenOptionMenu(); yield return Capture("options", language);
                var options = Object.FindFirstObjectByType<OptionSettingsController>();
                Call(options, "OpenLanguagePopup"); yield return Capture("options-language", language); Call(options, "CloseLanguagePopup");
                Call(options, "OpenDataResetPopup"); yield return Capture("options-reset-confirm", language); Call(options, "CloseDataResetPopup");
                ui.CloseOption(); manager.EnterTitle(); manager.OpenSingleMenu();
                StageSelectPageController pages = Object.FindFirstObjectByType<StageSelectPageController>();
                Call(pages, "ShowPage", 0); yield return Capture("stages-1-5", language);
                pages.Next(); yield return Capture("stages-6-10", language);
                pages.Next(); yield return Capture("stages-11-15", language);
                manager.EnterTitle(); manager.OpenMultiMenu(); multi.ShowChoice(); yield return Capture("multi-choice", language);
                multi.ShowRoom(); yield return Capture("multi-room", language);
                multi.ShowCreateRoom(); yield return Capture("multi-create", language);
                multi.ShowJoinRoom(); yield return Capture("multi-join", language);
                multi.ShowLobby(); yield return Capture("multi-lobby", language, PaintReviewRoster);
                manager.EnterTitle(); manager.EnterDrawingMode();
                foreach (DrawManager.Species species in Enum.GetValues(typeof(DrawManager.Species)))
                {
                    draw.SetSpecies(species); yield return Capture("draw-" + species.ToString().ToLowerInvariant(), language);
                }
                var polisher = Object.FindFirstObjectByType<DrawScreenVisualPolisher>();
                Call(polisher, "OpenDrawingPresetPopup"); yield return Capture("draw-presets", language); Call(polisher, "CloseDrawingPresetPopup");
                Call(polisher, "OpenFullResetConfirmDialog"); yield return Capture("draw-reset-confirm", language); Call(polisher, "CloseFullResetConfirmDialog");
                manager.CancelDrawingMode(); manager.SelectStage("1-1");
                yield return null; yield return null;
                ui.ToggleMenu(); yield return Capture("gameplay-menu", language);
                ui.ShowGameplayActionConfirm(GameplayButtonCommand.Command.Retry); yield return Capture("gameplay-retry-confirm", language);
                ui.HideGameplayActionConfirm(); ui.HideMenu();
                ui.ShowLeaveSessionConfirm(true); yield return Capture("leave-session-confirm", language); ui.HideLeaveSessionConfirm();
                ui.SetCleared(true, "1-1", "1-2"); Set(ui, "clearAnimTime", 2f); yield return Capture("stage-clear", language);
                ui.SetCleared(false); Save();
                Debug.Log("[UI LANGUAGES] " + language + " complete / shots=" + report.shots.Count);
            }
            Save(); Debug.Log("[UI LANGUAGES] COMPLETE shots=" + report.shots.Count); EditorApplication.Exit(0);
        }

        private IEnumerator Capture(string screen, string language, Action paint = null)
        {
            Time.timeScale = 0f;
            yield return null; yield return null;
            if (screen == "gameplay-menu") yield return new WaitForSecondsRealtime(.5f);
            try
            {
                foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                    {
                        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = view; canvas.planeDistance = 1f;
                        canvas.overrideSorting = true; canvas.sortingOrder = Mathf.Min(32700, 25000 + canvas.sortingOrder);
                    }
                    CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
                    if (scaler != null) scaler.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                }
                foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                    ReleaseDebugUiStripper.Strip(root.transform);
                paint?.Invoke();
                foreach (TitleLogoReveal reveal in Object.FindObjectsByType<TitleLogoReveal>(FindObjectsSortMode.None))
                { Set(reveal, "timer", 5f); Call(reveal, "Update"); }
                foreach (Text text in Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
                {
                    var presenter = text.GetComponent<LocalizedUiTextPresenter>();
                    if (presenter == null) presenter = text.gameObject.AddComponent<LocalizedUiTextPresenter>();
                    presenter.RefreshNow();
                }
                Canvas.ForceUpdateCanvases();
                view.Render(); Canvas.ForceUpdateCanvases(); view.Render();
                string image = language + "/" + screen + ".png";
                string path = Path.Combine(output, image); Directory.CreateDirectory(Path.GetDirectoryName(path));
                RenderTexture previous = RenderTexture.active; RenderTexture.active = render;
                var texture = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG()); Object.Destroy(texture); RenderTexture.active = previous;
                report.shots.Add(new Shot { language = language, screen = screen, image = image, labels = Audit() });
            }
            catch (Exception e) { Fail(e); }
        }

        private Label[] Audit()
        {
            var result = new List<Label>();
            foreach (Text text in Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
            {
                if (!text.isActiveAndEnabled || text.canvas == null || !text.canvas.enabled
                    || text.color.a < .05f || text.canvasRenderer.cull || text.canvasRenderer.GetInheritedAlpha() < .05f
                    || string.IsNullOrWhiteSpace(text.text)) continue;
                var issues = new List<string>();
                if (text.font == null) issues.Add("missing-font");
                else
                {
                    var missing = new HashSet<char>();
                    foreach (char c in System.Text.RegularExpressions.Regex.Replace(text.text, "<[^>]+>", ""))
                        if (!char.IsControl(c) && !char.IsWhiteSpace(c) && !text.font.HasCharacter(c)) missing.Add(c);
                    if (missing.Count > 0) issues.Add("missing-glyph:" + string.Join("", missing));
                    Font expected = LocalizationManager.LoadFontForText(text.text, LocalizationManager.LoadCurrentFont());
                    if (expected != null && text.font.name.Contains("Yomogi") && text.font != expected) issues.Add("stale-language-font");
                }
                TextGenerationSettings settings = text.GetGenerationSettings(text.rectTransform.rect.size);
                if (text.resizeTextForBestFit)
                {
                    int fitted = text.cachedTextGenerator.fontSizeUsedForBestFit;
                    if (fitted > 0) settings.fontSize = fitted;
                    settings.resizeTextForBestFit = false;
                }
                float preferred = measure.GetPreferredHeight(text.text, settings) / Mathf.Max(.01f, text.pixelsPerUnit);
                float height = text.rectTransform.rect.height;
                string plain = System.Text.RegularExpressions.Regex.Replace(text.text, "<[^>]+>", "");
                int expectedCharacters = plain.TrimEnd().Length;
                if (text.cachedTextGenerator.characterCountVisible < 0)
                    text.cachedTextGenerator.Populate(text.text, text.GetGenerationSettings(text.rectTransform.rect.size));
                int visibleCharacters = text.cachedTextGenerator.characterCountVisible;
                if (height > 2f && preferred > height + 3f && text.verticalOverflow == VerticalWrapMode.Truncate
                    && visibleCharacters >= 0 && visibleCharacters < expectedCharacters) issues.Add("possible-clipped-text");
                result.Add(new Label { path = Hierarchy(text.transform), text = text.text, font = text.font != null ? text.font.name : "",
                    issues = string.Join(",", issues), fontSize = settings.fontSize, preferredHeight = preferred, availableHeight = height,
                    expectedCharacters = expectedCharacters, visibleCharacters = visibleCharacters, vertexCount = text.cachedTextGenerator.vertexCount });
            }
            return result.ToArray();
        }

        private void PaintReviewRoster()
        {
            var lobby = new OnlineLobbyInfo { LobbyId = "REVIEW", RoomCode = "REVIEW", RoomName = "NICO DRAW",
                Players = new[] {
                    new OnlinePlayerInfo { PlayerId = "r1", DisplayName = "PLAYER ONE", PlayerSlot = 0, IsHost = true, IsReady = true, InputDevice = LocalizationManager.T("input_device_keyboard_mouse") },
                    new OnlinePlayerInfo { PlayerId = "r2", DisplayName = "Fran\u00e7ais", PlayerSlot = 1, IsReady = true, InputDevice = "Gamepad" },
                    new OnlinePlayerInfo { PlayerId = "r3", DisplayName = "\u65e5\u672c\u8a9e", PlayerSlot = 2, IsReady = true, InputDevice = LocalizationManager.T("input_device_keyboard_mouse") },
                    new OnlinePlayerInfo { PlayerId = "r4", DisplayName = "\u0644\u0627\u0639\u0628", PlayerSlot = 3, IsReady = false, InputDevice = "Gamepad" } } };
            Call(multi, "RefreshLobbyRoster", lobby, "r1", string.Empty);
        }
        private void Save() => File.WriteAllText(Path.Combine(output, "ui-review.json"), JsonUtility.ToJson(report, true), Encoding.UTF8);
        private static void Call(object target, string name, params object[] args)
        {
            if (target == null) throw new Exception("Missing review target for " + name);
            MethodInfo method = target.GetType().GetMethods(F).FirstOrDefault(m => m.Name == name && m.GetParameters().Length == args.Length);
            if (method == null) throw new Exception("Missing review method " + target.GetType().Name + "." + name);
            method.Invoke(target, args);
        }
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, F).SetValue(target, value);
        private static string Hierarchy(Transform node) => node.parent == null ? node.name : Hierarchy(node.parent) + "/" + node.name;
        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }
        private static void Fail(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}

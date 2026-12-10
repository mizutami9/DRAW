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
            render = new RenderTexture(1920, 1080, 24); render.Create(); view.targetTexture = render; view.aspect = 16f / 9f;
            Physics2D.simulationMode = SimulationMode2D.Script;
            string[] languages = (Arg("-ui-review-languages") ?? string.Join(",", LocalizationManager.SupportedLanguages.Select(l => l.code)))
                .Split(',').Select(code => code.Trim().ToLowerInvariant()).Distinct().ToArray();
            bool lobbyOnly = Arg("-ui-review-lobby-only") == "1";
            bool drawOnly = Arg("-ui-review-draw-only") == "1";
            bool optionsOnly = Arg("-ui-review-options-only") == "1";
            bool noticesOnly = Arg("-ui-review-notices-only") == "1";
            bool partialLanguages = languages.Length < LocalizationManager.SupportedLanguages.Count();
            if ((lobbyOnly || drawOnly || optionsOnly || noticesOnly || partialLanguages) && File.Exists(Path.Combine(output, "ui-review.json")))
            {
                var previous = JsonUtility.FromJson<Report>(File.ReadAllText(Path.Combine(output, "ui-review.json")));
                report.shots.AddRange(previous.shots.Where(s => !languages.Contains(s.language, StringComparer.OrdinalIgnoreCase)
                    || (noticesOnly ? !s.screen.StartsWith("notice-") : optionsOnly ? !s.screen.StartsWith("options") : drawOnly ? s.screen != "multi-lobby" && !s.screen.StartsWith("draw-") : lobbyOnly && s.screen != "multi-lobby")));
            }
            foreach (string language in languages)
            {
                if(noticesOnly)
                {
                    manager.EnterTitle();LocalizationManager.SetLanguage(language);
                    yield return CaptureNotices(language);Save();continue;
                }
                if(optionsOnly)
                {
                    manager.EnterTitle();LocalizationManager.SetLanguage(language);manager.OpenOptionMenu();yield return Capture("options",language);
                    var option=Object.FindFirstObjectByType<OptionSettingsController>();
                    Call(option,"OpenLanguagePopup");yield return Capture("options-language",language);Call(option,"CloseLanguagePopup");
                    Call(option,"OpenDataResetPopup");yield return Capture("options-reset-confirm",language);Call(option,"CloseDataResetPopup");ui.CloseOption();Save();continue;
                }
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
                    yield return CaptureSwapDialogs(language);
                    yield return CaptureInkWarnings(language);
                    var polisherOnly = Object.FindFirstObjectByType<DrawScreenVisualPolisher>();
                    Call(polisherOnly, "OpenDrawingPresetPopup"); yield return Capture("draw-presets", language); Call(polisherOnly, "CloseDrawingPresetPopup");
                    var presetAction=polisherOnly.GetType().GetNestedType("PresetAction",BindingFlags.NonPublic);
                    Call(polisherOnly,"OpenDrawingPresetConfirm",0,draw.CurrentSpecies,Enum.Parse(presetAction,"Save"));
                    yield return Capture("draw-preset-save-confirm",language);Call(polisherOnly,"CloseDrawingPresetConfirm");
                    Call(polisherOnly, "OpenFullResetConfirmDialog"); yield return Capture("draw-reset-confirm", language); Call(polisherOnly, "CloseFullResetConfirmDialog");
                    manager.CancelDrawingMode(); Save(); continue;
                }
                try { manager.EnterTitle(); LocalizationManager.SetLanguage(language); }
                catch (Exception e) { Fail(e); yield break; }
                AssertTitleTranslation();
                yield return Capture("title", language);
                ui.ShowLocalPlayNotice();yield return Capture("local-play-notice",language);Call(ui,"HideTitleExitConfirmation");
                yield return CaptureNotices(language);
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
                yield return CaptureSwapDialogs(language);
                yield return CaptureInkWarnings(language);
                var polisher = Object.FindFirstObjectByType<DrawScreenVisualPolisher>();
                Call(polisher, "OpenDrawingPresetPopup"); yield return Capture("draw-presets", language); Call(polisher, "CloseDrawingPresetPopup");
                var actionType=polisher.GetType().GetNestedType("PresetAction",BindingFlags.NonPublic);
                Call(polisher,"OpenDrawingPresetConfirm",0,draw.CurrentSpecies,Enum.Parse(actionType,"Save"));
                yield return Capture("draw-preset-save-confirm",language);Call(polisher,"CloseDrawingPresetConfirm");
                Call(polisher, "OpenFullResetConfirmDialog"); yield return Capture("draw-reset-confirm", language); Call(polisher, "CloseFullResetConfirmDialog");
                manager.CancelDrawingMode(); manager.SelectStage("1-1");
                yield return null; yield return null;
                ui.ToggleMenu(); yield return Capture("gameplay-menu", language);
                ui.ShowGameplayActionConfirm(GameplayButtonCommand.Command.Retry); yield return Capture("gameplay-retry-confirm", language);
                ui.HideGameplayActionConfirm();
                ui.ShowGameplayActionConfirm(GameplayButtonCommand.Command.StageSelect); yield return Capture("gameplay-stage-select-confirm", language);
                ui.HideGameplayActionConfirm(); ui.HideMenu();
                ui.ShowLeaveSessionConfirm(true); yield return Capture("leave-session-confirm", language); ui.HideLeaveSessionConfirm();
                ui.SetCleared(true, "1-1", "1-2"); Set(ui, "clearAnimTime", 2f); yield return Capture("stage-clear", language);
                ui.SetCleared(false); Save();
                Debug.Log("[UI LANGUAGES] " + language + " complete / shots=" + report.shots.Count);
            }
            Save(); Debug.Log("[UI LANGUAGES] COMPLETE shots=" + report.shots.Count); EditorApplication.Exit(0);
        }

        private IEnumerator CaptureNotices(string language)
        {
            foreach(string key in new[]{"title_draw_unavailable_local_coop","local_keyboard_released","draw_save_failed",
                "msg_body_too_large_for_spawn","msg_body_too_large_for_ready_room"})
            {
                ui.ShowGameplayNotice(LocalizationManager.T(key),30f);
                yield return Capture("notice-"+key,language);
                ui.HideGameplayNotice();
            }
        }

        // Display fixtures use the production UI methods, without sending
        // network requests or modifying drawings/preset saves.
        private IEnumerator CaptureSwapDialogs(string language)
        {
            yield return Capture("draw-swap-hint", language, () => Call(draw, "SetMessage",
                LocalizationManager.Format("draw_species_swap_hint", LocalizationManager.T("species_human")), true));
            ui.ShowOutgoingSpeciesSwapConfirm("PLAYER TWO", DrawManager.Species.Human, DrawManager.Species.Cat);
            yield return Capture("draw-swap-outgoing", language); ui.HideSpeciesSwapConfirm();
            ui.ShowSpeciesSwapConfirm("PLAYER TWO", DrawManager.Species.Human, DrawManager.Species.Cat);
            yield return Capture("draw-swap-incoming", language); ui.HideSpeciesSwapConfirm();
            ui.ShowSpeciesSwapPending("PLAYER TWO", DrawManager.Species.Human, DrawManager.Species.Cat);
            yield return Capture("draw-swap-pending", language); ui.HideSpeciesSwapConfirm();
        }

        private IEnumerator CaptureInkWarnings(string language)
        {
            yield return Capture("draw-ink-personal", language, () => Call(draw, "SetMessage",
                LocalizationManager.Format("msg_personal_ink_over", 820f, 800f, 20f), true));
            yield return Capture("draw-ink-team", language, () => Call(draw, "SetMessage",
                LocalizationManager.Format("msg_team_ink_over", 1620f, 1600f, 20f), true));
            Call(draw, "SetMessage", string.Empty, false);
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
                if (screen == "draw-preset-save-confirm"
                    && !Object.FindObjectsByType<Text>(FindObjectsSortMode.None).Any(t =>
                        t.isActiveAndEnabled && t.name == "DrawingPresetConfirmTitle"))
                    throw new Exception("Requested preset confirmation was not actually displayed.");
                view.Render(); Canvas.ForceUpdateCanvases(); view.Render();
                string image = language + "/" + screen + ".png";
                string path = Path.Combine(output, image); Directory.CreateDirectory(Path.GetDirectoryName(path));
                RenderTexture previous = RenderTexture.active; RenderTexture.active = render;
                var texture = new Texture2D(render.width, render.height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, render.width, render.height), 0, 0); texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG()); Object.Destroy(texture); RenderTexture.active = previous;
                report.shots.Add(new Shot { language = language, screen = screen, image = image, labels = Audit() });
            }
            catch (Exception e) { Fail(e); }
        }

        private void AssertTitleTranslation()
        {
            foreach(var pair in new[]{new[]{"TitleSingleButton","title_menu_local"},new[]{"TitleMultiButton","title_menu_online"},new[]{"TitleDrawButton","title_menu_draw"},new[]{"TitleOptionButton","title_menu_settings"},new[]{"TitleExitButton","title_menu_exit"}})
            {
                var button=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).First(b=>b.name==pair[0]);
                var label=button.GetComponentInChildren<Text>();string expected=LocalizationManager.T(pair[1]);
                var display=typeof(LocalizedText).Assembly.GetType("DrawBody.Prototype.LocalizedDisplayText");
                string shaped=(string)display.GetMethod("PrepareUi",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{label,expected});
                if(label.text!=expected&&label.text!=shaped)throw new Exception("Same-frame language refresh failed: "+pair[0]);
            }
            Debug.Log("[UI LANGUAGES] Same-frame title translation passed: "+LocalizationManager.CurrentLanguageCode);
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
                var button=text.GetComponentInParent<Button>();
                if(button!=null&&!text.name.Contains("Check")&&!Hierarchy(text.transform).Contains("SelectionBadge"))
                {
                    var rect=button.transform as RectTransform;Rect box=rect.rect;box.xMin-=2;box.xMax+=2;box.yMin-=2;box.yMax+=2;
                    var vertices=text.cachedTextGenerator.verts;
                    for(int q=0;q+3<vertices.Count;q+=4)
                    {
                        if(Mathf.Abs(vertices[q].position.x-vertices[q+2].position.x)<.001f || Mathf.Abs(vertices[q].position.y-vertices[q+2].position.y)<.001f)continue;
                        bool outside=false;
                        for(int v=0;v<4;v++)
                        {
                            var world=text.rectTransform.TransformPoint(vertices[q+v].position/Mathf.Max(.001f,text.pixelsPerUnit));
                            if(!box.Contains(rect.InverseTransformPoint(world))){outside=true;break;}
                        }
                        if(outside){issues.Add("button-text-outside");break;}
                    }
                }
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

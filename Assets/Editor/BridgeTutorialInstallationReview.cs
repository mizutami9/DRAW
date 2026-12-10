using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class BridgeTutorialInstallationReview
    {
        const string Pending = "PICO.BridgeTutorial.InstallReview";
        static BridgeTutorialInstallationReview()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                SessionState.SetBool(Pending, false);
                new GameObject("Bridge installation review").AddComponent<BridgeTutorialReviewRunner>();
            };
        }
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true); EditorApplication.EnterPlaymode();
        }
    }
    public sealed class BridgeTutorialReviewRunner : MonoBehaviour
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        [Serializable] class Report { public List<string> checks = new List<string>(); public List<string> images = new List<string>(); public string limits = "Synthetic gamepad in Unity; no physical Xbox controller or two-PC online session. Each connection owns its own film, cues and language."; }
        readonly Report report = new Report();
        string output;
        StageManager stage; UIManager ui; LocalCoopSessionManager local; Camera view;
        BridgeTutorialDisplay display;
        void OnEnable() => Application.logMessageReceived += Log;
        void OnDisable() => Application.logMessageReceived -= Log;
        void Log(string value, string stack, LogType type)
        { if (type == LogType.Exception) { Debug.LogError("[BRIDGE INSTALL] " + value); EditorApplication.delayCall += () => EditorApplication.Exit(1); } }
        static object Get(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
        void Need(bool okay, string name)
        {
            if (!okay) throw new Exception("Bridge installation regression: " + name);
            report.checks.Add(name); Debug.Log("[BRIDGE INSTALL] PASS " + name);
        }
        IEnumerator Start()
        {
            string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-bridge-install-output");
            output = index >= 0 ? args[index + 1] : "Reviews/bridge-tutorial-install-20261210";
            Directory.CreateDirectory(output); Application.runInBackground = true;
            yield return null; yield return null;
            stage = Object.FindFirstObjectByType<StageManager>(); ui = Object.FindFirstObjectByType<UIManager>();
            local = stage.GetComponent<LocalCoopSessionManager>(); view = Camera.main;
            LocalizationManager.SetLanguage("ja"); stage.SelectStage("1-1");
            for (int i = 0; i < 50; i++) yield return null;
            display = Object.FindFirstObjectByType<BridgeTutorialDisplay>();
            Need(display != null, "1-1 owns exactly one tutorial display");
            Need(display.GetComponentsInChildren<Collider2D>(true).Length == 0 && display.GetComponentsInChildren<Rigidbody2D>(true).Length == 0,
                "Projection is visual only; no terrain or puzzle physics");
            yield return WaitForVideo();
            Need(!display.Cooperative, "Shared-character single play chooses single film");
            yield return Seek(10);
            Capture("01-stage-start-ja.png");
#if ENABLE_INPUT_SYSTEM
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            var actor = stage.ActivePlayerController; actor.InputBinding.BindGamepad(0, pad);
            Queue(pad, new GamepadState().WithButton(GamepadButton.LeftShoulder).WithButton(GamepadButton.Select));
            yield return null; yield return null; Queue(pad, new GamepadState());
            yield return new WaitForSecondsRealtime(.4f);
            Need(ui.IsGameplayDrawerShowing && !stage.IsDrawingMode, "LB + VIEW opens character drawer without opening DRAW");
            Need(actor.InputBinding.GameplayInputSuppressed, "Controller movement suppressed while drawer owns its stick");
            var before = (Vector2)Get(local, "controllerCursorPosition");
            Queue(pad, new GamepadState { leftStick = Vector2.right });
            yield return new WaitForSecondsRealtime(.12f); Queue(pad, new GamepadState()); yield return null;
            Need(((Vector2)Get(local, "controllerCursorPosition") - before).x > 2, "Left stick moves the drawer cursor");
            Capture("02-xbox-drawer-open.png");
            Button add = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).First(b => b.name == "GameplayAddCharacterButton");
            Canvas.ForceUpdateCanvases(); var parentCanvas = add.GetComponentInParent<Canvas>();
            var point = RectTransformUtility.WorldToScreenPoint(parentCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : parentCanvas.worldCamera,
                add.GetComponent<RectTransform>().TransformPoint(add.GetComponent<RectTransform>().rect.center));
            // Move to the real control, then test the actual virtual-cursor A path.
            typeof(LocalCoopSessionManager).GetField("controllerCursorPosition", Flags).SetValue(local, point);
            yield return null; yield return null;
            Queue(pad, new GamepadState().WithButton(GamepadButton.South));
            yield return null; yield return null; Queue(pad, new GamepadState());
            yield return new WaitForSecondsRealtime(.3f);
            Need(stage.LocalPlayers.Count == 2, "A activates real Add Character button through controller cursor");
            Need(!ui.IsGameplayDrawerShowing, "Successful controller Add closes drawer for VIEW redraw");
            Queue(pad, new GamepadState().WithButton(GamepadButton.Select));
            yield return null; yield return null; Queue(pad, new GamepadState()); yield return null;
            Need(stage.IsDrawingMode, "VIEW opens actual redraw after character add");
            stage.CancelDrawingMode(); yield return new WaitForSecondsRealtime(.45f);
            Need(!stage.IsDrawingMode, "Redraw cleanup returns to gameplay");
            Debug.Log("[BRIDGE INSTALL] switch state controls=" + stage.ActivePlayerController.ControlsEnabled
                + " split=" + local.HasDedicatedSecondaryPlayers + " can=" + stage.CanSwitchGameplayCharacter
                + " options=" + ui.IsOptionShowing + " overlay=" + ui.IsGameplayOverlayShowing
                + " player=" + stage.ActivePlayerController.name + " cleared=" + stage.IsStageCleared
                + " menu=" + Get(stage, "gameplayMenuOverlayActive") + " opt=" + Get(stage, "optionOverlayActive"));
            var former = stage.ActivePlayerController;
            Queue(pad, new GamepadState().WithButton(GamepadButton.North));
            yield return null;
            Debug.Log("[BRIDGE INSTALL] north=" + pad.buttonNorth.isPressed + " clear=" + actor.InputBinding.ClearPressed() + " selected=" + stage.ActivePlayerController.name);
            yield return null; Queue(pad, new GamepadState()); yield return null;
            Need(stage.ActivePlayerController != former, "Y switches shared single-player character");
            Queue(pad, new GamepadState().WithButton(GamepadButton.LeftShoulder).WithButton(GamepadButton.Select));
            yield return null; yield return null; Queue(pad, new GamepadState());
            yield return new WaitForSecondsRealtime(.25f);
            Need(ui.IsGameplayDrawerShowing, "LB + VIEW also opens drawer after switching to added avatar");
            Queue(pad, new GamepadState { leftStick = Vector2.right }); yield return null; yield return null;
            Need(stage.ActivePlayerController.InputBinding.ReadMove() == Vector2.zero, "Shared added avatar does not move while controller navigates drawer");
            Queue(pad, new GamepadState().WithButton(GamepadButton.East)); yield return null; yield return null;
            Queue(pad, new GamepadState()); yield return new WaitForSecondsRealtime(.2f);
            Need(!ui.IsGameplayDrawerShowing && !ui.IsGameplayMenuShowing, "B closes drawer without opening pause menu");
            Need(actor.InputBinding.HasUsableGamepad, "Input glyph source is assigned local pad, not remote players");
            yield return Seek(16.4);
            Capture("03-xbox-after-landing.png");
            if (stage.ActivePlayerController != actor) stage.SwitchCharacter();
            var friend = stage.LocalPlayers[1];
            actor.GetComponent<Rigidbody2D>().position = new Vector2(0, .5f);
            friend.GetComponent<Rigidbody2D>().position = new Vector2(1.1f, .5f);
            actor.ApplyRemoteFacingDirection(1); Physics2D.SyncTransforms();
            yield return new WaitForSecondsRealtime(.5f);
            Queue(pad, new GamepadState().WithButton(GamepadButton.West));
            yield return null; yield return null; Queue(pad, new GamepadState());
            yield return new WaitForSecondsRealtime(.15f);
            var carrying = actor.GetComponent<PlayerCarryController>();
            Need(carrying.IsHoldingTarget(friend.transform), "X picks up the other actual player");
            Queue(pad, new GamepadState { rightStick = new Vector2(1, .5f) }.WithButton(GamepadButton.West));
            yield return null; yield return null; Queue(pad, new GamepadState()); yield return null;
            Need(!carrying.IsHoldingTarget(friend.transform) && friend.GetComponent<Rigidbody2D>().linearVelocity.magnitude > 1,
                "X releases and throws the actual player using controller aim");
            actor.InputBinding.BindKeyboardMouse(0);
#endif
            var follow = view.GetComponent<CameraFollow2D>(); follow.enabled = false;
            view.transform.position = new Vector3(3.3f, 4.2f, -10); view.orthographicSize = 3.05f;
            yield return Seek(3.15);
            display.enabled = false; // Freeze authoring seeks and manual language inspection.
            display.Screen.enabled = true;
            var liveRenderers = stage.LocalPlayers.SelectMany(p => p.GetComponentsInChildren<Renderer>(true)).ToArray();
            var rendererStates = liveRenderers.Select(r => r.enabled).ToArray();
            foreach (var renderer in liveRenderers) renderer.enabled = false;
            foreach (var definition in LocalizationManager.SupportedLanguages)
            {
                LocalizationManager.SetLanguage(definition.code);
                display.RefreshCue(3.15f, false, stage.LocalPlayers[0].InputBinding);
                Canvas.ForceUpdateCanvases();
                Text label = display.GetComponentsInChildren<Text>().First(t => t.name == "Localized action");
                Need(!string.IsNullOrEmpty(LocalizationManager.T("character_add")) && LocalizationManager.T("character_add") != "character_add",
                    definition.code + " uses translated add-character ID");
                Need(label.font != null && label.cachedTextGenerator.fontSizeUsedForBestFit >= 24,
                    definition.code + " localized card fits at readable font size");
                Capture("language-" + definition.code + ".png");
#if ENABLE_INPUT_SYSTEM
                stage.LocalPlayers[0].InputBinding.BindGamepad(0, pad);
                display.RefreshCue(3.15f, false, stage.LocalPlayers[0].InputBinding); Canvas.ForceUpdateCanvases();
                Need(label.cachedTextGenerator.fontSizeUsedForBestFit >= 24,
                    definition.code + " controller confirm glyph and translated label fit together");
                if (new[] { "ja", "en", "fr", "ar", "zh-cn" }.Contains(definition.code)) Capture("controller-language-" + definition.code + ".png");
                stage.LocalPlayers[0].InputBinding.BindKeyboardMouse(0);
#endif
            }
            for (int i = 0; i < liveRenderers.Length; i++) if (liveRenderers[i] != null) liveRenderers[i].enabled = rendererStates[i];
            display.enabled = true; LocalizationManager.SetLanguage("ja"); yield return WaitForVideo();
#if ENABLE_INPUT_SYSTEM
            // Dedicated second input selects the co-op movie; each camera uses
            // its own binding. No network packet participates in this choice.
            stage.LocalPlayers[0].InputBinding.BindGamepad(0, pad);
            stage.LocalPlayers[1].InputBinding.BindKeyboardMouse(1);
            local.RefreshSplitScreen();
            yield return new WaitForSecondsRealtime(.4f); yield return WaitForVideo();
            Need(display.Cooperative, "Dedicated local co-op chooses co-op film, with no Q/Y switch cue");
            yield return Seek(8);
            var cameras = (List<Camera>)Get(local, "splitCameras");
            Need(cameras.Count == 2, "Two local viewports retain existing camera layout");
            typeof(BridgeTutorialDisplay).GetMethod("BeforeCamera", Flags).Invoke(display, new object[] { cameras[0] });
            Need(display.VisiblePrompt == "X", "P1 viewport independently shows Xbox X");
            typeof(BridgeTutorialDisplay).GetMethod("BeforeCamera", Flags).Invoke(display, new object[] { cameras[1] });
            Need(display.VisiblePrompt == "F", "P2 viewport independently shows keyboard F");
            Need(string.IsNullOrEmpty(BridgeTutorialDisplay.CueAt(16.4f, true).Kind), "Co-op timeline never shows single-player switch");
            InputSystem.RemoveDevice(pad);
#endif
            stage.SelectStage("2-1"); yield return null; yield return null;
            Need(Object.FindFirstObjectByType<BridgeTutorialDisplay>() == null, "Other stages have no tutorial sheet or decoder");
            File.WriteAllText(Path.Combine(output, "verification.json"), JsonUtility.ToJson(report, true));
            Debug.Log("[BRIDGE INSTALL] FINISHED " + report.checks.Count + " checks"); EditorApplication.Exit(0);
        }
#if ENABLE_INPUT_SYSTEM
        static void Queue(Gamepad pad, GamepadState state) => InputSystem.QueueStateEvent(pad, state);
#endif
        IEnumerator WaitForVideo()
        {
            float deadline = Time.realtimeSinceStartup + 20;
            while (!display.Prepared && Time.realtimeSinceStartup < deadline) yield return null;
            Need(display.Prepared, "Windows video decoder prepared local silent MP4");
        }
        IEnumerator Seek(double seconds)
        {
            display.Movie.Play(); display.Movie.time = seconds;
            float deadline = Time.realtimeSinceStartup + 5;
            while ((Math.Abs(display.Movie.frame - seconds * 30) > 2 || display.Movie.frame < 0) && Time.realtimeSinceStartup < deadline)
            { view.Render(); yield return null; }
            display.Movie.Pause(); yield return null;
            Need(Math.Abs(display.Movie.frame - seconds * 30) <= 2, "Seek reaches requested film frame " + seconds);
            Debug.Log("[BRIDGE INSTALL] Seek frame=" + display.Movie.frame + " time=" + display.Movie.time
                + " picture=" + display.GetComponentInChildren<RawImage>(true).enabled + " active=" + stage.IsGameplayActive);
        }
        void Capture(string name)
        {
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
            foreach (var canvas in canvases) { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = view; canvas.planeDistance = .5f; }
            var texture = RenderTexture.GetTemporary(1920, 1080, 24); var prior = view.targetTexture; var rect = view.rect;
            view.targetTexture = texture; view.aspect = 16f / 9; view.rect = new Rect(0, 0, 1, 1);
            Canvas.ForceUpdateCanvases(); view.Render(); var active = RenderTexture.active; RenderTexture.active = texture;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
            File.WriteAllBytes(Path.Combine(output, name), image.EncodeToPNG()); report.images.Add(name);
            RenderTexture.active = active; view.targetTexture = prior; view.rect = rect;
            foreach (var canvas in canvases) canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            RenderTexture.ReleaseTemporary(texture); Destroy(image);
        }
    }
}

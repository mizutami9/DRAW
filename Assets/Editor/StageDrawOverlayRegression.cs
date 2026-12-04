using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class StageDrawOverlayRegression
    {
        private const string Pending = "PICO.StageDrawOverlayRegression";
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static IEnumerator routine;
        private static int assertions;
        static StageDrawOverlayRegression() { EditorApplication.playModeStateChanged += OnPlayMode; }
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
        private static void OnPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            routine = Checks();
            EditorApplication.update += Tick;
        }
        private static void Tick()
        {
            try
            {
                if (routine.MoveNext()) return;
                EditorApplication.update -= Tick;
                Debug.Log("[DRAW OVERLAY REGRESSION] PASS " + assertions + " assertions");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Debug.LogError("[DRAW OVERLAY REGRESSION] FAIL");
                EditorApplication.update -= Tick;
                EditorApplication.Exit(1);
            }
        }
        private static IEnumerator Checks()
        {
            float until = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < until) yield return null;
            StageManager stage = Object.FindFirstObjectByType<StageManager>();
            DrawManager draw = Object.FindFirstObjectByType<DrawManager>();
            stage.SelectStage("1-1");
            until = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < until) yield return null;
            stage.EnterDrawingMode();
            until = Time.realtimeSinceStartup + .6f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(draw.IsActive && draw.UsesStageOverlay, "stage drawing opens overlay");
            PlayerController2D player = draw.EditingPlayer;
            Check(!player.ControlsEnabled && !player.GetComponent<Rigidbody2D>().simulated, "drawing locks movement and physics");
            Check(Time.timeScale == 1f, "stage stays realtime");
            RectTransform panel = ((GameObject)Get(draw, "drawPanel")).GetComponent<RectTransform>();
            Check(!panel.GetComponent<Image>().enabled, "opaque background removed");
            Check(!Find(panel, "PreviewArea").gameObject.activeSelf, "separate preview replaced by stage character");
            Check(Object.FindObjectsByType<StageDrawPreviewVisual>(FindObjectsSortMode.None).Length == 1, "one world draft");
            string saved = draw.ExportCurrentBodyJson();
            DrawManager.DrawingState original = draw.CreateState();
            Find(panel, "DrawingPresetOpenButton").GetComponent<Button>().onClick.Invoke();
            Check(Find(panel, "DrawingPresetPopupCard").gameObject.activeInHierarchy, "preset tools remain available");
            Find(panel, "DrawingPresetCloseButton").GetComponent<Button>().onClick.Invoke();
            Find(panel, "FullResetButton").GetComponent<Button>().onClick.Invoke();
            Check(Find(panel, "FullResetConfirmButton").gameObject.activeInHierarchy, "reset confirmation remains available");
            Find(panel, "FullResetCancelButton").GetComponent<Button>().onClick.Invoke();
            BodyBuilder builder = player.GetComponent<BodyBuilder>();
            int colliderCount = player.GetComponentsInChildren<Collider2D>(true).Length;
            foreach (DrawManager.Species species in Enum.GetValues(typeof(DrawManager.Species)))
            {
                draw.SetAllowedSpecies(StageSpeciesMask.All);
                draw.SetSpecies(species);
                StageDrawPreviewSync.Frame frame = StageDrawPreviewSync.Capture(draw);
                Check((bool)typeof(StageDrawPreviewSync).GetMethod("Valid", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { frame }), "valid draft " + species);
                Check(frame.Strokes.Length > 0, "draft contains strokes " + species);
                string wire = StageDrawPreviewSync.EncodeFrame(frame);
                StageDrawPreviewSync.Frame decoded = StageDrawPreviewSync.DecodeFrame(wire);
                Check(decoded != null && decoded.Strokes.Length == frame.Strokes.Length, "preview wire round-trip " + species);
                for (int i = 0; i < frame.Strokes.Length; i++)
                    for (int j = 0; j < frame.Strokes[i].Points.Length; j++)
                        Check(Vector2.Distance(frame.Strokes[i].Points[j], decoded.Strokes[i].Points[j]) < .003f,
                            "subpixel preview precision " + species);
            }
            draw.LoadState(original, false);
            draw.SetCurrentPart(DrawManager.BodyPart.Head);
            draw.SetToolMode(1); draw.SetToolMode(0); draw.SetBrushSizePixels(8f);
            draw.ClearDrawing();
            Check(draw.ExportCurrentBodyJson() != saved, "editing changes draft");
            Check(player.GetComponentsInChildren<Collider2D>(true).Length == colliderCount, "draft never rebuilds colliders");
            MethodInfo addPoint = typeof(DrawManager).GetMethod("TryAddPoint", Flags);
            addPoint.Invoke(draw, new object[] { new Vector2(0f, 0f) });
            addPoint.Invoke(draw, new object[] { new Vector2(20f, 20f) });
            addPoint.Invoke(draw, new object[] { new Vector2(40f, 40f) });
            until = Time.realtimeSinceStartup + .2f;
            while (Time.realtimeSinceStartup < until) yield return null;
            StageDrawPreviewVisual preview = Object.FindFirstObjectByType<StageDrawPreviewVisual>();
            Check(preview.GetComponentsInChildren<LineRenderer>()[0].positionCount == 3,
                "unfinished line appears on stage without confirming");
            draw.LoadState(original, false);
            until = Time.realtimeSinceStartup + 3.2f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Capture("stage-draw-human.png");
            TestRemote(stage, player, StageDrawPreviewSync.Capture(draw));
            // Over-budget drafts must remain open and keep the warning visible.
            DrawManager.DrawingState excessive = draw.CreateState();
            List<Vector2> points = excessive.Points[excessive.Species][DrawManager.BodyPart.Head];
            points.Clear();
            for (int i = 0; i < 200; i++) points.Add(new Vector2(i % 2 * 250f, 50f));
            draw.LoadState(excessive, false);
            object[] validation = { null };
            Check(!(bool)typeof(DrawManager).GetMethod("ValidateInkBudget", Flags, null,
                new[] { typeof(string).MakeByRefType() }, null).Invoke(draw, validation), "ink validator rejects excessive draft");
            draw.ConfirmDrawing();
            Check(draw.IsActive, "invalid completion leaves overlay open");
            until = Time.realtimeSinceStartup + .2f;
            while (Time.realtimeSinceStartup < until) yield return null;
            RectTransform pen = Find(panel, "PenToolButton");
            RectTransform penLabel = pen.Find("Label") as RectTransform;
            Check(penLabel.rect.height >= pen.rect.height * .6f, "validation reflow keeps tool label readable");
            Check(Find(pen, "SelectionBadge").GetComponentInChildren<Text>(true).text == "\u2713",
                "validation reflow never replaces selected checkmark with tool caption");
            Vector3[] tabsCorners = new Vector3[4], warningCorners = new Vector3[4];
            Find(panel, "PartButtonBar").GetWorldCorners(tabsCorners);
            Find(panel, "DrawValidationBanner").GetWorldCorners(warningCorners);
            Check(tabsCorners[1].y <= warningCorners[0].y, "warning leaves part buttons unobstructed");
            Capture("stage-draw-validation.png");
            stage.CancelDrawingMode();
            until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(!draw.IsActive && !panel.gameObject.activeSelf, "cancel finishes exit animation");
            Check(draw.ExportCurrentBodyJson() == saved, "cancel restores original drawing");
            Check(!StageDrawOverlay.BlocksMovement(player), "closing releases input lock");
            Check(panel.GetComponent<Image>().enabled, "normal DRAW background restored");
            Check(Object.FindObjectsByType<StageDrawPreviewVisual>(FindObjectsSortMode.None).Length == 0, "all drafts cleaned up");
            stage.EnterDrawingMode();
            until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            draw.ConfirmDrawing();
            until = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(!draw.IsActive, "valid completion still uses stage fit validation and closes");
            Check(player.ControlsEnabled && player.GetComponent<Rigidbody2D>().simulated, "completion restores controls and physics");
#if ENABLE_INPUT_SYSTEM
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            player.InputBinding.BindAutoPrimary();
            stage.EnterDrawingMode();
            until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(!VisibleGamepadCursor(draw), "connected idle pad does not show cursor for keyboard/mouse AutoPrimary");
            InputSystem.QueueStateEvent(gamepad, new UnityEngine.InputSystem.LowLevel.GamepadState { leftStick = new Vector2(.6f,0) });
            InputSystem.Update();
            until = Time.realtimeSinceStartup + .15f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(!VisibleGamepadCursor(draw), "unjoined AutoPrimary stick input leaves keyboard drawing active");
            player.InputBinding.BindGamepad(0, gamepad);
            typeof(DrawManager).GetMethod("RefreshGamepadPointerMode", Flags)
                .Invoke(draw, new object[] { player.InputBinding });
            Check(VisibleGamepadCursor(draw), "explicitly paired gamepad activates draw cursor");
            player.InputBinding.BindAutoPrimary();
            InputSystem.QueueStateEvent(gamepad, new UnityEngine.InputSystem.LowLevel.GamepadState());
            Mouse testMouse = InputSystem.AddDevice<Mouse>();
            InputSystem.QueueStateEvent(testMouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(20,20) });
            InputSystem.Update();
            // Consume the injected mouse event before a real OS mouse event can
            // make another Mouse.current during a batch-mode editor frame.
            typeof(DrawManager).GetMethod("RefreshGamepadPointerMode", Flags)
                .Invoke(draw, new object[] { player.InputBinding });
            Check(!VisibleGamepadCursor(draw), "mouse event immediately hides automatic pad cursor");
            until = Time.realtimeSinceStartup + .15f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(!VisibleGamepadCursor(draw), "mouse input keeps AutoPrimary pad cursor hidden");
            InputSystem.RemoveDevice(testMouse);
            stage.CancelDrawingMode();
            until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            stage.EnterDrawingMode();
            Check(!VisibleGamepadCursor(draw), "reopening never flashes a previously created pad cursor");
            stage.CancelDrawingMode();
            until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            PlayerController2D secondary = stage.AddLocalCharacter(true);
            Check(secondary != null, "second local player created");
            player.InputBinding.BindKeyboardMouse(0);
            secondary.InputBinding.BindGamepad(1, gamepad);
            until = Time.realtimeSinceStartup + .6f;
            while (Time.realtimeSinceStartup < until) yield return null;
            LocalCoopSessionManager coop = stage.GetComponent<LocalCoopSessionManager>();
            coop.ToggleDrawing(player);
            Check(coop.IsPlayerDrawing(player), "keyboard P1 opens independent overlay");
            coop.ToggleDrawing(secondary);
            Check(coop.IsPlayerDrawing(secondary), "gamepad P2 opens independent overlay");
            until = Time.realtimeSinceStartup + .6f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Dictionary<PlayerController2D, DrawManager> sessions =
                (Dictionary<PlayerController2D, DrawManager>)Get(coop, "drawSessions");
            Check(sessions[player].IsActive && sessions[secondary].IsActive, "both local sessions remain open");
            Check(!VisibleGamepadCursor(sessions[player]) && VisibleGamepadCursor(sessions[secondary]),
                "keyboard P1 hides cursor while assigned gamepad P2 shows its own cursor");
            Check(!player.ControlsEnabled && !secondary.ControlsEnabled, "both local inputs locked");
            RectTransform secondaryPanel = ((GameObject)Get(sessions[secondary], "drawPanel")).GetComponent<RectTransform>();
            Check(!secondaryPanel.GetComponent<CanvasGroup>().blocksRaycasts,
                "hardware mouse cannot operate gamepad P2 tools");
            string primaryBeforeMirror = sessions[player].ExportCurrentBodyJson();
            bool secondaryMirror = sessions[secondary].IsCharacterMirrored;
            RectTransform mirror = Find(secondaryPanel, "ToolMirrorButton");
            Vector2 mirrorPoint = RectTransformUtility.WorldToScreenPoint(null, mirror.position);
            Check((bool)typeof(DrawManager).GetMethod("TryClickGamepadUi", Flags)
                .Invoke(sessions[secondary], new object[] { mirrorPoint }), "gamepad P2 can click whole-character mirror");
            Check(sessions[secondary].IsCharacterMirrored != secondaryMirror, "mirror affects gamepad P2 session");
            Check(sessions[player].ExportCurrentBodyJson() == primaryBeforeMirror, "P2 mirror leaves P1 drawing untouched");
            typeof(DrawManager).GetMethod("TryClickGamepadUi", Flags)
                .Invoke(sessions[secondary], new object[] { mirrorPoint });
            Check(sessions[secondary].IsCharacterMirrored == secondaryMirror, "second gamepad mirror restores P2 orientation");
            RectTransform eraser = Find(secondaryPanel, "EraserToolButton");
            Vector2 eraserPoint = RectTransformUtility.WorldToScreenPoint(null, eraser.position);
            Check((bool)typeof(DrawManager).GetMethod("TryClickGamepadUi", Flags)
                .Invoke(sessions[secondary], new object[] { eraserPoint }), "gamepad cursor can click relocated eraser");
            Check(Get(sessions[secondary], "toolMode").ToString() == "Eraser", "gamepad click switches drawing tool");
            Check(Object.FindObjectsByType<StageDrawPreviewVisual>(FindObjectsSortMode.None).Length == 2, "two independent world drafts");
            Capture("stage-draw-local-two.png");
            coop.ToggleDrawing(secondary);
            until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(sessions[player].IsPanelVisible && sessions[player].IsActive, "P2 closing leaves P1 editing");
            Check(secondary.ControlsEnabled && !player.ControlsEnabled, "only P2 regains control");
            coop.CancelAllDrawingSessions();
            until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(Object.FindObjectsByType<StageDrawPreviewVisual>(FindObjectsSortMode.None).Length == 0, "both local drafts cleaned up");
            player.InputBinding.BindGamepad(0, gamepad);
            secondary.InputBinding.BindKeyboardMouse(1);
            coop.ToggleDrawing(secondary); coop.ToggleDrawing(player);
            until = Time.realtimeSinceStartup + .6f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(sessions[player].IsActive && sessions[secondary].IsActive, "gamepad P1 plus keyboard P2 can both edit");
            Check(VisibleGamepadCursor(sessions[player]) && !VisibleGamepadCursor(sessions[secondary]),
                "assigned gamepad P1 and keyboard P2 keep separate cursor visibility");
            coop.CancelAllDrawingSessions();
            until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            stage.DeleteAddedCharacter();
            InputSystem.RemoveDevice(gamepad);
            until = Time.realtimeSinceStartup + .4f;
            while (Time.realtimeSinceStartup < until) yield return null;
#endif
            stage.EnterDrawingMode();
            until = Time.realtimeSinceStartup + .1f;
            while (Time.realtimeSinceStartup < until) yield return null;
            stage.EnterTitle();
            until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(!StageDrawOverlay.BlocksMovement(player), "stage exit during opening cleans focus and input");
            stage.EnterDrawingMode();
            until = Time.realtimeSinceStartup + .4f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Check(draw.IsActive && !draw.UsesStageOverlay, "title DRAW keeps its original presentation");
            Check(panel.GetComponent<Image>().enabled && Find(panel, "PreviewArea").gameObject.activeInHierarchy,
                "title drawing canvas and preview restored after stage overlays");
            stage.CancelDrawingMode();
        }
        private static void TestRemote(StageManager stage, PlayerController2D player, StageDrawPreviewSync.Frame frame)
        {
            StageDrawPreviewSync sync = stage.GetComponent<StageDrawPreviewSync>();
            GameObject remoteObject = Object.Instantiate(player.gameObject);
            remoteObject.name = "Remote DRAW regression";
            PlayerController2D remotePlayer = remoteObject.GetComponent<PlayerController2D>();
            remotePlayer.SetControlsEnabled(false);
            remotePlayer.GetComponent<PlayerRedrawStateController>().SetRedrawing(true);
            Dictionary<string, PlayerController2D> players = (Dictionary<string, PlayerController2D>)Get(stage, "onlineRemotePlayers");
            players["draw-test-peer"] = remotePlayer;
            MethodInfo receive = typeof(StageDrawPreviewSync).GetMethod("Receive", Flags);
            OnlineGimmickData message = new OnlineGimmickData { Kind = "draw_live_preview", PlayerId = "draw-test-peer",
                ObjectId = "draw-test-peer", Sequence = 2, Json = StageDrawPreviewSync.EncodeFrame(frame) };
            int before = Object.FindObjectsByType<StageDrawPreviewVisual>(FindObjectsSortMode.None).Length;
            int colliders = remoteObject.GetComponentsInChildren<Collider2D>(true).Length;
            receive.Invoke(sync, new object[] { message });
            Check(Object.FindObjectsByType<StageDrawPreviewVisual>(FindObjectsSortMode.None).Length == before + 1, "peer preview works during own redraw");
            Check(remoteObject.GetComponentsInChildren<Collider2D>(true).Length == colliders, "peer draft cannot change physics");
            message.Sequence = 3; message.Json = "{\"Active\":false}";
            receive.Invoke(sync, new object[] { message });
            Check(Object.FindObjectsByType<StageDrawPreviewVisual>(FindObjectsSortMode.None).Length == before, "remote cancel restores body");
            message.Sequence = 2; message.Json = StageDrawPreviewSync.EncodeFrame(frame);
            receive.Invoke(sync, new object[] { message });
            Check(Object.FindObjectsByType<StageDrawPreviewVisual>(FindObjectsSortMode.None).Length == before, "late preview cannot resurrect closed draft");
            message.Sequence = 4; message.ObjectId = "someone-else";
            receive.Invoke(sync, new object[] { message });
            Check(Object.FindObjectsByType<StageDrawPreviewVisual>(FindObjectsSortMode.None).Length == before, "preview identity must match sender");
            Check(StageDrawPreviewSync.DecodeFrame("{\"Active\":true,\"Data\":\"invalid!\"}") == null,
                "malformed preview safely rejected");
            DrawManager draw = Object.FindFirstObjectByType<DrawManager>();
            string localJson = draw.ExportCurrentBodyJson();
            object snapshot = Get(draw, "editSnapshot");
            object buildTarget = Get(draw, "bodyBuilder");
            typeof(DrawManager).GetField("drawing", Flags).SetValue(draw, true);
            Check(stage.ApplyOnlineRemoteBodyData(new OnlineBodyData { PlayerId = "draw-test-peer", Json = localJson }),
                "peer confirmed body applies while local DRAW is open");
            Check(draw.ExportCurrentBodyJson() == localJson && ReferenceEquals(Get(draw, "editSnapshot"), snapshot),
                "peer completion preserves local unsaved drawing and cancel snapshot");
            Check(ReferenceEquals(Get(draw, "bodyBuilder"), buildTarget) && (bool)Get(draw, "drawing"),
                "peer completion preserves local target and unfinished stroke");
            Check(remotePlayer.GetComponent<BodyBuilder>().BuiltSpecies == draw.CurrentSpecies,
                "peer confirmed body actually rebuilt by independent decoder");
            players.Remove("draw-test-peer"); Object.Destroy(remoteObject);
        }
        private static void Capture(string name)
        {
            Camera[] gameplayCameras = Camera.allCameras;
            RenderTexture texture = RenderTexture.GetTemporary(1600, 900, 24);
            RenderTexture active = RenderTexture.active;
            GameObject captureObject = new GameObject("DRAW capture UI");
            Camera uiCamera = captureObject.AddComponent<Camera>();
            uiCamera.enabled = false;
            uiCamera.clearFlags = CameraClearFlags.Depth;
            uiCamera.cullingMask = ~0;
            uiCamera.orthographic = true;
            uiCamera.transform.position = new Vector3(0f, 0f, -1000f);
            uiCamera.nearClipPlane = .1f; uiCamera.farClipPlane = 2f;
            uiCamera.targetTexture = texture;
            Canvas[] canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            Dictionary<Canvas, RenderMode> modes = new Dictionary<Canvas, RenderMode>();
            Dictionary<Canvas, int> orders = new Dictionary<Canvas, int>();
            Dictionary<Canvas, Camera> cameras = new Dictionary<Canvas, Camera>();
            Dictionary<Canvas, float> planes = new Dictionary<Canvas, float>();
            foreach (Canvas canvas in canvases)
            {
                if (!canvas.isRootCanvas) continue;
                modes[canvas] = canvas.renderMode;
                orders[canvas] = canvas.sortingOrder;
                cameras[canvas] = canvas.worldCamera; planes[canvas] = canvas.planeDistance;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = uiCamera; canvas.planeDistance = 1f;
                canvas.sortingOrder = 30000;
            }
            Canvas.ForceUpdateCanvases();
            foreach (StageDrawOverlay overlay in Object.FindObjectsByType<StageDrawOverlay>(FindObjectsSortMode.None))
                overlay.SendMessage("LateUpdate");
            foreach (Camera camera in gameplayCameras)
            {
                RenderTexture previous = camera.targetTexture;
                camera.targetTexture = texture; camera.Render(); camera.targetTexture = previous;
            }
            uiCamera.Render(); RenderTexture.active = texture;
            Texture2D image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); image.Apply();
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Artifacts/stage-draw-review"));
            Directory.CreateDirectory(output); File.WriteAllBytes(Path.Combine(output, name), image.EncodeToPNG());
            foreach (KeyValuePair<Canvas, RenderMode> pair in modes)
            { pair.Key.renderMode = pair.Value; pair.Key.sortingOrder = orders[pair.Key];
                pair.Key.worldCamera = cameras[pair.Key]; pair.Key.planeDistance = planes[pair.Key]; }
            uiCamera.targetTexture = null; RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(texture); Object.Destroy(image); Object.Destroy(captureObject);
        }
        private static object Get(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
        private static bool VisibleGamepadCursor(DrawManager draw)
        {
            RectTransform cursor = (RectTransform)Get(draw, "gamepadCursor");
            return cursor != null && cursor.gameObject.activeInHierarchy;
        }
        private static RectTransform Find(Transform parent, string name)
        {
            if (parent.name == name) return parent as RectTransform;
            foreach (Transform child in parent) { RectTransform result = Find(child, name); if (result != null) return result; }
            return null;
        }
        private static void Check(bool value, string message)
        {
            if (!value) throw new Exception("DRAW regression: " + message);
            assertions++;
        }
    }
}

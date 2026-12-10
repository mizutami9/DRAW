using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Debug = UnityEngine.Debug;

namespace DrawBody.EditorTools
{
    // Authoring only. Uses production drawing, carry, character-switch and link
    // code. Never included in a player build or installed into a live stage.
    [InitializeOnLoad]
    public static class BridgeTutorialVideoCapture
    {
        const string Pending = "PICO.BridgeTutorialVideo.Pending";
        static BridgeTutorialVideoCapture()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                SessionState.SetBool(Pending, false);
                new GameObject("Bridge tutorial authoring").AddComponent<BridgeTutorialDirector>();
            };
        }
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
    }

    public sealed partial class BridgeTutorialDirector : MonoBehaviour
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const int Width = 1920, Height = 1080, Fps = 30;
        [Serializable] class Entry { public string key, ja, en; }
        [Serializable] class Labels { public Entry[] entries; }
        [Serializable] class Event { public float time; public string name; public Vector2 p1, p2; }
        [Serializable] class Result
        {
            public string mode; public bool pickedUp, thrown, switched, buttonActivated, bothCrossed;
            public float ink, armInk, initialArmInk, duration; public List<Event> events = new List<Event>();
            public int gameplayFrames, clippedAvatarFrames;
        }
        Dictionary<string, string> labels;
        StageManager manager; DrawManager draw; UIManager ui;
        PlayerController2D first, second; PlayerCarryController carry;
        StageGimmickLinkController links;
        Camera view; RenderTexture target; Texture2D pixels;
        Canvas overlay; RectTransform overlayRect; Image curtain, keyBackground, pointer;
        Text heading, keyText, modeLabel, numberLabel, actorOne, actorTwo, aimHint, buttonHint, slowLabel;
        Sprite paper; Font font; Process encoder;
        DrawManager.DrawingState armState;
        List<Vector2> leftArm, rightArm;
        string output, mode, phase = "";
        bool probe, drawingStarted, confirmed, menuOpen, added, carrying, released, switched, bridgeSeen, returning, done, crossJumped;
        float drawAt, confirmAt, pickupAt, throwAt, bridgeAt, crossedAt, time;
        int lastDrawFrame = -1;
        readonly Result result = new Result();
        void OnEnable() => Application.logMessageReceived += ObserveException;
        void OnDisable() => Application.logMessageReceived -= ObserveException;
        void ObserveException(string message, string stack, LogType type)
        {
            if (type == LogType.Exception) EditorApplication.delayCall += () => EditorApplication.Exit(1);
        }

        string L(string key) => labels.TryGetValue(key, out string value) ? value : key;
        static string Arg(string key)
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, key); return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
        static object Get(object obj, string key) => obj.GetType().GetField(key, Flags).GetValue(obj);
        static object Call(object obj, string key, params object[] args)
        {
            MethodInfo method = obj.GetType().GetMethods(Flags).First(m => m.Name == key && m.GetParameters().Length == args.Length);
            return method.Invoke(obj, args);
        }
        void Mark(string name)
        {
            result.events.Add(new Event { time = time, name = name, p1 = first != null ? (Vector2)first.transform.position : Vector2.zero,
                p2 = second != null ? (Vector2)second.transform.position : Vector2.zero });
            Debug.Log("[BRIDGE VIDEO] " + mode + " " + time.ToString("0.00") + " " + name);
        }
        IEnumerator Start()
        {
            output = Arg("-bridge-video-output"); mode = Arg("-bridge-video-mode") ?? "single";
            probe = Arg("-bridge-video-probe") == "1"; result.mode = mode;
            simple = Arg("-bridge-video-simple") == "1";
            Directory.CreateDirectory(output);
            string language = Arg("-bridge-video-language") ?? "ja";
            labels = JsonUtility.FromJson<Labels>(File.ReadAllText(Arg("-bridge-video-labels")))
                .entries.ToDictionary(e => e.key, e => language == "en" ? e.en : e.ja);
            Application.runInBackground = true;
            Time.timeScale = 1f; Time.captureFramerate = Fps; Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            yield return null; yield return null;
            manager = Object.FindFirstObjectByType<StageManager>();
            draw = Object.FindFirstObjectByType<DrawManager>(FindObjectsInactive.Include);
            ui = Object.FindFirstObjectByType<UIManager>();
            LocalizationManager.SetLanguage(language);
            manager.SelectStage("1-1");
            for (int i = 0; i < 35; i++) yield return null;
            first = (PlayerController2D)Get(manager, "primaryPlayer");
            carry = first.GetComponent<PlayerCarryController>();
            view = Camera.main;
            CameraFollow2D follow = view.GetComponent<CameraFollow2D>(); if (follow != null) follow.enabled = false;
            first.GetComponent<Rigidbody2D>().position = new Vector2(.45f, .5f);
            first.transform.position = new Vector3(.45f, .5f, first.transform.position.z);
            Physics2D.SyncTransforms();
            first.ResetMotion(); first.SetControlsEnabled(true); first.SetScriptedInput(0, false);
            DrawManager.DrawingState initial = draw.CreateDefaultState(DrawManager.Species.Human);
            if (simple) AddSimpleFace(initial);
            draw.LoadState(initial, false);
            first.GetComponent<BodyBuilder>().BuildFromDrawing(draw);
            first.GetComponent<PlayerAbilityController>().ApplyFromDrawing(draw);
            result.initialArmInk = first.GetComponent<PlayerAbilityController>().CurrentProfile.ArmInk;
            Call(manager, "SaveDrawingState", first);
            first.GetComponent<BodyBuilder>().SetPlayerColor(new Color(.94f, .15f, .13f));
            links = Object.FindFirstObjectByType<StageGimmickLinkController>();
            if (simple) SetupSimpleStage();
            else if (mode == "multi") AddSecond();
            for (int i = 0; i < 20; i++) yield return null;
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32); target.Create();
            pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            view.targetTexture = target; view.aspect = Width / (float)Height;
            font = LocalizationManager.LoadCurrentFont();
            Type assets = typeof(StageManager).Assembly.GetType("DrawBody.Prototype.DoodleRuntimeAssets");
            paper = (Sprite)assets.GetProperty("PaperCardSprite", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
            if (simple) BuildSimpleOverlay(); else BuildOverlay();
            PinCamera();
            if (!probe) StartEncoder();
            for (int frame = 0; frame < Fps * 60; frame++)
            {
                time = frame / (float)Fps;
                try { if (!simple) Tick(frame); }
                catch (Exception exception) { Fail(exception); yield break; }
                // WaitForEndOfFrame is not resumed in batchmode Editor.
                // Render explicitly after the next regular simulation frame.
                yield return null;
                try
                {
                    // Author the miniature after simulation, immediately before
                    // rendering. No fixed-step integration between pose and image.
                    if (simple) { TickSimple(frame); FinalizeSimplePose(); }
                    PinCamera(); ConvertCanvases();
                    if (simple) UpdateSimpleOverlay(); else UpdateOverlay();
                    CheckFraming();
                    Canvas.ForceUpdateCanvases(); view.Render();
                    bool sample = frame % 60 == 0 || done;
                    if (!probe || sample)
                    {
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); pixels.Apply(false);
                        RenderTexture.active = null;
                        if (!probe) encoder.StandardInput.BaseStream.Write(pixels.GetRawTextureData<byte>().ToArray(), 0, Width * Height * 3);
                        if (sample) File.WriteAllBytes(Path.Combine(output, mode + "-" + frame.ToString("D4") + ".png"), pixels.EncodeToPNG());
                    }
                    if (done) break;
                }
                catch (Exception exception) { Fail(exception); yield break; }
            }
            if (encoder != null)
            {
                encoder.StandardInput.Close(); encoder.WaitForExit(30000);
                if (!encoder.HasExited || encoder.ExitCode != 0) { Fail(new Exception("Video encoder failed")); yield break; }
            }
            result.duration = time + 1f / Fps;
            File.WriteAllText(Path.Combine(output, mode + "-result.json"), JsonUtility.ToJson(result, true));
            bool passed = result.pickedUp && result.thrown && result.buttonActivated && result.bothCrossed
                && result.armInk > result.initialArmInk + 10f && (mode != "single" || result.switched);
            Debug.Log("[BRIDGE VIDEO] FINISHED success=" + passed);
            EditorApplication.Exit(passed ? 0 : 1);
        }

        void AddSecond()
        {
            second = manager.AddLocalCharacter();
            if (second == null) throw new Exception("Production character-add operation was rejected; check redraw zone.");
            second.GetComponent<BodyBuilder>().SetPlayerColor(new Color(.12f, .38f, .94f));
            second.SetScriptedInput(0, false); added = true;
            Mark("second character added using production AddLocalCharacter");
        }
        void Tick(int frame)
        {
            if (!drawingStarted)
            {
                if (time >= 1f && !menuOpen) { ui.ToggleGameplayHudDrawer(); menuOpen = true; Mark("TAB drawer opened"); }
                if (mode == "single")
                {
                    if (time < 2.3f) Cue("tab", "TAB", 1);
                    if (time >= 2.3f)
                    {
                        if (time < 4.3f) Cue("add", L("click"), 1);
                        var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.name == "GameplayAddCharacterButton");
                        if (button != null) PointAt(button.transform as RectTransform);
                        if (time >= 3.2f && !added)
                        {
                            if (button == null) throw new Exception("Add-character button not found.");
                            button.onClick.Invoke();
                            second = ((List<PlayerController2D>)Get(manager, "localPlayers")).LastOrDefault(p => p != first);
                            if (second == null) throw new Exception("Clicking Add did not add a character.");
                            second.GetComponent<BodyBuilder>().SetPlayerColor(new Color(.12f, .38f, .94f));
                            second.SetScriptedInput(0, false); added = true; Mark("actual Add button clicked");
                        }
                    }
                    if (time < 4.3f) return;
                }
                else if (time < 1.8f) { Cue("tab", "TAB", 1); return; }
                Cue("redraw", L("click"), mode == "single" ? 2 : 1);
                var redraw = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.name == "GameplayRedrawButton");
                if (redraw != null) PointAt(redraw.transform as RectTransform);
                if (time < (mode == "single" ? 5.8f : 3.4f)) return;
                if (redraw == null) throw new Exception("Production redraw button is missing.");
                redraw.onClick.Invoke(); Mark("actual Redraw button clicked");
                if (!draw.IsActive) throw new Exception("Production DRAW entry rejected.");
                armState = draw.CreateState(); BuildArms();
                drawAt = time; drawingStarted = true; pointer.gameObject.SetActive(false);
                Mark("DRAW opened; normal ink=" + draw.UsedInk.ToString("0.0"));
            }
            if (!confirmed)
            {
                float t = time - drawAt;
                Cue(t < 3.1f ? "left" : t < 5.7f ? "right" : "finish", t < 5.7f ? L("drag") : "ENTER", mode == "single" ? 2 : 1);
                if (frame != lastDrawFrame && frame % 2 == 0 && t >= .5f && t < 5.7f)
                {
                    lastDrawFrame = frame;
                    bool left = t < 3.1f;
                    DrawManager.BodyPart part = left ? DrawManager.BodyPart.LeftArm : DrawManager.BodyPart.RightArm;
                    List<Vector2> full = left ? leftArm : rightArm;
                    float progress = Mathf.Clamp01((t - (left ? .5f : 3.1f)) / 2.2f);
                    int count = Mathf.Clamp(Mathf.CeilToInt(progress * (full.Count - 1)) + 1, 2, full.Count);
                    armState.Points[DrawManager.Species.Human][part] = full.Take(count).ToList(); armState.Part = part;
                    draw.LoadState(armState, false); draw.SetCurrentPart(part);
                    RectTransform area = (RectTransform)Get(draw, "drawArea");
                    Vector3 point = area.TransformPoint(full[count - 1]);
                    PointAtWorldUi(point);
                }
                if (t < 6.7f) return;
                armState.Points[DrawManager.Species.Human][DrawManager.BodyPart.LeftArm] = leftArm;
                armState.Points[DrawManager.Species.Human][DrawManager.BodyPart.RightArm] = rightArm;
                draw.LoadState(armState, false); draw.ConfirmDrawing();
                confirmed = true; confirmAt = time; pointer.gameObject.SetActive(false);
                result.ink = draw.UsedInk; Mark("DRAW completion requested, ink=" + result.ink.ToString("0.0"));
                return;
            }
            if (draw.IsActive)
            {
                Cue("finish", "ENTER", mode == "single" ? 2 : 1);
                if (time > confirmAt + 4) throw new Exception("DRAW failed validation; do not record an invalid body.");
                return;
            }
            result.armInk = first.GetComponent<PlayerAbilityController>().CurrentProfile.ArmInk;
            if (!carrying)
            {
                Cue("grab", "F", mode == "single" ? 3 : 2);
                if (time < confirmAt + 1.1f) return;
                first.SetControlsEnabled(true); first.SetScriptedInput(0, false);
                if (!carry.TryPickupForScript(second.transform))
                {
                    if (time > confirmAt + 4) throw new Exception("Pickup failed at the demonstrated range.");
                    return;
                }
                carrying = true; pickupAt = time; result.pickedUp = true; Mark("F1 pickup succeeded"); return;
            }
            if (!released)
            {
                float heldFor = time - pickupAt;
                Cue(heldFor < 1.1f ? "grab" : heldFor < 3.2f ? "carry" : "throw", heldFor < 1.1f || heldFor >= 3.2f ? "F" : "D →", mode == "single" ? 3 : 2);
                if (heldFor >= 1.1f) MoveToward(first, 2.15f);
                if (heldFor < 4.2f) return;
                first.SetScriptedInput(0, false);
                if (!carry.ThrowHeldForScript(new Vector2(1f, .18f))) throw new Exception("F2 throw was rejected.");
                result.thrown = true; released = true; throwAt = time; Mark("F2 actual physics throw"); return;
            }
            if (!bridgeSeen)
            {
                float airborne = time - throwAt;
                Time.timeScale = airborne < 2.6f ? .25f : 1f;
                bool single = mode == "single";
                Cue(single && airborne < 2.4f ? "switch" : single ? "button_single" : "button_multi",
                    single && airborne < 2.4f ? "Q" : "A / D", single ? 4 : 3);
                if (single && airborne >= .4f && !switched)
                {
                    manager.SwitchCharacter(); switched = true; result.switched = Get(manager, "player") == second;
                    if (!result.switched) throw new Exception("Q did not select the thrown character."); Mark("Q switched control to blue character");
                }
                if (!single || switched) { second.SetControlsEnabled(true); MoveToward(second, 10f); }
                if (links.IsVisualLinkActive("Button_f9e3a5e"))
                {
                    Time.timeScale = 1f;
                    bridgeSeen = true; result.buttonActivated = true; bridgeAt = time;
                    second.SetScriptedInput(0, false); Mark("button physically pressed; bridge link active");
                }
                if (time > throwAt + 13) throw new Exception("Receiver did not reach the button. Retry the demonstration instead of faking bridge activation.");
                return;
            }
            if (!returning)
            {
                Cue("bridge", "✓", mode == "single" ? 4 : 3);
                second.SetScriptedInput(0, false);
                if (time < bridgeAt + 2f) return;
                if (mode == "single") manager.SwitchCharacter();
                returning = true; first.SetControlsEnabled(true); Mark("bridge grown; first character may cross");
            }
            if (!result.bothCrossed)
            {
                bool switchHint = mode == "single" && time < bridgeAt + 3.5f;
                Cue(switchHint ? "return" : "jump", switchHint ? "Q" : "SPACE", mode == "single" ? 5 : 4);
                if (switchHint) { first.SetScriptedInput(0, false); return; }
                MoveToward(first, 8.8f); second.SetScriptedInput(0, false);
                if (!crossJumped && first.transform.position.x >= 2.75f && first.IsGrounded)
                {
                    first.SetScriptedInput(1, true, true); crossJumped = true; Mark("SPACE hops onto the real bridge");
                }
                if (first.transform.position.x >= 8.55f && first.IsGrounded)
                {
                    result.bothCrossed = true; crossedAt = time; first.SetScriptedInput(0, false); Mark("both players across first bridge");
                }
                if (time > bridgeAt + 12) throw new Exception("First character did not cross the real bridge.");
                return;
            }
            Cue("success", "✓", mode == "single" ? 5 : 4);
            if (time > crossedAt + 3f) done = true;
        }
        void BuildArms()
        {
            var human = armState.Points[DrawManager.Species.Human];
            Debug.Log("[BRIDGE VIDEO] default arm starts " + human[DrawManager.BodyPart.LeftArm][0] + " / " + human[DrawManager.BodyPart.RightArm][0]);
            leftArm = Arm(human[DrawManager.BodyPart.LeftArm][0], -1);
            rightArm = Arm(human[DrawManager.BodyPart.RightArm][0], 1);
        }
        static List<Vector2> Arm(Vector2 socket, float sign)
        {
            var points = new List<Vector2>();
            for (int i = 0; i <= 40; i++)
            {
                float t = i / 40f;
                points.Add(socket + new Vector2(sign * 170f * t, -45f * Mathf.Sin(t * Mathf.PI * .75f)));
            }
            return points;
        }
        static void MoveToward(PlayerController2D player, float x)
        {
            float distance = x - player.transform.position.x;
            player.SetScriptedInput(Mathf.Abs(distance) < .12f ? 0 : Mathf.Sign(distance), false);
        }
        void PinCamera()
        {
            if (simple) { view.transform.position = new Vector3(0f, 1.4f, -10f); view.orthographicSize = 4.1f; return; }
            view.transform.position = new Vector3(6.3f, 1.9f, -10f); view.orthographicSize = 5.8f;
        }
        void ConvertCanvases()
        {
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = view; canvas.planeDistance = 1f;
                    canvas.overrideSorting = true; canvas.sortingOrder = Mathf.Min(32000, 25000 + canvas.sortingOrder);
                }
                canvas.GetComponent<CanvasScaler>()?.SendMessage("Update", SendMessageOptions.DontRequireReceiver);
            }
        }
        RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var obj = new GameObject(name, typeof(RectTransform)); obj.transform.SetParent(parent, false);
            var rect = (RectTransform)obj.transform; rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size; return rect;
        }
        Image Card(string name, Transform parent, Vector2 position, Vector2 size, Color color)
        {
            var rect = Rect(name, parent, position, size); var image = rect.gameObject.AddComponent<Image>();
            image.sprite = paper; image.type = Image.Type.Sliced; image.color = color; image.raycastTarget = false; return image;
        }
        Text Label(string name, Transform parent, Vector2 position, Vector2 size, int fontSize, Color color)
        {
            var rect = Rect(name, parent, position, size); var text = rect.gameObject.AddComponent<Text>();
            text.font = font; text.fontSize = fontSize; text.color = color; text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false; text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow; return text;
        }
        void BuildOverlay()
        {
            var root = new GameObject("Tutorial authoring captions", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            overlay = root.GetComponent<Canvas>(); overlay.renderMode = RenderMode.ScreenSpaceCamera; overlay.worldCamera = view;
            overlay.planeDistance = .5f; overlay.overrideSorting = true; overlay.sortingOrder = 32700;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(Width, Height); scaler.matchWidthOrHeight = .5f;
            overlayRect = root.transform as RectTransform;
            Card("Caption paper", root.transform, new Vector2(0, 465), new Vector2(1880, 130), new Color(1f, .995f, .95f));
            Card("Mode paper", root.transform, new Vector2(-760, 465), new Vector2(310, 88), mode == "single" ? new Color(.83f, .94f, .63f) : new Color(.7f, .87f, 1f));
            modeLabel = Label("Mode", root.transform, new Vector2(-760, 465), new Vector2(290, 78), 39, new Color(.12f, .25f, .21f)); modeLabel.text = L(mode);
            numberLabel = Label("Step", root.transform, new Vector2(-535, 465), new Vector2(100, 90), 56, new Color(.29f, .55f, .2f));
            heading = Label("Instruction", root.transform, new Vector2(50, 465), new Vector2(1080, 100), 44, new Color(.12f, .21f, .28f));
            keyBackground = Card("Key cap", root.transform, new Vector2(770, 465), new Vector2(260, 90), new Color(1f, .89f, .5f));
            keyText = Label("Input", keyBackground.transform, Vector2.zero, new Vector2(240, 85), 54, new Color(.15f, .21f, .21f));
            actorOne = Label("Red actor", root.transform, Vector2.zero, new Vector2(230, 65), 43, new Color(.94f, .13f, .12f)); actorOne.text = "1P";
            actorTwo = Label("Blue actor", root.transform, Vector2.zero, new Vector2(230, 65), 43, new Color(.12f, .36f, .92f)); actorTwo.text = "2P";
            if (mode == "single")
            {
                actorOne.fontSize = actorTwo.fontSize = 30;
                actorOne.rectTransform.sizeDelta = actorTwo.rectTransform.sizeDelta = new Vector2(230, 100);
            }
            slowLabel = Label("Slow motion", root.transform, new Vector2(760, 360), new Vector2(250, 55), 27, new Color(.3f, .4f, .43f)); slowLabel.text = L("slow");
            aimHint = Label("Aim direction", root.transform, Vector2.zero, new Vector2(170, 130), 105, new Color(.95f, .55f, .06f)); aimHint.text = "↗";
            buttonHint = Label("Button destination", root.transform, Vector2.zero, new Vector2(270, 75), 39, new Color(.13f, .37f, .7f)); buttonHint.text = "↓ " + L("press");
            pointer = Card("Teaching cursor", root.transform, Vector2.zero, new Vector2(40, 40), new Color(1f, .65f, .08f)); pointer.gameObject.SetActive(false);
            Type assets = typeof(StageManager).Assembly.GetType("DrawBody.Prototype.DoodleRuntimeAssets");
            pointer.sprite = (Sprite)assets.GetMethod("GetTitleMenuIconSprite", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, new object[] { 2 });
            pointer.type = Image.Type.Simple; pointer.color = new Color(.92f, .5f, .04f); pointer.preserveAspect = true;
            pointer.rectTransform.sizeDelta = new Vector2(72, 72); pointer.rectTransform.pivot = Vector2.zero;
            curtain = Card("Loop curtain", root.transform, Vector2.zero, new Vector2(1960, 1120), new Color(.977f, .973f, .936f));
            curtain.sprite = null;
        }
        void Cue(string key, string input, int step)
        {
            if (phase != key) { phase = key; Mark("caption: " + key); }
            heading.text = L(key); keyText.text = input; numberLabel.text = step.ToString("00");
            keyText.fontSize = input.Length > 4 ? 38 : 54;
        }
        void PointAt(RectTransform rect) { if (rect != null) PointAtWorldUi(rect.TransformPoint(rect.rect.center)); }
        void PointAtWorldUi(Vector3 position)
        {
            Vector3 screen = view.WorldToViewportPoint(position);
            pointer.rectTransform.anchoredPosition = new Vector2((screen.x - .5f) * Width, (screen.y - .5f) * Height);
            pointer.gameObject.SetActive(true);
        }
        void UpdateOverlay()
        {
            bool showActors = !draw.IsActive;
            slowLabel.gameObject.SetActive(Time.timeScale < .9f);
            actorOne.gameObject.SetActive(showActors); actorTwo.gameObject.SetActive(showActors && second != null);
            foreach (PlayerController2D actor in new[] { first, second })
            {
                if (actor == null) continue;
                Transform marker = actor.transform.Find("Controlled Player Marker");
                if (marker != null) marker.gameObject.SetActive(false);
            }
            if (mode == "single")
            {
                var active = (PlayerController2D)Get(manager, "player");
                actorOne.text = L("character1") + (active == first ? "\n" + L("you") : "");
                actorTwo.text = L("character2") + (active == second ? "\n" + L("you") : "");
            }
            if (showActors)
            {
                PositionActor(actorOne, first); if (second != null) PositionActor(actorTwo, second);
            }
            aimHint.gameObject.SetActive(showActors && phase == "throw");
            if (phase == "throw") PositionWorldLabel(aimHint, first.transform.position + new Vector3(1.5f, 1.7f));
            buttonHint.gameObject.SetActive(showActors && released && !bridgeSeen);
            if (released) PositionWorldLabel(buttonHint, new Vector3(10f, .7f));
            float alpha = 1f - Mathf.Clamp01(time / .5f);
            if (result.bothCrossed) alpha = Mathf.Clamp01((time - crossedAt - 2.3f) / .7f);
            curtain.color = new Color(.977f, .973f, .936f, alpha);
            float pulse = 1f + .035f * Mathf.Sin(time * Mathf.PI * 3f);
            keyBackground.rectTransform.localScale = Vector3.one * pulse;
        }
        void PositionActor(Text label, PlayerController2D player)
        {
            Vector3 world = player.transform.position + Vector3.up * 1.8f;
            if (player.TryGetCameraBounds(out Bounds bounds)) world = new Vector3(bounds.center.x, bounds.max.y + .6f, player.transform.position.z);
            Vector3 point = view.WorldToViewportPoint(world);
            label.rectTransform.anchoredPosition = new Vector2((point.x - .5f) * Width, (point.y - .5f) * Height);
        }
        void PositionWorldLabel(Text label, Vector3 world)
        {
            Vector3 point = view.WorldToViewportPoint(world);
            label.rectTransform.anchoredPosition = new Vector2((point.x - .5f) * Width, (point.y - .5f) * Height);
        }
        void CheckFraming()
        {
            if (draw.IsActive) return;
            result.gameplayFrames++;
            foreach (PlayerController2D actor in new[] { first, second })
            {
                if (actor == null || !actor.TryGetCameraBounds(out Bounds bounds)) continue;
                Vector3 min = view.WorldToViewportPoint(bounds.min), max = view.WorldToViewportPoint(bounds.max);
                if (min.x < 0 || max.x > 1 || min.y < 0 || max.y > (simple ? .98f : .875f))
                { result.clippedAvatarFrames++; break; }
            }
        }
        void StartEncoder()
        {
            string destination = Path.Combine(output, "bridge-" + mode + ".mp4");
            var info = new ProcessStartInfo(Arg("-bridge-video-ffmpeg"),
                "-hide_banner -loglevel error -y -f rawvideo -pixel_format rgb24 -video_size 1920x1080 -framerate 30 -i pipe:0 -an -vf vflip,setsar=1 -c:v libx264 -preset fast -crf 16 -pix_fmt yuv420p -movflags +faststart \"" + destination + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true };
            encoder = Process.Start(info);
        }
        void Fail(Exception exception)
        {
            Debug.LogException(exception);
            try { encoder?.StandardInput.Close(); } catch { }
            File.WriteAllText(Path.Combine(output, mode + "-failed.json"), JsonUtility.ToJson(result, true) + "\n" + exception);
            EditorApplication.Exit(1);
        }
    }
}

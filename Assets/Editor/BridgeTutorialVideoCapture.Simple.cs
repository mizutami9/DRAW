using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class BridgeTutorialDirector
    {
        bool simple, simpleDrawStarted, simpleDrawFinished, simpleReleased, simplePressed, simpleReturned;
        Transform simpleRoot;
        Image simpleCard, simpleIcon;
        Text simpleCardText, simpleSelection, simpleSuccess;
        CanvasGroup simpleCardGroup;
        Vector2 simpleThrowStart;
        float simpleFlightAt, simplePressAt, simpleFinishAt;
        string simpleCardKind;
        bool simpleController;
        bool simpleClean;
        bool simpleLanded;
        Vector2 simpleRedPose, simpleBluePose;
        Vector2 simpleRedVelocity, simpleBlueVelocity;
        const float SimpleFlightDuration = 1.7f;
        float SimpleWalkDelay => mode == "single" ? 4.25f : SimpleFlightDuration + .35f;
        readonly List<Event> simpleMotion = new List<Event>();
        [Serializable] sealed class SimpleMotionProof { public List<Event> frames; }
        readonly Vector2 simpleRedStart = new Vector2(-3.25f, .57f);
        const string SimpleButtonId = "tutorial-bridge-button";

        static void AddSimpleFace(DrawManager.DrawingState state)
        {
            var head = new List<Vector2>();
            for (int i = 0; i <= 40; i++)
            {
                float a = -Mathf.PI / 2 + Mathf.PI * 2 * i / 40;
                head.Add(new Vector2(Mathf.Cos(a) * 61f, Mathf.Sin(a) * 70f));
            }
            Vector2 split = new Vector2(float.NaN, float.NaN);
            head.AddRange(new[] { split, new Vector2(-23, 15), new Vector2(-23, 9), split,
                new Vector2(23, 15), new Vector2(23, 9), split });
            for (int i = 0; i <= 12; i++)
            {
                float a = Mathf.PI + Mathf.PI * i / 12;
                head.Add(new Vector2(Mathf.Cos(a) * 28f, Mathf.Sin(a) * 20f - 10f));
            }
            state.Points[DrawManager.Species.Human][DrawManager.BodyPart.Head] = head;
            state.StrokeWidths[DrawManager.Species.Human][DrawManager.BodyPart.Head] = new List<float> { 6, 8, 8, 5 };
        }

        void SetupSimpleStage()
        {
            simpleController = Arg("-bridge-video-controller") == "1";
            simpleClean = Arg("-bridge-video-clean") == "1";
            // A separate authored illustration, not a modified live 1-1 stage.
            manager.enabled = false;
            Object.FindFirstObjectByType<StageLoader>().LoadedStageRoot.gameObject.SetActive(false);
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) canvas.enabled = false;
            foreach (SpriteRenderer sprite in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                if (!sprite.transform.IsChildOf(first.transform)) sprite.enabled = false;
            foreach (LineRenderer line in Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None))
                if (!line.transform.IsChildOf(first.transform)) line.enabled = false;
            simpleRoot = new GameObject("Separate tutorial miniature").transform;
            view.clearFlags = CameraClearFlags.SolidColor; view.backgroundColor = new Color(.978f, .971f, .936f);
            var factory = Object.FindFirstObjectByType<StageObjectFactory>(FindObjectsInactive.Include);
            factory.ConfigureStageVisualTheme("1-1", simpleRoot);
            CreateSimple(factory, "tutorial-left-bank", StageObjectType.Platform, new Vector2(-3f, -1.1f), new Vector2(5.5f, 1.2f));
            CreateSimple(factory, "tutorial-right-bank", StageObjectType.Platform, new Vector2(4f, -1.1f), new Vector2(3.5f, 1.2f));
            CreateSimple(factory, "tutorial-bridge", StageObjectType.Platform, new Vector2(1f, -.72f), new Vector2(2.5f, .44f));
            var button = StageObjectFactory.CreateDefaultData(StageObjectType.Button, new Vector2(3.8f, -.36f));
            button.objectId = SimpleButtonId; button.size = new Vector2(.85f, .28f);
            button.linkTargetId = "tutorial-bridge"; button.linkAction = "RevealGrowRightToLeft";
            GameObject buttonObject = factory.Create(button, simpleRoot);
            foreach (Collider2D collider in buttonObject.GetComponentsInChildren<Collider2D>(true)) collider.enabled = false;
            links = simpleRoot.gameObject.AddComponent<StageGimmickLinkController>();
            ConfigureSimpleActor(first); PutSimpleActor(first, simpleRedStart, false);
            if (mode == "multi") AddSimpleSecond();
        }
        void CreateSimple(StageObjectFactory factory, string id, StageObjectType type, Vector2 position, Vector2 size)
        {
            var data = StageObjectFactory.CreateDefaultData(type, position);
            data.objectId = id; data.size = size; factory.Create(data, simpleRoot);
        }

        void ConfigureSimpleActor(PlayerController2D actor)
        {
            actor.enabled = false; actor.GetComponent<PlayerCarryController>().enabled = false;
            var body = actor.GetComponent<Rigidbody2D>(); body.bodyType = RigidbodyType2D.Kinematic;
            body.interpolation = RigidbodyInterpolation2D.None; body.simulated = true;
            body.gravityScale = 0; body.linearVelocity = Vector2.zero; body.angularVelocity = 0;
            actor.GetComponent<BodyBuilder>().enabled = false;
            actor.SetControlsEnabled(true); actor.SetScriptedInput(0, false);
            Transform marker = actor.transform.Find("Controlled Player Marker"); if (marker != null) marker.gameObject.SetActive(false);
        }
        void PutSimpleActor(PlayerController2D actor, Vector2 point, bool moving)
        {
            var body = actor.GetComponent<Rigidbody2D>();
            float delta = point.x - actor.transform.position.x;
            actor.transform.position = new Vector3(point.x, point.y, actor.transform.position.z);
            body.position = point; body.linearVelocity = Vector2.zero;
            Vector2 animationVelocity = moving ? new Vector2(delta * Fps, 0) : Vector2.zero;
            if (actor == first) { simpleRedPose = point; simpleRedVelocity = animationVelocity; }
            else { simpleBluePose = point; simpleBlueVelocity = animationVelocity; }
            actor.GetComponent<BodyBuilder>().SetRemoteAnimationVelocity(animationVelocity);
            actor.ApplyRemoteActionState(true, false, false, 0, 0, false, 1, 0, 0);
            actor.SetScriptedInput(moving ? Mathf.Sign(delta) : 0, false);
            Physics2D.SyncTransforms(); Call(actor, "UpdateGrounded");
        }
        void AddSimpleSecond()
        {
            AddSecond();
            var saved = draw.CreateState(); var blue = draw.CreateDefaultState(DrawManager.Species.Human); AddSimpleFace(blue);
            draw.LoadState(blue, false); second.GetComponent<BodyBuilder>().BuildFromDrawing(draw);
            second.GetComponent<PlayerAbilityController>().ApplyFromDrawing(draw);
            ((Dictionary<PlayerController2D, DrawManager.DrawingState>)Get(manager, "drawingStates"))[second] = blue;
            draw.LoadState(saved, false); ConfigureSimpleActor(second);
            PutSimpleActor(second, new Vector2(-1.95f, .57f), false);
            Mark("concept: second character appears");
        }

        void TickSimple(int frame)
        {
            Time.timeScale = 1;
            // Keep only the authoring canvas visible, even if a game UI refresh runs.
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas != overlay) canvas.enabled = false;
            float lead = mode == "single" ? 5.3f : 3.3f;
            if (time < 2f) ShowSimpleCard("TAB", new Vector2(-3.25f, 3.55f), .45f, 1.35f, 2f);
            else if (mode == "single" && time < 4.1f)
            {
                ShowSimpleCard("ADD", new Vector2(-2.6f, 3.55f), 2.1f, 3.1f, 3.35f);
                if (time >= 3.55f && second == null)
                {
                    if (simpleCardGroup.alpha > .01f) throw new Exception("Add button must disappear before the second character appears.");
                    AddSimpleSecond(); Mark("concept: add card hidden before appearance");
                }
            }
            else if (time < lead)
                ShowSimpleCard("PENCIL", new Vector2(-3.25f, 3.55f), mode == "single" ? 4.1f : 2f,
                    mode == "single" ? 4.65f : 2.65f, lead);
            else HideSimpleCard();
            if (second != null && mode == "single" && time < 3.9f)
                second.transform.localScale = first.transform.localScale * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(3.55f, 3.9f, time));
            if (time < lead) return;

            float t = time - lead;
            if (!simpleDrawStarted)
            {
                simpleDrawStarted = true; armState = draw.CreateState(); BuildArms();
                Mark("concept: draw");
            }
            if (t < 3.9f)
            {
                HideSimpleCard();
                if (frame % 2 == 0)
                {
                    bool left = t < 1.95f;
                    var part = left ? DrawManager.BodyPart.LeftArm : DrawManager.BodyPart.RightArm;
                    var full = left ? leftArm : rightArm;
                    int count = Mathf.Clamp(Mathf.CeilToInt(Mathf.Clamp01((t - (left ? 0 : 1.95f)) / 1.7f) * (full.Count - 1)) + 1, 2, full.Count);
                    armState.Points[DrawManager.Species.Human][part] = full.Take(count).ToList();
                    draw.LoadState(armState, false); first.GetComponent<BodyBuilder>().BuildFromDrawing(draw);
                    first.GetComponent<PlayerAbilityController>().ApplyFromDrawing(draw); ConfigureSimpleActor(first);
                    PutSimpleActor(first, simpleRedStart, false);
                    var builder = first.GetComponent<BodyBuilder>();
                    var bodyRoot = (Transform)Get(builder, "bodyRoot");
                    Vector2 end = draw.GetBodyPoints(part).Last() / builder.DrawingPixelsPerWorldUnit;
                    PointAtWorldUi(bodyRoot.TransformPoint(end));
                }
                return;
            }
            pointer.gameObject.SetActive(false);
            if (!simpleDrawFinished)
            {
                simpleDrawFinished = true;
                armState.Points[DrawManager.Species.Human][DrawManager.BodyPart.LeftArm] = leftArm;
                armState.Points[DrawManager.Species.Human][DrawManager.BodyPart.RightArm] = rightArm;
                draw.LoadState(armState, false); first.GetComponent<BodyBuilder>().BuildFromDrawing(draw);
                first.GetComponent<PlayerAbilityController>().ApplyFromDrawing(draw); ConfigureSimpleActor(first);
                Call(manager, "SaveDrawingState", first);
                result.ink = draw.UsedInk; result.armInk = first.GetComponent<PlayerAbilityController>().CurrentProfile.ArmInk;
            }
            if (t < 5.6f)
            {
                ShowSimpleCard("F", new Vector2(-2.7f, 3.55f), lead + 4f, lead + 4.7f, lead + 5.35f);
                if (t >= 4.95f && !carrying)
                {
                    Physics2D.SyncTransforms();
                    if (!carry.TryPickupForScript(second.transform)) throw new Exception("Miniature pickup rejected.");
                    carrying = true; result.pickedUp = true; Mark("concept: grab");
                }
                if (carrying) { Call(carry, "LateUpdate"); Call(carry, "SetThrowPreviewVisible", false); }
                return;
            }
            if (t < 6.8f)
            {
                HideSimpleCard();
                PutSimpleActor(first, Vector2.Lerp(simpleRedStart, new Vector2(-.9f, .57f), Mathf.SmoothStep(0, 1, (t - 5.6f) / 1.2f)), true);
                Call(carry, "LateUpdate"); Call(carry, "SetThrowPreviewVisible", false); return;
            }
            if (t < 8.4f)
            {
                PutSimpleActor(first, new Vector2(-.9f, .57f), false);
                ShowSimpleCard("F", new Vector2(-1.5f, 3.55f), lead + 6.85f, lead + 7.55f, lead + 8.15f);
                if (t >= 7.8f && !simpleReleased)
                {
                    Call(carry, "LateUpdate"); simpleThrowStart = second.transform.position;
                    if (!carry.ThrowHeldForScript(new Vector2(1, .3f))) throw new Exception("Miniature throw rejected.");
                    ConfigureSimpleActor(second); simpleReleased = true; result.thrown = true; simpleFlightAt = time;
                    Mark("concept: throw");
                }
                if (!simpleReleased) { Call(carry, "LateUpdate"); Call(carry, "SetThrowPreviewVisible", false); }
            }
            if (!simpleReleased) return;
            float air = time - simpleFlightAt;
            const float flightDuration = SimpleFlightDuration;
            if (air < flightDuration)
            {
                float a = Mathf.Clamp01(air / flightDuration);
                Vector2 point = Vector2.Lerp(simpleThrowStart, new Vector2(2.85f, .57f), a);
                point.y += 4f * a * (1 - a) * 1.45f;
                PutSimpleActor(second, point, false);
            }
            else if (air < SimpleWalkDelay)
                PutSimpleActor(second, new Vector2(2.85f, .57f), false);
            else if (air < SimpleWalkDelay + 1.2f)
                PutSimpleActor(second, Vector2.Lerp(new Vector2(2.85f, .57f), new Vector2(3.8f, .57f), Mathf.SmoothStep(0, 1, (air - SimpleWalkDelay) / 1.2f)), true);
            if (air >= flightDuration && !simpleLanded) { simpleLanded = true; Mark("concept: blue landed"); }
            if (mode == "single" && air >= 2.3f && air < 4.25f)
            {
                ShowSimpleCard("Q", new Vector2(2.85f, 3.6f), simpleFlightAt + 2.3f, simpleFlightAt + 3.2f, simpleFlightAt + 4.15f);
                if (air >= 3.45f && !switched)
                {
                    manager.SwitchCharacter(); switched = true; result.switched = Get(manager, "player") == second;
                    ConfigureSimpleActor(first); ConfigureSimpleActor(second); Mark("concept: switch to blue");
                }
            }
            else if (air >= .6f) HideSimpleCard();
            if (air < SimpleWalkDelay + 1.2f) return;
            PutSimpleActor(second, new Vector2(3.8f, .57f), false);
            if (!simplePressed)
            {
                simplePressed = true; simplePressAt = time; result.buttonActivated = true;
                links.ActivateFromNetwork(SimpleButtonId, false); Mark("concept: button");
                if (!links.IsVisualLinkActive(SimpleButtonId)) throw new Exception("Miniature bridge link did not activate.");
            }
            float sincePress = time - simplePressAt;
            if (sincePress < 1.25f) return;
            if (mode == "multi" && sincePress < 2.75f) return;
            if (mode == "single" && sincePress < 2.7f)
            {
                ShowSimpleCard("Q", new Vector2(3.8f, 3.55f), simplePressAt + 1.25f, simplePressAt + 1.9f, simplePressAt + 2.6f);
                if (sincePress >= 2.15f && !simpleReturned)
                {
                    manager.SwitchCharacter(); simpleReturned = true; ConfigureSimpleActor(first); ConfigureSimpleActor(second); Mark("concept: switch back to red");
                }
                return;
            }
            HideSimpleCard();
            float walkAt = simplePressAt + (mode == "single" ? 2.7f : 2.75f);
            float progress = Mathf.Clamp01((time - walkAt) / 1.9f);
            PutSimpleActor(first, Vector2.Lerp(new Vector2(-.9f, .57f), new Vector2(2.85f, .57f), Mathf.SmoothStep(0, 1, progress)), progress < 1);
            if (progress >= 1 && !result.bothCrossed)
            {
                result.bothCrossed = true; simpleFinishAt = time; Mark("concept: crossed");
            }
            if (result.bothCrossed && time - simpleFinishAt >= 2f) done = true;
        }

        void FinalizeSimplePose()
        {
            // Zero kinematic velocity prevents an extra fixed-step translation.
            // Keep collider queries available for the real pickup operation.
            // Run body animation once, at the same frame as rendering.
            foreach (var actor in new[] { first, second })
            {
                if (actor == null) continue;
                var rb = actor.GetComponent<Rigidbody2D>();
                rb.simulated = true; rb.interpolation = RigidbodyInterpolation2D.None;
                rb.linearVelocity = Vector2.zero;
                if (actor == second && carrying && !simpleReleased) continue;
                Vector2 expected = actor == first ? simpleRedPose : simpleBluePose;
                actor.transform.position = new Vector3(expected.x, expected.y, actor.transform.position.z);
                rb.position = expected;
            }
            if (carrying && !simpleReleased)
            {
                Call(carry, "LateUpdate"); Call(carry, "SetThrowPreviewVisible", false);
            }
            foreach (var actor in new[] { first, second })
                if (actor != null) Call(actor.GetComponent<BodyBuilder>(), "Update");
            if (simpleClean)
            {
                simpleCardGroup.alpha = 0;
                float lead = mode == "single" ? 5.3f : 3.3f;
                if (time < lead || time >= lead + 3.9f) pointer.gameObject.SetActive(false);
            }
            simpleMotion.Add(new Event { time = time, name = carrying && !simpleReleased ? "carrying" : "free",
                p1 = first.transform.position, p2 = second != null ? (Vector2)second.transform.position : Vector2.zero });
            if (done) System.IO.File.WriteAllText(System.IO.Path.Combine(output, mode + "-motion.json"),
                JsonUtility.ToJson(new SimpleMotionProof { frames = simpleMotion }));
        }

        void BuildSimpleOverlay()
        {
            var root = new GameObject("Minimal tutorial symbols", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            overlay = root.GetComponent<Canvas>(); overlay.renderMode = RenderMode.ScreenSpaceCamera; overlay.worldCamera = view;
            overlay.planeDistance = .5f; overlay.overrideSorting = true; overlay.sortingOrder = 32700;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(Width, Height); scaler.matchWidthOrHeight = .5f;
            overlayRect = root.transform as RectTransform;
            simpleCard = Card("One action at a time", root.transform, Vector2.zero, new Vector2(200, 120), Color.white);
            simpleCardGroup = simpleCard.gameObject.AddComponent<CanvasGroup>();
            simpleCardText = Label("Key", simpleCard.transform, Vector2.zero, new Vector2(330, 100), 65, new Color(.14f, .21f, .25f));
            simpleIcon = Card("Pencil icon", simpleCard.transform, Vector2.zero, new Vector2(80, 80), new Color(.22f, .3f, .26f));
            Type assets = typeof(StageManager).Assembly.GetType("DrawBody.Prototype.DoodleRuntimeAssets");
            var pencil = (Sprite)assets.GetMethod("GetTitleMenuIconSprite", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, new object[] { 2 });
            simpleIcon.sprite = pencil; simpleIcon.type = Image.Type.Simple;
            pointer = Card("Pencil cursor", root.transform, Vector2.zero, new Vector2(68, 68), new Color(.95f, .53f, .04f));
            pointer.sprite = pencil; pointer.type = Image.Type.Simple; pointer.rectTransform.pivot = Vector2.zero; pointer.gameObject.SetActive(false);
            simpleSelection = Label("Controlled character", root.transform, Vector2.zero, new Vector2(90, 70), 45, new Color(1f, .63f, .06f)); simpleSelection.text = "▼";
            simpleSuccess = Label("Done", root.transform, new Vector2(0, 305), new Vector2(140, 120), 85, new Color(.3f, .62f, .22f)); simpleSuccess.text = "✓";
            curtain = Card("Loop paper", root.transform, Vector2.zero, new Vector2(1960, 1120), new Color(.978f, .971f, .936f)); curtain.sprite = null;
        }
        void HideSimpleCard() { simpleCardGroup.alpha = 0; simpleCard.gameObject.SetActive(false); }
        void ShowSimpleCard(string kind, Vector2 world, float appear, float press, float vanish)
        {
            if (simpleCardKind != kind) { simpleCardKind = kind; Mark("concept: key " + kind); }
            simpleCard.gameObject.SetActive(true);
            bool add = kind == "ADD", pencil = kind == "PENCIL";
            bool controllerUi = simpleController && (kind == "TAB" || add);
            simpleCard.rectTransform.sizeDelta = new Vector2(add ? (simpleController ? 440 : 360) : controllerUi ? 320 : pencil ? (simpleController ? 320 : 130) : 200, 120);
            simpleCardText.text = add ? "+ " + LocalizationManager.T("character_add") + (simpleController ? "  [A]" : "")
                : pencil ? (simpleController && mode == "single" ? "    VIEW" : "") : simpleController ? (kind == "F" ? "X" : kind == "Q" ? "Y" : mode == "single" ? "LB + VIEW" : "VIEW") : kind;
            simpleCardText.rectTransform.sizeDelta = new Vector2(add && simpleController ? 430 : 330, 100);
            simpleCardText.fontSize = add ? 40 : controllerUi ? 48 : 65;
            simpleIcon.gameObject.SetActive(pencil);
            simpleIcon.rectTransform.anchoredPosition = simpleController ? new Vector2(-100, 0) : Vector2.zero;
            float alpha = Mathf.Min(Mathf.Clamp01((time - appear) / .22f), Mathf.Clamp01((vanish - time) / .22f));
            simpleCardGroup.alpha = alpha;
            bool pushed = time >= press && time < press + .23f;
            simpleCard.color = pushed ? new Color(1f, .84f, .42f) : add ? new Color(.86f, .94f, .7f) : new Color(1f, .99f, .94f);
            simpleCard.rectTransform.localScale = Vector3.one * (pushed ? .89f : 1f);
            Vector3 viewport = view.WorldToViewportPoint(world);
            simpleCard.rectTransform.anchoredPosition = new Vector2((viewport.x - .5f) * Width, (viewport.y - .5f) * Height);
            pointer.gameObject.SetActive(time >= appear + .2f && time < press + .27f);
            float approach = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(appear + .2f, press - .1f, time));
            pointer.rectTransform.anchoredPosition = simpleCard.rectTransform.anchoredPosition + Vector2.Lerp(new Vector2(130, -105), new Vector2(25, -15), approach);
        }
        void UpdateSimpleOverlay()
        {
            foreach (PlayerController2D actor in new[] { first, second })
            {
                if (actor == null) continue;
                Transform marker = actor.transform.Find("Controlled Player Marker"); if (marker != null) marker.gameObject.SetActive(false);
            }
            simpleSelection.gameObject.SetActive(mode == "single");
            PlayerController2D active = (PlayerController2D)Get(manager, "player");
            if (active != null && active.TryGetCameraBounds(out Bounds bounds))
                PositionWorldLabel(simpleSelection, new Vector3(bounds.center.x, bounds.max.y + .32f));
            simpleSuccess.gameObject.SetActive(result.bothCrossed);
            float alpha = 1 - Mathf.Clamp01(time / .4f);
            if (result.bothCrossed) alpha = Mathf.Clamp01((time - simpleFinishAt - 1.4f) / .6f);
            curtain.color = new Color(.978f, .971f, .936f, alpha);
        }
    }
}

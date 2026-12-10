using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    // Title-only actors never enter StageManager.LocalPlayers or an online roster.
    [DefaultExecutionOrder(2100)]
    public sealed class TitlePlaygroundDirector : MonoBehaviour
    {
        private sealed class Actor
        {
            internal PlayerController2D Controller;
            internal BodyBuilder Builder;
            internal Rigidbody2D Body;
            internal TextMesh Label;
            internal float StartX, SurfaceY, MinX, MaxX, Direction = 1, NextJump;
        }
        private readonly List<Actor> actors = new List<Actor>(3);
        private StageManager stage;
        private bool initialized, wasPlaying;
        private float nextRecovery;
        private readonly List<Rigidbody2D> boxes = new List<Rigidbody2D>();
        private readonly List<Vector3> boxStarts = new List<Vector3>();
        private void OnEnable() => LocalizationManager.LanguageChanged += RefreshLabels;
        private void OnDisable()
        {
            LocalizationManager.LanguageChanged -= RefreshLabels;
            foreach (var actor in actors) actor.Controller?.ClearScriptedInput();
        }
        private void Start()
        {
            stage = FindFirstObjectByType<StageManager>();
            if (stage == null || stage.LocalPlayers.Count == 0) return;
            var draw = FindFirstObjectByType<DrawManager>(FindObjectsInactive.Include);
            PlayerController2D realTarget = stage.ActivePlayerController;
            if (realTarget == null) realTarget = stage.LocalPlayers[0];
            DrawManager.DrawingState original = draw != null ? draw.CreateState() : null;
            try
            {
                for (int i = 0; i < 3; i++) CreateActor(stage.LocalPlayers[0], draw, original, i);
            }
            finally
            {
                if (draw != null && original != null && realTarget != null)
                {
                    draw.SetBuildTarget(realTarget.GetComponent<BodyBuilder>(), realTarget.GetComponent<PlayerAbilityController>());
                    draw.LoadState(original, true);
                }
            }
            foreach (StageEditorObject item in GetComponentsInChildren<StageEditorObject>())
                if (item.GetComponent<Rigidbody2D>() != null && item.GetComponent<PlayerController2D>() == null)
                {
                    Rigidbody2D body = item.GetComponent<Rigidbody2D>();
                    boxes.Add(body); boxStarts.Add(body.position);
                }
            initialized = true; RefreshLabels();
        }
        private void CreateActor(PlayerController2D source, DrawManager draw, DrawManager.DrawingState original, int index)
        {
            var instance = Instantiate(source.gameObject, transform);
            instance.name = "Title demo actor " + (index + 1);
            instance.AddComponent<TitleDemoActorMarker>();
            var controller = instance.GetComponent<PlayerController2D>();
            var builder = instance.GetComponent<BodyBuilder>();
            if (draw != null && original != null)
            {
                draw.SetBuildTarget(builder, instance.GetComponent<PlayerAbilityController>());
                draw.LoadState(CreateDemoDrawing(index, draw.DrawingCanvasBounds), true);
            }
            instance.GetComponent<LocalPlayerInputBinding>()?.SetGameplayInputSuppressed(true);
            var carry = instance.GetComponent<PlayerCarryController>(); if (carry != null) carry.enabled = false;
            var emote = instance.GetComponent<PlayerEmoteController>(); if (emote != null) emote.enabled = false;
            foreach (Transform t in instance.GetComponentsInChildren<Transform>(true))
                if (t.name == "Controlled Player Marker") t.gameObject.SetActive(false);
            builder?.SetPlayerColor(PlayerColorPalette.GetColor(index + 1));
            var body = instance.GetComponent<Rigidbody2D>();
            body.simulated = true; body.bodyType = RigidbodyType2D.Dynamic; body.freezeRotation = true;
            var actor = new Actor { Controller = controller, Builder = builder, Body = body,
                StartX = index == 0 ? -4.9f : index == 1 ? 1.2f : 4.1f,
                SurfaceY = index == 2 ? .95f : -4.25f,
                MinX = index == 0 ? -6.4f : index == 1 ? -.4f : 2.7f,
                MaxX = index == 0 ? -2.7f : index == 1 ? 3.1f : 5.8f,
                NextJump = Time.unscaledTime + 2.5f + index * 2f };
            var labelObject = new GameObject("Demo label");
            labelObject.transform.SetParent(instance.transform, false);
            actor.Label = labelObject.AddComponent<TextMesh>();
            actor.Label.anchor = TextAnchor.LowerCenter; actor.Label.alignment = TextAlignment.Center;
            actor.Label.characterSize = .035f; actor.Label.fontSize = 40;
            actor.Label.color = new Color(.25f, .33f, .29f, .65f);
            actor.Label.GetComponent<MeshRenderer>().sortingOrder = 90;
            actors.Add(actor); ResetActor(actor);
        }
        // Actual, drawable strokes in the same coordinates and ink system as DRAW.
        // These sketches are isolated from the user's state and preset files.
        internal static DrawManager.DrawingState CreateDemoDrawing(int variant, Rect canvasBounds)
        {
            var state = new DrawManager.DrawingState { Species = DrawManager.Species.Human, Part = DrawManager.BodyPart.Torso };
            var parts = new Dictionary<DrawManager.BodyPart, List<Vector2>>();
            state.Points[DrawManager.Species.Human] = parts;
            state.Mirrored[DrawManager.Species.Human] = false;
            parts[DrawManager.BodyPart.Torso] = variant == 1
                ? Points(0,70, -120,70, -155,15, -140,-90, -55,-125, 65,-125, 145,-60, 145,35, 70,70, 0,70)
                : Points(0,70, -35,70, -35,-70, 35,-70, 35,70, 0,70);
            if (variant == 0) parts[DrawManager.BodyPart.Torso] = Points(0,32, -22,32, -22,-32, 22,-32, 22,32, 0,32);
            var head = new List<Vector2>();
            for (int i = 0; i <= 24; i++)
            {
                float angle = -Mathf.PI * .5f + i * Mathf.PI * 2 / 24f;
                head.Add(new Vector2(Mathf.Cos(angle) * 55, -15 + Mathf.Sin(angle) * 55));
            }
            var split = new Vector2(float.NaN, float.NaN);
            head.Add(split); head.Add(new Vector2(-20,-7)); head.Add(new Vector2(-20,-15));
            head.Add(split); head.Add(new Vector2(20,-7)); head.Add(new Vector2(20,-15));
            head.Add(split);
            for (int i = 0; i <= 8; i++)
            {
                float angle = Mathf.PI * (1.1f + i * .8f / 8f);
                head.Add(new Vector2(Mathf.Cos(angle) * 25, -15 + Mathf.Sin(angle) * 25));
            }
            parts[DrawManager.BodyPart.Head] = head;
            parts[DrawManager.BodyPart.LeftArm] = variant == 2 ? Points(115,0, 20,-24, -120,-20, -230,40) : Points(115,0, 20,-24);
            parts[DrawManager.BodyPart.RightArm] = variant == 2 ? Points(-115,0, -20,-24, 110,20, 225,70) : Points(-115,0, -20,-24);
            parts[DrawManager.BodyPart.LeftLeg] = variant == 0 ? Points(0,70, -35,-135, -60,-330) : Points(0,70,-45,-55);
            parts[DrawManager.BodyPart.RightLeg] = variant == 0 ? Points(0,70, 35,-135, 60,-330) : Points(0,70,45,-55);
            // Match the actual DRAW canvas as well as the ink budget: no off-canvas strokes.
            foreach (var part in parts)
                for (int i = 0; i < part.Value.Count; i++)
                {
                    Vector2 point = part.Value[i];
                    if (float.IsNaN(point.x) || float.IsNaN(point.y)) continue;
                    part.Value[i] = new Vector2(Mathf.Clamp(point.x, canvasBounds.xMin + 6, canvasBounds.xMax - 6),
                        Mathf.Clamp(point.y, canvasBounds.yMin + 6, canvasBounds.yMax - 6));
                }
            var widths = new Dictionary<DrawManager.BodyPart,List<float>>();
            foreach (var part in parts) widths[part.Key] = new List<float> { DrawManager.DefaultBrushWidth };
            state.StrokeWidths[DrawManager.Species.Human] = widths;
            return state;
        }
        private static List<Vector2> Points(params float[] xy)
        {
            var result = new List<Vector2>(xy.Length / 2);
            for (int i = 0; i < xy.Length; i += 2) result.Add(new Vector2(xy[i], xy[i + 1]));
            return result;
        }
        private void RefreshLabels()
        {
            Font font = LocalizationManager.LoadCurrentFont(DoodleRuntimeAssets.HandwrittenFont);
            foreach (var actor in actors)
            {
                actor.Label.text = LocalizedDisplayText.Prepare(LocalizationManager.T("title_demo_actor"));
                actor.Label.font = font; actor.Label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
        }
        private void ResetActor(Actor actor)
        {
            actor.Controller.ResetMotion();
            actor.Controller.transform.position = new Vector3(actor.StartX, actor.SurfaceY + 2f, 0);
            Physics2D.SyncTransforms();
            if (actor.Builder != null && actor.Builder.TryGetCameraDrawingBounds(out Bounds bounds))
                actor.Controller.transform.position += Vector3.up * (actor.SurfaceY + .08f - bounds.min.y);
            actor.Direction = 1;
        }
        private void Update()
        {
            if (!initialized || stage == null || !stage.IsTitleMode) return;
            var title = TitleSketchbookController.Active;
            bool keyboardLobby = stage.AllowsKeyboardLobbyPlay;
            bool play = !stage.IsTitlePlayInputBlocked && (keyboardLobby || title != null && !title.BlocksPlay);
            foreach (var player in stage.LocalPlayers)
            {
                if (wasPlaying && !play) player.ResetMotion();
                player.SetControlsEnabled(play);
                Vector3 position = player.transform.position;
                if (Mathf.Abs(position.x) > 8.6f || position.y < -7f || position.y > 9f)
                {
                    player.ResetMotion();
                    player.transform.position = new Vector3(-1.7f, -2.5f, 0);
                    Physics2D.SyncTransforms();
                    var builder = player.GetComponent<BodyBuilder>();
                    if (builder != null && builder.TryGetCameraDrawingBounds(out Bounds bounds))
                        player.transform.position += Vector3.up * (-4.15f - bounds.min.y);
                }
            }
            wasPlaying = play;
            for (int i = 0; i < actors.Count; i++)
            {
                var actor = actors[i]; bool visible = i >= stage.LocalPlayers.Count - 1;
                if (actor.Controller.gameObject.activeSelf != visible)
                {
                    actor.Controller.gameObject.SetActive(visible);
                    if (visible) ResetActor(actor);
                }
                if (!visible) continue;
                actor.Controller.SetControlsEnabled(play);
                float x = actor.Body.position.x;
                if (x >= actor.MaxX) actor.Direction = -1;
                if (x <= actor.MinX) actor.Direction = 1;
                bool jump = play && actor.Controller.IsGrounded && Time.unscaledTime >= actor.NextJump;
                if (jump) actor.NextJump = Time.unscaledTime + 4.5f + i * .7f;
                actor.Controller.SetScriptedInput(play ? actor.Direction * .55f : 0, jump, jump);
                if (actor.Builder != null && actor.Builder.TryGetCameraDrawingBounds(out Bounds bounds))
                {
                    actor.Label.transform.position = new Vector3(bounds.center.x, bounds.max.y + .18f, -.2f);
                    float scale = Mathf.Max(.01f, actor.Controller.transform.lossyScale.x);
                    actor.Label.transform.localScale = Vector3.one / scale;
                }
                if (actor.Body.position.y < -7 || actor.Body.position.y > 9 || Mathf.Abs(x) > 8.3f)
                    ResetActor(actor);
            }
            if (Time.unscaledTime < nextRecovery) return;
            nextRecovery = Time.unscaledTime + .5f;
            for (int i = 0; i < boxes.Count; i++)
                if (boxes[i] != null && (boxes[i].position.y < -6 || Mathf.Abs(boxes[i].position.x) > 8.3f))
                {
                    boxes[i].position = boxStarts[i]; boxes[i].linearVelocity = Vector2.zero; boxes[i].angularVelocity = 0;
                }
        }
    }
    public sealed class TitleDemoActorMarker : MonoBehaviour { }

    public sealed class TitlePlaygroundTarget : MonoBehaviour
    {
        private float availableAt;
        private Vector3 initialScale;
        private void Start() => initialScale = transform.localScale;
        private void Update()
        {
            float scale = Time.unscaledTime < availableAt ? .15f : 1f + .035f * Mathf.Sin(Time.unscaledTime * 1.7f);
            transform.localScale = Vector3.Lerp(transform.localScale, initialScale * scale, Time.unscaledDeltaTime * 9f);
        }
        private void OnTriggerEnter2D(Collider2D other)
        {
            if (Time.unscaledTime < availableAt || other.GetComponentInParent<TitleDemoActorMarker>() != null
                || other.GetComponentInParent<PlayerController2D>() == null) return;
            availableAt = Time.unscaledTime + 3f;
            GameSfx.Play(SfxId.CoinCollect);
            // Practice target feedback is deliberately not campaign/achievement progress.
        }
    }
}

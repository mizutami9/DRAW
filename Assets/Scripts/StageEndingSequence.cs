using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    internal sealed partial class StageEndingSequence : MonoBehaviour
    {
        private const float CliffEdge = 315f;
        private const float CliffTop = 20f;
        private const float ButtonX = 488f;
        private const float ButtonTop = -710f;
        private const float WalkSpeed = 112f;
        private const float WalkStart = .9f;
        private const float RocketDelay = 1.55f;
        private const float RocketFlight = 2.65f;
        private static readonly Vector2 RocketOrigin = new Vector2(ButtonX + 162f, ButtonTop - 8f);
        private static readonly Vector2 SkyShot = new Vector2(415f, 970f);
        private static readonly Color Ink = new Color(.22f, .21f, .22f);

        private sealed class Walker
        {
            public RectTransform Rect;
            public RawImage Portrait;
            public Texture2D[] Poses;
            public RectTransform LeftLeg, RightLeg;
            public float StartX, DropTime, LandTime, LandY, FootOffset;
        }

        private readonly List<Walker> walkers = new List<Walker>(4);
        private RectTransform world;
        private RectTransform buttonCap;
        private Image capArt, sky, fade, burstFlash;
        private Text thanks;
        private Action finished;
        private float startedAt, groupDropAt, impactAt;
        private bool impactPlayed, chimePlayed;

        internal static StageEndingSequence Begin(StageManager manager, Action finished)
        {
            GameBgm.PlayTitle();
            var root = new GameObject("Campaign Ending", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(manager.transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 300;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var ending = root.AddComponent<StageEndingSequence>();
            ending.Build(manager, finished);
            return ending;
        }

        private void Build(StageManager manager, Action onFinished)
        {
            finished = onFinished;
            sky = Rectangle(transform, "Notebook Sky", Vector2.zero, Vector2.zero, Color.white);
            Stretch(sky.rectTransform);
            sky.raycastTarget = true;
            world = MakeRect(transform, "Ending Camera Stage", Vector2.zero, new Vector2(1280f, 720f));
            BuildMeadow();
            BuildButton();
            BuildWalkers(manager);
            BuildFireworks();
            burstFlash = Rectangle(transform, "Diffused Firework Light", Vector2.zero, Vector2.zero, Color.clear);
            Stretch(burstFlash.rectTransform);
            thanks = MakeRect(transform, "Thank You", new Vector2(0f, -225f), new Vector2(1080f, 126f)).gameObject.AddComponent<Text>();
            thanks.font = DoodleRuntimeAssets.HandwrittenFont;
            thanks.fontSize = 71;
            thanks.fontStyle = FontStyle.Bold;
            thanks.alignment = TextAnchor.MiddleCenter;
            thanks.verticalOverflow = VerticalWrapMode.Overflow;
            thanks.raycastTarget = false;
            thanks.text = LocalizationManager.T("campaign_ending_thanks");
            fade = Rectangle(transform, "Page Transition", Vector2.zero, Vector2.zero, Color.white);
            Stretch(fade.rectTransform);
            startedAt = Time.unscaledTime;
            RenderFrame(0f, false);
        }

        private void BuildButton()
        {
            Vector2 basePosition = new Vector2(ButtonX, ButtonTop - 31f);
            Image basePlate = Rectangle(world, "Giant Button Base", basePosition, new Vector2(314f, 48f), new Color(.49f, .40f, .49f));
            DoodlePaperUi.Apply(basePlate, basePlate.color);
            Rectangle(world, "Button Base Stripe", basePosition + new Vector2(0f, -11f), new Vector2(280f, 6f), new Color(.70f, .59f, .63f));
            capArt = Rectangle(world, "Giant Button Cap", new Vector2(ButtonX, ButtonTop - 16f), new Vector2(260f, 32f), new Color(.94f, .34f, .30f));
            DoodlePaperUi.Apply(capArt, capArt.color);
            buttonCap = capArt.rectTransform;
            Rectangle(buttonCap, "Button Highlight", new Vector2(0f, 7f), new Vector2(218f, 5f), new Color(1f, .74f, .56f));
            for (int i = 0; i < 5; i++)
            {
                float x = ButtonX - 119f + i * 59.5f;
                var bolt = Rectangle(world, "Button Base Bolt", new Vector2(x, ButtonTop - 35f), new Vector2(11f, 11f), Ink);
                bolt.sprite = DoodleRuntimeAssets.CircleSprite;
            }
        }

        private void BuildWalkers(StageManager manager)
        {
            var roster = new List<PlayerController2D>(4);
            manager.GetEndingPlayers(roster);
            float landingY = ButtonTop;
            float lastStartX = -125f * (roster.Count - 1);
            groupDropAt = WalkStart + (CliffEdge - lastStartX) / WalkSpeed;
            for (int i = 0; i < roster.Count; i++)
            {
                var rect = MakeRect(world, "Ending Walker " + (i + 1), Vector2.zero, new Vector2(116f, 116f));
                Color playerColor = manager.GetClearCelebrationPlayerColor(roster[i], i);
                if (playerColor.a < .2f) playerColor = PlayerColorPalette.GetColor(i);
                var walker = new Walker { Rect = rect, StartX = -125f * i,
                    DropTime = WalkStart + (CliffEdge + 125f * i) / WalkSpeed,
                    LandTime = groupDropAt + 2.16f + i * .29f, LandY = landingY };
                BodyBuilder builder = roster[i] != null ? roster[i].GetComponent<BodyBuilder>() : null;
                var poseSource = rect.gameObject.AddComponent<ClearCharacterGraphic>();
                if (builder != null && poseSource.Capture(builder, playerColor))
                {
                    poseSource.GetEndingVerticalExtents(out walker.FootOffset, out float crown);
                    walker.Poses = new Texture2D[9];
                    walker.Poses[0] = poseSource.BakeEndingPose(0f, false);
                    for (int f = 0; f < 8; f++) walker.Poses[f + 1] = poseSource.BakeEndingPose(f * Mathf.PI / 4f, true);
                    walker.Portrait = MakeRect(rect, "Drawn Player", Vector2.zero, rect.sizeDelta).gameObject.AddComponent<RawImage>();
                    walker.Portrait.raycastTarget = false;
                    walker.Portrait.texture = walker.Poses[0];
                    landingY += crown - walker.FootOffset;
                }
                else
                {
                    BuildWalkerFallback(walker, playerColor);
                    walker.FootOffset = -39f;
                    landingY += 80f;
                }
                poseSource.enabled = false;
                walkers.Add(walker);
            }
            impactAt = walkers[walkers.Count - 1].LandTime;
        }

        private void Update() => RenderFrame(Time.unscaledTime - startedAt, true);

        private void RenderFrame(float t, bool playAudio)
        {
            if (fade == null) return;
            float afterImpact = t - impactAt;
            float press = 19f * EaseInOut(afterImpact / .36f);
            buttonCap.anchoredPosition = new Vector2(ButtonX, ButtonTop - 16f - press);
            capArt.color = Color.Lerp(new Color(.94f, .34f, .30f), new Color(1f, .59f, .37f), EaseInOut(afterImpact / .34f));
            foreach (Walker walker in walkers) AnimateWalker(walker, t, press);
            UpdateCamera(t, afterImpact);
            UpdateMeadow(t, afterImpact);
            UpdateFireworks(afterImpact, playAudio);
            if (playAudio && afterImpact >= 0f && !impactPlayed)
            {
                impactPlayed = true;
                GameSfx.Play(SfxId.ClearStampImpact, 1.25f);
            }
            if (playAudio && afterImpact > RocketDelay + RocketFlight + 3f && !chimePlayed)
            {
                chimePlayed = true;
                GameSfx.Play(SfxId.ClearCelebrationChime);
            }
            thanks.color = new Color(.20f, .25f, .49f, EaseInOut((afterImpact - 9.6f) / 1.1f));
            fade.color = new Color(.98f, .98f, .94f, Mathf.Clamp01(1f - t / .65f));
            if (afterImpact >= 17.7f) Complete();
        }

        private void AnimateWalker(Walker walker, float t, float press)
        {
            bool walking = t >= WalkStart && t < walker.DropTime;
            float phase = t * 12f;
            float x = Mathf.Min(CliffEdge, walker.StartX + WalkSpeed * Mathf.Max(0f, t - WalkStart));
            float ground = CliffTop + (walking ? Mathf.Abs(Mathf.Sin(phase)) * 5f : 0f);
            float lean = 0f;
            if (t >= walker.DropTime)
            {
                float lead = EaseInOut((t - walker.DropTime) / Mathf.Max(.65f, groupDropAt - walker.DropTime));
                float dive = Mathf.Clamp01((t - groupDropAt) / (walker.LandTime - groupDropAt));
                // The lead slips off the grass before the camera commits to the group dive.
                float hangingY = CliffTop - 122f * lead;
                x = Mathf.Lerp(CliffEdge + lead * 78f, ButtonX, EaseInOut(dive));
                ground = Mathf.Lerp(hangingY, walker.LandY - press, dive * dive);
                lean = -31f * Mathf.Sin(Mathf.PI * Mathf.Min(.99f, (lead * .28f + dive * .72f))) * (1f - dive);
            }
            walker.Rect.anchoredPosition = new Vector2(x, ground - walker.FootOffset);
            walker.Rect.localRotation = Quaternion.Euler(0f, 0f, lean);
            if (walker.Portrait != null)
                walker.Portrait.texture = walker.Poses[walking ? 1 + Mathf.FloorToInt(phase * 4f / Mathf.PI) % 8 : 0];
            else
            {
                float stride = walking ? Mathf.Sin(phase) * 21f : 0f;
                walker.LeftLeg.localRotation = Quaternion.Euler(0f, 0f, stride - 12f);
                walker.RightLeg.localRotation = Quaternion.Euler(0f, 0f, 12f - stride);
            }
        }

        private void UpdateCamera(float t, float afterImpact)
        {
            float travel = EaseInOut((t - .55f) / (groupDropAt - .55f));
            Vector2 eye = new Vector2(Mathf.Lerp(-193f, 324f, travel), 110f);
            float zoom = 1.06f;
            if (t >= groupDropAt)
            {
                float descent = EaseInOut((t - groupDropAt) / 2.30f);
                eye = Vector2.Lerp(new Vector2(324f, 110f), new Vector2(ButtonX + 12f, ButtonTop + 137f), descent);
                zoom = Mathf.Lerp(1.06f, 1.12f, descent);
            }
            if (afterImpact >= RocketDelay)
            {
                float ascent = Mathf.Clamp01((afterImpact - RocketDelay) / RocketFlight);
                Vector2 guided = FirstRocketPosition(ascent);
                Vector2 fromButton = new Vector2(ButtonX + 12f, ButtonTop + 137f);
                Vector2 follow = guided + Vector2.up * (133f * (1f - ascent));
                eye = Vector2.Lerp(fromButton, follow, EaseInOut(ascent * 3f));
                eye = Vector2.Lerp(eye, SkyShot, EaseInOut((ascent - .67f) / .33f));
                zoom = Mathf.Lerp(1.12f, 1.02f, ascent);
            }
            world.localScale = Vector3.one * zoom;
            world.anchoredPosition = -eye * zoom;
        }

        private static Vector2 FirstRocketPosition(float ascent)
            => Vector2.Lerp(RocketOrigin, SkyShot, ascent * (.45f + .55f * ascent));

        private void Complete()
        {
            Action action = finished;
            finished = null;
            action?.Invoke();
        }

        private void OnDestroy()
        {
            foreach (Walker walker in walkers)
                if (walker.Poses != null)
                    foreach (Texture2D pose in walker.Poses)
                    {
                        if (pose == null) continue;
                        if (Application.isPlaying) Destroy(pose);
                        else DestroyImmediate(pose);
                    }
        }

        private static void BuildWalkerFallback(Walker walker, Color color)
        {
            Image head = Rectangle(walker.Rect, "Pencil Head", new Vector2(0f, 25f), new Vector2(30f, 30f), color);
            head.sprite = DoodleRuntimeAssets.CircleSprite;
            Mark(walker.Rect, "Pencil Body", new Vector2(0f, 15f), new Vector2(0f, -12f), 8f, color);
            Mark(walker.Rect, "Pencil Arms", new Vector2(-18f, 2f), new Vector2(19f, 7f), 5f, color);
            walker.LeftLeg = FallbackLeg(walker.Rect, -4f, color);
            walker.RightLeg = FallbackLeg(walker.Rect, 4f, color);
        }

        private static RectTransform FallbackLeg(Transform parent, float x, Color color)
        {
            var joint = MakeRect(parent, "Leg Joint", new Vector2(x, -10f), Vector2.zero);
            Rectangle(joint, "Pencil Leg", new Vector2(0f, -14f), new Vector2(6f, 30f), color);
            return joint;
        }

        private static float EaseInOut(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

        private static RectTransform MakeRect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Image Rectangle(Transform parent, string name, Vector2 position, Vector2 size, Color tint)
        {
            Image image = MakeRect(parent, name, position, size).gameObject.AddComponent<Image>();
            image.color = tint;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform Mark(Transform parent, string name, Vector2 from, Vector2 to, float width, Color color)
        {
            var mark = Rectangle(parent, name, (from + to) * .5f, new Vector2(width, Vector2.Distance(from, to)), color);
            mark.rectTransform.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.up, to - from));
            return mark.rectTransform;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    internal sealed partial class StageEndingSequence
    {
        private sealed class Firework
        {
            public RectTransform Rocket;
            public RectTransform Ignition;
            public Image[] Trail;
            public CanvasGroup Burst;
            public RectTransform[] Sparks;
            public Vector2 Center;
            public float Launch, Flight, Radius, Angle;
            public bool Played;
        }

        private static readonly Color[] FireworkColors =
        {
            new Color(.89f, .24f, .39f), new Color(.16f, .52f, .91f), new Color(.98f, .55f, .12f),
            new Color(.57f, .33f, .80f), new Color(.16f, .69f, .47f), new Color(.92f, .30f, .54f)
        };
        private readonly List<Firework> fireworks = new List<Firework>(8);

        private void BuildFireworks()
        {
            MakeFirework(0, Vector2.zero, RocketDelay, RocketFlight, 262f);
            MakeFirework(1, new Vector2(-365f, 46f), 3.1f, 2.4f, 192f);
            MakeFirework(2, new Vector2(373f, 39f), 3.6f, 2.55f, 207f);
            MakeFirework(3, new Vector2(-125f, 112f), 4.6f, 2.7f, 205f);
            MakeFirework(4, new Vector2(255f, -70f), 5.2f, 2.95f, 219f);
            MakeFirework(5, new Vector2(-343f, -68f), 6.2f, 2.7f, 195f);
            MakeFirework(6, new Vector2(355f, 91f), 7.1f, 2.7f, 214f);
            MakeFirework(7, new Vector2(0f, 44f), 8.4f, 2.6f, 281f);
        }

        private void MakeFirework(int index, Vector2 offset, float delay, float flight, float radius)
        {
            Color ink = FireworkColors[index % FireworkColors.Length];
            Color light = Color.Lerp(ink, new Color(1f, .93f, .53f), .6f);
            Vector2 center = SkyShot + offset;
            var rocket = MakeRect(world, "Pencil Rocket", RocketOrigin, Vector2.zero);
            var trail = new Image[16];
            for (int i = trail.Length - 1; i >= 0; i--)
                trail[i] = Oval(rocket, "Falling Ember", Vector2.zero, Vector2.one, Color.clear).GetComponent<Image>();

            var ignition = MakeRect(rocket, "Burning Fuse", new Vector2(0f, -12f), Vector2.zero);
            Oval(ignition, "Amber Halo", new Vector2(0f, -6f), new Vector2(49f, 48f), new Color(1f, .64f, .16f, .16f));
            Oval(ignition, "Outer Flame", new Vector2(0f, -9f), new Vector2(16f, 39f), new Color(1f, .47f, .08f, .90f));
            Oval(ignition, "Inner Flame", new Vector2(0f, -5f), new Vector2(10f, 25f), new Color(1f, .90f, .43f));
            Oval(ignition, "White Hot Core", new Vector2(0f, -1f), new Vector2(6f, 14f), new Color(1f, .99f, .84f));

            Oval(rocket, "Shell Ink Outline", Vector2.zero, new Vector2(32f, 33f), new Color(.31f, .20f, .22f));
            Oval(rocket, "Warm Paper Shell", new Vector2(0f, 1f), new Vector2(27f, 27f), Color.Lerp(ink, new Color(.87f, .60f, .34f), .78f));
            Oval(rocket, "Shell Paper Wrap", new Vector2(0f, -2f), new Vector2(27f, 10f), new Color(.98f, .77f, .43f));
            Mark(rocket, "Wrap Pencil Seam", new Vector2(-11f, -3f), new Vector2(11f, -3f), 1.6f, new Color(.54f, .32f, .24f, .85f));
            Oval(rocket, "Paper Highlight", new Vector2(-5f, 7f), new Vector2(10f, 5f), new Color(1f, .89f, .60f, .82f));
            var bouquet = MakeRect(world, "Firework Burst " + (index + 1), center, Vector2.zero);
            var firework = new Firework { Rocket = rocket, Burst = bouquet.gameObject.AddComponent<CanvasGroup>(),
                Ignition = ignition, Trail = trail,
                Center = center, Flight = flight, Launch = delay, Radius = radius, Angle = index * .39f,
                Sparks = new RectTransform[index == 0 || index == 7 ? 54 : 38] };
            for (int i = 0; i < firework.Sparks.Length; i++)
            {
                bool outer = i % 3 != 0;
                Color pigment = outer ? ink : light;
                var spark = MakeRect(bouquet, "Crayon Spark", Vector2.zero, Vector2.zero);
                Oval(spark, "Pencil flare", new Vector2(0f, -14f), new Vector2(outer ? 6.5f : 5f, outer ? 54f : 34f),
                    new Color(pigment.r, pigment.g, pigment.b, .72f));
                Oval(spark, "Spark tip", new Vector2(0f, 9f), new Vector2(outer ? 9f : 7f, outer ? 17f : 11f), pigment);
                firework.Sparks[i] = spark;
            }
            fireworks.Add(firework);
        }

        private void UpdateFireworks(float elapsed, bool playAudio)
        {
            float flash = 0f;
            for (int index = 0; index < fireworks.Count; index++)
            {
                Firework firework = fireworks[index];
                float flightTime = elapsed - firework.Launch;
                bool flying = flightTime >= 0f && flightTime < firework.Flight;
                firework.Rocket.gameObject.SetActive(flying);
                if (flying)
                {
                    float fraction = flightTime / firework.Flight;
                    Vector2 launch = RocketOrigin + new Vector2(index % 2 == 0 ? 0f : -320f, 0f);
                    firework.Rocket.anchoredPosition = index == 0 ? FirstRocketPosition(fraction)
                        : Vector2.Lerp(launch, firework.Center, fraction * (.45f + .55f * fraction));
                    firework.Rocket.localRotation = Quaternion.Euler(0f, 0f,
                        Vector2.SignedAngle(Vector2.up, firework.Center - launch));
                    AnimateShellTrail(firework, flightTime, index);
                }
                float burstTime = flightTime - firework.Flight;
                const float hangTime = 4.35f;
                bool lit = burstTime >= 0f && burstTime < hangTime;
                firework.Burst.gameObject.SetActive(lit);
                if (!lit) continue;
                if (playAudio && !firework.Played)
                {
                    firework.Played = true;
                    GameSfx.Play(SfxId.BombExplosion, index == 0 || index == fireworks.Count - 1 ? 1.2f : .66f);
                }
                flash = Mathf.Max(flash, .17f * Mathf.Exp(-burstTime * 12f));
                float spread = 1f - Mathf.Exp(-burstTime * 2.1f);
                float remaining = 1f - EaseInOut((burstTime - 1.15f) / (hangTime - 1.15f));
                firework.Burst.alpha = remaining;
                for (int i = 0; i < firework.Sparks.Length; i++)
                {
                    RectTransform spark = firework.Sparks[i];
                    float angle = firework.Angle + i * 2f * Mathf.PI / firework.Sparks.Length;
                    Vector2 outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    float ring = i % 3 == 0 ? .61f : .84f + .04f * (i % 6);
                    spark.anchoredPosition = outward * (firework.Radius * ring * spread) + Vector2.down * (burstTime * burstTime * 3.7f);
                    spark.localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg - 90f);
                    float twinkle = .84f + .16f * Mathf.Sin(burstTime * 19f + i * 1.9f);
                    spark.localScale = Vector3.one * Mathf.Min(1f, burstTime * 8f) * Mathf.Lerp(.54f, 1.1f, remaining) * twinkle;
                }
            }
            burstFlash.color = new Color(1f, .96f, .80f, flash);
        }

        private static void AnimateShellTrail(Firework firework, float seconds, int index)
        {
            float pulse = .9f + .1f * Mathf.Sin(seconds * 36f + index);
            firework.Ignition.localScale = new Vector3(pulse, 1.1f + .16f * Mathf.Sin(seconds * 29f), 1f);
            for (int i = 0; i < firework.Trail.Length; i++)
            {
                Image ember = firework.Trail[i];
                float age = Mathf.Repeat(seconds * 2.65f + i / (float)firework.Trail.Length, 1f);
                float side = Mathf.Sin(i * 2.4f + index);
                float distance = 19f + age * (60f + i % 5 * 8f) + age * age * 28f;
                float spread = side * (2f + 27f * age);
                float heat = (1f - age) * Mathf.Clamp01((seconds - age / 2.65f) * 22f);
                ember.rectTransform.anchoredPosition = new Vector2(spread, -distance);
                ember.rectTransform.sizeDelta = Vector2.Lerp(new Vector2(3f, 4f), new Vector2(7f, 15f), heat);
                ember.rectTransform.localRotation = Quaternion.Euler(0f, 0f, side * age * 40f);
                var color = Color.Lerp(new Color(.89f, .27f, .07f), new Color(1f, .94f, .54f), heat);
                color.a = heat;
                ember.color = color;
            }
        }
    }
}

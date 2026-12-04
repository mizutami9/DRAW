using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    internal sealed partial class StageEndingSequence
    {
        private sealed class MovingDecoration
        {
            public RectTransform Rect;
            public Vector2 Origin;
            public float Speed, Phase, Height, Sway;
            public bool Drifts, Flaps;
        }

        private readonly Dictionary<string, Sprite> scenerySprites = new Dictionary<string, Sprite>();
        private readonly List<MovingDecoration> movingScenery = new List<MovingDecoration>();
        private RectTransform distanceLayer;
        private RectTransform plane, paperPlane, balloon;

        private void BuildMeadow()
        {
            for (int i = 0; i < 59; i++)
                Rectangle(world, "Notebook blue rule", new Vector2(0f, -900f + i * 46f),
                    new Vector2(4800f, 1.35f), new Color(.39f, .68f, .79f, .23f));
            Rectangle(world, "Notebook red margin", new Vector2(-1030f, 450f), new Vector2(2f, 3300f),
                new Color(.88f, .45f, .43f, .24f));
            distanceLayer = MakeRect(world, "Far meadow and clouds", Vector2.zero, Vector2.zero);
            Art(distanceLayer, "sun", new Vector2(-655, 325), new Vector2(178, 170), new Color(1f, 1f, .9f, .8f));
            for (int i = 0; i < 5; i++)
            {
                float x = -1060f + 485f * i;
                Art(distanceLayer, "mountain", new Vector2(x, -55f + (i % 3) * 40f), new Vector2(650f, 260f), new Color(.56f, .77f, .65f, .42f));
                Oval(distanceLayer, "Distant hill", new Vector2(x + 142f, -209f + 21f * (i % 2)),
                    new Vector2(935f, 354f), new Color(.67f, .82f, .58f, .76f));
                Oval(distanceLayer, "Distant low hill", new Vector2(x - 72f, -505f),
                    new Vector2(900f, 345f), new Color(.78f, .86f, .67f, .55f));
            }
            for (int i = 0; i < 18; i++)
            {
                float x = -1160f + (i % 5) * 484f + (i / 5 % 2) * 240f;
                float y = 226f + 305f * (i / 5) + (i % 3) * 55f;
                var cloud = Art(distanceLayer, "cloud", new Vector2(x, y), new Vector2(189f + i % 3 * 54f, 94f + i % 3 * 18f),
                    new Color(.88f, .98f, 1f, .55f));
                Drift(cloud, new Vector2(x, y), 12f + i % 4 * 4f, i, 5f);
            }

            for (int i = 0; i < 8; i++)
            {
                float x = -1120f + 350f * i;
                Art(distanceLayer, "tree", new Vector2(x, -105f - (i % 2) * 114f), new Vector2(163f, 207f),
                    new Color(.78f, .91f, .69f, .62f));
            }

            var dirt = Rectangle(world, "Cliff earth", new Vector2(-572.5f, -368f), new Vector2(1775f, 776f),
                new Color(.78f, .66f, .52f));
            DoodlePaperUi.Apply(dirt, dirt.color);
            var bank = Rectangle(world, "Grassy bank", new Vector2(-572.5f, -34f), new Vector2(1775f, 110f),
                new Color(.68f, .80f, .42f));
            DoodlePaperUi.Apply(bank, bank.color);
            for (int i = 0; i < 14; i++)
            {
                float x = -1110f + i * 108f;
                Oval(world, "Broken grass edge", new Vector2(x, -63f - (i % 3) * 13f),
                    new Vector2(134f, 62f + (i % 4) * 12f), new Color(.67f, .79f, .40f, .9f));
            }
            var valley = Rectangle(world, "Valley meadow", new Vector2(440f, -1033f), new Vector2(3200f, 552f),
                new Color(.69f, .81f, .48f));
            DoodlePaperUi.Apply(valley, valley.color);
            Rectangle(world, "Cliff turf lip", new Vector2(-572.5f, CliffTop), new Vector2(1775f, 5f), new Color(.31f, .48f, .24f));
            Rectangle(world, "Valley turf lip", new Vector2(440f, -756f), new Vector2(3200f, 5f), new Color(.36f, .52f, .26f));
            for (int i = 0; i < 38; i++)
            {
                float x = -1050f + (i * 131 % 1320);
                float y = -119f - (i * 79 % 591);
                Mark(world, "Cliff pencil strata", new Vector2(x, y), new Vector2(x + 22f + i % 7 * 7f, y + 6f + i % 4 * 5f),
                    2.1f + i % 2, new Color(.44f, .34f, .31f, .23f));
            }
            PlantMeadow(-1180f, CliffEdge - 14f, CliffTop, 42);
            PlantMeadow(-540f, 1400f, -755f, 36);
            Art(world, "tree", new Vector2(-855f, 125f), new Vector2(211f, 252f), new Color(.92f, .95f, .81f, .94f));
            Art(world, "tree", new Vector2(-479f, 101f), new Vector2(159f, 206f), new Color(.90f, .94f, .77f, .85f));
            Art(world, "tree", new Vector2(1010f, -625f), new Vector2(211f, 282f), Color.white);

            plane = Art(world, "airplane", Vector2.zero, new Vector2(183f, 105f), Color.white);
            paperPlane = Art(world, "paper-airplane", Vector2.zero, new Vector2(96f, 65f), new Color(1f, .95f, .90f));
            balloon = Art(world, "hot-air-balloon", Vector2.zero, new Vector2(114f, 166f), new Color(1f, .98f, .89f, .86f));
            for (int i = 0; i < 14; i++)
            {
                var origin = i < 8 ? new Vector2(-590f + 124f * i, 50f + (i % 3) * 29f)
                    : new Vector2(250f + 133f * (i - 8), -658f + (i % 4) * 29f);
                var butterfly = Art(world, "butterfly", origin, new Vector2(44f + i % 3 * 11f, 41f + i % 3 * 8f),
                    Color.Lerp(Color.white, i % 2 == 0 ? new Color(.96f, .86f, 1f) : new Color(1f, .91f, .62f), .7f));
                movingScenery.Add(new MovingDecoration { Rect = butterfly, Origin = origin, Phase = i * 1.64f,
                    Height = 18f + 4f * (i % 3), Speed = .95f + .2f * (i % 4), Sway = 36f + (i % 4) * 14f, Flaps = true });
            }
        }

        private void PlantMeadow(float left, float right, float ground, int count)
        {
            string[] flowers = { "flower", "tulip", "sunflower", "four-leaf-clover", "mushroom" };
            for (int i = 0; i < count; i++)
            {
                float x = Mathf.Lerp(left, right, i / (float)(count - 1)) + (i % 3 - 1) * 13f;
                float height = 14f + (i * 17 % 19);
                Color green = i % 2 == 0 ? new Color(.30f, .56f, .25f, .8f) : new Color(.48f, .67f, .27f, .87f);
                var tuft = MakeRect(world, "Breeze grass tuft", new Vector2(x, ground + 1f), Vector2.zero);
                for (int blade = 0; blade < 3; blade++)
                    Mark(tuft, "Grass blade", new Vector2((blade - 1) * 4f, 0f),
                        new Vector2((blade - 1) * 11f + 2f, height - Mathf.Abs(blade - 1) * 6f), 3.2f, green);
                movingScenery.Add(new MovingDecoration { Rect = tuft, Origin = tuft.anchoredPosition,
                    Phase = i * .44f, Speed = 1.7f, Sway = 6f });
                if (i % 2 != 0) continue;
                float size = 34f + (i * 13 % 43);
                var flower = Art(world, flowers[i / 2 % flowers.Length], new Vector2(x + 6f, ground + size * .43f),
                    new Vector2(size * .85f, size), new Color(1f, .99f, .92f, .94f));
                movingScenery.Add(new MovingDecoration { Rect = flower, Origin = flower.anchoredPosition,
                    Phase = i * .71f, Speed = 1.6f, Sway = 4f });
            }
        }

        private void Drift(RectTransform rect, Vector2 start, float speed, float phase, float height)
        {
            movingScenery.Add(new MovingDecoration { Rect = rect, Origin = start, Speed = speed,
                Phase = phase, Height = height, Drifts = true });
        }

        private void UpdateMeadow(float t, float afterImpact)
        {
            distanceLayer.anchoredPosition = -world.anchoredPosition * .105f;
            sky.color = Color.Lerp(new Color(.92f, .97f, .93f), new Color(.78f, .85f, .95f),
                EaseInOut((afterImpact - RocketDelay) / RocketFlight));
            plane.anchoredPosition = new Vector2(696f - Mathf.Repeat(124f * t, 2140f), 292f + Mathf.Sin(t * .94f) * 30f);
            plane.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * .94f) * 6f);
            paperPlane.anchoredPosition = new Vector2(-627f + Mathf.Repeat(151f * t, 2250f), 194f + Mathf.Sin(t * .84f + 1f) * 60f);
            paperPlane.localRotation = Quaternion.Euler(0, 0, Mathf.Cos(t * .84f + 1f) * 13f);
            balloon.anchoredPosition = new Vector2(760f - t * 16f, 579f + t * 15f + Mathf.Sin(t) * 13f);
            foreach (MovingDecoration item in movingScenery)
            {
                float phase = t * item.Speed + item.Phase;
                if (item.Drifts)
                {
                    item.Rect.anchoredPosition = item.Origin + new Vector2(t * item.Speed, Mathf.Sin(t + item.Phase) * item.Height);
                }
                else if (item.Flaps)
                {
                    item.Rect.anchoredPosition = item.Origin + new Vector2(Mathf.Sin(phase) * item.Sway,
                        Mathf.Sin(phase * 1.4f) * item.Height);
                    item.Rect.localScale = new Vector3(.48f + .52f * Mathf.Abs(Mathf.Sin(t * 22f + item.Phase)), 1f, 1f);
                    item.Rect.localRotation = Quaternion.Euler(0, 0, Mathf.Cos(phase) * 25f);
                }
                else item.Rect.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(phase) * item.Sway);
            }
        }

        private RectTransform Art(Transform parent, string name, Vector2 position, Vector2 size, Color tint)
        {
            if (!scenerySprites.TryGetValue(name, out Sprite sprite))
                scenerySprites[name] = sprite = Resources.Load<Sprite>("StageDecorations/CrayonSet/" + name);
            Image image = Rectangle(parent, name, position, size, tint);
            image.sprite = sprite;
            image.enabled = sprite != null;
            image.preserveAspect = true;
            return image.rectTransform;
        }

        private static RectTransform Oval(Transform parent, string name, Vector2 position, Vector2 size, Color tint)
        {
            Image image = Rectangle(parent, name, position, size, tint);
            image.sprite = DoodleRuntimeAssets.CircleSprite;
            return image.rectTransform;
        }
    }
}

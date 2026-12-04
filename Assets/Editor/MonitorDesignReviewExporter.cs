using System;
using System.IO;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public static class MonitorDesignReviewExporter
    {
        private const BindingFlags F = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly Type Visuals = typeof(StageManager).Assembly.GetType("DrawBody.Prototype.DoodleMonitorVisuals");
        private static Font font;
        public static void Run()
        {
            string output = "Artifacts/CameraReview";
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-camera-review-output") output = args[i + 1];
            Directory.CreateDirectory(output);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Runtime monitor A review");
            RenderTexture target = null;
            Texture2D capture = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Yomogi-Regular.ttf");
                var camera = root.AddComponent<Camera>();
                camera.orthographic = true; camera.orthographicSize = 7f;
                camera.aspect = 16f / 9f; camera.backgroundColor = new Color32(239, 235, 214, 255);
                camera.clearFlags = CameraClearFlags.SolidColor; root.transform.position = new Vector3(0f, 0f, -10f);
                Transform wide = Board(root, new Vector2(0f, 4.5f), new Vector2(22f, 2.5f));
                Label(wide, "Main", new Vector2(-6f, .25f), "ROUND 2 / 3", .14f);
                Label(wide, "Timer", new Vector2(6f, .25f), "00:42.7", .18f);
                Label(wide, "Progress", new Vector2(0f, -.65f), "COIN 541 / 1100", .095f);
                Transform left = Board(root, new Vector2(-6f, .35f), new Vector2(10f, 4.2f));
                Label(left, "Main", new Vector2(0f, .8f), "COIN RUSH", .14f);
                Label(left, "Timer", new Vector2(0f, -.15f), "00:59.8", .2f);
                Label(left, "Progress", new Vector2(0f, -1.1f), "541 / 1100", .12f);
                Transform right = Board(root, new Vector2(6f, .35f), new Vector2(10f, 4.2f));
                Label(right, "Localized title", new Vector2(0f, .9f), "\u4ef2\u9593\u3068\u5354\u529b\u3057\u3088\u3046", .1f);
                Label(right, "Localized status", new Vector2(0f, -.2f), "\u6e96\u5099\u5b8c\u4e86 3 / 4", .12f);
                Label(right, "Progress", new Vector2(0f, -1.1f), "FISH 6 / 9", .12f);
                Transform hp = Board(root, new Vector2(0f, -4.1f), new Vector2(22f, 2.5f));
                Label(hp, "HP", new Vector2(0f, .45f), "CRAYON KING    HP 60 / 100", .14f);
                Visuals.GetMethod("AddHealthTrack", F).Invoke(null,
                    new object[] { hp, new Vector2(0f, -.55f), new Vector2(19f, .5f), 4, 7 });
                var fill = new GameObject("HP Fill"); fill.transform.SetParent(hp, false);
                fill.transform.localPosition = new Vector3(-3.8f, -.55f, -.05f);
                fill.transform.localScale = new Vector3(11.4f, .4f, 1f);
                var sprite = fill.AddComponent<SpriteRenderer>();
                var texture = Texture2D.whiteTexture;
                sprite.sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), Vector2.one * .5f, texture.width);
                sprite.color = new Color32(112, 238, 250, 255); sprite.sortingOrder = 7;
                foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>())
                    if (component.GetType().Name == "DoodleMonitorTextReadability")
                        component.GetType().GetMethod("LateUpdate", F).Invoke(component, null);
                target = new RenderTexture(1920, 1080, 24); target.Create();
                camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                capture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                capture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); capture.Apply();
                File.WriteAllBytes(Path.Combine(output, "monitor-A-runtime.png"), capture.EncodeToPNG());
                Debug.Log("[MONITOR DESIGN REVIEW] Exported runtime A casing, LED text, localized font and HP cells.");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(root);
                if (capture != null) Object.DestroyImmediate(capture);
                if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            }
        }
        private static Transform Board(GameObject root, Vector2 center, Vector2 size)
        {
            var board = new GameObject("A monitor"); board.transform.SetParent(root.transform, false);
            board.transform.position = new Vector3(center.x, center.y, 0f);
            Visuals.GetMethod("Build", F).Invoke(null, new object[] { board.transform, size, 1 });
            return board.transform;
        }
        private static void Label(Transform parent, string name, Vector2 center, string value, float size)
        {
            var label = new GameObject(name); label.transform.SetParent(parent, false);
            label.transform.localPosition = new Vector3(center.x, center.y, -.1f);
            var text = label.AddComponent<TextMesh>(); text.font = font; text.fontSize = 64;
            text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
            text.characterSize = size; text.color = new Color32(112, 238, 250, 255); text.text = value;
            var renderer = text.GetComponent<MeshRenderer>(); renderer.sharedMaterial = font.material; renderer.sortingOrder = 10;
        }
    }
}

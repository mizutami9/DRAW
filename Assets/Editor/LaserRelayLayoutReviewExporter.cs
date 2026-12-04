using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class LaserRelayLayoutReviewExporter
    {
        private const string Pending = "PICO.LaserRelayLayoutReview";
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static LaserRelayLayoutReviewExporter() => EditorApplication.playModeStateChanged += OnPlayMode;
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
        private static void OnPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            try
            {
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-laser-review-check") >= 0)
                    LaserRelayLayoutRegression.RunChecks();
                Export(); EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }
        private static void Export()
        {
            string directory = Path.GetFullPath("Artifacts/14-3-layout-review");
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-laser-review-output") directory = Path.GetFullPath(args[i + 1]);
            Directory.CreateDirectory(directory);
            StageData data = JsonUtility.FromJson<StageData>(Resources.Load<TextAsset>("Stages/14-1").text);
            Font font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Yomogi-Regular.ttf");
            Texture2D overview = new Texture2D(2400, 1600, TextureFormat.RGB24, false);
            StringBuilder report = new StringBuilder("14-3: actual runtime generation from saved stage JSON.\n"
                + "P1-P4 mark spawn coordinates only; no character colliders or reflected solution paths are fabricated.\n");
            for (int count = 1; count <= 4; count++)
            {
                Texture2D playerSheet = new Texture2D(1600, 2400, TextureFormat.RGB24, false);
                for (int round = 1; round <= 3; round++)
                {
                    GameObject root = new GameObject($"Laser Review P{count} R{round}");
                    StageObjectFactory factory = root.AddComponent<StageObjectFactory>();
                    factory.ConfigureStageVisualTheme("14-1", root.transform);
                    GameObject loaderObject = new GameObject("Review Saved Data");
                    loaderObject.SetActive(false);
                    loaderObject.transform.SetParent(root.transform, false);
                    StageLoader loader = loaderObject.AddComponent<StageLoader>();
                    Set(loader, "<CurrentStageData>k__BackingField", data);
                    StageLaserRelayController relay = root.AddComponent<StageLaserRelayController>();
                    Set(relay, "stageLoader", loader);
                    Set(relay, "factory", factory);
                    Set(relay, "playerCount", count);
                    Set(relay, "round", round);
                    Set(relay, "remaining", round * 60f);
                    Set(relay, "previewIndex", round - 1);
                    Call(relay, "BuildArena");
                    Call(relay, "RefreshMonitor");
                    factory.CreateFactoryStageBackdrop("14-1", data.objects, root.transform);
                    foreach (ThemedBackdropAmbientAnimator ambient in root.GetComponentsInChildren<ThemedBackdropAmbientAnimator>())
                        Call(ambient, "Update");
                    Physics2D.SyncTransforms();
                    Call(relay, "TraceAllBeams");
                    IList spawns = (IList)Get(relay, "relaySpawnPositions");
                    if (spawns.Count != count || ((IList)Get(relay, "beams")).Count != round
                        || ((IList)Get(relay, "goals")).Count != round)
                        throw new Exception($"Unexpected layout count P{count} R{round}");
                    for (int i = 0; i < spawns.Count; i++) MarkSpawn(root.transform, font, (Vector2)spawns[i], i);
                    MarkLiftRanges(root.transform, font, (IList)Get(relay, "authoredLifts"));
                    Label(root.transform, font, $"14-3   {count}人 / ステージ{round}   レーザー{round}本 / {round * 60}秒   広さ1.2倍",
                        new Vector3(-23.16f, 14.64f, -1f), .144f, TextAnchor.UpperLeft);
                    Label(root.transform, font, "P1-P4: 開始位置 / 橙の点線: リフトの範囲（足場上面のY座標） / レーザー: 反射前",
                        new Vector3(-23.16f, -10.56f, -1f), .085f, TextAnchor.UpperLeft);
                    GameObject cameraObject = new GameObject("Review Camera");
                    cameraObject.transform.SetParent(root.transform, false);
                    Camera camera = cameraObject.AddComponent<Camera>();
                    camera.orthographic = true;
                    camera.orthographicSize = 11.7f * StageLaserRelayController.SpatialScale;
                    camera.transform.position = new Vector3(3f * StageLaserRelayController.SpatialScale,
                        1.6f * StageLaserRelayController.SpatialScale, -10f);
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.94f, .96f, .92f);
                    Texture2D full = Capture(camera, 1600, 800);
                    File.WriteAllBytes(Path.Combine(directory, $"p{count}-stage{round}.png"), full.EncodeToPNG());
                    playerSheet.SetPixels(0, (3 - round) * 800, 1600, 800, full.GetPixels());
                    Object.DestroyImmediate(full);
                    Texture2D tile = Capture(camera, 800, 400);
                    overview.SetPixels((round - 1) * 800, (4 - count) * 400, 800, 400, tile.GetPixels());
                    Object.DestroyImmediate(tile);
                    report.AppendLine($"\n{count} players / stage {round} / {round * 60}s");
                    foreach (string field in new[] { "relaySpawnPositions", "authoredBeamOrigins", "authoredGoalPositions" })
                        foreach (Vector2 position in (IList)Get(relay, field)) report.AppendLine($"  {field}: {position}");
                    foreach (string field in new[] { "authoredWalls", "authoredPassThroughFloors", "authoredJumpPads", "authoredLifts" })
                        foreach (StageObjectData item in (IList)Get(relay, field))
                        {
                            report.AppendLine($"  {field}: {item.objectId} / {item.type} / position={item.position} / size={item.size} / angle={item.rotation}");
                            if (field == "authoredLifts") report.AppendLine($"    Surface Y: MIN={item.position.y + item.size.y * .5f:F3} MAX={item.position.y + item.size.y * .5f + item.actionStrength:F3} / speed={item.movementSpeed}");
                        }
                    Object.DestroyImmediate(root);
                }
                playerSheet.Apply();
                File.WriteAllBytes(Path.Combine(directory, $"{count}-players-all-stages.png"), playerSheet.EncodeToPNG());
                Object.DestroyImmediate(playerSheet);
            }
            overview.Apply();
            File.WriteAllBytes(Path.Combine(directory, "overview-layouts.png"), overview.EncodeToPNG());
            Object.DestroyImmediate(overview);
            File.WriteAllText(Path.Combine(directory, "layout-coordinates.txt"), report.ToString(), Encoding.UTF8);
            WriteHtml(directory);
            Debug.Log("[LASER REVIEW] Exported 12 runtime layouts to " + directory);
        }
        private static void MarkSpawn(Transform root, Font font, Vector2 position, int index)
        {
            Color[] colors = { new Color(.9f,.1f,.12f), new Color(.08f,.35f,.92f), new Color(.12f,.55f,.24f), new Color(.63f,.18f,.8f) };
            GameObject marker = new GameObject("Review spawn P" + (index + 1));
            marker.transform.SetParent(root, false);
            marker.transform.position = position;
            SpriteRenderer dot = marker.AddComponent<SpriteRenderer>();
            dot.sprite = CircleSprite();
            dot.color = colors[index]; dot.sortingOrder = 500;
            marker.transform.localScale = Vector3.one * .28f;
            GameObject badge = new GameObject("Spawn label background");
            badge.transform.SetParent(root, false);
            badge.transform.position = position + Vector2.up * .85f;
            badge.transform.localScale = Vector3.one * 1.15f;
            SpriteRenderer paper = badge.AddComponent<SpriteRenderer>();
            paper.sprite = CircleSprite(); paper.color = colors[index]; paper.sortingOrder = 501;
            TextMesh label = Label(root, font, "P" + (index + 1), position + Vector2.up * .85f, .095f, TextAnchor.MiddleCenter);
            label.color = Color.white;
        }
        private static void MarkLiftRanges(Transform root, Font font, IList lifts)
        {
            int index = 0;
            foreach (StageObjectData lift in lifts)
            {
                index++;
                float min = lift.position.y + lift.size.y * .5f;
                float max = min + lift.actionStrength;
                float left = lift.position.x - lift.size.x * .5f;
                float right = lift.position.x + lift.size.x * .5f;
                Dashes(root, new Vector2(left,min), new Vector2(left,max));
                Dashes(root, new Vector2(right,min), new Vector2(right,max));
                Dashes(root, new Vector2(left,min), new Vector2(right,min));
                Dashes(root, new Vector2(left,max), new Vector2(right,max));
                TextMesh upper = Label(root,font,$"L{index} MAX {max:F2}",new Vector3(lift.position.x,max+.15f,-1),.105f,TextAnchor.LowerCenter);
                TextMesh lower = Label(root,font,$"L{index} MIN {min:F2}",new Vector3(lift.position.x,min-1.15f,-1),.105f,TextAnchor.UpperCenter);
                upper.color = lower.color = new Color(.55f,.19f,.015f);
            }
        }
        private static void Dashes(Transform root, Vector2 start, Vector2 end)
        {
            float length = Vector2.Distance(start,end);
            for(float offset=0;offset<length;offset+=.48f)
            {
                GameObject obj=new GameObject("Review lift range"); obj.transform.SetParent(root,false);
                LineRenderer line=obj.AddComponent<LineRenderer>(); line.positionCount=2; line.useWorldSpace=true;
                line.sharedMaterial=RangeMaterial;
                line.startColor=line.endColor=new Color(.95f,.39f,.04f,.9f);
                line.startWidth=line.endWidth=.07f; line.sortingOrder=490;
                line.SetPosition(0,Vector2.Lerp(start,end,offset/length));
                line.SetPosition(1,Vector2.Lerp(start,end,Mathf.Min(length,offset+.27f)/length));
            }
        }
        private static Material rangeMaterial;
        private static Material RangeMaterial => rangeMaterial != null ? rangeMaterial : (rangeMaterial=new Material(Shader.Find("Sprites/Default")));
        private static TextMesh Label(Transform parent, Font font, string text, Vector3 position, float size, TextAnchor anchor)
        {
            GameObject obj = new GameObject("Review label"); obj.transform.SetParent(parent, false); obj.transform.position = position;
            TextMesh label = obj.AddComponent<TextMesh>(); label.text = text; label.font = font;
            label.fontSize = 72; label.characterSize = size; label.anchor = anchor;
            label.color = new Color(.07f,.12f,.2f);
            MeshRenderer renderer = label.GetComponent<MeshRenderer>(); renderer.sharedMaterial = font.material; renderer.sortingOrder = 510;
            return label;
        }
        private static Texture2D Capture(Camera camera, int width, int height)
        {
            RenderTexture rt = RenderTexture.GetTemporary(width, height, 24);
            RenderTexture previous = RenderTexture.active;
            camera.targetTexture = rt; camera.aspect = (float)width / height; camera.Render(); RenderTexture.active = rt;
            Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
            camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            return image;
        }
        private static void WriteHtml(string directory)
        {
            StageData saved = JsonUtility.FromJson<StageData>(Resources.Load<TextAsset>("Stages/14-1").text);
            StringBuilder html = new StringBuilder("<!doctype html><html lang='ja'><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>14-3 人数別配置一覧</title><style>body{font:16px system-ui;margin:24px;background:#eef3ed;color:#17283a}p{line-height:1.7}nav{position:sticky;top:0;padding:12px;background:#eef3ed;z-index:1}button,a{margin-right:12px}button{padding:8px 16px}section{margin:28px 0}.grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:14px}article{background:#fff;padding:12px;border-radius:8px}img{width:100%;height:auto}a{color:#165482}@media(max-width:1000px){.grid{grid-template-columns:1fr}}</style><h1>14-3 ／ 1〜4人 × 3ステージ</h1><p>現在の保存データと実際のゲーム生成処理から作成。P1〜P4の丸印は各キャラの開始位置を示す注記です。レーザーはキャラによる反射がない場合の初期進路で、クリア時の反射ルートではありません。右側には共通の箱製造室があります。</p><p>ステージ1：1本・60秒 ／ ステージ2：2本・120秒 ／ ステージ3：3本・180秒。画像をクリックすると原寸で開きます。</p><nav><button onclick='show(0)'>全12構成</button>");
            for (int p = 1; p <= 4; p++) html.Append($"<button onclick='show({p})'>{p}人</button>");
            html.Append("<a href='overview-layouts.png'>一覧画像</a><a href='layout-coordinates.txt'>配置座標</a></nav>");
            html.Append("<p><strong>全構成を縦横1.2倍に拡大。</strong>橙色の点線はリフトの上下移動範囲です。MIN／MAXは足場上面のY座標を示します。リフトは下から通過でき、レーザーを遮りません。</p>");
            for (int p = 1; p <= 4; p++)
            {
                html.Append($"<section data-p='{p}'><h2>{p}人構成</h2><a href='{p}-players-all-stages.png'>3ステージを縦に並べて見る</a><div class='grid'>");
                for (int r = 1; r <= 3; r++) html.Append($"<article><h3>ステージ{r} ／ {r}本・{r*60}秒</h3><a href='p{p}-stage{r}.png'><img src='p{p}-stage{r}.png' loading='lazy'></a></article>");
                html.Append("</div><p>リフトの移動範囲（足場上面のY座標）</p><table><tr><th>ステージ</th><th>リフト</th><th>最小</th><th>最大</th><th>幅</th></tr>");
                for (int r = 1; r <= 3; r++)
                {
                    int index=0;
                    foreach(StageObjectData item in saved.objects)
                        if(item.type==StageObjectType.MovingOneWayPlatform && item.objectId.StartsWith(StageLaserRelayController.GetEditorLayoutPrefix(p,r),StringComparison.Ordinal))
                        {
                            index++; float min=item.position.y+item.size.y*.5f;
                            html.Append($"<tr><td>{r}</td><td>L{index}</td><td>{min:F3}</td><td>{min+item.actionStrength:F3}</td><td>{item.size.x:F3}</td></tr>");
                        }
                }
                html.Append("</table></section>");
            }
            html.Append("<script>function show(p){document.querySelectorAll('section').forEach(s=>s.hidden=p!==0&&+s.dataset.p!==p)}</script></html>");
            File.WriteAllText(Path.Combine(directory, "index.html"), html.ToString(), Encoding.UTF8);
        }
        private static object Get(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
        private static Sprite CircleSprite() => (Sprite)typeof(StageObjectFactory).Assembly
            .GetType("DrawBody.Prototype.DoodleRuntimeAssets")
            .GetProperty("CircleSprite", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        private static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Flags).SetValue(obj, value);
        private static void Call(object obj, string name) => obj.GetType().GetMethod(name, Flags).Invoke(obj, null);
    }
}

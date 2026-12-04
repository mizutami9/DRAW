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
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    // Isolated-editor composition review, not a clear or networking test.
    [InitializeOnLoad]
    public static class CameraFramingReviewExporter
    {
        private const string Pending = "PICO.CameraFramingReview.Pending";
        static CameraFramingReviewExporter() => EditorApplication.playModeStateChanged += OnPlayMode;
        public static void Run()
        {
            StageCameraPolishRegression.RunAll();
            MonitorDesignReviewExporter.Run();
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
        private static void OnPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            new GameObject("Camera Composition Review").AddComponent<CameraCompositionReviewRunner>();
        }
    }

    public sealed class CameraCompositionReviewRunner : MonoBehaviour
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private const int Width = 1600, Height = 900;
        private readonly List<PlayerController2D> players = new List<PlayerController2D>();
        private readonly StringBuilder report = new StringBuilder();
        private readonly StringBuilder html = new StringBuilder();
        private string output;
        private StageManager manager;
        private StageLoader loader;
        private Camera view;
        private CameraFollow2D follow;

        private IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            string[] args = Environment.GetCommandLineArgs();
            output = Path.GetFullPath("Artifacts/CameraReview");
            string requested = null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-camera-review-output") output = Path.GetFullPath(args[i + 1]);
                if (args[i] == "-camera-review-stage") requested = args[i + 1];
            }
            Directory.CreateDirectory(output);
            yield return null;
            yield return null;
            manager = Object.FindFirstObjectByType<StageManager>();
            loader = Object.FindFirstObjectByType<StageLoader>();
            view = Camera.main;
            follow = view.GetComponent<CameraFollow2D>();
            view.aspect = Width / (float)Height;
            try
            {
                Physics2D.simulationMode = SimulationMode2D.Script;
                Time.timeScale = 0f;
                html.Append("<!doctype html><meta charset='utf-8'><title>NICO DRAW Camera Review</title><style>body{background:#f4efdd;color:#253944;font:17px system-ui;margin:32px}section{padding:20px 0;border-top:1px solid #b9b5a7}.pair{display:flex;gap:16px}figure{margin:0;flex:1}img{width:100%;background:#ddd}a{color:#206588}p{max-width:1100px}</style><h1>4人カメラ比較</h1><p>各ステージの実際の生成物とカメラを使い、構図確認用に4人を配置した画像です。操作・攻略・実機マルチ同期の検証ではありません。専用の固定カメラはそのまま撮影しています。近い配置／離れた配置をクリックすると原寸表示できます。</p>");
            }
            catch (Exception e) { Fail(e); yield break; }
            for (int world = 1; world <= 15; world++)
            for (int number = 1; number <= 3; number++)
            {
                string id = world + "-" + number;
                if (requested != null && requested != id) continue;
                // Full scene reset prevents mounted bodies, coroutine state,
                // and split-camera state from leaking between review stages.
                SceneManager.LoadScene("GameScene", LoadSceneMode.Single);
                yield return null;
                yield return null;
                try
                {
                    manager = Object.FindFirstObjectByType<StageManager>();
                    loader = Object.FindFirstObjectByType<StageLoader>();
                    view = Camera.main;
                    follow = view.GetComponent<CameraFollow2D>();
                    view.aspect = Width / (float)Height;
                    players.Clear();
                    players.Add((PlayerController2D)Get(manager, "primaryPlayer"));
                    for (int i = 1; i < 4; i++)
                    {
                        PlayerController2D added = manager.AddLocalCharacter(true);
                        if (added == null)
                        {
                            // Review only: represent remote peers without
                            // changing the shipping two-local-input cap.
                            added = Instantiate(players[0].gameObject, players[0].transform.parent).GetComponent<PlayerController2D>();
                            ((List<PlayerController2D>)Get(manager, "localPlayers")).Add(added);
                        }
                        added.name = "Review Player " + (i + 1);
                        players.Add(added);
                    }
                    manager.ApplyDefaultPlayerColors();
                    Physics2D.simulationMode = SimulationMode2D.Script;
                    Time.timeScale = 0f;
                    manager.SelectStage(id);
                }
                catch (Exception e) { Fail(e); yield break; }
                // Start() builds controller-owned arenas and locks their camera.
                yield return null;
                yield return null;
                yield return null;
                try
                {
                    object ready = Get(manager, "challengeReadyRoom");
                    if (ready != null) ready.GetType().GetMethod("Abort", Flags)?.Invoke(ready, null);
                    loader.LoadedStageRoot.gameObject.SetActive(true);
                    manager.CancelDrawingMode();
                }
                catch (Exception e) { Fail(e); yield break; }
                yield return null;
                yield return null;
                try { ExportStage(id); }
                catch (Exception e) { Fail(e); yield break; }
                yield return null;
            }
            html.Append("<p>画像の座標・倍率・表示内の人数は camera-review.txt を参照。</p>");
            File.WriteAllText(Path.Combine(output, "index.html"), html.ToString(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(output, "camera-review.txt"), report.ToString(), Encoding.UTF8);
            Debug.Log("[CAMERA REVIEW] Export complete: " + output);
            EditorApplication.Exit(0);
        }

        private void ExportStage(string id)
        {
            // Disabled MonoBehaviours can retain running coroutines. Stop the
            // review's respawn/fit routines before posing the four avatars.
            manager.GetType().GetMethod("CancelRespawnAnimations", Flags)?.Invoke(manager, null);
            manager.StopAllCoroutines();
            ((System.Collections.IDictionary)Get(manager, "respawnAnimations")).Clear();
            ((System.Collections.Generic.HashSet<PlayerController2D>)Get(manager, "eliminatedPlayers")).Clear();
            bool anchorDriven = follow.Target != null && follow.Target.GetComponent<PlayerController2D>() == null
                && follow.Target.GetComponent<StageDrawnEscortFriend>() == null;
            if (follow.enabled && anchorDriven) follow.SnapToTargets();
            bool ownsCamera = !follow.enabled || anchorDriven;
            bool frameGroup = follow.FramesAllActivePlayers;
            Vector3 lockedPosition = view.transform.position;
            float lockedSize = view.orthographicSize;
            // Freeze hazards and movement only in this review process, after
            // controller layout/camera setup. Leave renderers and camera active.
            foreach (MonoBehaviour component in loader.LoadedStageRoot.GetComponentsInChildren<MonoBehaviour>(true))
                component.enabled = false;
            manager.enabled = false;
            foreach (PlayerController2D player in players)
            {
                player.gameObject.SetActive(true);
                player.SetControlsEnabled(false);
                foreach (Rigidbody2D body in player.GetComponentsInChildren<Rigidbody2D>())
                { body.linearVelocity = Vector2.zero; body.angularVelocity = 0f; }
                foreach (MonoBehaviour component in player.GetComponentsInChildren<MonoBehaviour>()) component.enabled = false;
            }
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) canvas.enabled = false;
            view.aspect = Width / (float)Height;
            if (!ownsCamera) follow.SetTarget(players[0].transform);
            follow.SetFrameAllActivePlayers(frameGroup);
            manager.ApplyDefaultPlayerColors();
            Vector2 spawn = players[0].transform.position;
            var floors = new List<Bounds>();
            foreach (Collider2D collider in loader.LoadedStageRoot.GetComponentsInChildren<Collider2D>())
            {
                if (!collider.enabled || collider.isTrigger) continue;
                StageEditorObject marker = collider.GetComponentInParent<StageEditorObject>();
                if (marker != null && (marker.type == StageObjectType.Wall || marker.type == StageObjectType.Ceiling
                    || marker.type == StageObjectType.StageBoundary || StageObjectCatalog.Get(marker.type).Kind != StageObjectKind.Solid)) continue;
                if (marker == null && collider.gameObject.layer != LayerMask.NameToLayer("Ground")) continue;
                Bounds bounds = collider.bounds;
                if (bounds.size.x >= 2f && bounds.size.x >= bounds.size.y * .6f) floors.Add(bounds);
            }
            follow.enabled = !ownsCamera;
            if (ownsCamera) { view.transform.position = lockedPosition; view.orthographicSize = lockedSize; }
            html.Append($"<section><h2>{id} {(ownsCamera ? "（専用カメラ）" : frameGroup ? "（グループ追従）" : "（個別追従）")}</h2><div class='pair'>");
            for (int far = 0; far < ((id == "2-2" || id == "1-1") ? 3 : 2); far++)
            {
                string label = far == 0 ? "close" : far == 1 ? "far" : "separated";
                for (int i = 0; i < 4; i++)
                {
                    Vector2 requested = far == 0 ? spawn + new Vector2((i - 1.5f) * 2f, 0f)
                        : spawn + new Vector2(new[] { 0f, -15f, 18f, 6f }[i], new[] { 0f, 8f, 0f, 14f }[i]);
                    Vector2 feet = FindSurface(requested, floors);
                    if (id == "2-2") feet = far == 0 ? new Vector2(3f + i * 2.2f, -.55f)
                        : new[] { new Vector2(4f, -.55f), new Vector2(-7f, 12f), new Vector2(32f, 14.5f), new Vector2(26f, 8.75f) }[i];
                    if (id == "4-3") feet = new Vector2(far == 0 ? -14f + i * 1.5f : -15f + i * 4f, -2.65f);
                    if (far == 2) feet = spawn + new Vector2(new[] { 0f, -80f, 100f, 60f }[i], i == 0 ? 0f : 20f);
                    if (ownsCamera)
                    {
                        // Sample the current fixed arena, not another round's
                        // layout or a hypothetical position beyond its walls.
                        float halfWidth = lockedSize * view.aspect;
                        feet.x = Mathf.Clamp(feet.x, lockedPosition.x - halfWidth + 2f, lockedPosition.x + halfWidth - 2f);
                        feet.y = Mathf.Clamp(feet.y, lockedPosition.y - lockedSize + 1.5f, lockedPosition.y + lockedSize - 3.5f);
                    }
                    PlaceFeet(players[i], feet);
                    if (id == "15-1")
                    {
                        StageFlyingPlayerPad[] pads = loader.LoadedStageRoot.GetComponentsInChildren<StageFlyingPlayerPad>();
                        Array.Sort(pads, (a, b) => string.CompareOrdinal(a.name, b.name));
                        if (i < pads.Length)
                        {
                            pads[i].SetPosition(new Vector2(players[i].transform.position.x, players[i].transform.position.y - .72f));
                        }
                    }
                }
                Physics2D.SyncTransforms();
                if (ownsCamera) { view.transform.position = lockedPosition; view.orthographicSize = lockedSize; }
                else follow.SnapToTargets();
                int visible = CountVisible();
                string image = id + "-" + label + ".png";
                Capture(Path.Combine(output, image));
                report.AppendLine($"{id} {label} dedicated={ownsCamera} group={frameGroup} center={view.transform.position} size={view.orthographicSize:F3} visible={visible}/4 floorCandidates={floors.Count} localContext={follow.UsesLocalContext}");
                foreach (PlayerController2D p in players) report.AppendLine($"  {p.name}: {p.transform.position}");
                html.Append($"<figure><figcaption>{(far == 0 ? "4人が近い" : "4人が離れた")}　表示内 {visible}/4</figcaption><a href='{image}'><img loading='lazy' src='{image}'></a></figure>");
                if (id == "2-2" && !ownsCamera && far < 2)
                {
                    Vector3 corrected = view.transform.position;
                    float correctedSize = view.orthographicSize;
                    LegacyFrame();
                    Capture(Path.Combine(output, id + "-" + label + "-before.png"));
                    view.transform.position = corrected;
                    view.orthographicSize = correctedSize;
                }
            }
            html.Append("</div></section>");
            if (id == "4-3") ExportBossEncounter();
            Debug.Log("[CAMERA REVIEW] " + id + " captured");
        }

        private void ExportBossEncounter()
        {
            StageBossBattleController boss = loader.LoadedStageRoot.GetComponent<StageBossBattleController>();
            if (boss == null) return;
            FieldInfo phase = boss.GetType().GetField("phase", Flags);
            phase.SetValue(boss, Enum.Parse(phase.FieldType, "Fighting"));
            boss.GetType().GetMethod("SetWaitingRoomGateState", Flags).Invoke(boss, new object[] { true });
            foreach (GameObject guide in (List<GameObject>)Get(boss, "waitingRoomGuides"))
                if (guide != null) guide.SetActive(false); // Destroy completes after the capture frame.
            boss.GetType().GetMethod("RemoveWaitingRoomGuide", Flags).Invoke(boss, null);
            boss.GetType().GetMethod("RefreshMonitor", Flags).Invoke(boss, null);
            boss.GetType().GetMethod("ApplyArenaCamera", Flags).Invoke(boss, null);
            html.Append("<section><h2>4-3 ボス部屋に入った後（固定）</h2><div class='pair'>");
            for (int far = 0; far < 2; far++)
            {
                for (int i = 0; i < 4; i++)
                    PlaceFeet(players[i], new Vector2(far == 0 ? 4f + i * 2f : -5f + i * 9f, -2.65f));
                Physics2D.SyncTransforms();
                boss.GetType().GetMethod("ApplyArenaCamera", Flags).Invoke(boss, null);
                string label = far == 0 ? "close" : "far";
                string image = "4-3-boss-" + label + ".png";
                Capture(Path.Combine(output, image));
                html.Append($"<figure><figcaption>{(far == 0 ? "4人が近い" : "4人が離れた")}　固定のボス部屋</figcaption><a href='{image}'><img loading='lazy' src='{image}'></a></figure>");
            }
            html.Append("</div></section>");
        }

        private static Vector2 FindSurface(Vector2 target, List<Bounds> floors)
        {
            Vector2 best = target;
            float score = float.PositiveInfinity;
            foreach (Bounds floor in floors)
            {
                float inset = Mathf.Min(.9f, floor.size.x * .2f);
                Vector2 candidate = new Vector2(Mathf.Clamp(target.x, floor.min.x + inset, floor.max.x - inset), floor.max.y);
                float distance = (candidate - target).sqrMagnitude;
                if (distance < score) { score = distance; best = candidate; }
            }
            return best;
        }
        private static void PlaceFeet(PlayerController2D player, Vector2 feet)
        {
            Physics2D.SyncTransforms();
            Vector3 position = player.transform.position;
            if (player.TryGetCameraBounds(out Bounds bounds))
                position += new Vector3(feet.x - bounds.center.x, feet.y + .05f - bounds.min.y, 0f);
            else position = feet;
            player.transform.position = position;
            if (player.TryGetComponent(out Rigidbody2D body)) body.position = position;
        }
        private int CountVisible()
        {
            int count = 0;
            foreach (PlayerController2D player in players)
                if (player.TryGetCameraBounds(out Bounds bounds))
                {
                    Vector3 min = view.WorldToViewportPoint(bounds.min), max = view.WorldToViewportPoint(bounds.max);
                    if (min.x >= 0f && min.y >= 0f && max.x <= 1f && max.y <= 1f) count++;
                }
            return count;
        }
        private void LegacyFrame()
        {
            Vector2 anchor = players[0].transform.position;
            Vector2 distance = Vector2.zero;
            foreach (PlayerController2D player in players)
            {
                Vector2 delta = (Vector2)player.transform.position - anchor;
                distance.x = Mathf.Max(distance.x, Mathf.Abs(delta.x));
                distance.y = Mathf.Max(distance.y, Mathf.Abs(delta.y));
            }
            view.orthographicSize = Mathf.Clamp(Mathf.Max(8f, distance.y + 4f, (distance.x + 4.5f) / view.aspect), 8f, 20f);
            Vector3 position = (Vector3)anchor + follow.FollowOffset;
            MethodInfo bottom = loader.GetType().GetMethod("TryGetGameplayCameraBottom", Flags);
            object[] args = { 0f };
            if ((bool)bottom.Invoke(loader, args)) position.y = Mathf.Max(position.y, (float)args[0] + view.orthographicSize);
            view.transform.position = position;
        }
        private void Capture(string path)
        {
            // Posed reviews freeze controllers. Apply the cached monitor visuals
            // explicitly so the image still reflects the current text/HP values.
            foreach (MonoBehaviour monitor in loader.LoadedStageRoot.GetComponentsInChildren<MonoBehaviour>())
                if (monitor.GetType().Name == "DoodleMonitorTextReadability")
                    monitor.GetType().GetMethod("LateUpdate", Flags).Invoke(monitor, null);
            RenderTexture previous = RenderTexture.active;
            RenderTexture target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            RenderTexture previousTarget = view.targetTexture;
            view.targetTexture = target;
            view.Render();
            RenderTexture.active = target;
            Texture2D image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
            view.targetTexture = previousTarget;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
        }
        private static object Get(object value, string field) => value.GetType().GetField(field, Flags).GetValue(value);
        private static void Fail(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}

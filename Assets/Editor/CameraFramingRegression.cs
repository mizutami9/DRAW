using System;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public static class CameraFramingRegression
    {
        private static int checks;
        private static void Need(bool ok, string message)
        { if (!ok) throw new InvalidOperationException("Camera framing: " + message); checks++; }
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject root = new GameObject("Camera framing regression");
            try
            {
                var players = new PlayerController2D[4];
                for (int i = 0; i < 4; i++)
                {
                    GameObject actor = new GameObject("Framing player " + i);
                    actor.transform.SetParent(root.transform);
                    actor.AddComponent<Rigidbody2D>().gravityScale = 0f;
                    actor.AddComponent<BoxCollider2D>().size = new Vector2(1f, 2f);
                    players[i] = actor.AddComponent<PlayerController2D>();
                    actor.transform.position = new Vector3(i * 2f, 0f);
                }
                var cameraObject = new GameObject("Framing camera");
                cameraObject.transform.SetParent(root.transform);
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true; camera.aspect = 16f / 9f;
                CameraFollow2D follow = cameraObject.AddComponent<CameraFollow2D>();
                follow.SetTarget(players[0].transform);
                Physics2D.SyncTransforms(); follow.SnapToTargets();
                Need(Mathf.Abs(camera.transform.position.x - 3f) < .01f, "close group uses shared center");
                Need(Mathf.Abs(camera.orthographicSize - 8f) < .01f, "close group retains readable minimum");
                CheckVisible(camera, players);
                GameObject heldBox = new GameObject("Separate carried body");
                heldBox.transform.SetParent(players[0].transform);
                heldBox.transform.localPosition = Vector3.right * 100f;
                heldBox.AddComponent<Rigidbody2D>().gravityScale = 0f;
                heldBox.AddComponent<BoxCollider2D>();
                players[0].InvalidateBodyColliderCache();
                players[0].GetComponent<Rigidbody2D>().simulated = false;
                players[0].transform.position = Vector3.right * 30f;
                Need(players[0].TryGetCameraBounds(out Bounds mounted) && Mathf.Abs(mounted.center.x - 30f) < .01f,
                    "mounted avatar bounds follow the rendered transform without a physics step");
                players[0].transform.position = Vector3.zero;
                players[0].GetComponent<Rigidbody2D>().simulated = true;
                Physics2D.SyncTransforms(); follow.SnapToTargets();
                Need(Mathf.Abs(camera.orthographicSize - 8f) < .01f, "carried rigidbody is not part of drawing bounds");
                Object.DestroyImmediate(heldBox);
                players[0].InvalidateBodyColliderCache();
                float initialY = camera.transform.position.y;
                foreach (var player in players) player.transform.position += Vector3.up * .25f;
                Physics2D.SyncTransforms();
                typeof(CameraFollow2D).GetMethod("UpdateFrame", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(follow, new object[] { 1f / 60f, false });
                Need(Mathf.Abs(camera.transform.position.y - initialY) < .001f, "small vertical movement stays in dead zone");
                players[0].transform.position = Vector3.zero;
                players[1].transform.position = new Vector3(20f, 10f);
                players[2].transform.position = new Vector3(10f, 5f);
                players[3].transform.position = new Vector3(0f, 8f);
                Physics2D.SyncTransforms(); follow.SnapToTargets();
                Need(camera.orthographicSize < 11f, "far group avoids old symmetric 14-unit zoom");
                CheckVisible(camera, players);
                float settledZoom = camera.orthographicSize;
                players[1].transform.position += Vector3.up * .25f;
                Physics2D.SyncTransforms();
                typeof(CameraFollow2D).GetMethod("UpdateFrame", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(follow, new object[] { 1f / 60f, false });
                Need(Mathf.Abs(camera.orthographicSize - settledZoom) < .001f, "small far-player jump does not pump zoom");
                camera.aspect = 4f / 3f; follow.SnapToTargets(); CheckVisible(camera, players);
                follow.SetFrameAllActivePlayers(false); follow.SnapToTargets();
                Need(Mathf.Abs(camera.orthographicSize - 8f) < .01f, "split view ignores other players");
                Need(Mathf.Abs(camera.transform.position.x) < .01f, "split view follows its own target");
                follow.SetFrameAllActivePlayers(true);
                camera.aspect = 16f / 9f;
                players[3].transform.position = Vector3.right * 200f;
                Physics2D.SyncTransforms(); follow.SnapToTargets();
                Need(camera.orthographicSize <= 12.01f, "extreme separation honors zoom cap");
                Need(!follow.UsesLocalContext && follow.GroupExceedsZoomLimit, "extreme separation retains group framing at the zoom limit");
                Need(camera.transform.position.x > 5f, "distant teammates retain directional context without recentering on the local player");
                Need(Mathf.Abs(camera.orthographicSize - 12f) < .01f, "extreme separation retains the maximum wide view");
                CheckVisible(camera, new[] { players[0] });
                // Walk through the previous threshold continuously. The old
                // fallback shrank from 12 to 8 and recentered here.
                MethodInfo update = typeof(CameraFollow2D).GetMethod("UpdateFrame", BindingFlags.Instance | BindingFlags.NonPublic);
                for (int i = 0; i < 4; i++) players[i].transform.position = Vector3.right * (i * 10f);
                Physics2D.SyncTransforms(); follow.SnapToTargets();
                for (float distance = 30f; distance <= 100f; distance += .5f)
                {
                    for (int i = 0; i < 4; i++) players[i].transform.position = Vector3.right * (distance * i / 3f);
                    Physics2D.SyncTransforms();
                    float oldZoom = camera.orthographicSize, oldX = camera.transform.position.x;
                    update.Invoke(follow, new object[] { 1f / 60f, false });
                    Need(camera.orthographicSize >= oldZoom - .001f, "separation never triggers a zoom-in at distance " + distance);
                    Need(camera.orthographicSize <= 12.001f, "continuous group camera honors cap at distance " + distance);
                    Need(Mathf.Abs(camera.transform.position.x - oldX) < 1f, "no threshold recenter jump at distance " + distance);
                    Vector3 localView = camera.WorldToViewportPoint(players[0].transform.position);
                    Need(localView.x > 0f && localView.x < 1f, "local remains on screen without local mode at distance " + distance);
                }
                // Large drawing shapes are included, not just their root points.
                players[1].transform.position = Vector3.right * 10f;
                players[2].transform.position = Vector3.right * 12f;
                players[3].transform.position = Vector3.right * 14f;
                players[3].GetComponent<BoxCollider2D>().size = new Vector2(8f, 10f);
                Physics2D.SyncTransforms(); follow.SnapToTargets(); CheckVisible(camera, players);
                Need(!follow.UsesLocalContext, "regrouping restores group framing");
                Rect region = new Rect(-20f, -4f, 80f, 24f);
                MethodInfo constrain = typeof(CameraFollow2D).GetMethod("ConstrainToRegion", BindingFlags.NonPublic | BindingFlags.Static);
                Vector2 result = (Vector2)constrain.Invoke(null, new object[] { new Vector2(10f, 30f), region, 7f, 16f / 9f });
                Need(result.y <= 13.001f, "upper empty border is constrained");
                result = (Vector2)constrain.Invoke(null, new object[] { new Vector2(10f, -20f), region, 7f, 16f / 9f });
                Need(result.y >= 2.999f, "bottom keeps fixed padding");
                MethodInfo window = typeof(CameraFollow2D).GetMethod("ApplyCameraWindow", BindingFlags.NonPublic | BindingFlags.Static);
                float inside = (float)window.Invoke(null, new object[] { 0f, .84f, .85f });
                float outside = (float)window.Invoke(null, new object[] { 0f, .851f, .85f });
                float left = (float)window.Invoke(null, new object[] { 0f, -.851f, .85f });
                Need(Mathf.Abs(inside) < .0001f, "camera window ignores movement inside the dead zone");
                Need(Mathf.Abs(outside - .001f) < .0001f, "crossing the window edge is continuous");
                Need(Mathf.Abs(left + .001f) < .0001f, "camera window handles both directions symmetrically");
                Debug.Log("[CAMERA FRAMING REGRESSION] PASS checks=" + checks);
            }
            finally { Object.DestroyImmediate(root); }
        }
        private static void CheckVisible(Camera camera, PlayerController2D[] players)
        {
            foreach (var player in players)
            {
                Need(player.TryGetCameraBounds(out Bounds bounds), "body bounds available");
                Vector3 min = camera.WorldToViewportPoint(bounds.min), max = camera.WorldToViewportPoint(bounds.max);
                Need(min.x >= -.001f && min.y >= -.001f && max.x <= 1.001f && max.y <= 1.001f,
                    "body fits inside frame: " + player.name + " " + min + " / " + max);
            }
        }
    }
}

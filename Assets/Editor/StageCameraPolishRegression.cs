using System;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public static class StageCameraPolishRegression
    {
        private const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static int checks;
        public static void RunAll()
        {
            CameraFramingRegression.Run();
            Run();
            RicochetShotPredictionRegression.Run();
            UntimedCoinDescentRegression.Run();
            MonitorAndCoinRegression.Run();
        }
        private static void Set(object value, string field, object data) => value.GetType().GetField(field, F).SetValue(value, data);
        private static void Need(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Stage camera polish regression");
            try
            {
                var loader = root.AddComponent<StageLoader>();
                var data = new StageData { id = "10-2" };
                Set(loader, "<CurrentStageData>k__BackingField", data);
                var cameraObject = new GameObject("Camera"); cameraObject.transform.SetParent(root.transform);
                cameraObject.tag = "MainCamera";
                var camera = cameraObject.AddComponent<Camera>(); camera.orthographic = true; camera.aspect = 16f / 9f;
                var follow = cameraObject.AddComponent<CameraFollow2D>();
                var players = new PlayerController2D[4];
                for (int i = 0; i < 4; i++)
                {
                    var actor = new GameObject("Actor " + i); actor.transform.SetParent(root.transform);
                    actor.AddComponent<Rigidbody2D>().gravityScale = 0f;
                    actor.AddComponent<BoxCollider2D>().size = new Vector2(1f, 2f);
                    players[i] = actor.AddComponent<PlayerController2D>();
                    actor.transform.position = new Vector3(i * 2f, -3.1f);
                }
                follow.SetTarget(players[0].transform); Physics2D.SyncTransforms(); follow.SnapToTargets();
                Need(camera.transform.position.y - camera.orthographicSize > -6f, "10-2 must not show the deep underfloor void");
                var sample = new GameObject("Escort focus"); sample.transform.SetParent(root.transform);
                sample.AddComponent<StageDrawnEscortFriend>(); sample.transform.position = new Vector2(9f, 1f);
                follow.SetTarget(sample.transform); follow.SnapToTargets();
                Need(camera.transform.position.x < 7f, "escort shares group frame instead of doubling distance around NPC");
                Need(camera.transform.position.y - camera.orthographicSize > -6f, "escort NPC focus retains floor guide");
                Object.DestroyImmediate(sample);
                data.id = "11-3";
                var stage = new GameObject("Gauntlet"); stage.transform.SetParent(root.transform);
                var gauntlet = stage.AddComponent<StageMovingGauntletController>();
                var ride = new GameObject("Ride"); ride.transform.SetParent(stage.transform);
                Set(gauntlet, "platformTransform", ride.transform); Set(loader, "stageRoot", stage.transform);
                for (int i = 0; i < 4; i++) players[i].transform.position = new Vector3(-6f + i * 2f, 1.5f);
                follow.SetTarget(players[0].transform); Physics2D.SyncTransforms(); follow.SnapToTargets();
                Need(Mathf.Abs(camera.transform.position.x) < .01f, "11-3 ride frame stays centered on the box");
                Need(Mathf.Abs(camera.transform.position.y - camera.orthographicSize + 1f) < .02f, "11-3 ride shows only a small lower margin");
                ride.transform.position = new Vector3(80f, 18f);
                foreach (var player in players) player.transform.position += new Vector3(80f, 18f);
                Physics2D.SyncTransforms(); follow.SnapToTargets();
                Need(Mathf.Abs(camera.transform.position.x - 80f) < .01f, "ride frame follows its vertical phase");
                ride.transform.position = new Vector3(80f, 36f);
                for (int i = 0; i < 4; i++) players[i].transform.position = new Vector3(100f + i * 2f, 37.5f);
                Physics2D.SyncTransforms(); follow.SnapToTargets();
                Need(camera.transform.position.x > 100f, "11-3 releases horizontal box frame for the final chase");
                Object.DestroyImmediate(stage);
                data.id = "4-3";
                var manager = root.AddComponent<StageManager>(); Set(manager, "currentStageId", "4-3");
                var boss = root.AddComponent<StageBossBattleController>(); Set(boss, "stageManager", manager);
                follow.enabled = true;
                typeof(StageBossBattleController).GetMethod("LateUpdate", F).Invoke(boss, null);
                Need(follow.enabled, "4-3 entry uses normal follow");
                FieldInfo phase = typeof(StageBossBattleController).GetField("phase", F);
                phase.SetValue(boss, Enum.Parse(phase.FieldType, "Fighting"));
                typeof(StageBossBattleController).GetMethod("LateUpdate", F).Invoke(boss, null);
                Need(!follow.enabled && Mathf.Abs(camera.transform.position.x - 8f) < .01f, "boss battle owns the encounter-only frame");
                Need(camera.transform.position.x - camera.orthographicSize * camera.aspect > -10.6f, "boss frame excludes approach corridor");
                Need(camera.transform.position.y - camera.orthographicSize < -6.4f, "boss HP board remains visible");
                Need(camera.transform.position.y + camera.orthographicSize > 13f, "boss roof remains visible");
                phase.SetValue(boss, Enum.Parse(phase.FieldType, "Waiting"));
                typeof(StageBossBattleController).GetMethod("LateUpdate", F).Invoke(boss, null);
                Need(follow.enabled, "retry waiting phase restores normal follow");
                Debug.Log("[STAGE CAMERA POLISH] PASS checks=" + checks);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}

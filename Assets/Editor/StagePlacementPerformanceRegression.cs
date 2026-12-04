using System;
using System.Collections;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;
namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class StagePlacementPerformanceRegression
    {
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string Pending = "PICO.StagePlacementPerformanceRegression";
        static IEnumerator routine;
        static int checks;
        static StagePlacementPerformanceRegression() { EditorApplication.playModeStateChanged += Changed; }
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
        static void Changed(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false); routine = Checks(); EditorApplication.update += Tick;
        }
        static void Tick()
        {
            try { if (routine.MoveNext()) return; Debug.Log("[STAGE FIX] PASS " + checks + " checks"); EditorApplication.update -= Tick; EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.update -= Tick; EditorApplication.Exit(1); }
        }
        static IEnumerator Checks()
        {
            float until = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < until) yield return null;
            var stage = Object.FindFirstObjectByType<StageManager>();
            foreach (string id in new[] { "6-2", "7-1", "8-1" })
            {
                stage.SelectStage(id);
                yield return null;
                var ready = Object.FindFirstObjectByType<StageChallengeReadyRoomController>();
                Check(id == "7-1" || ready != null, id + " placement controller exists");
                var player = stage.LocalPlayers[0];
                foreach (var c in player.GetComponentsInChildren<Collider2D>(true)) c.enabled = false;
                var large = player.gameObject.AddComponent<BoxCollider2D>();
                large.size = new Vector2(3f, 5f); large.offset = new Vector2(0f, -2f);
                player.GetComponent<Rigidbody2D>().simulated = true;
                Physics2D.SyncTransforms();
                if (ready != null) Call(ready, "Launch");
                else
                {
                    var grain = Object.FindFirstObjectByType<StageGrainCarryController>();
                    grain.StartCoroutine((IEnumerator)typeof(StageGrainCarryController)
                        .GetMethod("PositionPlayersAfterRoundChange",F).Invoke(grain,new object[]{new Vector2(-16.2f,-1.7f)}));
                }
                until = Time.realtimeSinceStartup + .7f;
                while (Time.realtimeSinceStartup < until) yield return null;
                Physics2D.SyncTransforms();
                Check(large.bounds.min.y > -3.1f, id + " large drawing feet above arena floor: " + large.bounds.min.y);
                var hits = new System.Collections.Generic.List<Collider2D>();
                var filter = new ContactFilter2D(); filter.useTriggers = false;
                large.Overlap(filter, hits);
                foreach(var hit in hits)
                {
                    if(hit.GetComponentInParent<PlayerController2D>() != null || hit.isTrigger || hit.gameObject.layer != 6) continue;
                    var d = large.Distance(hit);
                    Check(!d.isOverlapped || d.distance > -.04f, id + " no solid penetration: " + hit.name + " " + d.distance);
                }
                Object.Destroy(large);
                yield return null;
            }
            stage.SelectStage("4-3");
            yield return null; yield return null;
            var bossReady = Object.FindFirstObjectByType<StageChallengeReadyRoomController>();
            if (bossReady != null) Call(bossReady,"Launch");
            until=Time.realtimeSinceStartup+.6f;
            while(Time.realtimeSinceStartup<until) yield return null;
            var boss = Object.FindFirstObjectByType<StageBossBattleController>();
            Check(boss != null, "boss stage loaded");
            var follow = Camera.main.GetComponent<CameraFollow2D>();
            Check(follow.FollowOffset.y > 0f, "4-3 follow camera raised");
            var charge = (IEnumerator)typeof(StageBossBattleController).GetMethod("ChargeAcrossArena", F).Invoke(boss, null);
            typeof(StageBossBattleController).GetField("facing",F).SetValue(boss,-1f);
            until=Time.realtimeSinceStartup+8f;
            while(Time.realtimeSinceStartup<until && charge.MoveNext()) yield return charge.Current;
            var root=(Transform)Get(boss,"bossRoot");
            Check(root.position.x < -7f, "4-3 charge reaches far-left area " + root.position.x);
            stage.EnterTitle();
            var second = stage.AddLocalCharacter(true);
            Check(second != null && stage.LocalPlayers.Count == 2,"two local players created before race");
            stage.LocalPlayers[0].InputBinding.BindKeyboardMouse(0);
            second.InputBinding.BindLegacyJoystick(1,1);
            stage.SelectStage("10-1");
            yield return null; yield return null;
            var iceReady = Object.FindFirstObjectByType<StageChallengeReadyRoomController>();
            if (iceReady != null) Call(iceReady,"Launch");
            until=Time.realtimeSinceStartup+.6f;
            while(Time.realtimeSinceStartup<until) yield return null;

            var ice=Object.FindFirstObjectByType<StageIceSpeedrunController>();
            Check(ice != null,"ice race loaded");
            Check((int)Get(ice,"activeLaneMask") == 3,"two-player race enables exactly two lanes");
            Call(ice,"ConfigureActiveLanes");
            var cached=Get(ice,"laneObjects");
            var watch=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<1000;i++) Call(ice,"ConfigureActiveLanes");
            watch.Stop();
            Check(ReferenceEquals(cached,Get(ice,"laneObjects")),"unchanged roster reuses lane cache");
            Debug.Log("[STAGE FIX] 1000 unchanged lane updates ms=" + watch.Elapsed.TotalMilliseconds);
        }
        static Transform Find(Transform root, string name)
        { foreach (var t in root.GetComponentsInChildren<Transform>(true)) if(t.name == name) return t; return null; }
        static object Get(object o,string n) => o.GetType().GetField(n,F).GetValue(o);
        static void Call(object o,string n,params object[] args) => o.GetType().GetMethod(n,F).Invoke(o,args);
        static void Check(bool ok,string message) { if(!ok) throw new Exception(message); checks++; Debug.Log("[STAGE FIX] " + message); }
    }
}






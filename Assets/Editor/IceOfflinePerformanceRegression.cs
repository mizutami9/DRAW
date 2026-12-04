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
    public static class IceOfflinePerformanceRegression
    {
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string Pending = "PICO.IceOfflinePerformanceRegression";
        static IEnumerator routine;
        static int checks;
        static IceOfflinePerformanceRegression() { EditorApplication.playModeStateChanged += Changed; }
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
            try { if (routine.MoveNext()) return; Debug.Log("[ICE PERF] PASS " + checks + " checks"); EditorApplication.update -= Tick; EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.update -= Tick; EditorApplication.Exit(1); }
        }
        static IEnumerator Checks()
        {
            float until=Time.realtimeSinceStartup+2; while(Time.realtimeSinceStartup<until)yield return null;
            var stage=Object.FindFirstObjectByType<StageManager>();
            stage.SelectStage("10-1");
            var ready=Object.FindFirstObjectByType<StageChallengeReadyRoomController>();if(ready!=null)Call(ready,"Launch");
            until=Time.realtimeSinceStartup+4; while(Time.realtimeSinceStartup<until)yield return null;
            { var sequence=Measure("one"); while(sequence.MoveNext())yield return null; }
            stage.AddLocalCharacter();
            until=Time.realtimeSinceStartup+4; while(Time.realtimeSinceStartup<until)yield return null;
            var race=Object.FindFirstObjectByType<StageIceSpeedrunController>();
            Check((int)typeof(StageIceSpeedrunController).GetMethod("GetPlayerLane",F).Invoke(race,new object[]{stage.LocalPlayers[1]})==1,"live-added character assigned lane 2");
            Check(Mathf.Abs(stage.LocalPlayers[0].transform.position.y-stage.LocalPlayers[1].transform.position.y)>20,"shared avatars occupy separate tracks");
            Check(!Camera.main.GetComponent<CameraFollow2D>().FramesAllActivePlayers,"race camera follows selected character");
            Check(Camera.main.orthographicSize<8.2f,"distant shared avatar does not zoom camera out");
            Debug.Log("[ICE PERF] shared="+stage.LocalPlayers.Count+" cameras="+Camera.allCamerasCount);
            { var sequence=Measure("two shared"); while(sequence.MoveNext())yield return null; }
            Camera.main.GetComponent<CameraFollow2D>().SetFrameAllActivePlayers(true);
            until=Time.realtimeSinceStartup+2; while(Time.realtimeSinceStartup<until)yield return null;
            { var sequence=Measure("old group framing"); while(sequence.MoveNext())yield return null; }
            Camera.main.GetComponent<CameraFollow2D>().SetFrameAllActivePlayers(false);
            until=Time.realtimeSinceStartup+2; while(Time.realtimeSinceStartup<until)yield return null;
            { var sequence=Measure("two focus active"); while(sequence.MoveNext())yield return null; }
            Call(stage,"SetActivePlayer",stage.LocalPlayers[1],true);
            yield return null; yield return null;
            Check(Camera.main.GetComponent<CameraFollow2D>().Target==stage.LocalPlayers[1].transform,"switching follows second avatar");
            Check(stage.LocalPlayers[1].ControlsEnabled && !stage.LocalPlayers[0].ControlsEnabled,"only selected shared avatar accepts movement");
            var sim=Physics2D.simulationMode;Physics2D.simulationMode=SimulationMode2D.Script;
            { var sequence=Measure("two no physics"); while(sequence.MoveNext())yield return null; }
            Physics2D.simulationMode=sim;
            var cameras=Camera.allCameras; var follow=Camera.main.GetComponent<CameraFollow2D>();
            foreach(var camera in cameras)camera.enabled=false;
            { var sequence=Measure("two no cameras"); while(sequence.MoveNext())yield return null; }
            foreach(var camera in cameras)camera.enabled=true;
            stage.RemoveLocalCharacter(stage.LocalPlayers[1]);
            yield return null; yield return null;
            race=Object.FindFirstObjectByType<StageIceSpeedrunController>();
            Check((int)Get(race,"activeLaneMask")==1,"removing added avatar disables unused lane");
            stage.EnterTitle();yield return null;yield return null;
            Check(follow.FramesAllActivePlayers,"leaving race restores group camera setting");
        }
        static IEnumerator Measure(string label)
        {
            var names=new[]{"Physics2D.Simulate","BehaviourUpdate","Camera.Render","Main Thread"};
            var categories=new[]{Unity.Profiling.ProfilerCategory.Physics,Unity.Profiling.ProfilerCategory.Scripts,Unity.Profiling.ProfilerCategory.Render,Unity.Profiling.ProfilerCategory.Internal};
            var rec=new Unity.Profiling.ProfilerRecorder[4];var sums=new double[4];
            for(int i=0;i<4;i++) rec[i]=Unity.Profiling.ProfilerRecorder.StartNew(categories[i],names[i]);
            var watch=System.Diagnostics.Stopwatch.StartNew(); double renderMs=0;
            for(int frame=0;frame<60;frame++){
                
                if(Camera.main!=null){var r=System.Diagnostics.Stopwatch.StartNew();Camera.main.Render();r.Stop();renderMs+=r.Elapsed.TotalMilliseconds;}
                yield return null; for(int i=0;i<4;i++)if(rec[i].Valid)sums[i]+=rec[i].LastValue/1e6;}
            Debug.Log("[ICE PERF] "+label+" explicit render ms="+renderMs/60+" zoom="+(Camera.main!=null?Camera.main.orthographicSize:0));
            watch.Stop();Debug.Log("[ICE PERF] "+label+" wall ms/frame="+watch.Elapsed.TotalMilliseconds/60);
            for(int i=0;i<4;i++){Debug.Log("[ICE PERF] "+label+" "+names[i]+"="+sums[i]/60+" valid="+rec[i].Valid);rec[i].Dispose();}
        }
        static Transform Find(Transform root, string name)
        { foreach (var t in root.GetComponentsInChildren<Transform>(true)) if(t.name == name) return t; return null; }
        static object Get(object o,string n) => o.GetType().GetField(n,F).GetValue(o);
        static void Call(object o,string n,params object[] args) => o.GetType().GetMethod(n,F).Invoke(o,args);
        static void Check(bool ok,string message) { if(!ok) throw new Exception(message); checks++; Debug.Log("[ICE PERF] " + message); }
    }
}






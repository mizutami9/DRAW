using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class IceBoundedPlayCheck
    {
        const string Pending="PICO.IceBoundedPlayCheck";
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static IEnumerator routine;
        static RenderTexture target;
        static int checks;
        static IceBoundedPlayCheck(){EditorApplication.playModeStateChanged+=Changed;}
        public static void Run()
        {
            UnityEngine.Profiling.Profiler.enabled=false;
            var driver=typeof(Editor).Assembly.GetType("UnityEditorInternal.ProfilerDriver");
            driver.GetProperty("enabled",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)?.SetValue(null,false);
            driver.GetMethod("ClearAllFrames",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)?.Invoke(null,null);
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending,true);EditorApplication.EnterPlaymode();
        }
        static void Changed(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode||!SessionState.GetBool(Pending,false))return;
            SessionState.SetBool(Pending,false);routine=Checks();EditorApplication.update+=Tick;
        }
        static void Tick()
        {
            try{if(routine.MoveNext())return;UnityEngine.Debug.Log("[ICE PLAY] PASS "+checks+" checks");Finish(0);}
            catch(Exception e){UnityEngine.Debug.LogException(e);Finish(1);}
        }
        static void Finish(int code)
        {
            EditorApplication.update-=Tick;
            if(target!=null){target.Release();Object.DestroyImmediate(target);}
            EditorApplication.Exit(code);
        }
        static IEnumerator Checks()
        {
            double end=EditorApplication.timeSinceStartup+2;while(EditorApplication.timeSinceStartup<end)yield return null;
            var stage=Object.FindFirstObjectByType<StageManager>();
            stage.SelectStage("10-1");
            var ready=Object.FindFirstObjectByType<StageChallengeReadyRoomController>();
            if(ready!=null)typeof(StageChallengeReadyRoomController).GetMethod("Launch",Flags).Invoke(ready,null);
            end=EditorApplication.timeSinceStartup+4;while(EditorApplication.timeSinceStartup<end)yield return null;
            Check(stage.IsGameplayActive,"real 10-1 running");
            var added=stage.AddLocalCharacter();Check(added!=null,"character added during offline play");
            end=EditorApplication.timeSinceStartup+4;while(EditorApplication.timeSinceStartup<end)yield return null;
            Check(stage.LocalPlayers.Count==2,"two shared-keyboard avatars");
            Check(!stage.ShouldUseLocalSplitScreen,"same keyboard uses one camera");
            target=new RenderTexture(960,540,24);target.Create();
            var camera=Camera.main;Check(camera!=null,"game camera exists");camera.targetTexture=target;
            // Warm the actual world rendering once before frame measurements.
            for(int i=0;i<10;i++){camera.Render();yield return null;}
            var sequence=Sample(stage,camera,"two avatars idle",false,6);while(sequence.MoveNext())yield return null;
            sequence=Sample(stage,camera,"first avatar move and jump",true,8);while(sequence.MoveNext())yield return null;
            foreach(var p in stage.LocalPlayers)p.ClearScriptedInput();
            var old=stage.ActivePlayerController;
            var switchTimer=Stopwatch.StartNew();stage.SwitchCharacter();switchTimer.Stop();
            Check(stage.ActivePlayerController!=old,"public character switch succeeds");
            UnityEngine.Debug.Log("[ICE PLAY] switch call ms="+switchTimer.Elapsed.TotalMilliseconds);
            sequence=Sample(stage,camera,"second avatar move and jump",true,8);while(sequence.MoveNext())yield return null;
            foreach(var p in stage.LocalPlayers)p.ClearScriptedInput();
            camera.targetTexture=null;
        }
        static IEnumerator Sample(StageManager stage,Camera camera,string label,bool move,float seconds)
        {
            var values=new List<double>(2000);
            var player=stage.ActivePlayerController;
            var start=player.transform.position;
            bool jumped=false,held=false;
            double began=EditorApplication.timeSinceStartup,end=began+seconds,last=began;
            while(EditorApplication.timeSinceStartup<end)
            {
                double now=EditorApplication.timeSinceStartup;
                if(values.Count>0) values.Add((now-last)*1000);else values.Add(0);
                last=now;
                if(move)
                {
                    bool jump=(now-began)%2<.12;
                    player.SetScriptedInput(1,jump,jump&&!held);held=jump;
                    if(player.GetComponent<Rigidbody2D>().linearVelocity.y>1)jumped=true;
                }
                camera.Render();yield return null;
            }
            player.ClearScriptedInput();
            values.RemoveAt(0);values.Sort();double sum=0,max=0;int slow=0;
            foreach(double ms in values){sum+=ms;max=Math.Max(max,ms);if(ms>=50)slow++;}
            double p95=values[Math.Min(values.Count-1,(int)(values.Count*.95))];
            string line="[ICE PLAY] "+label+" frames="+values.Count+" avgMs="+(sum/values.Count).ToString("F2")+" p95Ms="+p95.ToString("F2")+" maxMs="+max.ToString("F2")+" over50ms="+slow+" travelX="+(player.transform.position.x-start.x).ToString("F2")+" jumped="+jumped;
            UnityEngine.Debug.Log(line);Directory.CreateDirectory("Logs");File.AppendAllText("Logs/ice-bounded-play-summary.txt",line+Environment.NewLine);
            Check(p95<50,"no sustained whole-screen stalls in "+label);
            if(move){Check(player.transform.position.x-start.x>5,"avatar travels in "+label);Check(jumped,"jump physics runs in "+label);}
        }
        static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;UnityEngine.Debug.Log("[ICE PLAY] "+label);}
    }
}

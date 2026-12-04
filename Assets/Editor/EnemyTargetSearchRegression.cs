using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
namespace DrawBody.EditorTools
{
    public static class EnemyTargetSearchRegression
    {
        const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static int assertions;
        public static void Run()
        {
            // This check does not enter Play Mode or start profiler recording.
            UnityEngine.Profiling.Profiler.enabled=false;
            var driver=typeof(Editor).Assembly.GetType("UnityEditorInternal.ProfilerDriver");
            driver.GetProperty("enabled",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static)?.SetValue(null,false);
            driver.GetMethod("ClearAllFrames",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static)?.Invoke(null,null);
            SessionState.SetInt("PICO.IceProfiler.ReproPhase",0);
            var fixture=new GameObject("Enemy target regression fixture");
            try
            {
                var manager=fixture.AddComponent<StageManager>();
                var roster=(List<PlayerController2D>)typeof(StageManager).GetField("localPlayers",F).GetValue(manager);
                var first=Make(fixture,"local one",new Vector3(20002,0));
                var second=Make(fixture,"local two",new Vector3(20004,0));
                roster.Add(first);roster.Add(second);
                var go=new GameObject("enemy");go.transform.SetParent(fixture.transform);go.transform.position=new Vector3(20000,0);
                var enemy=go.AddComponent<StageEnemyCharacter>();
                typeof(StageEnemyCharacter).GetField("stageManager",F).SetValue(enemy,manager);
                var search=(Func<float,bool,PlayerController2D>)Delegate.CreateDelegate(typeof(Func<float,bool,PlayerController2D>),enemy,typeof(StageEnemyCharacter).GetMethod("FindNearestPlayer",F));
                Check(search(7.5f,true)==first,"closest local player selected");
                first.gameObject.SetActive(false);Check(search(7.5f,true)==second,"inactive player excluded");first.gameObject.SetActive(true);
                first.transform.position=new Vector3(20002,3);Check(search(7.5f,true)==second,"charger ignores another floor");
                Check(search(7.5f,false)==first,"shooter can target a different height");first.transform.position=new Vector3(20002,0);
                Check(search(1,true)==null,"range enforced");
                roster.Remove(first);Check(search(7.5f,true)==second,"removed player excluded");roster.Insert(0,first);
                for(int i=0;i<400;i++){var d=new GameObject("unrelated");d.transform.SetParent(fixture.transform);}
                Func<PlayerController2D> baseline=()=>OriginalSearch(enemy,manager,7.5f,true);
                Func<PlayerController2D> optimized=()=>search(7.5f,true);
                for(int i=0;i<10;i++){baseline();optimized();}
                Measure("original global search",baseline);
                long allocated=Measure("local roster search",optimized);
                Check(allocated<1024,"1000 roster searches allocate less than 1 KiB");
                first.transform.position=new Vector3(20100,0);second.transform.position=new Vector3(20104,0);
                var charge=(Action)Delegate.CreateDelegate(typeof(Action),enemy,typeof(StageEnemyCharacter).GetMethod("UpdateCharge",F));
                charge();float next=(float)typeof(StageEnemyCharacter).GetField("nextTargetSearchAt",F).GetValue(enemy);
                Check(next>Time.time,"idle search schedules next probe");
                charge();Check((float)typeof(StageEnemyCharacter).GetField("nextTargetSearchAt",F).GetValue(enemy)==next,"repeated fixed steps reuse search interval");
                UnityEngine.Debug.Log("[ENEMY TARGET] PASS "+assertions+" assertions");
            }
            finally {Object.DestroyImmediate(fixture);}
        }
        static PlayerController2D Make(GameObject parent,string name,Vector3 position)
        {var go=new GameObject(name);go.transform.SetParent(parent.transform);go.transform.position=position;go.AddComponent<BoxCollider2D>();return go.AddComponent<PlayerController2D>();}
        static PlayerController2D OriginalSearch(StageEnemyCharacter enemy,StageManager manager,float range,bool height)
        {
            var players=Object.FindObjectsByType<PlayerController2D>(FindObjectsSortMode.None);
            PlayerController2D nearest=null;float best=range*range;bool online=manager.IsOnlineStageActive;
            foreach(var player in players)
            {if(player==null || online&&!manager.IsLocallyControlledPlayer(player))continue;Vector2 delta=player.transform.position-enemy.transform.position;
             if(height&&Mathf.Abs(delta.y)>1.7f)continue;if(delta.sqrMagnitude<best){best=delta.sqrMagnitude;nearest=player;}}
            return nearest;
        }
        static long Measure(string label,Func<PlayerController2D> search)
        {
            var timer=new Stopwatch();long start=GC.GetAllocatedBytesForCurrentThread();timer.Start();for(int i=0;i<1000;i++)search();timer.Stop();long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            UnityEngine.Debug.Log("[ENEMY TARGET] "+label+" 1000 calls ms="+timer.Elapsed.TotalMilliseconds+" allocatedBytes="+bytes);return bytes;
        }
        static void Check(bool condition,string label){if(!condition)throw new Exception(label);assertions++;}
    }
}

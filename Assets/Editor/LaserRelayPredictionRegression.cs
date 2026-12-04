using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
namespace DrawBody.EditorTools
{
    public static class LaserRelayPredictionRegression
    {
        const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        static int checks;
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var root=new GameObject("Prediction regression");
            try
            {
                var services=new GameObject("Services");services.transform.SetParent(root.transform);services.SetActive(false);
                var online=services.AddComponent<OnlineManager>();
                OnlineGimmickData last=null;
                Set(online,"backend",new RainGoalRegression.TestBackend {LocalPlayerId="guest",CurrentLobby=new OnlineLobbyInfo {Players=new[] {
                    new OnlinePlayerInfo {PlayerId="host",IsHost=true},new OnlinePlayerInfo {PlayerId="guest"}}},Deliver=data=>last=data});
                var manager=services.AddComponent<StageManager>();Set(manager,"onlineManager",online);Set(manager,"currentStageId","14-1");Set(manager,"stageStarted",true);Set(manager,"titleMode",false);
                var playerObject=new GameObject("Local reflector");playerObject.transform.SetParent(root.transform);playerObject.transform.position=new Vector3(5,0,0);
                var body=playerObject.AddComponent<Rigidbody2D>();body.bodyType=RigidbodyType2D.Kinematic;
                playerObject.AddComponent<BoxCollider2D>();
                var player=playerObject.AddComponent<PlayerController2D>();player.enabled=false;
                ((IList)Get(manager,"localPlayers")).Add(player);
                var relay=root.AddComponent<StageLaserRelayController>();relay.enabled=false;
                Set(relay,"stageManager",manager);Set(relay,"onlineManager",online);Set(relay,"initialized",true);Set(relay,"roundReadyAt",-1f);
                object beam=NewNested("BeamState"),goal=NewNested("GoalState");
                Set(beam,"Origin",Vector2.zero);Set(beam,"Direction",Vector2.right);Set(beam,"PairColor",Color.red);
                Set(goal,"Position",new Vector2(10,5));
                foreach(string name in new[]{"Core","Ring","ChargeCore"}) {var art=new GameObject(name);art.transform.SetParent(root.transform);Set(goal,name,art.AddComponent<SpriteRenderer>());}
                var rays=new GameObject("Rays");rays.transform.SetParent(root.transform);Set(goal,"RaysRoot",rays.transform);
                foreach(string name in new[]{"Core","Glow"}) {var line=new GameObject(name);line.transform.SetParent(root.transform);Set(beam,name,line.AddComponent<LineRenderer>());}
                ((IList)Get(relay,"beams")).Add(beam);((IList)Get(relay,"goals")).Add(goal);
                Check(!manager.IsOnlineStageHost,"participant authority");
                Call(relay,"RenderNetworkBeams");
                Check((int)Get(beam,"ReflectionCount")==1,"reflects before any host path arrives");
                Vector3 first=((List<Vector3>)Get(beam,"Points"))[1];
                Check(last!=null && last.Json.Contains("\"HasHit\":true"),"reports predicted contact to host");
                // Keep an obsolete host path fixed while the local body moves.
                Set(beam,"NetworkTargetPoints",new[]{Vector2.zero,new Vector2(4.5f,0),new Vector2(-20,0)});
                Set(beam,"HasNetworkPath",true);
                playerObject.transform.position=new Vector3(7,0,0);body.position=new Vector2(7,0);
                Call(relay,"RenderNetworkBeams");
                Vector3 moved=((List<Vector3>)Get(beam,"Points"))[1];
                Check(moved.x-first.x>1.9f,"reflection follows movement in same frame without snapshot");
                var predicted=new List<Vector3>((List<Vector3>)Get(beam,"Points"));
                Call(relay,"TraceAllBeams");
                var traced=(List<Vector3>)Get(beam,"Points");
                Check(predicted.Count==traced.Count,"same host tracing path size");
                for(int i=0;i<traced.Count;i++) Check(Vector3.Distance(predicted[i],traced[i])<.001f,"same tracing result");
                var wall=new GameObject("Blocker");wall.transform.SetParent(root.transform);wall.transform.position=new Vector3(3,0,0);
                var collider=wall.AddComponent<BoxCollider2D>();collider.size=new Vector2(.5f,4);
                ((HashSet<Collider2D>)Get(relay,"relayBlockers")).Add(collider);
                ((IDictionary)Get(relay,"nextLocalReflectionAt")).Clear();
                Call(relay,"RenderNetworkBeams");
                Check((int)Get(beam,"ReflectionCount")==0,"wall occludes local reflection immediately");
                Check(last.Json.Contains("\"HasHit\":false"),"reports lost contact rather than stale host path");
                Object.DestroyImmediate(wall);
                // Visually hit the receiver, then exercise participant Update.
                // It must never charge a goal or advance the round locally.
                playerObject.transform.position=new Vector3(0,10,0);body.position=new Vector2(0,10);
                Set(goal,"Position",new Vector2(10,0));
                Call(relay,"Update");
                Check((int)Get(beam,"ReachedGoalIndex")==0,"predicted receiver hit visible");
                Check((float)Get(goal,"Charge")==0f && (int)Get(relay,"goalMask")==0,"participant cannot award charge or clear");
                Debug.Log("[LASER PREDICTION] PASS "+checks+" / immediate reflection, stale snapshot, blocker and host-only charge");
            }
            finally {Object.DestroyImmediate(root);}
        }
        static object NewNested(string n)=>Activator.CreateInstance(typeof(StageLaserRelayController).GetNestedType(n,F),true);
        static object Get(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
        static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
        static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,F).Invoke(o,args);
        static void Check(bool ok,string msg){if(!ok)throw new Exception("[LASER PREDICTION] "+msg);checks++;}
    }
}

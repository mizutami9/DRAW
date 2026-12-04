using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class CrateCircuitRegression
    {
        const BindingFlags F=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        const string Pending="PICO.CrateCircuitRegression";
        static IEnumerator routine;static int checks;
        static CrateCircuitRegression()=>EditorApplication.playModeStateChanged+=OnPlay;
        public static void Run(){EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");SessionState.SetBool(Pending,true);EditorApplication.EnterPlaymode();}
        static void OnPlay(PlayModeStateChange s){if(s!=PlayModeStateChange.EnteredPlayMode||!SessionState.GetBool(Pending,false))return;SessionState.SetBool(Pending,false);routine=Checks();EditorApplication.update+=Tick;}
        static void Tick(){try{if(routine.MoveNext())return;EditorApplication.update-=Tick;Debug.Log("[CRATE CIRCUIT] PASS "+checks);EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.update-=Tick;EditorApplication.Exit(1);}}
        static IEnumerator Checks()
        {
            float until=Time.realtimeSinceStartup+2;while(Time.realtimeSinceStartup<until)yield return null;
            CheckStrokeContacts();CheckCrateRecovery();
            var manager=Object.FindFirstObjectByType<StageManager>();
            manager.SelectStage("13-1");until=Time.realtimeSinceStartup+1;while(Time.realtimeSinceStartup<until)yield return null;
            Check(!manager.IsDrawingMode && !(bool)Get(manager,"spawnCorrectionRequired"),"13-3 initial entry has no false redraw warning");
            foreach(var p in manager.LocalPlayers)Check(p.transform.position.x>-18,"13-3 uses authored spawn instead of left wall");
            var wide=manager.LocalPlayers[0].gameObject.AddComponent<BoxCollider2D>();
            wide.size=new Vector2(8,3);wide.offset=new Vector2(-1.5f,0);
            manager.SelectStage("13-1");until=Time.realtimeSinceStartup+1;while(Time.realtimeSinceStartup<until)yield return null;
            Check(!manager.IsDrawingMode && !(bool)Get(manager,"spawnCorrectionRequired"),"wide asymmetric body enters without false warning");
            Object.DestroyImmediate(wide);
            manager.OpenStageSelect();
        }
        static void CheckStrokeContacts()
        {
            var root=new GameObject("All drawn-part contacts");root.transform.position=new Vector3(200,100,0);
            try
            {
                root.AddComponent<Rigidbody2D>().bodyType=RigidbodyType2D.Kinematic;
                root.AddComponent<BoxCollider2D>();var player=root.AddComponent<PlayerController2D>();player.enabled=false;
                var builder=root.AddComponent<BodyBuilder>();builder.enabled=false;Set(builder,"bodyRoot",new GameObject("Body").transform);((Transform)Get(builder,"bodyRoot")).SetParent(root.transform,false);
                Type shapeType=typeof(StageHumanCircuitController).GetNestedType("PlayerShape",F);
                var conductive=typeof(StageHumanCircuitController).GetMethod("IsConductiveCollider",F);
                var touch=typeof(StageHumanCircuitController).GetMethod("TouchesPoint",F);
                foreach(DrawManager.BodyPart part in Enum.GetValues(typeof(DrawManager.BodyPart)))
                {
                    Call(builder,"CreateSegment",part,new Vector2(0,0),new Vector2(4,0),Vector2.zero,.1f,false,true);
                    Transform segment=((Transform)Get(builder,"bodyRoot")).GetChild(((Transform)Get(builder,"bodyRoot")).childCount-1);
                    var collider=segment.GetComponent<CapsuleCollider2D>();Physics2D.SyncTransforms();
                    Check(collider.GetComponent<LineRenderer>()==null,"collider and visual stroke are separate");
                    Check((bool)conductive.Invoke(null,new object[]{collider}),"conductive body part "+part);
                    object shape=Activator.CreateInstance(shapeType,true);Set(shape,"Colliders",new Collider2D[]{collider});Set(shape,"Bounds",collider.bounds);
                    Check((bool)touch.Invoke(null,new object[]{shape,(Vector2)collider.bounds.max}),"terminal sees drawn endpoint "+part);
                }
                var sensor=new GameObject("Helper sensor");sensor.transform.SetParent(root.transform,false);var helper=sensor.AddComponent<BoxCollider2D>();helper.isTrigger=true;
                Check(!(bool)conductive.Invoke(null,new object[]{helper}),"non-drawing helper sensor is not conductive");
            }
            finally{Object.DestroyImmediate(root);}
        }
        static void CheckCrateRecovery()
        {
            var lobby=new OnlineLobbyInfo {Players=new[]{new OnlinePlayerInfo{PlayerId="host",IsHost=true},new OnlinePlayerInfo{PlayerId="guest"}}};
            var hb=new RainGoalRegression.TestBackend{LocalPlayerId="host",CurrentLobby=lobby};
            var cb=new RainGoalRegression.TestBackend{LocalPlayerId="guest",CurrentLobby=lobby};
            using(var host=new CrateFixture(hb))using(var client=new CrateFixture(cb))
            {
                OnlineGimmickData replacement=null;
                hb.Deliver=packet=>{if(packet.Kind=="slime_crate_spawn")replacement=packet;Call(client.Controller,"HandleNetworkData",packet);};
                var before=host.Crates["5-3_r1_a0_crate_000"];before.transform.position=Vector3.down*30;before.GetComponent<Rigidbody2D>().position=Vector2.down*30;
                Set(host.Controller,"nextCrateLaunchAt",-1f);Call(host.Controller,"ReplenishCrates");
                var renewed=host.Crates["5-3_r1_a0_crate_000"];
                Check(before!=renewed && renewed.transform.position.y>-10,"lost box emerges from launcher");
                Check(renewed.GetComponent<StageEditorObject>().objectId.EndsWith("_recycled_1"),"replacement sync identity differs from old incarnation");
                Check((int)Get(host.Controller,"spawnedCount")==100 && ((HashSet<string>)Get(host.Controller,"brokenIds")).Count==0,"target and break count unchanged");
                var remote=client.Crates["5-3_r1_a0_crate_000"];Check(remote.GetComponent<StageEditorObject>().objectId.EndsWith("_recycled_1"),"participant receives replacement");
                Call(client.Controller,"HandleNetworkData",replacement);Check(client.Crates["5-3_r1_a0_crate_000"]==remote,"duplicate notification is idempotent");
                // Lose the next replacement packet; periodic state must repair it.
                hb.Deliver=packet=>{};renewed.transform.position=Vector3.down*30;renewed.GetComponent<Rigidbody2D>().position=Vector2.down*30;
                Set(host.Controller,"nextCrateLaunchAt",-1f);Call(host.Controller,"ReplenishCrates");
                hb.Deliver=packet=>Call(client.Controller,"HandleNetworkData",packet);Call(host.Controller,"BroadcastState",true);
                Check(client.Crates["5-3_r1_a0_crate_000"].GetComponent<StageEditorObject>().objectId.EndsWith("_recycled_2"),"snapshot repairs missed replacement");
                var current=client.Crates["5-3_r1_a0_crate_000"];current.transform.position=Vector3.down*30;
                Set(client.Controller,"nextCrateLaunchAt",-1f);Call(client.Controller,"ReplenishCrates");Check(client.Crates["5-3_r1_a0_crate_000"]==current,"participant never decides replacement itself");
            }
        }
        sealed class CrateFixture:IDisposable
        {
            public GameObject Root;public StageSlimeCrateChallengeController Controller;
            public Dictionary<string,StageValueCrate> Crates= new Dictionary<string,StageValueCrate>();
            public CrateFixture(RainGoalRegression.TestBackend backend)
            {
                Root=new GameObject("Crate fixture");var services=new GameObject("Services");services.transform.SetParent(Root.transform);services.SetActive(false);
                var online=services.AddComponent<OnlineManager>();Set(online,"backend",backend);
                var manager=services.AddComponent<StageManager>();Set(manager,"onlineManager",online);Set(manager,"currentStageId","5-2");Set(manager,"stageStarted",true);
                var factory=Root.AddComponent<StageObjectFactory>();Controller=Root.AddComponent<StageSlimeCrateChallengeController>();Controller.enabled=false;
                Set(Controller,"objectFactory",factory);Set(Controller,"stageManager",manager);Set(Controller,"onlineManager",online);Set(Controller,"arenaRoot",Root.transform);Set(Controller,"round",1);Set(Controller,"roundAttempt",0);
                var phase=Controller.GetType().GetField("phase",F);phase.SetValue(Controller,Enum.Parse(phase.FieldType,"Playing"));
                var launcher=new GameObject("Launcher");launcher.transform.SetParent(Root.transform);launcher.transform.position=new Vector3(0,8,0);((IList)Get(Controller,"crateLaunchers")).Add(launcher.transform);
                for(int i=0;i<100;i++)Call(Controller,"CreateCrate",i,Vector2.zero,Vector2.zero,0);
                Crates=(Dictionary<string,StageValueCrate>)Get(Controller,"crates");
            }
            public void Dispose()=>Object.DestroyImmediate(Root);
        }
        static object Get(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
        static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
        static object Call(object o,string n,params object[] a)=>o.GetType().GetMethod(n,F).Invoke(o,a);
        static void Check(bool ok,string msg){if(!ok)throw new Exception("[CRATE CIRCUIT] "+msg);checks++;}
    }
}

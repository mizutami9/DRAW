using System;
using System.Collections.Generic;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using Object = UnityEngine.Object;
namespace DrawBody.EditorTools
{
    public static class RespawnCollisionRegression
    {
        const BindingFlags F = BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        static int assertions;
        public static void RunChecks(StageManager manager)
        {
            var local = (List<PlayerController2D>)Get(manager,"localPlayers");
            var remotes = (Dictionary<string,PlayerController2D>)Get(manager,"onlineRemotePlayers");
            var oldLocal = local.ToArray(); var oldRemote = new Dictionary<string,PlayerController2D>(remotes);
            object oldOnline = Get(manager,"onlineManager");
            GameObject fixture = new GameObject("Respawn physics regression");
            SimulationMode2D previous = Physics2D.simulationMode;
            try
            {
                Physics2D.simulationMode=SimulationMode2D.Script;
                PlayerController2D a=Make(fixture.transform,"a"), b=Make(fixture.transform,"b");
                local.Clear(); local.Add(a); remotes.Clear(); remotes["guest"]=b;
                var go=new GameObject("Respawn test backend"); go.transform.SetParent(fixture.transform); go.SetActive(false);
                var online=go.AddComponent<OnlineManager>();
                Set(online,"backend",new RainGoalRegression.TestBackend { LocalPlayerId="host", CurrentLobby=new OnlineLobbyInfo { Players=new[] {
                    new OnlinePlayerInfo { PlayerId="host", IsHost=true },new OnlinePlayerInfo { PlayerId="guest" } } } });
                Set(manager,"onlineManager",online);
                var sync=go.AddComponent<OnlinePlayerSync>(); Set(sync,"onlineManager",online); Set(sync,"stageManager",manager);
                Call(manager,"RefreshOnlinePlayerCollisionSafety");
                Collider2D[] ac=a.GetComponentsInChildren<Collider2D>(), bc=b.GetComponentsInChildren<Collider2D>();
                Check(Physics2D.GetIgnoreCollision(ac[0],bc[0]),"initial online contact ignored");
                Call(sync,"ApplyRemoteRespawnTransition",new OnlinePlayerState { PlayerId="guest", Respawning=true, Position=b.transform.position });
                Check(!bc[0].enabled,"remote death disables colliders");
                Call(sync,"ApplyRemoteRespawnTransition",new OnlinePlayerState { PlayerId="guest", Respawning=false, Position=b.transform.position });
                foreach(var ca in ac) foreach(var cb in bc) Check(Physics2D.GetIgnoreCollision(ca,cb),"all stroke pairs excluded after online respawn");
                Vector2 before=a.transform.position;
                for(int i=0;i<8;i++) Physics2D.Simulate(.02f);
                Check(Vector2.Distance(a.transform.position,before)<.001f,"overlapping online body stays stable");
                // Offline contact is temporarily suppressed, then restored only
                // once both full-sized bodies are actually separated.
                Set(manager,"onlineManager",null); remotes.Clear(); local.Add(b);
                foreach(var ca in ac) foreach(var cb in bc) Physics2D.IgnoreCollision(ca,cb,false);
                Type guardType=typeof(StageManager).Assembly.GetType("DrawBody.Prototype.RespawnCollisionProtection");
                guardType.GetMethod("Protect",F).Invoke(null,new object[]{manager,a});
                var guard=manager.GetComponent(guardType);
                Call(guard,"FixedUpdate");
                Check(Physics2D.GetIgnoreCollision(ac[0],bc[0]),"overlap protection persists without timeout");
                for(int i=0;i<8;i++) Physics2D.Simulate(.02f);
                Check(Vector2.Distance(a.transform.position,before)<.001f,"dense offline overlap is not solved by physics");
                b.GetComponent<Rigidbody2D>().position=before+Vector2.right*5;
                b.transform.position=before+Vector2.right*5;
                Physics2D.SyncTransforms(); Call(guard,"FixedUpdate");
                Check(!Physics2D.GetIgnoreCollision(ac[0],bc[0]),"offline contact returns after separation");
                Debug.Log("[RESPAWN COLLISION] PASS "+assertions+" / 64 x 64 stroke pairs, online revival and offline separation");
            }
            finally
            {
                local.Clear();local.AddRange(oldLocal);remotes.Clear();foreach(var p in oldRemote) remotes[p.Key]=p.Value;
                Set(manager,"onlineManager",oldOnline);
                Object.DestroyImmediate(fixture); Physics2D.simulationMode=previous;
            }
        }
        static PlayerController2D Make(Transform parent,string name)
        {
            var go=new GameObject(name); go.transform.SetParent(parent); go.transform.position=new Vector3(10000,0,0);
            var body=go.AddComponent<Rigidbody2D>(); body.gravityScale=0;body.constraints=RigidbodyConstraints2D.FreezeRotation;
            go.AddComponent<BoxCollider2D>().size=new Vector2(.12f,.12f);
            var player=go.AddComponent<PlayerController2D>();player.enabled=false;
            for(int i=1;i<64;i++) {
                var segment=new GameObject("stroke "+i);segment.transform.SetParent(go.transform,false);
                segment.transform.localPosition=new Vector3(i%8*.08f,i/8*.08f,0);
                segment.AddComponent<BoxCollider2D>().size=new Vector2(.12f,.12f);
            }
            return player;
        }
        static object Get(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
        static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
        static object Call(object o,string n,params object[] a)=>o.GetType().GetMethod(n,F).Invoke(o,a);
        static void Check(bool ok,string msg){if(!ok)throw new Exception("[RESPAWN COLLISION] "+msg);assertions++;}
    }
}

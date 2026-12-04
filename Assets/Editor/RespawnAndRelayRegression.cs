using System;
using System.Collections;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class RespawnAndRelayRegression
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string Pending = "PICO.RespawnAndRelayRegression";
        static IEnumerator routine;
        static int assertions;
        static RespawnAndRelayRegression() => EditorApplication.playModeStateChanged += OnPlayMode;
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
        static void OnPlayMode(PlayModeStateChange state)
        {
            if(state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            routine = Checks(); EditorApplication.update += Tick;
        }
        static void Tick()
        {
            try {
                if(routine.MoveNext()) return;
                EditorApplication.update -= Tick;
                Debug.Log("[RESPAWN RELAY] PASS " + assertions);
                EditorApplication.Exit(0);
            } catch(Exception e) {
                Debug.LogException(e); EditorApplication.update -= Tick; EditorApplication.Exit(1);
            }
        }
        static IEnumerator Checks()
        {
            float until = Time.realtimeSinceStartup + 2;
            while(Time.realtimeSinceStartup < until) yield return null;
            StageManager manager = Object.FindFirstObjectByType<StageManager>();
            RespawnCollisionRegression.RunChecks(manager);
            manager.SelectStage("1-1");
            PlayerController2D second = manager.AddLocalCharacter();
            Check(second != null,"second local character added");
            until=Time.realtimeSinceStartup+.3f;
            while(Time.realtimeSinceStartup<until) yield return null;
            PlayerController2D first=manager.LocalPlayers[0];
            Vector3 death=first.transform.position+Vector3.down*25;
            foreach(PlayerController2D p in manager.LocalPlayers)
            {
                p.GetComponent<Rigidbody2D>().position=death;
                p.transform.position=death;
                Call(manager,"BeginRespawnAnimation",p,false);
            }
            Check(manager.IsPlayerRespawning(first)&&manager.IsPlayerRespawning(second),"same-frame double death begins");
            until=Time.realtimeSinceStartup+2;
            while(Time.realtimeSinceStartup<until) yield return null;
            foreach(PlayerController2D p in manager.LocalPlayers)
            {
                Check(!manager.IsPlayerRespawning(p),"actual 1-1 respawn completes");
                Check(p.GetComponent<Rigidbody2D>().simulated,"revived player has physics");
                Check(p.GetComponent<Rigidbody2D>().linearVelocity.magnitude<25,"no explosive contact velocity");
            }
            Debug.Log("[RESPAWN RELAY] actual 1-1 simultaneous local respawn PASS");
            manager.SelectStage("14-1");
            until = Time.realtimeSinceStartup + 1;
            while(Time.realtimeSinceStartup < until) yield return null;
            StageLaserRelayController relay = Object.FindFirstObjectByType<StageLaserRelayController>();
            Check(relay != null, "14-3 controller exists");
            for(int r=1; r<=3; r++)
            {
                Check((int)Get(relay,"round")==r, "round entered " + r);
                int attempt = (int)Get(relay,"roundAttempt");
                Call(relay,"FailRound");
                Set(relay,"transitionRemaining",-.1f);
                until = Time.realtimeSinceStartup + .3f;
                while(Time.realtimeSinceStartup < until) yield return null;
                Check(Get(relay,"phase").ToString()=="Active", "retry is active " + r);
                Check((int)Get(relay,"roundAttempt")==attempt+1,"retry revision advances " + r);
                Set(relay,"roundReadyAt",-1f);
                AimBeamsAtGoals(relay);
                until = Time.realtimeSinceStartup + 5f;
                while(Time.realtimeSinceStartup < until) yield return null;
                Check(Get(relay,"phase").ToString() == (r==3 ? "Complete" : "Active"), "progress after retry " + r);
                Debug.Log("[RESPAWN RELAY] retry then clear round " + r);
            }
            Check((bool)Get(manager,"cleared"),"final round opens clear result");
            manager.GoToNextStage();
            Check(manager.CurrentStageId=="15-1", "full build advances to 15-1");
            manager.OpenStageSelect();
            CheckNetworkRetries();
        }
        static void CheckNetworkRetries()
        {
            for(int p=2;p<=4;p++)
            {
                var players=new OnlinePlayerInfo[p];
                for(int i=0;i<p;i++) players[i]=new OnlinePlayerInfo {PlayerId=i==0?"host":"guest"+i,IsHost=i==0};
                var lobby=new OnlineLobbyInfo { Players=players };
                var hb=new RainGoalRegression.TestBackend { LocalPlayerId="host", CurrentLobby=lobby };
                var cb=new RainGoalRegression.TestBackend { LocalPlayerId="guest1", CurrentLobby=lobby };
                using(var host=new NetworkFixture(hb))
                using(var client=new NetworkFixture(cb))
                {
                    hb.Deliver=packet=>Call(client.Relay,"HandleNetworkState",packet);
                    Call(host.Relay,"BeginRound",1,-1);
                    for(int r=1;r<=2;r++)
                    {
                        for(int retry=0;retry<2;retry++)
                        {
                            Call(host.Relay,"FailRound");
                            Check(Get(client.Relay,"phase").ToString()=="Failed","participant receives failure");
                            Set(host.Relay,"transitionRemaining",-1f);Call(host.Relay,"Update");
                            Check((int)Get(host.Relay,"roundAttempt")== (int)Get(client.Relay,"roundAttempt"),"same retry generation");
                        }
                        Set(host.Relay,"roundReadyAt",-1f); AimBeamsAtGoals(host.Relay);
                        // Exercise actual ray/receiver charging, not goalMask assignment.
                        for(int step=0;step<1500 && Get(host.Relay,"phase").ToString()=="Active";step++)
                            Call(host.Relay,"Update");
                        Check(Get(host.Relay,"phase").ToString()=="RoundClear","host charged all receivers after retry");
                        Check(Get(client.Relay,"phase").ToString()=="RoundClear","participant receives round clear");
                        Set(host.Relay,"transitionRemaining",-1f);Call(host.Relay,"Update");
                        Check((int)Get(host.Relay,"round")==r+1 && (int)Get(client.Relay,"round")==r+1,"host and participant advance together");
                    }
                    Debug.Log("[RESPAWN RELAY] serialized host/participant retry and charge PASS players="+p);
                }
            }
        }
        sealed class NetworkFixture:IDisposable
        {
            public GameObject Root;public StageLaserRelayController Relay;
            public NetworkFixture(RainGoalRegression.TestBackend backend)
            {
                Root=new GameObject("Relay network fixture");
                var services=new GameObject("Services");services.transform.SetParent(Root.transform);services.SetActive(false);
                var online=services.AddComponent<OnlineManager>();Set(online,"backend",backend);
                var manager=services.AddComponent<StageManager>();Set(manager,"onlineManager",online);Set(manager,"currentStageId","14-1");Set(manager,"stageStarted",true);Set(manager,"titleMode",false);
                var loader=services.AddComponent<StageLoader>();
                Set(loader,"<CurrentStageData>k__BackingField",JsonUtility.FromJson<StageData>(Resources.Load<TextAsset>("Stages/14-1").text));
                var factory=Root.AddComponent<StageObjectFactory>();factory.ConfigureStageVisualTheme("14-1",Root.transform);
                Relay=Root.AddComponent<StageLaserRelayController>();Relay.enabled=false;
                Set(Relay,"stageManager",manager);Set(Relay,"onlineManager",online);Set(Relay,"stageLoader",loader);Set(Relay,"factory",factory);Set(Relay,"initialized",true);
            }
            public void Dispose()=>Object.DestroyImmediate(Root);
        }
        static void AimBeamsAtGoals(StageLaserRelayController relay)
        {
            IList beams=(IList)Get(relay,"beams"), goals=(IList)Get(relay,"goals");
            for(int i=0;i<beams.Count;i++)
            {
                Vector2 goal=(Vector2)Get(goals[i],"Position");
                Set(beams[i],"Origin",goal+Vector2.left*1.2f);
                Set(beams[i],"Direction",Vector2.right);
            }
        }
        static void Check(bool value,string message) { if(!value) throw new Exception("[RESPAWN RELAY] "+message); assertions++; }
        static object Get(object target,string name) => target.GetType().GetField(name,Flags).GetValue(target);
        static void Set(object target,string name,object value) => target.GetType().GetField(name,Flags).SetValue(target,value);
        static object Call(object target,string name,params object[] args) => target.GetType().GetMethod(name,Flags).Invoke(target,args);
    }
}

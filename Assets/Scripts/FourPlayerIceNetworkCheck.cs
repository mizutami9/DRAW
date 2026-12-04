using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
namespace DrawBody.Prototype
{
    // Explicit development-player command only; never installs in normal play.
    public sealed class FourPlayerIceNetworkCheck : MonoBehaviour
    {
        [Serializable] private sealed class Pose { public Vector2 Position; public double Utc; }
        [Serializable] private sealed class Race { public int Sequence; public int PlayerCount; public string[] PlayerIds; public bool Started; }
        [Serializable] private sealed class Report
        {
            public string result,playerId,role,transport,checkpoint;
            public int node,roster,observedPlayers,frames,over50ms,exceptions,raceStates,poseSamples,retryRevision;
            public float averageMs,p95Ms,maxMs,travelX,maxPoseError,roundTripMs;
            public bool jumped,rendered,rosterRestartObserved;
            public string[] failures;
            public BoundedFrameTimings.Metric[] timings;
        }
        private StageManager stage;
        private OnlineManager online;
        private string directory;
        private int node,exceptions,raceStates,poseSamples;
        private bool finished,held,jumped,lateSignal,rosterRestartObserved,timingStarted;
        private float preJoinMaxX=float.NegativeInfinity;
        private float created,started=-1,nextPose,maxPoseError,nextDiagnostic;
        private Vector2 startPosition;
        private readonly List<float> frameTimes=new List<float>(2000);
        private readonly HashSet<string> observed=new HashSet<string>();
        private readonly HashSet<string> movedPeers=new HashSet<string>();
        private readonly List<string> failures=new List<string>();
        private Race lastRace;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-pico-four-check")<0)return;
            var go=new GameObject("Four Player Ice Network Check");DontDestroyOnLoad(go);go.AddComponent<FourPlayerIceNetworkCheck>();
#endif
        }
        private void Awake()
        {
            directory=Arg("-pico-check-dir")??"Logs/FourPlayer";Directory.CreateDirectory(directory);
            int.TryParse(Arg("-pico-check-node"),out node);
            created=Time.realtimeSinceStartup;
            int fps;Application.targetFrameRate=int.TryParse(Arg("-pico-check-fps"),out fps)?Mathf.Clamp(fps,15,60):60;QualitySettings.vSyncCount=0;
            Application.logMessageReceived+=OnLog;
        }
        private void Start()
        {
            stage=FindFirstObjectByType<StageManager>();online=FindFirstObjectByType<OnlineManager>();
            if(online!=null)online.GimmickDataReceived+=OnData;
        }
        private void OnDestroy(){Application.logMessageReceived-=OnLog;if(online!=null)online.GimmickDataReceived-=OnData;}
        private void OnLog(string message,string trace,LogType type){if(type==LogType.Exception)exceptions++;}
        private void Update()
        {
            if(finished)return;
            if(Time.realtimeSinceStartup>=nextDiagnostic)
            { nextDiagnostic=Time.realtimeSinceStartup+8;Debug.Log("[FOUR ICE STATE] node="+node+" "+Checkpoint()); }
            if(Time.realtimeSinceStartup-created>65){failures.Add("gameplay or check timeout");Finish();return;}
            if(stage==null || online==null || online.CurrentLobby?.Players==null)return;
            foreach(var peer in online.CurrentLobby.Players)
                if(peer!=null && stage.GetOnlinePlayerController(peer.PlayerId)!=null)observed.Add(peer.PlayerId);
            if(stage.CurrentStageId!="10-1" || !stage.IsOnlineStageActive || stage.IsChallengeReadyRoomActive || !stage.IsGameplayActive)return;
            var player=stage.ActivePlayerController;if(player==null)return;
            if(started<0)
            {
                var race=FindFirstObjectByType<StageIceSpeedrunController>();
                if(online.CurrentLobby.Players.Length==3 && race!=null && race.CanFinish)
                {
                    if(!lateSignal){lateSignal=true;File.WriteAllText(Path.Combine(directory,"node-"+node+".gameplay3"),"three player race is running");}
                    player.SetScriptedInput(1,false);preJoinMaxX=Mathf.Max(preJoinMaxX,player.transform.position.x);
                }
                if(online.CurrentLobby.Players.Length!=4 || observed.Count<4)return;
                if(!float.IsNegativeInfinity(preJoinMaxX) && player.transform.position.x<preJoinMaxX-3)
                {
                    rosterRestartObserved=true;
                    // 10-1 intentionally restarts through the host's retry path
                    // when membership changes because it rebuilds per-player lanes.
                    if(online.CurrentLobby.RetryRevision<=0)failures.Add("racer reset without host retry revision");
                }
                started=Time.realtimeSinceStartup;startPosition=player.transform.position;
                File.WriteAllText(Path.Combine(directory,"node-"+node+".started"),online.LocalPlayerId);
            }
            float elapsed=Time.realtimeSinceStartup-started;
            bool jump=elapsed>4 && elapsed%2.5f<.13f;
            player.SetScriptedInput(elapsed>4?1:0,jump,jump&&!held);held=jump;
            var body=player.GetComponent<Rigidbody2D>();if(elapsed>4 && body!=null && body.linearVelocity.y>1)jumped=true;
            if(elapsed>4)
            {
                if(!timingStarted){BoundedFrameTimings.Reset();timingStarted=true;}
                frameTimes.Add(Time.unscaledDeltaTime*1000);
            }
            if(elapsed>5 && Time.realtimeSinceStartup>=nextPose)
            {
                nextPose=Time.realtimeSinceStartup+.5f;
                online.SendGimmickData(new OnlineGimmickData {ObjectId="four-player-check",Kind="four_check_pose",PlayerId=online.LocalPlayerId,
                    Json=JsonUtility.ToJson(new Pose{Position=player.transform.position,Utc=DateTime.UtcNow.Ticks/(double)TimeSpan.TicksPerSecond})});
            }
            if(elapsed>=20)Finish();
        }
        private void LateUpdate(){if(timingStarted && !finished)BoundedFrameTimings.EndFrame();}
        private void OnData(OnlineGimmickData data)
        {
            if(finished || data==null)return;
            if(data.Kind=="ice_race_state")
            {
                var state=JsonUtility.FromJson<Race>(data.Json);
                if(state!=null){lastRace=state;raceStates++;}return;
            }
            if(data.Kind!="four_check_pose" || data.PlayerId==online.LocalPlayerId || started<0 || Time.realtimeSinceStartup-started<6)return;
            var peer=stage.GetOnlinePlayerController(data.PlayerId);var pose=JsonUtility.FromJson<Pose>(data.Json);
            if(peer==null || pose==null)return;
            double age=DateTime.UtcNow.Ticks/(double)TimeSpan.TicksPerSecond-pose.Utc;
            if(age<0 || age>1.5)return;
            float error=Vector2.Distance(peer.transform.position,pose.Position);maxPoseError=Mathf.Max(maxPoseError,error);poseSamples++;
            if(pose.Position.x>-118)movedPeers.Add(data.PlayerId);
        }
        private void Finish()
        {
            if(finished)return;finished=true;
            var player=stage!=null?stage.ActivePlayerController:null;player?.ClearScriptedInput();
            float sum=0,max=0;int slow=0;foreach(float ms in frameTimes){sum+=ms;max=Mathf.Max(max,ms);if(ms>=50)slow++;}frameTimes.Sort();
            float p95=frameTimes.Count>0?frameTimes[Mathf.Min(frameTimes.Count-1,(int)(frameTimes.Count*.95))]:0;
            int count=online?.CurrentLobby?.Players?.Length??0;
            float travel=player!=null?player.transform.position.x-startPosition.x:0;
            bool host=Arg("-pico-regression-role")=="host";
            if(count!=4)failures.Add("lobby does not contain four players");
            if(observed.Count<4)failures.Add("not all four game players observed");
            if(frameTimes.Count<30)failures.Add("insufficient gameplay frames");
            if(p95>55)failures.Add("sustained frame stalls p95>55ms");
            if(travel<10)failures.Add("local player did not move");
            if(!jumped)failures.Add("local jump not observed");
            if(!host && (lastRace==null || lastRace.PlayerCount!=4 || !lastRace.Started || raceStates<3))failures.Add("host race snapshots missing or stale");
            if(poseSamples<10 || movedPeers.Count<3)failures.Add("remote movement not observed for all three peers");
            if(maxPoseError>6)failures.Add("replica pose difference exceeded six units");
            if(exceptions>0)failures.Add("runtime exception observed");
            var report=new Report{timings=BoundedFrameTimings.Export(),checkpoint=Checkpoint(),result=failures.Count==0?"PASS":"FAIL",node=node,role=host?"host":"client",transport="Direct TCP loopback",
                playerId=online?.LocalPlayerId,retryRevision=online?.CurrentLobby?.RetryRevision??0,rosterRestartObserved=rosterRestartObserved,roster=count,observedPlayers=observed.Count,frames=frameTimes.Count,over50ms=slow,exceptions=exceptions,
                raceStates=raceStates,poseSamples=poseSamples,averageMs=frameTimes.Count>0?sum/frameTimes.Count:0,p95Ms=p95,maxMs=max,travelX=travel,
                maxPoseError=maxPoseError,roundTripMs=online!=null?online.LastNetworkRoundTripMs:0,jumped=jumped,
                rendered=SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null,failures=failures.ToArray()};
            File.WriteAllText(Path.Combine(directory,"node-"+node+".json"),JsonUtility.ToJson(report,true));
            Debug.Log("[FOUR ICE] "+report.result+" node="+node+" p95="+p95+" failures="+string.Join(";",failures));
        }
        private string Checkpoint()
        {
            if(stage==null || online==null)return "initializing";
            var ready=FindFirstObjectByType<StageChallengeReadyRoomController>();
            return "stage="+stage.CurrentStageId+" state="+online.State+" active="+stage.IsGameplayActive+" drawing="+stage.IsDrawingMode+" readyRoom="+stage.IsChallengeReadyRoomActive
                +" button="+(ready!=null && ready.IsLocalPlayerOnAssignedButtonForTest())+" ready="+Count(ready,"readyIds")+" expected="+Count(ready,"expectedIds")+" rejected="+Count(ready,"fitRejectedIds")
                +" local="+(stage.ActivePlayerTransform!=null?stage.ActivePlayerTransform.position.ToString():"none");
        }
        private static int Count(object value,string field)
        {
            if(value==null)return -1;
            var collection=value.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(value);
            return collection!=null?(int)collection.GetType().GetProperty("Count").GetValue(collection):-1;
        }
        private static string Arg(string key){foreach(string arg in Environment.GetCommandLineArgs())if(arg.StartsWith(key+"=",StringComparison.Ordinal))return arg.Substring(key.Length+1).Trim('"');return null;}
    }
}

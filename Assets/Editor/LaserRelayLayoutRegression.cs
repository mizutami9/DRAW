using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public static class LaserRelayLayoutRegression
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static int assertions;
        public static void RunChecks()
        {
            assertions = 0;
            StageData data = JsonUtility.FromJson<StageData>(Resources.Load<TextAsset>("Stages/14-1").text);
            HashSet<string> ids = new HashSet<string>();
            foreach (StageObjectData item in data.objects) Check(ids.Add(item.objectId), "unique object ID");
            SimulationMode2D previous = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
            try
            {
                int[,] counts = { {0,0,0}, {1,0,1}, {0,1,1}, {2,1,1} };
                for (int p = 1; p <= 4; p++)
                for (int r = 1; r <= 3; r++)
                {
                    using (Fixture fixture = new Fixture(data, p, r))
                    {
                        Check(((IList)Get(fixture.Relay, "relaySpawnPositions")).Count == p, "all spawn positions restored");
                        Check(((IList)Get(fixture.Relay, "beams")).Count == r, "beam count preserved");
                        Check(fixture.Lifts.Length == counts[p-1,r-1], $"lift count P{p} R{r}");
                        Transform arena = (Transform)Get(fixture.Relay, "arenaRoot");
                        Check(Mathf.Abs(arena.Find("Laser Relay Left Wall").position.x + 21.6f) < .001f, "arena enlarged 1.2x");
                        Check(Mathf.Abs(arena.Find("Box Workshop Right Wall").position.x - 28.8f) < .001f, "workshop enlarged with arena");
                        CheckAccessSprings(fixture);
                        if(p==4 && r==3)
                        {
                            StageObjectData lift=(StageObjectData)((IList)Get(fixture.Relay,"authoredLifts"))[0];
                            float surface=lift.position.y+lift.size.y*.5f+lift.actionStrength;
                            foreach(StageObjectData floor in (IList)Get(fixture.Relay,"authoredPassThroughFloors"))
                                Check(Mathf.Abs(surface-(floor.position.y+floor.size.y*.5f))<.001f,"4P round 3 lift reaches the highest pass-through landing without overshooting toward the ceiling");
                        }
                        foreach (AutomaticMovingPlatform lift in fixture.Lifts) CheckLift(fixture, lift);
                    }
                    if (counts[p-1,r-1] > 0) CheckNetwork(data, p, r);
                }
                CheckP3FloorJoin(data);
            }
            finally { Physics2D.simulationMode = previous; }
            Debug.Log("[LASER LAYOUT REGRESSION] PASS " + assertions + " assertions: 12 layouts, 8 lift rides, 7 host/client layout pairs.");
        }
        private static void CheckLift(Fixture fixture, AutomaticMovingPlatform lift)
        {
            StageEditorObject marker = lift.GetComponent<StageEditorObject>();
            Check(marker.type == StageObjectType.MovingOneWayPlatform, "lift remains editable one-way platform");
            BoxCollider2D collider = lift.GetComponent<BoxCollider2D>();
            Check(collider.usedByEffector && lift.GetComponent<PlatformEffector2D>().useOneWay, "passes from below");
            Check(!((HashSet<Collider2D>)Get(fixture.Relay, "relayBlockers")).Contains(collider), "lift never blocks relay lasers");
            Check(((IDictionary)Get(fixture.Sync, "transformEntries")).Contains(marker.objectId + "/."), "runtime lift registered for network snapshots");
            Vector2 start = (Vector2)Get(lift, "startPosition");
            Vector2 end = (Vector2)Get(lift, "endPosition");
            Check(Mathf.Abs(end.x-start.x) < .001f && end.y > start.y, "vertical upward range");
            Rigidbody2D body = lift.GetComponent<Rigidbody2D>();
            body.position = start; Set(lift, "movingToEnd", true);
            GameObject rider = new GameObject("Non-jumping turtle-sized physics rider");
            rider.transform.position = start + Vector2.up * (collider.size.y * .5f + .34f);
            BoxCollider2D riderCollider = rider.AddComponent<BoxCollider2D>(); riderCollider.size = new Vector2(1.2f,.6f);
            Rigidbody2D riderBody = rider.AddComponent<Rigidbody2D>(); riderBody.gravityScale = 3f;
            riderBody.constraints = RigidbodyConstraints2D.FreezeRotation;
            Physics2D.SyncTransforms();
            float peak = riderBody.position.y;
            float min = start.y, max = start.y;
            for (int tick = 0; tick < 800; tick++)
            {
                Set(lift, "resumeAt", -1f);
                Call(lift, "FixedUpdate");
                Physics2D.Simulate(Time.fixedDeltaTime);
                peak = Mathf.Max(peak, riderBody.position.y);
                min = Mathf.Min(min, body.position.y); max = Mathf.Max(max, body.position.y);
            }
            Check(min >= start.y-.02f && max <= end.y+.02f, "lift never exceeds its endpoints");
            Check(max >= end.y-.02f, "lift reaches its upper endpoint");
            Check(peak >= end.y + collider.size.y*.5f + .20f,
                "non-jumping rider reaches upper landing: " + marker.objectId + " peak=" + peak + " required=" + end.y);
            Object.DestroyImmediate(rider);
            foreach (StageObjectData pad in (IList)Get(fixture.Relay, "authoredJumpPads"))
                if (pad.objectId.Contains("-jumppad-access-"))
                {
                    StageEditorObject[] markers = fixture.Root.GetComponentsInChildren<StageEditorObject>();
                    foreach (StageEditorObject candidate in markers)
                        if (candidate.objectId == pad.objectId)
                            Check((float)Get(candidate.GetComponentInChildren<JumpPad>(), "targetJumpHeight") > 1f,
                                "access pad targets landing height for every species");
                }
        }
        private static void CheckNetwork(StageData data, int p, int r)
        {
            GameObject hostObject = new GameObject("Relay Test Host"), clientObject = new GameObject("Relay Test Guest");
            OnlineLobbyInfo lobby = new OnlineLobbyInfo { Players = new[] {
                new OnlinePlayerInfo { PlayerId="host", IsHost=true }, new OnlinePlayerInfo { PlayerId="guest" } } };
            RainGoalRegression.TestBackend hostBackend = new RainGoalRegression.TestBackend { CurrentLobby=lobby, LocalPlayerId="host" };
            OnlineManager host = hostObject.AddComponent<OnlineManager>(); Set(host,"backend",hostBackend);
            OnlineManager client = clientObject.AddComponent<OnlineManager>();
            Set(client,"backend",new RainGoalRegression.TestBackend { CurrentLobby=lobby, LocalPlayerId="guest" });
            using (Fixture a = new Fixture(data,p,r,host))
            using (Fixture b = new Fixture(data,p,r,client))
            {
                hostBackend.Deliver = packet => { if(packet.Kind=="transform") Call(b.Sync,"ApplyNetworkGimmickData",packet); };
                Check(a.Sync.IsHost && b.Sync.ShouldAskHost, "distinct host/client authority");
                foreach (AutomaticMovingPlatform remote in b.Lifts)
                {
                    Rigidbody2D body=remote.GetComponent<Rigidbody2D>(); Vector2 before=body.position;
                    Set(remote,"resumeAt",-1f); Call(remote,"FixedUpdate"); Physics2D.Simulate(Time.fixedDeltaTime);
                    Check(Vector2.Distance(before,body.position)<.001f, "participant never advances lift independently");
                }
                foreach (float progress in new[]{0f,.5f,1f})
                {
                    foreach (AutomaticMovingPlatform local in a.Lifts)
                        local.GetComponent<Rigidbody2D>().position=Vector2.Lerp((Vector2)Get(local,"startPosition"),(Vector2)Get(local,"endPosition"),progress);
                    Call(a.Sync,"SendTransformStates");
                    foreach (AutomaticMovingPlatform remote in b.Lifts)
                    {
                        string id=remote.GetComponent<StageEditorObject>().objectId+"/.";
                        object entry=((IDictionary)Get(b.Sync,"transformEntries"))[id];
                        for(int frame=0;frame<40;frame++) { Call(entry,"ApplyNetworkTarget",.02f); Physics2D.Simulate(.02f); }
                        Vector2 expected=Vector2.Lerp((Vector2)Get(remote,"startPosition"),(Vector2)Get(remote,"endPosition"),progress);
                        Check(Vector2.Distance(remote.GetComponent<Rigidbody2D>().position,expected)<.02f,"serialized host snapshot restores lift min/middle/max");
                    }
                }
                // Rebuild twice as happens on retry; old bodies must be removed
                // from the sync table and the new ones must receive snapshots.
                for(int retry=0;retry<2;retry++)
                {
                    Call(b.Relay,"BuildArena");
                    Check(((IDictionary)Get(b.Sync,"transformEntries")).Count==b.Lifts.Length, "retry does not retain stale lift bodies");
                }
            }
            Object.DestroyImmediate(clientObject); Object.DestroyImmediate(hostObject);
        }
        private static void CheckP3FloorJoin(StageData data)
        {
            StageObjectData floor=null,wall=null;
            foreach(StageObjectData item in data.objects)
            {
                if(item.objectId=="14-3-layout-p4-r3-wall-03") floor=item;
                if(item.objectId=="14-3-layout-p4-r3-wall-copy-91467254") wall=item;
                Check(item.objectId!="14-3-layout-p4-r3-passfloor-custom-d7e9798e", "lower-right pass-through removed");
            }
            Check(Mathf.Abs(floor.position.y-floor.size.y*.5f-(wall.position.y+wall.size.x*.5f))<.001f,"P3 floor and vertical wall collider faces meet");
            Check(Mathf.Abs(floor.position.x+floor.size.x*.5f-(wall.position.x+wall.size.y*.5f))<.001f,"P3 floor right edge aligned with partition");
        }
        private static void CheckAccessSprings(Fixture fixture)
        {
            foreach(StageEditorObject marker in fixture.Root.GetComponentsInChildren<StageEditorObject>())
            {
                if(!marker.objectId.Contains("-jumppad-access-")) continue;
                JumpPad pad=marker.GetComponentInChildren<JumpPad>();
                Check(pad!=null && (float)Get(pad,"targetJumpHeight")>1f,"new spring has a calculated landing height");
                GameObject rider=new GameObject("Spring contact probe");
                rider.transform.position=marker.transform.position+Vector3.up*.6f;
                rider.AddComponent<BoxCollider2D>().size=new Vector2(.8f,.6f);
                Rigidbody2D body=rider.AddComponent<Rigidbody2D>(); body.gravityScale=3;
                body.constraints=RigidbodyConstraints2D.FreezeRotation;
                Physics2D.SyncTransforms();
                bool launched=false;
                for(int tick=0;tick<40;tick++)
                {
                    Physics2D.Simulate(.02f);
                    if(body.linearVelocity.y>1f) { launched=true; break; }
                }
                Check(launched,"compact spring trigger actually launches a landing body: "+marker.objectId);
                Object.DestroyImmediate(rider);
            }
        }
        private sealed class Fixture : IDisposable
        {
            public GameObject Root; public StageLaserRelayController Relay; public StageGimmickSyncManager Sync;
            public AutomaticMovingPlatform[] Lifts => Root.GetComponentsInChildren<AutomaticMovingPlatform>();
            public Fixture(StageData data,int players,int round,OnlineManager online=null)
            {
                Root=new GameObject($"Relay Fixture {players}/{round}");
                StageObjectFactory factory=Root.AddComponent<StageObjectFactory>(); factory.ConfigureStageVisualTheme("14-1",Root.transform);
                GameObject loaderObject=new GameObject("Data"); loaderObject.transform.SetParent(Root.transform); loaderObject.SetActive(false);
                StageLoader loader=loaderObject.AddComponent<StageLoader>(); Set(loader,"<CurrentStageData>k__BackingField",data);
                Sync=Root.AddComponent<StageGimmickSyncManager>(); Set(Sync,"onlineManager",online); Call(Sync,"RefreshTrustedHostPlayerId");
                Relay=Root.AddComponent<StageLaserRelayController>(); Set(Relay,"stageLoader",loader); Set(Relay,"factory",factory);
                Set(Relay,"onlineManager",online); Set(Relay,"playerCount",players); Set(Relay,"round",round); Call(Relay,"BuildArena");
                Physics2D.SyncTransforms();
            }
            public void Dispose()=>Object.DestroyImmediate(Root);
        }
        private static void Check(bool pass,string message) { if(!pass) throw new Exception("[LASER LAYOUT REGRESSION] "+message); assertions++; }
        private static object Get(object target,string name)=>target.GetType().GetField(name,Flags).GetValue(target);
        private static void Set(object target,string name,object value)=>target.GetType().GetField(name,Flags).SetValue(target,value);
        private static void Call(object target,string name,params object[] args)=>target.GetType().GetMethod(name,Flags).Invoke(target,args);
    }
}

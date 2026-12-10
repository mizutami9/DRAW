using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private static readonly BindingFlags WeaponFlags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        private static object WeaponCall(object value,string name,params object[] args)=>value.GetType().GetMethod(name,WeaponFlags).Invoke(value,args);
        private static void WeaponSet(object value,string name,object data)=>value.GetType().GetField(name,WeaponFlags).SetValue(value,data);
        private static object WeaponRecovery(GameObject obj)=>obj.GetComponent(typeof(StageGun).Assembly.GetType("DrawBody.Prototype.StageCarryableFallRecovery"));
        private IEnumerator ReviewWeaponFallRecovery()
        {
            language="ja";LocalizationManager.SetLanguage(language);stage.EnterTitle();stage.SelectStage("3-2");yield return new WaitForSecondsRealtime(.3f);
            var loader=Object.FindFirstObjectByType<StageLoader>();var factory=Object.FindFirstObjectByType<StageObjectFactory>();
            var fixture=new GameObject("Weapon recovery factory coverage");int weapons=0,weaponStages=0;
            for(int world=1;world<=15;world++)for(int number=1;number<=3;number++)
            {
                var data=JsonUtility.FromJson<StageData>(Resources.Load<TextAsset>("Stages/"+world+"-"+number).text);
                bool found=false;
                foreach(var item in data.objects.Where(d=>d.type==StageObjectType.Handgun||d.type==StageObjectType.Bazooka))
                {
                    var created=factory.Create(item,fixture.transform);var recovery=WeaponRecovery(created);
                    Need(recovery!=null,"authored weapon has recovery: "+data.id+" / "+item.objectId);
                    Need(created.GetComponent<StageEditorObject>().objectId==item.objectId,"recovery preserves authored weapon ID: "+item.objectId);
                    weapons++;found=true;Object.DestroyImmediate(created);
                }
                if(found)weaponStages++;
            }
            Need(weapons==42&&weaponStages==11,"all 45 stages scanned: 42 authored weapons across 11 stages covered");Object.DestroyImmediate(fixture);
            var guns=loader.LoadedStageRoot.GetComponentsInChildren<StageGun>();
            Need(guns.Length==2,"3-2 retains its two original guns");
            foreach(var gun in guns)
            {
                var marker=gun.GetComponent<StageEditorObject>();var authored=loader.CurrentStageData.objects.First(d=>d.objectId==marker.objectId);
                var rb=gun.GetComponent<Rigidbody2D>();var recovery=WeaponRecovery(gun.gameObject);int instance=gun.GetInstanceID();
                Need(recovery!=null,"ordinary UUID-named 3-2 gun is recoverable");
                loader.TryGetStageFallBoundaryY(out float bottom);
                rb.position=new Vector2(80,bottom-2);WeaponCall(recovery,"FixedUpdate");
                Need(rb.position.y<bottom,"normal lower course is not reset prematurely");
                rb.bodyType=RigidbodyType2D.Kinematic;rb.position=new Vector2(80,bottom-50);WeaponCall(recovery,"FixedUpdate");
                Need(rb.position.y<bottom-10,"held/kinematic weapon is left alone");rb.bodyType=RigidbodyType2D.Dynamic;
                for(int repeat=0;repeat<3;repeat++)
                {
                    rb.position=new Vector2(80,bottom-50);rb.rotation=123;rb.linearVelocity=new Vector2(15,-50);rb.angularVelocity=90;
                    WeaponCall(recovery,"FixedUpdate");
                    Need(Vector2.Distance(rb.position,authored.position)<.001f&&Mathf.Abs(rb.rotation-authored.rotation)<.01f,"3-2 gun returns to authored pose: "+repeat);
                    Need(rb.linearVelocity==Vector2.zero&&rb.angularVelocity==0,"respawn clears linear and angular velocity: "+repeat);
                }
                Need(gun.GetInstanceID()==instance,"recovery reuses the same gun instead of duplicating it");
            }
            foreach(var kind in new[]{StageObjectType.Handgun,StageObjectType.Bazooka})ReviewWeaponNetworkRecovery(kind,loader);
            yield return new WaitForFixedUpdate();
            var follow=view.GetComponent<CameraFollow2D>();follow.enabled=false;view.transform.position=new Vector3(84,21,-10);view.orthographicSize=8.3f;
            yield return Capture("stage32-guns-recovered");stage.EnterTitle();
        }
        private void ReviewWeaponNetworkRecovery(StageObjectType kind,StageLoader loader)
        {
            var lobby=new OnlineLobbyInfo{Players=new[]{new OnlinePlayerInfo{PlayerId="host",IsHost=true},new OnlinePlayerInfo{PlayerId="guest"}}};
            var hostBackend=new RainGoalRegression.TestBackend{LocalPlayerId="host",CurrentLobby=lobby};
            var clientBackend=new RainGoalRegression.TestBackend{LocalPlayerId="guest",CurrentLobby=lobby};
            var roots=new GameObject[2];var syncs=new StageGimmickSyncManager[2];var bodies=new Rigidbody2D[2];var recoveries=new object[2];
            try
            {
                for(int i=0;i<2;i++)
                {
                    roots[i]=new GameObject("Serialized weapon recovery "+i);
                    var services=new GameObject("Inactive fake transport");services.transform.SetParent(roots[i].transform);services.SetActive(false);
                    var online=services.AddComponent<OnlineManager>();WeaponSet(online,"backend",i==0?hostBackend:clientBackend);
                    var sync=roots[i].AddComponent<StageGimmickSyncManager>();sync.enabled=false;WeaponSet(sync,"onlineManager",online);syncs[i]=sync;
                    var data=StageObjectFactory.CreateDefaultData(kind,new Vector2(77,25));data.objectId="obj_network_recovery_"+kind;
                    var obj=kind==StageObjectType.Handgun?StageGun.CreateObject(data,roots[i].transform,0):StageBazooka.CreateObject(data,roots[i].transform,0);
                    bodies[i]=obj.GetComponent<Rigidbody2D>();recoveries[i]=WeaponRecovery(obj);((Behaviour)recoveries[i]).enabled=false;
                    WeaponCall(recoveries[i],"Start");sync.RegisterRuntimeObject(obj.transform);
                }
                OnlineGimmickData lastPacket=null;hostBackend.Deliver=packet=>{lastPacket=packet;WeaponCall(syncs[1],"ApplyNetworkGimmickData",packet);};
                string id=((IDictionary)typeof(StageGimmickSyncManager).GetField("transformEntries",WeaponFlags).GetValue(syncs[0])).Keys.Cast<string>().Single();
                Vector2 home=bodies[0].position,far=home+Vector2.down*200;
                bodies[1].bodyType=RigidbodyType2D.Kinematic;bodies[1].position=far;WeaponCall(recoveries[1],"FixedUpdate");
                Need(bodies[1].position==far,"client never autonomously respawns "+kind);
                var forged=new OnlineGimmickData{PlayerId="intruder",Kind="key_respawn",ObjectId=id,Sequence=999,Json=JsonUtility.ToJson(new OnlineTransformGimmickState{Position=home,Active=true})};
                WeaponCall(syncs[1],"ApplyNetworkGimmickData",forged);Need(bodies[1].position==far,"client rejects non-host respawn "+kind);
                bodies[0].position=far;bodies[0].linearVelocity=Vector2.down*20;WeaponCall(recoveries[0],"FixedUpdate");
                Need(bodies[0].position==home&&bodies[1].position==home,"serialized host recovery reaches client for "+kind);
                Need(lastPacket!=null&&lastPacket.Kind=="key_respawn","existing recovery protocol reused for "+kind);
                Need(bodies[1].linearVelocity==Vector2.zero,"client recovery clears stale velocity for "+kind);
                bodies[1].position=home+Vector2.right*3;WeaponCall(syncs[1],"ApplyNetworkGimmickData",lastPacket);
                Need(bodies[1].position!=home,"old recovery packet cannot rewind the weapon: "+kind);
                var owners=(IDictionary)typeof(StageGimmickSyncManager).GetField("ownersByObjectId",WeaponFlags).GetValue(syncs[0]);owners[id]="guest";
                bodies[0].position=far;WeaponCall(recoveries[0],"FixedUpdate");Need(bodies[0].position==far,"host does not take a participant-owned weapon: "+kind);
                owners.Clear();WeaponCall(recoveries[0],"FixedUpdate");Need(bodies[0].position==home&&bodies[1].position==home,"recovery resumes after ownership release: "+kind);
                bodies[0].simulated=false;bodies[0].position=far;WeaponCall(recoveries[0],"FixedUpdate");Need(bodies[0].position==far,"non-simulated carried weapon remains attached: "+kind);
            }
            finally{foreach(var root in roots)if(root!=null)Object.DestroyImmediate(root);}
        }
    }
}

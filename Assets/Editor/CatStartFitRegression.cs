using System;
using System.Collections;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
namespace DrawBody.EditorTools
{
    public static class CatStartFitRegression
    {
        const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static int checks;
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var root=new GameObject("2-2 start fit regression");
            try
            {
                var services=new GameObject("Inactive manager");services.transform.SetParent(root.transform);services.SetActive(false);
                var manager=services.AddComponent<StageManager>();Set(manager,"currentStageId","2-2");Set(manager,"groundLayer",(LayerMask)(~0));
                var factory=root.AddComponent<StageObjectFactory>();factory.ConfigureStageVisualTheme("2-2",root.transform);
                var data=JsonUtility.FromJson<StageData>(Resources.Load<TextAsset>("Stages/2-2").text);
                Vector3 marker=Vector3.zero;
                foreach(var item in data.objects)
                {
                    if(item.type==StageObjectType.Spawn) marker=item.position;
                    if(item.type==StageObjectType.Platform || item.type==StageObjectType.StageBoundary) factory.Create(item,root.transform);
                }
                var spawn=new GameObject("Spawn");spawn.transform.SetParent(root.transform);spawn.transform.position=marker;Set(manager,"spawnPoint",spawn.transform);
                var locals=(IList)Get(manager,"localPlayers");
                for(int count=1;count<=4;count++)
                {
                    var actor=new GameObject("Wide cat "+count);actor.transform.SetParent(root.transform);actor.transform.position=new Vector3(100+count*12,30,0);
                    var body=actor.AddComponent<Rigidbody2D>();body.bodyType=RigidbodyType2D.Kinematic;
                    var collider=actor.AddComponent<BoxCollider2D>();collider.size=new Vector2(8,2.5f);collider.offset=new Vector2(-1.5f,0);
                    var player=actor.AddComponent<PlayerController2D>();player.enabled=false;locals.Add(player);
                    if(count==1)
                    {
                        spawn.transform.position=new Vector3(-8.243902f,marker.y,0);
                        object[] oldArgs={player,spawn.transform.position,null,true};
                        Check(!(bool)Call(manager,"TryPlaceAtSafeSpawn",oldArgs),"old wall-side lane rejects wide cat");
                        spawn.transform.position=marker;
                    }
                    for(int slot=0;slot<count;slot++)
                    {
                        var p=(PlayerController2D)locals[slot]; Vector3 before=p.transform.position;
                        object[] args={p,marker+Vector3.right*((slot-(count-1)*.5f)*1.6f),null};
                        Check((bool)Call(manager,"TryResolveChallengeStartPosition",args),"wide asymmetric cat accepted, players="+count+" slot="+slot);
                        Check(Vector3.Distance(p.transform.position,before)<.001f,"fit check restores ready-room position");
                    }
                }
                var last=(PlayerController2D)locals[3];var box=last.GetComponent<BoxCollider2D>();
                foreach(Vector2 size in new[]{new Vector2(90,2.5f),new Vector2(8,30)})
                {
                    box.size=size;Physics2D.SyncTransforms();object[] args={last,marker,null};
                    Check(!(bool)Call(manager,"TryResolveChallengeStartPosition",args),"body exceeding actual walls/ceiling still rejected");
                }
                Check(Mathf.Abs(marker.x-4.25f)<.001f,"authored spawn moved toward central floor");
                box.size = new Vector2(0.7f, 0.65f);
                box.offset = new Vector2(0f, 1.25f);
                Physics2D.SyncTransforms();
                object[] small = { last, marker, null };
                Check((bool)Call(manager, "TryResolveChallengeStartPosition", small), "small offset cat fits");
                Vector3 fitted = (Vector3)small[2];
                StageObjectData platform = Array.Find(data.objects, item => item.objectId == "Platform_Start");
                float floor = platform.position.y + platform.size.y * 0.5f;
                Check(fitted.y < floor && fitted.y + box.offset.y - box.size.y * 0.5f > floor,
                    "cat's root can be below the floor while its body stands above it");
                object[] recheck = { last, fitted, null };
                Check((bool)Call(manager, "TryResolveChallengeStartPosition", recheck)
                    && Vector3.Distance((Vector3)recheck[2], fitted) < 0.001f,
                    "ready-room launch reuses the same floor for the small cat");
                object[] unsupported = { last, marker + Vector3.right * 200f, null };
                Check(!(bool)Call(manager, "TryResolveChallengeStartPosition", unsupported),
                    "a start without a supporting surface is rejected");
                Debug.Log("[CAT START FIT] PASS "+checks+" / old rejection, 1-4 players and true oversize rejection");
            }
            finally{Object.DestroyImmediate(root);}
        }
        static object Get(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
        static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
        static object Call(object o,string n,params object[] a)=>o.GetType().GetMethod(n,F).Invoke(o,a);
        static void Check(bool ok,string msg){if(!ok)throw new Exception("[CAT START FIT] "+msg);checks++;}
    }
}

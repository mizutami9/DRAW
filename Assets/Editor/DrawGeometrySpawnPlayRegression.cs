using System;
using System.Collections;
using System.IO;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class DrawGeometrySpawnPlayRegression
    {
        const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const string Pending = "PICO.DrawGeometrySpawnPlayRegression";
        static IEnumerator routine;
        static int checks;
        static DrawGeometrySpawnPlayRegression() => EditorApplication.playModeStateChanged += Changed;
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true); EditorApplication.EnterPlaymode();
        }
        static void Changed(PlayModeStateChange s)
        {
            if(s!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending,false))return;
            SessionState.SetBool(Pending,false);routine=Checks();EditorApplication.update+=Tick;
        }
        static void Tick()
        {
            try {if(routine.MoveNext())return;EditorApplication.update-=Tick;
                Debug.Log("[DRAW SPAWN LIVE] PASS "+checks+" assertions + existing overlay suite");EditorApplication.Exit(0);}
            catch(Exception e){Debug.LogException(e);EditorApplication.update-=Tick;EditorApplication.Exit(1);}
        }
        static IEnumerator Checks()
        {
            float until=Time.realtimeSinceStartup+2;while(Time.realtimeSinceStartup<until)yield return null;
            var stage=Object.FindFirstObjectByType<StageManager>();var draw=Object.FindFirstObjectByType<DrawManager>();
            stage.SelectStage("1-1");until=Time.realtimeSinceStartup+.5f;while(Time.realtimeSinceStartup<until)yield return null;
            var player=stage.LocalPlayers[0];var builder=player.GetComponent<BodyBuilder>();
            string saved=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../Artifacts/draw-spawn-user-character.json"));
            Check(File.Exists(saved),"user drawing fixture exists");
            var state=(DrawManager.DrawingState)typeof(CharacterDrawingPresetStore).GetMethod("LoadFromPath",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{saved});
            Check(state!=null,"user drawing can be read without modifying original save");
            draw.SetBuildTarget(builder,player.GetComponent<PlayerAbilityController>());draw.LoadState(state,false);
            draw.ApplyDrawingWithoutValidation();Call(stage,"SaveDrawingState",player);Call(stage,"RespawnPlayers");Call(stage,"BeginNormalStageSpawnValidationIfNeeded");
            until=Time.realtimeSinceStartup+1;while(Time.realtimeSinceStartup<until)yield return null;
            Check(!stage.IsPlayerRespawning(player),"large saved drawing does not start a death loop");
            Check(!draw.IsActive,"saved drawing fits 1-1 without a false size warning");
            Check(TryBounds(builder,out Bounds initial)&&initial.min.y>-.7f,"saved drawing rests above 1-1 floor");
            stage.EnterDrawingMode();until=Time.realtimeSinceStartup+.6f;while(Time.realtimeSinceStartup<until)yield return null;
            Check(draw.IsActive,"actual redraw UI opened");var expected=StageDrawPreviewSync.Capture(draw);
            Capture("large-user-preview.png");draw.ConfirmDrawing();
            until=Time.realtimeSinceStartup+1;while(Time.realtimeSinceStartup<until)yield return null;
            Check(!draw.IsActive,"actual completion accepts saved user drawing");
            builder.RestoreAfterRespawnOrRetry();
            typeof(DrawGeometrySpawnRegression).GetMethod("Compare",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{builder,expected,"saved user drawing after close"});
            Capture("large-user-runtime.png");
            for(int retry=0;retry<3;retry++)
            {
                Vector3 death=player.transform.position+Vector3.down*40;
                player.transform.position=death;player.GetComponent<Rigidbody2D>().position=death;
                Call(stage,"BeginRespawnAnimation",player,false);
                until=Time.realtimeSinceStartup+1.5f;while(Time.realtimeSinceStartup<until)yield return null;
                Check(!stage.IsPlayerRespawning(player),"actual respawn completed "+retry);
                Check(TryBounds(builder,out Bounds b)&&b.min.y>-.7f,"full-size body remains above floor after respawn "+retry);
                Check(player.ControlsEnabled,"controls restored "+retry);
            }
            float beforeMove=player.transform.position.x;player.SetScriptedInput(1f,false);
            until=Time.realtimeSinceStartup+.4f;while(Time.realtimeSinceStartup<until)yield return null;
            player.ClearScriptedInput();
            Check(player.transform.position.x>beforeMove+.15f,"large saved character can actually walk after respawn");
            Debug.Log("[DRAW SPAWN LIVE] exact saved drawing / UI close / three real respawns PASS");
            bool focused=Array.IndexOf(Environment.GetCommandLineArgs(),"-drawSpawn61")>=0;
            int normalStarts=0, readyRooms=0, fitWarnings=0;
            for(int world=focused?6:1;world<=(focused?6:15);world++)for(int number=1;number<=(focused?1:3);number++)
            {
                string id=world+"-"+number;
                // Close a previous fit-error DRAW session through the normal
                // exit path so it cannot contaminate the next entry's result.
                stage.EnterTitle();
                draw.SetBuildTarget(builder,player.GetComponent<PlayerAbilityController>());
                draw.SetAllowedSpecies(StageSpeciesMask.All);draw.LoadState(state,true);Call(stage,"SaveDrawingState",player);
                stage.SelectStage(id);
                if(focused)DumpSlot(stage,player,builder,"before validation");
                until=Time.realtimeSinceStartup+.45f;while(Time.realtimeSinceStartup<until)yield return null;
                if(stage.IsChallengeReadyRoomActive)readyRooms++;
                else if(draw.IsActive)
                {
                    fitWarnings++;
                    if(focused)DumpSlot(stage,player,builder,"after warning");
                }
                else
                {
                    normalStarts++;
                    Check(!stage.IsPlayerRespawning(player),id+" actual large drawing starts without immediate death");
                    // The running solver permits small contact penetration at
                    // the supporting floor; reject embedding, not normal contact.
                    Check(!HasDeepStageOverlap(stage,player),id+" actual large drawing is clear of deep stage penetration");
                }
                Debug.Log("[DRAW SPAWN LIVE] actual stage entry "+id+" room="+stage.IsChallengeReadyRoomActive+" draw="+draw.IsActive);
            }
            Debug.Log("[DRAW SPAWN LIVE] actual entries: normal="+normalStarts+" readyRooms="+readyRooms+" fitWarnings="+fitWarnings);
            stage.EnterTitle();
            draw.ResetAllToDefault();draw.ApplyDrawingWithoutValidation();Call(stage,"SaveDrawingState",player);
            var overlay=(IEnumerator)typeof(StageDrawOverlayRegression).GetMethod("Checks",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
            while(overlay.MoveNext())yield return overlay.Current;
        }
        static bool TryBounds(BodyBuilder builder,out Bounds bounds) { object[] args={null}; bool ok=(bool)Call(builder,"TryGetBuiltBodyColliderBounds",args); bounds=(Bounds)args[0];return ok; }
        static void DumpSlot(StageManager stage,PlayerController2D player,BodyBuilder builder,string label)
        {
            TryBounds(builder,out Bounds bodyBounds);
            object[] slot={player,bodyBounds,player.transform.position,null,null,null};
            bool fits=(bool)Call(stage,"TryGetStageStartSlot",slot);
            Debug.Log("[DRAW SPAWN LIVE] "+label+" slot fits="+fits+" preferred="+((float)slot[3]).ToString("R")+" min="+((float)slot[4]).ToString("R")+" max="+((float)slot[5]).ToString("R")+" width="+bodyBounds.size.x.ToString("R"));
        }
        static bool HasDeepStageOverlap(StageManager stage,PlayerController2D player)
        {
            var filter=new ContactFilter2D();filter.useTriggers=false;
            filter.SetLayerMask((LayerMask)typeof(StageManager).GetField("groundLayer",F).GetValue(stage));
            var hits=new System.Collections.Generic.List<Collider2D>();
            foreach(var collider in player.GetComponentsInChildren<Collider2D>())
            {
                if(collider.isTrigger || !collider.enabled || collider.gameObject.layer==30)continue;
                hits.Clear();collider.Overlap(filter,hits);
                foreach(var other in hits)
                {
                    if(other.GetComponentInParent<PlayerController2D>()!=null || other.GetComponentInParent<StageEditorObject>()==null)continue;
                    var effector=other.GetComponentInParent<PlatformEffector2D>();
                    if(effector!=null && effector.useOneWay)continue;
                    var distance=collider.Distance(other);
                    if(distance.isOverlapped && distance.distance<-.05f)
                    { Debug.Log("[DRAW SPAWN LIVE] penetration "+other.name+" "+distance.distance);return true; }
                }
            }
            return false;
        }
        static void Capture(string name)=>typeof(StageDrawOverlayRegression).GetMethod("Capture",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{name});
        static object Call(object o,string n,params object[] a)=>o.GetType().GetMethod(n,F).Invoke(o,a);
        static void Check(bool ok,string m){if(!ok)throw new Exception("[DRAW SPAWN LIVE] "+m);checks++;}
    }
}

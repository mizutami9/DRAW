using System;
using System.Collections;
using System.IO;
using System.Linq;
using DrawBody.Prototype;
using UnityEngine;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewCrumblingArt()
        {
            language="ja";LocalizationManager.SetLanguage(language);PlayerNameSettings.TrySet("Art QA");ui.CloseOption();
            stage.SelectStage("2-1");yield return new WaitForSecondsRealtime(.6f);Time.timeScale=0;
            var loader=Object.FindFirstObjectByType<StageLoader>();var root=loader.LoadedStageRoot;
            var floors=root.GetComponentsInChildren<StageCrumblingFloor>().OrderBy(f=>f.GetComponent<StageEditorObject>().actionStrength).ToArray();
            Need(floors.Length==5,"2-1 contains five authored crumbling floors");
            overrideRolloutCamera=true;hideRolloutUi=true;SetRenderSize(1920,1080);
            foreach(var floor in floors)
            {
                var marker=floor.GetComponent<StageEditorObject>();var surface=floor.GetComponent<TitleCrayonSurface>();
                var box=floor.GetComponent<BoxCollider2D>();Vector3 position=floor.transform.localPosition;Quaternion rotation=floor.transform.localRotation;
                Need(surface!=null && surface.Profile==StageArtRollout.Profile("2-1"),marker.objectId+": meadow crayon paint attached");
                Need(surface.JoinedEdgeCount==0,marker.objectId+": falling platform keeps its independent outline");
                var paint=floor.GetComponentsInChildren<MeshRenderer>().First(r=>r.name=="Title crayon material surface");
                var timer=floor.GetComponentsInChildren<TextMesh>().First(t=>t.name=="Timer Number");
                var cracks=floor.GetComponentsInChildren<LineRenderer>().Where(r=>r.name.StartsWith("Crumbling Crack ")).ToArray();
                var old=floor.GetComponentsInChildren<Renderer>().Where(r=>r!=paint && !r.name.StartsWith("Timer ") && !r.name.StartsWith("Crumbling Crack ")).ToArray();
                Need(paint.enabled && timer.GetComponent<Renderer>().enabled && cracks.All(c=>c.enabled),marker.objectId+": paint, timer and cracks are all visible");
                Need(old.All(r=>!r.enabled),marker.objectId+": original terrain paint stays disabled");
                rolloutPosition=new Vector3(floor.transform.position.x,floor.transform.position.y+1,-10);rolloutSize=3.3f;
                if(marker.actionStrength<=1.01f)yield return Capture("crumbling-normal");
                int cycle=floor.CreateNetworkState().Cycle+1;float duration=marker.actionStrength+.7f;
                floor.ApplyNetworkState(new OnlineCrumblingFloorState{Cycle=cycle,Triggered=true,Progress=marker.actionStrength*.5f/duration});
                Need(paint.enabled && timer.GetComponent<Renderer>().enabled && box.enabled,marker.objectId+": warning state preserves timer and collision");
                if(marker.actionStrength<=1.01f)yield return Capture("crumbling-warning");
                floor.ApplyNetworkState(new OnlineCrumblingFloorState{Cycle=cycle,Triggered=true,Broken=true,Progress=(marker.actionStrength+.35f)/duration});
                Need(paint.enabled && !box.enabled && floor.transform.localPosition.y<position.y-.1f,marker.objectId+": paint follows the falling floor and collision turns off");
                if(marker.actionStrength<=1.01f)yield return Capture("crumbling-falling");
                floor.ApplyNetworkState(new OnlineCrumblingFloorState{Cycle=cycle,Triggered=true,Broken=true,Progress=1,RespawnProgress=.4f});
                Need(floor.GetComponentsInChildren<Renderer>().All(r=>!r.enabled) && !box.enabled,marker.objectId+": collapse hides every visual including new paint");
                if(marker.actionStrength<=1.01f)yield return Capture("crumbling-hidden");
                floor.ApplyNetworkState(new OnlineCrumblingFloorState{Cycle=cycle+1});
                Need(paint.enabled && box.enabled && timer.GetComponent<Renderer>().enabled && cracks.All(c=>c.enabled)
                    && old.All(r=>!r.enabled) && floor.transform.localPosition==position && floor.transform.localRotation==rotation,marker.objectId+": reset restores the complete visual and original pose");
                if(marker.actionStrength<=1.01f)yield return Capture("crumbling-restored");
            }
            // Physical contact, local timer, collapse and automatic respawn.
            var target=floors[0];var targetBox=target.GetComponent<BoxCollider2D>();var player=stage.LocalPlayers[0];
            PlaceReviewFeet(player,new Vector2(targetBox.bounds.center.x-2,targetBox.bounds.max.y+.08f));
            Time.timeScale=1;Time.captureFramerate=30;
            for(int i=0;i<45 && !target.HasTriggered;i++)yield return null;
            Need(target.HasTriggered,"real player contact triggers the authored local crumble timer");
            player.GetComponent<Rigidbody2D>().simulated=false;
            for(int i=0;i<70;i++)yield return null;
            Need(target.CreateNetworkState().Broken && !targetBox.enabled && !target.GetComponentsInChildren<Renderer>().Any(r=>r.enabled),"local timer collapses and hides the new terrain paint");
            for(int i=0;i<320;i++)yield return null;
            Need(!target.HasTriggered && targetBox.enabled && target.GetComponentsInChildren<MeshRenderer>().First(r=>r.name=="Title crayon material surface").enabled,"local automatic respawn restores new paint and collision");
            Time.captureFramerate=0;Time.timeScale=1;stage.SelectStage("15-2");Time.timeScale=0;
            yield return null;yield return null;yield return null;
            Object.FindFirstObjectByType<StageChallengeReadyRoomController>()?.Abort();yield return null;yield return null;
            var escape=loader.LoadedStageRoot.GetComponentsInChildren<StageSideBossFloor>().First();
            var escapePaint=escape.GetComponent<TitleCrayonSurface>();var escapeBox=escape.GetComponent<BoxCollider2D>();
            Need(escapePaint!=null && escapePaint.Profile==StageArtRollout.Profile("15-2"),"15-2 special escape floor uses the space crayon palette");
            escape.SetWarning(true);var mesh=escape.GetComponentsInChildren<MeshRenderer>().First(r=>r.name=="Title crayon material surface");
            var block=new MaterialPropertyBlock();mesh.GetPropertyBlock(block);Color warning=block.GetColor("_BaseColor");
            Need(warning.r>.75f && warning.g<.4f,"15-2 warning still turns the new crayon paint red");
            rolloutPosition=new Vector3(escape.transform.position.x,escape.transform.position.y+1,-10);rolloutSize=4;
            yield return Capture("escape-floor-warning");
            escape.StartCoroutine(escape.BreakTemporarily(.12f));
            Need(!escapeBox.enabled && escape.GetComponentsInChildren<Renderer>().All(r=>!r.enabled),"15-2 special collapse hides new paint with its collision");
            Time.timeScale=1;Time.captureFramerate=30;for(int i=0;i<8;i++)yield return null;
            Need(escapeBox.enabled && mesh.enabled,"15-2 special respawn restores new paint and collision");
            mesh.GetPropertyBlock(block);Need(block.GetColor("_BaseColor").r<.75f,"15-2 respawn clears warning tint");
            Time.captureFramerate=0;Time.timeScale=1;overrideRolloutCamera=false;hideRolloutUi=false;
        }
    }
}

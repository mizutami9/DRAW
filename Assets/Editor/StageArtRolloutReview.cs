using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        [Serializable] private sealed class RolloutRow
        {
            public string stage,theme,fill,outline,overview,detail,artOverview;
            public int surfaces,joins,decorations,colliders,players;
            public Vector3 center,size;
        }
        [Serializable] private sealed class RolloutReport {public List<RolloutRow> stages=new List<RolloutRow>();}
        private bool overrideRolloutCamera,hideRolloutUi;
        private Vector3 rolloutPosition;
        private float rolloutSize;
        private void ApplyRolloutShotCamera()
        {
            if(!overrideRolloutCamera)return;
            view.transform.position=rolloutPosition;view.orthographicSize=rolloutSize;
        }
        private IEnumerator ReviewStageRollout()
        {
            language="ja";LocalizationManager.SetLanguage(language);PlayerNameSettings.TrySet("Art QA");ui.CloseOption();
            var result=new RolloutReport();var loader=Object.FindFirstObjectByType<StageLoader>();
            overrideRolloutCamera=true;hideRolloutUi=true;
            int first=int.TryParse(Arg("-rollout-from-world"),out int firstWorld)?firstWorld:1;
            int last=int.TryParse(Arg("-rollout-to-world"),out int lastWorld)?lastWorld:15;
            for(int world=first;world<=last;world++)for(int number=1;number<=3;number++)
            {
                string id=world+"-"+number;
                if(Arg("-rollout-stages")!=null && !Arg("-rollout-stages").Split(',').Contains(id))continue;
                if(Arg("-rollout-only")!=null && Arg("-rollout-only")!=id)continue;
                Time.timeScale=1;stage.SelectStage(id);Time.timeScale=0;
                yield return null;yield return null;yield return null;yield return new WaitForSecondsRealtime(.25f);
                // Art review inspects the actual course, not the off-stage drawing booths.
                Object.FindFirstObjectByType<StageChallengeReadyRoomController>()?.Abort();
                yield return null;yield return null;
                Physics2D.SyncTransforms();
                var root=loader.LoadedStageRoot;
                var director=root.GetComponentInChildren<Stage11ArtDirector>();
                for(int retry=0;director==null && retry<15;retry++){yield return null;director=root.GetComponentInChildren<Stage11ArtDirector>();}
                Debug.Log("[STAGE ART LOAD] requested="+id+" actual="+loader.CurrentStageData?.id+" rootActive="+root.gameObject.activeInHierarchy+" owners="+root.GetComponentsInChildren<Stage11ArtDirector>(true).Length);
                Need(loader.CurrentStageData.id==id && director!=null,id+": themed visual owner survives runtime initialization");
                var surfaces=root.GetComponentsInChildren<TitleCrayonSurface>(true);
                bool hasPlainBox=root.GetComponentsInChildren<BoxCollider2D>(true).Any(b=>!b.isTrigger && b.GetComponentInParent<Rigidbody2D>()==null && b.CompareTag("Ground"));
                Need((surfaces.Length>0 || !hasPlainBox) && surfaces.All(s=>StageArtRollout.MatchesProfile(id,s.Profile)),id+": all applicable rectangular terrain uses its stage palette");
                Need(surfaces.All(s=>s.SourceCollider!=null),id+": every painted rectangle retains its original collider");
                Need(director.GetComponentsInChildren<Collider2D>(true).Length==0 && director.GetComponentsInChildren<Rigidbody2D>(true).Length==0,id+": decoration and feedback add no physics objects");
                Need(root.GetComponentInChildren<ThemedBackdropAmbientAnimator>(true)!=null || root.GetComponentInChildren<SpaceBackdropAnimator>(true)!=null,id+": stage theme has decorative background motion");
                string physics=RolloutPhysics(root);
                director.SetImprovementsVisible(false);director.SetImprovementsVisible(true);
                Need(physics==RolloutPhysics(root),id+": toggling art preserves collider identity, shape and pose");
                Bounds bounds=RolloutBounds(root);
                float ratio=bounds.size.x/Mathf.Max(1,bounds.size.y);
                int width,height;
                if(ratio>=1){width=ratio>6?12288:ratio>3?6144:3840;height=Mathf.RoundToInt(width/Mathf.Clamp(ratio,1,24));}
                else {height=3840;width=Mathf.RoundToInt(height*Mathf.Clamp(ratio,.4f,1));}
                width=(width+1)/2*2;height=(height+1)/2*2;SetRenderSize(width,height);
                rolloutPosition=new Vector3(bounds.center.x,bounds.center.y,-10);
                rolloutSize=Mathf.Max(bounds.extents.y,bounds.extents.x/view.aspect)+.75f;
                yield return Capture("rollout-"+id+"-overview");
                var profile=StageArtRollout.Profile(id);
                var row=new RolloutRow{stage=id,theme=StageArtRollout.Theme(id),fill="#"+ColorUtility.ToHtmlStringRGB(profile.baseColor),outline="#"+ColorUtility.ToHtmlStringRGB(profile.outlineColor),surfaces=surfaces.Length,joins=director.JoinIntervalCount,decorations=director.GetComponentsInChildren<SpriteRenderer>(true).Count(s=>s.name.StartsWith("Meadow ")),colliders=root.GetComponentsInChildren<Collider2D>(true).Length,players=stage.LocalPlayers.Count,center=bounds.center,size=bounds.size,overview=report.shots.Last().image};
                if(id=="11-3")
                {
                    var mover=root.GetComponent<StageMovingGauntletController>();bool moving=mover!=null && mover.enabled;
                    if(mover!=null)mover.enabled=false;
                    var darkness=root.GetComponentsInChildren<Stage11DarknessController>(true);var visible=darkness.Select(d=>d.gameObject.activeSelf).ToArray();
                    foreach(var dark in darkness)dark.gameObject.SetActive(false);
                    yield return Capture("rollout-11-3-art-inspection");row.artOverview=report.shots.Last().image;
                    for(int i=0;i<darkness.Length;i++)darkness[i].gameObject.SetActive(visible[i]);
                    if(mover!=null)mover.enabled=moving;
                }
                SetRenderSize(1920,1080);
                var spawnAnchor=typeof(StageLoader).GetField("spawnPoint",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(loader) as Transform;
                Vector2 spawn=spawnAnchor!=null?(Vector2)spawnAnchor.position:(Vector2)bounds.center;
                if(stage.LocalPlayers.Count>0)PlaceReviewFeet(stage.LocalPlayers[0],spawn);
                rolloutPosition=new Vector3(spawn.x+3,spawn.y+1.5f,-10);rolloutSize=7.5f;
                yield return Capture("rollout-"+id+"-play-scale");row.detail=report.shots.Last().image;
                result.stages.Add(row);File.WriteAllText(Path.Combine(output,"rollout.json"),JsonUtility.ToJson(result,true));
                Debug.Log("[STAGE ART ROLLOUT] "+id+" theme="+row.theme+" surfaces="+row.surfaces+" joins="+row.joins+" decor="+row.decorations+" bounds="+bounds);
            }
            Time.timeScale=1;loader.ShowFallbackStage();Time.timeScale=0;yield return null;yield return null;yield return null;
            Need(!StageArtRollout.Includes("1-0") && !StageArtRollout.Includes("16-1") && loader.LoadedStageRoot.GetComponentInChildren<Stage11ArtDirector>()==null,"title/fallback and stages outside the catalog remain excluded");
            Time.timeScale=1;overrideRolloutCamera=false;hideRolloutUi=false;
        }
        private static string RolloutPhysics(Transform root)
        {
            return string.Join("|",root.GetComponentsInChildren<Collider2D>(true).OrderBy(c=>c.GetInstanceID()).Select(c=>c.GetInstanceID()+":"+c.GetType().Name+":"+c.offset+":"+c.isTrigger+":"+c.enabled+":"+c.transform.position+":"+c.transform.rotation+":"+c.transform.lossyScale+":"+(c is BoxCollider2D b?b.size.ToString():c.bounds.size.ToString())));
        }
        private static Bounds RolloutBounds(Transform root)
        {
            bool found=false;Bounds result=new Bounds(Vector3.zero,Vector3.zero);
            foreach(var item in root.GetComponentsInChildren<StageEditorObject>(true))
            {
                if(!item.gameObject.activeInHierarchy || item.type.ToString().StartsWith("Background"))continue;
                bool physical=false;
                foreach(var box in item.GetComponentsInChildren<BoxCollider2D>(true))
                {
                    physical=true;Vector2 half=box.size*.5f;
                    for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)
                    {
                        Vector3 point=box.transform.TransformPoint(box.offset+new Vector2(half.x*x,half.y*y));
                        if(!found){result=new Bounds(point,Vector3.zero);found=true;}else result.Encapsulate(point);
                    }
                }
                if(!physical)
                {
                    Bounds b=new Bounds(item.transform.position,new Vector3(item.size.x,item.size.y,0));
                    if(!found){result=b;found=true;}else result.Encapsulate(b);
                }
            }
            foreach(var text in root.GetComponentsInChildren<TextMesh>())
            {
                var renderer=text.GetComponent<Renderer>();if(renderer!=null && renderer.bounds.size.sqrMagnitude>0)result.Encapsulate(renderer.bounds);
            }
            foreach(var surface in root.GetComponentsInChildren<TitleCrayonSurface>(true))
            {
                var box=surface.SourceCollider;if(box==null)continue;
                Vector2 half=box.size*.5f;
                for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)
                {
                    Vector3 point=box.transform.TransformPoint(box.offset+new Vector2(half.x*x,half.y*y));
                    if(!found){result=new Bounds(point,Vector3.zero);found=true;}else result.Encapsulate(point);
                }
            }
            foreach(var box in root.GetComponentsInChildren<BoxCollider2D>())
            {
                if(box.isTrigger || !box.CompareTag("Ground"))continue;
                Vector2 half=box.size*.5f;
                for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)
                {Vector3 point=box.transform.TransformPoint(box.offset+new Vector2(half.x*x,half.y*y));if(!found){result=new Bounds(point,Vector3.zero);found=true;}else result.Encapsulate(point);}
            }
            if(root.GetComponent<StageFlyingPlatformBossController>()!=null || root.GetComponent<StageIcicleSeesawSurvivalController>()!=null)
                foreach(var renderer in root.GetComponentsInChildren<Renderer>())
                    if(renderer.enabled && renderer.GetComponentInParent<Stage11ArtDirector>()==null && renderer.GetComponentInParent<SpaceBackdropAnimator>()==null && renderer.GetComponentInParent<ThemedBackdropAmbientAnimator>()==null)
                        result.Encapsulate(renderer.bounds);
            if(!found || result.size.x<2 || result.size.y<2)result=StageArtRollout.ArtBounds(root);
            result.Expand(new Vector3(1,1,0));return result;
        }
    }
}

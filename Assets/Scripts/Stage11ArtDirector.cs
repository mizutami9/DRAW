using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    // A stage-owned visual pass. It never writes stage data, colliders or network state.
    public sealed class Stage11ArtDirector : MonoBehaviour
    {
        private Transform stageRoot, decorations;
        private TitleCrayonSurface[] surfaces;
        private readonly HashSet<string> controlled = new HashSet<string>();
        private readonly List<SpriteRenderer> faded = new List<SpriteRenderer>();
        private readonly List<Color> originalColors = new List<Color>();
        private readonly List<Renderer> oldSeamPaint = new List<Renderer>();
        private readonly List<bool> oldSeamEnabled = new List<bool>();
        private bool improvements;
        private global::Stage11QuietMotion quietMotion;
        private Stage11PlayFeedback feedback;
        private string stageId="1-1";
        private bool rebuildQueued;
        private float refreshAfter;
        public int JoinIntervalCount { get; private set; }
        public int StaticSurfaceCount { get; private set; }

        public static Stage11ArtDirector Install(Transform root, StageObjectData[] objects,string id="1-1")
        {
            var existing=root.GetComponentInChildren<Stage11ArtDirector>();if(existing!=null)return existing;
            var owner=new GameObject(id+" visual art director");owner.transform.SetParent(root,false);
            var director=owner.AddComponent<Stage11ArtDirector>();
            director.stageId=id;
            director.stageRoot=root;director.surfaces=root.GetComponentsInChildren<TitleCrayonSurface>(true);
            foreach(var item in objects)
                if(item!=null && !string.IsNullOrEmpty(item.linkTargetId))director.controlled.Add(item.linkTargetId);
            foreach(var item in root.GetComponentsInChildren<StageEditorObject>(true))
                if(!string.IsNullOrEmpty(item.linkTargetId))director.controlled.Add(item.linkTargetId);
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
                if(renderer.name.StartsWith("Connected Terrain Seam"))
                {director.oldSeamPaint.Add(renderer);director.oldSeamEnabled.Add(renderer.enabled);}
            foreach(var item in root.GetComponentsInChildren<StageEditorObject>(true))
            {
                bool distant=item.type==StageObjectType.BackgroundMountain || item.type==StageObjectType.BackgroundCloud
                    || item.type==StageObjectType.BackgroundTree || item.type==StageObjectType.BackgroundSun
                    || item.type==StageObjectType.BackgroundDonut || item.type==StageObjectType.BackgroundIceCream
                    || item.type==StageObjectType.BackgroundCoffeeCup;
                if(!distant)continue;
                foreach(var sprite in item.GetComponentsInChildren<SpriteRenderer>(true))
                { director.faded.Add(sprite);director.originalColors.Add(sprite.color); }
            }
            director.AddDecorationLayer();
            director.quietMotion=owner.AddComponent<global::Stage11QuietMotion>();
            director.quietMotion.Configure(root,director.decorations,StageArtRollout.Theme(id)=="Meadow");
            director.feedback=owner.AddComponent<Stage11PlayFeedback>();
            director.feedback.Configure(root,id);
            director.SetImprovementsVisible(true,true);
            StageArtRollout.Register(root,director);
            return director;
        }
        public void AddDecorationLayer()
        {
            if(decorations==null)decorations=stageId=="1-1"?global::Stage11MeadowDecoration.Build(transform):StageArtDecoration.Build(transform,stageRoot,stageId);
            decorations.gameObject.SetActive(improvements);
        }
        public void SetImprovementsVisible(bool enabled, bool includeScenery=true)
        {
            improvements=enabled;JoinIntervalCount=0;StaticSurfaceCount=0;
            foreach(var surface in surfaces)
            {
                if(surface==null)continue;
                var intervals=new List<Vector4>();
                bool eligible=IsStatic(surface);
                if(enabled && eligible)
                {
                    StaticSurfaceCount++;
                    foreach(var other in surfaces)
                        if(other!=surface && other.Profile==surface.Profile && IsStatic(other))AddSharedEdges(surface,other,intervals);
                }
                JoinIntervalCount+=intervals.Count;
                var marker=surface.GetComponentInParent<StageEditorObject>(true);
                bool falling=marker!=null && marker.type==StageObjectType.FallingFloor;
                bool moving=surface.GetComponentInParent<Rigidbody2D>()!=null;
                surface.SetJoinedPainting(enabled?intervals:null,enabled && !falling && !moving);
            }
            for(int i=0;i<oldSeamPaint.Count;i++)
                if(oldSeamPaint[i]!=null)oldSeamPaint[i].enabled=!enabled && oldSeamEnabled[i];
            for(int i=0;i<faded.Count;i++)
            {
                if(faded[i]==null)continue;
                Color color=originalColors[i];
                if(enabled && includeScenery)color.a*=.48f;
                faded[i].color=color;
            }
            if(decorations!=null)decorations.gameObject.SetActive(enabled && includeScenery);
            if(quietMotion!=null)quietMotion.enabled=enabled && includeScenery;
            if(feedback!=null)feedback.enabled=enabled && includeScenery;
        }
        [ContextMenu("Show previous 1-1 art")]
        private void RestorePreviousArt()=>SetImprovementsVisible(false);
        [ContextMenu("Show improved 1-1 art")]
        private void ShowImprovedArt()=>SetImprovementsVisible(true);
        [ContextMenu("Show original terrain artwork")]
        private void ShowOriginalTerrain(){foreach(var surface in surfaces)if(surface!=null)surface.SetOriginalVisible(true);SetImprovementsVisible(false);}
        [ContextMenu("Show themed crayon artwork")]
        private void ShowThemedTerrain(){foreach(var surface in surfaces)if(surface!=null)surface.SetOriginalVisible(false);SetImprovementsVisible(true);}
        private bool IsStatic(TitleCrayonSurface surface)
        {
            if(surface==null || !surface.gameObject.activeInHierarchy || surface.GetComponentInParent<Rigidbody2D>()!=null)return false;
            var item=surface.GetComponentInParent<StageEditorObject>(true);
            if(item==null)return surface.SourceCollider!=null && surface.SourceCollider.CompareTag("Ground") && surface.GetComponent<StageSideBossFloor>()==null;
            if(item.type==StageObjectType.FallingFloor || controlled.Contains(item.objectId))return false;
            float angle=Mathf.Repeat(surface.transform.eulerAngles.z,90f);
            return angle<.1f || angle>89.9f;
        }
        private static void AddSharedEdges(TitleCrayonSurface current,TitleCrayonSurface neighbor,List<Vector4> result)
        {
            const float tolerance=.015f;
            Bounds bounds=neighbor.SourceCollider.bounds;
            Vector2 min=new Vector2(float.MaxValue,float.MaxValue),max=new Vector2(float.MinValue,float.MinValue);
            for(int x=0;x<2;x++)for(int y=0;y<2;y++)
            {
                Vector2 p=current.transform.InverseTransformPoint(new Vector3(x==0?bounds.min.x:bounds.max.x,y==0?bounds.min.y:bounds.max.y,0));
                min=Vector2.Min(min,p);max=Vector2.Max(max,p);
            }
            Vector2 half=current.SurfaceSize*.5f;
            if(min.y<=half.y+tolerance && max.y>half.y+tolerance)AddInterval(result,min.x,max.x,-half.x,half.x,0);
            if(max.y>=-half.y-tolerance && min.y<-half.y-tolerance)AddInterval(result,min.x,max.x,-half.x,half.x,1);
            if(max.x>=-half.x-tolerance && min.x<-half.x-tolerance)AddInterval(result,min.y,max.y,-half.y,half.y,2);
            if(min.x<=half.x+tolerance && max.x>half.x+tolerance)AddInterval(result,min.y,max.y,-half.y,half.y,3);
        }
        public void QueueTerrainRefresh(){rebuildQueued=true;}
        public void TrackVisualObject(StageEditorObject item){if(feedback!=null)feedback.TrackObject(item);}
        private void LateUpdate()
        {
            if(!rebuildQueued || Time.time<refreshAfter)return;
            rebuildQueued=false;refreshAfter=Time.time+.25f;
            StageArtRollout.ApplyProceduralTerrain(stageId,stageRoot);
            surfaces=stageRoot.GetComponentsInChildren<TitleCrayonSurface>(true);
            foreach(var item in stageRoot.GetComponentsInChildren<StageEditorObject>(true))
                if(!string.IsNullOrEmpty(item.linkTargetId))controlled.Add(item.linkTargetId);
            SetImprovementsVisible(improvements,decorations!=null && decorations.gameObject.activeSelf);
        }
        private void OnDestroy(){StageArtRollout.Unregister(stageRoot,this);}
        private static void AddInterval(List<Vector4> result,float min,float max,float edgeMin,float edgeMax,int side)
        {
            float a=Mathf.Max(min,edgeMin),b=Mathf.Min(max,edgeMax);
            if(b-a>.025f && result.Count<32)result.Add(new Vector4(a,b,side,0));
        }
    }
}

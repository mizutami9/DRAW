using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    // Deterministic, sprite-only clusters. Important objects and narrow ledges
    // retain clear space; factory/space stages keep their existing ambient art.
    public static class StageArtDecoration
    {
        public static Transform Build(Transform parent,Transform stageRoot,string stageId)
        {
            var layer=new GameObject("Stage themed crayon decoration").transform;layer.SetParent(parent,false);
            string theme=StageArtRollout.Theme(stageId);
            var items=stageRoot.GetComponentsInChildren<StageEditorObject>(true);
            var controlled=new HashSet<string>();var protectedAreas=new List<Bounds>();
            var floors=new List<BoxCollider2D>();var allBoxes=new List<BoxCollider2D>();
            foreach(var item in items)if(!string.IsNullOrEmpty(item.linkTargetId))controlled.Add(item.linkTargetId);
            foreach(var item in items)
            {
                string kind=item.type.ToString();
                bool solid=item.type==StageObjectType.Platform || item.type==StageObjectType.Wall || item.type==StageObjectType.Ceiling || item.type==StageObjectType.StageBoundary;
                if(solid)
                {
                    foreach(var box in item.GetComponentsInChildren<BoxCollider2D>(true))
                    {
                        if(!box.gameObject.activeInHierarchy || box.isTrigger)continue;allBoxes.Add(box);
                        float angle=Mathf.Abs(Mathf.DeltaAngle(0,box.transform.eulerAngles.z));
                        if(item.type==StageObjectType.Platform && angle<.1f && !controlled.Contains(item.objectId)
                            && box.GetComponentInParent<Rigidbody2D>()==null && box.bounds.size.x>=4f)floors.Add(box);
                    }
                }
                else if(!kind.StartsWith("Background"))
                {
                    Bounds area=new Bounds(item.transform.position,new Vector3(Mathf.Max(.6f,item.size.x),Mathf.Max(.6f,item.size.y),2));
                    foreach(var c in item.GetComponentsInChildren<Collider2D>(true))if(c.enabled)area.Encapsulate(c.bounds);
                    area.Expand(new Vector3(1.2f,1.3f,4));protectedAreas.Add(area);
                }
            }
            foreach(var surface in stageRoot.GetComponentsInChildren<TitleCrayonSurface>(true))
            {
                var box=surface.SourceCollider;
                if(box==null || !box.gameObject.activeInHierarchy || allBoxes.Contains(box))continue;
                allBoxes.Add(box);
                if(box.GetComponentInParent<StageEditorObject>()==null && box.GetComponentInParent<Rigidbody2D>()==null
                    && box.bounds.size.x>=4 && box.bounds.size.y<3 && box.name.Contains("Floor"))floors.Add(box);
            }
            // Custom controllers also have buttons and hazards without editor metadata.
            foreach(var collider in stageRoot.GetComponentsInChildren<Collider2D>())
                if((collider.isTrigger || collider.gameObject.layer!=6) && collider.enabled)
                {var area=collider.bounds;area.Expand(new Vector3(1.2f,1.3f,4));protectedAreas.Add(area);}
            if(theme=="Meadow" || theme=="Cave" || theme=="Underwater" || theme=="NightCity" || theme=="Snowfield" || theme=="AmusementPark")
            {
                int groups=0;
                foreach(var floor in floors)
                {
                    if(groups>=14)break;
                    Bounds b=floor.bounds;
                    var marker=floor.GetComponentInParent<StageEditorObject>();
                    uint seed=Hash(stageId+"|"+(marker!=null?marker.objectId:floor.name)+"|"
                        +floor.offset.x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+","+floor.offset.y.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                    float x=Mathf.Lerp(b.min.x+.8f,b.max.x-.8f,.22f+(seed%570)/1000f);
                    Vector3 point=new Vector3(x,b.max.y+.24f,0);
                    bool clear=true;
                    foreach(var area in protectedAreas)if(area.Contains(point)){clear=false;break;}
                    if(!clear)continue;
                    foreach(var other in allBoxes)if(other!=floor && other.bounds.Contains(point)){clear=false;break;}
                    if(!clear)continue;
                    string first=theme=="Meadow" || theme=="AmusementPark"?"grass":theme=="Snowfield"?"snow-crystal":"moss";
                    string second=theme=="Meadow"?(seed%3==0?"flower":"four-leaf-clover"):theme=="Cave"?"mushroom":theme=="Underwater"?"moss":"moss";
                    Color tint=theme=="NightCity"?new Color(.65f,.75f,1f,.32f):theme=="Underwater"?new Color(.65f,.9f,.83f,.4f):theme=="Cave"?new Color(.82f,.85f,.75f,.38f):new Color(1,1,1,.54f);
                    if(theme=="Snowfield"){second="snow-crystal";tint=new Color(.8f,.93f,1,.22f);}
                    if(theme=="AmusementPark")second="flower";
                    Add(layer,first,new Vector2(x,b.max.y),new Vector2(.65f,.32f),tint,6,true);
                    // Keep the second sprite inside the same checked exclusion area.
                    Vector3 secondPoint=point+Vector3.right*.45f;
                    foreach(var area in protectedAreas)if(area.Contains(secondPoint)){clear=false;break;}
                    foreach(var other in allBoxes)if(other!=floor && other.bounds.Contains(secondPoint)){clear=false;break;}
                    if(clear && x+.7f<b.max.x-.3f)Add(layer,second,new Vector2(x+.45f,b.max.y),new Vector2(.28f,.32f),tint,6,true);
                    groups++;
                }
            }
            {
                Bounds bounds=allBoxes.Count>0?allBoxes[0].bounds:StageArtRollout.ArtBounds(stageRoot);foreach(var box in allBoxes)bounds.Encapsulate(box.bounds);
                string[] motifs=theme=="Meadow"?new[]{"mountain","cloud","tree"}:theme=="Cave"?new[]{"fossil","crystal","moss"}:theme=="Underwater"?new[]{"moss","bubbles","moss"}:theme=="NightCity"?new[]{"cloud","moon","cloud"}:theme=="Factory"?new[]{"gear","chain","bolt"}:theme=="Snowfield"?new[]{"mountain","snow-crystal","cloud"}:theme=="AmusementPark"?new[]{"balloon","cloud","confetti"}:theme=="CompetitionArena"?new[]{"trophy","medal","confetti"}:new[]{"planet","comet","planet"};
                for(int i=0;i<3;i++)
                {
                    Vector2 pos=new Vector2(Mathf.Lerp(bounds.min.x,bounds.max.x,.2f+i*.3f),Mathf.Lerp(bounds.min.y,bounds.max.y,.62f+(i%2)*.18f));
                    Add(layer,motifs[i],pos,new Vector2(i==1?4f:6f,3.5f),new Color(1,1,1,theme=="Space"?.08f:.065f),-11,false);
                    if(theme=="Meadow" && i<2)
                    {
                        var anchor=new GameObject("Meadow butterfly anchor").transform;anchor.SetParent(layer,false);
                        anchor.position=pos+Vector2.down*2;
                    }
                }
                var rect=new Rect(bounds.min.x,bounds.min.y,Mathf.Max(4,bounds.size.x),Mathf.Max(4,bounds.size.y));
                int seed=unchecked((int)Hash(stageId+"|art-ambient"));
                if(theme=="Space")
                {
                    if(stageRoot.GetComponentInChildren<SpaceBackdropAnimator>(true)==null)
                    {
                        var ambient=new GameObject("Crayon space ambience");ambient.transform.SetParent(layer,false);
                        ambient.AddComponent<SpaceBackdropAnimator>().Configure(rect,seed);
                    }
                }
                else if(stageRoot.GetComponentInChildren<ThemedBackdropAmbientAnimator>(true)==null)
                {
                    var ambient=new GameObject("Crayon themed ambience");ambient.transform.SetParent(layer,false);
                    var value=theme=="Meadow"?ThemedBackdropAmbientAnimator.AmbientTheme.Nature:theme=="Cave"?ThemedBackdropAmbientAnimator.AmbientTheme.Cave:theme=="Underwater"?ThemedBackdropAmbientAnimator.AmbientTheme.Underwater:theme=="NightCity"?ThemedBackdropAmbientAnimator.AmbientTheme.NightCity:theme=="Factory"?ThemedBackdropAmbientAnimator.AmbientTheme.Factory:theme=="Snowfield"?ThemedBackdropAmbientAnimator.AmbientTheme.Snowfield:theme=="AmusementPark"?ThemedBackdropAmbientAnimator.AmbientTheme.AmusementPark:ThemedBackdropAmbientAnimator.AmbientTheme.CompetitionArena;
                    ambient.AddComponent<ThemedBackdropAmbientAnimator>().Configure(value,rect,seed);
                }
            }
            return layer;
        }
        private static uint Hash(string value){uint h=2166136261;foreach(char c in value){h^=c;h*=16777619;}return h;}
        private static void Add(Transform layer,string name,Vector2 p,Vector2 size,Color color,int order,bool bottom)
        {
            var sprite=Resources.Load<Sprite>("StageDecorations/CrayonSet/"+name);
            if(sprite==null)sprite=Resources.Load<Sprite>("StageDecorations/"+name+"-doodle");if(sprite==null)return;
            float scale=Mathf.Min(size.x/sprite.bounds.size.x,size.y/sprite.bounds.size.y);
            if(bottom)
            {
                float low=sprite.bounds.min.y;var vertices=sprite.vertices;
                if(vertices.Length>0){low=vertices[0].y;foreach(var v in vertices)low=Mathf.Min(low,v.y);}
                p.y-=low*scale;
            }
            var go=new GameObject("Meadow "+name);go.transform.SetParent(layer,false);go.transform.position=p;go.transform.localScale=Vector3.one*scale;
            var renderer=go.AddComponent<SpriteRenderer>();renderer.sprite=sprite;renderer.color=color;renderer.sortingOrder=order;
        }
    }
}

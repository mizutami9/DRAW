using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    // Stage-owned presentation only. Reads existing physical/replicated results.
    public sealed class Stage11PlayFeedback : MonoBehaviour
    {
        private sealed class Actor
        {
            public PlayerController2D player;
            public BodyBuilder builder;
            public PlayerCarryController carry;
            public int landing;
            public Vector2 feet;
        }
        private sealed class Prop
        {
            public int instanceId;
            public StageEditorObject item;
            public Rigidbody2D body;
            public JumpPad pad;
            public int sequence;
            public bool active;
            public float next;
        }
        private sealed class Mark
        {
            public Color tint;
            public SpriteRenderer renderer;
            public Vector3 origin, velocity, scale;
            public float born, life, alpha, turn;
        }
        private readonly List<Actor> actors = new List<Actor>(4);
        private readonly List<Prop> props = new List<Prop>();
        private readonly HashSet<int> trackedProps=new HashSet<int>();
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[24];
        private readonly Mark[] marks = new Mark[32];
        private StageGimmickLinkController links;
        private Sprite puff, star;
        private Color puffTint=Color.white;
        private float refreshAt;
        private int cursor;
        public int LandingCount { get; private set; }
        public int CrateCount { get; private set; }
        public int SpringCount { get; private set; }
        public int SuccessCount { get; private set; }
        public int PoolSize => marks.Length;

        public void Configure(Transform stageRoot,string stageId="1-1")
        {
            links=stageRoot.GetComponent<StageGimmickLinkController>();
            puff=Resources.Load<Sprite>("UI/Stage11Feedback/landing-puff");
            string theme=StageArtRollout.Theme(stageId);
            if(theme=="Underwater")puff=Resources.Load<Sprite>("StageDecorations/CrayonSet/bubbles");
            else if(theme=="Snowfield")puffTint=new Color(.65f,.85f,1f,1f);
            else if(theme=="Cave" || theme=="Factory")puffTint=new Color(.78f,.86f,.92f,1);
            else if(theme=="NightCity" || theme=="Space")puffTint=new Color(.72f,.8f,1,1);
            star=Resources.Load<Sprite>("StageDecorations/CrayonSet/star");
            foreach(var item in stageRoot.GetComponentsInChildren<StageEditorObject>(true))
                TrackObject(item);
            for(int i=0;i<marks.Length;i++)
            {
                var go=new GameObject("Crayon feedback (pooled)");go.transform.SetParent(transform,false);
                var renderer=go.AddComponent<SpriteRenderer>();renderer.sortingOrder=9;renderer.enabled=false;
                marks[i]=new Mark{renderer=renderer};
            }
            RefreshActors();
        }
        public void TrackObject(StageEditorObject item)
        {
            if(item==null || trackedProps.Contains(item.GetInstanceID()))return;
            var pad=item.GetComponentInChildren<JumpPad>(true);
            if(item.type!=StageObjectType.WoodBox && pad==null && string.IsNullOrEmpty(item.linkTargetId))return;
            var prop=new Prop{instanceId=item.GetInstanceID(),item=item,body=item.GetComponent<Rigidbody2D>(),pad=pad};
            prop.sequence=pad!=null?pad.VisualLaunchSequence:0;
            prop.active=links!=null && links.IsVisualLinkActive(item.objectId);
            trackedProps.Add(prop.instanceId);props.Add(prop);
        }
        private void RefreshActors()
        {
            foreach(var player in FindObjectsByType<PlayerController2D>(FindObjectsSortMode.None))
            {
                bool known=false;
                foreach(var actor in actors)if(actor.player==player){known=true;break;}
                if(known)continue;
                var actorToAdd=new Actor{player=player,builder=player.GetComponent<BodyBuilder>(),carry=player.GetComponent<PlayerCarryController>(),landing=player.VisualLandingEventSequence};
                actorToAdd.feet=Feet(actorToAdd);actors.Add(actorToAdd);
            }
            actors.RemoveAll(actor=>actor.player==null);
            for(int i=props.Count-1;i>=0;i--)if(props[i].item==null){trackedProps.Remove(props[i].instanceId);props.RemoveAt(i);}
            refreshAt=Time.time+1f;
        }
        private static Vector2 Feet(Actor actor)
        {
            if(actor.builder!=null && actor.builder.TryGetCameraDrawingBounds(out Bounds bounds))return new Vector2(bounds.center.x,bounds.min.y);
            return actor.player.transform.position;
        }
        private void Update()
        {
            if(Time.time>=refreshAt)RefreshActors();
            foreach(var actor in actors)
            {
                if(actor.player==null || !actor.player.gameObject.activeInHierarchy)continue;
                Vector2 feet=Feet(actor);
                int sequence=actor.player.VisualLandingEventSequence;
                if(sequence>actor.landing && !actor.player.IsFriendCarried)
                {
                    LandingCount++;
                    EmitLanding(actor, feet);
                }
                actor.landing=sequence;
                // Remote pad physics are intentionally not executed. Infer its visual only
                // from a replicated upward crossing of the actual launch surface.
                if(!actor.player.ControlsEnabled && feet.y-actor.feet.y>Time.deltaTime*3f)
                    foreach(var prop in props)
                    {
                        if(prop.pad==null || Time.time<prop.next)continue;
                        Vector2 p=prop.pad.transform.position;
                        if(Mathf.Abs(actor.feet.x-p.x)<1f && Mathf.Abs(actor.feet.y-p.y)<.65f)Spring(prop);
                    }
                actor.feet=feet;
            }
            foreach(var prop in props)
            {
                if(prop.item==null || !prop.item.gameObject.activeInHierarchy)continue;
                if(prop.pad!=null && prop.pad.VisualLaunchSequence!=prop.sequence)
                {
                    prop.sequence=prop.pad.VisualLaunchSequence;
                    if(Time.time>=prop.next)Spring(prop);
                }
                if(links!=null && !string.IsNullOrEmpty(prop.item.linkTargetId))
                {
                    bool active=links.IsVisualLinkActive(prop.item.objectId);
                    if(active && !prop.active)
                    {
                        SuccessCount++;
                        Vector2 p=prop.item.transform.position;
                        Emit(star,p+new Vector2(-.28f,.45f),Vector2.one*.32f,.6f,.85f,new Vector2(-.1f,.45f),-15);
                        Emit(star,p+new Vector2(.24f,.68f),Vector2.one*.23f,.5f,.7f,new Vector2(.1f,.35f),20);
                    }
                    prop.active=active;
                }
                if(prop.item.type!=StageObjectType.WoodBox || prop.body==null || Time.time<prop.next)continue;
                Vector2 v=prop.body.linearVelocity;
                if(Mathf.Abs(v.x)<.55f || Mathf.Abs(v.y)>1f || !prop.body.simulated)continue;
                bool held=false;
                foreach(var actor in actors)if(actor.carry!=null && actor.carry.IsHoldingTarget(prop.item.transform)){held=true;break;}
                if(held)continue;
                int count=prop.body.GetContacts(contacts);bool grounded=false;
                for(int i=0;i<count;i++)if(contacts[i].normal.y>.45f){grounded=true;break;}
                if(!grounded)continue;
                var box=prop.item.GetComponent<Collider2D>();if(box==null)continue;
                Bounds b=box.bounds;
                CrateCount++;prop.next=Time.time+.32f;
                Emit(puff,new Vector2(b.center.x-Mathf.Sign(v.x)*b.extents.x,b.min.y+.14f),new Vector2(.65f,.35f),.33f,.6f,new Vector2(-Mathf.Sign(v.x)*.2f,.1f),0);
            }
            foreach(var mark in marks)
            {
                if(mark==null || !mark.renderer.enabled)continue;
                float age=(Time.time-mark.born)/mark.life;
                if(age>=1f){mark.renderer.enabled=false;continue;}
                mark.renderer.transform.position=mark.origin+mark.velocity*(Time.time-mark.born);
                mark.renderer.transform.localScale=mark.scale*(.82f+.32f*age);
                mark.renderer.transform.rotation=Quaternion.Euler(0,0,mark.turn*age);
                Color tint=mark.tint;tint.a=mark.alpha*Mathf.Min(1f,age*10f)*(1f-age);mark.renderer.color=tint;
            }
        }
        private void Spring(Prop prop)
        {
            prop.next=Time.time+.3f;SpringCount++;
            Vector2 p=prop.pad.transform.position;
            Emit(star,p+new Vector2(-.42f,.35f),Vector2.one*.33f,.42f,.8f,new Vector2(-.35f,.6f),-30);
            Emit(star,p+new Vector2(.42f,.35f),Vector2.one*.28f,.38f,.72f,new Vector2(.35f,.55f),30);
        }
        private void EmitLanding(Actor actor, Vector2 feet)
        {
            switch (actor.player.CurrentSpecies)
            {
                case DrawManager.Species.Cat:
                    Emit(puff,feet+new Vector2(-.24f,.1f),new Vector2(.55f,.28f),.25f,.62f,new Vector2(-.9f,.08f),-12);
                    Emit(puff,feet+new Vector2(.24f,.1f),new Vector2(.55f,.28f),.25f,.62f,new Vector2(.9f,.08f),12);
                    break;
                case DrawManager.Species.Bird:
                    Emit(puff,feet+new Vector2(-.22f,.2f),new Vector2(.4f,.64f),.55f,.48f,new Vector2(-.42f,.9f),-28);
                    Emit(puff,feet+new Vector2(.22f,.2f),new Vector2(.4f,.64f),.55f,.48f,new Vector2(.42f,.9f),28);
                    break;
                case DrawManager.Species.Slime:
                    Color slime = Color.Lerp(actor.builder != null ? actor.builder.PlayerColor : Color.green, Color.white, .25f);
                    Emit(puff,feet+Vector2.up*.045f,new Vector2(1.45f,.18f),.42f,.84f,Vector2.zero,0,slime);
                    for(int i=0;i<4;i++)
                    {
                        float side=i<2?-1f:1f;
                        Emit(puff,feet+new Vector2(side*.2f,.12f),new Vector2(.17f,.25f),.3f,.78f,new Vector2(side*(.8f+i*.1f),.45f+(i%2)*.4f),side*45,slime);
                    }
                    break;
                default:
                    Emit(puff,feet+Vector2.up*.18f,new Vector2(1.2f,.6f),.42f,.85f,Vector2.up*.15f,0);
                    break;
            }
        }
        private void Emit(Sprite sprite,Vector2 p,Vector2 size,float life,float alpha,Vector2 drift,float turn,Color? tint=null)
        {
            if(sprite==null)return;
            var mark=marks[cursor++%marks.Length];
            mark.renderer.sprite=sprite;mark.renderer.enabled=true;
            mark.renderer.sortingOrder=sprite==puff?14:9;
            mark.tint=tint ?? (sprite==puff?puffTint:Color.white);
            mark.origin=new Vector3(p.x,p.y,0);mark.velocity=drift;mark.born=Time.time;mark.life=life;mark.alpha=alpha;mark.turn=turn;
            mark.scale=new Vector3(size.x/Mathf.Max(.001f,sprite.bounds.size.x),size.y/Mathf.Max(.001f,sprite.bounds.size.y),1);
        }
        private void OnDisable()
        {
            foreach(var mark in marks)if(mark!=null)mark.renderer.enabled=false;
        }
        private void OnEnable()
        {
            foreach(var actor in actors)if(actor.player!=null){actor.landing=actor.player.VisualLandingEventSequence;actor.feet=Feet(actor);}
            foreach(var prop in props)
            {
                if(prop.pad!=null)prop.sequence=prop.pad.VisualLaunchSequence;
                if(prop.item!=null)prop.active=links!=null && links.IsVisualLinkActive(prop.item.objectId);
            }
        }
    }
}

using UnityEngine;

namespace DrawBody.Prototype
{
    // Opt-in title and 1-1 trial: no collider, physics or common material changes.
    [DisallowMultipleComponent]
    public sealed class TitleCrayonSurface : MonoBehaviour
    {
        [SerializeField] private TitleCrayonSurfaceProfile profile;
        private Mesh mesh;
        private Material material;
        private MeshRenderer surface;
        private MaterialPropertyBlock properties;
        private Vector2 size;
        private Renderer[] previousRenderers;
        private bool[] previousEnabled;
        private int preview = 1;
        private readonly Vector4[] joinedEdges = new Vector4[32];
        private int joinedCount;
        private bool worldPainting;
        private BoxCollider2D sourceCollider;
        private bool warningTint;
        public BoxCollider2D SourceCollider => sourceCollider!=null?sourceCollider:GetComponent<BoxCollider2D>();

        public TitleCrayonSurfaceProfile Profile => profile;
        public Vector2 SurfaceSize => size;
        public int JoinedEdgeCount => joinedCount;
        public bool UsesWorldPainting => worldPainting;
        public void SetJoinedPainting(System.Collections.Generic.IList<Vector4> intervals, bool useWorldPainting)
        {
            joinedCount=intervals!=null?Mathf.Min(joinedEdges.Length,intervals.Count):0;
            for(int i=0;i<joinedCount;i++)joinedEdges[i]=intervals[i];
            worldPainting=useWorldPainting;Apply();
        }
        public int OriginalEnabledRendererCount
        {
            get { int count=0; if(previousEnabled != null) foreach(bool active in previousEnabled) if(active)count++; return count; }
        }

        public static TitleCrayonSurface Attach(StageEditorObject item, TitleCrayonSurfaceProfile appearance = null)
        {
            if (item == null || (item.type != StageObjectType.Platform && item.type != StageObjectType.Wall && item.type != StageObjectType.Ceiling && item.type != StageObjectType.FallingFloor
                && item.type != StageObjectType.IceFloor && item.type != StageObjectType.SlipperySlope && item.type != StageObjectType.MovingPlatform)) return null;
            var component = item.GetComponent<TitleCrayonSurface>();
            if (component == null) component = item.gameObject.AddComponent<TitleCrayonSurface>();
            component.Initialize(item.size, appearance);
            return component;
        }
        public static void AttachFrame(GameObject frame, TitleCrayonSurfaceProfile appearance)
        {
            foreach(var box in frame.GetComponentsInChildren<BoxCollider2D>(true))
            {
                var component=box.GetComponent<TitleCrayonSurface>();
                if(component==null)component=box.gameObject.AddComponent<TitleCrayonSurface>();
                component.Initialize(box.size,appearance);
            }
            // The old paper seam patches belong to the old frame paint only.
            foreach(Transform child in frame.transform)
                if(child.name.StartsWith("Connected Terrain Seam"))
                    foreach(var renderer in child.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
        }
        public static void AttachRectangularTerrain(GameObject owner, TitleCrayonSurfaceProfile appearance)
        {
            if(owner==null || owner.GetComponentInChildren<TitleCrayonSurface>(true)!=null)return;
            var boxes=owner.GetComponents<BoxCollider2D>();
            if(boxes.Length==0)return;
            if(boxes.Length==1 && boxes[0].offset==Vector2.zero)
            { Attach(owner.GetComponent<StageEditorObject>(),appearance);return; }
            // Connected rectangles keep every original collider and ID. Only their
            // paint is split into child quads so partial joins can share an outline.
            var originals=owner.GetComponentsInChildren<Renderer>(true);
            var states=new bool[originals.Length];
            int order=10;
            for(int i=0;i<originals.Length;i++){states[i]=originals[i].enabled;order=Mathf.Max(order,originals[i].sortingOrder);originals[i].enabled=false;}
            for(int i=0;i<boxes.Length;i++)
            {
                var proxy=new GameObject("Joined crayon rectangle "+i);proxy.transform.SetParent(owner.transform,false);
                proxy.transform.localPosition=boxes[i].offset;
                var surface=proxy.AddComponent<TitleCrayonSurface>();surface.sourceCollider=boxes[i];
                surface.Initialize(boxes[i].size,appearance);
                if(surface.surface!=null){surface.surface.sortingOrder=order;if(originals.Length>0)surface.surface.sortingLayerID=originals[0].sortingLayerID;}
                if(i==0){surface.previousRenderers=originals;surface.previousEnabled=states;}
            }
        }
        public static TitleCrayonSurface AttachColliderTerrain(BoxCollider2D box,TitleCrayonSurfaceProfile appearance)
        {
            if(box==null)return null;
            var component=box.GetComponent<TitleCrayonSurface>();
            if(component!=null)return component;
            if(box.offset!=Vector2.zero)return null;
            component=box.gameObject.AddComponent<TitleCrayonSurface>();component.sourceCollider=box;
            component.Initialize(box.size,appearance);return component;
        }
        public void SetWarningTint(bool value){if(warningTint==value)return;warningTint=value;Apply();}
        public void SetAppearance(TitleCrayonSurfaceProfile appearance)
        {
            if(appearance==null)return;
            profile=appearance;preview=1;Apply();
        }
        private void Initialize(Vector2 dimensions, TitleCrayonSurfaceProfile appearance)
        {
            if (surface != null) return;
            profile = appearance != null ? appearance : Resources.Load<TitleCrayonSurfaceProfile>("UI/TitleRenewal/CrayonSurface");
            Shader shader = Resources.Load<Shader>("UI/TitleRenewal/TitleCrayonSurface");
            if (profile == null || shader == null || profile.fillTexture == null || profile.outlineTexture == null)
            { Debug.LogError("Title crayon surface assets missing", this); return; }
            size = dimensions;
            previousRenderers = GetComponentsInChildren<Renderer>(true);
            previousEnabled = new bool[previousRenderers.Length];
            int order = 10;
            for (int i = 0; i < previousRenderers.Length; i++)
            {
                previousEnabled[i] = previousRenderers[i].enabled;
                order = Mathf.Max(order, previousRenderers[i].sortingOrder);
                previousRenderers[i].enabled = false;
            }
            var visual = new GameObject("Title crayon material surface", typeof(MeshFilter), typeof(MeshRenderer));
            visual.transform.SetParent(transform, false);
            // Fixed expansion supports every allowed outline/bleed value without touching the collider.
            Vector2 half = dimensions * .5f + Vector2.one * .2f;
            mesh = new Mesh { name = "Title crayon surface quad" };
            mesh.vertices = new[] { new Vector3(-half.x,-half.y), new Vector3(-half.x,half.y), new Vector3(half.x,half.y), new Vector3(half.x,-half.y) };
            mesh.uv = new[] { new Vector2(-half.x,-half.y), new Vector2(-half.x,half.y), new Vector2(half.x,half.y), new Vector2(half.x,-half.y) };
            mesh.triangles = new[] { 0,1,2,0,2,3 }; mesh.RecalculateBounds();
            visual.GetComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(shader) { name = "Title-only crayon material" };
            surface = visual.GetComponent<MeshRenderer>(); surface.sharedMaterial = material;
            surface.sortingOrder = order; surface.sortingLayerID = previousRenderers.Length > 0 ? previousRenderers[0].sortingLayerID : 0;
            surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; surface.receiveShadows = false;
            properties = new MaterialPropertyBlock(); Apply();
        }
        private void Apply()
        {
            if (surface == null || profile == null) return;
            float strength = preview == 0 ? .72f : preview == 2 ? 1.24f : 1f;
            properties.SetTexture("_FillTex", profile.fillTexture);
            properties.SetTexture("_EdgeTex", profile.outlineTexture);
            properties.SetVector("_EdgeRect", profile.outlineTextureRect);
            properties.SetVector("_Size", size);
            properties.SetColor("_BaseColor", warningTint?Color.Lerp(profile.baseColor,new Color(1f,.18f,.12f,1),.85f):profile.baseColor);
            properties.SetColor("_OutlineColor", profile.outlineColor);
            properties.SetFloat("_OutlineWidth", profile.outlineWidth * strength);
            properties.SetFloat("_ContourVariation", profile.contourVariation * strength);
            properties.SetFloat("_StrokeSize", Mathf.Max(.1f,profile.strokeSize));
            properties.SetFloat("_OutlineStrokeLength", Mathf.Max(.1f,profile.outlineStrokeLength));
            properties.SetFloat("_Density", Mathf.Clamp01(profile.fillDensity * strength));
            properties.SetFloat("_Pressure", profile.pressureVariation);
            properties.SetFloat("_Grain", profile.grain);
            properties.SetFloat("_FillContrast", profile.fillContrast);
            properties.SetFloat("_OpaquePigment", profile.opaquePigment ? 1f : 0f);
            properties.SetFloat("_Bleed", profile.bleed);
            properties.SetFloat("_Variation", profile.textureVariation + (worldPainting?0:size.x * .371f));
            properties.SetFloat("_WorldPainting",worldPainting?1:0);
            properties.SetInt("_JoinCount",joinedCount);
            properties.SetVectorArray("_JoinedEdges",joinedEdges);
            surface.SetPropertyBlock(properties);
        }
        // Review-only visual variants; never mutate the shared profile asset.
        public void SetPreviewVariant(int variant) { preview = Mathf.Clamp(variant,0,2); Apply(); }
        public void SetOriginalVisible(bool original)
        {
            if (surface == null) return;
            surface.enabled = !original;
            for (int i=0;i<previousRenderers.Length;i++)
                if (previousRenderers[i] != null) previousRenderers[i].enabled = original && previousEnabled[i];
        }
        private void OnValidate() { if (Application.isPlaying) Apply(); }
        private void Update()
        {
#if UNITY_EDITOR
            // Inspector tweaks are live in Editor; player builds have no per-frame material updates.
            Apply();
#endif
        }
        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }
    }
}

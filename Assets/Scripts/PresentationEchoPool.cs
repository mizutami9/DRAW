using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    // A bounded, collider-free pool shared by cat trails and local impact poses.
    public sealed class PresentationEchoPool : MonoBehaviour
    {
        private const int Capacity = 24, Parts = 24, MaxPoints = 512;
        private sealed class Part { public LineRenderer Line; public SpriteRenderer Sprite; public Color Start, End; }
        private sealed class Echo { public GameObject Root; public readonly List<Part> Parts = new List<Part>(); public float Born, Duration, Alpha; public bool Active; }
        private readonly Echo[] echoes = new Echo[Capacity];
        private readonly Vector3[] points = new Vector3[MaxPoints];
        private static PresentationEchoPool instance;
        public static int ActiveCount { get; private set; }
        internal static bool Capture(Transform source, float duration, float alpha)
        {
            if (source == null || !source.gameObject.activeInHierarchy) return false;
            if (instance == null) instance = new GameObject("Presentation echoes (bounded pool)").AddComponent<PresentationEchoPool>();
            return instance.Take(source, duration, alpha);
        }
        private bool Take(Transform source, float duration, float alpha)
        {
            Echo echo = null;
            for (int i=0;i<Capacity;i++)
            {
                if (echoes[i] == null) echoes[i] = new Echo();
                if (!echoes[i].Active) { echo = echoes[i]; break; }
            }
            if (echo == null) return false;
            if (echo.Root == null) { echo.Root = new GameObject("Drawing echo"); echo.Root.transform.SetParent(transform,false); }
            int index = 0;
            Renderer[] renderers = source.GetComponentsInChildren<Renderer>();
            System.Array.Sort(renderers, (a,b) => (a is SpriteRenderer ? 0 : 1).CompareTo(b is SpriteRenderer ? 0 : 1));
            foreach (Renderer renderer in renderers)
            {
                if (index >= Parts) break;
                if (!renderer.enabled || renderer.forceRenderingOff || (!(renderer is LineRenderer) && !(renderer is SpriteRenderer))) continue;
                if (index >= echo.Parts.Count)
                {
                    var lineObject = new GameObject("Echo stroke"); lineObject.transform.SetParent(echo.Root.transform,false);
                    var spriteObject = new GameObject("Echo art"); spriteObject.transform.SetParent(echo.Root.transform,false);
                    var line = lineObject.AddComponent<LineRenderer>(); line.sharedMaterial = DoodleRuntimeAssets.LineMaterial; line.useWorldSpace = true; line.numCapVertices = 3;
                    echo.Parts.Add(new Part { Line = line, Sprite = spriteObject.AddComponent<SpriteRenderer>() });
                }
                Part part = echo.Parts[index++]; part.Line.enabled = false; part.Sprite.enabled = false;
                if (renderer is LineRenderer original)
                {
                    int count = Mathf.Min(MaxPoints, original.positionCount); part.Line.positionCount = count;
                    for (int n=0;n<count;n++) points[n] = original.useWorldSpace ? original.GetPosition(n) : original.transform.TransformPoint(original.GetPosition(n));
                    for (int n=0;n<count;n++) part.Line.SetPosition(n,points[n]);
                    float scale = original.useWorldSpace ? 1 : Mathf.Max(Mathf.Abs(original.transform.lossyScale.x),Mathf.Abs(original.transform.lossyScale.y));
                    part.Line.startWidth = original.startWidth*scale; part.Line.endWidth = original.endWidth*scale;
                    part.Line.sortingLayerID = original.sortingLayerID; part.Line.sortingOrder = original.sortingOrder-1;
                    part.Start = original.startColor; part.End = original.endColor; part.Line.enabled = true;
                }
                else if (renderer is SpriteRenderer sprite)
                {
                    part.Sprite.sprite = sprite.sprite; part.Sprite.color = sprite.color;
                    part.Sprite.transform.SetPositionAndRotation(sprite.transform.position,sprite.transform.rotation);
                    part.Sprite.transform.localScale = sprite.transform.lossyScale;
                    part.Sprite.flipX = sprite.flipX; part.Sprite.flipY = sprite.flipY;
                    part.Sprite.sortingLayerID = sprite.sortingLayerID; part.Sprite.sortingOrder = sprite.sortingOrder-1;
                    part.Start = part.End = sprite.color; part.Sprite.enabled = true;
                }
                Color first = part.Start, last = part.End;
                first.a *= alpha; last.a *= alpha;
                if (part.Line.enabled) { part.Line.startColor = first; part.Line.endColor = last; }
                if (part.Sprite.enabled) part.Sprite.color = first;
            }
            for(int i=index;i<echo.Parts.Count;i++){echo.Parts[i].Line.enabled=false;echo.Parts[i].Sprite.enabled=false;}
            if (index==0) return false;
            echo.Born=Time.unscaledTime;echo.Duration=duration;echo.Alpha=alpha;echo.Active=true;
            return true;
        }
        private void Update()
        {
            int active=0;
            foreach(var echo in echoes)
            {
                if(echo==null||!echo.Active)continue;
                float t=(Time.unscaledTime-echo.Born)/echo.Duration;
                if(t>=1){echo.Active=false;foreach(var p in echo.Parts){p.Line.enabled=false;p.Sprite.enabled=false;}continue;}
                active++;float fade=echo.Alpha>=.99f?1f:echo.Alpha*(1-t)*(1-t);
                foreach(var p in echo.Parts)
                {
                    if(p.Line.enabled){var a=p.Start;var b=p.End;a.a*=fade;b.a*=fade;p.Line.startColor=a;p.Line.endColor=b;}
                    if(p.Sprite.enabled){var a=p.Start;a.a*=fade;p.Sprite.color=a;}
                }
            }
            ActiveCount=active;
        }
        private void OnDestroy(){if(instance==this){instance=null;ActiveCount=0;}}
    }

    [DisallowMultipleComponent]
    public sealed class ImpactPresentationPause : MonoBehaviour
    {
        private struct Entry { public Renderer Renderer; public bool Hidden; }
        private readonly List<Entry> entries=new List<Entry>();
        private float until, next;
        internal static void Play(Transform target)
        {
            if(target==null||!target.gameObject.activeInHierarchy)return;
            var pause=target.GetComponent<ImpactPresentationPause>();if(pause==null)pause=target.gameObject.AddComponent<ImpactPresentationPause>();
            pause.Begin();
        }
        private void Begin()
        {
            if(Time.unscaledTime<next)return;
            next=Time.unscaledTime+.1f;
            if(!PresentationEchoPool.Capture(transform,.055f,1f))return;
            Restore();
            foreach(Renderer renderer in GetComponentsInChildren<Renderer>())
                if(renderer is SpriteRenderer || renderer is LineRenderer){entries.Add(new Entry{Renderer=renderer,Hidden=renderer.forceRenderingOff});renderer.forceRenderingOff=true;}
            until=Time.unscaledTime+.055f;
        }
        private void LateUpdate(){if(entries.Count>0&&Time.unscaledTime>=until)Restore();}
        private void Restore(){foreach(var entry in entries)if(entry.Renderer!=null)entry.Renderer.forceRenderingOff=entry.Hidden;entries.Clear();}
        private void OnDisable()=>Restore();
    }
}

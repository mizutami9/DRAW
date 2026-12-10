using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed class CoinHudFlight : MonoBehaviour
    {
        private sealed class Flight { public Image Image; public Vector2 Start; public RectTransform Target; public float Born; public bool Active; }
        private const int Capacity = 48;
        private readonly Flight[] flights = new Flight[Capacity];
        private RectTransform canvasRect;
        private Canvas canvas;
        private Camera[] cameras;
        private float refreshAt;
        private static CoinHudFlight instance;
        public int ActiveCount { get; private set; }
        internal static bool Play(Vector3 world, Color color)
        {
            UIManager ui = Object.FindFirstObjectByType<UIManager>();
            RectTransform target = ui != null ? ui.CoinPickupTarget : null;
            if (target == null) return false;
            if (instance == null)
            {
                Canvas rootCanvas = ui.GetComponentInParent<Canvas>(); if (rootCanvas == null) return false;
                var root = new GameObject("Coin flight overlay",typeof(RectTransform));root.transform.SetParent(rootCanvas.transform,false);
                var rect=root.GetComponent<RectTransform>();rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
                instance=root.AddComponent<CoinHudFlight>();instance.canvas=rootCanvas;instance.canvasRect=rect;
            }
            return instance.Take(world,target,color);
        }
        private bool Take(Vector3 world,RectTransform target,Color color)
        {
            if(cameras==null||Time.unscaledTime>=refreshAt){cameras=Camera.allCameras;refreshAt=Time.unscaledTime+.5f;}
            Vector3 screen=Vector3.zero;bool visible=false;
            foreach(Camera camera in cameras)
            {
                if(camera==null||!camera.enabled||camera.GetComponent<CameraFollow2D>()==null)continue;
                Vector3 point=camera.WorldToViewportPoint(world);
                if(point.z>0&&point.x>=0&&point.x<=1&&point.y>=0&&point.y<=1){screen=camera.WorldToScreenPoint(world);visible=true;break;}
            }
            if(!visible)return true; // An offscreen pickup still counts; no misleading on-screen origin.
            Flight flight=null;
            for(int i=0;i<Capacity;i++)
            {
                if(flights[i]==null)flights[i]=new Flight();
                if(!flights[i].Active){flight=flights[i];break;}
            }
            if(flight==null)return true; // Bound bursts without suppressing or delaying any collection.
            if(flight.Image==null)
            {
                var obj=new GameObject("Flying coin",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));obj.transform.SetParent(transform,false);
                flight.Image=obj.GetComponent<Image>();flight.Image.sprite=Resources.Load<Sprite>("StageObjects/NicoDraw/coin");flight.Image.preserveAspect=true;flight.Image.raycastTarget=false;
                flight.Image.rectTransform.sizeDelta=Vector2.one*30;
            }
            Camera uiCamera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect,screen,uiCamera,out flight.Start);
            flight.Image.color=color;flight.Image.enabled=true;flight.Target=target;flight.Born=Time.unscaledTime;flight.Active=true;
            flight.Image.rectTransform.anchoredPosition=flight.Start;return true;
        }
        private void Update()
        {
            int active=0;
            foreach(var flight in flights)
            {
                if(flight==null||!flight.Active)continue;
                float t=(Time.unscaledTime-flight.Born)/.48f;
                if(t>=1||flight.Target==null||!flight.Target.gameObject.activeInHierarchy){flight.Active=false;flight.Image.enabled=false;continue;}
                active++;Vector2 end=canvasRect.InverseTransformPoint(flight.Target.TransformPoint(flight.Target.rect.center));
                float ease=t*t;Vector2 arc=Vector2.up*(Mathf.Sin(t*Mathf.PI)*60f);
                flight.Image.rectTransform.anchoredPosition=Vector2.Lerp(flight.Start,end,ease)+arc;
                flight.Image.rectTransform.localScale=Vector3.one*Mathf.Lerp(1.1f,.45f,t);
                flight.Image.rectTransform.localRotation=Quaternion.Euler(0,0,Mathf.Sin(t*Mathf.PI)*22f);
            }
            ActiveCount=active;
        }
        private void OnDestroy(){if(instance==this)instance=null;}
    }
}

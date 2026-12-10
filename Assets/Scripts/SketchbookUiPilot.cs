using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace DrawBody.Prototype
{
    // Presentation only. Controls, callbacks, localization and persisted drawing data stay owned by the original systems.
    [DefaultExecutionOrder(31000)]
    public sealed partial class SketchbookUiPilot : MonoBehaviour
    {
        public enum Screen { StageSelect, Drawing, Multi, Options }
        public Screen Kind { get; private set; }
        private RectTransform root, content;
        private bool dirty=true;
        private Vector2 lastSize;
        private RectTransform roster;
        private bool rosterTouched,rosterVisualSaved,rosterHeadingActive;
        private Sprite rosterSprite;private Material rosterMaterial;private Color rosterColor;private Image.Type rosterType;
        private bool rosterImageEnabled,rosterRaycast,rosterOutlineEnabled;private float rosterPpu;
        private readonly Dictionary<string,RectTransform> cache=new Dictionary<string,RectTransform>();
        private sealed class RectState
        {
            public Transform parent;public Vector2 min,max,pivot,position,size;public Vector3 scale;
        }
        private readonly Dictionary<RectTransform,RectState> moved=new Dictionary<RectTransform,RectState>();
        private static SketchbookUiPilotSettings settings;
        internal static readonly Color Ink=new Color(.17f,.24f,.21f);
        internal static readonly Color Green=new Color(.79f,.94f,.73f),Blue=new Color(.73f,.89f,1f),Yellow=new Color(1f,.94f,.67f),Pink=new Color(1f,.79f,.76f),Paper=new Color(.985f,.977f,.939f);
        public static bool Available(Screen kind)
        {
            if(settings==null)settings=Resources.Load<SketchbookUiPilotSettings>("UI/SketchbookPilot/Settings");
            return settings!=null&&(Application.isEditor||settings.enableInPlayerBuilds)&&(kind==Screen.Drawing?settings.characterDrawing:kind==Screen.StageSelect?settings.stageSelect:settings.otherScreens);
        }
        public static void Refresh(GameObject target,Screen kind)
        {
            if(target==null||!Available(kind))return;
            var pilot=target.GetComponent<SketchbookUiPilot>();
            if(pilot==null)pilot=target.AddComponent<SketchbookUiPilot>();
            pilot.Kind=kind;pilot.dirty=true;
        }
        public static void RefreshDrawing(GameObject target,DrawManager owner)
        {
            Refresh(target,Screen.Drawing);var pilot=target!=null?target.GetComponent<SketchbookUiPilot>():null;
            if(pilot!=null)pilot.SetDrawingOwner(owner);
        }
        public static void RefreshStagePage(GameObject target,int page)
        {Refresh(target,Screen.StageSelect);var pilot=target.GetComponent<SketchbookUiPilot>();pilot?.SetVisiblePage(page);if(pilot!=null&&target.activeInHierarchy)pilot.RefreshNow();}
        private void OnEnable(){root=transform as RectTransform;dirty=true;LocalizationManager.LanguageChanged+=Invalidate;}
        private void OnDisable(){LocalizationManager.LanguageChanged-=Invalidate;RestoreRoster();RestoreMultiCamera();}
        private void Invalidate()=>dirty=true;
        private void LateUpdate()
        {
            if(root==null||!Available(Kind))return;
            if(Kind==Screen.Multi)ApplyMultiCamera();
            if(root.rect.size!=lastSize){lastSize=root.rect.size;dirty=true;}
            if(!dirty)return;
            dirty=false;EnsureContent();
            if(Kind==Screen.StageSelect)LayoutStageSelect();else if(Kind==Screen.Drawing)LayoutDrawing();else LayoutOtherScreen();
            var backdrop=content.Find("PilotColorfulBackdrop");if(backdrop!=null){backdrop.SetAsFirstSibling();content.Find("PilotPaper")?.SetAsFirstSibling();}
            if(Kind==Screen.StageSelect||Kind==Screen.Multi)TitleSketchbookAmbient.EnsureMenu(transform,content,Kind==Screen.StageSelect);
            if(Kind==Screen.StageSelect)LayoutRoster();
        }
        public void RefreshNow(){dirty=true;LateUpdate();}
        private RectTransform Find(string name)
        {
            if(cache.TryGetValue(name,out var found)&&found!=null)return found;
            foreach(var rect in root.GetComponentsInChildren<RectTransform>(true))if(rect.name==name){cache[name]=rect;return rect;}
            return null;
        }
        private RectTransform Make(string name,Transform parent)
        {
            var child=parent.Find(name) as RectTransform;
            if(child!=null)return child;
            child=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();child.SetParent(parent,false);return child;
        }
        private static void Place(RectTransform r,float x,float y,float w,float h)
        {
            if(r==null)return;r.anchorMin=r.anchorMax=r.pivot=Vector2.one*.5f;r.anchoredPosition=new Vector2(x,y);r.sizeDelta=new Vector2(w,h);r.localRotation=Quaternion.identity;r.localScale=Vector3.one;
        }
        private void Move(string name,float x,float y,float w,float h,float scale=1)
        {
            var r=Find(name);if(r==null)return;
            Remember(r);
            Transform parent=content;
            if(Kind==Screen.Drawing)
            {
                if(name=="PenToolButton"||name=="EraserToolButton"||name=="BrushSizeChip"||name=="InkStatusCard"||name=="HistoryCard")parent=Find("DrawToolPanel");
                if(name=="ToolClearButton"||name=="ToolUndoButton"||name=="ToolMirrorButton"||name=="FullResetButton")parent=Find("HistoryCard");
            }
            r.SetParent(parent!=null?parent:content,false);Place(r,x,y,w,h);r.localScale=Vector3.one*scale;
        }
        private void Remember(RectTransform r)
        {if(r!=null&&!moved.ContainsKey(r))moved[r]=new RectState{parent=r.parent,min=r.anchorMin,max=r.anchorMax,pivot=r.pivot,position=r.anchoredPosition,size=r.sizeDelta,scale=r.localScale};}
        private void LayoutRoster()
        {
            if(roster==null)roster=GameObject.Find("Local Join Status")?.transform as RectTransform;
            if(roster==null)return;Remember(roster);
            var image=roster.GetComponent<Image>();
            if(!rosterVisualSaved&&image!=null)
            {rosterVisualSaved=true;rosterSprite=image.sprite;rosterMaterial=image.material;rosterColor=image.color;rosterType=image.type;rosterImageEnabled=image.enabled;rosterRaycast=image.raycastTarget;rosterPpu=image.pixelsPerUnitMultiplier;var outline=roster.GetComponent<Outline>();rosterOutlineEnabled=outline!=null&&outline.enabled;}
            var heading=roster.Find("Local Heading");
            if(!rosterTouched)rosterHeadingActive=heading!=null&&heading.gameObject.activeSelf;
            rosterTouched=true;roster.SetParent(content,false);Place(roster,-463,306,304,50);
            if(image!=null){image.color=Color.clear;image.raycastTarget=false;}
            var edge=roster.GetComponent<Outline>();if(edge!=null)edge.enabled=false;
            if(heading!=null)heading.gameObject.SetActive(false);
        }
        private void RestoreRoster()
        {
            if(!rosterTouched||roster==null)return;rosterTouched=false;
            var heading=roster.Find("Local Heading");if(heading!=null)heading.gameObject.SetActive(rosterHeadingActive);
            if(moved.TryGetValue(roster,out var s)){roster.SetParent(s.parent,false);roster.anchorMin=s.min;roster.anchorMax=s.max;roster.pivot=s.pivot;roster.anchoredPosition=s.position;roster.sizeDelta=s.size;roster.localScale=s.scale;}
            var image=roster.GetComponent<Image>();if(rosterVisualSaved&&image!=null){image.sprite=rosterSprite;image.material=rosterMaterial;image.color=rosterColor;image.type=rosterType;image.enabled=rosterImageEnabled;image.raycastTarget=rosterRaycast;image.pixelsPerUnitMultiplier=rosterPpu;var outline=roster.GetComponent<Outline>();if(outline!=null)outline.enabled=rosterOutlineEnabled;}
        }
        private void RestoreMoved()
        {foreach(var pair in moved){var r=pair.Key;var s=pair.Value;if(r==null)continue;r.SetParent(s.parent,false);r.anchorMin=s.min;r.anchorMax=s.max;r.pivot=s.pivot;r.anchoredPosition=s.position;r.sizeDelta=s.size;r.localScale=s.scale;}}
        private void Hide(string name){var r=Find(name);if(r!=null)r.gameObject.SetActive(false);}
        private void Bare(RectTransform r){if(r!=null&&r.TryGetComponent<Image>(out var image))image.enabled=false;}
        private static void Paint(Image image,Color color,float border=2f)
        {
            if(image==null)return;image.enabled=true;image.sprite=TitleSketchbookAssets.Button;image.type=Image.Type.Sliced;image.preserveAspect=false;image.pixelsPerUnitMultiplier=border;image.material=TitleSketchbookAssets.ButtonMaterial;image.color=color;image.raycastTarget=false;
            foreach(var shadow in image.GetComponents<Shadow>())shadow.enabled=false;
        }
        private RectTransform Note(string name,Transform parent,float x,float y,float w,float h,Color color)
        {
            var r=Make(name,parent);r.gameObject.SetActive(true);Place(r,x,y,w,h);var image=r.GetComponent<Image>();if(image==null)image=r.gameObject.AddComponent<Image>();Paint(image,color);return r;
        }
        private void Motif(string name,string resource,Transform parent,float x,float y,float w,float h,float alpha=1)
        {
            var r=Make(name,parent);Place(r,x,y,w,h);var image=r.GetComponent<Image>();if(image==null)image=r.gameObject.AddComponent<Image>();
            image.sprite=Resources.Load<Sprite>(resource.Contains("/")?resource:"StageDecorations/CrayonSet/"+resource);image.material=IllustrationMaterial;image.preserveAspect=true;image.color=new Color(1,1,1,alpha);image.raycastTarget=false;
        }
        private void EnsureContent()
        {
            content=Make("SketchbookPilotContent",root);Place(content,0,0,1280,720);content.localScale=Vector3.one*Mathf.Min(root.rect.width/1280,root.rect.height/720);content.SetAsFirstSibling();
            if(Kind==Screen.Multi){Bare(root);return;}
            var bg=Make("PilotPaper",content);Place(bg,0,0,1280,720);bg.SetAsFirstSibling();var fill=bg.GetComponent<Image>();if(fill==null)fill=bg.gameObject.AddComponent<Image>();fill.color=Paper;fill.raycastTarget=false;
            for(int i=0;i<24;i++)
            {var line=Make("Rule"+i,bg);Place(line,0,-345+i*30,1280,.45f);var ink=line.GetComponent<Image>();if(ink==null)ink=line.gameObject.AddComponent<Image>();ink.color=new Color(.47f,.65f,.66f,.14f);ink.raycastTarget=false;}
            Bare(root);
        }
        public static void StyleClearActions(GameObject panel)
        {
            if(panel==null||!Available(Screen.Options))return;
            var presenter=panel.GetComponent<SketchbookUiPilot>();
            // Only the actions use the common style; retain the clear parade,
            // authority, callbacks and its existing celebration layout.
            if(presenter==null)presenter=panel.AddComponent<SketchbookUiPilot>();
            presenter.enabled=false;
            foreach(var button in panel.GetComponentsInChildren<Button>(true))
                if(button.name=="NextStageButton"||button.name=="BackToStageSelectButton")
                    presenter.StyleButton(button,button.name=="NextStageButton"?Green:Paper);
        }
        private void StyleButton(Button button,Color color)
        {
            // Modal scrims are click blockers, not action buttons. Keep their alpha.
            if(button.name=="OptionDataResetPopup"||button.name=="OptionLanguagePopup")
            {
                var old=button.GetComponent<SketchbookPilotButton>();if(old!=null)old.enabled=false;
                var legacyMotion=button.GetComponent<DoodleButtonMotion>();if(legacyMotion!=null)legacyMotion.enabled=false;
                var scrim=button.GetComponent<Image>();scrim.sprite=null;scrim.material=null;scrim.type=Image.Type.Simple;scrim.color=new Color(.08f,.07f,.06f,.55f);scrim.raycastTarget=true;
                button.transition=Selectable.Transition.None;return;
            }
            var rect=button.transform as RectTransform;Vector2 currentPosition=rect.anchoredPosition;Vector3 currentScale=rect.localScale;Quaternion currentRotation=rect.localRotation;
            var multiHover=button.GetComponent<MultiMenuButtonHover>();if(multiHover!=null)multiHover.enabled=false;
            var hover=button.GetComponent<StageCardHover>();if(hover!=null)hover.enabled=false;
            var oldMotion=button.GetComponent<DoodleButtonMotion>();if(oldMotion!=null)oldMotion.enabled=false;
            rect.anchoredPosition=currentPosition;rect.localScale=currentScale;rect.localRotation=currentRotation;
            foreach(Transform t in button.GetComponentsInChildren<Transform>(true))
                if(t.name=="StageInkSpill"||t.name=="CrayonFill"||t.name=="StickyNoteBoldFrame"||t.name.EndsWith("CrayonHighlight"))t.gameObject.SetActive(false);
            Paint(button.GetComponent<Image>(),color,2.4f);button.GetComponent<Image>().raycastTarget=true;
            var feedback=button.GetComponent<SketchbookPilotButton>();if(feedback==null)feedback=button.gameObject.AddComponent<SketchbookPilotButton>();feedback.enabled=true;feedback.Configure(color);
            foreach(var text in button.GetComponentsInChildren<Text>(true)){text.color=Ink;text.resizeTextForBestFit=true;text.resizeTextMinSize=10;text.verticalOverflow=VerticalWrapMode.Truncate;}
        }
    }

    [DefaultExecutionOrder(31500)]
    public sealed class SketchbookPilotButton : MonoBehaviour,IPointerEnterHandler,IPointerExitHandler,IPointerDownHandler,IPointerUpHandler,ISelectHandler,IDeselectHandler
    {
        public Color? FocusColor;
        private Button button;private Image image;private Color normal;private bool hovered,selected,pressed;
        private RectTransform indicator;
        private DrawManager drawing;
        private int toolSelection;
        private PartButtonCommand partSelection;
        private float brushChoice;
        private Transform check;
        public void BindDrawingSelection(DrawManager owner)
        {
            drawing=owner;partSelection=GetComponent<PartButtonCommand>();toolSelection=name=="PenToolButton"?1:name=="EraserToolButton"?2:name.StartsWith("BrushPreset")?3:0;
            if(toolSelection==3)float.TryParse(name.Substring("BrushPreset".Length),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out brushChoice);
            check=transform.Find(toolSelection==3?"SelectedCheck":"SelectionBadge");
        }
        public void Configure(Color color)
        {
            button=GetComponent<Button>();image=GetComponent<Image>();normal=color;button.transition=Selectable.Transition.None;image.CrossFadeColor(Color.white,0,true,true);image.canvasRenderer.SetColor(Color.white);image.color=button.IsInteractable()?color:new Color(.81f,.81f,.77f);
            if(indicator==null){indicator=new GameObject("PilotFocus",typeof(RectTransform),typeof(Image)).GetComponent<RectTransform>();indicator.SetParent(transform,false);indicator.anchorMin=Vector2.zero;indicator.anchorMax=Vector2.one;indicator.offsetMin=new Vector2(-4,-4);indicator.offsetMax=new Vector2(4,4);var edge=indicator.GetComponent<Image>();edge.sprite=TitleSketchbookAssets.Button;edge.type=Image.Type.Sliced;edge.fillCenter=false;edge.color=new Color(.36f,.52f,.32f);edge.pixelsPerUnitMultiplier=2.4f;edge.raycastTarget=false;}
        }
        private void OnDisable(){hovered=selected=pressed=false;transform.localScale=Vector3.one;if(indicator!=null)indicator.gameObject.SetActive(false);}
        private void LateUpdate()
        {
            if(button==null||image==null)return;bool active=button.IsInteractable();bool focus=hovered||selected;
            indicator.gameObject.SetActive(active&&focus);
            if(image.sprite!=TitleSketchbookAssets.Button||image.material!=TitleSketchbookAssets.ButtonMaterial)
            {image.sprite=TitleSketchbookAssets.Button;image.type=Image.Type.Sliced;image.material=TitleSketchbookAssets.ButtonMaterial;image.pixelsPerUnitMultiplier=2.4f;}
            Color baseColor=normal;
            if(partSelection!=null&&drawing!=null)
                baseColor=partSelection.Part==drawing.CurrentPart?SketchbookUiPilot.Yellow:SketchbookUiPilot.Paper;
            if(toolSelection!=0&&drawing!=null)
            {
                bool chosen=toolSelection==1?!drawing.IsEraserToolSelected:toolSelection==2?drawing.IsEraserToolSelected:Mathf.Approximately(drawing.SelectedBrushWidth,brushChoice);
                baseColor=chosen?SketchbookUiPilot.Yellow:SketchbookUiPilot.Paper;
                if(check!=null)check.gameObject.SetActive(false);
            }
            image.color=!active?new Color(.81f,.81f,.77f):pressed?Color.Lerp(baseColor,SketchbookUiPilot.Ink,.10f):focus?(FocusColor??Color.Lerp(baseColor,Color.white,.18f)):baseColor;
            float target=active&&pressed?.985f:active&&focus?1.012f:1;transform.localScale=Vector3.one*Mathf.MoveTowards(transform.localScale.x,target,Time.unscaledDeltaTime*.6f);
        }
        public void OnPointerEnter(PointerEventData e)=>hovered=true;public void OnPointerExit(PointerEventData e){hovered=pressed=false;}
        public void OnPointerDown(PointerEventData e){pressed=true;if(button!=null&&button.IsInteractable())GameSfx.Play(name.Contains("Back")||name.Contains("Cancel")?SfxId.UiButtonBack:SfxId.UiButtonPress);}public void OnPointerUp(PointerEventData e)=>pressed=false;
        public void OnSelect(BaseEventData e)=>selected=true;public void OnDeselect(BaseEventData e)=>selected=false;
    }
}

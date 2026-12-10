using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed partial class SketchbookUiPilot
    {
        private bool compactApplied;
        public static void PrepareForLegacyDrawing(GameObject panel)
        {
            var pilot=panel!=null?panel.GetComponent<SketchbookUiPilot>():null;if(pilot==null)return;
            pilot.root=panel.transform as RectTransform;
            pilot.content=pilot.root.Find("SketchbookPilotContent") as RectTransform;
            if(pilot.compactApplied&&pilot.content!=null&&!pilot.content.gameObject.activeSelf)return;
            pilot.RestoreRoster();pilot.RestoreMoved();pilot.RestoreLegacyDrawParents();
            foreach(var button in panel.GetComponentsInChildren<Button>(true))
            {var effect=button.GetComponent<SketchbookPilotButton>();if(effect!=null)effect.enabled=false;var original=button.GetComponent<DoodleButtonMotion>();if(original!=null)original.enabled=true;}
            foreach(string name in new[]{"DrawArea","PreviewArea","HistoryCard","InkStatusCard","BrushSizeChip","DrawSpeciesPanel","SpeciesAbilityCard","DrawingPresetCard"})
            {var r=pilot.Find(name);if(r!=null&&r.TryGetComponent<Image>(out var image))image.enabled=true;}
            foreach(string name in new[]{"DrawArea","PreviewArea"})
            {var area=pilot.Find(name);if(area!=null)foreach(Transform child in area)if(child.name.StartsWith("NotebookRing")||child.name=="NotebookBindingMargin")child.gameObject.SetActive(true);}
            if(pilot.content!=null)pilot.content.gameObject.SetActive(false);
            pilot.compactApplied=true;pilot.dirty=true;
        }
        private DrawManager drawingOwner;
        private void SetDrawingOwner(DrawManager owner)
        {
            if(drawingOwner==owner)return;
            drawingOwner=owner;
            if(owner!=null){owner.CurrentPartChanged+=PilotPartChanged;owner.CurrentSpeciesChanged+=PilotSpeciesChanged;}
            dirty=true;
        }
        private void PilotPartChanged(DrawManager.BodyPart part)=>Invalidate();
        private void PilotSpeciesChanged(DrawManager.Species species)=>Invalidate();
        public static bool TryLayoutPart(PartButtonCommand command,DrawManager manager,DrawManager.BodyPart part)
        {
            var pilot=command.GetComponentInParent<SketchbookUiPilot>();
            if(pilot==null||!Available(Screen.Drawing)||pilot.root==null||manager==null)return false;

            var parts=manager.GetCurrentParts();int index=System.Array.IndexOf(parts,part);if(index<0)return false;
            if(pilot.root.rect.height<420){pilot.LayoutCompactPart(command,parts,part);return true;}
            var stage=Object.FindFirstObjectByType<StageManager>();if(stage!=null&&!stage.IsTitleMode)return false;
            int columns=parts.Length>6?4:LocalizationManager.CurrentLanguageIsRightToLeft?Mathf.Min(3,parts.Length):Mathf.Min(6,parts.Length);float width=(500-(columns-1)*5)/columns;
            bool rows=parts.Length>columns;
            Place(command.transform as RectTransform,(index%columns-(columns-1)*.5f)*(width+5),rows?20-(index/columns)*40:0,width,rows?38:40);
            FitPartLabel(command);
            return true;
        }
        private static void FitPartLabel(PartButtonCommand command)
        {
            foreach(var label in command.GetComponentsInChildren<Text>(true))
            {
                label.resizeTextForBestFit=true;label.resizeTextMinSize=9;label.resizeTextMaxSize=15;
                label.horizontalOverflow=HorizontalWrapMode.Wrap;label.verticalOverflow=VerticalWrapMode.Truncate;
            }
        }
        private void OnDestroy()
        {if(drawingOwner!=null){drawingOwner.CurrentPartChanged-=PilotPartChanged;drawingOwner.CurrentSpeciesChanged-=PilotSpeciesChanged;}foreach(var material in colorPapers.Values)if(material!=null)Destroy(material);}
        private void LayoutDrawing()
        {
            Hide("DrawScrapbookFrame");Hide("DrawBackdrop");Hide("DrawCornerDoodles");Hide("DrawTitlePaintStroke");
            if(root.rect.height<420){LayoutCompactDrawing();return;}
            var stage=Object.FindFirstObjectByType<StageManager>();
            if(stage!=null&&!stage.IsTitleMode){LayoutLiveStageTools();return;}
            Hide("PilotCompactSheet");Hide("PilotCompactTools");
            compactApplied=false;
            LayoutColorfulMargins();
            content.gameObject.SetActive(true);
            Note("PilotLeftPage",content,-272,58,574,458,new Color(.999f,.988f,.95f)).SetAsFirstSibling();
            Note("PilotRightPage",content,300,35,554,506,new Color(.995f,.986f,.947f)).SetAsFirstSibling();
            content.Find("PilotPaper").SetAsFirstSibling();
            Move("DrawToolPanel",0,0,1280,720);Bare(Find("DrawToolPanel"));
            Move("HistoryCard",0,0,1280,720);Bare(Find("HistoryCard"));
            for(int i=0;i<9;i++)
            {
                var ring=Make("PilotBookRing"+i,content);ring.gameObject.SetActive(true);Place(ring,20,239-i*51,14,37);ring.localRotation=Quaternion.Euler(0,0,90);
                var image=ring.GetComponent<Image>();if(image==null)image=ring.gameObject.AddComponent<Image>();image.sprite=TitleSketchbookAssets.Binding;image.preserveAspect=true;image.raycastTarget=false;
            }
            Motif("PilotDrawSideCloud","cloud",content,-520,130,48,27,.9f);
            Motif("PilotDrawSideFlower","flower",content,-521,-90,37,52,.9f);
            Motif("PilotDrawSideStar","star",content,-520,9,28,33,.9f);
            Move("DrawTitleGraphic",-165,310,275,65);Hide("DrawTitle");
            Move("DrawSpeciesPanel",340,310,350,56);Bare(Find("DrawSpeciesPanel"));
            var species=Find("DrawSpeciesPanel");if(species!=null)
            {
                var buttons=species.GetComponentsInChildren<Button>(true);for(int i=0;i<buttons.Length;i++){Remember(buttons[i].transform as RectTransform);Place(buttons[i].transform as RectTransform,(i-(buttons.Length-1)*.5f)*65,0,53,53);}
            }
            Move("PartButtonBar",-275,223,510,85);Bare(Find("PartButtonBar"));
            var parts=Find("PartButtonBar");if(parts!=null)
            {
                foreach(var layout in parts.GetComponentsInChildren<LayoutGroup>(true))layout.enabled=false;
                foreach(var fit in parts.GetComponentsInChildren<ContentSizeFitter>(true))fit.enabled=false;
                foreach(var command in parts.GetComponentsInChildren<PartButtonCommand>(true))TryLayoutPart(command,drawingOwner,command.Part);
            }
            // Preserve the logical drawing rectangle and all its child strokes/colliders.
            bool dense=drawingOwner!=null&&(drawingOwner.GetCurrentParts().Length>6 || LocalizationManager.CurrentLanguageIsRightToLeft&&drawingOwner.GetCurrentParts().Length>3);
            Move("DrawArea",-279,dense?0:15,300,300,dense?1.16f:1.23f);
            Move("PreviewArea",158,99,300,300,.78f);
            Bare(Find("DrawArea"));Bare(Find("PreviewArea"));
            foreach(string name in new[]{"DrawArea","PreviewArea"})
            {var area=Find(name);if(area!=null)foreach(Transform child in area)if(child.name.StartsWith("NotebookRing")||child.name=="NotebookBindingMargin")child.gameObject.SetActive(false);}
            var previewGrid=Find("PreviewNotebookGrid");if(previewGrid!=null)previewGrid.gameObject.SetActive(false);
            Hide("DrawAreaNotebookRings");Hide("PreviewAreaNotebookRings");
            Hide("PreviewTitlePaper");
            Move("PreviewTitle",163,240,224,30);
            Move("SpeciesAbilityCard",420,91,280,250,.88f);Bare(Find("SpeciesAbilityCard"));
            var header=Find("AbilityHeaderBand");if(header!=null)Paint(header.GetComponent<Image>(),Blue,2.5f);
            var abilityTitle=Find("AbilityTitleText");if(abilityTitle!=null)abilityTitle.GetComponent<Text>().color=Ink;
            Move("InkStatusCard",306,-115,292,130,1.24f);Bare(Find("InkStatusCard"));
            foreach(string name in new[]{"InkGaugeBack","TeamInkGaugeBack","AbilityGaugeBack","HumanArmGaugeBack"})
            {var gauge=Find(name);if(gauge!=null){var image=gauge.GetComponent<Image>();if(image!=null)Paint(image,new Color(.91f,.91f,.83f),6);}}
            foreach(string name in new[]{"InkGaugeFill","TeamInkGaugeFill","AbilityGaugeFill","HumanArmGaugeFill"})
            {var gauge=Find(name);if(gauge!=null&&gauge.TryGetComponent<Image>(out var image)){image.sprite=TitleSketchbookAssets.Button;image.type=Image.Type.Sliced;image.material=TitleSketchbookAssets.ButtonMaterial;image.pixelsPerUnitMultiplier=6;}}
            Note("PilotToolTray",content,-283,-253,568,158,new Color(1,.967f,.82f)).SetAsFirstSibling();
            content.Find("PilotPaper").SetAsFirstSibling();
            Move("PenToolButton",-516,-225,62,57);Move("EraserToolButton",-447,-225,62,57);
            Move("BrushSizeChip",-225,-225,300,66);Bare(Find("BrushSizeChip"));
            var brush=Find("BrushSizeChip");if(brush!=null)
            {
                var label=Find("BrushSectionHeader");if(label!=null)Place(label,-66,24,164,22);
                int i=0;foreach(var b in brush.GetComponentsInChildren<Button>(true))
                {
                    Place(b.transform as RectTransform,-105+i*53,-6,47,39);
                    var value=b.transform.Find("Value") as RectTransform;if(value!=null)Place(value,0,-10,40,16);
                    var sample=b.transform.Find("StrokeSample") as RectTransform;if(sample!=null)Place(sample,0,7,24,2+i*1.5f);
                    i++;
                }
                foreach(Transform t in brush)if(t.name.Contains("Tape"))t.gameObject.SetActive(false);
            }
            Move("ToolClearButton",-465,-300,112,35);Move("ToolUndoButton",-348,-300,112,35);Move("ToolMirrorButton",-231,-300,112,35);Move("FullResetButton",-114,-300,112,35);
            Move("DrawingPresetCard",110,-288,172,48);Bare(Find("DrawingPresetCard"));
            Move("DecideButton",468,-288,224,65);Move("CancelDrawButton",281,-288,132,48);
            Bare(Find("DrawToolPanel"));Bare(Find("HistoryCard"));
            var hint=Find("DrawStartPointHint");if(hint!=null)Place(hint,-279,-159,365,35);
            LayoutDrawingGuide();
            foreach(var b in root.GetComponentsInChildren<Button>(true))
            {
                StyleDrawingButton(b);
            }
        }
        private void RestoreLegacyDrawParents()
        {
            foreach(string name in new[]{"DrawToolPanel","PartButtonBar","DrawArea","PreviewArea","DrawSpeciesPanel","SpeciesAbilityCard","DrawingPresetCard","DecideButton","CancelDrawButton","PreviewTitle","PreviewTitlePaper","DrawStartPointHint","DrawHelp"})
            {var r=Find(name);if(r!=null){r.SetParent(root,false);r.localScale=Vector3.one;}}
            var tools=Find("DrawToolPanel");if(tools!=null)
                foreach(string name in new[]{"PenToolButton","EraserToolButton","BrushSizeChip","InkStatusCard","HistoryCard"})
                {var r=Find(name);if(r!=null){r.SetParent(tools,false);r.localScale=Vector3.one;}}
            var history=Find("HistoryCard");if(history!=null)
                foreach(string name in new[]{"ToolClearButton","ToolUndoButton","ToolMirrorButton","FullResetButton"})
                {var r=Find(name);if(r!=null)r.SetParent(history,false);}
        }
        private void LayoutDrawingGuide()
        {
            Hide("DrawGamepadHint");
            var help=Find("DrawHelp");var text=help!=null?help.GetComponentInChildren<Text>(true):null;
            if(text==null)return;
            text.gameObject.SetActive(false);
        }
        private void StyleDrawingButton(Button b)
        {
            string n=b.name;Color color=Paper;
            if(n=="DecideButton")color=Green;
            else if(n.Contains("Reset")||n.Contains("Clear"))color=Pink;
            else if(n.Contains("Load")||n.Contains("Preset"))color=Blue;
            else if(n.Contains("ToolMirror"))color=new Color(.88f,.83f,.98f);
            else if(n.Contains("Part"))color=Yellow;
            if(n=="CancelDrawButton"||n.Contains("Undo"))color=Paper;
            var partCommand=b.GetComponent<PartButtonCommand>();
            if(partCommand!=null)color=drawingOwner!=null&&partCommand.Part==drawingOwner.CurrentPart?Yellow:Paper;
            if(n.StartsWith("BrushPreset"))color=b.transform.Find("SelectedCheck")?.gameObject.activeSelf==true?Yellow:Paper;
            StyleButton(b,color);
            b.GetComponent<SketchbookPilotButton>()?.BindDrawingSelection(drawingOwner);
            b.onClick.RemoveListener(Invalidate);b.onClick.AddListener(Invalidate);
            if(n=="ToolClearButton"||n=="ToolUndoButton"||n=="ToolMirrorButton"||n=="FullResetButton")
            {
                foreach(var label in b.GetComponentsInChildren<Text>(true))
                {var r=label.rectTransform;Remember(r);r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=new Vector2(24,2);r.offsetMax=new Vector2(-4,-2);label.horizontalOverflow=HorizontalWrapMode.Wrap;label.resizeTextMinSize=9;label.resizeTextMaxSize=14;label.fontSize=14;label.alignment=TextAnchor.MiddleCenter;}
            }
            // Real selected state continues to be provided by the original drawing controller.
            foreach(var image in b.GetComponentsInChildren<Image>(true))
                if(image.name=="SelectionBadge"||image.name=="SelectedCheck")image.transform.SetAsLastSibling();
            if(n=="PenToolButton"||n=="EraserToolButton")
            {
                foreach(var label in b.GetComponentsInChildren<Text>(true))if(label.transform.parent.name!="SelectionBadge")
                {var r=label.rectTransform;Remember(r);r.anchorMin=r.anchorMax=new Vector2(.5f,0);r.pivot=Vector2.one*.5f;r.anchoredPosition=new Vector2(0,11);r.sizeDelta=new Vector2(55,20);label.fontSize=12;label.resizeTextMaxSize=12;label.resizeTextMinSize=8;label.alignment=TextAnchor.MiddleCenter;label.horizontalOverflow=HorizontalWrapMode.Wrap;}
            }
        }
    }
}

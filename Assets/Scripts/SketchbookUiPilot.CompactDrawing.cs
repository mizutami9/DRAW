using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed partial class SketchbookUiPilot
    {
        private void LayoutLiveStageTools()
        {
            compactApplied=true;content.gameObject.SetActive(false);LayoutDrawingGuide();
            if(drawingOwner!=null)
            {
                var parts=drawingOwner.GetCurrentParts();int columns=Mathf.Min(7,parts.Length);
                foreach(var command in root.GetComponentsInChildren<PartButtonCommand>(true))
                {int i=System.Array.IndexOf(parts,command.Part);if(i>=0)Place(command.transform as RectTransform,(i%columns-(columns-1)*.5f)*118,-12-(i/columns)*52,112,48);}
            }
            foreach(var button in root.GetComponentsInChildren<Button>(true))
            {
                string n=button.name;Color color=Paper;
                if(n=="DecideButton")color=Green;
                else if(n.Contains("Reset")||n.Contains("Clear"))color=Pink;
                else if(n.Contains("Preset"))color=Blue;
                else if(n.Contains("Mirror"))color=new Color(.88f,.83f,.98f);
                else if(n.Contains("Load"))color=Blue;
                StyleButton(button,color);
                button.GetComponent<SketchbookPilotButton>()?.BindDrawingSelection(drawingOwner);
            }
            foreach(string name in new[]{"HistoryCard","BrushSizeChip","InkStatusCard","SpeciesAbilityCard"})
            {var r=Find(name);if(r!=null)Paint(r.GetComponent<Image>(),name=="HistoryCard"||name=="BrushSizeChip"?Yellow:Paper,3);}
            var header=Find("AbilityHeaderBand");if(header!=null)Paint(header.GetComponent<Image>(),Blue);
            var title=Find("AbilityTitleText");if(title!=null)title.GetComponent<Text>().color=Ink;
        }
        private void LayoutCompactPart(PartButtonCommand command,DrawManager.BodyPart[] parts,DrawManager.BodyPart part)
        {
            int index=System.Array.IndexOf(parts,part),columns=parts.Length>6?4:LocalizationManager.CurrentLanguageIsRightToLeft?Mathf.Min(3,parts.Length):Mathf.Min(6,parts.Length);
            float width=(510-(columns-1)*4)/columns;
            Place(command.transform as RectTransform,(index%columns-(columns-1)*.5f)*(width+4),parts.Length>columns?14-(index/columns)*28:0,width,parts.Length>columns?26:32);
            FitPartLabel(command);
        }
        private void LayoutCompactDrawing()
        {
            compactApplied=true;content.gameObject.SetActive(true);
            // Each player's own masked panel owns a complete, width-fitted workspace.
            // Drawing coordinates remain 300x300; only the presentation transform changes.
            float h=360;
            Place(content,0,0,1280,h);content.localScale=Vector3.one*Mathf.Min(root.rect.width/1280,root.rect.height/h);
            var paper=content.Find("PilotPaper") as RectTransform;Place(paper,0,0,1280,h);
            Hide("DrawTitle");Hide("DrawTitleGraphic");Hide("PreviewTitle");Hide("PreviewTitlePaper");
            Hide("PilotColorfulBackdrop");
            Hide("PilotToolTray");Hide("PilotLeftPage");Hide("PilotRightPage");
            for(int i=0;i<9;i++)Hide("PilotBookRing"+i);
            Move("DrawToolPanel",0,0,1280,h);Bare(Find("DrawToolPanel"));
            Move("HistoryCard",0,0,1280,h);Bare(Find("HistoryCard"));
            float top=h*.5f;
            float canvas=Mathf.Min(278,h-72);
            Note("PilotCompactSheet",content,-225,0,canvas+22,canvas+22,Paper).SetAsFirstSibling();
            content.Find("PilotPaper").SetAsFirstSibling();
            Move("DrawArea",-225,-12,300,300,canvas/300);
            Move("PartButtonBar",-230,top-24,510,56);Bare(Find("PartButtonBar"));
            var parts=Find("PartButtonBar");if(parts!=null)
            {
                foreach(var layout in parts.GetComponentsInChildren<LayoutGroup>(true))layout.enabled=false;
                foreach(var fit in parts.GetComponentsInChildren<ContentSizeFitter>(true))fit.enabled=false;
                foreach(var command in parts.GetComponentsInChildren<PartButtonCommand>(true))TryLayoutPart(command,drawingOwner,command.Part);
            }
            Move("DrawSpeciesPanel",-592,0,70,330,Mathf.Min(.85f,(h-16)/330));Bare(Find("DrawSpeciesPanel"));
            var species=Find("DrawSpeciesPanel");if(species!=null)
            {
                var buttons=species.GetComponentsInChildren<Button>(true);
                for(int i=0;i<buttons.Length;i++){Remember(buttons[i].transform as RectTransform);Place(buttons[i].transform as RectTransform,0,132-i*66,58,58);}
            }
            Move("PreviewArea",48,26,300,300,Mathf.Min(.58f,(h-95)/300));Bare(Find("PreviewArea"));Bare(Find("DrawArea"));
            foreach(string name in new[]{"DrawArea","PreviewArea"})
            {var area=Find(name);if(area!=null)foreach(Transform child in area)if(child.name.StartsWith("NotebookRing")||child.name=="NotebookBindingMargin")child.gameObject.SetActive(false);}
            Move("SpeciesAbilityCard",240,top-96,280,250,.67f);Bare(Find("SpeciesAbilityCard"));
            Move("InkStatusCard",228,-top+68,292,130,.83f);Bare(Find("InkStatusCard"));
            Note("PilotCompactTools",content,493,0,250,h-18,Yellow).SetAsFirstSibling();content.Find("PilotPaper").SetAsFirstSibling();
            Move("PenToolButton",431,top-42,96,46);Move("EraserToolButton",539,top-42,96,46);
            Move("BrushSizeChip",487,top-96,230,52);Bare(Find("BrushSizeChip"));
            var brush=Find("BrushSizeChip");if(brush!=null)
            {
                var label=Find("BrushSectionHeader");if(label!=null)Place(label,0,19,215,17);
                int i=0;foreach(var button in brush.GetComponentsInChildren<Button>(true))
                {Place(button.transform as RectTransform,-88+i*44,-6,40,33);var value=button.transform.Find("Value") as RectTransform;if(value!=null)Place(value,0,-7,35,15);var sample=button.transform.Find("StrokeSample") as RectTransform;if(sample!=null)Place(sample,0,7,22,2+i);i++;}
            }
            Move("ToolClearButton",432,top-147,108,34);Move("ToolUndoButton",548,top-147,108,34);
            Move("ToolMirrorButton",432,top-187,108,34);Move("FullResetButton",548,top-187,108,34);
            Move("DrawingPresetCard",0,-top+27,140,38);Bare(Find("DrawingPresetCard"));
            Move("DecideButton",493,-top+31,235,43);Move("CancelDrawButton",493,-top+78,235,36);
            Hide("DrawStartPointHint");LayoutDrawingGuide();
            var header=Find("AbilityHeaderBand");if(header!=null)Paint(header.GetComponent<Image>(),Blue);
            foreach(var button in root.GetComponentsInChildren<Button>(true))StyleDrawingButton(button);
        }
    }
}

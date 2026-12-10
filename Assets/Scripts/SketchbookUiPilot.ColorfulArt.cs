using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed partial class SketchbookUiPilot
    {
        private static Material illustrationMaterial;
        private readonly Dictionary<int,Material> colorPapers=new Dictionary<int,Material>();
        private static Material IllustrationMaterial
        {
            get
            {
                if(illustrationMaterial==null){var shader=Resources.Load<Shader>("UI/SketchbookPilot/Illustration");if(shader!=null)illustrationMaterial=new Material(shader){name="Sketchbook authored illustrations"};}
                return illustrationMaterial;
            }
        }
        private static Color WorldInk(int world)
        {
            Color[] colors={new Color(.28f,.63f,.1f),new Color(.10f,.52f,.83f),new Color(.62f,.26f,.82f),new Color(.93f,.42f,.09f),new Color(.86f,.23f,.49f)};
            return colors[(world-1)%5];
        }
        private void PaintColorPaper(Image image,Color fill,Color edge,int key)
        {
            Paint(image,fill,1.2f);
            if(!colorPapers.TryGetValue(key,out var material)||material==null)
            {
                var shader=Resources.Load<Shader>("UI/SketchbookPilot/ColorPaper");
                if(shader==null)return;material=new Material(shader){name="Sketchbook colored pencil edge "+key};colorPapers[key]=material;
            }
            material.SetColor("_EdgeColor",edge);image.material=material;
        }
        private void LayoutColorfulMargins()
        {
            var art=Make("PilotColorfulBackdrop",content);art.gameObject.SetActive(true);Place(art,0,0,1280,720);art.SetAsFirstSibling();
            content.Find("PilotPaper")?.SetAsFirstSibling();
            bool stageScreen=Kind==Screen.StageSelect;
            Motif("Sun","sun",art,stageScreen?-239:-592,stageScreen?302:217,stageScreen?82:67,stageScreen?82:67,.95f);
            Motif("Rainbow","rainbow",art,stageScreen?296:Kind==Screen.Options?325:77,304,stageScreen?170:137,79,1);
            Motif("CloudLeft","cloud",art,-535,247,122,49,.96f);
            Motif("CloudRight","cloud",art,573,244,104,48,.96f);
            Motif("Stars","star",art,stageScreen?-137:-584,stageScreen?293:-9,43,47,.95f);
            Motif("Tree","tree",art,-504,-293,98,107,1);
            Motif("Butterfly","butterfly",art,-358,-280,43,38,1);
            for(int i=0;i<5;i++)
            {
                Motif("Flowers"+i,i%2==0?"flower":"sunflower",art,-573+i*67,-319+(i%2)*12,37+i%2*8,61+i%2*13,.95f);
                if(!stageScreen||i!=2)Motif("Grass"+i,"StageDecorations/grass-doodle",art,-530+i*248,-324,210,62,.85f);
            }
            Motif("RightButterfly","butterfly",art,441,-245,45,39,1);
            for(int i=0;i<9;i++)
            {
                var ring=Make("NotebookEdgeRing"+i,art);Place(ring,-620,303-i*76,13,32);ring.localRotation=Quaternion.Euler(0,0,90);
                var image=ring.GetComponent<Image>();if(image==null)image=ring.gameObject.AddComponent<Image>();image.sprite=TitleSketchbookAssets.Binding;image.preserveAspect=true;image.raycastTarget=false;
            }
            if(Kind==Screen.Drawing)
            {
                // Marginal doodles stay outside the logical drawing canvas.
                Motif("DrawFlower","flower",art,-592,-138,46,70,1);
                Motif("DrawButterfly","butterfly",art,600,62,42,37,.95f);
                Motif("DrawPencil","pencil",art,595,-184,81,60,.95f);
            }
        }
    }
}

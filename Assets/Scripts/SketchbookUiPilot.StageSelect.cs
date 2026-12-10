using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed partial class SketchbookUiPilot
    {
        private void LayoutStageSelect()
        {
            var manager=Object.FindFirstObjectByType<StageManager>();
            // The legacy 1-0 creation entry belongs to editor selection, not the 45-stage campaign.
            foreach(var command in root.GetComponentsInChildren<StageSelectButtonCommand>(true))if(command.StageId=="1-0")
            {
                bool editing=manager!=null&&manager.StageSelectEditMode;command.gameObject.SetActive(editing);
                if(editing){Move(command.name,-460,-304,180,53);StyleButton(command.GetComponent<Button>(),Yellow);}
            }
            Hide("StageSelectScrapbookDecorations");Hide("StageMapBackdrop");Hide("ModernStageSelectTitleMarkerHighlight");
            Move("ModernStageSelectTitleGraphic",0,303,300,92);
            Move("CampaignClearCounter",499,302,205,72);
            var counter=Find("CampaignClearCounter");if(counter!=null)
            {
                Paint(counter.GetComponent<Image>(),Paper);foreach(var shadow in counter.GetComponents<Shadow>())shadow.enabled=false;
                foreach(var text in counter.GetComponentsInChildren<Text>(true))
                {if(text.name=="CampaignClearCount")Place(text.rectTransform,0,8,196,49);else text.gameObject.SetActive(false);}
            }
            for(int world=1;world<=15;world++)
            {
                var card=Find("World"+world+"Card");if(card==null)continue;
                card.SetParent(content,false);Place(card,((world-1)%5-2)*234,-4,214,448);
                Color theme=WorldColor(world);PaintColorPaper(card.GetComponent<Image>(),Color.Lerp(theme,Paper,.70f),WorldInk(world),world);
                var heading=Find("StageGroup"+world+"Label");if(heading!=null){Place(heading,0,190,188,35);var text=heading.GetComponent<Text>();if(text!=null){text.color=WorldInk(world);text.fontSize=26;text.resizeTextForBestFit=true;text.resizeTextMinSize=18;}}
                var wash=Note("PilotThemeWash",card,0,119,192,104,Color.Lerp(theme,Paper,.52f));wash.SetAsFirstSibling();
                for(int stageIndex=1;stageIndex<=3;stageIndex++)
                    Motif("PilotStageMotif"+stageIndex,ThemeMotif(StageArtRollout.Theme(world+"-"+stageIndex)),card,(stageIndex-2)*60,119,74,82,.92f);
                var species=card.Find("AvailableSpeciesRow") as RectTransform;
                if(species!=null)
                {
                    Place(species,0,35,192,66);
                    var title=species.Find("AvailableSpeciesTitle") as RectTransform;
                    if(title!=null){title.gameObject.SetActive(false);title.anchorMin=title.anchorMax=new Vector2(.5f,1);title.pivot=Vector2.one*.5f;title.anchoredPosition=new Vector2(0,-8);title.sizeDelta=new Vector2(192,27);}
                }
                foreach(var button in card.GetComponentsInChildren<Button>(true))
                {
                    var command=button.GetComponent<StageSelectButtonCommand>();if(command==null)continue;
                    int variant=command.StageId[command.StageId.Length-1]-'0';
                    Place(button.transform as RectTransform,0,-48-(variant-1)*58,180,47);
                    StyleButton(button,StageSelectVisualPolisher.GetStageButtonPaperColor(command.StageId));
                    var status=Make("PilotStageState",button.transform);bool cleared=manager!=null&&StageProgressStore.IsCleared(manager.CampaignProgress,command.StageId);
                    bool locked=manager!=null&&!manager.StageSelectEditMode&&!StageProgressStore.IsUnlocked(manager.CampaignProgress,command.StageId);
                    Place(status,locked?66:-66,0,23,27);var icon=status.GetComponent<Image>();if(icon==null)icon=status.gameObject.AddComponent<Image>();
                    icon.sprite=Resources.Load<Sprite>(locked?"UI/SketchbookPilot/lock-crayon-v1":"StageDecorations/CrayonSet/check-mark");icon.preserveAspect=true;icon.color=Color.white;icon.raycastTarget=false;status.gameObject.SetActive(locked||cleared);
                    var label=button.GetComponentInChildren<Text>(true);if(label!=null){label.fontSize=24;label.resizeTextMaxSize=24;label.resizeTextMinSize=18;}
                    button.GetComponent<SketchbookPilotButton>().FocusColor=Green;
                }
                // Tape belongs to the page mounting, not every individual control.
                foreach(Transform child in card)if(child.name.StartsWith("WorldMaskingTape"))child.gameObject.SetActive(world%3==1);
                card.gameObject.SetActive((world-1)/5==VisibleStagePage());
            }
            LayoutColorfulMargins();
            Move("StageSelectPreviousPageButton",-96,-293,76,49);Move("StageSelectNextPageButton",96,-293,76,49);
            Move("StageSelectPageText",0,-293,90,40);
            Move("StageSelectBackButton",493,-304,206,53);
            foreach(var button in root.GetComponentsInChildren<Button>(true))
            {
                if(button.GetComponent<StageSelectButtonCommand>()!=null)continue;
                StyleButton(button,button.name=="StageSelectPreviousPageButton"||button.name=="StageSelectNextPageButton"?Yellow:Paper);
            }
        }
        private int VisibleStagePage()
        {
            return stagePage;
        }
        private int stagePage;
        internal void SetVisiblePage(int page){stagePage=page;dirty=true;}
        private static Color WorldColor(int world)
        {
            Color[] colors={Green,Blue,new Color(.90f,.82f,1f),new Color(1,.87f,.64f),new Color(1,.80f,.79f)};
            return colors[(world-1)%5];
        }
        private static string ThemeMotif(string theme)
        {
            switch(theme){case "Cave":return "crystal";case "Underwater":return "fish";case "Factory":return "gear";case "NightCity":return "tower-building";case "Space":return "star";case "Snowfield":return "snowman";case "AmusementPark":return "hot-air-balloon";case "CompetitionArena":return "trophy";default:return "tree";}
        }
    }
}

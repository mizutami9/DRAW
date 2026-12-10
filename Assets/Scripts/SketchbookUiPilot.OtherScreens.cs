using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed partial class SketchbookUiPilot
    {
        private void LayoutOptionControl(string name,float x,float y,float w,float h)
        {
            var r=Find(name);if(r==null)return;float scale=Mathf.Min(root.rect.width/1280,root.rect.height/720);
            Place(r,x*scale,y*scale,w,h);r.localScale=Vector3.one*scale;
            if(r.TryGetComponent<Text>(out var text)){text.resizeTextForBestFit=true;text.resizeTextMinSize=10;text.resizeTextMaxSize=23;}
        }
        private void LayoutOtherScreen()
        {
            if(Kind==Screen.Options)
            {
                Hide("OptionScrapbookDecorations");
                LayoutColorfulMargins();
                Note("PilotSettingsSheet",content,0,-33,1000,574,new Color(1,.993f,.961f));
                Move("OptionTitleGraphic",0,306,290,76);
                LayoutOptionControl("OptionBgmIcon",-415,164,42,42);LayoutOptionControl("OptionSeIcon",-415,90,42,42);
                LayoutOptionControl("OptionBgmLabel",-300,164,150,42);LayoutOptionControl("OptionSeLabel",-300,90,150,42);
                LayoutOptionControl("OptionBgmSlider",70,164,390,50);LayoutOptionControl("OptionSeSlider",70,90,390,50);
                LayoutOptionControl("OptionBgmValueBadge",363,164,78,40);LayoutOptionControl("OptionSeValueBadge",363,90,78,40);
                LayoutOptionControl("OptionBgmValue",363,164,72,38);LayoutOptionControl("OptionSeValue",363,90,72,38);
                LayoutOptionControl("OptionLanguageIcon",-415,16,42,42);LayoutOptionControl("OptionLanguageLabel",-300,16,150,42);
                LayoutOptionControl("OptionJapaneseButton",140,16,470,48);
                LayoutOptionControl("OptionDisplayIcon",-415,-58,42,42);
                LayoutOptionControl("OptionScreenModeButton",-90,-58,310,48);LayoutOptionControl("OptionResolutionButton",245,-58,310,48);
                LayoutOptionControl("OptionPlayerNameIcon",-415,-132,42,42);LayoutOptionControl("OptionPlayerNameLabel",-300,-132,150,42);
                LayoutOptionControl("OptionPlayerNameInput",140,-132,470,48);LayoutOptionControl("OptionPlayerNameError",140,-174,470,24);
                LayoutOptionControl("OptionDataResetButton",-290,-267,210,38);LayoutOptionControl("TitleOptionBackButton",205,-260,275,52);
                LayoutOptionControl("OptionPlayerNameRegisterButton",205,-260,275,52);
                for(int i=0;i<5;i++)Bare(Find("OptionRow"+i));
                Motif("PilotSettingsFlower","flower",content,-565,-199,64,81,1);
                Motif("PilotSettingsStar","star",content,563,181,53,55,1);
                Motif("PilotSettingsPencil","pencil",content,563,-220,100,41,1);
                foreach(var slider in root.GetComponentsInChildren<Slider>(true))
                {
                    if(slider.fillRect!=null)Paint(slider.fillRect.GetComponent<Image>(),Green,5);
                    if(slider.handleRect!=null)
                    {
                        var handle=slider.handleRect;handle.sizeDelta=new Vector2(30,34);handle.localRotation=Quaternion.identity;
                        // Slider.UpdateVisuals stretches the thumb vertically over
                        // its parent. Keep that rail thin so the paper thumb stays compact.
                        if(handle.parent is RectTransform rail)rail.sizeDelta=new Vector2(rail.sizeDelta.x,2);
                        Paint(handle.GetComponent<Image>(),Paper,2.4f);handle.GetComponent<Image>().raycastTarget=true;
                        foreach(Transform child in handle)
                            if(child.name=="IconDot"||child.name.StartsWith("Knob "))child.gameObject.SetActive(false);
                    }
                    var track=slider.transform.Find("Background");if(track!=null&&track.TryGetComponent<Image>(out var trackImage))trackImage.raycastTarget=true;
                    if(slider.targetGraphic!=null)slider.targetGraphic.raycastTarget=true;
                }
            }
            else
            {
                LayoutMultiLeftMenu();
            }
            foreach(var field in root.GetComponentsInChildren<InputField>(true))
            {Paint(field.GetComponent<Image>(),new Color(.96f,.98f,1),3);if(field.targetGraphic!=null)field.targetGraphic.raycastTarget=true;}
            foreach(var button in root.GetComponentsInChildren<Button>(true))
            {
                string name=button.name.ToLowerInvariant();Color color=Paper;
                if(name.Contains("ready")||name.Contains("start")||name.Contains("register"))color=Green;
                else if(name.Contains("reset")||name.Contains("exit")||name.Contains("delete"))color=Pink;
                else if(name.Contains("create")||name.Contains("draw"))color=Yellow;
                else if(name.Contains("join")||name.Contains("room")||name.Contains("random")||name.Contains("language")||name.Contains("japanese"))color=Blue;
                if(name.Contains("back")||name.Contains("cancel"))color=Paper;
                if(Kind==Screen.Options&&name.Contains("resolution"))color=Yellow;
                if(button.transform.parent!=null&&button.transform.parent.name=="ResetCard"&&name=="confirm")color=Pink;
                StyleButton(button,color);
                if(Kind==Screen.Options&&button.name=="OptionDataResetButton")
                {
                    var icon=button.transform.Find("ResetIcon") as RectTransform;
                    if(icon!=null){icon.anchoredPosition=new Vector2(22,0);icon.sizeDelta=new Vector2(24,24);}
                    foreach(var label in button.GetComponentsInChildren<Text>(true))
                    {
                        label.fontSize=13;label.resizeTextMaxSize=13;label.resizeTextMinSize=9;
                        label.horizontalOverflow=HorizontalWrapMode.Wrap;
                        label.rectTransform.offsetMin=new Vector2(42,2);label.rectTransform.offsetMax=new Vector2(-8,-2);
                    }
                }
            }
        }
    }
}

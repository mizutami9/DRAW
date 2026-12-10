using System.Collections;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewUiFollowup()
        {
            stage.EnterTitle();language="ja";LocalizationManager.SetLanguage(language);
            yield return new WaitForSecondsRealtime(.4f);
            Need(!ui.GetComponentsInChildren<Text>().Any(t=>t.name=="SketchbookTagline"),"title tagline is absent");
            Need(ui.ShouldShowLocalRoster,"join hint is visible on title");
            yield return Capture("title-no-tagline");
            stage.OpenSingleMenu();yield return null;yield return null;
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2560,1440),new Vector2Int(1280,720),new Vector2Int(1920,1200),new Vector2Int(2560,1080)})
            {
                SetRenderSize(size.x,size.y);yield return null;yield return null;
                var select=UiPanel("stageSelectPanel");select.GetComponent<SketchbookUiPilot>().RefreshNow();Canvas.ForceUpdateCanvases();
                foreach(string name in new[]{"StageSelectPreviousPageButton","StageSelectNextPageButton"})
                {
                    var r=select.GetComponentsInChildren<RectTransform>().First(x=>x.name==name);var corners=new Vector3[4];r.GetWorldCorners(corners);
                    Need(corners.All(p=>{var s=RectTransformUtility.WorldToScreenPoint(view,p);return s.x>=0&&s.y>=8&&s.x<=size.x&&s.y<=size.y;}),name+" remains inside screen "+size);
                }
                var roster=select.GetComponentsInChildren<RectTransform>().First(x=>x.name=="Local Join Status");
                Need(roster.GetComponent<Image>().color.a==0&&!roster.Find("Local Heading").gameObject.activeSelf,"stage hint uses the compact title style "+size);
                yield return Capture("stage-compact-roster");
            }
            SetRenderSize(1920,1080);stage.EnterTitle();stage.OpenMultiMenu();yield return null;yield return null;
            Need(!ui.ShouldShowLocalRoster,"join hint is hidden in multiplayer menus");
            // Exercise both production return routes. This is a local transition
            // test, not a claim of Steam/EOS transport verification.
            for(int route=0;route<2;route++)
            {
                if(route==0)stage.OpenStageSelectFromMultiLobby();else stage.OpenStageSelectWaitingForHost();
                yield return null;
                if(route==0)stage.BackFromStageSelect();else stage.CloseStageSelectWaitingForHost();
                yield return new WaitForSecondsRealtime(2);
                var loader=Object.FindFirstObjectByType<StageLoader>();
                Need(loader.CurrentStageData!=null&&loader.CurrentStageData.id=="title-playground","lobby return restores title stage route "+route);
                Need(Object.FindObjectsByType<StageEditorObject>(FindObjectsSortMode.None).Any(o=>o.type==StageObjectType.Platform&&o.GetComponent<Collider2D>()!=null),"restored lobby has physical platforms route "+route);
                Need(stage.LocalPlayers.All(p=>p.transform.position.y>-8),"players stay on the restored stage route "+route);
                yield return Capture("lobby-restored-"+route);
            }
            stage.CloseTitleSubmenu();stage.EnterTitle();stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(.4f);
            foreach(var extra in stage.LocalPlayers.Skip(1).ToArray())stage.RemoveLocalCharacter(extra);
            var primary=stage.LocalPlayers[0];primary.InputBinding.BindAutoPrimary();
            var added=stage.AddLocalCharacter();yield return null;
            Need(added!=null,"single-player add character succeeds");
            var builder=added.GetComponent<BodyBuilder>();
            var registry=(ICollection)typeof(BodyBuilder).GetField("generatedSegments",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(builder);
            Need(registry.Count>0,"added character owns initialized animation segments");
            var lines=builder.GetComponentsInChildren<LineRenderer>();var ids=lines.Select(l=>l.GetInstanceID()).OrderBy(i=>i).ToArray();
            stage.SwitchCharacter();yield return new WaitForSecondsRealtime(.5f);
            Need(stage.ActivePlayerController==added,"Q selects the added character");
            var poses=lines.Select(l=>l.transform.localRotation).ToArray();bool animated=false;bool walked=false;
            added.SetScriptedInput(1,false);
            for(int frame=0;frame<35;frame++)
            {
                yield return new WaitForFixedUpdate();
                walked|=Mathf.Abs(added.GetComponent<Rigidbody2D>().linearVelocity.x)>.15f;
                for(int i=0;i<lines.Length;i++)animated|=Quaternion.Angle(poses[i],lines[i].transform.localRotation)>.25f;
            }
            added.ClearScriptedInput();Need(walked&&animated,"added character walks with animated limbs after Q");
            stage.SwitchCharacter();stage.SwitchCharacter();yield return null;
            Need(ids.SequenceEqual(builder.GetComponentsInChildren<LineRenderer>().Select(l=>l.GetInstanceID()).OrderBy(i=>i)),"repeated Q reuses the built body");
            yield return Capture("added-character-animated");
            ui.SetCleared(true,"1-1","1-2");yield return null;yield return null;
            var clear=UiPanel("clearPanel");
            foreach(string name in new[]{"NextStageButton","BackToStageSelectButton"})
            {
                var b=clear.GetComponentsInChildren<Button>(true).First(x=>x.name==name);
                Need(b.GetComponent<SketchbookPilotButton>()!=null&&b.GetComponent<Image>().sprite!=null&&b.GetComponent<Image>().sprite.texture==Resources.Load<Sprite>("UI/TitleRenewal/button-paper-v1").texture,name+" uses shared button art and focus feedback");
            }
            yield return Capture("clear-shared-buttons");ui.SetCleared(false);
            stage.EnterTitle();yield return Click("TitleOptionButton");yield return null;
            Need(!ui.ShouldShowLocalRoster,"join hint is hidden in options");
            foreach(var slider in UiPanel("optionPanel").GetComponentsInChildren<Slider>())
                Need(slider.handleRect.sizeDelta==new Vector2(30,34)&&slider.handleRect.rect.height<=38&&slider.handleRect.GetComponent<Image>().raycastTarget,"compact authored volume knob preserves mouse input "+slider.name);
            yield return Capture("option-paper-knobs");
            ui.CloseOption();stage.EnterTitle();
        }
    }
}

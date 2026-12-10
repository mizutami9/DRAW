using System.Collections;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewOtherUiLanguages()
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(output,"text-audit.txt"),string.Empty);
            stage.EnterTitle();language="ja";LocalizationManager.SetLanguage(language);yield return new WaitForSecondsRealtime(.3f);
            yield return Click("TitleOptionButton");ui.HideGameplayNotice();yield return null;
            var option=UiPanel("optionPanel");
            foreach(var lang in LocalizationManager.SupportedLanguages)
            {
                language=lang.code;LocalizationManager.SetLanguage(language);yield return null;yield return null;
                yield return Capture("options-language");
                Need(option.GetComponentsInChildren<RectTransform>(true).Count(r=>r.name=="OptionTitleGraphic")==1,"OPTION reuses title on language change "+language);
                AuditPilotText(option,"OPTION "+language);CheckPilotBounds(option,"OPTION "+language);
            }
            ui.CloseOption();stage.EnterTitle();yield return Click("TitleMultiButton");yield return null;
            var multi=Object.FindFirstObjectByType<MultiMenuController>();
            foreach(string code in LocalizationManager.SupportedLanguages.Select(l=>l.code))
            {
                language=code;LocalizationManager.SetLanguage(code);yield return null;
                multi.ShowCreateRoom();yield return Capture("multi-create-language");AuditPilotText(UiPanel("multiPanel"),"create "+code);
                multi.ShowJoinRoom();yield return Capture("multi-join-language");AuditPilotText(UiPanel("multiPanel"),"join "+code);
            }
        }
        private IEnumerator ReviewUiRevision()
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(output,"text-audit.txt"),string.Empty);
            stage.EnterTitle();language="ja";LocalizationManager.SetLanguage(language);yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("reference-title");
            yield return Click("TitleSingleButton");yield return null;
            var select=UiPanel("stageSelectPanel");var pages=select.GetComponent<StageSelectPageController>();
            for(int i=0;i<3;i++){yield return Capture("stage-page-"+(i+1));CheckPilotBounds(select,"revised stage page "+i);if(i<2){pages.Next();yield return null;}}
            Need(!select.GetComponentsInChildren<Text>().Any(t=>t.name=="AvailableSpeciesTitle"),"species heading hidden, species icons retained");
            ui.SetStageSelect(false);stage.EnterTitle();yield return Click("TitleDrawButton");yield return new WaitForSecondsRealtime(.4f);
            var panel=(GameObject)typeof(DrawManager).GetField("drawPanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(draw);
            foreach(var species in new[]{DrawManager.Species.Human,DrawManager.Species.Cat,DrawManager.Species.Bird,DrawManager.Species.Turtle,DrawManager.Species.Slime})
            {draw.SetSpecies(species);yield return null;yield return Capture("draw-"+species);CheckRevisionTools(panel,"title "+species);}
            foreach(var lang in LocalizationManager.SupportedLanguages.Where(l=>Arg("-sketchbook-fast-review")!="1"||l.code=="ja"))
            {language=lang.code;LocalizationManager.SetLanguage(language);yield return null;yield return Capture("draw-language");AuditPilotText(panel,"revision draw "+language);}
            language="ja";LocalizationManager.SetLanguage(language);
            var tray=panel.GetComponentsInChildren<RectTransform>().First(r=>r.name=="PilotToolTray");
            var preset=panel.GetComponentsInChildren<RectTransform>().First(r=>r.name=="DrawingPresetCard");
            var cornersA=new Vector3[4];var cornersB=new Vector3[4];tray.GetWorldCorners(cornersA);preset.GetWorldCorners(cornersB);Need(cornersA[2].x<cornersB[0].x,"preset is fully right of the tool tray with a gap");
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2560,1440),new Vector2Int(1280,720),new Vector2Int(1920,1200),new Vector2Int(2560,1080)})
            {SetRenderSize(size.x,size.y);yield return null;yield return Capture("draw-resolution");CheckRevisionTools(panel,"draw resolution "+size);}
            SetRenderSize(1920,1080);yield return null;stage.CancelDrawingMode();stage.EnterTitle();
            yield return Click("TitleOptionButton");ui.HideGameplayNotice();yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("options");CheckColorfulOptionLayout(UiPanel("optionPanel"));CheckPilotBounds(UiPanel("optionPanel"),"revised options");
            var optionName=UiPanel("optionPanel").GetComponentsInChildren<RectTransform>().First(r=>r.name=="OptionPlayerNameLabel");var optionCorners=new Vector3[4];optionName.GetWorldCorners(optionCorners);
            Need(optionCorners.Select(c=>view.WorldToScreenPoint(c)).All(v=>v.x>=0&&v.x<=render.width&&v.y>=0&&v.y<=render.height),"OPTION player name label remains visible");
            ui.CloseOption();stage.EnterTitle();yield return Click("TitleMultiButton");yield return null;
            var multi=Object.FindFirstObjectByType<MultiMenuController>();yield return Capture("multi-entry");
            multi.ShowRoom();yield return null;yield return Capture("multi-room");
            multi.ShowCreateRoom();yield return null;yield return Capture("multi-create");
            multi.ShowJoinRoom();yield return null;yield return Capture("multi-join");
            multi.ShowLobby();yield return null;yield return Capture("multi-lobby-offline");
            stage.CloseTitleSubmenu();stage.EnterTitle();yield return null;
            stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(.6f);
            stage.EnterDrawingMode();yield return new WaitForSecondsRealtime(.4f);yield return Capture("in-stage-draw");CheckRevisionTools(panel,"in-stage");
            var activeParts=panel.GetComponentsInChildren<PartButtonCommand>().Where(c=>draw.GetCurrentParts().Contains(c.Part)).OrderBy(c=>c.transform.position.x).ToArray();
            for(int i=1;i<activeParts.Length;i++){var a=new Vector3[4];var b=new Vector3[4];((RectTransform)activeParts[i-1].transform).GetWorldCorners(a);((RectTransform)activeParts[i].transform).GetWorldCorners(b);Need(a[2].x<=b[0].x,"in-stage part tabs remain separate");}
            padOne=InputSystem.AddDevice<Gamepad>();stage.LocalPlayers[0].InputBinding.BindGamepad(0,padOne);
            draw.SetCurrentPart(DrawManager.BodyPart.Torso);draw.SetToolMode(0);yield return new WaitForSecondsRealtime(.5f);
            var live=Object.FindFirstObjectByType<StageDrawPreviewVisual>();Need(live!=null,"in-stage live preview exists");
            string prior=string.Join(";",live.GetComponentsInChildren<LineRenderer>().Select(l=>string.Join(",",Enumerable.Range(0,l.positionCount).Select(i=>l.GetPosition(i).ToString("F3")))));
            yield return Capture("live-preview-before");
            Queue(padOne,new GamepadState{rightTrigger=1,leftStick=new Vector2(.6f,0)});yield return new WaitForSecondsRealtime(.4f);Queue(padOne,new GamepadState());yield return new WaitForSecondsRealtime(.25f);
            string changed=string.Join(";",live.GetComponentsInChildren<LineRenderer>().Select(l=>string.Join(",",Enumerable.Range(0,l.positionCount).Select(i=>l.GetPosition(i).ToString("F3")))));
            Need(prior!=changed,"drawing input updates the in-world live preview before confirmation");
            ApplyReviewDrawingCamera(view);var liveScreen=view.WorldToScreenPoint(live.WorldBounds.center);System.IO.File.WriteAllText(System.IO.Path.Combine(output,"live-preview.txt"),"screen="+liveScreen+" bounds="+live.WorldBounds+" camera="+view.transform.position+" size="+view.orthographicSize);
            Need(liveScreen.x>render.width*.51f&&liveScreen.x<render.width*.74f,"live preview is framed between the drawing canvas and ability tools");
            yield return Capture("live-preview-after");
            stage.LocalPlayers[0].InputBinding.BindKeyboardMouse(0);InputSystem.RemoveDevice(padOne);padOne=null;
            stage.CancelDrawingMode();stage.EnterTitle();yield return null;
            padOne=InputSystem.AddDevice<Gamepad>();padTwo=InputSystem.AddDevice<Gamepad>();stage.LocalPlayers[0].InputBinding.BindGamepad(0,padOne);
            Queue(padTwo,new GamepadState().WithButton(GamepadButton.Start));yield return null;yield return null;Queue(padTwo,new GamepadState());yield return new WaitForSecondsRealtime(.4f);
            Need(stage.LocalPlayers.Count==2,"two real local sessions joined");stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(.7f);
            var local=Object.FindFirstObjectByType<LocalCoopSessionManager>();local.ToggleDrawing(stage.LocalPlayers[0]);local.ToggleDrawing(stage.LocalPlayers[1]);yield return new WaitForSecondsRealtime(.5f);
            foreach(var session in Object.FindObjectsByType<DrawManager>(FindObjectsSortMode.None).Where(d=>d.IsActive))
            {
                var splitPanel=(GameObject)typeof(DrawManager).GetField("drawPanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session);
                CheckRevisionTools(splitPanel,"local split");
                System.IO.File.AppendAllLines(System.IO.Path.Combine(output,"split-rects.txt"),splitPanel.GetComponentsInChildren<RectTransform>().Where(r=>r.GetComponent<Button>()!=null||r.name=="DrawArea"||r==splitPanel.transform).Select(r=>r.name+" rect="+r.rect+" pos="+r.anchoredPosition+" scale="+r.lossyScale));
            }
            var second=Object.FindObjectsByType<DrawManager>(FindObjectsSortMode.None).First(d=>d.IsActive&&d.EditingPlayer==stage.LocalPlayers[1]);
            second.SetCurrentPart(DrawManager.BodyPart.Torso);second.SetToolMode(0);
            int count=second.GetPoints(DrawManager.BodyPart.Torso).Count;
            Queue(padTwo,new GamepadState{rightTrigger=1,leftStick=new Vector2(.4f,0)});yield return new WaitForSecondsRealtime(.4f);Queue(padTwo,new GamepadState());yield return null;
            Need(second.GetPoints(DrawManager.BodyPart.Torso).Count>count,"second player draws through the existing controller input path");
            yield return new WaitForSecondsRealtime(2.5f);
            yield return CaptureLocalPilotComposite();
            foreach(var size in new[]{new Vector2Int(1280,720),new Vector2Int(2560,1080),new Vector2Int(1920,1200)})
            {
                SetRenderSize(size.x,size.y);yield return null;yield return CaptureLocalPilotComposite();
                foreach(var session in Object.FindObjectsByType<DrawManager>(FindObjectsSortMode.None).Where(d=>d.IsActive))CheckRevisionTools((GameObject)typeof(DrawManager).GetField("drawPanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session),"split resolution "+size);
            }
            SetRenderSize(1920,1080);yield return null;yield return CaptureLocalPilotComposite();local.CancelAllDrawingSessions();
        }
        private void CheckColorfulOptionLayout(GameObject panel)
        {
            var rects=panel.GetComponentsInChildren<RectTransform>();
            var sheet=rects.First(r=>r.name=="PilotSettingsSheet");var title=rects.First(r=>r.name=="OptionTitleGraphic");
            var s=new Vector3[4];var t=new Vector3[4];sheet.GetWorldCorners(s);title.GetWorldCorners(t);Need(t[0].y>s[2].y,"OPTION logo has a gap above the frame");
            foreach(var name in new[]{"OptionDataResetButton","TitleOptionBackButton"})
            {var r=rects.First(x=>x.name==name);var c=new Vector3[4];r.GetWorldCorners(c);Need(c[0].x>s[0].x&&c[2].x<s[2].x&&c[0].y>s[0].y&&c[2].y<s[2].y,"OPTION frame contains "+name);}
        }
        private void CheckRevisionTools(GameObject panel,string label)
        {
            string[] names={"PenToolButton","EraserToolButton","BrushSizeChip","ToolClearButton","ToolUndoButton","ToolMirrorButton","FullResetButton","DecideButton","CancelDrawButton"};
            var rects=panel.GetComponentsInChildren<RectTransform>();
            Need(names.All(name=>rects.Any(r=>r.name==name)),label+": all original tool controls visible");
            foreach(string singleton in new[]{"DrawTitleGraphic","SpeciesAbilityCard","InkStatusCard","DrawingPresetCard"})Need(panel.GetComponentsInChildren<RectTransform>(true).Count(r=>r.name==singleton)==1,label+": single instance of "+singleton);
            var area=rects.First(r=>r.name=="DrawArea");Need(area.rect.size==new Vector2(300,300),label+": logical canvas remains 300x300");
            Need(!panel.GetComponentsInChildren<Text>().Any(t=>t.name=="DrawHelp"),label+": footer hint removed");
            var tools=rects.Where(r=>names.Contains(r.name)&&r.name!="BrushSizeChip").ToArray();
            var bounds=tools.Select(r=>{var c=new Vector3[4];r.GetWorldCorners(c);var lo=panel.transform.InverseTransformPoint(c[0]);var hi=panel.transform.InverseTransformPoint(c[2]);return new Rect(lo,hi-lo);}).ToArray();
            var panelRect=((RectTransform)panel.transform).rect;
            Need(bounds.All(b=>b.xMin>=panelRect.xMin-1&&b.xMax<=panelRect.xMax+1&&b.yMin>=panelRect.yMin-1&&b.yMax<=panelRect.yMax+1),label+": tools fit their own viewport");
            for(int i=0;i<bounds.Length;i++)for(int j=i+1;j<bounds.Length;j++)Need(!bounds[i].Overlaps(bounds[j]),label+": separate tools "+tools[i].name+" / "+tools[j].name);
        }
    }
}

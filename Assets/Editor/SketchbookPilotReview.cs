using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewStagePilotFinal()
        {
            stage.EnterTitle();language="ja";LocalizationManager.SetLanguage(language);yield return new WaitForSecondsRealtime(.4f);
            yield return Click("TitleSingleButton");yield return null;
            var select=UiPanel("stageSelectPanel");var pilot=select.GetComponent<SketchbookUiPilot>();var pages=select.GetComponent<StageSelectPageController>();
            Need(!select.GetComponentsInChildren<StageSelectButtonCommand>().Any(c=>c.StageId=="1-0"),"legacy creation entry is hidden in the normal campaign");
            for(int i=0;i<3;i++){yield return Capture("stage-page-"+(i+1));CheckPilotBounds(select,"final-page-"+(i+1));if(i<2){pages.Next();yield return null;}}
            pages.Previous();pages.Previous();yield return null;
            var first=select.GetComponentsInChildren<StageSelectButtonCommand>().First(c=>c.StageId=="1-1");ExecuteEvents.Execute<ISelectHandler>(first.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.selectHandler);yield return Capture("stage-focus");
            pages.Next();yield return null;var locked=select.GetComponentsInChildren<StageSelectButtonCommand>().First(c=>c.StageId=="6-2");ExecuteEvents.Execute<IPointerEnterHandler>(locked.gameObject,new PointerEventData(EventSystem.current),ExecuteEvents.pointerEnterHandler);yield return Capture("stage-lock-requirements");ExecuteEvents.Execute<IPointerExitHandler>(locked.gameObject,new PointerEventData(EventSystem.current),ExecuteEvents.pointerExitHandler);pages.Previous();yield return null;
            foreach(var def in LocalizationManager.SupportedLanguages){language=def.code;LocalizationManager.SetLanguage(language);yield return null;pilot.RefreshNow();yield return Capture("stage-language");CheckPilotBounds(select,"final-language-"+language);AuditPilotText(select,"final-stage-"+language);}
            language="ja";LocalizationManager.SetLanguage(language);
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2560,1440),new Vector2Int(1280,720),new Vector2Int(1920,1200),new Vector2Int(2560,1080)}){SetRenderSize(size.x,size.y);yield return null;pilot.RefreshNow();yield return Capture("stage-resolution");CheckPilotBounds(select,"final-stage-resolution-"+size);}
        }
        private IEnumerator ReviewLegacyLocalOnly()
        {
            bool enabled=Arg("-sketchbook-local-pilot")=="1";
            var settings=Resources.Load<SketchbookUiPilotSettings>("UI/SketchbookPilot/Settings");settings.stageSelect=enabled;settings.characterDrawing=enabled;
            stage.EnterTitle();language="ja";LocalizationManager.SetLanguage(language);yield return new WaitForSecondsRealtime(.4f);
            if(enabled){yield return Click("TitleDrawButton");yield return new WaitForSecondsRealtime(.4f);stage.CancelDrawingMode();stage.EnterTitle();yield return null;}
            padOne=InputSystem.AddDevice<Gamepad>();padTwo=InputSystem.AddDevice<Gamepad>();stage.LocalPlayers[0].InputBinding.BindGamepad(0,padOne);
            Queue(padTwo,new GamepadState().WithButton(GamepadButton.Start));yield return null;yield return null;Queue(padTwo,new GamepadState());yield return new WaitForSecondsRealtime(.4f);
            Need(stage.LocalPlayers.Count==2,"baseline local join");stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(1.2f);
            var local=Object.FindFirstObjectByType<LocalCoopSessionManager>();local.ToggleDrawing(stage.LocalPlayers[0]);local.ToggleDrawing(stage.LocalPlayers[1]);yield return new WaitForSecondsRealtime(.6f);
            foreach(var session in Object.FindObjectsByType<DrawManager>(FindObjectsSortMode.None).Where(d=>d.IsActive))
            {
                var panel=(GameObject)typeof(DrawManager).GetField("drawPanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session);
                foreach(string name in new[]{"PenToolButton","EraserToolButton","BrushSizeChip","InkStatusCard","ToolUndoButton","FullResetButton","DecideButton"})
                    Need(panel.GetComponentsInChildren<RectTransform>().Any(r=>r.name==name),"legacy transition retains control "+name);
                var species=panel.GetComponentsInChildren<RectTransform>().First(r=>r.name=="DrawSpeciesPanel").GetComponentsInChildren<Button>();
                Need(species.Select(b=>((RectTransform)b.transform).anchoredPosition.y).Distinct().Count()>1,"legacy species rail is vertical after leaving the pilot");
            }
            yield return CaptureLocalPilotComposite();local.CancelAllDrawingSessions();
        }
        private IEnumerator ReviewSketchbookPilot()
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(output,"text-audit.txt"),string.Empty);
            stage.EnterTitle();language="ja";LocalizationManager.SetLanguage(language);yield return new WaitForSecondsRealtime(.5f);
            yield return Capture("reference-title");
            yield return Click("TitleSingleButton");yield return new WaitForSecondsRealtime(.4f);
            var select=UiPanel("stageSelectPanel");var pilot=select.GetComponent<SketchbookUiPilot>();
            Need(pilot!=null,"stage selection pilot attached to the existing screen");
            Need(select.GetComponentsInChildren<StageSelectButtonCommand>(true).Count(b=>b.StageId!="1-0")==45,"all 45 original stage commands retained");
            var pages=select.GetComponent<StageSelectPageController>();
            for(int page=0;page<3;page++)
            {
                yield return Capture("stage-page-"+(page+1));
                var active=select.GetComponentsInChildren<StageSelectButtonCommand>().Where(c=>c.StageId!="1-0").ToArray();
                Need(active.Length==15,"page "+(page+1)+" exposes exactly fifteen existing stages");
                Need(active.All(c=>int.Parse(c.StageId.Split('-')[0])>page*5&&int.Parse(c.StageId.Split('-')[0])<=page*5+5),"page "+(page+1)+" retains world membership");
                CheckPilotBounds(select,"stages-page"+(page+1));if(page<2){pages.Next();yield return null;}
            }
            pages.Previous();pages.Previous();yield return null;
            StageProgressStore.MarkCleared("1-1");yield return null;
            Need(select.GetComponentsInChildren<StageSelectButtonCommand>(true).First(c=>c.StageId=="1-2").GetComponent<Button>().interactable,"clearing 1-1 unlocks the existing 1-2 command");
            var locked=select.GetComponentsInChildren<StageSelectButtonCommand>(true).First(c=>c.StageId=="6-2");
            pages.Next();yield return null;
            ExecuteEvents.Execute<IPointerEnterHandler>(locked.gameObject,new PointerEventData(EventSystem.current),ExecuteEvents.pointerEnterHandler);
            yield return Capture("stage-lock-requirements");
            ExecuteEvents.Execute<IPointerExitHandler>(locked.gameObject,new PointerEventData(EventSystem.current),ExecuteEvents.pointerExitHandler);
            pages.Previous();yield return null;
            var first=select.GetComponentsInChildren<StageSelectButtonCommand>().First(c=>c.StageId=="1-1").GetComponent<Button>();
            var rayPoint=RectTransformUtility.WorldToScreenPoint(view,first.transform.position);var hits=new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=rayPoint},hits);
            Need(hits.Count>0&&hits[0].gameObject.GetComponentInParent<Button>()==first,"mouse raycast reaches the visible stage control");
            ExecuteEvents.Execute<ISelectHandler>(first.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.selectHandler);
            yield return Capture("stage-focus");
            Need(first.transform.Find("PilotFocus").gameObject.activeSelf,"stage controller selection has a visible focus outline");
            ExecuteEvents.Execute<ISubmitHandler>(first.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.submitHandler);yield return new WaitForSecondsRealtime(.4f);
            Need(stage.CurrentStageId=="1-1","existing stage command still starts stage 1-1");
            stage.EnterTitle();yield return null;yield return Click("TitleDrawButton");yield return new WaitForSecondsRealtime(.4f);
            var panel=(GameObject)typeof(DrawManager).GetField("drawPanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(draw);
            string before=draw.ExportCurrentBodyJson();
            Need(draw.DrawingCanvasBounds.size==new Vector2(300,300),"logical drawing bounds remain 300 by 300");
            var area=panel.GetComponentsInChildren<RectTransform>().First(r=>r.name=="DrawArea");
            var points=new[]{Vector2.zero,new Vector2(-120,-120),new Vector2(120,120)};
            foreach(var point in points)
            {
                var screen=RectTransformUtility.WorldToScreenPoint(view,area.TransformPoint(point));
                RectTransformUtility.ScreenPointToLocalPointInRectangle(area,screen,view,out var restored);
                Need(Vector2.Distance(point,restored)<.05f,"draw coordinate round trip unchanged: "+point);
            }
            yield return Capture("draw-human");CheckPilotBounds(panel,"draw-human");
            System.IO.File.WriteAllLines(System.IO.Path.Combine(output,"draw-layout.txt"),panel.GetComponentsInChildren<RectTransform>(true).Where(r=>r.name.Contains("Part")||r.name.EndsWith("Button")||r.name.Contains("Hint")).Select(r=>r.name+" parent="+r.parent.name+" size="+r.sizeDelta+" pos="+r.anchoredPosition+" components="+string.Join(",",r.GetComponents<Component>().Select(c=>c.GetType().Name))));
            System.IO.File.WriteAllLines(System.IO.Path.Combine(output,"draw-hints.txt"),Object.FindObjectsByType<Text>(FindObjectsSortMode.None).Where(t=>t.text.Contains("TAB")||t.name.Contains("Hint")).Select(t=>t.name+" parent="+t.transform.parent.name+" text="+t.text));
            Need(draw.ExportCurrentBodyJson()==before,"presentation and layout preserve the current body data");
            foreach(DrawManager.Species species in Enum.GetValues(typeof(DrawManager.Species)))
            {
                draw.SetSpecies(species);panel.GetComponent<SketchbookUiPilot>().RefreshNow();yield return null;
                yield return Capture("draw-species-"+species);CheckPilotBounds(panel,"draw-"+species);
                foreach(var part in draw.GetCurrentParts())
                {draw.SetCurrentPart(part);Need(draw.CurrentPart==part,"existing body part selection: "+species+"/"+part);}
            }
            draw.SetSpecies(DrawManager.Species.Human);draw.SetCurrentPart(DrawManager.BodyPart.Torso);
            foreach(string name in new[]{"PenToolButton","EraserToolButton","BrushPreset3","BrushPreset10","ToolUndoButton","ToolMirrorButton"})
            {
                var button=panel.GetComponentsInChildren<Button>(true).First(b=>b.name==name);button.onClick.Invoke();yield return null;
                Need(button.gameObject.activeInHierarchy,"existing drawing tool still callable: "+name);
            }
            yield return Capture("draw-tools");
            padOne=InputSystem.AddDevice<Gamepad>();stage.LocalPlayers[0].InputBinding.BindGamepad(0,padOne);draw.SetToolMode(0);
            int pointCount=draw.GetPoints(DrawManager.BodyPart.Torso).Count;
            Queue(padOne,new GamepadState{rightTrigger=1,leftStick=new Vector2(.4f,0)});yield return new WaitForSecondsRealtime(.45f);
            Queue(padOne,new GamepadState());yield return null;
            Need(draw.GetPoints(DrawManager.BodyPart.Torso).Count>pointCount,"controller cursor draws through the existing drawing input path");
            yield return Capture("draw-controller-stroke");stage.LocalPlayers[0].InputBinding.BindKeyboardMouse(0);InputSystem.RemoveDevice(padOne);padOne=null;
            var preset=panel.GetComponentsInChildren<Button>(true).First(b=>b.name=="DrawingPresetOpenButton");preset.onClick.Invoke();yield return null;
            Need(panel.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="DrawingPresetPopupCard"&&r.gameObject.activeInHierarchy),"existing preset save/load popup opens");
            yield return Capture("draw-presets");
            VerifyPilotPresetStore();
            // Close with the original popup back control; do not save or alter existing preset slots.
            var popup=panel.GetComponentsInChildren<RectTransform>().First(r=>r.name=="DrawingPresetPopupCard");
            var close=popup.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name.Contains("Close")||b.name.Contains("Back"));
            if(close!=null)close.onClick.Invoke();else popup.gameObject.SetActive(false);
            foreach(var res in new[]{new Vector2Int(1920,1080),new Vector2Int(2560,1440),new Vector2Int(1280,720),new Vector2Int(1920,1200),new Vector2Int(2560,1080)})
            {
                SetRenderSize(res.x,res.y);yield return null;panel.GetComponent<SketchbookUiPilot>().RefreshNow();
                yield return Capture("draw-resolution");CheckPilotBounds(panel,"draw-resolution-"+res);
            }
            SetRenderSize(1920,1080);
            foreach(var definition in LocalizationManager.SupportedLanguages)
            {
                language=definition.code;LocalizationManager.SetLanguage(language);yield return null;panel.GetComponent<SketchbookUiPilot>().RefreshNow();
                yield return Capture("draw-language");CheckPilotBounds(panel,"draw-language-"+language);AuditPilotText(panel,"draw-"+language);
            }
            stage.CancelDrawingMode();stage.EnterTitle();yield return null;yield return Click("TitleSingleButton");yield return null;
            foreach(var definition in LocalizationManager.SupportedLanguages)
            {
                language=definition.code;LocalizationManager.SetLanguage(language);yield return null;pilot.RefreshNow();yield return Capture("stage-language");CheckPilotBounds(select,"stage-language-"+language);AuditPilotText(select,"stage-"+language);
            }
            language="ja";LocalizationManager.SetLanguage(language);
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2560,1440),new Vector2Int(1280,720),new Vector2Int(1920,1200),new Vector2Int(2560,1080)})
            {SetRenderSize(size.x,size.y);yield return null;pilot.RefreshNow();yield return Capture("stage-resolution");CheckPilotBounds(select,"stage-resolution-"+size);}
            SetRenderSize(1920,1080);
            ui.SetStageSelect(false);stage.EnterTitle();language="ja";LocalizationManager.SetLanguage(language);yield return null;
            padOne=InputSystem.AddDevice<Gamepad>();padTwo=InputSystem.AddDevice<Gamepad>();stage.LocalPlayers[0].InputBinding.BindGamepad(0,padOne);
            Queue(padTwo,new GamepadState().WithButton(GamepadButton.Start));yield return null;yield return null;Queue(padTwo,new GamepadState());yield return new WaitForSecondsRealtime(.4f);
            Need(stage.LocalPlayers.Count==2,"local second player still joins with the existing START input");
            stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(1.2f);
            var local=Object.FindFirstObjectByType<LocalCoopSessionManager>();
            local.ToggleDrawing(stage.LocalPlayers[0]);local.ToggleDrawing(stage.LocalPlayers[1]);yield return new WaitForSecondsRealtime(.6f);
            Need(local.IsPlayerDrawingPanelVisible(stage.LocalPlayers[0])&&local.IsPlayerDrawingPanelVisible(stage.LocalPlayers[1]),"both original local drawing sessions remain visible");
            foreach(var session in Object.FindObjectsByType<DrawManager>(FindObjectsSortMode.None).Where(d=>d.IsActive))
            {
                var sessionPanel=(GameObject)typeof(DrawManager).GetField("drawPanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session);
                Need(sessionPanel.GetComponentsInChildren<Button>().Any(b=>b.name=="DecideButton"),"split drawing retains its completion control");
                foreach(string name in new[]{"PenToolButton","EraserToolButton","BrushSizeChip","InkStatusCard","ToolUndoButton","FullResetButton"})
                    Need(sessionPanel.GetComponentsInChildren<RectTransform>().Any(r=>r.name==name&&r.gameObject.activeInHierarchy),"split drawing retains visible original control: "+name);
            }
            yield return CaptureLocalPilotComposite();local.CancelAllDrawingSessions();
        }
        private void VerifyPilotPresetStore()
        {
            var species=draw.CurrentSpecies;int slot=CharacterDrawingPresetStore.SlotCount-1;
            string path=(string)typeof(CharacterDrawingPresetStore).GetMethod("GetSpeciesPath",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{species,slot});
            string full=System.IO.Path.GetFullPath(path),scope=System.IO.Path.GetFullPath(Application.persistentDataPath)+System.IO.Path.DirectorySeparatorChar;
            Need(full.StartsWith(scope,StringComparison.OrdinalIgnoreCase)&&Application.companyName.Contains("QA"),"preset round trip uses the isolated QA save directory");
            byte[] backup=System.IO.File.Exists(full)?System.IO.File.ReadAllBytes(full):null;
            try
            {
                var state=draw.CreateState();Need(CharacterDrawingPresetStore.Save(species,slot,state),"existing species preset save succeeds");
                var loaded=CharacterDrawingPresetStore.Load(species,slot);
                var differences=new System.Collections.Generic.List<string>();
                if(loaded!=null)foreach(var pair in loaded.Points[species])
                {
                    var source=state.Points[species][pair.Key];if(source.Count!=pair.Value.Count){differences.Add(pair.Key+" count "+source.Count+" / "+pair.Value.Count);continue;}
                    for(int i=0;i<source.Count;i++)if(!source[i].Equals(pair.Value[i])&&Vector2.Distance(source[i],pair.Value[i])>.005f)
                        differences.Add(pair.Key+" "+source[i].ToString("F8")+" / "+pair.Value[i].ToString("F8"));
                }
                System.IO.File.WriteAllLines(System.IO.Path.Combine(output,"preset-differences.txt"),differences);
                Need(loaded!=null&&differences.Count==0,"existing preset reload preserves drawing points within JSON float precision");
            }
            finally{if(backup!=null)System.IO.File.WriteAllBytes(full,backup);else if(System.IO.File.Exists(full))System.IO.File.Delete(full);}
        }
        private void AuditPilotText(GameObject panel,string context)
        {
            foreach(var text in panel.GetComponentsInChildren<Text>())
            {
                if(!text.enabled||text.canvasRenderer.cull||text.color.a<.01f||text.GetComponentsInParent<CanvasGroup>().Any(g=>g.alpha<.01f))continue;
                var plain=System.Text.RegularExpressions.Regex.Replace(text.text,"<[^>]+>","");int expected=plain.Count(c=>!char.IsWhiteSpace(c));
                if(text.cachedTextGenerator.characterCountVisible<expected)
                    System.IO.File.AppendAllText(System.IO.Path.Combine(output,"text-audit.txt"),context+" | "+text.name+" | visible="+text.cachedTextGenerator.characterCountVisible+" expected="+expected+" | "+plain.Replace('\n',' ')+Environment.NewLine);
            }
        }
        private IEnumerator CaptureLocalPilotComposite()
        {
            // The shared exporter redirects Overlay canvases to the main camera. A split camera would halve
            // their viewport a second time. Render those canvases with a full-viewport UI camera for this shot.
            var canvases=Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c=>c.isRootCanvas).ToArray();
            var roots=canvases.SelectMany(c=>c.GetComponentsInChildren<Transform>(true)).Distinct().ToArray();
            var layers=roots.Select(t=>t.gameObject.layer).ToArray();foreach(var t in roots)t.gameObject.layer=5;
            var uiObject=new GameObject("Review only full viewport UI camera");var uiCamera=uiObject.AddComponent<Camera>();uiCamera.CopyFrom(view);uiCamera.enabled=false;uiCamera.rect=new Rect(0,0,1,1);uiCamera.targetTexture=render;uiCamera.clearFlags=CameraClearFlags.Depth;uiCamera.cullingMask=1<<5;uiCamera.aspect=render.width/(float)render.height;
            var priorCameras=canvases.Select(c=>c.worldCamera).ToArray();foreach(var canvas in canvases){canvas.worldCamera=uiCamera;canvas.planeDistance=1;}
            var world=Camera.allCameras.Where(c=>c!=uiCamera&&c.enabled).ToArray();var textures=world.Select(c=>c.targetTexture).ToArray();var masks=world.Select(c=>c.cullingMask).ToArray();
            yield return null;yield return null;Canvas.ForceUpdateCanvases();
            foreach(var pilot in Object.FindObjectsByType<SketchbookUiPilot>(FindObjectsSortMode.None))pilot.RefreshNow();
            Canvas.ForceUpdateCanvases();
            System.IO.File.WriteAllLines(System.IO.Path.Combine(output,"composite-layout.txt"),Object.FindObjectsByType<SketchbookUiPilot>(FindObjectsSortMode.None).SelectMany(p=>p.GetComponentsInChildren<RectTransform>().Where(r=>r.name=="SketchbookPilotContent"||r.name=="PilotLeftPage"||r.name=="DrawTitleGraphic"||r==p.transform).Select(r=>p.name+" / "+r.name+" / "+r.rect+" / "+r.gameObject.activeInHierarchy)));
            for(int i=0;i<world.Length;i++){world[i].targetTexture=render;world[i].cullingMask&=~(1<<5);ApplyReviewDrawingCamera(world[i]);world[i].Render();}
            uiCamera.Render();var previous=RenderTexture.active;RenderTexture.active=render;var image=new Texture2D(render.width,render.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,render.width,render.height),0,0);image.Apply();
            string name="ja-draw-local-split-"+render.width+"x"+render.height+".png";System.IO.File.WriteAllBytes(System.IO.Path.Combine(output,name),image.EncodeToPNG());report.shots.Add(new Shot{language="ja",state="draw-local-split",image=name,width=render.width,height=render.height});Destroy(image);RenderTexture.active=previous;
            for(int i=0;i<world.Length;i++){world[i].targetTexture=textures[i];world[i].cullingMask=masks[i];}
            for(int i=0;i<canvases.Length;i++)canvases[i].worldCamera=priorCameras[i];for(int i=0;i<roots.Length;i++)roots[i].gameObject.layer=layers[i];Destroy(uiObject);
            yield return null;Canvas.ForceUpdateCanvases();
            foreach(var pilot in Object.FindObjectsByType<SketchbookUiPilot>(FindObjectsSortMode.None))pilot.RefreshNow();
            Canvas.ForceUpdateCanvases();
        }
        private void CheckPilotBounds(GameObject panel,string context)
        {
            var errors=new System.Collections.Generic.List<string>();
            foreach(var button in panel.GetComponentsInChildren<Button>())
            {
                if(!button.gameObject.activeInHierarchy)continue;
                if(button.GetComponent<StageSelectButtonCommand>()?.StageId=="1-0")continue;
                var corners=new Vector3[4];((RectTransform)button.transform).GetWorldCorners(corners);
                var screen=corners.Select(c=>view.WorldToScreenPoint(c)).ToArray();
                if(screen.Any(p=>p.x < -2||p.x>render.width+2||p.y < -2||p.y>render.height+2))errors.Add(button.name);
            }
            Need(errors.Count==0,"all active controls fit viewport: "+context+" "+string.Join(",",errors));
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewUiInteractions()
        {
            stage.EnterTitle();language="ja";LocalizationManager.SetLanguage(language);yield return new WaitForSecondsRealtime(.4f);
            keyboard=InputSystem.AddDevice<Keyboard>();stage.LocalPlayers[0].InputBinding.BindKeyboardMouse(0);
            var title=TitleSketchbookController.Active;
            for(int i=0;i<3;i++)
            {InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));yield return null;yield return null;InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;Need(!title.MenuFocused&&stage.IsTitleMode&&!ui.IsOptionShowing,"plain title ignores Escape "+i);}
            yield return Click("TitleSingleButton");yield return null;
            foreach(string id in new[]{"1-1","1-2","1-3","2-1","2-2"})StageProgressStore.MarkCleared(id);
            var select=UiPanel("stageSelectPanel");var pages=select.GetComponent<StageSelectPageController>();yield return null;
            for(int i=0;i<3;i++)
            {
                pages.Next();var unlocked=select.GetComponentsInChildren<StageSelectButtonCommand>().First(c=>c.StageId=="6-1").GetComponent<Button>();
                Color immediate=unlocked.GetComponent<Image>().color;
                Need(unlocked.interactable&&Mathf.Abs(immediate.r-immediate.b)>.03f,"unlocked stage has its color in the page-change call "+i);
                for(int frame=0;frame<5;frame++){yield return null;Need(ColorDistance(immediate,unlocked.GetComponent<Image>().color)<.015f,"no delayed stage tint at frame "+frame);}
                pages.Previous();yield return null;
            }
            yield return Capture("stage-stable-page");yield return AuditButtonHover(select,"stage-select");
            ui.SetStageSelect(false);stage.EnterTitle();yield return Click("TitleOptionButton");ui.HideGameplayNotice();yield return null;
            var option=UiPanel("optionPanel");
            foreach(var slider in option.GetComponentsInChildren<Slider>())
            {
                float original=slider.value;var rect=slider.transform as RectTransform;
                var pointer=PointerAt(rect,new Vector2(rect.rect.xMin+rect.rect.width*.82f,0));
                var hit=TopHit(pointer);Need(hit!=null&&hit.GetComponentInParent<Slider>()==slider,slider.name+": mouse reaches the real slider");
                ExecuteEvents.Execute<IPointerDownHandler>(slider.gameObject,pointer,ExecuteEvents.pointerDownHandler);
                pointer.position=RectTransformUtility.WorldToScreenPoint(view,rect.TransformPoint(new Vector2(rect.rect.xMin+rect.rect.width*.63f,0)));
                ExecuteEvents.Execute<IDragHandler>(slider.gameObject,pointer,ExecuteEvents.dragHandler);yield return null;
                Need(Mathf.Abs(slider.value-original)>.05f&&slider.value>.4f&&slider.value<.9f,slider.name+": pointer drag changes volume");
                ExecuteEvents.Execute<IPointerUpHandler>(slider.gameObject,pointer,ExecuteEvents.pointerUpHandler);slider.value=original;
            }
            yield return AuditButtonHover(option,"options");
            option.GetComponentsInChildren<Button>().First(b=>b.name=="OptionJapaneseButton").onClick.Invoke();yield return null;
            var languagePopup=option.GetComponentsInChildren<RectTransform>().First(r=>r.name=="OptionLanguagePopup");
            Need(languagePopup.GetComponent<Image>().color.a<.7f&&languagePopup.GetComponent<Image>().sprite==null,"language popup also preserves a translucent backdrop");
            yield return AuditButtonHover(languagePopup.gameObject,"language-popup");
            languagePopup.GetComponentsInChildren<Button>().First(b=>b.name=="Close").onClick.Invoke();yield return null;
            var reset=option.GetComponentsInChildren<Button>().First(b=>b.name=="OptionDataResetButton");reset.onClick.Invoke();yield return null;
            var popup=option.GetComponentsInChildren<RectTransform>().First(r=>r.name=="OptionDataResetPopup");
            var scrim=popup.GetComponent<Image>();Need(scrim.color.a>.3f&&scrim.color.a<.7f&&scrim.sprite==null,"reset confirmation keeps a translucent scrim");
            Need(option.activeInHierarchy&&option.GetComponentsInChildren<Slider>().Length==2,"reset confirmation keeps the parent settings visible");
            yield return Capture("reset-confirmation");yield return AuditButtonHover(popup.gameObject,"reset-dialog");
            popup.GetComponentsInChildren<Button>().First(b=>b.name=="Cancel").onClick.Invoke();yield return null;
            Need(!popup.gameObject.activeSelf&&ui.IsOptionShowing,"cancel reset returns to the existing settings screen");
            ui.CloseOption();stage.EnterTitle();yield return Click("TitleMultiButton");yield return null;
            var multi=Object.FindFirstObjectByType<MultiMenuController>();var panel=UiPanel("multiPanel");
            yield return AuditButtonHover(panel,"multi-entry");yield return Capture("multi-entry-hover-fixed");
            multi.ShowRoom();yield return null;yield return AuditButtonHover(panel,"room");
            multi.ShowCreateRoom();yield return null;yield return AuditButtonHover(panel,"create");
            multi.ShowJoinRoom();yield return null;yield return AuditButtonHover(panel,"join");
            multi.ShowLobby();yield return null;yield return AuditButtonHover(panel,"lobby-offline");
            stage.CloseTitleSubmenu();stage.EnterTitle();yield return Click("TitleDrawButton");yield return null;
            var drawPanel=(GameObject)typeof(DrawManager).GetField("drawPanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(draw);
            foreach(string selected in new[]{"EraserToolButton","PenToolButton","BrushPreset10"})
            {
                var button=drawPanel.GetComponentsInChildren<Button>().First(b=>b.name==selected);
                var click=PointerAt(button.transform as RectTransform,Vector2.zero);
                Need(TopHit(click)!=null&&TopHit(click).GetComponentInParent<Button>()==button,selected+": mouse reaches the visible tool");
                ExecuteEvents.Execute<IPointerDownHandler>(button.gameObject,click,ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute<IPointerUpHandler>(button.gameObject,click,ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute<IPointerClickHandler>(button.gameObject,click,ExecuteEvents.pointerClickHandler);
                ExecuteEvents.Execute<IPointerExitHandler>(button.gameObject,click,ExecuteEvents.pointerExitHandler);
                EventSystem.current.SetSelectedGameObject(null);yield return null;yield return null;
                yield return Capture("draw-selection-"+selected);
                Need(ColorDistance(button.GetComponent<Image>().color,new Color(1,.94f,.67f))<.04f,selected+": selected state is yellow");
                Need(!button.GetComponentsInChildren<Transform>().Any(t=>t.name=="SelectionBadge"||t.name=="SelectedCheck"),selected+": no check mark");
                if(selected!="BrushPreset10")
                {var other=drawPanel.GetComponentsInChildren<Button>().First(b=>b.name==(selected=="PenToolButton"?"EraserToolButton":"PenToolButton"));Need(ColorDistance(other.GetComponent<Image>().color,new Color(.985f,.977f,.939f))<.04f,"other tool returns to paper color");}
            }
            foreach(string name in new[]{"ToolMirrorButton","DrawingPresetOpenButton"})
            {var b=drawPanel.GetComponentsInChildren<Button>().First(x=>x.name==name);Need(ColorDistance(b.GetComponent<Image>().color,new Color(1,.94f,.67f))>.2f,name+": action color differs from yellow selection");}
            yield return AuditButtonHover(drawPanel,"draw");stage.CancelDrawingMode();stage.EnterTitle();
            padOne=InputSystem.AddDevice<Gamepad>();padTwo=InputSystem.AddDevice<Gamepad>();stage.LocalPlayers[0].InputBinding.BindGamepad(0,padOne);
            Queue(padTwo,new GamepadState().WithButton(GamepadButton.Start));yield return null;yield return null;Queue(padTwo,new GamepadState());yield return new WaitForSecondsRealtime(.4f);
            Need(stage.LocalPlayers.Count==2,"local join for independent tool state check");stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(.5f);
            var local=Object.FindFirstObjectByType<LocalCoopSessionManager>();local.ToggleDrawing(stage.LocalPlayers[0]);local.ToggleDrawing(stage.LocalPlayers[1]);yield return new WaitForSecondsRealtime(.4f);
            var sessions=Object.FindObjectsByType<DrawManager>(FindObjectsSortMode.None).Where(d=>d.IsActive).ToArray();
            foreach(var session in sessions)session.SetToolMode(session.EditingPlayer==stage.LocalPlayers[0]?0:1);yield return null;yield return null;
            foreach(var session in sessions)
            {
                var own=(GameObject)typeof(DrawManager).GetField("drawPanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session);
                string selected=session.EditingPlayer==stage.LocalPlayers[0]?"PenToolButton":"EraserToolButton";
                var b=own.GetComponentsInChildren<Button>().First(x=>x.name==selected);
                Need(ColorDistance(b.GetComponent<Image>().color,new Color(1,.94f,.67f))<.04f,"local viewport retains its own yellow selected tool "+selected);
                Need(!b.GetComponentsInChildren<Transform>().Any(t=>t.name=="SelectionBadge"),"local viewport has no tool check mark");
            }
            yield return CaptureLocalPilotComposite();local.CancelAllDrawingSessions();
        }
        private static float ColorDistance(Color a,Color b)=>Vector4.Distance(a,b);
        private PointerEventData PointerAt(RectTransform rect,Vector2 local)
        {
            var data=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,position=RectTransformUtility.WorldToScreenPoint(view,rect.TransformPoint(local))};
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(data,hits);if(hits.Count>0){data.pointerCurrentRaycast=hits[0];data.pointerPressRaycast=hits[0];}return data;
        }
        private static GameObject TopHit(PointerEventData pointer)=>pointer.pointerCurrentRaycast.gameObject;
        private IEnumerator AuditButtonHover(GameObject panel,string label)
        {
            foreach(var button in panel.GetComponentsInChildren<Button>().Where(b=>b.name!="OptionDataResetPopup").ToArray())
            {
                var rect=button.transform as RectTransform;Vector2 position=rect.anchoredPosition;
                var pointer=PointerAt(rect,Vector2.zero);
                ExecuteEvents.Execute<IPointerEnterHandler>(button.gameObject,pointer,ExecuteEvents.pointerEnterHandler);
                ExecuteEvents.Execute<ISelectHandler>(button.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.selectHandler);yield return null;
                Need(Vector2.Distance(position,rect.anchoredPosition)<.02f,label+": hover/select preserves position "+button.name);
                ExecuteEvents.Execute<IPointerExitHandler>(button.gameObject,pointer,ExecuteEvents.pointerExitHandler);
                ExecuteEvents.Execute<IDeselectHandler>(button.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.deselectHandler);yield return null;
                Need(Vector2.Distance(position,rect.anchoredPosition)<.02f,label+": leaving hover preserves position "+button.name);
            }
        }
    }
}

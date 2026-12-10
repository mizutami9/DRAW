using System.Collections;
using System.Linq;
using DrawBody.Prototype;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewMenuAmbientRelease()
        {
            language="ja";LocalizationManager.SetLanguage(language);stage.EnterTitle();yield return new WaitForSecondsRealtime(.4f);
            Need(Resources.Load<SketchbookUiPilotSettings>("UI/SketchbookPilot/Settings").enableInPlayerBuilds,"renewed UI is enabled in normal player builds");
            yield return Click("TitleSingleButton");yield return null;
            var select=UiPanel("stageSelectPanel");
            var counter=select.GetComponentsInChildren<RectTransform>().First(r=>r.name=="CampaignClearCounter");
            Need(counter.GetComponentsInChildren<Text>().Length==1&&counter.GetComponentsInChildren<Text>()[0].name=="CampaignClearCount","progress shows only the number and gauge");
            yield return Capture("stage-progress");
            yield return ReviewMenuWaves(select,"stage");
            ui.SetStageSelect(false);stage.EnterTitle();yield return Click("TitleMultiButton");yield return null;
            var multi=Object.FindFirstObjectByType<MultiMenuController>();var panel=UiPanel("multiPanel");
            yield return Capture("multi-entry");
            multi.ShowRoom();yield return null;yield return Capture("multi-room");CheckRoomDecorations(panel);
            yield return ReviewMenuWaves(panel,"multi");
            multi.ShowCreateRoom();yield return null;yield return Capture("multi-create");CheckRoomDecorations(panel);
            multi.ShowJoinRoom();yield return null;yield return Capture("multi-join");CheckRoomDecorations(panel);
            multi.ShowLobby();yield return null;yield return Capture("multi-lobby-offline");CheckRoomDecorations(panel);
            stage.CloseTitleSubmenu();stage.EnterTitle();yield return new WaitForSecondsRealtime(.2f);
            Need(panel.GetComponent<TitleSketchbookAmbient>().ActiveTravelerCount==0,"leaving MULTI clears its active animation pool");
            yield return Capture("returned-title");
        }
        private void CheckRoomDecorations(GameObject panel)
        {
            var sheets=panel.GetComponentsInChildren<RectTransform>(true).Where(r=>r.name=="MultiSheetBackground");
            Need(sheets.All(r=>!r.gameObject.activeInHierarchy),"legacy ROOM background cannot overlap the menu controls");
            CheckPilotBounds(panel,"room UI with animated background");
        }
        private IEnumerator ReviewMenuWaves(GameObject panel,string prefix)
        {
            var ambient=panel.GetComponent<TitleSketchbookAmbient>();Need(ambient!=null&&ambient.PoolCapacity==48,prefix+": existing 48-item title animation pool reused");
            for(int motif=0;motif<5;motif++)
            {
                ambient.ReviewMotif(motif);yield return null;
                Need(ambient.ActiveTravelerCount>=8,prefix+": burst visible for motif "+motif);
                var images=ambient.GetComponentsInChildren<Image>().Where(i=>i.name.StartsWith("Passing paper doodle")).ToArray();
                Need(images.Length>=8&&images.All(i=>!i.raycastTarget),prefix+": animation never intercepts menu input "+motif);
                var positions=images.Select(i=>i.rectTransform.anchoredPosition+(Vector2)i.rectTransform.position).ToArray();
                yield return new WaitForSecondsRealtime(.2f);
                Need(images.Where((i,n)=>i!=null&&Vector2.Distance(positions[n],i.rectTransform.anchoredPosition+(Vector2)i.rectTransform.position)>.001f).Any(),prefix+": motif moves over time "+motif);
                yield return Capture(prefix+"-event-"+motif);
            }
            Need(ambient.PoolCapacity==48,prefix+": repeated events keep a bounded pool");
        }
    }
}

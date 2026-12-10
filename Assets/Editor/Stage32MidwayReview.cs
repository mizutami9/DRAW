using System.Collections;
using System.IO;
using System.Linq;
using DrawBody.Prototype;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewStage32Midway()
        {
            language="ja";LocalizationManager.SetLanguage(language);stage.EnterTitle();stage.SelectStage("3-2");
            yield return new WaitForSecondsRealtime(.4f);
            var loader=Object.FindFirstObjectByType<StageLoader>();var follow=view.GetComponent<CameraFollow2D>();
            var player=stage.ActivePlayerController;player.SetControlsEnabled(false);
            var before=JsonUtility.FromJson<StageData>(File.ReadAllText(Arg("-stage32-before")));
            loader.LoadStage(before);yield return new WaitForSecondsRealtime(.6f);
            follow.enabled=false;view.transform.position=new Vector3(84,21,-10);view.orthographicSize=8.3f;
            yield return Capture("stage32-before");
            stage.SelectStage("3-2");yield return new WaitForSecondsRealtime(.4f);
            player=stage.ActivePlayerController;player.SetControlsEnabled(false);
            var markers=loader.LoadedStageRoot.GetComponentsInChildren<StageEditorObject>();
            var floor=markers.First(x=>x.objectId=="3-2-first-balloon-midway-floor").GetComponent<BoxCollider2D>();
            var zone=markers.First(x=>x.objectId=="3-2-first-balloon-midway-redraw").GetComponent<StageRedrawZone>();
            Need(floor!=null&&zone!=null,"midway floor and redraw zone load from saved stage JSON");
            Need(markers.Select(m=>m.objectId).Distinct().Count()==markers.Length,"new object IDs remain unique in the loaded stage");
            Need(floor.bounds.max.x<83.5f,"new floor leaves the first balloon and firing shaft clear");
            var body=player.GetComponent<Rigidbody2D>();body.position=new Vector2(76,26);player.ResetMotion();Physics2D.SyncTransforms();
            yield return new WaitForSecondsRealtime(1f);
            Need(StageRedrawZone.TryGetLastVisitedRespawnPoint(player,player.transform.position,out Vector3 checkpoint)&&checkpoint.x>73&&checkpoint.x<82,"standing on midway records this redraw checkpoint");
            Need(stage.CanPlayerEnterDrawingMode(player),"midway allows ordinary in-stage redraw");
            follow.enabled=false;view.transform.position=new Vector3(84,21,-10);view.orthographicSize=8.3f;
            yield return Capture("stage32-midway-context");
            view.transform.position=new Vector3(79,24.6f,-10);view.orthographicSize=5.2f;yield return Capture("stage32-midway-detail");
            var gun=markers.First(x=>x.objectId=="obj_c70b7319ac1e455d");
            Need(gun.transform.position.x>78&&gun.transform.position.x<82&&gun.transform.position.y>23.3f,"existing gun remains accessible on the widened landing");
            body.position=new Vector2(76,-80);player.ResetMotion();Physics2D.SyncTransforms();yield return new WaitForSecondsRealtime(1.5f);
            Need(player.transform.position.x>73&&player.transform.position.x<82&&player.transform.position.y>23,"falling below the stage respawns at the new midway");
            stage.EnterDrawingMode();yield return null;yield return null;Need(draw.IsActive&&draw.UsesStageOverlay,"redraw opens the existing live stage overlay");stage.CancelDrawingMode();
            Need(loader.LoadedStageRoot.GetComponentsInChildren<StageBalloonTarget>().Length==15,"all 15 course balloons remain present");
            stage.EnterTitle();yield return Click("TitleOptionButton");yield return null;
            var option=UiPanel("optionPanel");var reset=option.GetComponentsInChildren<Button>().First(b=>b.name=="OptionDataResetButton");
            var resetRect=reset.transform as RectTransform;var back=option.GetComponentsInChildren<Button>().First(b=>b.name=="TitleOptionBackButton").transform as RectTransform;
            Need(resetRect.rect.width*resetRect.rect.height<310*52*.51f&&resetRect.rect.height<back.rect.height,"reset button is about half its previous area and smaller than Back");
            var pointer=PointerAt(resetRect,Vector2.zero);Need(TopHit(pointer)!=null&&TopHit(pointer).GetComponentInParent<Button>()==reset,"compact reset button remains reachable by the mouse");
            yield return Capture("option-small-reset");
            reset.onClick.Invoke();yield return null;var popup=option.GetComponentsInChildren<RectTransform>().First(r=>r.name=="OptionDataResetPopup");
            Need(option.activeInHierarchy&&popup.GetComponent<Image>().color.a<.7f,"reset confirmation still preserves the settings screen");
            popup.GetComponentsInChildren<Button>().First(b=>b.name=="Cancel").onClick.Invoke();yield return null;
            foreach(string code in new[]{"ja","en","fr","it","de","es","es-419","pt-BR","pt-PT","ru","zh-CN","zh-TW","ko","ar","id","uk","nl","el","sv","th","cs","da","tr","no","hu","fi","bg","vi","pl","ro","ms"})
            {
                language=code;LocalizationManager.SetLanguage(code);yield return null;yield return null;Canvas.ForceUpdateCanvases();
                var text=reset.GetComponentInChildren<Text>();text.cachedTextGenerator.Invalidate();text.cachedTextGenerator.Populate(text.text,text.GetGenerationSettings(text.rectTransform.rect.size));
                Need(text.cachedTextGenerator.characterCountVisible>=text.text.TrimEnd().Length,"compact reset label fits: "+code);
                if(code=="fr"||code=="ar")yield return Capture("option-small-reset");
            }
            language="ja";LocalizationManager.SetLanguage(language);ui.CloseOption();
        }
    }
}

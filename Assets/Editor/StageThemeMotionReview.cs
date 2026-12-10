using System.Collections;
using System.Linq;
using DrawBody.Prototype;
using UnityEngine;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewThemeMotion()
        {
            language="ja";LocalizationManager.SetLanguage(language);PlayerNameSettings.TrySet("Art QA");ui.CloseOption();
            var loader=Object.FindFirstObjectByType<StageLoader>();
            foreach(string id in new[]{"1-1","1-2","6-1","3-3","6-2","14-2","7-1","8-3","15-1"})
            {
                Time.timeScale=1;stage.SelectStage(id);Time.timeScale=0;yield return null;yield return null;yield return null;
                Object.FindFirstObjectByType<StageChallengeReadyRoomController>()?.Abort();yield return null;yield return null;yield return null;
                var root=loader.LoadedStageRoot;
                var director=root.GetComponentInChildren<Stage11ArtDirector>();Need(director!=null,id+": visual director exists for motion review");
                Transform ambient=root.GetComponentInChildren<ThemedBackdropAmbientAnimator>()?.transform;
                if(ambient==null)ambient=root.GetComponentInChildren<SpaceBackdropAnimator>()?.transform;
                Need(ambient!=null,id+": matching theme ambient component exists");
                var sprites=ambient.GetComponentsInChildren<SpriteRenderer>(true);
                var positions=sprites.Select(s=>s.transform.position).ToArray();var scales=sprites.Select(s=>s.transform.localScale).ToArray();var colors=sprites.Select(s=>s.color).ToArray();
                foreach(var player in stage.LocalPlayers){player.SetControlsEnabled(false);player.GetComponent<Rigidbody2D>().simulated=false;}
                Time.timeScale=1;Time.captureFramerate=30;bool changed=false;
                for(int frame=0;frame<30;frame++)
                {
                    yield return null;
                    for(int i=0;i<sprites.Length;i++)if(sprites[i]!=null && (sprites[i].transform.position!=positions[i] || sprites[i].transform.localScale!=scales[i] || sprites[i].color!=colors[i]))changed=true;
                }
                Need(changed,id+": theme background actually animates over simulation time");
                Need(director.GetComponentsInChildren<Collider2D>(true).Length==0,id+": animation adds no collision");
                Time.captureFramerate=0;Time.timeScale=0;
            }
            Time.timeScale=1;
        }
    }
}

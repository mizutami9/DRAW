using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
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
        private IEnumerator ReviewGameFeel()
        {
            stage.EnterTitle(); language="ja"; LocalizationManager.SetLanguage(language); yield return new WaitForSecondsRealtime(.3f);
            yield return Click("TitleSingleButton");
            Need(stage.IsTitleMode && ui.IsTitleExitConfirmationShowing,"LOCAL PLAY opens notice before stage selection");
            Need(ui.TitleExitDialog.GetComponentsInChildren<Button>().Length==1,"co-op notice has only one active button");
            ui.TryHandleTitleGamepadBack(); Need(ui.IsTitleExitConfirmationShowing,"Back cannot bypass acknowledgement");
            var message=ui.TitleExitDialog.GetComponentsInChildren<Text>().First(t=>t.name=="TitleExitConfirmationMessage");
            foreach(var locale in LocalizationManager.SupportedLanguages)
            {
                language=locale.code;LocalizationManager.SetLanguage(language);yield return null;Canvas.ForceUpdateCanvases();
                Need(!message.text.Contains("local_play_coop_notice")&&!message.text.Contains("???")&&message.text.Length>20,"translated notice: "+language);
                Need(message.cachedTextGenerator.characterCountVisible>=message.text.TrimEnd().Length,"notice text fits: "+language);
                if(language=="ja"||language=="en"||language=="fr"||language=="ar")yield return Capture("co-op-notice");
            }
            yield return Click("LocalPlayNoticeOk");Need(!stage.IsTitleMode,"OK continues to local stage selection");
            stage.EnterTitle();ui.ShowTitleExitConfirmation();
            Need(ui.TitleExitDialog.GetComponentsInChildren<Button>().Length==2,"exit confirmation recovers its two choices");ui.TryHandleTitleGamepadBack();
            language="ja";LocalizationManager.SetLanguage(language);
            stage.SelectStage("12-1");yield return new WaitForSecondsRealtime(.3f);
            var ready=Object.FindFirstObjectByType<StageChallengeReadyRoomController>();if(ready!=null)RevCall(ready,"Launch");
            yield return new WaitForSecondsRealtime(3.4f);
            var loader=Object.FindFirstObjectByType<StageLoader>();var factory=Object.FindFirstObjectByType<StageObjectFactory>();
            var floor=StageObjectFactory.CreateDefaultData(StageObjectType.Platform,new Vector2(0,14));floor.objectId="game-feel-review-platform";floor.size=new Vector2(22,.6f);factory.Create(floor,loader.LoadedStageRoot);
            var follow=view.GetComponent<CameraFollow2D>();if(follow!=null)follow.enabled=false;view.transform.position=new Vector3(0,16,-10);view.orthographicSize=5;
            var actor=stage.ActivePlayerController;var body=actor.GetComponent<Rigidbody2D>();var builder=actor.GetComponent<BodyBuilder>();
            var feedback=Object.FindFirstObjectByType<Stage11PlayFeedback>();Need(feedback!=null,"stage-owned landing pool is present");
            ((IList)RevGet(feedback,"props")).Clear();
            foreach(var species in new[]{DrawManager.Species.Human,DrawManager.Species.Cat,DrawManager.Species.Bird,DrawManager.Species.Slime})
            {
                var drawing=draw.CreateDefaultState(species);
                if(species==DrawManager.Species.Cat)
                {
                    var leg=drawing.Points[species].First(p=>p.Key.ToString().Contains("Back")).Value;
                    while(draw.GetStateInk(drawing)<650)leg.Add(new Vector2(leg.Count%2==0?-14:14,-30));
                }
                draw.LoadState(drawing,false);draw.ApplyDrawingWithoutValidation();
                body.position=new Vector2(0,17);body.linearVelocity=Vector2.zero;actor.SetScriptedInput(0,false);
                yield return new WaitForSecondsRealtime(.8f);
                var juice=actor.GetComponent<CharacterJuice>();Need(juice!=null,"character juice component: "+species);
                Need(builder.CelebrationVisualRoot.GetComponentsInChildren<Renderer>().Any(r=>r.sharedMaterial!=null&&r.sharedMaterial.shader.name=="DrawBody/CharacterJuice"),"visual deformation shader is bound: "+species);
                var geometry=actor.GetComponentsInChildren<Collider2D>().Select(c=>c.GetInstanceID()).OrderBy(x=>x).ToArray();
                float ink=actor.GetComponent<PlayerAbilityController>().CurrentProfile.TotalInk;float timeScale=Time.timeScale;
                var landing=typeof(PlayerController2D).GetMethod("PlayLandingSound",RevisionFlags,null,new[]{typeof(bool),typeof(bool)},null);
                int before=feedback.LandingCount;landing.Invoke(actor,new object[]{false,true});yield return null;
                if(species==DrawManager.Species.Slime)Need(juice.VisualScale.y<1,"slime squashes on landing");
                yield return new WaitForSecondsRealtime(.05f);
                Need(feedback.LandingCount>before,"species landing event produces its effect: "+species);
                Need(geometry.SequenceEqual(actor.GetComponentsInChildren<Collider2D>().Select(c=>c.GetInstanceID()).OrderBy(x=>x)),"presentation preserves colliders: "+species);
                Need(Mathf.Abs(ink-actor.GetComponent<PlayerAbilityController>().CurrentProfile.TotalInk)<.001f&&Time.timeScale==timeScale,"presentation preserves ink and simulation time: "+species);
                CaptureFeel("landing-"+species);
                if(species==DrawManager.Species.Slime)
                {
                    body.position=new Vector2(0,17);body.linearVelocity=new Vector2(2,9);
                    for(int frame=0;frame<12;frame++)
                    {
                        body.linearVelocity=new Vector2(2,9);yield return new WaitForFixedUpdate();yield return null;
                        if(juice.VisualScale.y>1&&juice.VisualScale.x<1)break;
                    }
                    Need(juice.VisualScale.y>1&&juice.VisualScale.x<1,"slime stretches upward in a jump");
                    CaptureFeel("slime-jump");
                    yield return RecordJuiceMotion("slime-motion",2.2f,actor,body,false);
                }
                if(species==DrawManager.Species.Cat)
                {
                    int echoes=juice.EchoCount;
                    yield return RecordJuiceMotion("cat-motion",1.2f,actor,body,true);
                    Need(juice.EchoCount>echoes,"fast cat movement produces real drawing echoes");
                    Need(Object.FindObjectsByType<PresentationEchoPool>(FindObjectsSortMode.None).Length==1,"all characters share one bounded echo pool");
                }
            }
            actor.ClearScriptedInput();body.position=new Vector2(-3,16);body.linearVelocity=Vector2.zero;
            var enemy=factory.CreateSpawnedEnemy(StageObjectType.EnemyWalker,"review-impact",new Vector2(2,15.5f),1,loader.LoadedStageRoot,1,-1);
            yield return null;float originalTime=Time.timeScale;enemy.GetComponent<StageEnemyCharacter>().ApplyDefeated();
            Need(enemy.GetComponentsInChildren<Renderer>().Any(r=>r.forceRenderingOff),"hit displays a locally frozen enemy pose");
            Need(Time.timeScale==originalTime,"hit stop does not pause network/game simulation");
            yield return new WaitForSecondsRealtime(.09f);Need(enemy==null||!enemy.GetComponentsInChildren<Renderer>().Any(r=>r.forceRenderingOff),"hit stop restores enemy rendering");
            yield return new WaitForSecondsRealtime(.35f);Need(enemy==null||!enemy.activeSelf,"enemy disappears after its hit/defeat presentation");
            var boxData=StageObjectFactory.CreateDefaultData(StageObjectType.WoodBox,new Vector2(2,15));boxData.objectId="review-break-box";var box=factory.Create(boxData,loader.LoadedStageRoot);
            Type burst=typeof(StageManager).Assembly.GetType("DrawBody.Prototype.SlimeBoxBreakFeedback");
            burst.GetMethod("Play",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic).Invoke(null,new object[]{box.transform,(Vector2)box.transform.position,StageObjectType.WoodBox});
            var effect=Object.FindObjectsByType(burst,FindObjectsSortMode.None).Last();var shards=(IEnumerable)RevGet(effect,"shards");var velocities=new List<Vector2>();foreach(var shard in shards)velocities.Add((Vector2)RevGet(shard,"Velocity"));
            Need(velocities.Any(v=>v.x<0)&&velocities.Any(v=>v.x>0)&&velocities.Any(v=>v.y<0)&&velocities.Any(v=>v.y>0),"crate fragments burst in all four directions");
            yield return new WaitForSecondsRealtime(.05f);CaptureFeel("crate-fragments");
            ui.SetChallengeHud(true,60,StageObjectType.CollectibleCoin,10,100,false);
            var coinData=StageObjectFactory.CreateDefaultData(StageObjectType.CollectibleCoin,new Vector2(0,17));coinData.objectId="review-coin";var coin=factory.Create(coinData,loader.LoadedStageRoot).GetComponent<StageCollectible>();
            coin.ApplyCollected(actor.transform);yield return null;
            var flight=Object.FindFirstObjectByType<CoinHudFlight>();Need(flight!=null&&flight.ActiveCount>0,"collected coin flies into the live HUD gauge");
            Need(flight.GetComponentsInChildren<Image>().All(i=>!i.raycastTarget),"flying coins cannot block UI input");
            CaptureFeel("coin-gauge-flight");yield return new WaitForSecondsRealtime(.6f);Need(flight.ActiveCount==0,"coin flights return to pool");
            Need(feedback.PoolSize==32,"landing effects retain their fixed particle pool");
            stage.EnterTitle();
        }

        private void CaptureFeel(string state)
        {
            Canvas.ForceUpdateCanvases();view.Render();
            string name=language+"-"+state+"-"+render.width+"x"+render.height+".png";
            var prior=RenderTexture.active;RenderTexture.active=render;
            var image=new Texture2D(render.width,render.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,render.width,render.height),0,0);image.Apply();
            File.WriteAllBytes(Path.Combine(output,name),image.EncodeToPNG());Destroy(image);RenderTexture.active=prior;
            report.shots.Add(new Shot{language=language,state=state,image=name,width=render.width,height=render.height});Save();
        }

        private IEnumerator RecordJuiceMotion(string name,float duration,PlayerController2D actor,Rigidbody2D body,bool cat)
        {
            string folder=Path.Combine(output,name);Directory.CreateDirectory(folder);var times=new List<string>();float began=Time.realtimeSinceStartup;int index=0;
            float catInput=8f/((float)RevGet(actor,"moveSpeed")*PlayerController2D.CalculateCatMoveSpeedMultiplier(actor.GetComponent<PlayerAbilityController>().CurrentProfile.CatBackLegInk));
            if(cat)body.position=new Vector2(-5,body.position.y);
            while(Time.realtimeSinceStartup-began<duration)
            {
                if(cat){body.linearVelocity=new Vector2(8,body.linearVelocity.y);actor.SetScriptedInput(catInput,false);}
                else if(actor.IsGrounded)actor.SetScriptedInput(.3f,true);
                yield return null;
                CaptureMotionJpeg(Path.Combine(folder,"frame-"+index.ToString("D4")+".jpg"));times.Add((Time.realtimeSinceStartup-began).ToString("R",System.Globalization.CultureInfo.InvariantCulture));index++;
            }
            File.WriteAllLines(Path.Combine(folder,"times.txt"),times);actor.SetScriptedInput(0,false);
        }
    }
}

using System.Collections;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewFreshCharacter()
        {
            stage.EnterTitle();language="ja";LocalizationManager.SetLanguage(language);
            yield return new WaitForSecondsRealtime(.3f);
            foreach(var extra in stage.LocalPlayers.Skip(1).ToArray())stage.RemoveLocalCharacter(extra);
            foreach(DrawManager.Species species in System.Enum.GetValues(typeof(DrawManager.Species)))
            {
                var before=draw.CreateState();var fresh=draw.CreateDefaultState(species);
                Need(draw.GetStateInk(fresh)<=400,"default fits added-player ink allowance: "+species);
                Need(draw.CurrentSpecies==before.Species&&draw.CurrentPart==before.Part&&Mathf.Abs(draw.GetStateInk(before)-draw.UsedInk)<.01f,"default creation preserves active drawing: "+species);
            }
            yield return Click("TitleDrawButton");yield return null;
            foreach(DrawManager.Species species in System.Enum.GetValues(typeof(DrawManager.Species)))
            {draw.SetSpecies(species);yield return null;yield return AuditPartSelection(draw,"title-"+species);}
            draw.SetSpecies(DrawManager.Species.Human);yield return null;yield return Capture("yellow-part-title");
            stage.CancelDrawingMode();stage.EnterTitle();stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(.4f);
            var source=stage.ActivePlayerController;
            var freshHuman=draw.CreateDefaultState(DrawManager.Species.Human);
            float defaultInk=draw.GetStateInk(freshHuman);
            var custom=draw.CreateDefaultState(DrawManager.Species.Human);
            var arm=custom.Points[DrawManager.Species.Human][DrawManager.BodyPart.LeftArm];
            while(draw.GetStateInk(custom)<720)arm.Add(new Vector2(arm.Count%2==0?130:-130,20));
            draw.LoadState(custom,false);draw.ApplyDrawingWithoutValidation();
            var sourceProfile=source.GetComponent<PlayerAbilityController>().CurrentProfile;
            Need(sourceProfile.TotalInk>700&&sourceProfile.TotalInk<800,"source has a legal high-ink arm drawing");
            var added=stage.AddLocalCharacter();yield return null;
            Need(added!=null,"high-ink source can add a fresh character");
            var profile=added.GetComponent<PlayerAbilityController>().CurrentProfile;
            Need(Mathf.Abs(profile.TotalInk-defaultInk)<.01f,"added confirmed ink matches the fresh visible body");
            Need(profile.ArmInk<sourceProfile.ArmInk&&profile.Species==DrawManager.Species.Human,"added ability profile is reset rather than copied");
            var throwSpeed=typeof(PlayerCarryController).GetMethod("GetCurrentThrowSpeed",BindingFlags.NonPublic|BindingFlags.Instance);
            float sourceThrow=(float)throwSpeed.Invoke(source.GetComponent<PlayerCarryController>(),null);
            float addedThrow=(float)throwSpeed.Invoke(added.GetComponent<PlayerCarryController>(),null);
            Need(sourceThrow>addedThrow,"actual throw calculation reads the matching fresh arm ink");
            Need(source.GetComponent<PlayerAbilityController>().CurrentProfile.ArmInk==sourceProfile.ArmInk,"source abilities remain unchanged");
            Need(draw.GetStateInk(draw.CreateState())==sourceProfile.TotalInk,"source workspace remains unchanged after add");
            Need(sourceProfile.TotalInk+profile.TotalInk<=DrawManager.CalculateTeamInkLimit(2),"add does not duplicate ink over 1200");
            stage.SwitchCharacter();yield return null;
            Need(Mathf.Abs(draw.UsedInk-profile.TotalInk)<.01f,"Q loads the reset drawing and correct ink");
            var expected=PlayerAbilityController.CalculateProfile(draw);
            Need(Mathf.Abs(expected.ArmInk-profile.ArmInk)<.01f&&Mathf.Abs(expected.TotalInk-profile.TotalInk)<.01f,"displayed drawing and ability calculation agree");
            var lines=added.GetComponent<BodyBuilder>().GetComponentsInChildren<LineRenderer>();var ids=lines.Select(l=>l.GetInstanceID()).OrderBy(x=>x).ToArray();
            stage.SwitchCharacter();stage.SwitchCharacter();yield return null;
            Need(ids.SequenceEqual(added.GetComponent<BodyBuilder>().GetComponentsInChildren<LineRenderer>().Select(l=>l.GetInstanceID()).OrderBy(x=>x)),"Q retains initialized body without rebuilding");
            yield return Capture("fresh-added-character");
            stage.EnterDrawingMode();yield return new WaitForSecondsRealtime(.3f);
            Need(draw.UsesStageOverlay,"in-stage redraw still uses live preview");
            yield return AuditPartSelection(draw,"in-stage");yield return Capture("yellow-part-stage");
            var revised=draw.CreateState();revised.Points[DrawManager.Species.Human][DrawManager.BodyPart.LeftArm].Add(new Vector2(110,-24));
            draw.LoadState(revised,false);var revisedProfile=PlayerAbilityController.CalculateProfile(draw);
            draw.ConfirmDrawing();yield return new WaitForSecondsRealtime(.6f);
            Need(!draw.IsActive,"added character can confirm an ordinary in-stage redraw");
            Need(Mathf.Abs(added.GetComponent<PlayerAbilityController>().CurrentProfile.ArmInk-revisedProfile.ArmInk)<.01f,"redraw confirmation updates the added character's arm ability");
            Need((float)throwSpeed.Invoke(added.GetComponent<PlayerCarryController>(),null)>addedThrow,"redrawing the added arm increases actual throw strength");
            stage.SwitchCharacter();stage.SwitchCharacter();yield return null;
            Need(Mathf.Abs(draw.UsedInk-revisedProfile.TotalInk)<.01f,"Q retains the added character's confirmed redraw and ink");
            stage.SwitchCharacter();stage.RemoveLocalCharacter(added);
            while(draw.GetStateInk(custom)<1250)arm.Add(new Vector2(arm.Count%2==0?130:-130,20));
            draw.LoadState(custom,false);draw.ApplyDrawingWithoutValidation();
            Need(stage.AddLocalCharacter()==null&&stage.LocalPlayers.Count==1,"legacy over-budget drawing cannot add more ink");ui.HideGameplayNotice();
            draw.LoadState(freshHuman,false);draw.ApplyDrawingWithoutValidation();stage.RecordPlayerDrawingState(source,freshHuman);
            stage.SelectStage("14-2");yield return new WaitForSecondsRealtime(.3f);
            var unique=stage.AddLocalCharacter();yield return null;
            Need(unique!=null&&unique.CurrentSpecies!=stage.LocalPlayers[0].CurrentSpecies,"unique-species stage still assigns a different allowed species");
            Need(Mathf.Abs(unique.GetComponent<PlayerAbilityController>().CurrentProfile.TotalInk-draw.GetStateInk(draw.CreateDefaultState(unique.CurrentSpecies)))<.01f,"unique-species character also receives matching default ink");
            stage.RemoveLocalCharacter(unique);
            stage.EnterTitle();
            padOne=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();padTwo=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();
            stage.LocalPlayers[0].InputBinding.BindGamepad(0,padOne);
            var joined=stage.AddLocalCharacter();joined.InputBinding.BindGamepad(1,padTwo);
            stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(.3f);
            var local=Object.FindFirstObjectByType<LocalCoopSessionManager>();local.ToggleDrawing(stage.LocalPlayers[0]);local.ToggleDrawing(joined);yield return new WaitForSecondsRealtime(.3f);
            foreach(var session in Object.FindObjectsByType<DrawManager>(FindObjectsSortMode.None).Where(d=>d.IsActive).ToArray())yield return AuditPartSelection(session,"split-"+session.EditingPlayer.name);
            yield return CaptureLocalPilotComposite();local.CancelAllDrawingSessions();
            yield return ReviewContinuousGroupCamera();
        }
        private IEnumerator ReviewContinuousGroupCamera()
        {
            foreach(var extra in stage.LocalPlayers.Skip(1).ToArray())stage.RemoveLocalCharacter(extra);
            stage.LocalPlayers[0].InputBinding.BindAutoPrimary();stage.EnterTitle();stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(.4f);
            var actors=new PlayerController2D[4];actors[0]=stage.LocalPlayers[0];actors[1]=stage.AddLocalCharacter();
            for(int i=2;i<4;i++)
            {
                actors[i]=Instantiate(actors[0].gameObject,actors[0].transform.parent).GetComponent<PlayerController2D>();
                actors[i].GetComponent<BodyBuilder>().BuildFromDrawing(draw);
                actors[i].GetComponent<BodyBuilder>().SetPlayerColor(PlayerColorPalette.GetColor(i));
                actors[i].name="Camera review peer "+i;
            }
            foreach(var actor in actors){actor.SetControlsEnabled(false);actor.GetComponent<Rigidbody2D>().simulated=false;}
            Time.timeScale=0;
            var follow=view.GetComponent<CameraFollow2D>();follow.enabled=true;follow.SetFrameAllActivePlayers(true);follow.SetTarget(actors[0].transform);
            typeof(CameraFollow2D).GetField("cachedPlayers",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(follow,actors);
            var update=typeof(CameraFollow2D).GetMethod("UpdateFrame",BindingFlags.NonPublic|BindingFlags.Instance);
            Vector3 origin=actors[0].transform.position;
            System.Action<float> pose=distance=>{for(int i=0;i<4;i++)actors[i].transform.position=origin+Vector3.right*(distance*i/3f);Physics2D.SyncTransforms();};
            pose(6);follow.SnapToTargets();yield return Capture("camera-close-four");
            string frames=System.IO.Path.Combine(output,"camera-motion");System.IO.Directory.CreateDirectory(frames);int number=0;
            for(int phase=0;phase<2;phase++)
            for(int frame=0;frame<=180;frame++)
            {
                float distance=phase==0?Mathf.Lerp(6,90,frame/180f):Mathf.Lerp(90,6,frame/180f);
                pose(distance);float prior=view.orthographicSize;Vector3 priorPosition=view.transform.position;
                update.Invoke(follow,new object[]{1f/60f,false});
                Need(view.orthographicSize<=12.001f,"live camera keeps zoom cap "+phase+"/"+frame);
                if(phase==0)Need(view.orthographicSize>=prior-.001f,"live separation never zooms in "+frame);
                Need(Vector3.Distance(priorPosition,view.transform.position)<1.5f,"live camera has no threshold jump "+phase+"/"+frame);
                if(frame%2==0)CaptureMotionJpeg(System.IO.Path.Combine(frames,"frame-"+(number++).ToString("D4")+".jpg"));
                if(phase==0&&frame==180){Need(view.orthographicSize>11.5f,"far partners retain a wide camera");yield return Capture("camera-far-four");}
                yield return null;
            }
            for(int frame=0;frame<90;frame++)
            {update.Invoke(follow,new object[]{1f/60f,false});if(frame%2==0)CaptureMotionJpeg(System.IO.Path.Combine(frames,"frame-"+(number++).ToString("D4")+".jpg"));yield return null;}
            Need(view.orthographicSize<10,"regrouping smoothly restores the normal view");yield return Capture("camera-reunited-four");
            follow.enabled=false;Vector3 fixedPosition=view.transform.position;float fixedZoom=view.orthographicSize;
            pose(120);follow.SnapToTargets();Need(view.transform.position==fixedPosition&&view.orthographicSize==fixedZoom,"disabled fixed camera retains its exact framing");
            foreach(var actor in actors)actor.GetComponent<Rigidbody2D>().simulated=true;
            Destroy(actors[2].gameObject);Destroy(actors[3].gameObject);Time.timeScale=1;
        }
        private void CaptureMotionJpeg(string file)
        {
            var previous=RenderTexture.active;view.Render();RenderTexture.active=render;
            var pixels=new Texture2D(1920,1080,TextureFormat.RGB24,false);pixels.ReadPixels(new Rect(0,0,1920,1080),0,0);pixels.Apply();
            System.IO.File.WriteAllBytes(file,pixels.EncodeToJPG(88));Destroy(pixels);RenderTexture.active=previous;
        }
        private IEnumerator AuditPartSelection(DrawManager session,string label)
        {
            var panel=(GameObject)typeof(DrawManager).GetField("drawPanel",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(session);
            foreach(var command in panel.GetComponentsInChildren<PartButtonCommand>().ToArray())
            {
                if(!session.IsPartActive(command.Part))continue;
                command.GetComponent<Button>().onClick.Invoke();EventSystem.current.SetSelectedGameObject(null);yield return null;yield return null;
                foreach(var other in panel.GetComponentsInChildren<PartButtonCommand>())
                {
                    if(!session.IsPartActive(other.Part))continue;
                    var expected=other.Part==session.CurrentPart?new Color(1,.94f,.67f):new Color(.985f,.977f,.939f);
                    Need(Vector4.Distance(other.GetComponent<Image>().color,expected)<.08f,label+": only selected part yellow: "+command.Part+" / "+other.Part);
                }
            }
        }
    }
}

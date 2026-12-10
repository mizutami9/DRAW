using System.Collections;
using System.Linq;
using DrawBody.Prototype;
using UnityEngine;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewSpecialTerrainArt()
        {
            language="ja";LocalizationManager.SetLanguage(language);PlayerNameSettings.TrySet("Art QA");ui.CloseOption();
            var loader=Object.FindFirstObjectByType<StageLoader>();
            yield return SetupSpecialStage("10-1");var root=loader.LoadedStageRoot;
            var ice=root.GetComponentsInChildren<StageEditorObject>(true).Where(o=>o.type==StageObjectType.IceFloor || o.type==StageObjectType.SlipperySlope).ToArray();
            Need(ice.Length==192,"10-1: all 192 authored ice pieces are present");
            Need(ice.All(o=>o.GetComponent<TitleCrayonSurface>()!=null && o.GetComponent<TitleCrayonSurface>().Profile==Resources.Load<TitleCrayonSurfaceProfile>("UI/StageArt/Ice")),"10-1: every ice piece uses the dedicated ice crayon palette");
            Need(ice.All(o=>o.GetComponent<StageIceSurface>()!=null && o.GetComponent<Collider2D>().sharedMaterial==StageIceSurface.GetMaterial()
                && o.GetComponent<Collider2D>().sharedMaterial.friction==0 && o.GetComponent<Collider2D>().sharedMaterial.bounciness==0),"10-1: ice marker and original zero-friction physical material are preserved");
            Need(ice.All(o=>o.GetComponent<TitleCrayonSurface>().SourceCollider==o.GetComponent<BoxCollider2D>()),"10-1: paint retains original ice collider identity");
            var chosen=ice.First(o=>o.gameObject.activeInHierarchy && o.objectId.Contains("ice-step"));var floor=chosen.GetComponent<BoxCollider2D>();
            string physics=RolloutPhysics(root);
            SetRenderSize(1920,1080);overrideRolloutCamera=true;hideRolloutUi=true;
            rolloutPosition=new Vector3(floor.bounds.center.x,floor.bounds.center.y+2,-10);rolloutSize=4.5f;
            foreach(var item in ice)item.GetComponent<TitleCrayonSurface>().SetOriginalVisible(true);
            yield return Capture("ice-before");
            foreach(var item in ice)item.GetComponent<TitleCrayonSurface>().SetOriginalVisible(false);
            yield return Capture("ice-after");
            Need(physics==RolloutPhysics(root),"10-1: changing ice paint leaves every physical shape and pose unchanged");
            var probe=new GameObject("Editor-only ice friction probe");probe.layer=stage.LocalPlayers[0].gameObject.layer;
            probe.transform.position=new Vector2(floor.bounds.center.x-2.5f,floor.bounds.max.y+.26f);
            var probeBody=probe.AddComponent<Rigidbody2D>();probeBody.constraints=RigidbodyConstraints2D.FreezeRotation;probeBody.linearDamping=0;
            var probeCollider=probe.AddComponent<BoxCollider2D>();probeCollider.size=Vector2.one*.5f;
            var probeMaterial=new PhysicsMaterial2D("Editor-only rough probe"){friction=1,bounciness=0};probeCollider.sharedMaterial=probeMaterial;
            probeBody.linearVelocity=new Vector2(3,0);Physics2D.SyncTransforms();
            var contacts=new ContactPoint2D[16];bool contacted=false;
            Time.timeScale=1;Time.captureFramerate=60;
            for(int i=0;i<60;i++)
            {
                yield return null;int count=probeBody.GetContacts(contacts);
                for(int n=0;n<count;n++)if(contacts[n].collider==floor || contacts[n].otherCollider==floor)contacted=true;
            }
            Need(contacted,"10-1: physical probe really contacts the ice");
            Need(probeBody.linearVelocity.x>2.8f,"10-1: rough probe retains horizontal speed on zero-friction ice");
            Destroy(probe);Destroy(probeMaterial);Time.captureFramerate=0;Time.timeScale=0;yield return null;

            yield return SetupSpecialStage("11-3");root=loader.LoadedStageRoot;
            var ride=root.GetComponentsInChildren<StageEditorObject>().First(o=>o.objectId=="11-1_ride_platform");
            var body=ride.GetComponent<Rigidbody2D>();var surface=ride.GetComponent<TitleCrayonSurface>();var mover=root.GetComponent<StageMovingGauntletController>();
            var rideBox=ride.GetComponent<BoxCollider2D>();
            PlaceReviewFeet(stage.LocalPlayers[0],new Vector2(rideBox.bounds.center.x-2,rideBox.bounds.max.y+.05f));
            yield return null;yield return null;
            Need(surface!=null && surface.Profile==Resources.Load<TitleCrayonSurfaceProfile>("UI/StageArt/MovingPlatform"),"11-3: moving platform uses its dedicated blue crayon palette");
            Need(surface.JoinedEdgeCount==0 && !surface.UsesWorldPainting,"11-3: moving paint stays local and never merges into static terrain");
            Need(body!=null && body.bodyType==RigidbodyType2D.Kinematic && body.interpolation==RigidbodyInterpolation2D.Interpolate,"11-3: kinematic motion and interpolation remain enabled");
            var mesh=surface.GetComponentsInChildren<MeshRenderer>().First(r=>r.name=="Title crayon material surface");
            var properties=new MaterialPropertyBlock();mesh.GetPropertyBlock(properties);
            Need(properties.GetFloat("_WorldPainting")==0,"11-3: shader sampling follows the platform rather than the world");
            Vector3 localPaintPosition=mesh.transform.localPosition;string ridePhysics=RolloutPhysics(root);
            mover.enabled=false;var darkness=root.GetComponentsInChildren<Stage11DarknessController>(true);foreach(var dark in darkness)dark.gameObject.SetActive(false);
            rolloutPosition=new Vector3(body.position.x,body.position.y+3,-10);rolloutSize=6;
            surface.SetOriginalVisible(true);yield return Capture("moving-before");
            surface.SetOriginalVisible(false);yield return Capture("moving-after");
            Need(ridePhysics==RolloutPhysics(root),"11-3: paint change preserves collider geometry and rigidbody pose");
            mover.enabled=true;Vector2 start=body.position;
            Time.timeScale=1;Time.captureFramerate=30;for(int i=0;i<30;i++)yield return null;Time.timeScale=0;
            Need(Mathf.Abs(body.position.x-start.x-1.75f)<.15f && Mathf.Abs(body.position.y-start.y)<.05f,"11-3: actual controller moves horizontally at its original speed");
            Need(mesh.transform.localPosition==localPaintPosition,"11-3: paint remains attached during real horizontal motion");
            // Set up the later vertical phase without waiting for the long ride.
            body.position=new Vector2(80,1);Physics2D.SyncTransforms();start=body.position;
            Time.timeScale=1;for(int i=0;i<15;i++)yield return null;Time.timeScale=0;
            Need(Mathf.Abs(body.position.y-start.y-.6f)<.15f && Mathf.Abs(body.position.x-80)<.05f,"11-3: actual controller moves vertically at its original speed");
            Need(mesh.transform.localPosition==localPaintPosition && mesh.enabled,"11-3: paint remains attached and visible during vertical motion");
            mover.enabled=false;foreach(var dark in darkness)dark.gameObject.SetActive(false);
            PlaceReviewFeet(stage.LocalPlayers[0],new Vector2(rideBox.bounds.center.x-2,rideBox.bounds.max.y+.05f));
            rolloutPosition=new Vector3(body.position.x,body.position.y+3,-10);yield return Capture("moving-vertical");
            Time.captureFramerate=0;Time.timeScale=1;overrideRolloutCamera=false;hideRolloutUi=false;
            yield return ReviewStageRollout();
        }
        private IEnumerator SetupSpecialStage(string id)
        {
            Time.timeScale=1;stage.SelectStage(id);Time.timeScale=0;
            yield return null;yield return null;yield return null;
            Object.FindFirstObjectByType<StageChallengeReadyRoomController>()?.Abort();yield return null;yield return null;yield return null;
            foreach(var player in stage.LocalPlayers){player.SetControlsEnabled(false);player.GetComponent<Rigidbody2D>().simulated=false;}
            Physics2D.SyncTransforms();
        }
    }
}

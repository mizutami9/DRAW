using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed partial class SketchbookUiPilot
    {
        private StageManager multiStage;
        private Camera multiCamera;
        private Vector3 multiCameraPosition;
        private float multiCameraSize;
        private bool multiCameraSaved;
        private void ApplyMultiCamera()
        {
            if(multiStage==null)multiStage=Object.FindFirstObjectByType<StageManager>();if(multiStage==null||!multiStage.IsTitleMode)return;
            if(multiCamera==null)multiCamera=Camera.main;if(multiCamera==null)return;
            if(!multiCameraSaved){multiCameraSaved=true;multiCameraPosition=multiCamera.transform.position;multiCameraSize=multiCamera.orthographicSize;}
            multiCamera.orthographicSize=Mathf.Max(6.5f,14.25f/Mathf.Max(1,multiCamera.aspect));
            float halfWidth=multiCamera.orthographicSize*multiCamera.aspect;
            multiCamera.transform.position=new Vector3(-.415f*halfWidth,0,-10);
        }
        private void RestoreMultiCamera()
        {
            if(!multiCameraSaved)return;multiCameraSaved=false;
            if(multiCamera!=null&&multiStage!=null&&multiStage.IsTitleMode){multiCamera.transform.position=multiCameraPosition;multiCamera.orthographicSize=multiCameraSize;}
        }
        private void InNote(string name,float x,float y,float w,float h)
        {var r=Find(name);if(r!=null)Place(r,x,y,w,h);}
        private void LayoutMultiLeftMenu()
        {
            Hide("MultiScrapbookDecorations");
            // Notes remain under their original screen. ShowOnly keeps owning visibility.
            foreach(var rect in root.GetComponentsInChildren<RectTransform>(true))
            {
                if(!rect.name.StartsWith("Multi")||!rect.name.EndsWith("ScreenNote"))continue;
                float scale=Mathf.Min(root.rect.width/1280,root.rect.height/720);
                Place(rect,-371*scale,-24*scale,480,600);rect.localScale=Vector3.one*scale;
                Paint(rect.GetComponent<Image>(),Paper,2.5f);
                foreach(Transform child in rect)
                    if(child.name=="MultiSheetBackground"||child.name=="NotebookDotGrid"||child.name.EndsWith("Watermark")||child.name.EndsWith("HeadingStroke")||child.name.StartsWith("PaintStripe"))child.gameObject.SetActive(false);
            }
            foreach(string title in new[]{"MultiChoiceTitleGraphic","MultiRoomTitleGraphic","MultiCreateRoomTitleGraphic","MultiJoinRoomTitleGraphic","MultiLobbyTitleGraphic","MultiRandomTitleGraphic"})
                InNote(title,0,242,265,74);
            InNote("MultiRoomButton",0,22,390,80);InNote("MultiBackTitleButton",0,-219,240,48);
            InNote("MultiCreateRoomNavButton",0,58,390,72);InNote("MultiJoinRoomNavButton",0,-36,390,72);InNote("MultiRoomBackButton",0,-219,240,48);
            InNote("MultiCreateMaxPlayersValue",0,150,365,42);
            InNote("MultiCreatePlayersMinusButton",-48,98,64,43);InNote("MultiCreatePlayersPlusButton",48,98,64,43);
            InNote("MultiCreateVisibilityValue",0,28,365,42);InNote("MultiCreateVisibilityButton",0,-29,365,46);
            InNote("MultiCreateButton",0,-128,390,64);InNote("MultiCreateBackButton",0,-219,240,48);
            InNote("MultiJoinLobbyIdLabel",0,139,370,37);InNote("MultiJoinAddressInput",0,79,390,57);
            InNote("MultiJoinStatus",0,9,390,44);InNote("MultiJoinButton",0,-99,390,66);InNote("MultiJoinBackButton",0,-219,240,48);
            InNote("MultiLobbyRoomIdCard",-59,161,265,43);InNote("MultiLobbyCopyIdButton",158,161,113,42);
            InNote("MultiLobbyRoster",0,48,486,138);var roster=Find("MultiLobbyRoster");if(roster!=null)roster.localScale=Vector3.one*.85f;
            InNote("MultiLobbyNotice",0,-44,410,27);
            InNote("MultiLobbyReadyButton",0,-94,390,59);InNote("MultiLobbyStageButton",0,-158,390,50);InNote("MultiLobbyExitButton",0,-230,240,45);
            InNote("MultiRandomStatus",0,127,380,65);InNote("MultiRandomReadyButton",0,-90,390,64);InNote("MultiRandomCancelButton",0,-219,240,48);
            foreach(string name in new[]{"MultiLobbyRoomIdCard","MultiLobbyRoster"})Bare(Find(name));
            Motif("PilotMultiLeftDoodle","star",content,-589,263,39,45,.85f);
            Motif("PilotMultiRightDoodle","paper-airplane",content,-160,-286,69,43,.85f);
        }
    }
}

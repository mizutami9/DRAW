using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class DrawMirrorRegression
    {
        const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const string Pending="PICO.DrawMirrorRegression";
        static IEnumerator routine;static int checks;
        static DrawMirrorRegression()=>EditorApplication.playModeStateChanged+=Changed;
        public static void Run(){EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");SessionState.SetBool(Pending,true);EditorApplication.EnterPlaymode();}
        static void Changed(PlayModeStateChange state)
        {if(state!=PlayModeStateChange.EnteredPlayMode||!SessionState.GetBool(Pending,false))return;SessionState.SetBool(Pending,false);routine=Checks();EditorApplication.update+=Tick;}
        static void Tick()
        {try{if(routine.MoveNext())return;Debug.Log("[DRAW MIRROR] PASS "+checks+" assertions + existing overlay suite");EditorApplication.update-=Tick;EditorApplication.Exit(0);}
            catch(Exception e){Debug.LogException(e);EditorApplication.update-=Tick;EditorApplication.Exit(1);}}
        static IEnumerator Checks()
        {
            float until=Time.realtimeSinceStartup+2;while(Time.realtimeSinceStartup<until)yield return null;
            var stage=Object.FindFirstObjectByType<StageManager>();var draw=Object.FindFirstObjectByType<DrawManager>();
            stage.SelectStage("1-1");until=Time.realtimeSinceStartup+.6f;while(Time.realtimeSinceStartup<until)yield return null;
            foreach(DrawManager.Species species in Enum.GetValues(typeof(DrawManager.Species)))Data(species);
            stage.EnterDrawingMode();until=Time.realtimeSinceStartup+.6f;while(Time.realtimeSinceStartup<until)yield return null;
            var panel=(GameObject)Get(draw,"drawPanel");var mirror=Find(panel.transform,"ToolMirrorButton");var undo=Find(panel.transform,"ToolUndoButton");
            Check(mirror!=null&&mirror.gameObject.activeInHierarchy,"mirror button visible");
            Check(mirror.position.y<undo.position.y,"mirror is directly below Undo");
            Check(mirror.rect.height>=34,"live action retains full button height");
            string original=draw.ExportCurrentBodyJson();
            Call(mirror.GetComponent<DrawButtonCommand>(),"Execute");Check(draw.IsCharacterMirrored,"button invokes own drawing manager");
            until=Time.realtimeSinceStartup+.3f;while(Time.realtimeSinceStartup<until)yield return null;
            typeof(StageDrawOverlayRegression).GetMethod("Capture",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{"mirror-button.png"});
            Call(undo.GetComponent<DrawButtonCommand>(),"Execute");Check(draw.ExportCurrentBodyJson()==original,"Undo button restores entire flip");
            Call(mirror.GetComponent<DrawButtonCommand>(),"Execute");draw.ConfirmDrawing();
            until=Time.realtimeSinceStartup+.8f;while(Time.realtimeSinceStartup<until)yield return null;
            Check(!draw.IsActive,"mirrored character commits");
            Check((bool)Get(stage.LocalPlayers[0].GetComponent<BodyBuilder>(),"builtMirrored"),"committed actor retains mirrored articulation");
            stage.EnterTitle();stage.EnterDrawingMode();
            until=Time.realtimeSinceStartup+.5f;while(Time.realtimeSinceStartup<until)yield return null;
            var history=Find(panel.transform,"HistoryCard");
            Check(mirror.anchoredPosition.y>=0 && mirror.anchoredPosition.y+mirror.rect.height<=history.rect.height,"title footer restores compact mirror layout after stage exit");
            Check(undo.anchoredPosition.y+undo.rect.height<=history.rect.height,"title footer restores compact Undo layout");
            var clear=Find(panel.transform,"ToolClearButton");
            Check(clear.anchoredPosition.y+clear.rect.height<=history.rect.height && Mathf.Abs(mirror.rect.height-27f)<.1f,"all four title actions fit inside the footer");
            stage.CancelDrawingMode();stage.EnterTitle();draw.ResetAllToDefault();draw.ApplyDrawingWithoutValidation();Call(stage,"SaveDrawingState",stage.LocalPlayers[0]);
            var overlay=(IEnumerator)typeof(StageDrawOverlayRegression).GetMethod("Checks",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
            while(overlay.MoveNext())yield return overlay.Current;
        }
        static DrawManager MakeDraw(Transform parent)
        {var obj=new GameObject("Inactive mirror data");obj.transform.SetParent(parent);obj.SetActive(false);var draw=obj.AddComponent<DrawManager>();Call(draw,"InitializeDrawings");Set(draw,"initialized",true);return draw;}
        static void Data(DrawManager.Species species)
        {
            var fixture=new GameObject("Mirror "+species);
            try
            {
                var draw=MakeDraw(fixture.transform);Set(draw,"currentSpecies",species);Call(draw,"UseSpeciesDrawings",species);
                int p=0;
                foreach(var part in draw.GetCurrentParts())
                {var points=(List<Vector2>)draw.GetPoints(part);for(int i=0;i<points.Count;i++)if(!DrawManager.IsBreakPoint(points[i]))points[i]+=new Vector2((i%3)*(.13f+ ++p*.001f),0);}
                draw.LoadState(draw.CreateState(),false);
                string original=draw.ExportCurrentBodyJson();var before=Body(draw);float ink=Ink(draw);
                var thumbnailObject=new GameObject("Preset mirror",typeof(RectTransform),typeof(CanvasRenderer));thumbnailObject.transform.SetParent(fixture.transform);
                var thumbnail=thumbnailObject.AddComponent<DrawingPresetPreviewGraphic>();thumbnail.SetDrawing(draw.CreateState(),species);
                var offsets=(Dictionary<DrawManager.BodyPart,Vector2>)Call(thumbnail,"BuildPartOffsets",draw.CreateState().Points[species]);
                draw.MirrorCharacter();Check(draw.IsCharacterMirrored,"orientation toggles "+species);
                thumbnail.SetDrawing(draw.CreateState(),species);
                var flippedOffsets=(Dictionary<DrawManager.BodyPart,Vector2>)Call(thumbnail,"BuildPartOffsets",draw.CreateState().Points[species]);
                foreach(var part in draw.GetCurrentParts())
                    Check(Vector2.Distance(flippedOffsets[part],new Vector2(-offsets[Other(part)].x,offsets[Other(part)].y))<.001f,"preset thumbnail reflection "+species+" "+part);
                foreach(var part in draw.GetCurrentParts())
                {
                    var expected=before[Other(part)];var actual=draw.GetBodyPoints(part);
                    Check(actual.Count==expected.Count,"part stroke count "+species+" "+part);
                    for(int i=0;i<actual.Count;i++)
                    {if(DrawManager.IsBreakPoint(expected[i])){Check(DrawManager.IsBreakPoint(actual[i]),"stroke break retained");continue;}
                        Check(Vector2.Distance(actual[i],new Vector2(-expected[i].x,expected[i].y))<.001f,"exact assembled reflection "+species+" "+part);}
                }
                Check(Mathf.Abs(Ink(draw)-ink)<.01f,"ink unchanged "+species);
                var actor=new GameObject("Mirrored actor");actor.transform.SetParent(fixture.transform);actor.AddComponent<Rigidbody2D>().bodyType=RigidbodyType2D.Kinematic;actor.AddComponent<BoxCollider2D>();
                actor.AddComponent<PlayerController2D>().enabled=false;var builder=actor.AddComponent<BodyBuilder>();builder.BuildFromDrawing(draw);
                typeof(DrawGeometrySpawnRegression).GetMethod("Compare",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{builder,StageDrawPreviewSync.Capture(draw),"mirrored "+species});
                var receiver=MakeDraw(fixture.transform);receiver.LoadState(receiver.CreateStateFromBodyJson(draw.ExportCurrentBodyJson()),false);
                Check(receiver.IsCharacterMirrored,"online body retains orientation "+species);Same(Body(draw),Body(receiver),species+" online");
                string preset=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../Artifacts/mirror-regression-preset.json"));
                Check((bool)typeof(CharacterDrawingPresetStore).GetMethod("SaveToPath",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{preset,draw.CreateState()}),"preset save");
                var saved=(DrawManager.DrawingState)typeof(CharacterDrawingPresetStore).GetMethod("LoadFromPath",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{preset});
                receiver.LoadState(saved,false);Check(receiver.IsCharacterMirrored,"preset retains orientation "+species);Same(Body(draw),Body(receiver),species+" preset");
                var clone=(DrawManager.DrawingState)typeof(StageManager).GetMethod("CloneDrawingState",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{draw.CreateState()});
                Check(clone.Mirrored[species],"stage state clone retains orientation");
                var otherSpecies=(DrawManager.Species)(((int)species+1)%5);
                var sets=(IDictionary)Get(draw,"speciesDrawings");var otherParts=(IDictionary)sets[otherSpecies];
                var otherPoints=(List<Vector2>)Get(otherParts[DrawManager.GetPartsForSpecies(otherSpecies)[0]],"Points");
                otherPoints.Add(new Vector2(123.45f,67.89f));int otherCount=otherPoints.Count;
                draw.UndoLastStroke();Check(draw.ExportCurrentBodyJson()==original,"Undo restores all raw parts and widths "+species);
                Check(otherPoints.Count==otherCount && otherPoints[otherCount-1]==new Vector2(123.45f,67.89f),"Undo leaves another species edits untouched "+species);
                draw.MirrorCharacter();draw.MirrorCharacter();Check(draw.ExportCurrentBodyJson()==original,"two flips are lossless "+species);
                draw.SetActive(true);draw.MirrorCharacter();draw.CancelEditing();Check(draw.ExportCurrentBodyJson()==original,"Cancel restores orientation "+species);
                draw.MirrorCharacter();draw.ResetAllToDefault();Check(!draw.IsCharacterMirrored,"reset clears orientation");
                Debug.Log("[DRAW MIRROR] data PASS "+species);
            }
            finally{Object.DestroyImmediate(fixture);}
        }
        static Dictionary<DrawManager.BodyPart,List<Vector2>> Body(DrawManager draw)
        {var body=new Dictionary<DrawManager.BodyPart,List<Vector2>>();foreach(var part in draw.GetCurrentParts())body[part]=new List<Vector2>(draw.GetBodyPoints(part));return body;}
        static void Same(Dictionary<DrawManager.BodyPart,List<Vector2>> a,Dictionary<DrawManager.BodyPart,List<Vector2>> b,string label)
        {foreach(var part in a.Keys){Check(a[part].Count==b[part].Count,label+" count");for(int i=0;i<a[part].Count;i++)Check(DrawManager.IsBreakPoint(a[part][i])?DrawManager.IsBreakPoint(b[part][i]):Vector2.Distance(a[part][i],b[part][i])<.001f,label+" vertex");}}
        static float Ink(DrawManager draw){float ink=0;foreach(var part in draw.GetCurrentParts())ink+=draw.GetInk(part);return ink;}
        static DrawManager.BodyPart Other(DrawManager.BodyPart part)=>part switch
        {
            DrawManager.BodyPart.LeftArm=>DrawManager.BodyPart.RightArm,DrawManager.BodyPart.RightArm=>DrawManager.BodyPart.LeftArm,
            DrawManager.BodyPart.LeftLeg=>DrawManager.BodyPart.RightLeg,DrawManager.BodyPart.RightLeg=>DrawManager.BodyPart.LeftLeg,
            DrawManager.BodyPart.LeftWing=>DrawManager.BodyPart.RightWing,DrawManager.BodyPart.RightWing=>DrawManager.BodyPart.LeftWing,
            DrawManager.BodyPart.LeftFrontLeg=>DrawManager.BodyPart.RightFrontLeg,DrawManager.BodyPart.RightFrontLeg=>DrawManager.BodyPart.LeftFrontLeg,
            DrawManager.BodyPart.LeftBackLeg=>DrawManager.BodyPart.RightBackLeg,DrawManager.BodyPart.RightBackLeg=>DrawManager.BodyPart.LeftBackLeg,_=>part
        };
        static RectTransform Find(Transform root,string name){if(root.name==name)return root as RectTransform;foreach(Transform child in root){var result=Find(child,name);if(result!=null)return result;}return null;}
        static object Get(object o,string name)=>o.GetType().GetField(name,F).GetValue(o);
        static void Set(object o,string name,object value)=>o.GetType().GetField(name,F).SetValue(o,value);
        static object Call(object o,string name,params object[] args)=>o.GetType().GetMethod(name,F).Invoke(o,args);
        static void Check(bool ok,string message){if(!ok)throw new Exception("[DRAW MIRROR] "+message);checks++;}
    }
}

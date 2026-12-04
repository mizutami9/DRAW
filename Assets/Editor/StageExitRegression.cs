using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class StageExitRegression
    {
        private const string Pending = "PICO.StageExitRegression";
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static IEnumerator routine;
        private static int assertions;
        static StageExitRegression() => EditorApplication.playModeStateChanged += OnPlayMode;
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
        private static void OnPlayMode(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending,false)) return;
            SessionState.SetBool(Pending,false); assertions=0;
            routine=Checks(); EditorApplication.update+=Tick;
        }
        private static void Tick()
        {
            try
            {
                if(routine.MoveNext()) return;
                EditorApplication.update-=Tick;
                Debug.Log("[STAGE EXIT REGRESSION] PASS "+assertions+" assertions / all 45 stages and menu/title/editor exits");
                EditorApplication.Exit(0);
            }
            catch(Exception e) { Debug.LogException(e); EditorApplication.update-=Tick; EditorApplication.Exit(1); }
        }
        private static IEnumerator Checks()
        {
            float until=Time.realtimeSinceStartup+2;
            while(Time.realtimeSinceStartup<until) yield return null;
            StageManager manager=Object.FindFirstObjectByType<StageManager>();
            StageLoader loader=Object.FindFirstObjectByType<StageLoader>();
            OnlineManager online=Object.FindFirstObjectByType<OnlineManager>();
            GameSfx sfx=Object.FindFirstObjectByType<GameSfx>();
            for(int world=1;world<=15;world++)
            for(int round=1;round<=3;round++)
            {
                string id=$"{world}-{round}";
                Check(Resources.Load<TextAsset>("Stages/"+id)!=null,"stage exists "+id);
                manager.SelectStage(id);
                // Let actual stage Start/coroutines initialize, including the
                // shared ready room. Exit before their normal intro expires.
                until=Time.realtimeSinceStartup+.12f;
                while(Time.realtimeSinceStartup<until) yield return null;
                Transform root=(Transform)Get(loader,"stageRoot");
                MonoBehaviour[] previous=root.GetComponents<MonoBehaviour>();
                Check(previous.Length>=2,"runtime controllers created "+id);
                foreach(MonoBehaviour component in previous)
                {
                    SetIfPresent(component,"remaining",.05f);
                    SetIfPresent(component,"roundReadyAt",Time.unscaledTime-1);
                    SetIfPresent(component,"transitionRemaining",.05f);
                }
                manager.OpenStageSelect();
                CheckStopped(loader,root,previous,online,id);
                float failedBefore=SoundDeadline(sfx,SfxId.StageFailed);
                float tickBefore=SoundDeadline(sfx,SfxId.StageCountdownTick);
                until=Time.realtimeSinceStartup+.16f;
                while(Time.realtimeSinceStartup<until) yield return null;
                Check(SoundDeadline(sfx,SfxId.StageFailed)==failedBefore,"no delayed game-over audio "+id);
                Check(SoundDeadline(sfx,SfxId.StageCountdownTick)==tickBefore,"no delayed countdown audio "+id);
                Check(!manager.IsGameplayActive,"menu remains outside gameplay "+id);
                Debug.Log("[STAGE EXIT REGRESSION] checked "+id);
            }
            // Exercise every existing HideStages caller most likely to keep
            // the same stage ID: edit, title, and subsequent re-entry.
            for(int mode=0;mode<3;mode++)
            {
                manager.SelectStage("14-1");
                until=Time.realtimeSinceStartup+.2f;
                while(Time.realtimeSinceStartup<until) yield return null;
                Transform root=(Transform)Get(loader,"stageRoot");
                MonoBehaviour[] previous=root.GetComponents<MonoBehaviour>();
                if(mode==0) manager.EnterTitle();
                else if(mode==1) manager.OpenStageEditor("14-1");
                else manager.OpenStageSelect();
                foreach(MonoBehaviour old in previous) Check(old==null,"previous runtime retired on exit mode "+mode);
                if(mode!=0) Check(root.GetComponents<MonoBehaviour>().Length==0,"no runtime controller behind editor/select");
                float deadline=SoundDeadline(sfx,SfxId.StageFailed);
                until=Time.realtimeSinceStartup+.2f;
                while(Time.realtimeSinceStartup<until) yield return null;
                Check(deadline==SoundDeadline(sfx,SfxId.StageFailed),"alternate exit stays silent");
                if(mode==1) manager.CloseStageEditor();
            }
        }
        private static void CheckStopped(StageLoader loader,Transform root,MonoBehaviour[] previous,OnlineManager online,string id)
        {
            foreach(MonoBehaviour old in previous) Check(old==null,"controller removed immediately "+id+" / "+old.GetType().Name);
            Check(root.GetComponents<MonoBehaviour>().Length==0,"all root controllers removed "+id);
            Check(loader.CurrentStageData==null,"stage data released "+id);
            foreach(Transform child in root) Check(!child.gameObject.activeSelf,"terrain/effect coroutine owner disabled "+id);
            Delegate handlers=online!=null ? Get(online,"GimmickDataReceived") as Delegate : null;
            if(handlers!=null)
                foreach(Delegate handler in handlers.GetInvocationList())
                    foreach(MonoBehaviour old in previous)
                        Check(!ReferenceEquals(handler.Target,old),"online callback unsubscribed "+id);
        }
        private static float SoundDeadline(GameSfx sfx,SfxId id)
        {
            var values=(Dictionary<SfxId,float>)Get(sfx,"nextAllowedTimes");
            return values.TryGetValue(id,out float time) ? time : -1;
        }
        private static void SetIfPresent(object obj,string field,float value)
        {
            FieldInfo f=obj.GetType().GetField(field,Flags);
            if(f!=null && f.FieldType==typeof(float)) f.SetValue(obj,value);
        }
        private static object Get(object obj,string field)=>obj.GetType().GetField(field,Flags).GetValue(obj);
        private static void Check(bool value,string message) { if(!value) throw new Exception("[STAGE EXIT REGRESSION] "+message); assertions++; }
    }
}
